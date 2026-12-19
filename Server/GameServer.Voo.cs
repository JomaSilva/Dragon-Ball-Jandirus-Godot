using Jandirus.Core.Combat;
using Jandirus.Core.World;
using Jandirus.Net;

namespace Jandirus.Server;

/// <summary>
/// O VOO, LADO DO SERVIDOR.
///
/// As formulas vivem no <see cref="Voo"/> (Core), porque o cliente preve com as mesmas. Aqui mora
/// o que e DECISAO: quem pode levantar voo, quanto ja pagou, quando cai, e o que acontece ao
/// encostar no teto.
///
/// ============================ O QUE MUDA DE VERDADE COM A ALTURA ============================
/// Uma coisa so, e e a que importa: acima de <see cref="Voo.AlturaQueAtravessa"/> o passo deixa de
/// consultar o mapa. Nao ha "colisao de voo" paralela -- o `MoveRules` ja aceita `mapa` nulo, e
/// passar nulo E o `isflying` do original. As duas pontas fazem a mesma escolha pelo mesmo numero,
/// entao nao ha divergencia possivel entre o que o cliente andou e o que o servidor aceita.
/// ===========================================================================================
/// </summary>
public partial class GameServer
{
	/// <summary>
	/// DE QUANTO EM QUANTO TEMPO VOAR PAGA BP -- 0,2 s, que e o `sleep_tiem = 2` do `mob/proc/Stats()`
	/// (`Stats.dm:125`), o laco de onde o `Flight_Gain()` e chamado (`Stats.dm:414`).
	///
	/// E o MESMO 0,2 s do <c>TicksPorFicha</c> (6 tiques de 30 Hz). Nao virou uma referencia aquele
	/// campo porque o voo mede tempo DECORRIDO (`dt`) e nao tiques contados: se um quadro vier longo,
	/// o acumulador paga o que se passou, e o contador de tiques nao pagaria.
	/// </summary>
	private const float SegundosPorGanhoDeVoo = 0.2f;

	/// <summary>
	/// UM DECALQUE PRA ZONA INTEIRA -- o unico caminho de servidor pro <c>Client/Decalques.cs</c>.
	///
	/// Vai pra todo mundo da zona, e nao so pro dono: uma marca no chao e cenario, e cenario que so
	/// uma pessoa ve nao e cenario. Canal confiavel, porque um decalque perdido nao volta -- ao
	/// contrario da posicao, que o proximo snapshot conserta sozinho.
	/// </summary>
	/// <param name="peca">
	/// SO PRO <see cref="Protocol.Decal.Membro"/>: qual recorte da folha `Body Parts Bloody` cai no
	/// chao. Vai no fio SO quando o tipo e esse -- os outros sete decalques nao pagariam o byte pra
	/// escrever zero, e este e um pacote que numa briga sai varias vezes por segundo.
	///
	/// O CAMPO E PUBLICO NO SENTIDO DO JOGO e isso e deliberado: amputacao ja e informacao de zona
	/// inteira (os quatro bits de membro arrancado do `S2C.Feridas`), e a peca no chao e a MESMA
	/// informacao com outro desenho. O que ela NAO leva e numero nenhum de ficha -- nem vida, nem
	/// dano, nem de quem era o corpo. Quem assiste ve um braco no chao, que e o que ele veria.
	/// </param>
	private void MandarDecalque(ZoneKey zona, Protocol.Decal tipo, Vec2 onde, Facing dir,
								PecaDeCorpo peca = PecaDeCorpo.Nenhuma)
	{
		// (2026-10-26) A CRATERA E A TRILHA FICAM UM DIA DO JOGO NO CHAO, e o servidor as guarda pra quem chegar depois -- ver `GuardarMarca`.
		if (Protocol.MarcaDeDestruicao(tipo)) GuardarMarca(zona, tipo, onde, dir);

		var w = Protocol.Begin(Protocol.S2C.Decalque);
		w.Put((byte)tipo);
		w.PutVec(onde);
		w.Put((byte)dir);
		// O BYTE CONDICIONAL. Ver o parametro `peca`: o leitor do cliente le pela MESMA condicao
		// (`GameClient`), entao as duas pontas concordam sem precisar de tamanho no pacote.
		if (tipo == Protocol.Decal.Membro) w.Put((byte)peca);

		// A BANCADA ESCUTA AQUI, pela mesma razao das escutas de `GameServer.FormasTeste.cs`: um
		// decalque termina num `Peer.Send` e pacote que saiu no fio nao volta. A pergunta que so
		// daqui se responde e a do vacuo -- "o arremesso no espaco carimbou cratera no nada?" --, e
		// ela e sobre um pacote que NAO devia sair. Ausencia nao deixa rastro em lugar nenhum.
		//
		// DEPOIS DO PACOTE PRONTO E COM OS BYTES: e o fio que a bancada da peca le, e nao os
		// argumentos -- ver `EscutaDeDecalques`. `CopyData` porque o writer e reusado no envio.
		// Nula em jogo: uma comparacao contra null por decalque.
		EscutaDeDecalques?.Add((zona.Hash, tipo, w.CopyData()));

		foreach (ServerPlayer o in ZoneList(zona.Hash))
			o.Peer?.Send(w, Protocol.ChannelReliable, LiteNetLib.DeliveryMethod.ReliableOrdered);
	}

	/// <summary>A skill que destrava tudo isto. O nome mora no Core, com o resto do desvio do voo.</summary>
	private const string SkillDoVoo = Jandirus.Core.Skills.DegrausDoPort.SkillDoVoo;

