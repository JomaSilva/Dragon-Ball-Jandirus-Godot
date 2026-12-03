using Godot;
using Jandirus.Core.Npc;
using Jandirus.Core.World;
using Jandirus.Net;
using Tarefa = System.Threading.Tasks.Task;

namespace Jandirus.Client;

/// <summary>
/// O ROBO DO CUI E DAS FORCAS GINYU NA SAGA DO FREEZA (`--diagginyu`, 2026-11-05, o pedido 230 e a correcao dele): as fotos de tudo, como o
/// dono pede (*"N esqueça de tirar foto de tudo pra revisao"*). Com janela e com `--host`, nascendo Humano no campo aberto da Terra, a cadeia
/// arrumada com a saga Saiyajin ja vencida:
///   G1. 19 mil na Terra nada; 20 mil: os 7 dias do Freeza -- foto `dginyu-1-marco`;
///   G2. sete dias depois, a cena da chegada do Cui -- foto `dginyu-2-cui-chega`;
///   G3. em Namek, o Cui e o exercito do Freeza -- foto `dginyu-3-cui-e-o-exercito`;
///   G4. o Cui cai e avisa: as Forcas Ginyu estao chegando -- e a tropa fica -- foto `dginyu-4-cui-avisa`;
///   G5. a cena da chegada do Guldo, a primeira das cinco -- foto `dginyu-5-guldo-chega`;
///   G6. as cinco pods UMA AO LADO DA OUTRA, cada um ao lado da sua, so o Guldo lutando -- foto `dginyu-6-as-cinco-pods`;
///   G7. o Guldo cai e o Recoome entra na luta -- foto `dginyu-7-recoome-entra`;
///   G8. Recoome, Burter e Jeice caem, e o Ginyu entra -- foto `dginyu-8-ginyu-entra`;
///   G9. o Ginyu cai: o Freeza vem depois, e os soldados continuam -- foto `dginyu-9-ginyu-cai`;
///   G10. no prazo, a cena do Freeza, com a tropa no planeta -- foto `dginyu-10-freeza-aparece`;
///   G11. os seis lado a lado, de frente: as folhas do Cui, do Guldo, do Burter e do Ginyu, o Jeice vermelho, o Recoome maior, a armadura em
///        todos -- e (G11e, o pedido 231) o Cui, o Guldo, o Burter e o Ginyu carecas, o Jeice e o Recoome com o cabelo deles -- foto
///        `dginyu-11-os-seis`;
///   G12. (o pedido 231) um soldado do Freeza de cada folha da tropa, lado a lado, todos carecas -- foto `dginyu-12-soldados-carecas`.
///
/// O contra-exemplo de cada regra do servidor e a MUTACAO do ciclo (`ag/ginyu`), medida na `--ginyuteste`; as da tela (a pele em matiz e o
/// porte do Recoome) sao medidas aqui.
///
///     Godot --path . --host --rede 13062 --campoteste 8 --horateste 0.5 --semfauna --diagginyu --raca Human --conta bancada_ginyu_r --nome Kakarotto
/// </summary>
public partial class RoboDasForcasGinyu : Node
{
	private readonly List<string> _linhas = [];
	private readonly List<string> _falhas = [];
	private readonly List<string> _ditas = [];

	private static GameClient? C => GameClient.Instance;
	private static Jandirus.Server.GameServer? S => Jandirus.Server.GameServer.Instance;
	private const float T = 32f;

	/// <summary>O modo de tinta em MATIZ do `CharacterVisual` (o `Tinta.ModoMatiz`, privado la): o da pele cravada do Jeice.</summary>
	private const int ModoMatiz = 1;

	private static readonly string[] AsCinco = ["guldo", "recoome", "burter", "jeice", "ginyu"];

	private void Conferir(bool ok, string oque)
	{
		_linhas.Add((ok ? "  ok    " : "  FALHA ") + oque);
		if (!ok) _falhas.Add(oque);
	}

	public override void _Ready() => _ = Rodar();

	private async Tarefa Rodar()
	{
		try { await Percurso(); }
		catch (Exception e) { Conferir(false, $"o roteiro correu ate o fim sem excecao ({e.GetType().Name}: {e.Message})"); GD.Print(e.ToString()); }
		Fechar();
	}

