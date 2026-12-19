using Godot;
using Jandirus.Core.Combat;
using Jandirus.Core.Tech;
using Jandirus.Core.World;
using Jandirus.Net;
using LiteNetLib;

namespace Jandirus.Server;

/// <summary>
/// **A CAPITAL SHIP (CAMADA 2)** -- porte de `obj/PlayerShip` (`Code/Modules/Tech/ShipVessel.dm`).
///
/// ============================ A DIFERENCA DE VERDADE PRA CAMADA 1 ============================
/// A Spacepod e um objeto que anda com voce; esta e um LUGAR que voa. Tudo o que ela tem a mais sai
/// dessa unica frase:
///
///   * ela tem um DENTRO -- uma zona propria (<see cref="NaveGrande.ZonaDoInterior"/>), com chao,
///     parede e duas pecas de mobilia;
///   * ela tem uma PONTE -- o unico lugar de onde ela se dirige, e ele fica la dentro;
///   * ela tem CASCO -- ela se quebra, e quando quebra ha gente dentro pra tirar.
///
/// O que ela **nao** tem a mais e movimento: pilotar a nave grande usa o MESMO `PilotoId` e o MESMO
/// `TickDasNaves` do pod. O que muda e de onde o piloto veio e pra onde ele volta.
/// ==========================================================================================
///
/// ============================ O INTERIOR NAO E UM MAPA, E UMA FUNCAO ============================
/// O DM cria um z novo e assenta dez mil turfs (`build_interior`, :146-176). Aqui a planta mora no
/// Core (<see cref="NaveGrande.Planta"/>) e as duas pontas a produzem sozinhas: o servidor pega dela
/// a colisao, o cliente pega o desenho. Zero byte de mapa na rede -- a mesma disciplina do planeta
/// gerado, e pelo mesmo motivo (regra 0.2).
///
/// O QUE SEPARA A NAVE A DA NAVE B e a `ZoneKey`, e nao a planta: `Interior("Nave", id)`. O hash
/// dela ja e o corte de interesse do servidor, entao dois donos dentro das proprias naves nao se
/// veem, nao se ouvem e nao gastam banda um com o outro -- sem uma linha de codigo de instanciamento.
/// E o mesmo mecanismo que a dimensao mental do clone ja usava.
/// ============================================================================================
/// </summary>
public partial class GameServer
{
	// =====================================================================
	// O INTERIOR
	// =====================================================================
	// A COLISAO DO INTERIOR e a da INSTANCIA de cada nave, tirada da planta unica (`NaveGrande.Planta`) pelo
	// funil de todo interior -- o tipo "nave" de `TiposDeInterior`, em `GameServer.Interiores.cs`.

	/// <summary>A nave em cujo interior este corpo esta, ou nula.</summary>
	private Nave? NaveDesteInterior(ServerPlayer pl) =>
		NaveGrande.EhInterior(pl.Zone, out int id) ? _naves.FirstOrDefault(n => n.Id == id) : null;

	/// <summary>
	/// QUANTA GENTE ESTA DENTRO DESTA NAVE.
	///
	/// Conta corpos na zona do interior, e nao "quem embarcou": nao ha registro de tripulacao e nao
	/// deve haver -- uma lista de quem esta dentro seria um segundo estado que precisa concordar com
	/// a zona, e o dia em que discordassem a nave estaria vazia com gente dentro (ou o contrario).
	/// A zona E a verdade.
	/// </summary>
	private int QuantosDentro(Nave n) =>
		NaveGrande.EhNaveGrande(n.Tipo) ? ZoneList(NaveGrande.ZonaDoInterior(n.Id).Hash).Count : 0;

	/// <summary>
	/// EMBARCAR -- `proc/board` (`ShipVessel.dm:102-113`).
	///
	/// A SENHA E O UNICO PORTAO, e o dono e isento (`if(M.ckey != owner_ckey && ship_pass ...)`,
	/// :107). Ela e um numero e nao um texto -- ver o comentario no `Interacoes.De(Capital_Ship)`.
	/// </summary>
	private void EmbarcarNaNaveGrande(ServerPlayer pl, Nave n)
	{
		if (pl.Peer == null) return;   // corpo dirigido nao embarca
		if (NaoPilota(pl)) { Avisar(pl, "você não está em condições de embarcar."); return; }   // (2026-10-18) o morto de pe embarca
		// (2026-10-19) A ESFERA DO DRAGAO NAO EMBARCA (dono): o interior da nave nao e o planeta. Ver `GameServer.EsferasNaMochila.cs`.
		if (PorQueAsEsferasPrendem(pl) is { Length: > 0 } presas) { Avisar(pl, presas); return; }

		bool dono = MexeNaNaveComoDono(n, pl, semDonoEDeTodos: false);   // (2026-10-25) a liberada embarca sem o codigo, como o dono
		if (PedeCodigo417(n, dono))
		{
			// A SENHA NAO E PERGUNTADA AQUI, e sim DIGITADA ANTES. O menu deste port nao encadeia
			// pergunta com acao (ele manda um verbo e fecha), entao o codigo entra pelo mesmo verbo
			// `nave_senha` -- quem nao e dono usa aquele numero pra TENTAR, e quem e dono usa pra
			// TRANCAR. Uma porta so, e o servidor sabe de que lado da fechadura cada um esta.
			if (!_codigoNaMao.TryGetValue(pl.Id, out int tentativa) || tentativa.ToString() != n.Senha)
			{
				Avisar(pl, $"{NomeDaNave(n)} está trancada. Digite o código em \"Trancar com senha\" e tente de novo.");
				return;
			}
			_codigoNaMao.Remove(pl.Id);
		}

		ZoneKey dentro = NaveGrande.ZonaDoInterior(n.Id);

		// DE ONDE ELE VEIO. E o que a plataforma de saida devolve quando a nave nao esta em lugar
		// nenhum que aceite pouso -- ver `SairDaNave`.
		// A esfera do agarrado recusa a porta inteira (os dois ficam). O interior nao e espaco.
		if (!ViajarVoluntario(pl, dentro, NaveGrande.PixelDe(NaveGrande.CelDaChegada), esferasRecusam: true,
			aoLevar: carga => Entrada417(n, carga.Assinatura, CapitalMinha417(carga, n))))
			return;
		bool atualizarPorta = EmPane417(n) || n.Invasores417.Contains(pl.Assinatura);
		Entrada417(n, pl.Assinatura, dono);
		if (atualizarPorta) GravarNaves();
		if (EmPane417(n))
		{
			Avisar(pl, "Capital em pane. O leme está bloqueado até o reparo.");
		}
		MandarObras(dentro);

		Avisar(pl, $"você embarca em {NomeDaNave(n)}. A ponte fica no canto -- siga a parede à esquerda.");
		GD.Print($"[server] {pl.Name} embarcou no interior da nave #{n.Id} ({QuantosDentro(n)} dentro)");
	}

	/// <summary>
	/// O CODIGO QUE CADA UM DIGITOU POR ULTIMO. Em memoria, por sessao, e limpo no uso.
	///
	/// Nao vai pro `ServerPlayer` porque nao e estado de personagem -- e o que os dedos acabaram de
	/// digitar, com a mesma vida util de um campo de formulario. E nao vai pro disco por motivo
	/// nenhum que valha a pena escrever.
	/// </summary>
	private readonly Dictionary<int, int> _codigoNaMao = [];

