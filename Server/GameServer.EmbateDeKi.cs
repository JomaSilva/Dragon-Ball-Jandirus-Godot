using Godot;
using Jandirus.Core.Combat;
using Jandirus.Core.World;
using Jandirus.Net;
using LiteNetLib;

namespace Jandirus.Server;

/// <summary>
/// A COLISAO DE KI -- dois feixes se empurrando no ar, ou um feixe contra as maos de quem aguenta.
///
/// ============================ ISTO E PORTE: `BeamClash.dm` ============================
/// O DM tem a disputa inteira (`Code/Modules/CombatMechanics/BeamClash.dm`, 463 linhas), com
/// gatilho no `Bump` de feixe contra feixe (`objects.dm:509`) e um segundo por PROXIMIDADE
/// (`objects.dm:246-254`, com um comentario do proprio autor contando por que o frontal nao bastava:
/// dois feixes retos em fileiras vizinhas se atravessavam sem nunca colidir). Os numeros moram em
/// <see cref="EmbateDeKi"/>, um por um, com a linha de origem.
///
/// QUATRO COISAS SAO NOVAS, e cada uma esta marcada no lugar:
///   1. FEIXE CONTRA QUEM BLOQUEIA -- no DM a disputa exige `WaveAttack` dos DOIS lados; quem esta
///      de guarda so ganha meia conta de dano e o dobro da chance de defletir. Ver
///      <see cref="TentarEmbateDeGuarda"/> e `EmbateDeKi.PoderDeSegurar`.
///   2. O PONTO DE ENCONTRO ANDA DURANTE a disputa -- no DM so o orbe se deslocava em pixel e o
///      avanco de verdade era depois de decidido. Ver <see cref="MoverOEncontro"/>.
///   3. A ENTRADA E O QUICK TIME EVENT do ZanzoClash, e nao martelar ESPACO. Ver
///      `EmbateDeKi.ApertosPorLetra`.
///   4. QUEM SEGURA O RAIO COM AS MAOS SAI DE LADO sem baixar a guarda, e ninguem vence (dono,
///      2026-10-12). Ver <see cref="SairDeLadoDaDisputa"/> e `KiContraCorpo.PassoAtravessado`.
/// ======================================================================================
///
/// ============================ O QUE SE REUSOU DO ZANZO CLASH ============================
/// O molde e ele, como a instrucao desta camada pediu, e o reuso e literal:
///   * o ALFABETO, a JANELA e o PISO DE CADENCIA da letra (`SortearLetraDeEmbate`, `MsPorTecla`,
///     `MsMinimoEntreLetras`) -- e a licao que mora la: o acerto ADIANTA a proxima letra, e quem
///     impede que isso vire concurso de digitacao e o piso, que e o `BCL_PRESS_TICK_CAP` do DM;
///   * o CANAL da tecla (`C2S.ClashTecla`), o OPCODE (`S2C.Clash`) e a TELA (`Client/ClashQte.cs`),
///     separados por um byte de <see cref="Protocol.TipoDeEmbate"/>;
///   * o FUNIL do corpo preso (`PodeMexerOCorpo`), o mesmo do nocaute, da tecla C e do raio;
///   * o CHAO que racha (`RacharChao` / `Arrasar`) e o tremor de tela, que o cliente ja liga sozinho
///     quando `EmClash` esta de pe.
/// O que NAO se reusou e o estado: o ZanzoClash conta PONTOS e este conta um MEDIDOR de cabo de
/// guerra que decide sozinho ao chegar na ponta -- sao duas fisicas, e enfiar as duas na mesma
/// classe seria um `if` por linha de tique.
/// ========================================================================================
/// </summary>
public sealed partial class GameServer
{
	// =====================================================================
	// O ESTADO
	// =====================================================================
	/// <summary>
	/// UM LADO DA DISPUTA. Ou ele tem um FEIXE, ou ele tem as MAOS -- e e so isso que os separa: a
	/// fisica, a letra, o Ki e o desfecho sao os mesmos. Escrever duas classes (uma pro embate de
	/// feixes, outra pro de guarda) faria duas copias do laco.
	/// </summary>
	private sealed class LadoDeKi
	{
		public required ServerPlayer Quem;

		/// <summary>(2026-12-24, o pedido 484) Com que nome ele entrou na disputa: ela acaba no tique seguinte ao da queda, e ai ele ja e outro.</summary>
		public string Nome = "";

		/// <summary>O feixe deste lado. NULO = ele esta segurando com as maos.</summary>
		public Projetil? Feixe;

		/// <summary>
		/// O FEIXE QUE ESTAS MAOS SEGURAM -- o do outro lado. So existe em quem esta de maos (<see cref="DeMaos"/>): e
		/// contra ELE que o poder delas se mede (`EmbateDeKi.PoderDeSegurar`: o dano que este feixe faria nelas).
		/// </summary>
		public Projetil? Segura;

		/// <summary>A letra que ele tem que apertar agora.</summary>
		public char Letra;

		/// <summary>
		/// QUANTOS SEGUNDOS AINDA VALEM nesta letra -- um CONTADOR, e nao um instante do relogio.
		///
		/// ============================ POR QUE NAO E `NowMs() + 900` ============================
		/// O ZanzoClash guarda o prazo como carimbo de relogio, e la funciona: o embate dele e curto e
		/// a bancada que o mede e um robo de CLIENTE, rodando em tempo real.
		///
		/// Aqui todo o resto do encontro anda por `dt` -- os segundos corridos, o ciclo de Ki, a
		/// deriva, o ponto de encontro. Misturar as duas fontes de tempo tem dois precos, e a bancada
		/// cobrou os dois: (1) num servidor sobrecarregado a janela da letra encolheria em tempo de
		/// jogo enquanto a fisica continuaria no ritmo dela; (2) qualquer medicao que rode o tique mais
		/// rapido que o relogio -- que e o que uma bancada de boot FAZ -- ve o prazo nunca vencer, o
		/// jogador recebe UMA letra pro encontro inteiro, e o teste mede um jogador amordacado achando
		/// que mede um jogador perfeito.
		/// ===================================================================================
		/// </summary>
		public double Restante;

		/// <summary>
		/// Quanto vale cada acerto dele. `advantage()` do DM, RELIDA A CADA TIQUE com o poder de agora
		/// (ver <see cref="LerOPoderDeAgora"/>).
		/// </summary>
		public double Vantagem = 1;

		/// <summary>Apertos que ainda nao entraram na conta (letras acertadas + a taxa da IA).</summary>
		public double ApertosPendentes;

		/// <summary>Segurando com as maos e nao com um feixe.</summary>
		public bool DeMaos => Feixe == null;
	}

	/// <summary>Uma disputa viva.</summary>
	private sealed class DisputaDeKi
	{
		public required LadoDeKi A, B;

		/// <summary>0..100. 100 = A engoliu; 0 = B engoliu. Comeca em 50.</summary>
		public double Medidor = EmbateDeKi.MedidorInicial;

		/// <summary>Segundos corridos -- o `t` do `clash_loop`.</summary>
		public double Corridos;

		/// <summary>Onde os dois se encontraram, e onde eles se encontram AGORA.</summary>
		public Vec2 PontoInicial, Ponto;

		/// <summary>
		/// QUANTO CADA LADO SOBE NA TELA (`Feixe.Subida` da altura do feixe dele). O encontro mora no PLANO
		/// DESENHADO (2026-09-23) -- e la que as duas frentes tem que se tocar --, e cada cabeca volta pro chao
		/// descontando a propria subida. Duas cabecas no chao: os dois zero, e nada muda.
		/// </summary>
		public Vec2 SubidaA, SubidaB;

		/// <summary>O ponto de encontro NO CHAO -- pra o que acontece no mundo (o chao que racha, a onda de choque).</summary>
		public Vec2 PontoNoChao => Ponto - (SubidaA + SubidaB) * 0.5f;

		/// <summary>A altura do encontro -- a media das duas. O estouro e desenhado nela.</summary>
		public float Altura;

		/// <summary>Unitario, do lado A pro lado B. E o trilho por onde o encontro caminha.</summary>
		public Vec2 Eixo;

		/// <summary>Quantos pixels o encontro pode caminhar pra cada lado sem chegar num corpo.</summary>
		public float ParaB, ParaA;

		/// <summary>Relogio do ciclo de 0,2 s -- e nele que o Ki e cobrado e o estrago acontece.</summary>
		public double AteOCiclo = EmbateDeKi.SegundosPorCiclo;

		/// <summary>Quantos ciclos ja passaram -- o `fxtick` do DM.</summary>
		public int Ciclos;

		public ulong Zona;
		public Protocol.TipoDeEmbate Tipo;

		/// <summary>
		/// A vantagem do lado A que as duas telas ja ouviram. E com ela que o
		/// <see cref="AvisarSeOPoderMudou"/> decide se ha novidade pra contar.
		/// </summary>
		public double VantagemDita = 1;
	}

	private readonly List<DisputaDeKi> _disputas = [];

	/// <summary>
	/// Quem esta numa colisao de ki: id -> a disputa. Trava, roteador da tecla, e -- porque entra no
	/// <see cref="PodeMexerOCorpo"/> -- o que planta os pes dos dois enquanto a disputa corre.
	/// </summary>
	private readonly Dictionary<int, DisputaDeKi> _emEmbateDeKi = [];

	/// <summary>Quando cada NPC pode tentar outro contra-feixe. `bcl_npc_beam_cd` do DM.</summary>
	private readonly Dictionary<int, long> _contraFeixeLivreEm = [];

	/// <summary>
	/// OS CORPOS QUE CONTAM COMO "TEM TECLADO" MESMO SEM `Peer` -- so a bancada `--embatekiteste`
	/// escreve aqui.
	///
	/// Existe pelo mesmo motivo do `_clashSempre` do ZanzoClash, e com a mesma disciplina: **nao muda
	/// regra nenhuma**, so tira do caminho a unica coisa que impediria a regra de rodar no boot. Os
	/// corpos forjados nao tem conexao, e sem isto todo lado cairia na taxa automatica da IA -- a
	/// bancada mediria duas IAs se empurrando e o quick time event, que e o que ela existe pra medir,
	/// nunca seria exercitado.
	/// </summary>
	private readonly HashSet<int> _comTecladoDeTeste = [];

	/// <summary>
	/// ESTE CORPO E DIRIGIDO POR ALGUEM COM TECLADO? E a pergunta que separa "recebe letra" de
	/// "empurra na taxa automatica" -- o `if(M.client) ... else ...` do `side_presses`
	/// (`BeamClash.dm:138`).
	///
	/// Ela e feita UMA vez e por uma funcao so. Perguntada em dois lugares, um dia um deles esqueceria
	/// a bancada e o outro nao -- e o defeito seria um lado do embate que recebe letra e nunca pontua.
	/// </summary>
	private bool TemTeclado(ServerPlayer p) => p.Peer != null || _comTecladoDeTeste.Contains(p.Id);

	// =====================================================================
	// OS GATILHOS
	// =====================================================================
	/// <summary>
	/// DOIS FEIXES SE ENCONTRARAM? Chamado do tique do projetil, so pra cabeca de raio.
	///
	/// ============================ AS CONDICOES SAO AS DO `bcl_try_start` ============================
	/// `BeamClash.dm:68-83`, uma a uma: os dois tem que ser `WaveAttack` (*"disputa e coisa de BEAM
	/// canalizado"*), donos diferentes e vivos, nenhum dos dois ja numa disputa, e -- a que mais
	/// importa -- **os dois donos ainda canalizando** (`A.beaming && B.beaming`). Um raio que o dono
	/// ja soltou e um raio abandonado: ele nao tem quem o empurre, e disputar contra ele seria
	/// disputar contra ninguem.
	///
	/// A GEOMETRIA e a do gatilho por proximidade (`objects.dm:250-253`): cabeca inimiga a ate um
	/// tile, vindo CONTRA nos (o rumo dela dentro de 45 graus do oposto do nosso). Feixes paralelos no
	/// mesmo sentido sao dois aliados atirando juntos, e o DM diz isso com todas as letras.
	/// ==========================================================================================
	/// </summary>
	private bool TentarEmbateDeFeixes(Projetil p, Vec2 cabeca, List<Projetil> lista)
	{
		if (!PodeDisputar(p, out ServerPlayer? dono) || dono == null) return false;

		foreach (Projetil r in lista)
		{
			if (ReferenceEquals(r, p)) continue;
			if (!PodeDisputar(r, out ServerPlayer? outro) || outro == null) continue;
			if (outro.Id == dono.Id || ColegasDeRonda452(outro.Id, dono.Id)) continue;

			// OS ANDARES (2026-09-23): o `Feixe.DeFrenteNoCaminho` so junta cabecas que PODEM SE TOCAR (a regra do
			// voo nos dois sentidos) e mede no PLANO DESENHADO -- cada feixe e desenhado subido pela altura do
			// dono (`ProjetilDesenhado.SubidaNaTela`), e uma disputa medida no chao desenhava as duas cabecas uma
			// por cima da outra.
			// DE FRENTE E SE TOCANDO -- `Feixe.DeFrenteNoCaminho`: vindo contra (fora disso os dois se CRUZAM, e
			// cruzar nao e disputa), na FAIXA do `range(1)` do DM de lado (linhas vizinhas disputam), e no eixo a
			// menos da soma das duas FRENTES desenhadas (com piso de um tile). Com o circulo de um tile fixo,
			// dois Final Flash (128 px de frente cada) so disputavam com uma cabeca 224 px dentro da outra, e
			// duelistas a um tile de lado nunca disputavam. Testado com a posicao PRA ONDE a cabeca vai,
			// sub-passo a sub-passo (ver `AndarProjetil`, 6-pre): assim ela nunca pula a outra entre dois tiques.
			if (!Feixe.DeFrenteNoCaminho(p, cabeca, r)) continue;

			p.Pos = cabeca;
			Comecar(new LadoDeKi { Quem = dono, Feixe = p },
					new LadoDeKi { Quem = outro, Feixe = r },
					Protocol.TipoDeEmbate.FeixeContraFeixe);
			return true;
		}
		return false;
	}