	private void Ouvir(Protocol.Fala canal, string quem, string texto) => _ditas.Add(texto);
	private bool Disse(string trecho) => _ditas.Any(t => t.Contains(trecho, StringComparison.Ordinal));
	private string UltimasDitas() => string.Join(" | ", _ditas.TakeLast(3));

	private async Tarefa Percurso()
	{
		bool pronto = await Ate(() => C is { Connected: true, LocalId: > 0 } && World.Instancia != null && S != null, 60);
		Conferir(pronto, "em 60 s o cliente conectou, o mundo nasceu, e o servidor esta neste processo");
		if (!pronto || C is not { } cli || S is not { } srv) return;
		int eu = cli.LocalId;
		await Segundos(1.5);
		GD.Print("[dginyu] ===== O CUI E AS FORCAS GINYU (dono, 2026-11-05, o pedido 230) =====");
		srv.EmbateDeFoto_CeuLimpo(eu);
		cli.Falou += Ouvir;
		try { await ASaga(cli, srv, eu); }
		finally { cli.Falou -= Ouvir; }
	}

	private async Tarefa ASaga(GameClient cli, Jandirus.Server.GameServer srv, int eu)
	{
		// ---------------------------------------------------------------- G1: 20 mil na Terra, os 7 dias do Freeza
		srv.PalcoGN_Preparar(eu, 19_000);
		await Segundos(2.5);
		bool calado = srv.PalcoSY_Fase("freeza_namek") == "Adormecida";
		srv.PalcoSY_Bp(eu, 20_000);
		bool avisou = await Ate(() => Disse("Ele chegara em 7 dias"), 6);
		await Segundos(0.6);
		Fotografar("user://dginyu-1-marco.png");
		Conferir(calado && avisou && srv.PalcoSY_Fase("freeza_namek") == "Contando",
				 "G1. COM 20 MIL NA TERRA COMECAM OS 7 DIAS DO FREEZA (*\"quando baterem 20k de bp na terra vai acontecer os 7 dias do freeza\"*): com 19 mil "
				 + $"nada; com 20 mil, o aviso dos 7 dias [19 mil calado {calado}; namek {srv.PalcoSY_Fase("freeza_namek")}; ouvi: {UltimasDitas()}]");
		srv.PalcoSY_Bp(eu, 500_000);   // o jogador aguenta a saga (o marco ja bateu)

		// ---------------------------------------------------------------- G2: sete dias, a cena do Cui
		srv.PalcoSY_PularDias(7);
		bool cenaC = await Ate(() => CenaDaChegada.NaTelaDeTeste is { } c && c.NomeDeTeste.Contains("Cui", StringComparison.OrdinalIgnoreCase), 8);
		await Segundos(1.6);
		Fotografar("user://dginyu-2-cui-chega.png");
		Conferir(cenaC && Disse("desembarca com o exército"),
				 $"G2. SETE DIAS DEPOIS O CUI APARECE EM NAMEK COM O EXERCITO DO FREEZA: a cena da chegada dele na tela de todos [cena {cenaC}; ouvi: {UltimasDitas()}]");

		// ---------------------------------------------------------------- G3: em Namek, o Cui e o exercito
		await Ate(() => CenaDaChegada.NaTelaDeTeste == null, 8);
		ZoneKey namek = ZoneKey.Premade("Namek");
		bool foi = srv.PalcoGN_IrPraNamek(eu) && await Ate(() => NaTela(cli, namek), 25);
		srv.EmbateDeFoto_CeuLimpo(eu);
		await Segundos(1.0);
		// O FOTOGRAFO VAI ATE O CUI, ao ar livre (na r3 ele ficou dentro da casa onde se nasce em Namek), e o Cui fica tres tiles acima dele
		if (srv.PalcoSY_Chefe("cui") is { } cuiLa) srv.PalcoSY_PertoDe(eu, cuiLa.Corpo.Pos + new Vec2(0, 3 * T));
		await Segundos(1.0);
		if (srv.PalcoSY_PosicaoDe(eu) is not { } aqui) { Conferir(false, "(montagem) o jogador esta em Namek"); return; }
		srv.PalcoSY_ChefePerto("cui", aqui + new Vec2(0, -3 * T));
		int vieram = srv.PalcoT_SoldadosEmVolta(eu);
		await Segundos(1.2);
		Fotografar("user://dginyu-3-cui-e-o-exercito.png");
		string folhaDoCui = FolhaNaTela(srv, "cui");
		(int dePe, _) = srv.PalcoT_Tropa();
		Conferir(foi && folhaDoCui == CapangasDoFreeza.Folhas[0] && dePe > 0 && vieram > 0,
				 "G3. EM NAMEK, O CUI NA FOLHA DO DONO (`Race Kui`) E O EXERCITO DO FREEZA EM VOLTA (*\"cui vai aparecer la junto com o exercito do freeza\"*) "
				 + $"[em Namek {foi}; folha na tela {Arquivo(folhaDoCui)}; soldados {dePe}, perto {vieram}]");

		// ---------------------------------------------------------------- G4: o Cui cai e avisa, e a tropa fica
		srv.PalcoSY_Derrubar("cui", eu);
		bool aviso = await Ate(() => Disse("FORÇAS ESPECIAIS GINYU estão chegando em Namek"), 6);
		await Segundos(2.0);
		Fotografar("user://dginyu-4-cui-avisa.png");
		(int ficaram, _) = srv.PalcoT_Tropa();
		Conferir(aviso && AsCinco.All(m => srv.PalcoSY_Chefe(m) == null) && ficaram > 0 && !Disse("fogem de Namek"),
				 "G4. O CUI CAI E O JOGO AVISA QUE AS FORCAS GINYU ESTAO CHEGANDO -- ninguem chegou ainda, e os soldados FICAM (*\"em todas as etapas os "
				 + $"soldados ja estao no planeta\"*) [soldados {ficaram}; ouvi: {UltimasDitas()}]");

		// ---------------------------------------------------------------- G5: as cinco pods, e a cena do Guldo
		// A GUERRA LONGE DA FILA: na r5 os soldados brigavam com os Namekuseijins em volta, e uma explosao derrubou quatro das cinco pods antes
		// da foto. A tropa volta a desembarcar depois dela (a G9 ainda a conta no planeta).
		srv.PalcoGN_TropaLongeDaFila(eu);
		srv.PalcoGN_ApressarAChegada();
		bool cinco = await Ate(() => AsCinco.All(m => srv.PalcoSY_Chefe(m) != null), 8);
		srv.PalcoTP_GuldoSemFolego();   // (o pedido 230g) este robo e da fila e da ordem: o Guldo nao para o tempo no meio das fotos (`--diagtempo` prova)
		bool cenaG = await Ate(() => CenaDaChegada.NaTelaDeTeste is { } c && c.NomeDeTeste.Contains("Guldo", StringComparison.OrdinalIgnoreCase), 8);
		await Segundos(1.6);
		Fotografar("user://dginyu-5-guldo-chega.png");
		Conferir(cinco && cenaG && Disse("Cinco space pods caem em Namek"),
				 $"G5. NO PRAZO AS CINCO CHEGAM: o chat conta as cinco pods, e a cena do Guldo abre a fila delas [cinco {cinco}; cena {cenaG}; ouvi: {UltimasDitas()}]");

		// ---------------------------------------------------------------- G6: a fila das pods
		// AS CINCO CENAS DE CHEGADA VAO EM FILA (uma a cada 7 s): o robo espera a fila acabar -- na r3 a foto do Ginyu entrando pegou a do Recoome
		// ...E A ULTIMA CENA SAI DA FILA ANTES DE APARECER: a fila do servidor esvazia quando a do Ginyu e mandada, e o cliente so a desenha
		// depois -- na r4 e na r5 a espera acabou nessa fresta e a foto da fila saiu com a cena do Ginyu. Espera a fila esvaziar, a ultima cena
		// aparecer e sair.
		await Ate(() => !srv.PalcoGN_CenasNaFila(), 45);
		await Ate(() => CenaDaChegada.NaTelaDeTeste != null, 3);
		await Ate(() => CenaDaChegada.NaTelaDeTeste == null, 10);
		await Segundos(0.5);
		List<Vec2> pods = srv.PalcoGN_PodsDaFila();
		if (pods.Count < 5) { Conferir(false, $"(montagem) as cinco pods da fila estao anotadas [{pods.Count}]"); return; }
		Vec2 meio = new((pods.Min(p => p.X) + pods.Max(p => p.X)) / 2, pods.Average(p => p.Y));
		// um tile e meio ao sul do meio da fila: as cinco na faixa livre da tela (na r3, seis tiles ao sul, elas sairam do quadro)
		srv.PalcoSY_PertoDe(eu, meio + new Vec2(0, 1.5f * T));
		// A CAMERA MAIS ABERTA SO NESTA FOTO (o zoom 2, o do menu): a fila tem doze tiles, e no zoom 3 as pods das pontas caem embaixo dos paineis
		int zoomGuardado = Boot.Config.Zoom;
		Boot.Config.Zoom = 2;
		World.Instancia?.AplicarZoom(2);
		await Segundos(1.5);
		Fotografar("user://dginyu-6-as-cinco-pods.png");
		Boot.Config.Zoom = zoomGuardado;
		World.Instancia?.AplicarZoom(zoomGuardado);
		bool podsNaTela = pods.All(p => cli.Obras.Any(o => o.Tipo == "Spacepod" && (o.Pos - new Vector2(p.X, p.Y)).Length() < 2));
		srv.PalcoGN_TropaDesembarcaDeNovo();
		bool soOGuldo = !srv.PalcoSY_Observando("guldo") && AsCinco.Skip(1).All(srv.PalcoSY_Observando);
		Conferir(podsNaTela && soOGuldo,
				 "G6. AS CINCO PODS UMA AO LADO DA OUTRA (*\"as 5 space pods vao pousar uma do lado da outra\"*), cada um ao lado da sua -- e so o Guldo luta, "
				 + $"os outros esperam a vez [pods na tela {podsNaTela}; so o Guldo luta {soOGuldo}]");

		// ---------------------------------------------------------------- G7: o Guldo cai, o Recoome entra
		srv.PalcoSY_Derrubar("guldo", eu);
		bool recoome = await Ate(() => Disse("vez do grande Recoome") && !srv.PalcoSY_Observando("recoome"), 6);
		await Segundos(1.0);
		Fotografar("user://dginyu-7-recoome-entra.png");
		Conferir(recoome && srv.PalcoSY_Observando("burter"), $"G7. O GULDO CAI E O RECOOME ENTRA NA LUTA, com a fala dele -- o Burter ainda espera [ouvi: {UltimasDitas()}]");

		// ---------------------------------------------------------------- G8: ate o Ginyu
		foreach ((string cai, string fala) in new[] { ("recoome", "mais rápido do que eu"), ("burter", "Vocês vão pagar por isso"), ("jeice", "Capitão Ginyu luta pessoalmente") })
		{
			srv.PalcoSY_Derrubar(cai, eu);
			await Ate(() => Disse(fala), 6);
			await Segundos(0.4);
		}
		bool ginyu = Disse("Capitão Ginyu luta pessoalmente") && srv.PalcoSY_Chefe("ginyu") != null && !srv.PalcoSY_Observando("ginyu");
		await Segundos(0.6);
		Fotografar("user://dginyu-8-ginyu-entra.png");
		Conferir(ginyu, $"G8. UM DE CADA VEZ ATE O FIM: o Recoome, o Burter e o Jeice caem, e o Capitao Ginyu entra por ultimo [ouvi: {UltimasDitas()}]");

		// ---------------------------------------------------------------- G9: o Ginyu cai; o Freeza vem depois, e a tropa fica
		srv.PalcoSY_Derrubar("ginyu", eu);
		bool caiu = await Ate(() => Disse("O CAPITÃO GINYU FOI DERROTADO"), 6);
		await Segundos(1.5);
		Fotografar("user://dginyu-9-ginyu-cai.png");
		await Ate(() => srv.PalcoT_Tropa().DePe > 0, 6);   // a tropa voltou a desembarcar depois da foto da fila (a G5 a tirou de perto)
		(int naEspera, _) = srv.PalcoT_Tropa();
		Conferir(caiu && srv.PalcoSY_Chefe("freeza_namek") == null && naEspera > 0,
				 "G9. O GINYU CAI: o Freeza ainda nao apareceu (ele vem alguns minutos depois), e os soldados continuam no planeta "
				 + $"[soldados {naEspera}; ouvi: {UltimasDitas()}]");

		// ---------------------------------------------------------------- G10: no prazo, o Freeza aparece
		srv.PalcoGN_ApressarAChegada();
		bool cenaF = await Ate(() => CenaDaChegada.NaTelaDeTeste is { } c && c.NomeDeTeste.Contains("Freeza", StringComparison.OrdinalIgnoreCase), 8);
		await Segundos(1.6);
		Fotografar("user://dginyu-10-freeza-aparece.png");
		(int comOFreeza, _) = srv.PalcoT_Tropa();
		Conferir(cenaF && srv.PalcoSY_Chefe("freeza_namek") != null && comOFreeza > 0 && Disse("Freeza chegou a Namek"),
				 "G10. NO PRAZO O FREEZA APARECE (*\"dps deles passam alguns minutos e freeza aparece\"*), com a cena da chegada -- e a tropa ainda no planeta "
				 + $"[cena {cenaF}; soldados {comOFreeza}; ouvi: {UltimasDitas()}]");
		await Ate(() => CenaDaChegada.NaTelaDeTeste == null, 10);

		// ---------------------------------------------------------------- G10b: o Freeza da saga nao se absorve antes da ultima forma (o pedido 232k)
		// O FREEZA VEM PRO LADO DO JOGADOR, NO CHAO, E CAI NA FORMA 1 (o salto e o nocaute de producao); o jogador tem a absorcao de cauda no
		// livro (a do bio-androide, que o meio-sangue tem na arvore): o "Absorver" pela porta do verbo, o jogo recusa com o nome dele, nenhuma
		// execucao abre, e ele continua ali. Depois o palco volta: o Freeza de pe, onde estava.
		(bool armouF, string ouviuF, bool execucaoF, string comoF) = srv.PalcoBB_AbsorverOChefeCaido(eu, "freeza_namek");
		if (execucaoF) srv.PalcoBB_ChefeDePeDeNovo(eu, "freeza_namek");   // a execucao que nao devia abrir fecha ja: em cinco segundos ela consumiria o caido
		bool recusouF = await Ate(() => Disse("ele ainda guarda uma transformação"), 5);
		await Segundos(0.8);
		Fotografar("user://dginyu-10b-freeza-nao-se-absorve.png");
		bool freezaFicou = srv.PalcoSY_Chefe("freeza_namek") is { } oFreeza && Boneco(oFreeza.Corpo.Id) != null;
		Conferir(armouF && recusouF && !execucaoF && freezaFicou && ouviuF.Contains("não se deixa absorver: ele ainda guarda uma transformação"),
				 "G10b. O FREEZA DA SAGA NAO SE ABSORVE ANTES DA ULTIMA FORMA (o dono, perguntado: *\"Sim, estender\"*): com o Freeza nocauteado a um tile, "
				 + "o \"Absorver\" do jogador ouve a recusa do jogo com o nome dele (no chat), nenhuma execucao abre, e ele continua no mundo e na minha tela "
				 + $"[armou {armouF} ({comoF}); recusou no chat {recusouF}; execucao aberta {execucaoF}; o Freeza ficou {freezaFicou}; o servidor disse: {ouviuF}]");
		srv.PalcoBB_ChefeDePeDeNovo(eu, "freeza_namek");
		await Segundos(0.8);

		// ---------------------------------------------------------------- G11: os seis lado a lado
		List<int> seis = srv.PalcoGN_OsSeisLadoALado(eu);
		bool osSeis = await Ate(() => seis.Count == 6 && seis.All(i => Boneco(i) != null && World.Instancia?.LookDeTeste(i) != null), 8);
		await Segundos(1.4);
		Fotografar("user://dginyu-11-os-seis.png");
		Conferir(osSeis, $"G11. OS SEIS LADO A LADO, DE FRENTE: Cui, Guldo, Recoome, Burter, Jeice e o Ginyu [{seis.Count} corpos]");
		if (osSeis) OsSeisNaTela(seis);
		srv.PalcoGN_TirarOsSeis(seis);

		// ---------------------------------------------------------------- G12: os soldados carecas (o pedido 231)
		List<int> soldados = srv.PalcoGN_SoldadosLadoALado(eu);
		bool osSoldados = await Ate(() => soldados.Count == FolhasDaTropa.Folhas.Length
										 && soldados.All(i => Boneco(i) != null && World.Instancia?.LookDeTeste(i) != null), 8);
		await Segundos(1.4);
		Fotografar("user://dginyu-12-soldados-carecas.png");
		Conferir(osSoldados && soldados.All(i => Boneco(i) is { TemCabeloVisivelDeTeste: false }),
				 "G12. OS SOLDADOS DO FREEZA CARECAS NA TELA (*\"Os soldados do freeza [...] n deveriam ter cabelo\"*): um de cada folha da tropa, nenhum "
				 + $"com a camada de cabelo [{soldados.Count} soldados: "
				 + string.Join(", ", soldados.Select(i => $"{Arquivo(Boneco(i)?.FolhaDoCorpoDeTeste)} {(Boneco(i)?.TemCabeloVisivelDeTeste == true ? "COM CABELO" : "careca")}"))
				 + "]");
		srv.PalcoGN_TirarOsSeis(soldados);
	}