	/// <summary>
	/// O VERBO DO CODIGO: TRANCAR se voce e o dono, TENTAR se nao e.
	///
	/// Ver `EmbarcarNaNaveGrande` pro porque de ser um verbo so. Zero destranca -- e o `sp ? sp : ""`
	/// do DM (:66), onde cancelar a caixa deixava a nave aberta.
	/// </summary>
	private void CodigoDaNave(ServerPlayer pl, string arg)
	{
		Nave? n = NaveDesteInterior(pl) ?? NavePerto(pl);
		if (n == null || !NaveGrande.EhNaveGrande(n.Tipo))
		{ Avisar(pl, "não há nenhuma Capital Ship por perto."); return; }

		if (!int.TryParse(arg, out int codigo) || codigo < 0) { Avisar(pl, "código inválido."); return; }

		// (2026-10-25) o codigo e trava do dono de verdade (ou do Neo Tuffle no corpo dele): a nave liberada nao o da -- ver `EDaContaDona`
		if (!EDaContaDona(n.DonoConta, pl))
		{
			_codigoNaMao[pl.Id] = codigo;
			Avisar(pl, "código anotado. Aperte E na nave e escolha \"Embarcar\".");
			return;
		}

		n.Senha = codigo == 0 ? "" : codigo.ToString();
		GravarNaves();
		Avisar(pl, codigo == 0
			? $"{NomeDaNave(n)} está destrancada: qualquer um embarca."
			: $"{NomeDaNave(n)} trancada. Você nunca precisa do código; os outros precisam.");
	}

	// =====================================================================
	// AS DUAS PECAS DA SALA
	// =====================================================================
	/// <summary>
	/// A NAVE CUJO CONSOLE ESTA AO ALCANCE DA MAO. Nula quando o corpo nao esta na ponte.
	///
	/// E o `set src in oview(1)` dos tres verbs do `obj/ShipControl` (:296, :306, :351), feito
	/// contra a CELULA DA PLANTA em vez de contra um objeto -- porque aqui o console nao e um
	/// objeto guardado, e uma posicao que a planta conhece (ver `PecaDoInterior`).
	/// </summary>
	private Nave? NaveDaPonteDe(ServerPlayer pl) =>
		PertoDaPeca(pl, NaveGrande.CelDoConsole) ? NaveDesteInterior(pl) : null;

	/// <summary>O corpo esta em cima da plataforma de saida?</summary>
	private static bool NaPlataforma(ServerPlayer pl) => PertoDaPeca(pl, NaveGrande.CelDaPlataforma);

	private static bool PertoDaPeca(ServerPlayer pl, (int X, int Y) cel)
	{
		if (!NaveGrande.EhInterior(pl.Zone, out _)) return false;
		Vec2 c = NaveGrande.PixelDe(cel);
		// O MESMO ALCANCE DE QUALQUER COISA COM QUE SE MEXE (`Interacoes.Alcance`), e por eixo, como
		// o `ObraQueAceita` mede. Ele era 48 aqui e 64 no menu do cliente, e a diferenca era uma
		// banda de 16 px em que o menu abria e o verbo falhava -- ver `Interacoes.Alcance`.
		return Math.Abs(c.X - pl.Pos.X) <= Interacoes.Alcance
			&& Math.Abs(c.Y - pl.Pos.Y) <= Interacoes.Alcance;
	}

	/// <summary>
	/// AS DUAS PECAS FIXAS, no formato que o pacote de construcoes carrega.
	///
	/// ============================ POR QUE ELAS VIAJAM NAQUELE PACOTE ============================
	/// Porque pro cliente elas SAO construcoes: sprite ancorado numa celula, entra no Y-sort,
	/// bloqueia (o console) e responde a tecla E. O menu da tecla E le a lista `cli.Obras` e pergunta
	/// ao `Interacoes` o que cada tipo faz -- ou seja, pondo as duas ali elas ganham menu, desenho e
	/// alcance sem uma linha nova no cliente.
	///
	/// O ID VAI NUM TERCEIRO INTERVALO NEGATIVO. A `Obra` usa positivos e a nave parada usa `-Id`
	/// (ver `MandarObras`); duas pecas com id `-1`/`-2` colidiriam com as naves 1 e 2. O corte em
	/// -1.000.000 e folgado de proposito: ele so precisa nao encostar em nenhum id de nave real, e
	/// um servidor com um milhao de naves tem problema maior que este.
	/// ========================================================================================
	/// </summary>
	private static IEnumerable<(int Id, PecaDoInterior Peca)> MobiliaDoInterior(ZoneKey zona)
	{
		if (!NaveGrande.EhInterior(zona, out _)) yield break;
		for (int i = 0; i < NaveGrande.Mobilia.Length; i++)
			yield return (-1_000_000 - i, NaveGrande.Mobilia[i]);
	}

	// =====================================================================
	// SAIR -- `proc/disembark` (`ShipVessel.dm:230-236`)
	// =====================================================================
	/// <summary>
	/// DESEMBARCAR PELA PLATAFORMA: sai pra onde a nave estiver AGORA.
	///
	/// ============================ E "AGORA" E A COISA TODA ============================
	/// O DM devolve o corpo pra um tile livre ao lado do casco (`ship_free_turf_around`), seja ele
	/// no planeta de onde se embarcou ou do outro lado da galaxia -- e e por isso que a nave grande
	/// e um veiculo de verdade e nao uma casa: quem entrou na Terra e ficou uma hora treinando
	/// dentro dela sai em Namek, se foi pra la que ela foi.
	///
	/// SAIR NO ESPACO E PERMITIDO, e nao um descuido. E o mesmo lugar em que o piloto de uma
	/// Spacepod fica quando desembarca em orbita: o vazio deste port nao machuca ninguem (nao ha
	/// porte de traje espacial -- `grep spacesuit` no port: zero), e quem sai flutua ao lado da nave
	/// e pode voltar. A estrela machuca, e ela machuca do lado de fora do casco tanto quanto
	/// machucava antes desta camada existir -- ver o relatorio.
	/// ==============================================================================
	/// </summary>
	private void SairDaNave(ServerPlayer pl)
	{
		Nave? n = NaveDesteInterior(pl);
		if (n == null) { Avisar(pl, "você não está dentro de uma nave."); return; }
		if (!NaPlataforma(pl)) { Avisar(pl, "a plataforma de saída fica no centro da nave."); return; }

		Vec2 fora = PontoAoLadoDaNave(n, pl);
		ViajarVoluntario(pl, n.Zona, fora);
		Avisar(pl, $"você desce de {NomeDaNave(n)}, em {n.Zona.Name}.");
		GD.Print($"[server] {pl.Name} desembarcou da nave #{n.Id} em {n.Zona}");
	}

	/// <summary>
	/// UM PONTO LIVRE AO LADO DO CASCO -- `ship_free_turf_around` (`ShipVessel.dm:358-365`).
	///
	/// O DM varre as oito vizinhas e devolve a primeira que passa em DOIS crivos: o turf sem densidade
	/// (:361) e nenhum atomo denso em cima dele (:362-365) -- e mob e denso, entao **quem ja esta de pe
	/// ali tira aquele tile da conta**. Sem nenhuma, cai no proprio tile da nave (`disembark`, :231-232).
	/// Aqui o chao e o `PontoLivrePerto` (o funil de "acha chao perto daqui" deste port -- berco,
	/// invasao, povoamento e conquista usam ele; no espaco nao ha mapa e o vazio e sempre livre), e o
	/// "atomo denso" e um corpo cuja caixa dos pes toca a do ponto (`ClasseDeCorpo.CaixasSeTocam`, a
	/// mesma pergunta do "ninguem atravessa ninguem").
	///
	/// ============================ O CRIVO DO CORPO E O QUE ESPALHA, E NAO O ID ============================
	/// Isto escolhia a direcao por `id % 8`: dois corpos de ids congruentes modulo 8 saiam no MESMO
	/// pixel, fosse um depois do outro pela plataforma, fosse juntos na explosao. O crivo do DM resolve
	/// os dois casos sem sorteio: cada corpo que sai ja esta na `ZoneList` da zona de fora quando o
	/// seguinte pergunta, e o tile dele deixa de servir.
	///
	/// DIVERGENCIA DECLARADA: o `testDestroy` do DM calcula o `blowout` UMA vez e joga todo mundo nele
	/// (:251-258, `M.loc` nao pergunta densidade) -- a nave que explode com cinco dentro empilha os
	/// cinco num tile. Aqui a explosao pergunta por corpo, como a plataforma: cinco corpos num pixel o
	/// jogador le como "o jogo bugou", e nao como "a nave explodiu". E quando os oito lados estao
	/// tomados o port abre um anel a mais antes de desistir (o DM ja desistiria no primeiro).
	/// ===================================================================================================
	/// </summary>
	private Vec2 PontoAoLadoDaNave(Nave n, ServerPlayer quemSai)
	{
		ZoneCollision? mapa = MapaDaZonaOuCatalogo(n.Zona);
		List<ServerPlayer> jaLa = ZoneList(n.Zona.Hash);
		for (int anel = 0; anel < AneisAoLadoDaNave; anel++)
		{
			float raio = (1.5f + anel) * ZoneCollision.TileSize;
			for (int lado = 0; lado < 8; lado++)
			{
				double ang = lado / 8.0 * Math.Tau;
				var desejado = new Vec2(n.X + (float)Math.Cos(ang) * raio, n.Y + (float)Math.Sin(ang) * raio);
				Vec2 ponto = mapa?.PontoLivrePerto(desejado) ?? desejado;
				if (!AlguemDePeEm(jaLa, quemSai, ponto)) return ponto;
			}
		}

		// NENHUM LADO SERVE: o proprio tile da nave, como o DM (`if(!dest) dest = locate(src.x, src.y, src.z)`).
		var casco = new Vec2(n.X, n.Y);
		return mapa?.PontoLivrePerto(casco) ?? casco;
	}