	/// <summary>`--vooteste`: quem entrar ja sabe voar. Ver a leitura dos argumentos em GameServer.cs.</summary>
	private bool _vooDeTeste;

	/// <summary>
	/// ESTE CORPO PAGA O KI DO VOO?
	///
	/// ============================ A BANCADA NAO PODE SER ADMIN ============================
	/// Admin nao paga -- e o `freeflight` do original. So que o host E SEMPRE ADMIN neste port (por
	/// IP, ver `GameServer.Admin.cs`), e a bancada roda com `--host` numa janela so. Sem esta
	/// excecao, o teste do custo mediria um jogador que nao paga NADA: as tres conferencias mais
	/// importantes (custo de decolagem, dreno por segundo e queda por exaustao) passariam a
	/// verificar zero contra zero, e uma formula errada nunca seria pega.
	///
	/// Entao `--vooteste` tambem tira o freeflight. E o mesmo espirito das outras flags: elas
	/// removem o que ATRAPALHA MEDIR, nunca o que esta sendo medido.
	/// =====================================================================================
	/// </summary>
	/// <remarks>
	/// (2026-10-13) O ADMIN PASSOU A PAGAR. O dono: *"voar parece q n ta gastando energia, olha no DM como era e
	/// aplique a logica aqui tb"* -- e ele e o admin da casa: voava de graca por esta linha. O `freeflight` do DM
	/// e um modulo de ciborgue (`Cyborgs.dm:785-815`), e nao um privilegio de admin; a isencao so sobrevive atras
	/// do botao de defeito da bancada.
	/// </remarks>
	private bool PagaPeloVoo(ServerPlayer pl) => _vooDeTeste || !Jandirus.Core.Stats.Cansaco.VooSemPisoDeTeste || !EhAdmin(pl);

	/// <summary>
	/// A PROFICIENCIA DE AGORA, com o piso do nivel ja aplicado.
	///
	/// ============================ POR QUE O PISO E APLICADO AQUI ============================
	/// No original quem escreve `flightability = 25` e o `after_learn()`/`effector()` no instante
	/// em que a skill sobe de nivel (`flying.dm:73,80`). Copiar isso exigiria um gancho de
	/// "subiu de nivel" que o port nao tem -- e ganchos de evento sao onde nasce o defeito de
	/// "aconteceu enquanto ninguem escutava" (personagem que subiu de nivel offline, save antigo,
	/// nivel concedido por admin).
	///
	/// Ler o piso a cada consulta da o MESMO resultado sem depender de ter escutado o momento
	/// certo, e e barato: uma comparacao. O valor sobe e e gravado de volta, entao a proficiencia
	/// ganha voando (que pode passar do piso) nao e perdida.
	/// ======================================================================================
	/// </summary>
	private static double HabilidadeDeVoo(ServerPlayer pl)
	{
		double piso = Voo.HabilidadeDoNivel(NivelDeVoo(pl));
		// QUEM DESTRAVOU PELA MAESTRIA DE KI entra com o piso do nivel 1 do DM. Sem isto ele voaria
		// com `flightability = 1`, e 80/1 = 80 de Ki so pra sair do chao -- um portao que se abre
		// mas nao deixa passar. (E o NPC que voa pelo PODER tambem -- ver `VoaPeloPoder`.)
		if (piso < Voo.HabilidadeNivel1 && (DestravouPelaMaestria(pl) || VoaPeloPoder(pl))) piso = Voo.HabilidadeNivel1;
		if (pl.Ficha.flightability < piso) pl.Ficha.flightability = piso;
		return pl.Ficha.flightability;
	}

	// (2026-12-15, o pedido 389) O perfil permite o voo, mas sozinho nao ensina a voar. Dar a skill no primeiro nivel
	// abre a mesma porta do jogador sem dar maestria de Ki, sem baixar um nivel maior e sem depender dos 2 mil de BP.
	private static void EnsinarOVooAoNpc(ServerPlayer npc)
	{
		npc.Perfil = npc.Perfil with { Voa = true };
		if (!npc.Livro.Sabe(SkillDoVoo)) npc.Livro.Dar(SkillDoVoo);
		if (npc.Niveis.Nivel(SkillDoVoo) < 1) npc.Niveis.Por(SkillDoVoo, 1);
	}

	/// <summary>O nivel da skill de voo -- 0 pra quem nem aprendeu.</summary>
	private static int NivelDeVoo(ServerPlayer pl)
		=> pl.Livro.Sabe(SkillDoVoo) ? pl.Niveis.Nivel(SkillDoVoo) : 0;

	/// <summary>A raiz da arvore de Ki. Sobe meditando (2 por tique) e voando (2) -- Mind.dm:81.</summary>
	private const string SkillDoKi = Jandirus.Core.Skills.DegrausDoPort.SkillDoKi;

	/// <summary>
	/// METADE DA MAESTRIA DO KI: onde o voo aparece sozinho.
	///
	/// O NUMERO MORA NO CORE (`DegrausDoPort.MaestriaQueDestravaVoo`), porque a FICHA do Ki Unlocked tem de
	/// dizer o mesmo nivel em que esta porta abre: enquanto ele so existia aqui, a tela repetia o DM (voo no
	/// 30) e o servidor abria no 50 -- foi o que o dono leu no playtest de 2026-10-12.
	/// </summary>
	public const int MaestriaQueDestravaVoo = Jandirus.Core.Skills.DegrausDoPort.MaestriaQueDestravaVoo;