	/// <summary>
	/// ESTE FEIXE PODE ENTRAR NUMA DISPUTA? A parte que os dois lados tem em comum.
	///
	/// A conferencia de canalizacao e feita contra o `_canais` (e contra o raio QUE ESTA NELE): e o
	/// `A.beaming` do DM sem a chance de um raio velho, de um canal ja fechado, se passar por
	/// canalizado.
	/// </summary>
	private bool PodeDisputar(Projetil p, out ServerPlayer? dono)
	{
		dono = null;
		// `JaDisputou` NAO ENTRA AQUI desde 2026-09-23. Ele existe por causa da GUARDA (ver o doc dele e o
		// `TentarEmbateDeGuarda`, que continua recusando): o feixe vencedor chegando em quem ainda segura a
		// guarda abriria um embate novo, em laco. Contra OUTRO FEIXE ele so atrapalhava -- quem perde a
		// disputa e carrega de novo (a revanche) mandava um feixe que atravessava o vencedor sem disputa
		// nenhuma (medido: 69 px de sobreposicao). No DM o `bcl_try_start` nao tem esse campo.
		if (!p.Vivo || p.Tipo != TipoDeProjetil.Beam || p.EmEmbate) return false;
		if (EmbateDeKi.RevancheProibidaDeTeste && p.JaDisputou) return false;
		if (!p.Canalizando) return false;
		if (!_players.TryGetValue(p.Dono, out ServerPlayer? d)) return false;
		if (EhCadaver(d) || d.Ficha.KO) return false;
		if (_emEmbateDeKi.ContainsKey(d.Id) || _emEmbate.ContainsKey(d.Id)) return false;
		// NEM DANCANDO -- ver a mesma guarda no `TentarEmbate` do ZanzoClash: o canal de letra e um so.
		if (EstaDancando(d.Id)) return false;
		if (_canais.GetValueOrDefault(d.Id)?.Raio != p) return false;

		dono = d;
		return true;
	}

	/// <summary>
	/// UM FEIXE BATEU EM QUEM ESTA DE GUARDA. **NOVO -- o DM nao tem isto.**
	///
	/// ============================ O QUE A GUARDA FAZIA CONTRA KI, E O QUE FALTAVA ============================
	/// Ela ja fazia duas coisas, as duas portadas da camada 1 e as duas do DM: o dano e dividido de
	/// novo pela pericia de defesa de ki (`dmg /= 2 * log_4(...)`, `objects.dm:341`) e a chance de
	/// defletir DOBRA. Ou seja: erguer a guarda contra um Kamehameha era um sorteio melhor e um numero
	/// menor -- nunca uma CENA.
	///
	/// O pedido do dono foi *"feixe contra feixe, mas tambem feixe contra quem bloqueia"*, e a imagem
	/// e conhecida: as duas maos seguram o raio, os pes cavam o chao, e ou ele engole voce ou voce
	/// joga aquilo de volta. Entao o mesmo cabo de guerra roda com um lado sem feixe -- e o poder das
	/// maos se mede pelo DANO (dono, 2026-10-08; `EmbateDeKi.PoderDeSegurar`): elas empatam com o raio
	/// que faria `EmbateDeKi.DanoQueAsMaosEmpatam` atraves da guarda, pela mesma cadeia de ki que o
	/// `Acertar` acabou de rodar. Ate aquele dia valiam o numerador da chance de deflexao do DM, e com
	/// ele quem segurava perdia sempre -- a historia e os numeros estao la.
	///
	/// A PAREDE E O SORTEIO DE DEFLEXAO CONTINUAM VINDO ANTES (ver `Acertar`, passos 3a-bis e 3): o raio que
	/// nao feriria quem segura -- hoje, o que encontra uma PAREDE (quem tem quatro vezes o poder dele:
	/// `KiContraCorpo`, 2026-10-12); ate esse dia, o de dano final abaixo de 10, o corte dos fracos -- nao
	/// abre disputa nenhuma: so ha embate quando ha o que perder. E quem tem sorte defende de graca, como
	/// sempre teve. Isto aqui e o que acontece com quem NAO defletiu um raio que fere, e mesmo assim nao vai
	/// abaixar a guarda.
	///
	/// E (2026-10-12) SO SEGURA O RAIO QUEM NAO E MAIS FRACO QUE ELE: o mais fraco de guarda erguida nem
	/// chega aqui -- o raio o leva, devagar, com o dano nos membros da guarda (`Acertar`, passos 3b, 4 e 5b).
	///
	/// E (v0.3.2) A GENKIDAMA TAMBEM SE SEGURA -- a unica esfera (`Projetil.SeguraNasMaos`): o dono quis o Kid Boo segurando a bomba e o
	/// Goku se transformando pra empurra-la (*"igual goku com kid boo"*). A disputa e esta mesma, e nela a bomba vale o poder de AGORA de
	/// quem a lancou (`LerOPoderDeAgora`).
	/// ====================================================================================================
	/// </summary>
	private bool TentarEmbateDeGuarda(Projetil p, ServerPlayer alvo)
	{
		// UM EMBATE DE GUARDA POR FEIXE -- ver `Projetil.JaDisputou`: sem isto o vencedor que chega em quem
		// ainda esta de guarda abriria outro, e outro.
		if (p.JaDisputou) return false;
		// (v0.3.2) A ESFERA QUE SE SEGURA (a Genkidama, `Projetil.SeguraNasMaos`; quem a deixa chegar aqui e o passo 3b do `Acertar`)
		// entra pela porta das esferas: quem a jogou na zona, de pe e com Ki -- e ele quem a empurra. O raio, pela de sempre.
		if (!PodeDisputarComEsfera(p, alvo.Zone, out ServerPlayer? dono) || dono == null) return false;
		if (alvo.Combate is not { Bloqueando: true }) return false;
		if (EhCadaver(alvo) || alvo.Ficha.KO || alvo.Combate.Stun > 0) return false;
		if (_emEmbateDeKi.ContainsKey(alvo.Id) || _emEmbate.ContainsKey(alvo.Id)) return false;
		if (EstaDancando(alvo.Id)) return false;
		// QUEM ESTA NO AR DE UM ARREMESSO (ou sendo levado por outro feixe) NAO SEGURA NADA (2026-10-07): a
		// disputa PLANTA os dois, e um corpo que comecasse a disputar voando continuaria voando com ela de pe
		// -- as maos indo embora do ataque que elas seguram.
		if (alvo.TiquesDeVoo > 0 || alvo.ArrastoRestante > 0) return false;

		Comecar(new LadoDeKi { Quem = dono, Feixe = p },
				new LadoDeKi { Quem = alvo, Feixe = null, Segura = p },
				Protocol.TipoDeEmbate.FeixeContraGuarda);
		return true;
	}