	/// <summary>Quantos aneis de oito lados o <see cref="PontoAoLadoDaNave"/> tenta. Ver a divergencia la.</summary>
	private const int AneisAoLadoDaNave = 3;

	/// <summary>
	/// O `for(var/atom/O in T) if(O.density)` do `ship_free_turf_around` (:362-365): ha um corpo de pe
	/// no ponto? Quem esta saindo nao conta (e o proprio corpo que procura lugar).
	/// </summary>
	private static bool AlguemDePeEm(List<ServerPlayer> zona, ServerPlayer quemSai, Vec2 ponto)
	{
		Vec2 pes = ClasseDeCorpo.Pes(ponto);
		foreach (ServerPlayer o in zona)
			if (o != quemSai && ClasseDeCorpo.CaixasSeTocam(ClasseDeCorpo.Pes(o.Pos), pes)) return true;
		return false;
	}

	// =====================================================================
	// A PONTE -- `obj/ShipControl` (`ShipVessel.dm:285-355`)
	// =====================================================================
	/// <summary>
	/// OBSERVAR -- `verb/Observe` (:295-303): `client.perspective = EYE_PERSPECTIVE` e `client.eye = ship_ref`, o olho do jogador passa a ser
	/// a nave e ele ve o mundo em volta dela.
	///
	/// ============================ ERA A CARTA ESTELAR; VOLTOU A SER A CAMERA (dono, 2026-10-18) ============================
	/// Este port nao tinha olho remoto, e Observar so escrevia onde a nave estava e centrava a carta estelar nela. O dono pediu a camera:
	/// *"deveria 'assistir' o exterior da nave sem pode controla-la, bom pros jogadores q querem ver a nave ir pelo espaco"*. Agora o corpo
	/// fica de pe na ponte e o olho vai pro lado de fora, andando com o casco -- o mesmo caminho do leme, sem o leme. A carta continua
	/// centrando na nave quando o olho volta (ver `PararDeObservar`). Tudo em `GameServer.NaveObservar.cs`.
	/// ===========================================================================================================
	/// </summary>
	private void ObservarDaPonte(ServerPlayer pl, Nave n) => ComecarAObservar(pl, n);

	/// <summary>
	/// MANDA A MARCACAO DA NAVE pra a carta estelar de quem pediu -- ver <see cref="Protocol.S2C.Nave"/>.
	///
	/// QUEM APAGA E O CLIENTE, ao sair do interior. Ver o comentario do opcode pro porque de nao
	/// haver um pacote de apagar.
	/// </summary>
	private static void MandarNaveVista(ServerPlayer pl, Nave n, Vec2 galaxia)
	{
		if (pl.Peer == null) return;
		var w = Protocol.Begin(Protocol.S2C.Nave);
		w.Put(galaxia.X);
		w.Put(galaxia.Y);
		w.Put(n.Zona.Name);
		w.Put((float)(n.ArmaduraMax > 0 ? n.Armadura / n.ArmaduraMax * 100 : 100));
		pl.Peer.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
	}

	/// <summary>
	/// ONDE, NO MAPA DO UNIVERSO, FICA UM PONTO DE UMA ZONA. Nulo pra lugar que nao fica em lugar
	/// nenhum (Outro Mundo, Sala do Tempo, o interior de outra nave).
	///
	/// TRES RESPOSTAS, e as tres ja existiam espalhadas: no espaco o proprio ponto E a coordenada da
	/// galaxia; num pre-feito e a posicao do planeta na lista; num gerado e a do corpo que o
	/// servidor guardou quando o gerou (`ZonaGerada.NoEspaco`). E a mesma escada que a
	/// `MapaEstelar.MinhaPosicaoNaGalaxia` percorre do lado do cliente -- aqui ela existe porque o
	/// cliente NAO pode responder por uma zona em que ele nao esta.
	/// </summary>
	private Vec2? PosicaoNaGalaxia(ZoneKey zona, Vec2 pos)
	{
		if (Espaco.EhEspaco(zona)) return pos;

		foreach (PlanetaNoEspaco p in Espaco.PreFeitos())
			if (string.Equals(p.Nome, zona.Name, StringComparison.OrdinalIgnoreCase)) return p.Pos;

		if (MundoDaZona(zona) is { } gerado) return gerado.NoEspaco.Pos;
		return null;
	}