	/// <summary>As reguas da tela nos seis da foto -- a ordem e a do palco: Cui, Guldo, Recoome, Burter, Jeice, Ginyu.</summary>
	private void OsSeisNaTela(List<int> seis)
	{
		CharacterVisual? cui = Boneco(seis[0]), guldo = Boneco(seis[1]), recoome = Boneco(seis[2]), burter = Boneco(seis[3]), jeice = Boneco(seis[4]), ginyu = Boneco(seis[5]);
		bool folhas = cui?.FolhaDoCorpoDeTeste == CapangasDoFreeza.Folhas[0] && ginyu?.FolhaDoCorpoDeTeste == CapangasDoFreeza.Folhas[1]
					  && burter?.FolhaDoCorpoDeTeste == CapangasDoFreeza.Folhas[2] && guldo?.FolhaDoCorpoDeTeste == CapangasDoFreeza.Folhas[3];
		Conferir(folhas, "G11a. AS FOLHAS DO DONO NA TELA: o Cui (`Race Kui`), o Ginyu (`Race Ginyu`), o Burter (`Alien, Burter`) e o Guldo (`Alien, Guldo`) "
						 + $"[{Arquivo(cui?.FolhaDoCorpoDeTeste)}, {Arquivo(ginyu?.FolhaDoCorpoDeTeste)}, {Arquivo(burter?.FolhaDoCorpoDeTeste)}, {Arquivo(guldo?.FolhaDoCorpoDeTeste)}]");

		(Vector3 Cor, int Modo)? pele = jeice?.TintaDoCorpoDeTeste;
		bool vermelho = pele is { Modo: ModoMatiz } p && p.Cor.X > 0.7f && p.Cor.Y < 0.3f && p.Cor.Z < 0.3f;
		Conferir(vermelho, "G11b. O JEICE DE PELE VERMELHA NA TELA (*\"usa o body de um humano mas com pele vermelha\"*): a folha de humano pintada em MATIZ "
						   + $"de vermelho [tinta {pele?.Cor} modo {pele?.Modo}]");

		float tamR = recoome?.TamanhoDoCorpo ?? 0, tamJ = jeice?.TamanhoDoCorpo ?? 0;
		float razao = tamJ > 0 ? tamR / tamJ : 0;
		Conferir(razao is >= 1.15f and <= 1.25f,
				 $"G11c. O RECOOME 20% MAIOR NA TELA (*\"escala de tamanho 20% maior q uma pessoa normal\"*): o mesmo corpo de humano do Jeice, 1,2 vez o tamanho dele [Recoome {tamR:0.##}, Jeice {tamJ:0.##}, razao {razao:0.##}]");

		bool armadura = seis.All(i => World.Instancia?.LookDeTeste(i) is { } l && l.Ap.Roupa.Exists(r => r.Caminho.Contains("Armor 8", StringComparison.Ordinal)));
		Conferir(armadura, "G11d. OS SEIS DE ARMADURA DOS SOLDADOS DO FREEZA (*\"todos eles usam a armadura dos soldados de freeza\"*)");

		// (2026-11-05, o pedido 231) OS CARECAS NA TELA, pela camada de cabelo do boneco: o Cui, o Guldo, o Burter e o Ginyu sem nenhuma; o Jeice e
		// o Recoome com a deles -- o contra-exemplo, e a prova de que a regua ve o cabelo quando ele esta la
		bool? Cabelo(CharacterVisual? v) => v?.TemCabeloVisivelDeTeste;
		Conferir(new[] { cui, guldo, burter, ginyu }.All(v => v != null && !v.TemCabeloVisivelDeTeste) && Cabelo(jeice) == true && Cabelo(recoome) == true,
				 "G11e. O CUI, O GULDO, O BURTER E O GINYU CARECAS NA TELA (*\"cui, guldo e ginyu n deveriam ter cabelo\"*, e o Burter perguntado), e o "
				 + $"Jeice e o Recoome com o cabelo deles [cabelo na tela: Cui {Cabelo(cui)}, Guldo {Cabelo(guldo)}, Burter {Cabelo(burter)}, "
				 + $"Ginyu {Cabelo(ginyu)}, Jeice {Cabelo(jeice)}, Recoome {Cabelo(recoome)}]");
	}