	// =====================================================================
	// COMECAR
	// =====================================================================
	private void Comecar(LadoDeKi a, LadoDeKi b, Protocol.TipoDeEmbate tipo)
	{
		// A VANTAGEM DE SAIDA. Ela NAO fica nisto: o tique rele o poder dos dois enquanto a disputa
		// correr -- ver `LerOPoderDeAgora`, que e chamado aqui e la pela mesma razao de ser um metodo so.
		LerOPoderDeAgora(a, b);
		double poderA = PoderDoLado(a), poderB = PoderDoLado(b);

		// NO PLANO DESENHADO (2026-09-23): cada lado sobe pela altura do feixe dele (as maos dele sao desenhadas
		// ali). Tudo daqui ate o fim do `Comecar` -- o eixo, o ponto, as maos, os limites -- mora nesse plano; o
		// `MoverOEncontro` devolve cada cabeca pro chao descontando a propria subida.
		Vec2 subA = Feixe.Subida(a.Feixe!.Altitude);
		Vec2 subB = Feixe.Subida(b.Feixe?.Altitude ?? b.Quem.Altitude);
		// (2026-10-13) O LADO QUE DISPUTA COM UMA ESFERA nao tem mao nem cauda: a ancora dele e um ponto ATRAS da
		// esfera, ate quem a jogou (`AncoraDoLado`). Nos lados de sempre -- o raio, as maos -- e o corpo.
		Vec2 corpoA = AncoraDoLado(a, subA), corpoB = AncoraDoLado(b, subB);

		Vec2 eixo = corpoB - corpoA;
		eixo = eixo.LengthSquared > 1e-4f ? eixo.Normalized() : a.Feixe!.Rumo;

		// ============================ OS DOIS FEIXES PASSAM A APONTAR PELO EIXO (2026-10-07) ============================
		// O dono, vendo dois NPCs disputarem no trailer: *"fazem colisao na diagonal e o beam fica todo torto"*.
		// A causa era esta funcao. O eixo da disputa e o que liga os dois CORPOS -- mas cada feixe continuava no
		// rumo CARDEAL em que foi atirado (o olhar tem quatro lados), com a cauda presa na boca do dono por esse
		// rumo (`AndarProjetil` a reescreve todo tique) e so a CABECA levada pro eixo pelo `MoverOEncontro`.
		// Dois duelistas fora da mesma linha -- e a regra aceita ate 48 px de desvio (`Feixe.FaixaDeFrente`) --
		// ficavam cada um com um feixe da boca reta ate uma cabeca de lado. E como o desvio e fixo e o feixe de
		// quem perde ENCOLHE, o angulo so piorava: 4 graus com 300 px de feixe, 18 com 60, quase 90 no toco do fim.
		//
		// QUEM DISPUTA MIRA NO OUTRO. O rumo de cada feixe vira o eixo e a cauda vai junto (ela e a boca do dono
		// PELO rumo do tiro): mao, cabeca, encontro, cabeca e mao ficam na mesma reta. O olhar do corpo nao muda
		// -- ele ja estava virado pro adversario, dentro do que quatro lados permitem.
		//
		// A CAUDA E ESCRITA AQUI, e nao deixada pro tique seguinte do `AndarProjetil`: sem isto a disputa nasceria
		// com um tique de feixe torto (a cabeca ja no eixo, a cauda ainda na boca velha), e a regua da bancada
		// (`MedirSobreposicao`, que passou a medir tambem DENTRO da disputa) acusaria exatamente esse quadro.
		// ===============================================================================================================
		if (!EmbateDeKi.FeixesForaDoEixoDeTeste)
		{
			a.Feixe!.Rumo = eixo;
			if (a.Feixe.Canalizando) a.Feixe.Cauda = BocaDeCano.De(a.Quem.Pos, eixo);
			if (b.Feixe != null)
			{
				b.Feixe.Rumo = eixo * -1f;
				if (b.Feixe.Canalizando) b.Feixe.Cauda = BocaDeCano.De(b.Quem.Pos, b.Feixe.Rumo);
			}
		}

		// O PONTO DE ENCONTRO E O PONTO DE CONTATO -- onde as duas FRENTES se tocam, e nao onde os
		// centros das cabecas estao. Feixe contra feixe: o meio das duas cabecas. Feixe contra guarda: a
		// beirada do corpo de quem segura (as maos), `MeioCorpo` antes do centro dele. As cabecas ficam
		// um raio ATRAS do ponto, cada uma do seu lado (ver `MoverOEncontro`) -- "as cabecas sempre devem
		// ficar SE EMPURRANDO na colisao" (dono, 2026-09-07), e nao uma em cima da outra.
		// COM FRENTES DE TAMANHOS DIFERENTES (2026-09-23) o contato nao e o meio: e onde cada frente chega,
		// dividindo a distancia entre as duas cabecas na proporcao de cada alcance. Iguais, e o meio.
		float frenteA = a.Feixe != null ? FrenteNoEmbate(a.Feixe) : 0f;
		float frenteB = b.Feixe != null ? FrenteNoEmbate(b.Feixe) : 0f;
		Vec2 ponto = b.Feixe != null
			? Feixe.NaTela(a.Feixe!) + (Feixe.NaTela(b.Feixe) - Feixe.NaTela(a.Feixe!)) * (frenteA + frenteB > 0 ? frenteA / (frenteA + frenteB) : 0.5f)
			: corpoB - eixo * Feixe.MeioCorpo;

		// ============================ ATE ONDE O ENCONTRO CAMINHA: ATE A MAO DE QUEM PERDE (2026-09-23) ============================
		// Ate aqui ele caminhava ate a BEIRADA DO CORPO do perdedor. So que a cabeca do perdedor fica a frente
		// dela ATRAS do ponto -- entao, nos ultimos 40 px (Ki Wave) de toda disputa decidida, a cabeca dele
		// passava pra tras da propria MAO, que e onde a cauda do feixe dele esta presa enquanto ele alimenta
		// (`BocaDeCano`). O feixe ficava AO CONTRARIO: o cliente tira o rumo de cabeca - cauda, virava a cabeca
		// pro proprio dono e estampava a mao e o tronco dele por cima da cabeca do vencedor. Tres investigadores
		// chegaram nisso sozinhos; e as cabecas "se sobrepondo" no fim da disputa que o dono viu.
		//
		// AGORA O ENCONTRO PARA quando a cabeca de quem perde chega na MAO dele: o feixe dele foi engolido ate o
		// fim (comprimento zero) e o medidor cheio quer dizer isso. Dali o `Resolver` faz o que o `push_phase` do
		// DM faz -- o feixe vencedor segue na velocidade do empurrao e acerta o corpo um instante depois. O
		// "encostar e vencer" do dono continua sendo o mesmo instante: o feixe vencedor encosta na MAO do
		// inimigo, que e onde o ataque dele nasce.
		//
		// E O PONTO INICIAL E TRAZIDO PRA DENTRO DA MESMA FAIXA: um contra-feixe disparado tarde (a cabeca dele
		// nascendo colada na do outro) comecava com uma cabeca ja atras da propria mao. No embate de GUARDA o lado
		// de B sao as maos, na beirada do corpo; o lado de A continua sendo a mao de A.
		// ======================================================================================================================
		// (a ESFERA recua ate a ancora dela -- ja e o ponto atras dela, ate quem a jogou; o raio, ate a boca do cano)
		float sA = (EhEsfera(a.Feixe) ? 0f : NoEixo(BocaDeCano.De(a.Quem.Pos, a.Feixe!.Rumo) - a.Quem.Pos, eixo)) + frenteA;
		float sB = b.Feixe != null
			? NoEixo((EhEsfera(b.Feixe) ? corpoB : BocaDeCano.De(b.Quem.Pos, b.Feixe.Rumo) + subB) - corpoA, eixo) - frenteB
			: NoEixo(corpoB - eixo * Feixe.MeioCorpo - corpoA, eixo);
		if (EmbateDeKi.EncontroAteOCorpoDeTeste)
		{
			sA = NoEixo(eixo * Feixe.MeioCorpo, eixo);
			sB = NoEixo(corpoB - eixo * Feixe.MeioCorpo - corpoA, eixo);
		}
		float s = NoEixo(ponto - corpoA, eixo);
		float sDentro = sA <= sB ? Math.Clamp(s, sA, sB) : (sA + sB) * 0.5f;
		// E O ENCONTRO MORA NO EIXO, e nao ao lado dele (2026-10-07). Ate aqui o ponto so era trazido pra dentro da
		// faixa AO LONGO do eixo e guardava o desvio de lado com que nasceu (ele sai do meio das duas cabecas, que
		// vinham cada uma na sua linha). Com os feixes apontando pelo eixo, um encontro fora dele seria o unico
		// ponto torto da reta inteira.
		ponto = EmbateDeKi.FeixesForaDoEixoDeTeste ? ponto + eixo * (sDentro - s) : corpoA + eixo * sDentro;

		// ============================ QUANTO O ENCONTRO PODE CAMINHAR: ATE O CORPO ============================
		// Aqui havia UM TILE DE FOLGA, e o comentario dela dizia *"o feixe so ENCOSTA em alguem quando
		// a disputa acabou -- enquanto ela corre, chegar perto e a ameaca, nao o dano"*. O dono inverteu
		// exatamente essa regra: *"CADA ACERTO EMPURRA O BEAM DO INIMIGO PRA TRAS, ate o SEU BEAM
		// ENCOSTAR NO INIMIGO, ai vc VENCE"*. Encostar deixou de ser a consequencia da vitoria e passou
		// a ser a DEFINICAO dela -- entao a folga nao tem mais o que proteger.
		//
		// E E ELA QUE AMARRA O MEDIDOR NA GEOMETRIA. Sem folga, `Deslocamento` = +-1 (o medidor em 100
		// ou em 0) poe o ponto na BEIRADA do corpo (a frente da cabeca encostada nele): "o medidor encheu" e "o feixe encostou"
		// viram o mesmo instante, medido no mesmo lugar, e o `Decidir` continua sendo o unico juiz. Com
		// a folga eram dois eventos parecidos e separados por um tile, e era essa fresta que fazia a
		// vitoria ser do MEDIDOR e nao do contato.
		//
		// ============================ E A FOLGA ERA UM DEFEITO GEOMETRICO ============================
		// Um tile e a MEDIDA DA BOCA DO CANO (`BocaDeCano.De` anda um tile a frente do centro do corpo).
		// Entao, quando as MAOS venciam, o ponto de encontro parava a um tile do atirador -- ou seja
		// exatamente EM CIMA da propria cauda do feixe, que enquanto a disputa corre e reescrita como
		// `BocaDeCano.De(dono.Pos, Rumo)`. Cabeca e cauda coincidiam, o feixe ficava com comprimento
		// zero, e no primeiro tique apos a devolucao o ramo "solto e voando" do rastro o matava por
		// `(Pos - Cauda).Length <= passo`. O ataque devolvido morria a 32 px do rosto de quem o disparou,
		// e a bancada acusava isso ha tempos ("o ataque DEVOLVIDO acertou quem o disparou").
		//
		// Tirar a folga tira a coincidencia, mas NAO basta sozinho -- ver `ReassentarCauda`, que e a
		// outra metade do conserto e a que garante que o feixe sempre tenha corpo atras da cabeca.
		// ======================================================================================================
		var d = new DisputaDeKi
		{
			A = a, B = b,
			PontoInicial = ponto, Ponto = ponto,
			SubidaA = subA, SubidaB = subB,
			Altura = ((a.Feixe?.Altitude ?? a.Quem.Altitude) + (b.Feixe?.Altitude ?? b.Quem.Altitude)) * 0.5f,
			Eixo = eixo,
			// ATE A BEIRADA DE CADA CORPO, medido no eixo: o ponto de contato chega no corpo de B quando a
			// frente de A encosta nele. No embate de guarda a unica cabeca e a de A e ela esta ATRAS do
			// ponto -- entao do lado de A a corda para dois raios antes, com a cabeca inteira ainda na
			// frente dele (o `Devolver` a vira e a manda o resto do caminho).
			ParaB = Math.Max(sB - sDentro, 0),
			ParaA = Math.Max(sDentro - sA, 0),
			Zona = a.Quem.Zone.Hash,
			Tipo = tipo,
			VantagemDita = a.Vantagem,   // o `Comeco` logo abaixo conta esta as duas telas
		};

		(a.Nome, b.Nome) = (a.Quem.NomeVisto, b.Quem.NomeVisto);
		_disputas.Add(d);
		_emEmbateDeKi[a.Quem.Id] = d;
		_emEmbateDeKi[b.Quem.Id] = d;

		// AS CABECAS PARAM. `headA.in_beamclash = 1; walk(headA, 0)` -- dali em diante quem manda na
		// posicao delas e o tique da disputa.
		if (a.Feixe != null) a.Feixe.EmEmbate = true;
		if (b.Feixe != null) b.Feixe.EmEmbate = true;

		// AS CABECAS JA NASCEM NO LUGAR, pelo mesmo motivo da cauda la em cima: o tique da disputa so roda
		// depois do dos projeteis, e ate ele rodar as cabecas estariam onde o gatilho as pegou.
		MoverOEncontro(d);

		Comeco(d, a, b);
		Comeco(d, b, a);
		// SO O LADO DAS MAOS PODE SAIR DE LADO (dono, 2026-10-12), e a tela dele precisa do eixo do raio pra dar o
		// passo pela mesma pergunta que o servidor faz -- ver `MandarOEixoDaSaidaDeLado`. Depois do `Comecou`: e ele
		// quem abre o embate na tela.
		if (b.DeMaos) MandarOEixoDaSaidaDeLado(d, b);
		NovaLetra(d, a);
		NovaLetra(d, b);

		string oque = tipo == Protocol.TipoDeEmbate.FeixeContraGuarda
			? $"{b.Quem.NomeVisto} SEGUROU seu ataque com as maos!"
			: $"os ataques de {a.Quem.Name} e {b.Quem.NomeVisto} colidem!";
		Avisar(a.Quem, $"DISPUTA DE KI: {oque} Acerte as letras pra empurrar.");
		Avisar(b.Quem, tipo == Protocol.TipoDeEmbate.FeixeContraGuarda
			? $"voce agarra o ataque de {a.Quem.NomeVisto}! Acerte as letras pra devolve-lo -- ou ande de lado pelas setas pra sair da frente dele."
			: $"DISPUTA DE KI contra {a.Quem.NomeVisto}! Acerte as letras pra empurrar.");

		// O ESTOURO INICIAL, no mundo: o mesmo `createShockwavemisc(center, 3)` do `start()`.
		Estourar(d, forte: true);

		GD.Print($"[server] EMBATE DE KI ({tipo}): {a.Quem.Name} x {b.Quem.Name} "
				 + $"| poder {poderA:0.###e0} x {poderB:0.###e0} | vantagem {a.Vantagem:0.##} x {b.Vantagem:0.##}");
	}

	/// <summary>
	/// O PODER DE UM LADO: o do FEIXE se ele tem um, o das MAOS se nao tem. Ver os dois metodos em
	/// <see cref="EmbateDeKi"/> -- o primeiro e do DM; o segundo e deste port, e se mede contra o feixe que as
	/// maos seguram (<see cref="LadoDeKi.Segura"/>): o dano que ele faria nelas.
	/// </summary>
	private static double PoderDoLado(LadoDeKi l)
		=> l.Feixe?.PoderDeEmbate() ?? EmbateDeKi.PoderDeSegurar(l.Segura!, l.Quem.Combate);

	// =====================================================================
	// A ESFERA COMO LADO DE UMA DISPUTA (dono, 2026-10-13: "beam vs esferas gigantes")
	// =====================================================================
	/// <summary>O ataque deste lado e uma ESFERA (bola ou teleguiado), e nao um raio?</summary>
	private static bool EhEsfera(Projetil? x) => x != null && x.Tipo != TipoDeProjetil.Beam;

	/// <summary>
	/// QUANTO A FRENTE DESTE ATAQUE AVANCA ALEM DO CENTRO DELE, na disputa: o raio pela frente desenhada da cabeca
	/// (`Feixe.AlcanceDaCabeca`), a esfera pelo raio desenhado dela -- uma Genkidama encosta de longe.
	/// </summary>
	private static float FrenteNoEmbate(Projetil x) => EhEsfera(x) ? KiContraKi.RaioDeToque(x) : Feixe.AlcanceDaCabeca(x);

	/// <summary>
	/// A ANCORA DE UM LADO -- de onde o eixo da disputa sai, e ate onde o ataque dele pode ser empurrado de volta.
	/// O raio e as maos: o CORPO de quem os segura. A ESFERA: um ponto ATRAS dela, no rumo de onde ela veio -- ate
	/// quem a jogou, se ele esta la (com o teto de `KiContraKi.TilesDeRecuoDaEsfera`), ou um trecho fixo se nao
	/// esta (ele andou depois de joga-la). E pra esse ponto que a esfera vencida recua.
	/// </summary>
	private static Vec2 AncoraDoLado(LadoDeKi l, Vec2 subida)
	{
		if (!EhEsfera(l.Feixe)) return l.Quem.Pos + subida;

		Projetil esfera = l.Feixe!;
		Vec2 praTras = esfera.Rumo * -1f;
		Vec2 ateODono = l.Quem.Pos - esfera.Pos;
		float atras = ateODono.X * praTras.X + ateODono.Y * praTras.Y;
		float recuo = atras > ZoneCollision.TileSize
			? MathF.Min(atras, (float)KiContraKi.TilesDeRecuoDaEsfera * ZoneCollision.TileSize)
			: (float)KiContraKi.TilesDeRecuoSemDonoAtras * ZoneCollision.TileSize;
		return esfera.Pos + subida + praTras * recuo;
	}

	/// <summary>
	/// ============================ A DISPUTA LE O PODER DE AGORA ============================
	/// Ordem do dono (2026-10-07), com estas palavras: *"em colisao o beam deve usar o bp atual do
	/// usuario, entao se o usuario se transformar ou usar powerup no meio da colisao ele pode virar por
	/// conta do salto de poder"*.
	///
	/// E E O ORIGINAL. O `clash_loop` chama `advantage(A, B)` DENTRO do laco, a cada ciclo
	/// (`BeamClash.dm:176-177`), e ele le `mine.expressedBP` do corpo (`:133`) -- nunca um numero
	/// guardado. O port tinha escrito a conta uma vez, no `Comecar`, com um comentario que chamava isso
	/// de disciplina ("um multiplicador que oscila seria injusto dos dois lados"): era uma divergencia
	/// do port, e ela matava o momento mais conhecido do genero -- o poder que sobe no meio do encontro
	/// e vira o cabo de guerra. A primeira tomada do trailer mediu isso: Kaio-ken x4 aceso perdendo,
	/// vantagem 1,00 depois do grito, derrota.
	///
	/// O QUE SE RELE: o BP. O feixe guarda `expressedBP * wavemult` de quando saiu da mao
	/// (`Projetil.Bp`), e aqui a mesma conta e refeita com o `expressedBP` deste tique. Os `mods` e o
	/// `baseDano` ficam os do tiro -- sao a tecnica, e ela nao muda (ver `EmbateDeKi.PoderDoFeixe`). O
	/// lado das MAOS e relido junto e DEPOIS do feixe que elas seguram: o poder delas e o dano que esse
	/// feixe faria nelas AGORA (`EmbateDeKi.PoderDeSegurar`), com o poder dos dois deste tique.
	///
	/// A FORMA NOVA CUSTA O QUE ELA CUSTA: transformar-se drena Ki, e sem Ki o lado cai (`LadoOk`). O
	/// salto de poder nao e de graca -- e uma aposta, como no original.
	/// ========================================================================================
	/// </summary>
	private static void LerOPoderDeAgora(LadoDeKi a, LadoDeKi b)
	{
		a.Feixe?.LerOPoderDoDono(a.Quem.Ficha.expressedBP);
		b.Feixe?.LerOPoderDoDono(b.Quem.Ficha.expressedBP);
		// (v0.3.2) A GENKIDAMA DISPUTA SO COM O PODER DE AGORA DE QUEM A LANCOU -- as duas linhas de cima; o acumulado nela e o do ACERTO
		// (`Projetil.BpDoAcerto`; dono, 2026-10-16). O defeito injetado e a disputa com o acumulado, a regra que o dono corrigiu.
		if (GenkidamaDisputaComOAcumuladoDeTeste) { a.Feixe?.VoltarAoPoderDoAcerto(); b.Feixe?.VoltarAoPoderDoAcerto(); }

		double poderA = PoderDoLado(a), poderB = PoderDoLado(b);
		a.Vantagem = EmbateDeKi.Vantagem(poderA, poderB);
		b.Vantagem = EmbateDeKi.Vantagem(poderB, poderA);
	}