	/// <summary>
	/// PILOTAR -- `verb/Pilot` (`ShipVessel.dm:305-348`).
	///
	/// ============================ O QUE FOI PORTADO, E O QUE NAO FOI ============================
	/// PORTADO, porque e o miolo: o corpo SAI do interior e vai pro exterior, co-locado com a nave
	/// (`usr.loc = locate(ship.x, ship.y, ship.z)`, :327), e a nave passa a segui-lo -- que aqui e o
	/// mesmo `PilotoId` + `TickDasNaves` que a Spacepod ja usa. Um segundo motor de "veiculo segue
	/// dono" seria a duplicacao que o `RecalcularVelocidade` ja tinha recusado.
	///
	/// PORTADO: o leme e de UM (`if(ship_ref.pilot_mob && ship_ref.pilot_mob != usr)`, :310).
	///
	/// NAO PORTADO: a `invisibility = 101` (:317). Ela existe la pra o jogador ver a NAVE e nao um
	/// sujeito de pe em cima dela -- e aqui isso ja acontece por outro caminho: o sprite da nave e
	/// desenhado POR CIMA do corpo (`NaveDesenhada`, `plane = 6` no DM), e o casco da Capital Ship
	/// tem 128x138 px. Ligar a invisibilidade de verdade seria pior que inutil: o unico registro de
	/// invisivel deste port e o `_invisiveis` da tecnica, e ele COBRA KI por segundo -- o piloto
	/// secaria dirigindo.
	///
	/// NAO PORTADO: o `spacesuit = 1` (:318, *"survive space while at the helm"*). Ele nao tem o que
	/// portar -- o vazio deste port nao machuca ninguem. O que machuca e a ESTRELA, e o que ela faz
	/// com quem esta ao leme e a pergunta de design que o relatorio devolve ao dono.
	///
	/// PORTADO, **E ERA A CORRECAO DE UMA DECISAO**: o `mind_dummy` no leme (:329-346) -- um corpo
	/// real e atacavel deixado na ponte. Este comentario dizia que ele nao tinha o que resolver aqui
	/// *"porque o corpo do piloto NAO some do mundo, ele so muda de zona"*, e as duas metades disso
	/// estavam erradas: `MoveToZone` manda `PeerLeft` pra quem fica, entao pra quem estava na ponte o
	/// piloto **sumia**; e o dono pediu o contrario com todas as letras -- *"teu corpo vai ficar la
	/// parado enquanto vc controla a nave, e caso alguem te bata vc volta pro corpo principal"*.
	///
	/// Quem resolve e o `LargarOCorpo` (`GameServer.CorpoLargado.cs`), o MESMO mecanismo da dimensao
	/// mental -- como no DM, onde a meditacao e o leme compartilham um `mind_dummy` so. Escrever um
	/// boneco proprio pra nave seria o defeito que mais se repetiu neste port.
	/// ========================================================================================
	/// </summary>
	private void PilotarDaPonte(ServerPlayer pl, Nave n)
	{
		if (RecusarPonte417(pl, n)) return;
		if (n.PilotoId == pl.Id) { PararDePilotar(pl, n); return; }
		if (n.PilotoId != 0) { Avisar(pl, "alguém já está no leme."); return; }
		if (NaoPilota(pl)) { Avisar(pl, "você não está em condições de pilotar."); return; }   // (2026-10-18) o morto de pe pilota

		// O CORPO FICA NA PONTE, de pe, e a atencao vai pro leme. A RECUSA DESFAZ O REGISTRO do piloto na
		// mesma linha: sem isso um pedido negado (ja esta fora do corpo, ou esta possuido pela fera)
		// deixaria a nave com um piloto que nunca saiu da ponte e o leme trancado pra todos.
		//
		// (2026-10-19) E O REGISTRO VEM ANTES DA VIAGEM, e nao depois como era: o `MoveToZone` do
		// `LargarOCorpo` passa pela gravidade (`AplicarGravidade`), e quem chega la fora ja chega dentro
		// do casco. Registrado depois, o piloto sentiria o chao de fora por um instante e ouviria "o chao
		// de Vegeta puxa 10 vezes mais forte" ao pegar o leme. Ver `GameServer.Leme.cs`.
		//
		// O destino e o exterior, exatamente como o `usr.loc = locate(ship...)` do DM: sem isto o
		// `TickDasNaves` copiaria a posicao de alguem que esta DENTRO da nave pra a propria nave, e
		// ela se teleportaria pro meio do proprio interior -- uma zona que nao fica em lugar nenhum.
		//
		// ============================ O VOO E LIDO **ANTES** DE LARGAR O CORPO ============================
		// `usr.pilot_old_flight = usr.flight` (`ShipVessel.dm:315`) vem ANTES do `usr.loc = ...` (:328), e
		// aqui a ordem e a mesma por necessidade: o `LargarOCorpo` viaja pelo `MoveToZone`, que POUSA todo
		// corpo que muda de zona ("o voo nao atravessa a porta"). Lido depois, o `pl.Voando` era sempre
		// falso e o `NaveDevolveVoo` nascia morto -- quem pegava o leme voando largava o leme no chao, nas
		// duas saidas (`PararDePilotar` e `DestruirNave`), e o `end_pilot` do DM (:217-218) devolve o voo.
		// ==================================================================================================
		bool voavaAntesDoLeme = pl.Voando;
		n.PilotoId = pl.Id;
		if (!LargarOCorpo(pl, n.Zona, new Vec2(n.X, n.Y))) { n.PilotoId = 0; return; }

		n.LancaEm = 0;

		// (2026-10-18) QUEM ASSUME O LEME DESLIGA O RUMO da nave que seguia sozinha: piloto que ignora o piloto e um sequestro (o mesmo do
		// piloto automatico do cliente). Ver `GameServer.NaveRumo.cs`.
		bool seguiaSozinha = n.TemRumo;
		n.TemRumo = false;
		if (seguiaSozinha) GravarNaves();

		// PILOTAR CONTA COMO VOO, o mesmo `pilot.flight = 1` da camada 1: sem isso a nave grande nao
		// atravessaria agua nem lava, e a `Nave` inteira ja passa por esse bit.
		pl.NaveDevolveVoo = voavaAntesDoLeme;
		pl.Voando = true;
		RecalcularVelocidade(pl);
		MandarFicha(pl);
		MandarObras(n.Zona);

		// O CASCO VIRA O ALVO DA TECLA E. E O PEDIDO DO DONO EM UMA LINHA: *"ao apertar E DNV vc
		// volta pra dentro da nave"*. Do leme o console esta a um mundo de distancia -- literalmente,
		// numa zona em que o corpo nao esta --, entao sem isto nao haveria botao nenhum pra largar o
		// leme. Ver `Interacoes.DoVeiculo`.
		MandarVeiculo(pl);
		MandarCombustivel(pl);   // (2026-10-18) e a barra do tanque aparece -- ver `GameServer.Combustivel.cs`

		Avisar(pl, $"você assume o leme de {NomeDaNave(n)}. Ande pra dirigir; "
				   + "encoste num planeta pra pousar. Aperte E pra voltar à ponte.");
		if (seguiaSozinha) Avisar(pl, "o piloto automático da nave desliga: agora quem dirige é você.");
		TomarOLeme(pl);   // (2026-10-19) o casco isola o piloto, e as tecnicas acesas se apagam -- ver `GameServer.Leme.cs`
		GD.Print($"[server] {pl.Name} assumiu o leme da nave #{n.Id}");
	}

	/// <summary>
	/// LARGAR O LEME -- `return_to_interior` + `end_pilot` (`ShipVessel.dm:124-136, 211-227`).
	///
	/// O DM devolve o corpo pro TILE EXATO do computador (`pilot_return_loc`, guardado na hora de
	/// assumir) -- e hoje **este port faz melhor sem guardar nada**: o corpo esta la, de pe na ponte,
	/// e quem volta volta pra onde ELE esta. Se alguem o tiver empurrado dois tiles pro lado, e la
	/// que o piloto reaparece. O `aoLado` abaixo virou o destino de EMERGENCIA, pro caso de o corpo
	/// nao existir mais (um admin o apagou). A NAVE QUE EXPLODE NAO PASSA POR AQUI, e nem poderia: o
	/// `dentro` abaixo e o interior de uma nave que deixou de existir. Quem solta o leme nesse caso e
	/// o `DestruirNave`, que devolve o piloto ao proprio corpo ONDE ELE ESTA, do lado de fora.
	///
	/// <paramref name="motivo"/> e o que o jogador le ao voltar. O padrao e largar o leme por
	/// vontade propria; o <see cref="VoltarDeOndeEstiver"/> passa o texto do golpe que o acordou.
	/// </summary>
	private void PararDePilotar(ServerPlayer pl, Nave n, string motivo = "você larga o leme e volta à ponte. Aperte E no console pra dirigir de novo.")
	{
		_rotas417.Remove(pl.Id);
		n.PilotoId = 0;
		n.LancaEm = 0;
		GravarNaves();

		// UM TILE AO SUL DO CONSOLE, e nao em cima dele: o console e PAREDE (a densidade dele esta
		// assada no bitset da planta), e devolver o corpo pra dentro de uma parede e a familia de
		// defeito que o `PontoDeNascimento` ja custou uma bancada inteira pra achar em Icer.
		ZoneKey dentro = NaveGrande.ZonaDoInterior(n.Id);
		Vec2 aoLado = NaveGrande.PixelDe((NaveGrande.CelDoConsole.X, NaveGrande.CelDoConsole.Y + 1));
		VoltarProCorpo(pl, motivo, dentro, aoLado);

		// O VOO VOLTA **DEPOIS** DA VIAGEM PRA PONTE: o `VoltarProCorpo` cruza de zona (do casco pro
		// interior) pelo `MoveToZone`, que pousa todo corpo que chega. Devolvido antes, o voo morria na
		// porta. E o `end_pilot` do DM (`M.flight = M.pilot_old_flight`, `ShipVessel.dm:217-218`) com o
		// `M.loc = ret` do `return_to_interior` (:128) -- la a ordem nao importa porque o `loc` nao pousa
		// ninguem; aqui importa, e so esta serve. Quem voava volta a pairar do chao da ponte (altitude
		// zero, como toda decolagem); quem nao voava fica no chao.
		pl.Voando = pl.NaveDevolveVoo;
		if (!pl.Voando) pl.Altitude = 0f;
		MandarObras(pl.Zone);

		RecalcularVelocidade(pl);
		MandarFicha(pl);

		// SAIU DO LEME: o alvo da tecla E deixa de ser o casco. Dentro da ponte quem responde ao E e
		// o CONSOLE, que e mobilia do interior e ja viaja no pacote de construcoes.
		MandarVeiculo(pl);
		MandarCombustivel(pl);   // (2026-10-18) ...e a barra do tanque some

		GD.Print($"[server] {pl.Name} largou o leme da nave #{n.Id}");
	}