	/// <summary>
	/// ESTE CORPO PODE VOAR?
	///
	/// ============================ POR QUE NAO E MAIS UM VERB DE SKILL ============================
	/// A primeira versao pos "Voar" e "Velocidade de voo" como botoes na aba de skills, atras da
	/// skill `/datum/skill/flying`. O dono cortou os dois: voar tem que LIBERAR SOZINHO ao chegar em
	/// metade da maestria do Ki, e antes disso nem aparecer.
	///
	/// E melhor assim, e por um motivo que vale anotar: voar deixa de ser uma compra e passa a ser
	/// uma CONSEQUENCIA de treinar Ki -- que e como o jogo conta que voar e controle de energia, e
	/// nao um item de lista. Quem medita chega la sem precisar saber que existia uma skill pra
	/// comprar.
	///
	/// A skill `flying` do DM continua valendo (quem a tiver voa pelo caminho antigo, e ela e que da
	/// os pisos de 25/75 de proficiencia): as duas portas levam ao mesmo lugar.
	/// ============================================================================================
	/// </summary>
	private static bool PodeVoar(ServerPlayer pl)
		=> NivelDeVoo(pl) >= 1 || DestravouPelaMaestria(pl) || VoaPeloPoder(pl) || VoaPelaCarapaca(pl);

	/// <summary>
	/// (2026-10-17) A LARVA DO BIO-ANDROIDE VOA -- o adendo do dono (ela se enterra pra se esconder, e voa). Sem a skill e sem a maestria: e da
	/// carapaca.
	/// </summary>
	private static bool VoaPelaCarapaca(ServerPlayer pl) => Jandirus.Core.Races.BioAndroids.EmLarva(pl.Ficha);

	private static bool DestravouPelaMaestria(ServerPlayer pl)
		=> pl.Niveis.Nivel(SkillDoKi) >= MaestriaQueDestravaVoo;

	/// <summary>
	/// (2026-10-16) O NPC DO MUNDO DE 2 MIL DE BP PRA CIMA SABE VOAR -- a metade da PORTA da regra do dono (a outra e o perfil, no
	/// nascimento: `PerfilDeCombate.PeloPoder`). Perguntada a cada vez, entao o NPC que cresce passando da linha aprende ali. So o NPC
	/// do mundo (`EhNpcDoMundo`): o jogador continua abrindo o voo pela maestria de Ki, e o clone pelo que o dono dele sabe.
	/// </summary>
	private static bool VoaPeloPoder(ServerPlayer pl)
		=> EhNpcDoMundo(pl) && Jandirus.Core.Ai.PerfilDeCombate.VoaPeloPoder(pl.Ficha.BP);

	/// <summary>
	/// O NIVEL QUE VALE pra tudo que o DM decidia pelo nivel da skill `flying` -- inclusive o
	/// treino da proficiencia.
	///
	/// ============================ SEM ISTO, QUEM DESTRAVA POR MAESTRIA NUNCA MELHORA ============================
	/// `Voo.SubirHabilidade` recusa nivel 0 (no DM, quem nao tem a skill nao treina voo). Como quem
	/// abre o voo pela maestria de Ki tem nivel 0 na skill `flying`, ele voaria a vida inteira com
	/// `flightability` travado em 25 -- pagaria sempre o custo mais caro e nunca melhoraria, sem nada
	/// na tela explicando por que.
	///
	/// Destravar por maestria vale como nivel 1: o mesmo piso, e o mesmo direito de treinar.
	/// =========================================================================================================
	/// </summary>
	private static int NivelEfetivoDeVoo(ServerPlayer pl)
		=> Math.Max(NivelDeVoo(pl), DestravouPelaMaestria(pl) || VoaPeloPoder(pl) || VoaPelaCarapaca(pl) ? 1 : 0);