	/// <summary>DEFEITO INJETADO (`--g12teste`): a Genkidama disputa com o poder ACUMULADO nela, e nao com o de agora de quem a lancou. Falso em jogo, sempre.</summary>
	internal static bool GenkidamaDisputaComOAcumuladoDeTeste;

	/// <summary>Quanto a vantagem tem que mudar (em razao) pra as telas ouvirem de novo: 10%.</summary>
	private const double SaltoQueSeAvisa = 1.10;

	/// <summary>
	/// A FRASE DA TELA ACOMPANHA O PODER. A vantagem viajava so no `Comecou`; com ela viva, quem le
	/// "voce e mais forte" tem que parar de ler isso no instante em que deixou de ser verdade.
	///
	/// SO QUANDO MUDA DE VERDADE (10% de razao): o `expressedBP` respira o tempo todo -- o Ki que a
	/// propria disputa cobra dos dois o mexe a cada ciclo --, e um pacote por respiro seria ruido na
	/// tela e no fio. Um salto de forma ou de aumento de poder passa longe desse piso.
	/// </summary>
	private static void AvisarSeOPoderMudou(DisputaDeKi d)
	{
		double razao = d.A.Vantagem / Math.Max(d.VantagemDita, 1e-9);
		if (razao < SaltoQueSeAvisa && razao > 1 / SaltoQueSeAvisa) return;

		d.VantagemDita = d.A.Vantagem;
		foreach ((LadoDeKi meu, LadoDeKi dele) in new[] { (d.A, d.B), (d.B, d.A) })
		{
			var w = Protocol.Begin(Protocol.S2C.Clash);
			w.Put((byte)Protocol.ClashSub.Poder);
			w.Put((float)meu.Vantagem);
			w.Put((float)dele.Vantagem);
			meu.Quem.Peer?.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
		}
		GD.Print($"[server] EMBATE DE KI: o poder mudou no meio -- {d.A.Quem.Name} x {d.B.Quem.Name} "
				 + $"| vantagem {d.A.Vantagem:0.##} x {d.B.Vantagem:0.##}");
	}

	private static void Comeco(DisputaDeKi d, LadoDeKi meu, LadoDeKi dele)
	{
		var w = Protocol.Begin(Protocol.S2C.Clash);
		w.Put((byte)Protocol.ClashSub.Comecou);
		w.Put((byte)d.Tipo);
		w.Put(meu.Quem.Id);
		w.Put(dele.Quem.Id);
		w.Put((int)(EmbateDeKi.SegundosMaximos * 1000));
		w.Put((float)meu.Vantagem);
		w.Put((float)dele.Vantagem);
		meu.Quem.Peer?.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
	}

	// =====================================================================
	// A LETRA
	// =====================================================================
	/// <summary>
	/// Pede uma letra nova a este lado. NPC nao recebe letra: ele empurra pela taxa do
	/// `side_presses` (ver <see cref="TickDosEmbatesDeKi"/>), que e o que o DM faz.
	/// </summary>
	private void NovaLetra(DisputaDeKi d, LadoDeKi l)
	{
		// ============================ O RESTO DO TIQUE NAO SE PERDE ============================
		// Era `l.Restante = janela`, e o `=` jogava fora o quanto o contador passou de zero dentro do
		// tique -- ate 1/30 s por letra. Com a janela em 0,9 s isso era 3%; com o PISO de 0,3 s (o
		// adiantamento do acerto) vira 11%, e 11% e exatamente a fracao que separa o jogador perfeito
		// do NPC mediano na calibragem do `ApertosPorLetra`. Ou seja: sem esta linha, adiantar a letra
		// deixaria quem acerta TUDO perdendo pra taxa automatica de um NPC qualquer -- o oposto do
		// pedido.
		//
		// O CARREGO E DE UM TIQUE SO. Uma travada do servidor nao pode virar credito acumulado de
		// letras; o que se recupera aqui e o arredondamento, e nao o tempo perdido.
		l.Restante = Math.Max(l.Restante, -Protocol.TickSeconds) + MsPorTecla / 1000.0;
		if (!TemTeclado(l.Quem)) { l.Letra = '\0'; return; }

		l.Letra = SortearLetraDeEmbate();
		MandarTecla(l.Quem, l.Letra, MsPorTecla);
	}

	/// <summary>
	/// O JOGADOR APERTOU UMA LETRA NUMA COLISAO DE KI. Devolve falso quando ele nao esta em nenhuma
	/// -- e ai quem trata e o ZanzoClash (ver <see cref="TeclaDeQualquerEmbate"/>).
	///
	/// O CASTIGO DO ERRO E PLANO, e pelo mesmo motivo escrito no `TeclaDoEmbate` do ZanzoClash: a
	/// vantagem multiplica o que voce CONQUISTA; deixa-la multiplicar o erro puniria o mais forte
	/// mais duro por um chute. Um aperto a menos, sem vantagem.
	/// </summary>
	private bool TeclaDoEmbateDeKi(ServerPlayer p, char c)
	{
		if (!_emEmbateDeKi.TryGetValue(p.Id, out DisputaDeKi? d)) return false;

		LadoDeKi meu = d.A.Quem == p ? d.A : d.B;
		if (meu.Letra == '\0' || meu.Restante <= 0) return true;

		bool acertou = char.ToUpperInvariant(c) == meu.Letra;

		// O PRAZO SEGURA A VEZ, e nao a letra -- a mesma correcao que o ZanzoClash ja pagou: apagar a
		// letra fazia o tique achar que ela ainda valia, e um unico erro deixava o jogador sem nada na
		// tela ate o fim.
		meu.Letra = '\0';

		// ============================ ACERTOU: A PROXIMA JA VEM (O PEDIDO DO DONO) ============================
		// O mesmo adiantamento do ZanzoClash, na moeda deste laco: `Restante` e um CONTADOR de segundos
		// (ver o campo), entao encurtar o prazo ate o piso e tirar dele o que a janela tem alem do piso.
		// O errado espera a janela CHEIA, como la.
		//
		// **E AQUI ELE PAGA DOBRADO**, porque este placar nao e "acertos sobre um numero fixo de
		// letras": e um cabo de guerra continuo que acaba quando o medidor chega na ponta. Mais letras
		// = mais empurrao = vitoria mais cedo, e o encontro pode nem chegar ao prazo
		// (`EmbateDeKi.SegundosMaximos`, hoje 15 s).
		//
		// E POR ISSO A LETRA VALE MENOS: o `ApertosPorLetra` era calibrado pela JANELA (0,9 s), e a
		// promessa dele -- *"jogador perfeito e NPC mediano empatam"* -- e sobre VAZAO, nao sobre
		// letras. Triplicando a vazao sem tocar no valor, quem acerta tudo passaria a ganhar ate de um
		// rival 6x mais forte e a escada de poder inteira (a tabela 1x / 1,75x / 6x que a bancada
		// imprime) iria pro lixo. Calibrado pelo PISO, a conta fecha igual: 1/0,3 letras por segundo
		// vezes o que o NPC mediano rende em 0,3 s da os mesmos 3,2 apertos/s de antes -- so que agora
		// quem responde em 600 ms recebe metade das letras, e ai ser rapido VALE.
		// ====================================================================================================
		double vale = EmbateDeKi.ApertosPorLetra(MsMinimoEntreLetras / 1000.0);
		if (acertou) meu.Restante -= (MsPorTecla - MsMinimoEntreLetras) / 1000.0;
		meu.ApertosPendentes += acertou ? vale : -vale / meu.Vantagem;

		Julgou(p, acertou);
		return true;
	}

	/// <summary>
	/// O ROTEADOR DA TECLA CRUA. Um canal (`C2S.ClashTecla`), dois embates -- e quem sabe em qual
	/// deles o jogador esta e o servidor, que e quem sorteou a letra.
	/// </summary>
	private void TeclaDeQualquerEmbate(ServerPlayer p, char c)
	{
		// A DANCA DA FUSAO E O TERCEIRO CONSUMIDOR DESTE CANAL. Ela vem primeiro porque e a unica
		// que TRAVA o corpo por conta propria (o `Stun` da coreografia): ninguem esta dancando e
		// trocando socos ao mesmo tempo, entao a primeira pergunta e a mais barata de descartar.
		if (TeclaDaDanca(p, c)) return;
		if (!TeclaDoEmbateDeKi(p, c)) TeclaDoEmbate(p, c);
	}

	// =====================================================================
	// O TIQUE
	// =====================================================================
	/// <summary>
	/// O `clash_loop` do DM, a 30 Hz em vez de 5: validade dos dois lados, aluguel de Ki, fisica do
	/// medidor, o encontro que caminha, e a resolucao.
	///
	/// NADA PESADO AQUI: o custo e O(disputas vivas), e uma disputa e um par de pessoas. A varredura
	/// que poderia doer e a do GATILHO, e ela mora no tique do projetil atras de dois portoes (so
	/// cabeca de raio, so quem esta canalizando) -- ver a familia de custo da bancada.
	/// </summary>
	private void TickDosEmbatesDeKi(double dt)
	{
		if (_disputas.Count == 0) return;

		for (int i = _disputas.Count - 1; i >= 0; i--)
		{
			DisputaDeKi d = _disputas[i];
			if (TempoParadoPara(d.A.Quem) || TempoParadoPara(d.B.Quem)) continue;   // (2026-11-05, o pedido 230) o embate espera o tempo voltar
			d.Corridos += dt;

			// ---- OS DOIS LADOS AINDA VALEM? `side_ok` do DM ----
			if (!LadoOk(d.A)) { Resolver(d, d.B, d.A, $"{d.A.Nome} perde a firmeza"); continue; }
			if (!LadoOk(d.B)) { Resolver(d, d.A, d.B, $"{d.B.Nome} perde a firmeza"); continue; }

			// ---- A LETRA VENCEU: outra, sem ponto. O relogio dela e o mesmo `dt` de todo o resto ----
			d.A.Restante -= dt;
			d.B.Restante -= dt;
			if (d.A.Restante <= 0) NovaLetra(d, d.A);
			if (d.B.Restante <= 0) NovaLetra(d, d.B);

			// ---- QUEM NAO TEM TECLADO EMPURRA SOZINHO. `side_presses` pra quem nao tem client ----
			ApertosDeQuemNaoTemTeclado(d.A, dt);
			ApertosDeQuemNaoTemTeclado(d.B, dt);

			// ---- O PODER DE AGORA: `advA = advantage(A, B)` dentro do laco (`BeamClash.dm:176-177`) ----
			if (!EmbateDeKi.VantagemCongeladaDeTeste) LerOPoderDeAgora(d.A, d.B);

			// ---- A FISICA ----
			d.Medidor = EmbateDeKi.Empurrar(d.Medidor, d.A.ApertosPendentes, d.B.ApertosPendentes,
											d.A.Vantagem, d.B.Vantagem, dt);
			d.A.ApertosPendentes = d.B.ApertosPendentes = 0;

			MoverOEncontro(d);

			// ---- O CICLO DE 0,2 s: Ki, placar e estrago ----
			d.AteOCiclo -= dt;
			if (d.AteOCiclo <= 0)
			{
				d.AteOCiclo += EmbateDeKi.SegundosPorCiclo;
				d.Ciclos++;

				// `A.Ki = max(A.Ki - A.MaxKi * BCL_KI_PER_TICK, 0)` -- os DOIS pagam, sempre.
				foreach (LadoDeKi l in new[] { d.A, d.B })
					l.Quem.Ficha.Ki = Math.Max(l.Quem.Ficha.Ki - l.Quem.Ficha.MaxKi * EmbateDeKi.KiPorCiclo * l.Quem.Ficha.FatorDeKiDoEstado, 0);   // (o pedido 220)

				MandarPlacar(d.A.Quem, d.Medidor, 100 - d.Medidor);
				MandarPlacar(d.B.Quem, 100 - d.Medidor, d.Medidor);
				AvisarSeOPoderMudou(d);

				// A DISPUTA E COMBATE: `refresh_combat_tag()` dos dois, pra a tag e a musica de
				// batalha nao cairem no meio de um encontro que pode durar 15 s.
				d.A.Quem.Combate?.EntrarEmCombate();
				d.B.Quem.Combate?.EntrarEmCombate();

				// ~1x por segundo: onda de choque, poeira e o chao pagando o pato -- `fxtick % 5`.
				if (d.Ciclos % 5 == 0) Estourar(d, forte: false);
			}

			// ---- O DESFECHO ----
			switch (EmbateDeKi.Decidir(d.Medidor, d.Corridos))
			{
				case FimDeEmbateDeKi.VenceuA:
					Resolver(d, d.A, d.B, $"o poder de {d.A.Quem.Name} engole a disputa"); break;
				case FimDeEmbateDeKi.VenceuB:
					Resolver(d, d.B, d.A, $"o poder de {d.B.Quem.Name} engole a disputa"); break;
				case FimDeEmbateDeKi.Empate:
					Empatar(d); break;
			}
		}
	}