	/// <summary>A folha do corpo que o boneco deste chefe veste na tela agora ("" = sem boneco).</summary>
	private static string FolhaNaTela(Jandirus.Server.GameServer srv, string molde) =>
		srv.PalcoSY_Chefe(molde) is { } c ? Boneco(c.Corpo.Id)?.FolhaDoCorpoDeTeste ?? "" : "";

	private static CharacterVisual? Boneco(int id) =>
		(World.Instancia?.FindChild($"Remoto{id}", true, false) as RemotePlayer)?.GetNodeOrNull<CharacterVisual>("Visual");

	private static string Arquivo(string? caminho) => caminho is { Length: > 0 } c ? System.IO.Path.GetFileNameWithoutExtension(c) : "-";

	private static bool NaTela(GameClient cli, ZoneKey z) =>
		cli.Zone.Equals(z) && World.Instancia?.ZonaMontadaDeTeste == z.Hash && TelaDeCarregamento.Instancia?.NoAr != true;

	// =====================================================================
	// AS MAOS
	// =====================================================================
	private void Fotografar(string destino)
	{
		Image? img = GetViewport()?.GetTexture()?.GetImage();
		if (img == null || img.IsEmpty()) { _linhas.Add("  --     sem foto (headless nao renderiza)"); return; }
		string caminho = ProjectSettings.GlobalizePath(destino);
		img.SavePng(caminho);
		_linhas.Add("  --     foto salva em " + caminho);
	}

	private async Tarefa Quadros(int n)
	{
		for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
	}

	private async Tarefa Segundos(double s)
	{
		double fim = Time.GetTicksMsec() / 1000.0 + s;
		while (Time.GetTicksMsec() / 1000.0 < fim) await Quadros(1);
	}

	private async System.Threading.Tasks.Task<bool> Ate(Func<bool> cond, double segundos)
	{
		double fim = Time.GetTicksMsec() / 1000.0 + segundos;
		while (Time.GetTicksMsec() / 1000.0 < fim)
		{
			if (cond()) return true;
			await Quadros(1);
		}
		return cond();
	}

	private void Fechar()
	{
		foreach (string l in _linhas) GD.Print("[dginyu] " + l);
		GD.Print(_falhas.Count == 0 ? "[dginyu] ===== TUDO OK =====" : $"[dginyu] ===== {_falhas.Count} FALHA(S) =====");
		foreach (string f in _falhas) GD.Print("[dginyu]   - " + f);
		GetTree().Quit(_falhas.Count == 0 ? 0 : 1);
	}
}