	/// <summary>
	/// LANCAR DA PONTE -- `proc/do_launch` (`ShipVessel.dm:179-199`).
	///
	/// ============================ ELE NAO PRECISA DE PILOTO, E ISSO E DO DM ============================
	/// O `do_launch` nao olha `pilot_mob` nenhuma vez: qualquer um na ponte aperta lancar e a nave
	/// sobe. E faz sentido -- lancar e uma sequencia automatica, dirigir e que exige alguem no leme.
	///
	/// O QUE MUDA PRA CA: o DM teleporta a NAVE (`loc = pick(sT)`) e deixa quem esta dentro dentro,
	/// porque o interior dele e outro z e nao acompanha nada. Aqui e igual, e sai de graca: quem esta
	/// no interior nao muda de zona, e o interior nao tem lado de fora. A nave e que sobe.
	///
	/// A SUBIDA PASSA PELO `Decolar` DE PRODUCAO quando ha piloto, e por um caminho proprio quando
	/// nao ha -- e essa e a unica divergencia real desta funcao com a camada 1. `Decolar` move um
	/// JOGADOR; uma nave sem ninguem ao leme nao tem jogador pra mover. Ver `SubirONaveSozinha`.
	/// ==============================================================================================
	/// </summary>
	private void LancarDaPonte(ServerPlayer pl, Nave n)
	{
		if (RecusarPonte417(pl, n)) return;
		if (Espaco.EhEspaco(n.Zona)) { Avisar(pl, $"{NomeDaNave(n)} já está no espaço."); return; }
		if (n.LancaEm > 0)
		{
			Avisar(pl, $"o lançamento já está em curso ({(n.LancaEm - NowMs()) / 1000.0:0.#} s).");
			return;
		}
		// (2026-10-18) DE TANQUE SECO A NAVE NAO SOBE: la em cima ela pararia de vez com a tripulacao dentro. Ver `GameServer.Combustivel.cs`.
		if (TanqueVazio(n) && !TanqueVazioAndaDeTeste) { Avisar(pl, FraseDoTanqueVazio(n)); return; }

		n.LancaEm = NowMs() + (long)(NaveGrande.SegundosDeLancamento * 1000);

		// O AVISO VAI PRA TRIPULACAO INTEIRA -- `to_chat(view(src), ...)` (:186). Quem esta treinando
		// no fundo da nave precisa saber que ela vai sair do chao: e a diferenca entre um veiculo
		// compartilhado e um sequestro.
		foreach (ServerPlayer abordo in ZoneList(NaveGrande.ZonaDoInterior(n.Id).Hash))
			Avisar(abordo, $"{NomeDaNave(n)}: sequência de lançamento iniciada. ETA "
						   + $"{NaveGrande.SegundosDeLancamento:0} segundos.");
	}

	/// <summary>
	/// A NAVE GRANDE SOBE SEM NINGUEM AO LEME.
	///
	/// O `Decolar` de producao move um JOGADOR (ele escreve zona, chunk e vizinhanca dele) e e o
	/// caminho certo pra toda subida que tem piloto -- e o que a camada 1 usa. Aqui nao ha piloto:
	/// a nave e um objeto no chao que precisa virar um objeto no espaco.
	///
	/// A CONTA E A MESMA DAQUELE: <see cref="Espaco.PontoDeDecolagem"/>, a partir do planeta em que a
	/// nave esta. Se este lugar nao fica no mapa do universo (Outro Mundo, o interior de outra nave),
	/// a subida e recusada -- e o mesmo `"este lugar nao fica no mapa do universo"` do `Decolar`.
	/// </summary>
	private bool SubirNaveSozinha(Nave n)
	{
		PlanetaNoEspaco? daqui = null;
		foreach (PlanetaNoEspaco p in Espaco.PreFeitos())
			if (string.Equals(p.Nome, n.Zona.Name, StringComparison.OrdinalIgnoreCase)) { daqui = p; break; }
		if (daqui == null && MundoDaZona(n.Zona) is { } gerado) daqui = gerado.NoEspaco;
		if (daqui == null) return false;

		ZoneKey antes = n.Zona;
		Vec2 fora = Espaco.PontoDeDecolagem(daqui.Value);
		n.PorZona(ZonaDoEspaco);
		ViagemCidade412(n, antes);
		n.X = fora.X;
		n.Y = fora.Y;
		MandarObras(antes);
		MandarObras(n.Zona);
		return true;
	}

	// =====================================================================
	// O CASCO -- `takeDamage`/`testDestroy` (`ShipVessel.dm:239-260`)
	// =====================================================================
	/// <summary>
	/// UMA PANCADA NO CASCO. Espelho exato do <see cref="Estragar"/> das obras, com a mesma
	/// <see cref="Armadura"/> e os mesmos tres desfechos (nao arranhou / rangeu / cedeu).
	///
	/// ============================ POR QUE NAO E O `Estragar` ============================
	/// Porque `Estragar` recebe uma `Obra` -- e a nave nao e uma, pela razao que o cabecalho de
	/// `Nave` explica em tres linhas. O que se repete aqui e a SEQUENCIA (bater, comparar, remover),
	/// e a REGRA continua numa casa so: as duas chamam `Armadura.Bater` e `Armadura.Cedeu`, que sao
	/// as funcoes puras do Core. Se um dia a superarmadura mudar, muda num lugar.
	/// ==================================================================================
	///
	/// O DONO NAO DERRUBA A PROPRIA NAVE -- *"You won't attack your own ship"* (:243-245). Sem essa
	/// guarda, dois milhoes de zeni caem por um soco dado sem querer contra a parede de casa.
	/// </summary>
	private void EstragarNave(Nave n, double dano, ServerPlayer? autor)
	{
		if (EmPane417(n)) return;
		string nome = NomeDaNave(n);
		if (n.ArmaduraMax <= 0)
		{
			if (autor != null) Avisar(autor, $"{nome} não é feita pra apanhar -- recolha-a em vez disso.");
			return;
		}

		if (autor != null && string.Equals(n.DonoConta, autor.Conta, StringComparison.OrdinalIgnoreCase))
		{ Avisar(autor, $"você não vai bater na sua própria {nome}."); return; }

		double antes = n.Armadura;
		n.Armadura = Armadura.Bater(n.Armadura, n.ArmaduraMax, dano);

		if (n.Armadura >= antes)
		{
			if (autor != null) Avisar(autor, $"{nome} nem balança -- você não bate forte o bastante.");
			return;
		}

		if (!Armadura.Cedeu(n.Armadura))
		{
			GravarNaves();
			// O ANUNCIO VAI PRA QUEM ESTA DENTRO TAMBEM -- `to_chat(view(src), ...)` (:247). Sentir a
			// nave apanhar de dentro dela e a unica chance que a tripulacao tem de sair antes do fim.
			foreach (ServerPlayer abordo in ZoneList(NaveGrande.ZonaDoInterior(n.Id).Hash))
				Avisar(abordo, $"o casco de {nome} range: {n.Armadura / n.ArmaduraMax * 100:0}% inteiro.");
			if (autor != null) Avisar(autor, $"{nome} range ({n.Armadura / n.ArmaduraMax * 100:0}% inteira).");
			return;
		}

		DesativarCapital417(n, autor);
	}