	/// <summary>
	/// LIGAR E DESLIGAR O VOO -- o verb `Fly` (`flying.dm:84-96`).
	///
	/// O original cobra o Ki de decolagem NA HORA de ligar e nao devolve nada ao pousar. Pousar e
	/// de graca e nunca falha, entao aqui tambem: quem quer descer, desce.
	/// </summary>
	private void AlternarVoo(ServerPlayer pl)
	{
		// A AREA DE ESPERA DO TORNEIO: ninguem levanta voo esperando a vez (o teclado esta fechado).
		if (PresoNoTorneio(pl.Id)) { Avisar(pl, "voce esta na area de espera do torneio: sem voar ate a sua vez."); return; }
		// COM UM ATAQUE DE KI NA MAO A ALTURA NAO MUDA -- ver `AlturaPresaPeloKi`.
		if (AlturaPresaPeloKi(pl)) { Avisar(pl, "voce esta com um ataque de ki na mao: a altura so muda depois de solta-lo."); return; }
		if (!PodeVoar(pl))
		{
			Avisar(pl, $"voce ainda nao sente o proprio Ki o bastante pra voar "
				+ $"(maestria de Ki {pl.Niveis.Nivel(SkillDoKi)} de {MaestriaQueDestravaVoo} -- medite pra treinar).");
			return;
		}

		if (pl.Voando)
		{
			// DESLIGAR NAO TELEPORTA PRO CHAO. O corpo passa a descer sozinho pelo tique -- e o que
			// separa "pousar" de "cair", e o unico jeito de o pouso ter duracao na tela.
			pl.Voando = false;
			MandarEfeito(pl, "voo", 0);
			Avisar(pl, "voce comeca a descer.");
			return;
		}

		// ============================ O MORTO DO OUTRO MUNDO VOA ============================
		// No DM **nao ha gate nenhum de `dead` no voo**: o morto e `Un_KO()`'d antes de subir pro alem
		// (`Death.dm:86-89`) e `move = 1` e escrito quatro vezes no proprio `Death()`. E preciso: o
		// planeta do Sr. Kaioh fica no mesmo z6, do outro lado da Snake Way.
		//
		// O CORTE FICA NO CADAVER, e nao na morte: durante os 15 s em que o corpo esta caido no chao
		// do mundo dos vivos (`Alem.MsNoChao`) ele nao decola -- seria um boneco desenhado DEITADO
		// subindo. `MortoDePe` responde as duas coisas com uma pergunta so. Ver `Core/World/Alem.cs`.
		if (pl.Ficha.KO || (pl.Ficha.dead && !pl.MortoDePe))
		{ Avisar(pl, "nao da pra voar assim."); return; }

		double custo = Voo.CustoParaLigar(HabilidadeDeVoo(pl), pl.VooRapido) * pl.Ficha.FatorDeKiDoEstado;   // (2026-11-01, o pedido 220) o morto paga 25% menos
		if (pl.Ficha.Ki < custo) { Avisar(pl, "voce esta cansado demais pra voar."); return; }

		pl.Ficha.Ki -= custo;
		pl.Voando = true;
		// LEVANTAR VOO DESLIGA O NADO -- `savant.swim = 0` (`flying.dm:112`, dentro do
		// `start_flying`). E a outra metade do par: `AlternarNado` desliga o voo. Sem as duas, um
		// corpo poderia estar nos dois estados e pagar os dois Kis ao mesmo tempo.
		//
		// SEM AVISO: quem apertou "voar" em cima da agua nao precisa ler que parou de nadar -- ele
		// esta subindo, que e o que ele pediu.
		PararDeNadar(pl, null);
		MandarEfeito(pl, "voo", -1);
		Avisar(pl, "voce comeca a pairar.");
	}

	/// <summary>
	/// O SUPERFLIGHT VIROU O SHIFT -- nao ha mais verb pra ele.
	///
	/// ============================ POR QUE O VERB SAIU ============================
	/// No DM `Superflight` e um verb que ALTERNA uma marcha (`flying.dm:98-105`), e eu portei assim:
	/// um botao chamado "Velocidade de voo" na aba de skills. O dono cortou -- "seria so apertar
	/// shift enquanto voa pra ter o mesmo efeito de blur de quando corre, porem voando".
	///
	/// Ele esta certo e a razao e de CONTROLE, nao de gosto: no chao, correr ja e segurar shift. Ter
	/// uma marcha de voo que se liga por menu e se esquece ligada obriga o jogador a lembrar de um
	/// estado invisivel que drena o Ki dele — e `450/flightability` por tique e o dreno mais caro do
	/// jogo. Preso ao shift, a marcha existe exatamente enquanto o dedo esta la.
	///
	/// O `flightspeed` do original continua sendo o mesmo campo e a mesma formula: so mudou quem o
	/// escreve. Ver a chamada em `GameServer.Input`.
	/// =============================================================================
	/// </summary>
	private static void MarchaDeVoo(ServerPlayer pl, bool shift)
		=> pl.VooRapido = shift && pl.Voando;

	/// <summary>
	/// O TIQUE DO VOO. Roda no tique CHEIO, junto da forma e da carga, e pelo mesmo motivo: os tres
	/// mexem no MESMO Ki. Rodar em cadencias diferentes faria o saldo depender da ordem em que os
	/// relogios se cruzam.
	/// </summary>
	/// <summary>
	/// ============================ COM UM ATAQUE DE KI NA MAO, A ALTURA FICA ONDE ESTA (2026-10-07) ============================
	/// Um raio guarda a altura em que NASCEU (`Projetil.Altitude`, copiada do dono no disparo) e a cauda dele
	/// e a mao do dono. O `PodeMexerOCorpo` ja plantava o corpo no chao enquanto ele carrega, segura um raio
	/// ou disputa -- mas so no PLANO: a altura nunca passou por aquele funil. Subir, descer, pousar ou cair
	/// levava o corpo embora das proprias maos, e o feixe ficava saindo do ar ate 160 px abaixo (ou acima)
	/// dele. Foi uma das tres coisas que o dono viu como *"parece q eles as vezes se mexem durante a colisao"*.
	///
	/// VALE PRO JOGADOR E PRA IA, e nao so pra IA: e a mesma frase do `PodeMexerOCorpo` ("quem esta com um
	/// raio na mao nao escolhe pra onde vai"), dita pro terceiro eixo.
	///
	/// A QUEDA TAMBEM ESPERA. Quem perde o voo com o raio na mao (o Ki acabando numa disputa, que cobra dos
	/// dois) nao despenca no meio dela: fica onde esta ate soltar, e cai depois. A disputa acaba sozinha
	/// quando o Ki chega a 1 (`LadoOk`), entao ninguem fica pendurado.
	/// =========================================================================================================================
	/// </summary>
	private bool AlturaPresaPeloKi(ServerPlayer pl) => EnraizadoPorKi(pl.Id) || _emEmbateDeKi.ContainsKey(pl.Id);