	/// <summary>
	/// `side_ok(M, H)` (`BeamClash.dm:150`): vivo, de pe, com o feixe na mao e com Ki.
	///
	/// ============================ DA PRA SAIR DO EMBATE, E SAIR E PERDER ============================
	/// A linha `if(!M.beaming) return 0` do DM e a saida: soltar o raio ENCERRA o seu lado, e o
	/// enunciado de la ("o beam de X perde a firmeza") ja diz o que acontece em seguida -- o do outro
	/// avanca. Aqui vale igual, e pro lado das MAOS a saida equivalente e ABAIXAR A GUARDA.
	///
	/// Ou seja: sair e sempre possivel e nunca e de graca. Quem larga leva o feixe do outro, com o
	/// dano cheio da cadeia de ki -- que e o mesmo desfecho de quem disputou e perdeu.
	///
	/// (2026-10-12) O LADO DAS MAOS TEM UMA SEGUNDA SAIDA, e essa nao e perder: o passo atravessado ao raio,
	/// com a guarda erguida. Ela nao passa por aqui -- nenhum lado cai, e a disputa que fecha: ver
	/// <see cref="SairDeLadoDaDisputa"/>.
	/// ==========================================================================================
	/// </summary>
	private bool LadoOk(LadoDeKi l)
	{
		ServerPlayer p = l.Quem;
		if (!_players.ContainsKey(p.Id) || EhCadaver(p) || p.Ficha.KO) return false;
		if (p.Ficha.Ki <= 1) return false;

		if (l.DeMaos) return p.Combate is { Bloqueando: true };

		// A ESFERA so precisa continuar viva: quem a jogou a empurra de onde esta, sem canal nenhum.
		if (EhEsfera(l.Feixe)) return l.Feixe is { Vivo: true };

		// O FEIXE precisa continuar vivo E continuar sendo alimentado pelo dono.
		return l.Feixe is { Vivo: true } && _canais.GetValueOrDefault(p.Id)?.Raio == l.Feixe;
	}

	/// <summary>
	/// `side_presses` pra quem nao tem `client`: a taxa automatica, escalada pela inteligencia
	/// (`BCL_NPC_CPS * (0.5 + intel/100)`).
	///
	/// O JOGADOR NAO PASSA POR AQUI -- ele empurra por letra. E e por construcao que os dois se
	/// medem: uma letra vale o que a taxa de um NPC MEDIANO renderia na CADENCIA MINIMA dela
	/// (`EmbateDeKi.ApertosPorLetra`), que e o ritmo de quem esta jogando no limite. Quem responde
	/// mais devagar recebe menos letras e empurra menos -- e essa e a diferenca inteira.
	/// </summary>
	private void ApertosDeQuemNaoTemTeclado(LadoDeKi l, double dt)
	{
		if (TemTeclado(l.Quem)) return;
		l.ApertosPendentes += EmbateDeKi.ApertosPorSegundo(InteligenciaDoCorpo(l.Quem)) * dt;
	}

	/// <summary>
	/// A INTELIGENCIA DESTE CORPO, 0..100 -- o `N.ai_intelligence` do DM. Quem nao e NPC (um jogador
	/// sem conexao, um clone) fica com a `intel = 50` que o proprio `BeamClash.dm:145` usa de padrao.
	/// </summary>
	private static double InteligenciaDoCorpo(ServerPlayer p)
		=> p.Cerebro is { } c ? Math.Clamp(c.Inteligencia * 100, 0, 100) : EmbateDeKi.InteligenciaPadrao;

	/// <summary>
	/// O ENCONTRO CAMINHA. **NOVO** -- ver `EmbateDeKi.Deslocamento` sobre o que o DM fazia.
	///
	/// A fracao do medidor vira PIXELS contra a folga que sobra ate o corpo de cada um, entao um
	/// encontro que nasceu colado no defensor nao tem pra onde recuar e um que nasceu no meio do campo
	/// tem os dois lados inteiros. As cabecas vao junto: elas nao andam mais sozinhas (`EmEmbate`), e
	/// o rastro de cada uma continua saindo da mao do dono -- entao o raio de quem esta ganhando
	/// ESTICA e o de quem esta perdendo ENCOLHE, sem uma linha de codigo de desenho.
	/// </summary>
	private static void MoverOEncontro(DisputaDeKi d)
	{
		double f = EmbateDeKi.Deslocamento(d.Medidor);
		float px = (float)(f >= 0 ? f * d.ParaB : f * d.ParaA);
		d.Ponto = d.PontoInicial + d.Eixo * px;

		// CADA CABECA A PROPRIA FRENTE ATRAS DO PONTO, do seu lado: as frentes se tocam no encontro e os
		// desenhos nao se sobrepoem -- era o "os beams tao se sobrepondo" do dono (2026-09-07). E a frente
		// e a DESENHADA (folha x escala, 2026-09-23): um raio de 16 px, um Final Flash 128.
		// O PONTO E DESENHADO: cada cabeca volta pro chao descontando a propria subida (ver `DisputaDeKi.SubidaA`).
		bool mesmoPonto = EmbateDeKi.CabecasNoMesmoPontoDeTeste;
		if (d.A.Feixe != null) d.A.Feixe.Pos = d.Ponto - d.Eixo * (mesmoPonto ? 0f : FrenteNoEmbate(d.A.Feixe)) - d.SubidaA;
		if (d.B.Feixe != null) d.B.Feixe.Pos = d.Ponto + d.Eixo * (mesmoPonto ? 0f : FrenteNoEmbate(d.B.Feixe)) - d.SubidaB;
	}

	/// <summary>
	/// O ESTOURO NO PONTO DE ENCONTRO: baque na tela dos dois, chao rachado e, de vez em quando, o
	/// que estiver de pe em volta caindo.
	///
	/// Tudo reusado: `RacharChao` e `Arrasar` sao os mesmos do ZanzoClash e do golpe pesado, e o
	/// `ClashSub.Baque` ja faz o cliente soltar faisca, poeira e tremor (`World.Baque`). Um efeito
	/// novo aqui seria um segundo jeito de dizer "estourou".
	/// </summary>
	private void Estourar(DisputaDeKi d, bool forte)
	{
		double bp = Math.Max(d.A.Quem.Ficha.expressedBP, d.B.Quem.Ficha.expressedBP);
		// O CHAO que racha e o debaixo do encontro; o ESTOURO e desenhado na altura dele (`World.AoBaqueDeEmbate`).
		RacharChao(d.A.Quem.Zone, d.PontoNoChao, bp);
		if (forte || _rng.NextDouble() < ChanceDeQuebrarCenario) Arrasar(d.A.Quem.Zone, d.PontoNoChao);

		var w = Protocol.Begin(Protocol.S2C.Clash);
		w.Put((byte)Protocol.ClashSub.Baque);
		w.PutVec(d.PontoNoChao);
		w.Put(Voo.ParaByte(d.Altura));
		foreach (ServerPlayer o in ZoneList(d.Zona))
			o.Peer?.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
	}

	// =====================================================================
	// O DESFECHO
	// =====================================================================
	/// <summary>
	/// UM LADO ENGOLIU O OUTRO. O `resolve()` + `push_phase()` do DM, e aqui os dois sao a MESMA
	/// coisa: o feixe vencedor e simplesmente SOLTO com o rumo do perdedor e uma velocidade de
	/// empurrao, e quem o leva ate o corpo e o tique de projetil de sempre.
	///
	/// ============================ POR QUE NAO HA UM LACO DE EMPURRAO ============================
	/// No DM o `push_phase` e um `while` proprio que anda tile a tile, engole os segmentos do
	/// perdedor, move o orbe e no fim devolve a cabeca ao `walk` normal -- 60 linhas que existem
	/// porque la o beam e um TREM de objetos e alguem precisa apagar os vagoes.
	///
	/// Aqui o feixe e um objeto so (camada 1), o rastro do perdedor morre com ele, e "avancar ate
	/// acertar" ja e exatamente o que <c>AndarProjetil</c> faz. Entao o empurrao e: destrava a cabeca,
	/// aponta pro perdedor, poe a velocidade do `BCL_PUSH_STEP` (0,2 s por tile -- mais lenta que o
	/// voo normal do raio, e e isso que faz a cena durar) e renova o alcance com o `BCL_PUSH_MAX`
	/// (*"alcance renovado: o empurrao nao morre por distancia no meio"*). O impacto sai pelo
	/// `Acertar`, com a cadeia de dano de ki e o membro sorteado, como qualquer outro tiro.
	/// ======================================================================================
	/// </summary>
	private void Resolver(DisputaDeKi d, LadoDeKi venc, LadoDeKi perd, string motivo)
	{
		Fechar(d);

		Projetil? hV = venc.Feixe;
		Projetil? hP = perd.Feixe;

		// O CANAL DO PERDEDOR CAI NOS DOIS CASOS -- `L.beaming = 0; L.stopbeaming()`.
		if (_canais.TryGetValue(perd.Quem.Id, out CanalDeKi? cp) && (hP == null || cp.Raio == hP))
			FecharCanal(perd.Quem.Id, cp, "seu ataque foi ENGOLIDO!");

		if (hV != null)
		{
			// ============================ FEIXE CONTRA FEIXE: O DO PERDEDOR MORRE ============================
			// E o `push_phase` do DM engolindo os segmentos do perdedor, resumido a uma linha porque
			// aqui o feixe e um objeto so.
			//
			// ESTA MORTE MORA DENTRO DESTE `if`, e ja morou fora. Fora, ela acontecia TAMBEM quando
			// quem vencia eram as MAOS -- e o ramo de baixo entao "devolvia" um feixe que ja estava
			// morto: o ataque mudava de dono, virava, e sumia no tique seguinte sem tocar em ninguem.
			// A bancada pegou isso com a unica afirmacao que podia pegar ("o ataque DEVOLVIDO acertou
			// quem o disparou"), porque todo o RESTO da cena estava certo.
			// ============================================================================================
			if (hP != null)
			{
				hP.EmEmbate = false;
				hP.JaDisputou = true;
				if (EhEsfera(hP) && hP.EstouraSempreQueAcaba)
				{
					// (2026-10-13) A ESFERA VENCIDA VOLTA PRA QUEM A JOGOU E ESTOURA NELE. O encontro a empurrou ate a
					// ancora dela (o ponto atras, ate o dono): ali ela muda de lado -- passa a ser de quem venceu,
					// como o feixe devolvido pelas maos -- e faz o estouro grande, com a cratera e o dano em area.
					// Quem a jogou esta no raio dele, e ja nao e o dono.
					TrocarDeLado(hP, venc.Quem, perd.Quem);
					ExplodirOndeAcabou(hP, ZoneList(d.Zona), venc.Quem.Zone, Espaco.EhPlaneta(venc.Quem.Zone));
				}
				else
				{
					hP.Vivo = false;
					hP.Fim = FimDeProjetil.Defletido;
				}
			}

			hV.EmEmbate = false;
			hV.JaDisputou = true;

			// `hW.BP = W.expressedBP * max(hW.wavemultipl,1)` (`BeamClash.dm:275`) -- a cabeca vencedora
			// carrega o poder de AGORA do dono, e nao o do instante em que o tiro saiu. Quem se
			// transformou no meio da disputa acerta com a forma nova.
			//
			// O `wavemultipl` FALTAVA AQUI (a linha era so o `expressedBP`): o tiro nao guardava o
			// multiplicador, e um Final Flash que vencesse a disputa chegava no perdedor com 1x em vez
			// dos 4x dele. O campo nasceu junto com a releitura de poder (`Projetil.MultDeOnda`).
			hV.Bp = venc.Quem.Ficha.expressedBP * Math.Max(hV.MultDeOnda, 1);
			// (v0.3.2) ...MENOS QUEM FERE COM OUTRO PODER: a Genkidama disputou com o de agora do dono e acerta com o ACUMULADO nela (dono,
			// 2026-10-16) -- ver `Projetil.BpDoAcerto`.
			hV.VoltarAoPoderDoAcerto();

			// O RUMO E PRO CORPO DO PERDEDOR, e nao o rumo original.
			Vec2 ate = perd.Quem.Pos - hV.Pos;
			if (ate.LengthSquared > 1e-4f) hV.Rumo = ate.Normalized();

			RenovarParaOEmpurrao(hV);
		}
		// O DEFENSOR VENCEU DE MAOS LIMPAS: o feixe do agressor nao morre -- ele VIRA e volta.
		else if (hP != null) Devolver(hP, venc.Quem, perd.Quem);

		Anunciar(d, venc.Quem.Id, perd.Quem.Id);
		Avisar(venc.Quem, $"voce VENCE a disputa ({motivo}) -- seu ataque avanca!");
		Avisar(perd.Quem, "seu ataque esta sendo EMPURRADO DE VOLTA!!");
		foreach (ServerPlayer o in ZoneList(d.Zona))
			if (o != venc.Quem && o != perd.Quem)
				Avisar(o, $"{venc.Nome} vence a disputa de ki contra {perd.Nome}.");

		GD.Print($"[server] EMBATE DE KI acabou: {venc.Quem.Name} vence {perd.Quem.Name} ({motivo}) "
				 + $"| medidor {d.Medidor:0.#} | {d.Corridos:0.#}s");

		// (2026-10-19) E SE QUEM PERDEU ERA O CELL COM O KAMEHAMEHA QUE IA EXPLODIR A TERRA, ele morre ali -- `GameServer.TorneioDoCell.cs`.
		KamehamehaDoCellPerdeu(perd.Quem, venc.Quem, venc.Nome);
	}