	/// <summary>
	/// ============================ A NAVE CEDEU: PRA ONDE VAI QUEM ESTA DENTRO ============================
	/// Este e o caso que da errado calado, e o DM ja tinha escrito a resposta: `testDestroy` ejeta
	/// TODO mob com cliente que esteja no z do interior pra `ship_free_turf_around(src)` -- um tile
	/// livre ao lado do casco -- ANTES de o pai explodir a nave (:249-260).
	///
	/// AQUI SAO CINCO PASSOS, E A ORDEM E O QUE IMPEDE OS QUATRO MODOS DE FALHA:
	///
	///   1. LARGA O LEME PRIMEIRO (`if(pilot_mob) end_pilot(pilot_mob)`, :253). O piloto esta FORA,
	///      montado no casco; se a nave sumisse com ele ainda marcado como piloto, o `TickDasNaves`
	///      procuraria uma nave que nao existe mais. Ele nao volta pra ponte -- a ponte esta
	///      explodindo: ele fica exatamente onde estava, no espaco ou sobre o planeta;
	///   2. ESVAZIA O INTERIOR -- **todo** corpo que esta nele, e nao so quem o `MoveToZone` alcanca.
	///      Quem o servidor simula e ejetado, cada um numa direcao (ver `PontoAoLadoDaNave`): cinco
	///      corpos numa coordenada so o jogador le como bug, e nao como explosao. O boneco de quem
	///      largou o corpo e o cadaver, que moram SO na `ZoneList`, saem do mundo pela porta de cada
	///      um -- ver o bloco do passo 2 no corpo da funcao;
	///   2b. AS OBRAS DO INTERIOR SAEM SOLTAS (dono, 2026-10-18) -- `TirarAsObrasDaNave`. Depois dos corpos (a obra nao cai em
	///      cima de quem acabou de ser ejetado) e antes de a nave sair da lista;
	///   3. O PILOTO VOLTA PRO PROPRIO CORPO, ali mesmo -- o resto do `end_pilot` (:211-227). DEPOIS
	///      do passo 2 e nao antes: com o corpo dele ainda de pe na ponte, a volta o levaria pra
	///      DENTRO da nave que esta explodindo;
	///   4. SO ENTAO TIRA A NAVE DA LISTA. Ejetar depois seria mover corpos pra a posicao de um
	///      objeto que ja foi apagado;
	///   5. REFAZ A COLISAO E O PACOTE das duas zonas -- a de fora perde uma parede, e a de dentro
	///      deixou de existir.
	///
	/// PRA ONDE, EM UMA LINHA: **pro lado do casco, na zona em que o casco estava.** Se ela caiu
	/// pousada, ficam no chao do planeta; se caiu em orbita, ficam flutuando no espaco -- vivos, e
	/// e isso que importa. O vazio deste port nao machuca (nao ha traje espacial portado), entao
	/// quem sabe voar volta e quem nao sabe pede carona. O unico lugar em que a ejecao dói e DENTRO
	/// DE UMA ESTRELA, e ali quem morre e quem levou a nave pra la.
	/// ================================================================================================
	/// </summary>
	private void DestruirNave(Nave n, ServerPlayer? autor)
	{
		string nome = NomeDaNave(n);
		ZoneKey fora = n.Zona;
		ZoneKey dentro = NaveGrande.ZonaDoInterior(n.Id);

		// 1. o leme -- so o REGISTRO. O que o `end_pilot` faz com o CORPO do piloto e o passo 3.
		ServerPlayer? piloto = null;
		if (n.PilotoId != 0) _players.TryGetValue(n.PilotoId, out piloto);
		n.PilotoId = 0;

		// 2. o interior -- TODO corpo que esta nele
		// ============================ O CORPO QUE O `MoveToZone` NAO ALCANCA ============================
		// Esta ejecao era um `MoveToZone` por corpo da lista -- e o `MoveToZone` so move quem esta no
		// `_players`: a primeira linha dele devolve CALADA pra qualquer outro id. Dois corpos moram SO
		// na `ZoneList`, e os dois de proposito: o BONECO de quem largou o corpo (ver o cabecalho de
		// `GameServer.CorpoLargado.cs`) e o CADAVER (ver o do `DeixarOCadaver`). Os dois ficavam pra
		// tras numa zona que deixou de existir -- e o boneco ficava SEMPRE que havia piloto, porque o
		// `LargarOCorpo` e a porta do leme (`PilotarDaPonte`): quem esta ao leme deixou um na ponte. O
		// log dizia "2 ejetado(s)" e a `--naveteste` achava "1 preso": o log contava a LISTA, e nao
		// quem saiu dela.
		//
		// NENHUM DOS DOIS E EJETADO, e as duas saidas dao o desfecho do DM:
		//   * o BONECO sai pelo mesmo `RemoverNpc` com que o `VoltarProCorpo` o desfaz -- e o `del(HB)`
		//     do `end_pilot` (`ShipVessel.dm:219-222`). Ele nao tem estado proprio (a ficha e o corpo
		//     sao os do dono), entao nada se perde. O do piloto se resolve no passo 3; o de quem estava
		//     MEDITANDO a bordo acorda o dono no tique seguinte pela borda "o corpo sumiu do mundo"
		//     (`BordasDeQuemEstaFora`), que ja nomeia este caso e cai no destino de emergencia.
		//     **DIVERGENCIA DECLARADA**: o DM deixa esse `mind_dummy` no z orfao -- o `testDestroy` so
		//     move `M.client` (:255-256) -- e o `mind_exit` devolve o dono pro tile do boneco
		//     (`MindMeditate.dm:418-426`), ou seja pra dentro de um casco que nao existe mais:
		//     encalhado, que e o medo que a `ship_interior_zs` (:38) escreve;
		//   * o CADAVER se desfaz pela porta unica dele (`DesfazerOCadaver`). No DM ele e um
		//     `obj/mobCorpse` (`Corpse.dm:1`) e o `testDestroy` so percorre `mob`: ele fica no z orfao,
		//     onde ninguem mais chega. Sumir de vez e o mesmo desfecho, sem uma lista viva numa zona
		//     morta.
		//
		// E O NPC E EJETADO COMO GENTE, outra **DIVERGENCIA DECLARADA** (o `M.client` de :256 o deixaria
		// la dentro): aqui ele esta no `_players`, e um corpo simulado numa zona morta seria tiqueado pra
		// sempre sem ninguem pra ve-lo.
		// ================================================================================================
		var aBordo = ZoneList(dentro.Hash).ToList();
		int ejetados = 0, tirados = 0;
		foreach (ServerPlayer t in aBordo)
		{
			if (_players.ContainsKey(t.Id))
			{
				MoveToZone(t.Id, fora, PontoAoLadoDaNave(n, t));
				Avisar(t, $"{nome} EXPLODE. Você é arremessado pra fora.");
				ejetados++;
			}
			else if (t.ECadaver) { DesfazerOCadaver(t); tirados++; }
			else if (t.DonoDoCorpoLargado != 0) { RemoverNpc(t); tirados++; }
		}

		// 2b. as obras do interior -- pro lado do casco, soltas
		int obras = TirarAsObrasDaNave(n);

		// 3. o piloto volta pro PROPRIO corpo, ali mesmo
		// ============================ O RESTO DO `end_pilot` (`ShipVessel.dm:211-227`) ============================
		// O corpo dele saiu do mundo no passo 2, entao o `VoltarProCorpo` cai no ramo "o corpo nao estava
		// mais la" -- e o destino que ele recebe e ONDE O PILOTO JA ESTA: a zona e o ponto DELE, e nao o
		// `fora` da nave (quem manda na posicao do casco e o piloto, pelo `TickDasNaves`, e nao o
		// contrario). E o DM: o `end_pilot` apaga o boneco e NAO move o `M`, que fica no tile do casco
		// (quem move e o `return_to_interior`, e o `testDestroy` nao o chama).
		//
		// POR QUE O `VoltarProCorpo`, E NAO `BonecoLargado = null` AQUI: ele e o UNICO lugar que zera os
		// dois lados do espelho (ver o comentario dele). Sem esta volta o piloto seguiria "fora do corpo"
		// com um boneco que nao existe, e o tique seguinte (`BordasDeQuemEstaFora`) o arrastaria pro
		// destino de emergencia -- a Terra, do meio do espaco -- com a frase "algo atinge o seu corpo".
		// Antes deste passo era pior: o boneco ficava NA lista da zona morta, a borda nunca disparava, e
		// o piloto ficava fora do corpo ate deslogar -- o `LargarOCorpo` o recusava calado (nem meditar
		// nem pilotar outra nave), e o `Drop` o devolvia pro boneco, ou seja, gravava o save DENTRO da
		// nave destruida.
		//
		// SEM VIAGEM: o destino e onde ele JA esta, e o `VoltarProCorpo` nao chama o `MoveToZone` pra quem ja
		// esta no destino (ver o fim dele). Com a viagem, o cliente do piloto receberia um `ZoneChanged` pra a
		// MESMA zona e cobriria a tela pra recarregar o cenario no instante da explosao -- um piscar que o DM
		// nao tem. Pro piloto muda so o espelho: ele continua montado onde o casco estava, como no DM.
		//
		// A ORDEM ABAIXO E A DO `PararDePilotar`, a outra saida do leme: voo, volta, velocidade, ficha.
		// ==========================================================================================================
		if (piloto != null)
		{
			if (!piloto.NaveDevolveVoo) { piloto.Voando = false; piloto.Altitude = 0f; }
			VoltarProCorpo(piloto, "", piloto.Zone, piloto.Pos);
			RecalcularVelocidade(piloto);
			MandarFicha(piloto);
			// (2026-10-19) E O CHAO VOLTA A PESAR: aqui nao ha viagem (acima), e a gravidade so e reescrita na troca de zona -- sem esta linha o
			// piloto seguiria sentindo a do casco ate a proxima porta. Ver `GameServer.Leme.cs`.
			LargarOLeme(piloto);

			// O ALVO DA TECLA E MORRE JUNTO COM A NAVE. Sem esta linha o menu do casco continuaria
			// abrindo pra quem estava ao leme -- botoes de um veiculo que acabou de virar destroco,
			// e todos eles cairiam na recusa "não há nenhuma nave por perto".
			MandarVeiculo(piloto);
			MandarCombustivel(piloto);   // (2026-10-18) e a barra do tanque morre junto

			Avisar(piloto, $"{nome} se despedaça sob os seus pés.");
		}

		// 3b. (2026-10-18) QUEM OBSERVAVA ESTA NAVE DE FORA volta a si ALI MESMO, como o piloto: o olho ja estava onde o casco estava, e o
		// corpo dele (o boneco da ponte) saiu do mundo no passo 2. Sem isto a borda "o corpo sumiu" (`BordasDeQuemEstaFora`) o mandaria pro
		// destino de emergencia -- a Terra, do meio do espaco. Ver `GameServer.NaveObservar.cs`.
		foreach (int id in _observadores.ToList())
		{
			if (!_players.TryGetValue(id, out ServerPlayer? obs) || obs.ObservaNave != n.Id) continue;
			obs.ObservaNave = 0;
			obs.PilotoDaNaveObservada = 0;
			_observadores.Remove(id);
			MandarObservacao(obs, null);
			VoltarProCorpo(obs, "", obs.Zone, obs.Pos);
			MandarCombustivel(obs);
			Avisar(obs, $"{nome} explode diante dos seus olhos -- e você volta a si do lado de fora, onde o casco estava.");
		}

		// 4. a nave
		_naves.Remove(n);
		GravarNaves();

		// 5. as duas zonas
		MandarObras(fora);
		MandarObras(dentro);

		GD.Print($"[server] {nome} (#{n.Id}) foi destruida em {fora} -- {ejetados} ejetado(s)"
				 + (tirados > 0 ? $", {tirados} corpo(s) largado(s)/cadaver(es) tirado(s) do mundo" : "")
				 + (obras > 0 ? $", {obras} obra(s) arremessada(s) pra fora, solta(s)" : "")
				 + (autor != null ? $", por {autor.Name}" : ""));
		if (autor != null) Avisar(autor, $"{nome} vem abaixo.");
	}