	private void TickDoVoo(ServerPlayer pl, float dt)
	{
		// ============================ QUEM ESTA NO COLO NAO TEM VOO PROPRIO ============================
		// *"se vc apertar o botao de grab 2 vezes e VOAR, a pessoa agarrada vai ser considerada como
		// VOANDO tb NA MESMA ALTITUDE q vc"* -- e a altura dela e escrita pelo `LevarNoColo`
		// (`GameServer.Agarrao.cs`), copiada de quem carrega, trinta vezes por segundo.
		//
		// SEM ESTA LINHA OS DOIS BRIGAM PELO MESMO CAMPO. O carregado tem `Altitude > 0` e `Voando`
		// FALSO (ele nao paga Ki de voo -- quem paga e quem carrega), e essa combinacao e exatamente
		// a de quem PERDEU o voo no ar: o ramo de queda logo abaixo o puxaria pro chao a 16 tiles por
		// segundo enquanto o agarrao o traz de volta pra cima, no mesmo tique. O corpo nao cairia (o
		// agarrao escreve depois), mas a altura ficaria serrilhada e o Ki de ninguem explicaria por que.
		//
		// A ALTURA CONTINUA CUIDADA por quem a escreve, e ela volta a ser deste tique no instante em
		// que o agarrao solta -- ai `Voando` falso com altura vira queda de novo, que e o certo: quem
		// e largado a vinte tiles CAI.
		// ==========================================================================================
		if (SendoCarregado(pl)) return;

		// ARREMESSADO NO AR (dono, 2026-09-07): a altura fica onde estava ate o corpo parar. Nem a
		// exaustao nem o nocaute o derrubam no meio do voo de um golpe -- ele nao encosta no chao, e
		// e por isso que nao ha sulco nem cratera (o `RastroVale` pergunta pela altura). Cai depois.
		if (pl.TiquesDeVoo > 0 && pl.ArremessadoNoAr) return;

		// QUEM CAIU, CAI. Nocaute e morte tiram o voo na hora (`KO.dm:71` faz `isflying=0`), mas a
		// altura sobra -- e o corpo desce sozinho pelo trecho de queda logo abaixo.
		//
		// MORRER VOANDO DERRUBA -- e isso continua valendo, e e o certo: quem morre no ar cai. O que
		// mudou e que o morto que ja esta DE PE no Outro Mundo nao e derrubado a cada tique (senao o
		// voo de la seria ligado e desligado 30 vezes por segundo). Mesma pergunta do gate de cima.
		if (pl.Voando && (pl.Ficha.KO || (pl.Ficha.dead && !pl.MortoDePe)))
		{
			pl.Voando = false;
			MandarEfeito(pl, "voo", 0);
		}

		if (!pl.Voando)
		{
			if (pl.Altitude <= 0f)
			{
				pl.Altitude = 0f;
				// (v0.2.1) A NAVE POUSADA DECOLA COM A TECLA DE SUBIR -- ver `DecolarANavePousada` (`GameServer.Nave.cs`).
				// Um bool e, pra quem aperta subir no chao, uma varredura da lista de naves: ninguem mais paga nada.
				if (pl.QuerSubir) DecolarANavePousada(pl);
				return;
			}
			if (AlturaPresaPeloKi(pl)) return;   // a queda espera o raio acabar
			DescerAte(pl, 0f, Voo.QuedaPorSegundo * dt);
			return;
		}

		// ============================ EM CENA O VOO NEM COBRA NEM TREINA ============================
		// Ver `GameServer.Formas.EmCena`. Quem se transforma no ar continua no ar -- e o terceiro dos
		// relogios que mexem no MESMO Ki (o comentario do `Tick()` ja os chama de irmaos por isso).
		// Sem esta guarda, congelar o dreno da forma nao resolveria nada pra quem estivesse voando:
		// o custo do voo esvaziaria o tanque durante os 140 s da cena do SSJ3 do mesmo jeito.
		//
		// A PROFICIENCIA PARA JUNTO pelo mesmo motivo da maestria da forma: ela e paga POR ESTE custo
		// (`flying.dm:34,40` -- voar e o unico jeito de ela subir), e manter o ganho com o preco
		// congelado seria treino de graca por assistir a uma cinematica.
		//
		// A ALTURA, LOGO ABAIXO, CONTINUA SENDO CUIDADA: corpo preso nao pode cair do ceu, e descer
		// nao custa Ki nenhum.
		//
		// (2026-10-18) E AO LEME TAMBEM NAO: quem paga o voo da nave e o tanque dela (o dono escolheu "so combustivel"), entao
		// nem o Ki desce nem a proficiencia sobe -- ver `AoLemeQuemPagaEANave`, `GameServer.Combustivel.cs`.
		// =======================================================================================
		if (!EmCena(pl) && !AoLemeQuemPagaEANave(pl))
		{
			// ============================ O CUSTO, LITERAL ============================
			// `Stats.dm:411-427`. O gasto so acontece com `Ki > 5`; abaixo disso o original desliga o
			// voo e diz "You're exhausted.". Admin nao paga -- e o `freeflight` de la.
			// ==========================================================================
			if (PagaPeloVoo(pl))
			{
				if (pl.Ficha.Ki > Voo.KiQueDerruba)
				{
					// ============================ VOAR TREINA O CORPO ============================
					// `Stats.dm:414`: o `Flight_Gain()` e chamado AQUI DENTRO -- depois do `if(!freeflight)`
					// (que e o `PagaPeloVoo`), depois do `if(Ki>5)` (que e o `KiQueDerruba`) e ANTES do
					// desconto de Ki logo abaixo. As tres condicoes sao as de la, nesta ordem: admin com
					// voo de graca nao treina, e quem esta prestes a cair tambem nao.
					//
					// A CADENCIA E O UNICO AJUSTE. Ver `ServerPlayer.SegundosDeVooSemGanho`: o tique daqui
					// e 30 Hz e o do `Stats()` e 5 Hz, entao pagar direto renderia 6x o original.
					//
					// ============ O `lastloc` DO ORIGINAL E UM DEFEITO, E ELE FOI PORTADO ============
					// `Movement.dm:6-11` declara `var/lastloc` LOCAL ao proc. Local nasce nulo em toda
					// chamada, entao `lastloc != loc` e SEMPRE verdadeiro e a guarda "so quando sai do
					// lugar" nunca funcionou no BYOND: la o voo paga todo tique do `Stats()`, parado ou
					// nao. Portamos o COMPORTAMENTO observado (paga sempre) e nao a intencao do nome,
					// porque a regra deste projeto e formula 1:1 com o que o original de fato faz.
					// O irmao `Swim_Gain()` NAO tem esse defeito: o `lastdir` dele e var de mob
					// (`Movement.dm:1-4`), e por isso o nado de verdade so paga na troca de direcao.
					// =================================================================================
					pl.SegundosDeVooSemGanho += dt;
					if (pl.SegundosDeVooSemGanho >= SegundosPorGanhoDeVoo)
					{
						pl.SegundosDeVooSemGanho -= SegundosPorGanhoDeVoo;
						pl.Ficha.FlightGain();
					}

					// (2026-10-13) ...E COM UM PISO EM FRACAO DO TANQUE pro corpo de jogador: o custo do DM e Ki
					// absoluto, e some conforme o tanque cresce -- ver `Jandirus.Core.Stats.Cansaco.KiDoVooPorSegundo`.
					pl.Ficha.Ki -= Jandirus.Core.Stats.Cansaco.KiDoVooPorSegundo(pl.Ficha, Voo.CustoPorSegundo(HabilidadeDeVoo(pl), pl.VooRapido),
															pl.VooRapido, comPiso: !EhNpcDoMundo(pl)) * dt;
				}
				else
				{
					pl.Voando = false;
					MandarEfeito(pl, "voo", 0);
					Avisar(pl, "voce esta exausto.");
					return;
				}
			}

			// A PROFICIENCIA SOBE VOANDO (`flying.dm:34,40`) -- e o unico jeito de ela subir.
			pl.Ficha.flightability = Voo.SubirHabilidade(
				HabilidadeDeVoo(pl), NivelEfetivoDeVoo(pl), pl.VooRapido, dt);
		}

		// ---------------------------- a altura ----------------------------
		if (AlturaPresaPeloKi(pl)) return;   // o custo de voar ja foi cobrado acima; so a altura fica parada
		if (pl.QuerDescer)
		{
			DescerAte(pl, 0f, Voo.DescidaPorSegundo * dt);
		}
		else if (pl.QuerSubir)
		{
			pl.Altitude = MathF.Min(Voo.AlturaMaxima, pl.Altitude + Voo.SubidaPorSegundo * dt);
			if (pl.Altitude >= Voo.AlturaMaxima) TentarRomperAAtmosfera(pl);
		}
		else if (pl.Altitude < Voo.AlturaDePairar)
		{
			// SEM PEDIR NADA, O CORPO PAIRA. Ligar o voo e um gesto so; a altura de pairar e a
			// altura em que voar JA FAZ o que o original fazia (passar por cima do cenario).
			pl.Altitude = MathF.Min(Voo.AlturaDePairar, pl.Altitude + Voo.SubidaPorSegundo * dt);
		}
	}