	/// <summary>
	/// O FEIXE MUDA DE DONO -- e ele so acontece quando quem venceu estava de MAOS LIMPAS.
	///
	/// ============================ UM DEFEITO DO DM, CONSERTADO E ANOTADO ============================
	/// La a reflexao de um raio (`objects.dm:373-390`) tira o canal do atirador e manda o raio andar
	/// na direcao do defensor -- mas NAO troca o `proprietor`. Como `avoidusr = 1` faz o `Bump`
	/// ignorar o proprio dono (`if(M != proprietor || !avoidusr)`), o raio refletido atravessa quem
	/// atirou e vai bater na paisagem. A "reflexao" do original nao acerta ninguem.
	///
	/// Aqui o feixe passa a ser do defensor: e o que faz o `avoidusr` proteger a pessoa certa, e e a
	/// unica forma de o funil de derrota (`ResolverDesfecho` -> Zenkai, luto, raiva) creditar quem de
	/// fato venceu o encontro. Sem isso, "voce devolveu o Kamehameha" seria uma frase sem dano.
	/// ==========================================================================================
	/// </summary>
	private void Devolver(Projetil p, ServerPlayer novoDono, ServerPlayer alvo)
	{
		p.EmEmbate = false;
		p.JaDisputou = true;
		p.Canalizando = false;   // ninguem o alimenta mais: o rastro passa a voar solto
		TrocarDeLado(p, novoDono, alvo);
		RenovarParaOEmpurrao(p);
	}

	/// <summary>
	/// O TIRO PASSA A SER DE <paramref name="novoDono"/> E VAI EM <paramref name="alvo"/>: dono, poder,
	/// letalidade, nome e rumo -- e a agressao, porque quem devolve e quem esta batendo agora.
	///
	/// E a metade do <see cref="Devolver"/> que nao e do EMBATE. A outra metade (o `RenovarParaOEmpurrao`,
	/// que poe o tiro no passo lento de 0,2 s por tile da cena de disputa) fica la; o parry de ki
	/// (`GameServer.ParryDeKi.cs`) devolve a bola na velocidade com que ela veio, e por isso chama so esta.
	/// </summary>
	private void TrocarDeLado(Projetil p, ServerPlayer novoDono, ServerPlayer alvo)
	{
		p.Dono = novoDono.Id;
		p.Bp = novoDono.Ficha.expressedBP;
		p.BpDoAcerto = 0;   // (v0.3.2) a Genkidama devolvida e de quem a devolveu, com o poder DELE (a regra de todo devolvido)
		p.Letal = novoDono.Combate?.Letal ?? p.Letal;
		p.Nome = $"{p.Nome} (devolvido)";

		// ============================ O RUMO NAO PODE DEPENDER DA DISTANCIA ============================
		// Era so `ate = alvo.Pos - p.Pos; if (longo o bastante) Rumo = ate.Normalized()`, e isso morria
		// justamente no caso que importa: quem venceu de maos limpas empurrou o encontro ate o CORPO do
		// atirador (sem a `folga`, ate exatamente em cima dele), entao `ate` e o vetor NULO e o `if`
		// falhava -- deixando o feixe apontado pro lado de onde ele veio. Um ataque "devolvido" que sai
		// voando pra longe do alvo.
		//
		// O VETOR NULO E A RESPOSTA CERTA, e nao um caso degenerado: se a cabeca ja esta em cima do
		// corpo dele, o rumo pra ele e simplesmente o INVERSO do rumo com que o tiro chegou. Por isso a
		// inversao e a base e a mira so corrige quando ha o que corrigir -- e nao o contrario.
		// ==============================================================================================
		p.Rumo = p.Rumo * -1f;   // `Vec2` nao tem menos unario
		Vec2 ate = alvo.Pos - p.Pos;
		if (ate.LengthSquared > 1e-4f) p.Rumo = ate.Normalized();
		// A VOLTA E UM DISPARO NOVO: o leque do teleguiado (`Teleguiado.DesvioMaximoEmGraus`) passa a contar
		// deste rumo -- preso ao da ida, a bola devolvida nem conseguiria virar pra quem a atirou.
		p.RumoDaSaida = p.Rumo;

		// QUEM DEVOLVE E O AGRESSOR: sem esta linha, matar alguem com o proprio ataque dele nao
		// contaria como briga entre os dois.
		MarcarAgressao(alvo, novoDono);
	}

	/// <summary>
	/// O FEIXE VENCEDOR VAI CUMPRIR O EMPURRAO -- velocidade, alcance e PRAZO renovados.
	///
	/// ============================ AS TRES SAO A MESMA IDEIA ============================
	/// A velocidade e o `BCL_PUSH_STEP` (0,2 s por tile no DM: a METADE do voo normal de um raio, e e o
	/// que faz a cena durar -- aqui, a metade do voo de ca). O alcance e o `BCL_PUSH_MAX`, com a linha do DM junto -- *"alcance
	/// renovado: o empurrao nao morre por distancia no meio"* (`BeamClash.dm:308`).
	///
	/// E O PRAZO PELO MESMO ARGUMENTO. O `Burnout` sao 5 s desde o disparo; um feixe que passou 18 s
	/// numa disputa e venceu chegaria ao perdedor com o cronometro estourado e se apagaria a um tile
	/// do rosto dele. O DM nao tem este problema porque la a cabeca do raio e RECRIADA a cada 0,2 s
	/// pelo dono; aqui ela e um objeto so (camada 1), e renovar o prazo e o equivalente exato.
	/// ==============================================================================
	/// </summary>
	private static void RenovarParaOEmpurrao(Projetil p)
	{
		// NA PRESSA DOS RAIOS (dono, 2026-10-08): o `BCL_PUSH_STEP` e o DOBRO do passo de um raio comum no DM
		// (0,2 s por tile contra 0,1), e continua sendo o dobro aqui -- o empurrao nao pode ter ficado pra tras
		// enquanto o raio que o alimenta dobrava de velocidade.
		// (a ESFERA que venceu segue no passo DELA: o passo do empurrao e o de um raio, e ela nao e um)
		if (p.Tipo == TipoDeProjetil.Beam)
		{
			p.SegundosPorTile = EmbateDeKi.SegundosPorTileDoEmpurrao / Projetil.PressaDeRaio;
			p.Pressa = Projetil.PressaDeRaio;
		}
		p.Distancia = Math.Max(p.Distancia, EmbateDeKi.TilesDoEmpurrao);
		p.MaxDistancia = Math.Max(p.MaxDistancia, p.Distancia);
		p.VidaRestante = Math.Max(p.VidaRestante, Projetil.SegundosDeBurnout);
		ReassentarCauda(p);
	}

	/// <summary>
	/// O FEIXE PRECISA DE CORPO ATRAS DA CABECA -- e a segunda metade do conserto da `folga` (ver o
	/// bloco no <see cref="Comecar"/>).
	///
	/// ============================ O RASTRO TEM DOIS DONOS, E SO UM DELES E O TIQUE ============================
	/// Enquanto alguem ALIMENTA o feixe, a cauda dele nao e um estado: e uma leitura da mao do dono,
	/// reescrita todo quadro como `BocaDeCano.De(dono.Pos, Rumo)` (`GameServer.Projeteis.cs:885`).
	/// Nada aqui deve tocar nela nesse caso -- por isso o `Canalizando` na porta.
	///
	/// Quando o canal CAI, a cauda deixa de ter quem a escreva e vira estado de verdade: o ramo "solto
	/// e voando" do rastro passa a arrasta-la atras da cabeca, e o primeiro que ele faz e perguntar se
	/// ela ja alcancou (`(Pos - Cauda).Length <= passo` -> `Matar(Cessou)`). Um feixe que troca de dono
	/// no exato ponto onde a cauda dele estava chega nessa pergunta com comprimento ZERO e morre no
	/// primeiro quadro, sem tocar em ninguem -- que era o defeito medido do ataque devolvido.
	///
	/// Entao ao soltar o feixe a gente ASSENTA a cauda atras dele, no rumo novo. O comprimento minimo e
	/// um tile: um feixe empurrado ate o corpo do inimigo esta COMPRIMIDO a quase nada (e por isso que
	/// a conta degenerava), e um tile e o menor pedaco que ainda se desenha e ainda sobrevive a
	/// pergunta acima. Quem ja tinha corpo maior que isso o mantem.
	/// =========================================================================================================
	/// </summary>
	private static void ReassentarCauda(Projetil p)
	{
		if (p.Canalizando) return;   // a cauda e a mao do dono; quem manda nela e o tique do rastro

		float tinha = (p.Pos - p.Cauda).Length;
		p.Cauda = p.Pos - p.Rumo * Math.Max(tinha, ZoneCollision.TileSize);
	}

	/// <summary>
	/// EMPATE NO PRAZO: `draw()` -- os dois feixes explodem no meio e os dois perdem o canal.
	///
	/// Ele existe pra que 15 segundos de disputa parelha nao terminem com um vencedor sorteado. A
	/// faixa e estreita de proposito (5 pontos de 100): fora dela, quem estava na frente leva.
	/// </summary>
	private void Empatar(DisputaDeKi d)
	{
		Fechar(d);

		// AS CABECAS, GUARDADAS ANTES DE MORREREM: e delas que sai o `strength` de cada estouro. No
		// embate de guarda ha uma so, e o `draw()` do DM concorda -- ele chama `explode()` em cada
		// cabeca QUE EXISTE, e as maos nao sao uma cabeca.
		var cabecas = new List<Projetil>();
		if (d.A.Feixe != null) cabecas.Add(d.A.Feixe);
		if (d.B.Feixe != null) cabecas.Add(d.B.Feixe);

		foreach (LadoDeKi l in new[] { d.A, d.B })
		{
			if (l.Feixe != null)
			{
				l.Feixe.EmEmbate = false;
				l.Feixe.JaDisputou = true;
				l.Feixe.VoltarAoPoderDoAcerto();   // (v0.3.2) o estouro e um acerto: a Genkidama estoura com o acumulado (`Projetil.BpDoAcerto`)
				l.Feixe.Vivo = false;
				l.Feixe.Fim = FimDeProjetil.Acertou;   // estouro, e nao "apagou": houve impacto
			}
			if (_canais.TryGetValue(l.Quem.Id, out CanalDeKi? c)) FecharCanal(l.Quem.Id, c, null);
			Avisar(l.Quem, "os dois ataques explodem em pe de igualdade!");
		}

		Estourar(d, forte: true);
		OndaDeChoqueDoEmpate(d, cabecas);
		Anunciar(d, 0, 0);   // os dois zerados = empate. Ver `Protocol.ClashSub.Acabou`.
		GD.Print($"[server] EMBATE DE KI: EMPATE em {d.Corridos:0.#}s (medidor {d.Medidor:0.#})");

		// (2026-10-19) ...e o Kamehameha do Cell que empata nao explode a Terra: ele carrega outro -- `GameServer.TorneioDoCell.cs`.
		KamehamehaDoCellEmpatou(d.A.Quem, d.B.Quem);
	}