	// =====================================================================
	// O QUE ESTAVA MONTADO DENTRO (dono, 2026-10-18)
	// =====================================================================
	/// <summary>
	/// ============================ QUANDO A NAVE ACABA, O QUE ESTAVA DENTRO SAI SOLTO ============================
	/// O dono: *"permita construir dentro da capital ship (gravidade , research etc mas nao paredes etc) e se ela explodir esses itens saem
	/// da nave sem estarem parafusados"*. Toda obra do interior vai pra zona de fora, ao lado do casco -- uma celula de chao livre por obra
	/// (<see cref="ChaoLivrePerto"/>, do primeiro anel em volta do casco) -- e sai SOLTA: o que tem parafuso no menu (`Interacoes.PedeParafuso`) o perde, e so volta a
	/// trabalhar quando quem a ergueu a aparafusar de novo; a lapide, a macieira e a Drill nao tem parafuso e ficam como estavam. O CAMPO DE
	/// GRAVIDADE DESLIGA: ele nao pede parafuso pra pulsar (`LerOsCampos`), e uma maquina de 50x arremessada pros destrocos esmagaria quem
	/// estivesse em volta. O resto do estado vai junto, porque a obra e a MESMA (o id, o deposito, a fornada, o pote com o preso -- a volta
	/// dele segue o pote, `PassoDosPotes`).
	///
	/// A MESMA PORTA SERVE A NAVE RECOLHIDA (`PegarNave`). La a recusa e pra GENTE (*"recusar e melhor que ejetar"*); uma maquina nao esta
	/// treinando, e recusar por ela travaria o recolher sempre que um passageiro com o codigo assentasse uma -- a obra so sai do chao pela
	/// mao de quem a ergueu (`PegarObra`).
	///
	/// A ORDEM E O QUE IMPEDE A OBRA ORFA: quem chama faz isto ANTES de tirar a nave da lista e do `naves.json`, e o mundo e gravado aqui
	/// mesmo -- se o servidor cair no meio, a obra ja esta do lado de fora e a nave ainda existe; nunca o contrario (obra gravada num
	/// interior sem nave, onde ninguem mais entra).
	///
	/// DIVERGENCIA DECLARADA: no DM a nave nao se recolhe, e o `testDestroy` so tira `mob` do z do interior (:249-260) -- o que estivesse
	/// construido la ficava num z que nenhum save carrega.
	/// ============================================================================================================
	/// </summary>
	/// <returns>Quantas obras sairam.</returns>
	private int TirarAsObrasDaNave(Nave n)
	{
		ZoneKey dentro = NaveGrande.ZonaDoInterior(n.Id);
		List<Obra> deDentro = [.. _noChao.Where(o => o.Zona.Equals(dentro))];
		if (deDentro.Count == 0 || ObrasFicamNaNaveDeTeste) return 0;

		ZoneKey fora = n.Zona;
		ZoneCollision? mapa = MapaDaZonaOuCatalogo(fora);
		List<Vec2> ocupados = [.. _noChao.Where(o => o.Zona.Equals(fora)).Select(o => new Vec2(o.X, o.Y))
			.Concat(NavesParadasEm(fora).Select(x => new Vec2(x.X, x.Y)))];
		List<ServerPlayer> corpos = ZoneList(fora.Hash);
		// AS ARREMESSADAS FICAM A TRES TILES UMA DA OUTRA: a mesa de pesquisa tem tres de largura, e a maquina que caisse na celula vizinha sumia
		// embaixo do desenho dela (a foto do `--diagcapital` no job96: o servidor dizia duas, a tela mostrava uma).
		List<Vec2> soltas = [];
		foreach (Obra o in deDentro)
		{
			Vec2 ponto = ChaoLivrePerto(fora, new Vec2(n.X, n.Y), 1, mapa, ocupados, corpos, soltas);
			ocupados.Add(ponto);
			soltas.Add(ponto);
			o.PorZona(fora);
			o.X = ponto.X;
			o.Y = ponto.Y;
			if (Interacoes.PedeParafuso(o.Tipo)) o.Aparafusada = false;
			if (o.Gravidade is { } g) { g.Grav = 0; g.MudaEm = 0; g.Cheias = null; }
		}
		GravarMundo();
		return deDentro.Count;
	}