	/// <summary>
	/// DESCE, E SE CHEGOU NO CHAO, POUSA.
	///
	/// ============================ O POUSO DENTRO DA PEDRA ============================
	/// Este e um problema que o original NAO tinha e que a altura cria: la voar nunca tirou o corpo
	/// da colisao do turf denso de verdade -- `isflying` deixava ENTRAR, mas o mob continuava no
	/// mesmo z, num mapa onde nao havia "por cima". Aqui da pra sobrevoar uma montanha e soltar a
	/// tecla em cima dela.
	///
	/// Sem tratamento, o corpo pousa dentro de parede e fica preso: o `MoveRules.Advance` tem um
	/// escape ("ja preso dentro de parede: deixa sair") que devolve o passo cheio, mas ele so
	/// funciona se houver pra onde ir -- no meio de um macico de rocha, todo passo cai em parede
	/// de novo. O jogador ficaria imovel num lugar de onde nao da pra sair andando.
	///
	/// A saida e procurar chao livre em espiral a partir do ponto e desviar o pouso pra la.
	/// ================================================================================
	/// </summary>
	private void DescerAte(ServerPlayer pl, float piso, float passo)
	{
		pl.Altitude = MathF.Max(piso, pl.Altitude - passo);
		if (pl.Altitude > 0f) return;

		pl.Altitude = 0f;
		pl.Voando = false;

		ZoneCollision? mapa = MapaDaZonaOuCatalogo(pl.Zone);

		// ============================ A PERGUNTA VAI COM O **MODO** ============================
		// `Occupied` sem modo e a pergunta A PE, e a pe a agua para -- entao pousar em cima do lago
		// caia no desvio do "pousou dentro da pedra": o corpo era teleportado pra margem e o tique
		// seguinte apagava o nado por falta de agua embaixo. Quem larga o voo em cima da agua
		// NADANDO tem que continuar nadando; quem larga a pe continua sendo desviado, porque agua
		// nao serve de chao (`ClasseDeAgua.ServeDeChao`).
		//
		// O modo e lido DEPOIS de zerar a altura e o voo, logo acima: aqui `noAr` ja e falso e a
		// resposta e a do corpo POUSADO, que e sobre quem esta se perguntando.
		//
		// (Era a quinta chamada esquecida do `ClasseDeAgua.ModoDe` -- as outras quatro sao o passo do
		// cliente, a validacao do servidor, o passo da IA e o arremesso.)
		ModoDeTravessia modo = ModoDeTravessiaDe(pl);
		// (2026-12-18, o pedido 447) Se a caixa cruza a borda, o chao debaixo dela inclui a margem oposta.
		if (mapa != null && MoveRules.Occupied(mapa, pl.Pos, modo, planeta: Espaco.EhPlaneta(pl.Zone))
			&& ChaoLivrePerto(mapa, pl.Pos) is { } saida)
		{
			pl.Pos = saida;
			// O IDIOMA DO DESLOCAMENTO PELO SERVIDOR, igual ao do dash e do Zanzoken: carimba a
			// sequencia (os pacotes que o cliente ja mandou sao da posicao velha e nao opinam),
			// abre a janela de correcao esperada (senao isto conta como violacao) e manda a
			// correcao com sequencia + posicao.
			pl.LastInputMs = NowMs();
			pl.CorrecaoEsperadaAte = NowMs() + 500;
			pl.SeqDoTeleporte = pl.SeqInput;
			var w = Protocol.Begin(Protocol.S2C.Correction);
			w.Put(pl.SeqInput);
			w.PutVec(pl.Pos);
			pl.Peer?.Send(w, Protocol.ChannelReliable, LiteNetLib.DeliveryMethod.ReliableOrdered);
			// A MENSAGEM DEIXOU DE CITAR ROCHA porque o desvio deixou de ser so por rocha: quem
			// larga o voo **a pe** em cima do lago cai neste mesmo desvio, porque o modo dele e
			// `APe` e agua nao serve de chao (`ClasseDeAgua.ServeDeChao`). Dizer "rocha" pra quem
			// pousou num rio seria a tela contando outra historia.
			//
			// (Quem esta NADANDO nao passa por aqui: o modo lido logo acima e `Nadando`, a agua nao
			// o bloqueia e o pouso segue reto -- que e exatamente o ponto daquele bloco.)
			Avisar(pl, "nao dava pra pousar ai -- voce desce ao lado.");
		}

		MandarEfeito(pl, "voo", 0);
		MandarEfeito(pl, "pouso", -1);
		AvisarDoPousoDaNave(pl);   // (v0.2.1) ao leme, quem pousou foi a NAVE -- e ela diz como sair do chao
	}