	/// <summary>
	/// A ONDA DE CHOQUE DO EMPATE: os dois levam DANO e sao JOGADOS PRA TRAS.
	///
	/// ============================ ISTO E PORTE, E FALTAVA METADE DELE ============================
	/// O `draw()` do DM (`BeamClash.dm:355-379`) faz tres coisas: `createShockwavemisc`,
	/// `createDustmisc` e **`spawn headA.explode()` / `spawn headB.explode()`**. O port tinha as duas
	/// primeiras (e o <see cref="Estourar"/> ate as melhora, rachando o chao e derrubando cenario) e
	/// nao tinha a terceira -- entao 15 segundos de disputa parelha terminavam com um efeito bonito e
	/// **nenhuma consequencia**: ninguem perdia um ponto de vida, ninguem saia do lugar.
	///
	/// A terceira e uma cadeia inteira, e ela ja estava toda escrita no original:
	/// `explode()` (`misc.dm:1-11`) -> `spawnExplosion(loc, null, BP, max(1,round(log(8,BP)/2)))` ->
	/// `/obj/explosions` (`explosions.dm:4-46`, **`harmful = 1` por padrao**) -> `Ticker()` ->
	/// `explosion()` -> `explosion_M_throw` (`explosions.dm:154-177`), que faz `M.SpreadDamage(dmg)` e
	/// escreve `kbpow`/`kbdir`/`kbdur` + `AddEffect(/effect/knockback)` em todo mob no raio.
	///
	/// Ou seja o pedido do dono -- *"acontece uma EXPLOSAO, e AMBOS os jogadores sofrem um DANO e sao
	/// JOGADOS PRA TRAS pela ONDA DE CHOQUE"* -- nao e desenho novo em nada exceto no piso do arremesso
	/// (ver <see cref="EmbateDeKi.TiquesDeArremessoDoEstouro"/>) e no dano deixar de ser zero (ver
	/// <see cref="EmbateDeKi.DanoDoEstouro"/>, que conta o bug do `DamageCalc` sem `basedamage`).
	/// =============================================================================================
	///
	/// ============================ NADA AQUI E FORMULA NOVA ============================
	/// O dano cheio e a cadeia de ki de sempre (<see cref="DanoDeKi.Final"/>), a mesma que o
	/// `Acertar` cobra quando o feixe encosta em alguem -- a explosao so a ATENUA. Ele entra pelo
	/// <see cref="EspalharDanoG3"/>, que e o `SpreadDamage` do DM: o MESMO valor em cada membro, em vez
	/// do membro sorteado do soco. E o arremesso e o <see cref="Arremessar"/>, a porta unica do
	/// `AddEffect(/effect/knockback)`. Escrever qualquer um dos tres de novo aqui seria a segunda
	/// resposta pra uma pergunta que ja tem dona.
	/// =================================================================================
	/// </summary>
	private void OndaDeChoqueDoEmpate(DisputaDeKi d, List<Projetil> cabecas)
	{
		if (cabecas.Count == 0) return;

		// ---- QUEM A ONDA PEGA ----
		// OS DOIS DUELISTAS SEMPRE, e este e o unico ponto em que me afasto do raio do original. La o
		// `explosion_M_throw` so alcanca quem esta dentro de `log(8,BP)/2` tiles do centro, e num
		// empate o centro fica entre os dois corpos -- entao com feixes de BP baixo a explosao podia
		// nao alcancar NENHUM dos dois, e o desfecho que o dono descreveu ("ambos sofrem dano e sao
		// jogados pra tras") simplesmente nao aconteceria. Eles nao sao transeuntes: sao as duas
		// pessoas segurando o que explodiu.
		var vitimas = new List<ServerPlayer>();
		void Juntar(ServerPlayer p)
		{
			if (EhCadaver(p) || p.Combate is not { Intocavel: false }) return;
			if (!vitimas.Contains(p)) vitimas.Add(p);
		}
		Juntar(d.A.Quem);
		Juntar(d.B.Quem);

		// ---- E QUEM ESTAVA POR PERTO, esse sim pelo raio do original ----
		double maiorRaio = 0;
		foreach (Projetil h in cabecas) maiorRaio = Math.Max(maiorRaio, EmbateDeKi.TilesDoEstouro(h.Bp));
		foreach (ServerPlayer o in ZoneList(d.Zona))
		{
			if (o == d.A.Quem || o == d.B.Quem) continue;
			if (Vec2.Distance(o.Pos, d.PontoNoChao) / ZoneCollision.TileSize > maiorRaio) continue;
			Juntar(o);
		}

		// ---- O DANO, uma explosao de cada vez (e o `spawn headA.explode()` + `spawn headB.explode()`) ----
		foreach (Projetil h in cabecas)
		{
			double raio = EmbateDeKi.TilesDoEstouro(h.Bp);

			ServerPlayer dono = h == d.A.Feixe ? d.A.Quem : d.B.Quem;

			foreach (ServerPlayer v in vitimas)
			{
				CombatState? cv = v.Combate;
				if (cv == null) continue;

				bool duelista = v == d.A.Quem || v == d.B.Quem;
				double dist = Math.Max(Vec2.Distance(v.Pos, d.PontoNoChao) / ZoneCollision.TileSize, 1);
				if (!duelista && dist > raio) continue;

				// ============================ CADA CABECA PEGA TODO MUNDO, INCLUSIVE O PROPRIO DONO ============================
				// A tentacao era pular o dono ("ninguem se machuca com o proprio ataque"), e ela quebra
				// justamente o caso do dono do JOGO: no embate contra a GUARDA existe UMA cabeca so,
				// entao pular o dono dela deixaria o atirador sem arranhao e o pedido diz *"AMBOS os
				// jogadores sofrem um DANO"*. O DM tambem nao pula: `spawnExplosion` recebe `null` como
				// dono e o `explosion_M_throw` varre o bloco inteiro.
				//
				// O ALGOZ, PORE'M, E SEMPRE O OUTRO DUELISTA -- e aqui sim me afasto do original, de
				// proposito. O funil de derrota (`EspalharDanoG3` -> Zenkai, luto, raiva) precisa de um
				// nome, e "morreu da propria explosao" seria uma leitura errada do que aconteceu: a
				// explosao e o produto dos DOIS feixes se anulando. Quem nao e duelista fica com o dono
				// da cabeca que o pegou, que e o unico responsavel plausivel por um transeunte.
				// ==========================================================================================================
				ServerPlayer autor = v == d.A.Quem ? d.B.Quem
								   : v == d.B.Quem ? d.A.Quem
								   : dono;

				double cheio = DanoDeKi.Final(h.ModsAgora(), h.BaseDano, h.MaxDano, h.Bp,
											  cv, cv.Bloqueando, h.Fisico);
				EspalharDanoG3(v, autor, EmbateDeKi.DanoDoEstouro(cheio, dist), letal: h.Letal, porKi: !h.Fisico);
			}
		}

		// ---- O ARREMESSO, UMA VEZ POR CORPO ----
		// Duas explosoes no mesmo instante nao jogam ninguem duas vezes: no DM a segunda so
		// sobrescreveria `kbpow`/`kbdur` da primeira, entao o que vale e a MAIS FORTE. O rumo e pra
		// LONGE do ponto de encontro (o `throw_dir` de la), que e literalmente "jogados pra tras".
		double forca = 0;
		foreach (Projetil h in cabecas) forca = Math.Max(forca, h.Bp);

		foreach (ServerPlayer v in vitimas)
		{
			if (EhCadaver(v)) continue;   // quem a onda ja matou nao voa: o corpo fica (o fantasma de pe voa)

			Vec2 fora = v.Pos - d.PontoNoChao;
			fora = fora.LengthSquared > 1e-4f ? fora.Normalized() : d.Eixo;

			int tiques = EmbateDeKi.TiquesDeArremessoDoEstouro(
				forca, v.Ficha, teto => 1 + _rng.NextDouble() * Math.Max(teto - 1, 0));
			Arremessar(v, fora, forca, tiques);
			Avisar(v, "a ONDA DE CHOQUE te joga pra tras!");
		}

		GD.Print($"[server] EMBATE DE KI: a onda de choque do empate pegou {vitimas.Count} "
				 + $"{(vitimas.Count == 1 ? "corpo" : "corpos")} (forca {forca:0.###e0})");
	}

	/// <summary>Tira a disputa das duas listas. So isso -- o que acontece com os feixes e de quem chamou.</summary>
	private void Fechar(DisputaDeKi d)
	{
		_emEmbateDeKi.Remove(d.A.Quem.Id);
		_emEmbateDeKi.Remove(d.B.Quem.Id);
		_disputas.Remove(d);
	}

	/// <summary>
	/// O FIM, PRA OS DOIS -- e so pra eles. Era um anuncio de ZONA, e o motivo de ter deixado de ser
	/// esta escrito no `Terminar` do ZanzoClash: com dois embates correndo na mesma zona, o fim de um
	/// derrubava o `EmClash` (e o silencio dos atalhos) e fechava a tela do OUTRO.
	///
	/// Aqui doia mais que la: esta disputa dura ate 15 s, entao ela e justamente a que costuma estar
	/// de pe quando um ZanzoClash de 3 s comeca e acaba ao lado.
	/// </summary>
	private void Anunciar(DisputaDeKi d, int venc, int perd)
	{
		Acabou(d.A.Quem, venc, perd);
		Acabou(d.B.Quem, venc, perd);
	}

	// =====================================================================
	// A SAIDA DE LADO (dono, 2026-10-12)
	// =====================================================================
	/// <summary>
	/// O OUVIDO DA BANCADA (`--embatekiteste`, familia 14): o fim de embate e o eixo da saida de lado que sairam pelo
	/// `S2C.Clash` enquanto ela escuta -- pra quem (o id) e o fio. Nulo fora da bancada, o molde do `EscutaDeBlocos`:
	/// os corpos forjados nao tem `Peer`, e sem isto "os dois ouviram o fim" nao teria onde ser lido.
	/// </summary>
	internal static List<(int Para, byte[] Fio)>? EscutaDeEmbates;

	/// <summary>
	/// "VOCE SEGURA ESTE RAIO COM AS MAOS, E PODE SAIR DE LADO": o eixo dele, pro lado das maos de uma disputa de
	/// guarda (`Protocol.ClashSub.SaidaDeLado`). PESSOAL: quem atira nao tem pra onde sair -- o que o planta e o
	/// proprio raio (`EnraizadoPorKi`), e nao a disputa.
	///
	/// O EIXO VIAJA, em vez de a tela deduzi-lo de onde ve os dois corpos, porque e por ELE que as duas pontas
	/// respondem "este passo e atravessado?" (`KiContraCorpo.PassoAtravessado`). O corpo de quem atira chega na tela
	/// interpolado, um tique atras; um eixo deduzido dali discordaria deste por uma fracao de grau, e na beira dos 30
	/// graus o passo que a tela da e o servidor recusa e uma correcao de posicao por pacote.
	/// </summary>
	private static void MandarOEixoDaSaidaDeLado(DisputaDeKi d, LadoDeKi maos)
	{
		var w = Protocol.Begin(Protocol.S2C.Clash);
		w.Put((byte)Protocol.ClashSub.SaidaDeLado);
		w.PutVec(d.Eixo);
		EscutaDeEmbates?.Add((maos.Quem.Id, w.CopyData()));
		maos.Quem.Peer?.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
	}

	/// <summary>
	/// ============================ QUEM SEGURA O RAIO SAI DE LADO, E NINGUEM VENCE (dono, 2026-10-12) ============================
	/// *"se o defensor for mais forte ele pode tentar se mover pros lados e sair da frente do ataque de ki enquanto
	/// defende com a guarda e ele n é arrastado pelo ki"*. A regra, os numeros e os botoes moram no `KiContraCorpo`
	/// (`PassoAtravessado`, `SegundosPraSairDeLado`); aqui e o que ela faz ao mundo.
	///
	/// CHAMADO DO `AplicarInput`, ANTES DO `PodeMexerOCorpo`: a disputa e uma das recusas daquela porta, e depois dela
	/// nao sobra pacote pra ler -- a mesma razao do `DebatendoSe` de quem esta agarrado. Devolve verdadeiro quando a
	/// disputa fechou; dali o pacote segue pela validacao de sempre, e o passo e dado ou nao pelo que ela disser.
	///
	/// QUEM PODE: so o lado das MAOS de uma disputa de guarda. Quem e mais fraco que o raio nem chega aqui -- ele nao
	/// segura nada, e levado (`Acertar`, passo 3b) --, e quem atira esta plantado pelo proprio raio. E so quem ANDARIA
	/// se nao fosse a disputa: paralisado, prensado pela gravidade ou sem as pernas, o passo nao existe, e fechar a
	/// disputa por um passo que nao existe seria ganhar o prazo parado.
	///
	/// O QUE ACONTECE:
	///   * a disputa fecha SEM VENCEDOR (<see cref="Fechar"/>): ninguem leva nada, o canal de quem atira continua de
	///     pe e a guarda de quem saiu continua erguida;
	///   * o raio SEGUE VIAGEM de onde o encontro estava, na velocidade dele (e nao na do empurrao de quem vence), e
	///     nao disputa guarda de novo -- `Projetil.JaDisputou`, a regra de sempre: um embate de guarda por feixe;
	///   * quem saiu fica FORA DA LINHA dele por um prazo (`Projetil.SoltarDeLado`): a cabeca estava encostada nas maos
	///     dele, e sem isto sair seria apanhar no mesmo tique;
	///   * as duas telas ouvem o fim (<see cref="Anunciar"/>): sem vencedor, e com quem saiu no lugar do perdedor -- a
	///     terceira leitura do `Protocol.ClashSub.Acabou`.
	/// =================================================================================================================================
	/// </summary>
	private bool SairDeLadoDaDisputa(ServerPlayer pl, Vec2 pedido)
	{
		if (KiContraCorpo.SemSaidaDeLadoDeTeste) return false;
		if (!_emEmbateDeKi.TryGetValue(pl.Id, out DisputaDeKi? d)) return false;

		LadoDeKi maos = d.A.Quem == pl ? d.A : d.B;
		LadoDeKi atira = maos == d.A ? d.B : d.A;
		if (!maos.DeMaos || atira.Feixe is not { } raio) return false;
		if (!KiContraCorpo.PassoAtravessado(pedido - pl.Pos, d.Eixo)) return false;

		// SO SAI QUEM ANDARIA. A pergunta e a de sempre (`PodeMexerOCorpo`), feita com a disputa fora da frente dela:
		// escrever aqui as outras recusas daquela porta seria a segunda lista, que um dia discorda da primeira.
		_emEmbateDeKi.Remove(pl.Id);
		bool andaria = PodeMexerOCorpo(pl) && !SemAsRedeas(pl);
		_emEmbateDeKi[pl.Id] = d;
		if (!andaria) return false;

		Fechar(d);
		raio.EmEmbate = false;
		raio.JaDisputou = true;
		raio.VoltarAoPoderDoAcerto();   // (v0.3.2) a Genkidama segue viagem com o acumulado (`Projetil.BpDoAcerto`)

		double prazo = KiContraCorpo.SaidaDeLadoSemPrazoDeTeste
			? 0
			: KiContraCorpo.SegundosPraSairDeLado(KiContraCorpo.LarguraPraSairDeCima(raio), MoveRules.SpeedPx(pl.SpeedStat));
		if (prazo > 0) raio.SoltarDeLado(pl.Id, prazo);

		Anunciar(d, 0, pl.Id);   // sem vencedor, e quem saiu no lugar do perdedor. Ver `Protocol.ClashSub.Acabou`.
		Avisar(pl, $"voce sai da frente do ataque de {atira.Quem.NomeVisto} sem baixar a guarda.");
		Avisar(atira.Quem, $"{pl.NomeVisto} saiu da frente: seu ataque segue viagem.");

		GD.Print($"[server] EMBATE DE KI: {pl.Name} SAIU DE LADO da disputa de guarda com {atira.Quem.Name} (sem vencedor) "
				 + $"| medidor {d.Medidor:0.#} | {d.Corridos:0.#}s | fora da linha do raio por {prazo:0.##}s");
		return true;
	}