	/// <summary>
	/// A CELULA DE CHAO LIVRE MAIS PERTO DE UM PONTO, pra uma coisa DENSA que vai ficar ali: a obra que sai da nave (do primeiro anel em volta
	/// do casco) e a nave que pousa sozinha (do proprio ponto, ao lado do berco -- `GameServer.NaveRumo.cs`). Anel por anel (a borda do
	/// quadrado de raio r em volta da celula do ponto), a primeira que serve de chao pela pergunta do assento (`Assentamento.DoLugar`, medida
	/// da propria celula: o alcance do braco nao conta aqui), sem obra nem nave a meio tile (`Assentamento.TemCoisaEm`) e sem corpo de pe nela
	/// ou encostado -- uma coisa densa em cima de alguem o prenderia. No espaco nao ha mapa e o vazio serve, como no
	/// <see cref="PontoAoLadoDaNave"/>. Sem nenhuma nos aneis, o proprio ponto: o ultimo recurso do DM pra gente (`if(!dest) dest =
	/// locate(src.x, src.y, src.z)`). O PONTO E O CENTRO DA CELULA, o mesmo que o fantasma do cliente manda pro `Posicionar`.
	/// </summary>
	/// <param name="espacadas">Coisas das quais a celula tem de ficar a <see cref="EspacoEntreObrasSoltas"/> (Chebyshev) -- as obras ja arremessadas.</param>
	private static Vec2 ChaoLivrePerto(ZoneKey zona, Vec2 perto, int doAnel, ZoneCollision? mapa, List<Vec2> ocupados, List<ServerPlayer> corpos,
		List<Vec2>? espacadas = null)
	{
		const int t = ZoneCollision.TileSize;
		(int hx, int hy) = CatalogoDeObras.Celula(perto.X, perto.Y);
		for (int r = doAnel; r <= AneisDeChaoLivre; r++)
			for (int dy = -r; dy <= r; dy++)
				for (int dx = -r; dx <= r; dx++)
				{
					if (Math.Abs(dx) != r && Math.Abs(dy) != r) continue;
					int cx = hx + dx, cy = hy + dy;
					var centro = new Vec2(cx * t + t / 2f, cy * t + t / 2f);
					if (Assentamento.DoLugar(mapa, centro, cx, cy, zona) != RecusaDeAssento.Pode) continue;
					if (Assentamento.TemCoisaEm(ocupados, centro)) continue;
					if (corpos.Any(c => Math.Abs(c.Pos.X - centro.X) < t && Math.Abs(c.Pos.Y + MoveRules.FeetOffsetY - centro.Y) < t)) continue;
					if (espacadas != null && espacadas.Any(s => Math.Max(Math.Abs(s.X - centro.X), Math.Abs(s.Y - centro.Y)) < EspacoEntreObrasSoltas)) continue;
					return centro;
				}
		return perto;
	}

	/// <summary>Quantos aneis o <see cref="ChaoLivrePerto"/> tenta: doze dao 624 celulas, mais do que uma nave cheia precisa.</summary>
	private const int AneisDeChaoLivre = 12;

	/// <summary>A distancia entre duas obras arremessadas da nave: tres tiles, a largura da mesa de pesquisa (o maior desenho de obra).</summary>
	private const float EspacoEntreObrasSoltas = 3 * ZoneCollision.TileSize;

	/// <summary>
	/// DEFEITO INJETADO (`--naveteste`, camada 6): a obra fica dentro da nave que acabou -- o DM, cujo `testDestroy` so tira `mob`: presa num
	/// interior onde ninguem mais entra. Lido pelo <see cref="TirarAsObrasDaNave"/>. Falso em jogo, sempre.
	/// </summary>
	internal static bool ObrasFicamNaNaveDeTeste;

	// =====================================================================
	// O RESGATE DE QUEM ENTROU E O SERVIDOR CAIU
	// =====================================================================
	/// <summary>
	/// ============================ ENTRAR NUMA NAVE QUE NAO EXISTE MAIS ============================
	/// O save guarda a `ZoneKey` inteira desde o `CharacterStore.cs:170-180`, entao quem deslogou
	/// dentro de uma nave volta EXATAMENTE pra `Interior("Nave", 7)`. Isso e o certo -- e o que faz a
	/// nave ser uma casa e nao um corredor -- e tem duas beiradas:
	///
	///   * A NAVE AINDA EXISTE: nao ha nada a fazer. A planta e uma funcao, nao um arquivo; ela
	///     nasce de novo na primeira pergunta que alguem fizer. Foi por isso que ela ficou sendo
	///     funcao, e nao um mapa gravado em disco com o resto do `naves.json`;
	///   * A NAVE FOI DESTRUIDA (ou recolhida) enquanto ele estava fora: ele acordaria num interior
	///     de uma nave que nao existe -- uma zona com chao, sem saida, e sem nenhuma nave pra
	///     desembarcar. O DM tem exatamente este medo escrito: a lista `ship_interior_zs` existe
	///     *"so logout/save can avoid stranding a player on a volatile interior z"* (:38).
	///
	/// A GUARDA DE ZONA MORTA QUE JA EXISTIA NO LOGIN so olha `KindPremade` (ver `GameServer.cs`), e
	/// e por isso que esta precisa existir: um interior nao e pre-feito, entao ele passava batido.
	/// ==========================================================================================
	/// </summary>
	private void ResgatarDeInteriorMorto(ServerPlayer pl)
	{
		if (!NaveGrande.EhInterior(pl.Zone, out int id)) return;
		if (_naves.Any(n => n.Id == id)) return;   // a nave continua de pe: nada a fazer

		GD.Print($"[server] {pl.Name} entrou dentro da nave #{id}, que nao existe mais -- devolvido ao berco");
		PousarNoBercoSemPacote(pl);
		Avisar(pl, "a nave em que você estava não existe mais. Você acorda em terra firme.");
	}

	// =====================================================================
	// O CANAL
	// =====================================================================
	private bool ComandoDaNaveGrande(ServerPlayer pl, string cmd, string arg = "")
	{
		switch (cmd)
		{
			case "nave_embarcar":
			{
				Nave? n = NavePerto(pl);
				if (n == null || !NaveGrande.EhNaveGrande(n.Tipo))
				{ Avisar(pl, "não há nenhuma Capital Ship por perto."); return true; }
				EmbarcarNaNaveGrande(pl, n);
				return true;
			}

			case "nave_sair": SairDaNave(pl); return true;
			case "nave_senha": CodigoDaNave(pl, arg); return true;

			// OS DOIS DA PONTE conferem o CONSOLE e nao a nave: estar dentro nao basta, e o
			// `set src in oview(1)` do DM. Ver `NaveDaPonteDe`.
			case "nave_observar":
			case "nave_pilotar":
			{
				Nave? n = NaveDaPonteDe(pl);
				if (n == null)
				{
					// PILOTANDO, O CONSOLE ESTA A UM MUNDO DE DISTANCIA: quem esta ao leme nao esta na
					// ponte, e sem esta linha ele nao teria como LARGAR o leme -- exatamente o mesmo
					// buraco que fez a camada 1 precisar da aba Nav.
					//
					// (2026-10-18) ...E SE O NAV SYSTEM ESTAVA LIGADO, o destino vem no argumento e a nave segue sozinha (`ComecarARumarSozinha`).
					if (cmd == "nave_pilotar" && NaveDoPiloto(pl) is { } minha
						&& NaveGrande.EhNaveGrande(minha.Tipo))
					{ PararDePilotar(pl, minha); ComecarARumarSozinha(pl, minha, arg); return true; }

					// (2026-10-18) OBSERVANDO, o console tambem esta a um mundo de distancia: o mesmo verbo devolve o olho ao corpo na ponte
					// (a pagina da tecla E de quem observa -- `Interacoes.DoObservador`). Ver `GameServer.NaveObservar.cs`.
					if (cmd == "nave_observar" && EhOlhoDeFora(pl))
					{ PararDeObservar(pl, "você volta ao seu corpo, na ponte."); return true; }

					Avisar(pl, "você precisa estar no console da ponte, no canto da nave.");
					return true;
				}
				if (cmd == "nave_observar") ObservarDaPonte(pl, n); else PilotarDaPonte(pl, n);
				return true;
			}

			default: return false;
		}
	}
}