	/// <summary>
	/// O chao livre mais proximo, em espiral por anel de celulas. Nulo se nao houver nenhum ate
	/// <see cref="RaioDoPouso"/> -- e ai nao ha o que fazer de melhor do que pousar onde esta.
	/// </summary>
	private const int RaioDoPouso = 12;

	private static Vec2? ChaoLivrePerto(ZoneCollision mapa, Vec2 centro)
	{
		int cx = (int)MathF.Floor(centro.X / ZoneCollision.TileSize);
		int cy = (int)MathF.Floor(centro.Y / ZoneCollision.TileSize);

		for (int r = 1; r <= RaioDoPouso; r++)
		{
			for (int dx = -r; dx <= r; dx++)
			for (int dy = -r; dy <= r; dy++)
			{
				// so a CASCA do quadrado: o miolo ja foi visto nos aneis anteriores
				if (Math.Abs(dx) != r && Math.Abs(dy) != r) continue;

				var p = new Vec2((cx + dx + 0.5f) * ZoneCollision.TileSize,
								 (cy + dy + 0.5f) * ZoneCollision.TileSize);
				// (2026-12-18, o pedido 447) O pouso de emergencia mantem a margem de seguranca de sempre.
				if (mapa.NaBordaEm(p)) continue;
				if (!MoveRules.Occupied(mapa, p)) return p;
			}
		}
		return null;
	}

	/// <summary>
	/// DEFEITO INJETADO (bancada `--espacovooteste`): quem rompe a atmosfera voando volta a chegar ao espaco SEM VOO -- o jogo de antes de
	/// 2026-10-20, que com a regra nova o deixaria parado no vazio. Lido pela propria linha do <see cref="TentarRomperAAtmosfera"/>. Falso em
	/// jogo, sempre.
	/// </summary>
	internal static bool ChegaSemVooNoEspacoDeTeste;