	/// <summary>
	/// SOLTA QUEM ESTAVA NUMA DISPUTA -- pra quem caiu do jogo, morreu ou trocou de planeta.
	/// Chamado do mesmo lugar que o <c>SoltarDoEmbate</c> do ZanzoClash.
	/// </summary>
	private void SoltarDoEmbateDeKi(int id)
	{
		if (!_emEmbateDeKi.TryGetValue(id, out DisputaDeKi? d)) return;

		LadoDeKi quemSaiu = d.A.Quem.Id == id ? d.A : d.B;
		LadoDeKi oOutro = quemSaiu == d.A ? d.B : d.A;
		Resolver(d, oOutro, quemSaiu, $"{quemSaiu.Nome} sai do encontro");
	}

	// =====================================================================
	// A IA: O CONTRA-FEIXE
	// =====================================================================
	/// <summary>DEFEITO INJETADO (bancada `--torneioteste`, secao 4): o reflexo volta a responder feixe na area de espera do torneio.</summary>
	internal static bool ContraFeixeNaEsperaDeTeste;

	/// <summary>
	/// HA UM FEIXE INIMIGO VINDO NA MINHA DIRECAO? `bcl_incoming_beam` (`BeamClash.dm:399`).
	///
	/// A geometria e a de la: cabeca de raio dentro de <c>TilesDeFaro</c>, de outro dono, e vindo
	/// PRA CIMA de mim (o rumo dela dentro de 45 graus da direcao que aponta pra mim). Um raio que
	/// passa de lado nao e ameaca, e responder a ele seria o NPC atirando pro nada.
	/// </summary>
	private bool VemFeixeContraMim(ServerPlayer npc, out Vec2 deOndeVem)
	{
		deOndeVem = default;
		float faro = (float)(EmbateDeKi.TilesDeFaro * ZoneCollision.TileSize);

		// SEM CRIAR LISTA: `ProjeteisDaZona` NASCE uma lista vazia pra zona que nao tem tiro nenhum, e
		// este metodo roda a 30 Hz por corpo dirigido -- ele encheria o dicionario de listas vazias, uma
		// por planeta habitado. Aqui a pergunta e so "ha tiro nesta zona?".
		if (!_projeteis.TryGetValue(npc.Zone.Hash, out List<Projetil>? daZona) || daZona.Count == 0)
			return false;

		foreach (Projetil k in daZona)
		{
			if (!k.Vivo || k.Tipo != TipoDeProjetil.Beam || k.EmEmbate || k.Dono == npc.Id) continue;
			if (!_players.ContainsKey(k.Dono) || ColegasDeRonda452(npc.Id, k.Dono)) continue;

			Vec2 ateMim = npc.Pos - k.Pos;
			float dist = ateMim.Length;
			// O FARO E TEMPO DE AVISO, e por isso anda com a pressa do raio (`Projetil.AvisoDe`): os 7 tiles do
			// DM eram 0,7 s antes de o raio chegar, e e nesse tempo que o NPC carrega a resposta. Com o raio no
			// dobro da velocidade e o faro parado, o contra-feixe sairia sempre depois do impacto -- e o
			// impacto derruba o raio de quem carrega (`AoLevarGolpeComRaioNaMao`): Ki pago, recarga gasta, nada.
			if (dist > k.AvisoDe(faro) || dist < 1e-3f) continue;

			Vec2 u = ateMim.Normalized();
			if (k.Rumo.X * u.X + k.Rumo.Y * u.Y < 0.7f) continue;   // nao vem pra ca

			deOndeVem = k.Pos;
			return true;
		}
		return false;
	}

	/// <summary>
	/// O REFLEXO DO NPC: responder feixe com feixe. `NPCAI.dm:374-377`.
	///
	/// ============================ POR QUE ISTO NAO PASSA PELO CEREBRO ============================
	/// O `Cerebro` decide o que FAZER com o inimigo -- alcancar, pressionar, recuar, atirar --, e
	/// decide a 4 Hz com um compromisso minimo de tempo por plano. Um raio chegando nao e uma opcao
	/// tatica: e uma coisa que vai acertar em menos de um segundo, e o DM tratou isso como reflexo,
	/// fora da arvore de decisao, com recarga propria (`bcl_npc_beam_cd`).
	///
	/// Portei igual, e a razao vale a pena escrever: se isto virasse um `Plano`, o NPC teria que
	/// LARGAR o plano atual pra reagir, e a proxima decisao poderia trocar de plano no meio do
	/// contra-feixe -- justamente o que o `npc_beam_loop` do DM evita ao nao expirar durante a
	/// disputa. Reflexo e reflexo; plano e plano.
	/// =======================================================================================
	/// </summary>
	private void TickDoContraFeixe(ServerPlayer npc, long agora)
	{
		// REFLEXO E DE QUEM NAO TEM AS REDEAS: o NPC, e (v0.2.1) o corpo POSSUIDO -- ele tem dono (`Peer`) e quem o
		// dirige e o cerebro. Antes a fera de um jogador que sabia o raio levava o feixe de frente, de bracos abertos.
		if (npc.Peer != null && npc.Cerebro == null) return;
		if (_canais.ContainsKey(npc.Id)) return;                       // ja esta com um raio na mao
		if (npc.Ficha.KO || EhCadaver(npc)) return;
		// QUEM ESPERA A VEZ NO TORNEIO NAO REAGE (2026-10-17, o dono: *"o torneio do outro mundo TA TODO BUGADO"*, com a foto
		// da roda de espera inteira gritando "Onda de Ki!!"). O `apply_hold` do DM fecha soco, skill e blast (`canfight = 0`,
		// `Tournament.dm:318-335`), e este reflexo e um blast que passava por baixo das duas travas do port: chama o
		// `UsarTecnica` direto (a do jogador mora no `UsarHabilidade`) e roda no passo 0,5 do `TicarUmCorpo`, ANTES da trava do
		// ramo do habitante. Na arena de 10x9 do Outro Mundo todo feixe da luta passa pela roda de espera: cada preso que
		// sabia o Ki Wave respondia, e o feixe dele chegava no vizinho, que respondia tambem. E o lutador da vez antes do "COMECEM!"
		// tambem nao: no DM este reflexo exige um alvo (`if(!target) return` no topo do `npc_combat_action`), e o de torneio so
		// tem alvo depois do `tourney_engage` -- ver `ForaDaVezNoTorneio`.
		if (ForaDaVezNoTorneio(npc) && !ContraFeixeNaEsperaDeTeste) return;
		if (_emEmbateDeKi.ContainsKey(npc.Id) || _emEmbate.ContainsKey(npc.Id)) return;
		if (_contraFeixeLivreEm.TryGetValue(npc.Id, out long livre) && agora < livre) return;

		// `Ki >= MaxKi * BCL_NPC_KI_MIN` -- o NPC nao entra num encontro que ele nao pode sustentar.
		if (npc.Ficha.Ki < npc.Ficha.MaxKi * EmbateDeKi.FracaoDeKiDoContraFeixe) return;

		// ============================ A ORDEM AQUI E ORCAMENTO, E FOI MEDIDA ============================
		// A pergunta GEOMETRICA vem antes da pergunta de SKILL, e nao por gosto: este metodo roda a
		// 30 Hz por corpo dirigido, `VemFeixeContraMim` sai na primeira linha quando a zona nao tem tiro,
		// e `SabeTecnica` varre o livro inteiro e os degraus de nivel de cada skill -- trabalho de CPU que
		// so vale a pena quando ha de fato um feixe inimigo vindo, uma vez a cada muitos minutos de briga.
		//
		// HISTORICO: a primeira razao desta ordem era o LIXO. Na ordem inversa a bancada de alocacao da IA
		// reprovou na hora (200 bytes por tique com 20 corpos, num teste cujo alvo e ZERO), porque cada
		// `SabeTecnica` pagava a caixa do enumerador do livro e o iterador do `VerbosAtivos()`. Desde
		// 2026-09-23 ela nao aloca nada (`SkillBook.AlgumaAprendidaDa` + `NiveisDeSkill.DestravaOVerbo`, e a
		// secao 12 da `--iateste` cobra o zero) -- a ordem continua certa, agora pelo custo de CPU.
		// ============================================================================================
		if (!VemFeixeContraMim(npc, out Vec2 dedonde)) return;

		// SO QUEM SABE O RAIO. A mesma porta do jogador: `SabeTecnica` -- um NPC que responde com uma
		// tecnica que ele nao tem seria a IA trapaceando, que e o defeito classico de "a IA obedece as
		// mesmas regras menos uma".
		if (!SabeTecnica(npc, "Ki_Wave")) return;

		_contraFeixeLivreEm[npc.Id] = agora + (long)(EmbateDeKi.SegundosEntreContraFeixes * 1000);

		// ENCARA O QUE VEM e responde pelo MESMO caminho do jogador -- `UsarTecnica`, nao um disparo
		// paralelo. A carga, o custo, a trava do corpo e o teto de tiros valem igual.
		npc.Facing = MoveRules.FacingFrom(dedonde - npc.Pos, npc.Facing);

		// E ELE GRITA. `npc_combat_chat(pick("HAAAAAA!!","Tome ISTO!","Nao vai me vencer nisso!"))`
		// LOGO ANTES do `npc_fire_beam` (`NPCAI.dm:378-379`) -- e no original ele e o UNICO ponto de
		// fala sem `prob()` na frente, porque responder um raio com o proprio raio ja e raro por
		// conta propria.
		//
		// A frase vem do `Falatorio` do cerebro (e nao de uma lista escrita aqui) porque e ELE que
		// tem o relogio de combate: sem isso o contra-feixe poderia falar por cima de um grito de
		// soco do mesmo segundo. Ver `Cerebro.FraseDoContraFeixe`.
		if (npc.Cerebro?.FraseDoContraFeixe(_rng) is { Length: > 0 } grito)
			Falar(npc, Protocol.Fala.Diz, grito);

		UsarTecnica(npc, "Ki_Wave");
	}

	/// <summary>
	/// O PRAZO DO RAIO DE QUEM NAO TEM TECLADO: `BCL_NPC_BEAM_TIME`, e ele **nao corre durante uma
	/// disputa** (`beamclash || world.time - started < BCL_NPC_BEAM_TIME`, `BeamClash.dm:430`).
	///
	/// E o que fecha o gancho da IA sem mexer no `Comando`: o cerebro solta UM pulso pra abrir o
	/// canal (que e tudo que ele sabe fazer) e este relogio o fecha. Sem ele, um NPC que largasse um
	/// Ki Wave ficaria plantado ate o Ki acabar -- e plantado, pro `PodeMexerOCorpo`, quer dizer sem
	/// andar, sem perseguir e sem fugir.
	/// </summary>
	/// <summary>DEFEITO INJETADO (bancada `--v021teste`, familia U): o prazo do raio volta a valer so pro corpo SEM dono -- o possuido segura o raio ate secar.</summary>
	internal static bool PrazoDeRaioSoDeNpcDeTeste;

	private void TickDoPrazoDeRaioDaIa(double dt)
	{
		if (_canais.Count == 0) return;

		foreach (int id in _canais.Keys.ToList())
		{
			// QUEM TEM TECLADO SOLTA O PROPRIO RAIO -- o que quer dizer "tem dono E esta com as redeas". (v0.2.1) O corpo
			// POSSUIDO tem dono e nao tem teclado: o cerebro abre o canal com um pulso e ninguem o fechava -- o macaco
			// ficava plantado segurando o raio ate o Ki acabar. O prazo dele e o do NPC.
			if (!_players.TryGetValue(id, out ServerPlayer? pl)
				|| (pl.Peer != null && (pl.Cerebro == null || PrazoDeRaioSoDeNpcDeTeste))) continue;
			if (_emEmbateDeKi.ContainsKey(id)) continue;   // numa disputa o prazo NAO corre

			double t = _raioDaIaAte.GetValueOrDefault(id) + dt;
			if (t < EmbateDeKi.SegundosDeFeixeDeNpc) { _raioDaIaAte[id] = t; continue; }

			_raioDaIaAte.Remove(id);
			FecharCanal(id, _canais[id], null);
		}

		// quem soltou o raio por conta propria some da conta. E SO HIGIENE (o dicionario nao cresce): esta faxina
		// nao roda com o mundo sem canal nenhum -- a guarda la de cima sai antes --, entao NAO e ela quem garante
		// que o proximo raio comeca do zero. Quem zera e o nascimento do canal: ver o `Canalizar`.
		foreach (int id in _raioDaIaAte.Keys.ToList())
			if (!_canais.ContainsKey(id)) _raioDaIaAte.Remove(id);
	}

	/// <summary>
	/// Ha quanto tempo cada corpo sem teclado esta segurando o raio DE AGORA -- o relogio que o `var/started` do
	/// `npc_beam_loop` guarda la (`BeamClash.dm:427`). So tem sentido com o canal aberto: e zerado quando o canal
	/// nasce (<see cref="Canalizar"/>), e o que sobrar de um canal ja fechado nunca e lido. Ver o metodo acima.
	/// </summary>
	private readonly Dictionary<int, double> _raioDaIaAte = [];
}