	/// <summary>
	/// NO TETO, COM OS PORTOES DO `Space_Flight` -- sai do planeta. Sem eles, para e diz por que.
	///
	/// O original nao tem teto de altitude: la o `Space_Flight` e um verb com portoes fixos
	/// (`Mindo.dm:162`) que espera 5 s e teleporta. O que muda aqui e so o GESTO -- em vez de
	/// escolher um verb num menu, sobe-se ate nao dar mais. Os portoes sao os mesmos, e o
	/// <see cref="Decolar"/> que leva pro espaco tambem.
	/// </summary>
	private void TentarRomperAAtmosfera(ServerPlayer pl)
	{
		if (Espaco.EhEspaco(pl.Zone)) return;

		// (2026-10-27) O NPC DO MUNDO NAO SAI DO PLANETA VOANDO (dono: *"NPC nao sai do planeta voando"*). O caso que abriu a regra: o Freeza de
		// Namek segue a ALTURA do alvo (`QuerSubirPara`, no cerebro), e quando um jogador subiu pro espaco ele bateu no teto atras e saiu como
		// jogador -- a tropa fugiu, as esferas cairam, e no espaco um tiro dele derrubou Namek (a outra metade: `AtingirMundoComKi`). No teto o
		// NPC fica no ar, calado (ninguem le o aviso). A carona continua: quem o leva e outro corpo, e por outra porta.
		if (EhNpcDoMundo(pl)) return;

		// (v0.2.1) AO LEME, QUEM ROMPE A ATMOSFERA E A NAVE -- os tres portoes abaixo sao do CORPO que voa sozinho (o
		// `Space_Flight`, `Mindo.dm:162`), e uma nave existe justamente pra levar quem nao os tem. Ver
		// `RomperAAtmosferaComANave` (`GameServer.Nave.cs`).
		if (!NaveSoSaiPeloMenuDeTeste && NaveDoPiloto(pl) is { } nave) { RomperAAtmosferaComANave(pl, nave); return; }

		// (2026-10-19) COM ESFERA DO DRAGAO NA MOCHILA O TETO NAO ROMPE: ela nao sai do planeta (dono). A recusa vem ANTES de desligar o
		// voo -- quem bate no teto continua no ar, e ouve por que, no intervalo do aviso do teto. Ver `GameServer.EsferasNaMochila.cs`.
		string presas = PorQueAsEsferasPrendem(pl);
		// (2026-10-21) ...E DA CAVERNA E DA SALA DO TEMPO O TETO TAMBEM NAO ROMPE (dono), na mesma hora e pelo mesmo caminho: antes de
		// desligar o voo, com o aviso no intervalo do teto. Sem esta linha o corpo perdia o voo e caia no chao da caverna a cada subida (o
		// `Decolar` ainda recusaria, mas depois do voo ja desligado). Ver `GameServer.SubZonas.cs`.
		if (presas.Length == 0) presas = SemCeuPraRomper(pl);
		if (presas.Length == 0 && Voo.PodeRomperAAtmosfera(pl.Ficha.Ki, pl.Ficha.expressedBP, HabilidadeDeVoo(pl)))
		{
			pl.Voando = false;
			pl.Altitude = 0f;
			pl.VooRapido = false;
			Decolar(pl);
			// (2026-10-20) ...E CHEGA VOANDO (dono): no espaco so se anda voando (`ParadoNoEspaco`, `GameServer.Espaco.cs`), e quem subiu
			// voando continua no ar do outro lado. O `MoveToZone` do `Decolar` apaga o voo de toda troca de zona ("o voo nao atravessa a
			// porta"); aqui ele volta, na altura de pairar -- a mesma de quem liga o voo la em cima --, sem cobrar a decolagem de novo e sem
			// o "voo" desligado no fio. Se o `Decolar` recusou, o corpo ficou no planeta e o voo cai como sempre caiu.
			if (Espaco.EhEspaco(pl.Zone) && !ChegaSemVooNoEspacoDeTeste) { pl.Voando = true; pl.Altitude = Voo.AlturaDePairar; }
			else MandarEfeito(pl, "voo", 0);
			return;
		}

		long agora = NowMs();
		if (agora < pl.AvisoDeTetoAte) return;
		pl.AvisoDeTetoAte = agora + 4000;
		if (presas.Length > 0) { Avisar(pl, presas); return; }

		// O AVISO DIZ QUAL PORTAO FALTA. "Voce nao consegue" nao ensina nada -- e o jogador que nao
		// sabe o que falta tenta a mesma coisa de novo.
		string falta = pl.Ficha.Ki < Voo.KiParaEspaco
			? $"Ki (precisa de {Voo.KiParaEspaco:0}, voce tem {pl.Ficha.Ki:0})"
			: pl.Ficha.expressedBP < Voo.BpParaEspaco
				? $"poder (precisa de {Voo.BpParaEspaco:0} de BP expresso)"
				: "treino de voo";
		Avisar(pl, $"voce bate no limite da atmosfera e nao rompe: falta {falta}.");
	}

	/// <summary>
	/// O corpo PASSA por cima do cenario agora? E o unico lugar que responde isso, e as duas pontas
	/// perguntam a ele (o cliente pela copia em <c>LocalPlayer</c>).
	/// </summary>
	private static bool AtravessandoCenario(ServerPlayer pl)
		=> Voo.AtravessaCenario(pl.Altitude);

	/// <summary>
	/// <paramref name="a"/> ALCANCA <paramref name="o"/> pela ALTURA? Ver <see cref="Voo.PodeAcertar"/>.
	///
	/// CUIDADO: e assimetrico. `AlcancaPelaAltura(a, o)` e `AlcancaPelaAltura(o, a)` dao respostas
	/// diferentes quando um esta pairando rasante e o outro no chao -- e essa diferenca E a regra.
	/// </summary>
	private static bool AlcancaPelaAltura(ServerPlayer a, ServerPlayer o)
		=> Voo.PodeAcertar(Voo.Andar(a.Altitude), Voo.Andar(o.Altitude));
}
