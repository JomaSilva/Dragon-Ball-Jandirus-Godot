using Godot;
using Jandirus.Core.Npc;
using Jandirus.Core.World;
using Jandirus.Net;
using Tarefa = System.Threading.Tasks.Task;

namespace Jandirus.Client;

/// <summary>
/// O ROBO DA NAVE DO BABIDI E DO COMECO DA SAGA DO BOO (`--diagbabidi`, 2026-11-13, o pedido 232): as fotos de tudo, como o dono pede (*"N
/// esqueça de tirar foto de tudo pra revisao"*). Com janela e com `--host`, nascendo Humano no campo aberto da Terra, a cadeia arrumada com
/// tudo que vem antes do Boo ja vencido (o palco e o `GameServer.SagaDoBabidiPalco.cs`):
///   T1. 1,4 bi na Terra nada; 1,5 bi: o aviso da nave do Babidi e dos 7 dias, com a nave ja no mundo -- foto `dbabidi-1-marco`;
///   T2. a nave do Babidi na Terra (a `NaveBabidi`), desenhada e solida -- foto `dbabidi-2-a-nave`;
///   T3. (2026-12-17, o pedido 422) No setimo dia, E e Entrar levam ao deserto, depois ao planeta escuro.
///       A volta e pela vitoria. O Yakon so percebe a forma e explode pela sobrecarga de Ki.
///   T4. A terceira entrada chama o Dabura na Terra, sem levar o jogador para outro planeta.
///   T5. o Dabura cai, o selo se quebra, e o Boo desperta FAT BOO ao lado da nave (`dbabidi-7-cena-boo`), com o BABIDI atras dele
///       (`dbabidi-8-fat-boo-e-babidi`);
///   T6. nada atinge o Babidi: o soco de verdade do jogador, colado nele, nao tira vida nem encosta -- foto `dbabidi-9-babidi-intocavel`;
///   T7. o Babidi segue o Boo: o Boo levado pra longe, e o Babidi chega andando -- foto `dbabidi-10-babidi-segue`;
///   T7b. (o pedido 232j) o Boo da saga nao se absorve antes do Kid: o Fat Boo em pedacos, o "Absorver" do jogador pelo pacote do cliente,
///       e o jogo recusa -- foto `dbabidi-10b-boo-nao-se-absorve`;
///   T8. a divisao: o jogo fala que o Majin Boo matou o Babidi, antes da frase da divisao, e ele some da tela e do servidor
///       (`dbabidi-11-boo-mata-o-babidi`); passada a cena, o Super Boo sem Babidi nenhum (`dbabidi-12-super-boo-sem-babidi`);
///   T9. os tres lado a lado, de frente, e um Demon comum com a folha original da raca, de contra-exemplo -- foto `dbabidi-13-os-tres`;
///       As novas folhas do Yakon e do Dabura juntas em duas poses, de frente e de perfil.
///   T10. o fim do elo: a nave some do mundo e da tela, e a celula dela volta a ser chao -- foto `dbabidi-14-nave-foi-embora`.
///
/// O contra-exemplo de cada regra e a MUTACAO do ciclo (`ag/babidi`): as do servidor sao da `--babiditeste`; as da tela (a folha, os olhos de
/// gente, a nave desenhada e solida, o Babidi que segue, que nada atinge e que some na divisao) sao medidas aqui. O Demon comum da T9 e o
/// contra-exemplo que roda toda vez: a regua dos olhos enxerga olho quando ha.
///
///     Godot --path . --janela --resolution 1280x720 --host --rede 13091 --campoteste 8 --horateste 0.5 --semfauna --diagbabidi --raca Human --conta bancada_babidi_r --nome Kakarotto
/// </summary>
public partial class RoboDaSagaDoBabidi : Node
{
	private readonly List<string> _linhas = [];
	private readonly List<string> _falhas = [];
	private readonly List<string> _ditas = [];

	private static GameClient? C => GameClient.Instance;
	private static Jandirus.Server.GameServer? S => Jandirus.Server.GameServer.Instance;
	private const float T = 32f;

	/// <summary>O elo da cadeia que tem a nave do Babidi (o `"boo"` do `npcs.json`).</summary>
	private const string Elo = "boo";

	/// <summary>
	/// (2026-12-17, o pedido 421) As folhas esperadas escritas aqui, sem consultar a tabela de producao.
	/// A folha antiga ainda esta disponivel para o Demon jogavel.
	/// </summary>
	private const string FolhaDoPuiPui = "res://Assets/Sprites/Character Icons/Aliens/Alien 6.tres";
	private const string FolhaDoYakon = "res://Assets/Sprites/Capangas421/Yakon.tres";
	private const string FolhaDoDabura = "res://Assets/Sprites/Capangas421/Dabura.tres";
	private const string FolhaDoDemonComum = "res://Assets/Sprites/Character Icons/Demons/Demon - Form 1.tres";
	private const string FolhaDoBabidi = "res://Assets/Sprites/Character Icons/Misc/Babidi.tres";

	/// <summary>O fim do caminho da arte da nave -- a `NaveBabidi`, a escolha do dono.</summary>
	private const string ArteDaNave = "NaveBabidi.tres";

	/// <summary>
	/// O BP DE PALCO do jogador, passado o marco: muito acima do Pui Pui (1 bi), do Dabura (5 bi) e do Boo (30 e 45 bi) -- o dano que ele
	/// leva escala com a razao dos poderes, e a gosma do Super Boo so pega quem e mais fraco que ela.
	/// </summary>
	private const double BpDePalco = 500_000_000_000;

	/// <summary>
	/// O ESCUDO DO FOTOGRAFO (a carencia de quem renasce, `PalcoT_FotografoNaCarencia`): o Dabura que entra na luta caca o jogador com o golpe
	/// letal, e um golpe que o arremessa leva a camera embora da foto. Sai na T4 para o dreno e na T6 com o soco.
	/// </summary>
	private const double SegundosDeEscudo = 900;

	/// <summary>
	/// O ZOOM DAS FOTOS COM A NAVE (o 2, o do menu): a arte tem 82 px de altura a partir da celula dela, e no zoom 3 a tela mostra menos de
	/// quatro tiles acima do jogador -- a nave sairia cortada.
	/// </summary>
	private const int ZoomDasFotos = 2;

	/// <summary>Quanto a poeira do estouro de uma cena de forma leva pra assentar (a nuvem vive 1,9 s): a folga do `--diagbuu`.</summary>
	private const double SegundosDaPoeira = 3.0;

	/// <summary>O zoom de antes do robo (o do jogador), devolvido na foto dos tres e no fim.</summary>
	private int _zoomDeAntes = 3;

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
		// O AQUECIMENTO ANTES DA PRIMEIRA CENA: o ensaio dos efeitos de ki (9 s de pipelines) no meio de uma espera de relogio de parede fez
		// um passo do `--diagtempo` acabar antes da hora (o c3 do agente `tempo`)
		await Ate(() => Aquecimento.Terminou && Aquecimento.Ensaiou, 45);
		// A ZONA NA TELA ANTES DE QUALQUER FOTO (a tela de carregamento ainda no ar deu foto preta no `--diagtempo`)
		ZoneKey terra = ZoneKey.Premade("Earth");
		bool naTerra = await Ate(() => NaTela(cli, terra), 25);
		await Segundos(1.5);
		GD.Print("[dbabidi] ===== A NAVE DO BABIDI: PUI PUI, YAKON, DABURA E O BABIDI ATRAS DO FAT BOO (pedidos 232 e 421) =====");
		Conferir(naTerra, $"(montagem) o jogador nasceu na Terra, com a zona montada na tela [zona {cli.Zone.Name}]");
		if (!naTerra) return;
		srv.EmbateDeFoto_CeuLimpo(eu);
		_zoomDeAntes = Boot.Config.Zoom;
		cli.Falou += Ouvir;
		try { await ASaga(cli, srv, eu); }
		finally
		{
			cli.Falou -= Ouvir;
			Zoom(_zoomDeAntes);
		}
	}

	private async Tarefa ASaga(GameClient cli, Jandirus.Server.GameServer srv, int eu)
	{
		// ---------------------------------------------------------------- T1: 1,5 bi -- a nave do Babidi no aviso dos 7 dias
		srv.PalcoBB_Preparar(eu, 1_400_000_000);
		await Segundos(2.5);
		bool calado = srv.PalcoSY_Fase(Elo) == "Adormecida" && srv.NaveDaSagaDeTeste(Elo) == null && !cli.Obras.Any(o => EhANave(o.Arte));
		srv.PalcoBB_Ganho(eu, 1_500_000_000);
		bool avisou = await Ate(() => Disse("nave do mago BABIDI pousou na Terra"), 6);
		await Segundos(0.6);
		Fotografar("user://dbabidi-1-marco.png");
		bool naveNoAviso = srv.NaveDaSagaDeTeste(Elo) != null && cli.Obras.Any(o => EhANave(o.Arte));
		Conferir(calado && avisou && Disse("acontecerá em 7 dias") && srv.PalcoSY_Fase(Elo) == "Contando" && naveNoAviso,
				 "T1. COM 1,5 BI GANHO COMECA A SAGA DO BOO, E A NAVE DO BABIDI APARECE NO AVISO (o dono, perguntado: *\"No aviso dos 7 dias\"*): com 1,4 bi "
				 + "nada, e nenhuma nave; com 1,5 bi o jogo avisa da nave e dos 7 dias, e ela ja esta no mundo e na lista de obras da minha tela "
				 + $"[1,4 bi calado {calado}; elo {srv.PalcoSY_Fase(Elo)}; nave no aviso {naveNoAviso}; ouvi: {UltimasDitas()}]");
		// O JOGADOR AGUENTA A SAGA (o marco ja bateu), e ninguem o tira do lugar das fotos -- ver `BpDePalco` e `SegundosDeEscudo`
		srv.PalcoSY_Bp(eu, BpDePalco);
		srv.PalcoT_FotografoNaCarencia(eu, SegundosDeEscudo);

		// ---------------------------------------------------------------- T2: a nave do Babidi na Terra
		if (srv.NaveDaSagaDeTeste(Elo) is not { } nave) { Conferir(false, "(montagem) a nave do elo esta no mundo do servidor"); return; }
		Vec2 daNave = nave.Onde;
		(int cx, int cy) = Jandirus.Core.Tech.CatalogoDeObras.Celula(daNave.X, daNave.Y);
		// O PONTO DAS FOTOS: tres tiles ao sul da nave e dois a leste -- DENTRO do quadrado de sete por sete de terra firme que o pouso da nave
		// garante (um tile mais ao sul ja seria sorte de terreno), fora das vagas de quem sai dela (dois a esquerda, dois a direita, e o Boo
		// no meio um passo a frente) e com a nave inteira na faixa livre da tela, entre os paineis do alto
		Vec2 pontoDasFotos = daNave + new Vec2(2 * T, 3 * T);
		bool la = await LevarOFotografo(srv, eu, pontoDasFotos);
		Zoom(ZoomDasFotos);
		await Segundos(1.5);
		Fotografar("user://dbabidi-2-a-nave.png");
		bool naLista = cli.Obras.Any(o => EhANave(o.Arte) && o.Densa && (o.Pos - new Vector2(daNave.X, daNave.Y)).Length() < 2f);
		ObraDesenhada? desenho = World.Instancia?.ObraDeTeste(cx, cy);
		bool desenhada = NaveNaTela(cx, cy) && desenho is { CamadasDeTeste: > 0 } comArte && NoQuadro(comArte, 0);
		bool centrada = Centrada(desenho, cx, cy);
		bool bloqueia = World.Instancia?.CelulaBloqueiaDeTeste(cx, cy) == true;
		float longe = World.Instancia?.PosicaoLocal is { } aqui ? aqui.DistanceTo(new Vector2(daNave.X, daNave.Y)) / T : 99f;
		bool ninguemSaiu = srv.PalcoSY_Chefe("pui_pui") == null && srv.PalcoSY_Chefe("yakon") == null
							&& srv.PalcoSY_Chefe("dabura") == null && srv.PalcoSY_Chefe(SagaDoBuu.Molde) == null;
		string armadura = double.IsPositiveInfinity(nave.Armadura) ? "infinita" : nave.Armadura.ToString("0");
		Conferir(la && naLista && desenhada && centrada && bloqueia && longe <= 4.5f && ninguemSaiu,
				 "T2. A NAVE DO BABIDI NA TERRA (*\"esses inimigos vao aparecer primeiro perto da nave do babidi\"*; a arte e a `NaveBabidi`): a obra "
				 + "desenhada ao lado do jogador com a folha dela (e nao o retangulo cinza de quem nao tem arte), dentro do quadro da foto, o desenho "
				 + "centrado na celula dela e de pe na base, a celula solida na minha copia do mapa -- e ninguem saiu dela antes dos 7 dias "
				 + $"[na lista {naLista}; desenhada {desenhada} (arte {Arquivo(desenho?.Arte)}, {desenho?.CamadasDeTeste ?? 0} camada(s)); centrada {centrada}; solida {bloqueia}; "
				 + $"a {longe:0.#} tiles de mim; ninguem saiu {ninguemSaiu}; servidor: tipo {nave.Tipo}, armadura {armadura}]");

		// (2026-12-17, o pedido 422) Cada chefe sai pela porta dele. As cenas, o E e as viagens sao do cliente real.
		srv.PalcoSY_PularDias(7);
		srv.EmbateDeFoto_CeuLimpo(eu);
		await Segundos(.8);
		bool fechados = IdDoChefe(srv, "pui_pui") == 0 && IdDoChefe(srv, "yakon") == 0 && IdDoChefe(srv, "dabura") == 0;
		Conferir(fechados && Disse("A nave do Babidi está aberta"), $"T3. A nave abre no setimo dia e os tres aguardam [ouvi: {UltimasDitas()}]");
		ZoneKey terra422 = ZoneKey.Premade("Earth");
		Vec2 porta422 = daNave + new Vec2(0, T);
		await LevarOFotografo(srv, eu, porta422);
		var menu = MenuDeInteracao.Instancia;
		if (menu == null) { Conferir(false, "O menu de interacao existe"); return; }
		async System.Threading.Tasks.Task<bool> Abrir(bool saida, string foto)
		{
			if (menu.NaTela) { menu.TocarE422DeTeste(); await Quadros(3); }
			menu.TocarE422DeTeste();
			bool abriu = await Ate(() => menu.NaTela && menu.Mostra422DeTeste(saida), 3);
			await Segundos(.3);
			Fotografar($"user://dbabidi-{foto}.png");
			return abriu;
		}
		async System.Threading.Tasks.Task<bool> Entrar(string etapa, string nome, string foto)
		{
			bool abriu = await Abrir(false, "porta-" + etapa);
			bool clicou = abriu && menu.Apertar422DeTeste(false);
			Conferir(clicou, $"D422.E. Interagir e clicar em Entrar para {nome} [menu {menu.TituloDesenhado}, ouvi: {UltimasDitas()}]");
			if (!clicou) return false;
			bool entrou422 = await Ate(() => IdDoChefe(srv, etapa) != 0, 6);
			if (!entrou422)
			{
				Conferir(false, $"D422.T. A nave chama {nome} [ouvi: {UltimasDitas()}]");
				return false;
			}
			if (etapa == "pui_pui") srv.PalcoGosma_SemCerebro(IdDoChefe(srv, etapa), true);
			bool cena = await Ate(() => CenaDe(nome), 12);
			await Segundos(1.6);
			Fotografar($"user://dbabidi-{foto}.png");
			if (etapa == "yakon") Conferir(RetratoInteiro425(), "Y425.2. Retrato da chegada inteiro e centralizado na moldura");
			await Ate(() => CenaDaChegada.NaTelaDeTeste == null, 12);
			var z = etapa == "dabura" ? terra422 : Arenas422.Zona(etapa == "yakon");
			bool la422 = await Ate(() => NaTela(cli, z) && Boneco(IdDoChefe(srv, etapa)) != null, 10);
			Conferir(la422 && cena, $"D422.C. {nome} em {z.Name}, com cena [cena {cena}, tela {la422}, em {cli.Zone.Name}]");
			return la422;
		}

		if (!await Entrar("pui_pui", "Pui", "3-cena-pui-pui")) return;
		int puiPui = IdDoChefe(srv, "pui_pui");
		Zoom(3);
		await Segundos(.6);
		Fotografar("user://dbabidi-3a-deserto.png");
		CharacterVisual? vp = Boneco(puiPui);
		Conferir(vp?.FolhaDoCorpoDeTeste == FolhaDoPuiPui && vp is { TemCabeloVisivelDeTeste: false, OlhosVisiveisDeTeste: false }
			&& IdDoChefe(srv, "yakon") == 0 && IdDoChefe(srv, "dabura") == 0, $"T3a. So Pui Pui aparece no deserto [{NaTelaDiag(vp)}]");
		bool saida = await Abrir(true, "3a-sair");
		Conferir(saida, "D422.S. E dentro da arena oferece Sair");
		if (menu.NaTela) { menu.TocarE422DeTeste(); await Quadros(3); }
		Zoom(ZoomDasFotos);
		srv.PalcoSY_Derrubar("pui_pui", eu);
		bool voltouDaAreia = await Ate(() => NaTela(cli, terra422) && IdDoChefe(srv, "pui_pui") == 0, 12);
		Conferir(voltouDaAreia && IdDoChefe(srv, "yakon") == 0 && IdDoChefe(srv, "dabura") == 0,
			"T3b. O deserto devolve o jogador e os outros dois ainda aguardam a nave");
		if (!voltouDaAreia) return;
		await LevarOFotografo(srv, eu, porta422);
		if (!await Entrar("yakon", "Yakon", "3b-cena-yakon")) return;
		int yakon = IdDoChefe(srv, "yakon");
		CharacterVisual? visual = Boneco(yakon);
		bool alinhado = visual != null && visual.DeslocamentoDoCorpo421 == new Vector2(0, -12);
		Conferir(visual?.FolhaDoCorpoDeTeste == FolhaDoYakon && visual is { TemCabeloVisivelDeTeste: false, OlhosVisiveisDeTeste: false }
			&& alinhado && visual.IsVisibleInTree() && NoQuadro(visual, 32), $"Y421.1. Yakon inteiro sem cabelo ou olhos sobrepostos [{NaTelaDiag(visual)}]");
		bool porte = visual != null && Camada425(visual) is { } corpo && corpo.Scale.IsEqualApprox(Vector2.One * 1.6f)
			&& (corpo.Transform * new Vector2(0, 16)).IsEqualApprox(new Vector2(0, 16)) && Mathf.IsEqualApprox(visual.TamanhoDoCorpo, 2.8f);
		Conferir(porte, $"Y425.1. Yakon com 73,6 px de altura visivel e os pes no mesmo lugar [porte {visual?.PorteDeTeste}]");
		bool centro = srv.PalcoSY_PosicaoDe(yakon) is { } ondeY && Tiles(ondeY, Arenas422.Centro(true)) <= 1;
		Conferir(centro && IdDoChefe(srv, "dabura") == 0, "Y421.2. O Yakon fica no centro da arena dele");
		// (2026-12-17, o pedido 422) Voltar a mesma luta pela nave agora como espectador. A saida do outro devolve a vez.
		int titular = srv.PalcoBB_Ceder422(eu);
		bool viu422 = false;
		try
		{
			if (titular != 0 && await Ate(() => NaTela(cli, terra422), 8))
			{
				await LevarOFotografo(srv, eu, porta422);
				if (await Abrir(false, "porta-assistir") && menu.Apertar422DeTeste(false))
				{
					viu422 = await Ate(() => NaTela(cli, Arenas422.Zona(true)) && Boneco(titular) != null && Disse("está assistindo"), 7);
					srv.PalcoSY_Bp(titular, BpDePalco);
					srv.PalcoL_Forma(titular, "ssj1");
					srv.PalcoBB_Controle423(titular, true);
					srv.PalcoBB_Carregar421(titular, true);
					Zoom(2);
					await Segundos(1);
					Fotografar("user://dbabidi-5aa-plateia.png");
				}
			}
		}
		finally { srv.PalcoBB_Controle423(titular, false); srv.PalcoBB_Devolver422(titular); }
		var centro422 = Arenas422.Centro(true);
		var vez422 = new Vector2(centro422.X + 3 * T, centro422.Y);
		bool assumiu = await Ate(() => World.Instancia?.PosicaoLocal is { } pos && pos.DistanceTo(vez422) < 24f && Boneco(yakon) != null, 7);
		Conferir(viu422 && assumiu, $"D422.A. Assistir a mesma luta e assumir o posto na tela [plateia {viu422}, vez {assumiu}]");
		if (!assumiu) return;
		await Sobrecarga421(srv, eu);
		bool voltouDoBreu = await Ate(() => NaTela(cli, terra422) && IdDoChefe(srv, "yakon") == 0, 12);
		Conferir(voltouDoBreu && IdDoChefe(srv, "dabura") == 0, "T3c. O grupo volta e o Dabura aguarda a terceira entrada");
		if (!voltouDoBreu) return;
		await LevarOFotografo(srv, eu, porta422);
		if (!await Entrar("dabura", "Dabura", "4-cena-dabura")) return;
		int dabura = IdDoChefe(srv, "dabura");
		CharacterVisual? vd = Boneco(dabura);
		Vec2 nasceuD = srv.PalcoSY_PosicaoDe(dabura).GetValueOrDefault();
		await LevarOFotografo(srv, eu, pontoDasFotos);
		Fotografar("user://dbabidi-6-dabura-entra.png");
		Conferir(vd?.FolhaDoCorpoDeTeste == FolhaDoDabura && vd is { TemCabeloVisivelDeTeste: false, OlhosVisiveisDeTeste: false }
			&& !srv.PalcoSY_Observando("dabura") && srv.PalcoSY_Chefe(SagaDoBuu.Molde) == null && Disse("Agora quem luta é o Rei dos Demônios")
			&& Disse("Pui Pui cai, derrotado") && Disse("Yakon cai, derrotado"), $"T4. So agora o Dabura luta na Terra [{NaTelaDiag(vd)}]");

		// ---------------------------------------------------------------- T5: o despertar -- o Fat Boo ao lado da nave, com o Babidi
		// O DABURA CAI NA VAGA DELE: solto, ele esta em cima do fotografo, e o corpo caido ficaria no meio das fotos do Boo
		srv.PalcoSY_ChefePerto("dabura", nasceuD);
		srv.PalcoSY_Derrubar("dabura", eu);
		bool selo = await Ate(() => Disse("selo do MAJIN BOO começa a se quebrar"), 6);
		await Segundos(0.8);
		bool aindaDorme = srv.PalcoSY_Chefe(SagaDoBuu.Molde) == null;
		srv.PalcoGN_ApressarAChegada();
		bool despertou = await Ate(() => srv.PalcoSY_Chefe(SagaDoBuu.Molde) != null, 8);
		// O BOO DA CADEIA VIRA O DO PALCO DO BOO, E FICA SEM CEREBRO ATE O FIM: o Fat Boo e neutro e PASSEIA (sairia da foto), e o Super Boo
		// que vem depois derruba e absorve. O relogio da divisao, o Babidi e a cena sao do tique da saga, e nao do cerebro dele.
		int boo = srv.PalcoBB_AdotarOBoo();
		srv.PalcoBoo_SemCerebro(true);
		bool cenaB = await Ate(() => CenaDe("Boo"), 8);
		await Segundos(1.6);
		Fotografar("user://dbabidi-7-cena-boo.png");
		await Ate(() => CenaDaChegada.NaTelaDeTeste == null, 10);
		int babidi = 0;
		bool babidiNaTela = await Ate(() => (babidi = srv.BabidiDeTeste) != 0 && Boneco(babidi) != null && Boneco(boo) != null, 8);
		await Segundos(0.6);
		Fotografar("user://dbabidi-8-fat-boo-e-babidi.png");
		var gordo = srv.PalcoBoo_Estado();
		string folhaDoGordo = Jandirus.Core.Races.SagaDoMajin.FolhaDoCorpo(SagaDoBuu.CorpoDoFatBoo) ?? "?";
		float booDaNave = srv.PalcoSY_PosicaoDe(boo) is { } ondeOGordo ? Tiles(ondeOGordo, daNave) : 99f;
		Conferir(selo && aindaDorme && despertou && boo != 0 && cenaB && Disse("MAJIN BOO despertou na Terra") && gordo.Degrau == SagaDoBuu.DegrauGordo
				 && gordo.Corpo == SagaDoBuu.CorpoDoFatBoo && FolhaNaTela(boo) == folhaDoGordo && booDaNave <= 3f,
				 "T5. CAIDO O DABURA, O MAJIN BOO DESPERTA COMO FAT BOO (*\"ao derrota-los o majin boo desperta como fat boo e começa a saga de vdd\"*): o "
				 + "chat avisa do selo, ele nao desperta na hora, e no prazo aparece AO LADO DA NAVE, com a cena de chegada, no corpo do Fat Boo "
				 + $"[selo {selo}; ainda dormia {aindaDorme}; despertou {despertou}; cena {cenaB}; degrau {gordo.Degrau}, corpo {gordo.Corpo}, folha na tela "
				 + $"{Arquivo(FolhaNaTela(boo))}; a {booDaNave:0.#} tiles da nave; ouvi: {UltimasDitas()}]");
		float bDoBoo = TilesEntre(srv, babidi, boo);
		Conferir(babidiNaTela && Disse("BABIDI sai da nave e passa a seguir o Majin Boo") && bDoBoo <= 2.5f,
				 "T5a. ...E O BABIDI SAI DA NAVE ATRAS DELE (*\"babidi enquanto o boo esta no fat boo, vai seguir o majin boo\"*): o chat conta, e ele esta "
				 + $"ao lado do Fat Boo, no mundo e na minha tela [Babidi #{babidi}, na tela {babidiNaTela}, a {bDoBoo:0.#} tiles do Boo]");
		CharacterVisual? vb = Boneco(babidi);
		Conferir(vb?.FolhaDoCorpoDeTeste == FolhaDoBabidi && vb is { TemCabeloVisivelDeTeste: false, OlhosVisiveisDeTeste: false },
				 $"T5b. O BABIDI NA FOLHA DELE (`Misc/Babidi`), careca e sem os olhos de gente por cima [{NaTelaDiag(vb)}]");
		if (boo == 0 || babidi == 0) { Conferir(false, "(montagem) o Fat Boo e o Babidi estao no mundo pro resto do roteiro"); return; }

		// ---------------------------------------------------------------- T6: nada atinge o Babidi
		// O BOO FORA DO CONE DO SOCO: com o Babidi intocavel, o golpe procura o proximo corpo na frente -- e o proximo e o Fat Boo, um tile e
		// meio atras dele, que so e neutro com quem nao mexe com ele. Na carencia pelos segundos do golpe, nem o soco nem a investida o acham.
		srv.PalcoT_FotografoNaCarencia(boo, 15);
		bool colado = srv.PalcoBB_DeFrenteProBabidi(eu);
		await Segundos(0.8);   // a correcao do salto e o olhar cravado chegam a minha tela
		double vidaAntes = srv.PalcoT_Vida(babidi);
		(long tocaramAntes, bool dePeAntes) = srv.PalcoBB_GolpesNoCorpo(babidi);
		var porOnde = new List<string>();
		for (int i = 0; i < 3; i++)
		{
			porOnde.Add(await Socar(cli, srv, eu));
			if (i == 1)
			{
				await Segundos(0.12);
				Fotografar("user://dbabidi-9-babidi-intocavel.png");
			}
			await Segundos(0.7);
		}
		double vidaDepois = srv.PalcoT_Vida(babidi);
		(long tocaramDepois, bool dePe) = srv.PalcoBB_GolpesNoCorpo(babidi);
		int sairam = porOnde.Count(p => p.Length > 0);
		Conferir(colado && sairam >= 2 && vidaAntes > 0 && Math.Abs(vidaDepois - vidaAntes) < 0.01 && dePeAntes && dePe && srv.BabidiDeTeste == babidi,
				 "T6. NADA ATINGE O BABIDI (*\"ele n é atacavel (vibe meio whis com o bills)\"*): os socos de verdade do jogador de 500 bi, colado e de "
				 + "frente pra ele, sairam -- e a vida dele nao mudou, ele nao caiu e continua no mundo "
				 + $"[colado {colado}; socos que sairam {sairam} de 3 ({string.Join(", ", porOnde.Select(p => p.Length > 0 ? p : "NAO SAIU"))}); vida "
				 + $"{vidaAntes:0.##} -> {vidaDepois:0.##}; de pe {dePeAntes} -> {dePe}]");
		// A T6 MEDE O CORPO QUE NAO SE FERE (`CombatState.NaoSeFere`); ESTA, O ESCUDO (`CombatState.Invulneravel`: o golpe nem encosta) -- as duas
		// linhas do `NascerOBabidi`, uma regua pra cada. O contador anda em todo golpe que toca o corpo, mesmo no que nao se fere.
		Conferir(sairam >= 2 && tocaramAntes >= 0 && tocaramDepois == tocaramAntes,
				 "T6b. ...E O GOLPE NEM ENCOSTA NELE (o escudo -- o aviso do jogo diz *\"Nenhum golpe o atinge\"*): o contador de golpes que tocaram o "
				 + $"corpo do Babidi nao andou com os socos [tocaram {tocaramAntes} -> {tocaramDepois}; socos que sairam {sairam}]");
		srv.PalcoT_FotografoNaCarencia(eu, SegundosDeEscudo);   // o soco que acha um corpo gasta a carencia de quem bate: o escudo volta

		// ---------------------------------------------------------------- T7: o Babidi segue o Boo
		// A REGUA COMECA COM OS DOIS JUNTOS: se um soco da T6 o arremessou, ele volta andando; se nao voltou em seis segundos (caiu atras de
		// uma pedra, e ele so anda em linha reta), o palco o repoe ao lado do Boo pelo salto de producao -- e a frase diz que repos
		bool juntos = await Ate(() => TilesEntre(srv, babidi, boo) <= 2.5f, 6);
		bool reposto = !juntos && srv.PalcoBB_BabidiAoLadoDoBoo();
		if (reposto)
		{
			await Segundos(0.3);
			juntos = TilesEntre(srv, babidi, boo) <= 2.5f;
		}
		int levou = srv.PalcoBB_LevarOBoo();
		float deixado = TilesEntre(srv, babidi, boo);
		if (srv.PalcoSY_PosicaoDe(boo) is { } ondeOBoo) srv.PalcoSY_PertoDe(eu, ondeOBoo + new Vec2(0, 2.5f * T));
		bool noCaminho = false;
		bool seguiu = await Ate(() =>
		{
			float d = TilesEntre(srv, babidi, boo);
			if (d > 2.6f && d < deixado - 0.5f) noCaminho = true;
			return d <= 2.5f;
		}, 15);
		await Segundos(1.0);
		Fotografar("user://dbabidi-10-babidi-segue.png");
		Conferir(juntos && levou > 0 && deixado >= 3.5f && seguiu && noCaminho && srv.BabidiDeTeste == babidi,
				 "T7. O BABIDI SEGUE O BOO (*\"vai seguir o majin boo\"*): o Boo levado pra longe por um corredor de chao, o Babidi fica pra tras e, com o "
				 + "jogo rodando, chega ANDANDO ate o lado dele -- o mesmo corpo, visto no meio do caminho, e nao um que reapareceu "
				 + $"[juntos antes {juntos}{(reposto ? " (REPOSTO pelo palco)" : "")}; o Boo andou {levou} tiles; o Babidi ficou a {deixado:0.#}; chegou {seguiu} (agora a {TilesEntre(srv, babidi, boo):0.#}); "
				 + $"visto no caminho {noCaminho}; o mesmo corpo {srv.BabidiDeTeste == babidi}]");

		// ---------------------------------------------------------------- T7b: o Boo da saga nao se absorve (o pedido 232j)
		// O FAT BOO EM PEDACOS (a porta que o golpe letal fora do ki abre no Majin) e o jogador a um tile dele, com a absorcao de cauda no
		// livro (a do bio-androide, que o meio-sangue tem na arvore): o "Absorver" sai pelo PACOTE DO CLIENTE, o jogo recusa, e -- passado o
		// prazo de uma execucao, se ela tivesse aberto -- o Boo continua ali, com o Babidi ao lado.
		bool armouOBote = srv.PalcoBB_BooEmPedacosAoMeuLado(eu);
		await Segundos(0.8);   // o salto do jogador e os pedacos do Boo chegam a minha tela
		cli.SendHabilidade("absorver");
		await Segundos(0.6);   // o pacote chegou e o verbo ja respondeu: uma execucao, se abriu, esta correndo AGORA (ela se consuma em cinco segundos)
		bool execucaoAberta = srv.PalcoBB_ExecucaoAberta(eu);
		bool recusou = await Ate(() => Disse("não se deixa absorver"), 5);
		await Segundos(0.4);
		Fotografar("user://dbabidi-10b-boo-nao-se-absorve.png");
		await Segundos(Jandirus.Core.Races.BioAndroids.SegundosDaExecucao + 1.0);
		var depoisDaRecusa = srv.PalcoBoo_Estado();
		bool booFicou = srv.PalcoSY_Chefe(SagaDoBuu.Molde) is { } oBooDepois && oBooDepois.Corpo.Id == boo && Boneco(boo) != null;
		execucaoAberta |= srv.PalcoBB_BooDePeDeNovo(eu);
		Conferir(armouOBote && recusou && booFicou && !execucaoAberta && depoisDaRecusa.Degrau == SagaDoBuu.DegrauGordo && srv.BabidiDeTeste == babidi,
				 "T7b. O BOO DA SAGA NAO SE ABSORVE ANTES DO KID (o dono, perguntado: *\"Sim, recusar\"*): com o Fat Boo em pedacos a um tile, o "
				 + "\"Absorver\" do jogador (pelo pacote do cliente) ouve a recusa do jogo, nenhuma execucao abre (medido logo depois do aperto), e seis segundos depois o Boo continua "
				 + "no mundo e na minha tela, gordo, com o Babidi ao lado "
				 + $"[armou {armouOBote}; recusou {recusou}; execucao aberta {execucaoAberta}; o Boo ficou {booFicou}, degrau {depoisDaRecusa.Degrau}; o "
				 + $"Babidi {srv.BabidiDeTeste == babidi}; ouvi: {UltimasDitas()}]");
		// O PALCO DE VOLTA pro resto do roteiro: o Boo ja esta de pe (o `PalcoBB_BooDePeDeNovo`), e o fotografo volta pra onde estava
		if (srv.PalcoSY_PosicaoDe(boo) is { } ondeFicouOBoo) srv.PalcoSY_PertoDe(eu, ondeFicouOBoo + new Vec2(0, 2.5f * T));
		await Segundos(0.8);

		// ---------------------------------------------------------------- T8: a divisao -- o Majin Boo mata o Babidi
		srv.PalcoBoo_Dividir();
		bool matou = await Ate(() => Disse("MAJIN BOO MATOU O BABIDI"), 5);
		await Segundos(0.4);
		Fotografar("user://dbabidi-11-boo-mata-o-babidi.png");
		bool dividiu = await Ate(() => Disse("MAJIN BOO SE DIVIDIU EM DOIS") && srv.PalcoBoo_Estado().Degrau == SagaDoBuu.DegrauSuper, 5);
		bool foraDoServidor = srv.BabidiDeTeste == 0 && srv.PalcoSY_PosicaoDe(babidi) == null;
		bool foraDaTela = await Ate(() => Boneco(babidi) == null, 3);
		int iDaMorte = _ditas.FindIndex(t => t.Contains("MAJIN BOO MATOU O BABIDI", StringComparison.Ordinal));
		int iDaDivisao = _ditas.FindIndex(t => t.Contains("MAJIN BOO SE DIVIDIU EM DOIS", StringComparison.Ordinal));
		Conferir(matou && dividiu && iDaMorte >= 0 && iDaMorte < iDaDivisao && foraDoServidor && foraDaTela,
				 "T8. NA DIVISAO O JOGO FALA QUE O MAJIN BOO MATOU O BABIDI (*\"ao quando fat boo virar evil boo etc o jogo fala q o majin boo matou o "
				 + "babidi\"*): a frase dele vem ANTES da da divisao, e o Babidi some do servidor e da minha tela "
				 + $"[matou {matou}; dividiu {dividiu}; a frase da morte e a {iDaMorte}a que ouvi, a da divisao a {iDaDivisao}a; fora do servidor "
				 + $"{foraDoServidor}; fora da tela {foraDaTela}]");
		// PASSADA A CENA: ela acabou no servidor e na minha tela, o corpo desenhado e o do Super Boo, e a poeira assentou (o passo do `--diagbuu`)
		await Ate(() => !srv.PalcoBoo_Estado().EmCena, 45);
		string folhaDoSuper = Jandirus.Core.Races.SagaDoMajin.FolhaDoCorpo(SagaDoBuu.CorpoDoSuperBoo) ?? "?";
		bool superNaTela = await Ate(() => CenaAcabouNaTela(boo) && FolhaNaTela(boo) == folhaDoSuper, 20);
		await Segundos(SegundosDaPoeira);
		Fotografar("user://dbabidi-12-super-boo-sem-babidi.png");
		bool semBabidi = srv.BabidiDeTeste == 0 && !HaBabidiNaTela();
		Conferir(superNaTela && srv.PalcoBoo_Estado().Corpo == SagaDoBuu.CorpoDoSuperBoo && semBabidi,
				 "T8b. ...E ELE NAO VOLTA: passada a cena, o SUPER BOO esta na minha tela, e nao ha Babidi nenhum -- nem no servidor, nem desenhado "
				 + $"[Super Boo na tela {superNaTela} (folha {Arquivo(FolhaNaTela(boo))}); Babidi no servidor #{srv.BabidiDeTeste}; desenhado {HaBabidiNaTela()}]");

		// ---------------------------------------------------------------- T9: os tres lado a lado, de frente
		// De volta a nave, na fileira de terra firme tres tiles ao sul dela (sete tiles garantidos: os quatro corpos cabem), no zoom do jogador
		await LevarOFotografo(srv, eu, daNave + new Vec2(0, 3 * T));
		Zoom(_zoomDeAntes);
		List<int> tres = srv.PalcoBB_OsTresLadoALado(eu);
		bool osTres = await Ate(() => tres.Count == 4 && tres.All(i => Boneco(i) != null && World.Instancia?.LookDeTeste(i) != null)
									  && World.Instancia?.LookDeTeste(tres[3]) is { } doComum && !CapangasDoBabidi.EhCorpoReservado(doComum.Ap.Corpo), 8);
		await Segundos(1.4);
		Fotografar("user://dbabidi-13-os-tres.png");
		Conferir(osTres, $"T9. OS TRES LADO A LADO, DE FRENTE: o Pui Pui, o Dabura e o Babidi -- e um Demon comum ao lado, de contra-exemplo [{tres.Count} corpos]");
		if (osTres) OsTresNaTela(tres);
		srv.PalcoGN_TirarOsSeis(tres);
		await LevarOFotografo(srv, eu, srv.PalcoBB_Clareira421(eu, daNave + new Vec2(0, 2 * T)));
		Zoom(4);
		await Dupla421(srv, eu, false);
		await Dupla421(srv, eu, true);

		// ---------------------------------------------------------------- T10: o fim do elo -- a nave vai embora
		await LevarOFotografo(srv, eu, pontoDasFotos);
		Zoom(ZoomDasFotos);
		await Segundos(1.0);
		bool aindaLa = srv.NaveDaSagaDeTeste(Elo) != null && NaveNaTela(cx, cy) && World.Instancia?.CelulaBloqueiaDeTeste(cx, cy) == true;
		// O BOO SAI DO MUNDO pela porta do palco dele; quem fecha o elo e leva a nave e o tique das sagas de producao (o corpo de chefe que some
		// conta como derrotado, o elo sem ninguem pendente esta vencido, e a nave so fica com o elo contando ou em curso)
		srv.PalcoBoo_Desfazer(eu);
		bool vencida = await Ate(() => srv.PalcoSY_Fase(Elo) == "Vencida", 5);
		bool foiDoServidor = await Ate(() => srv.NaveDaSagaDeTeste(Elo) == null, 4);
		bool foiDaTela = await Ate(() => !cli.Obras.Any(o => EhANave(o.Arte)) && !NaveNaTela(cx, cy), 4);
		await Quadros(3);
		bool celulaLivre = World.Instancia?.CelulaBloqueiaDeTeste(cx, cy) == false;
		await Segundos(1.0);
		Fotografar("user://dbabidi-14-nave-foi-embora.png");
		Conferir(aindaLa && vencida && foiDoServidor && foiDaTela && celulaLivre && Disse("MAJIN BOO FOI DESTRUIDO"),
				 "T10. ACABADO O ELO, A NAVE DO BABIDI VAI EMBORA: ate o fim ela estava la, desenhada e solida; com os chefes fora, o tique das sagas "
				 + "fecha o elo e a tira -- do servidor, da lista de obras, da tela, e a celula dela volta a ser chao na minha copia do mapa "
				 + $"[estava la {aindaLa}; elo {srv.PalcoSY_Fase(Elo)}; fora do servidor {foiDoServidor}; fora da tela {foiDaTela}; celula livre {celulaLivre}; "
				 + $"ouvi: {UltimasDitas()}]");
	}

	// (2026-12-17, o pedido 423) Abaixo do limiar pra foto do dreno. Elevar o BP no palco pra conferir a explosao na mesma carga.
	private async Tarefa Sobrecarga421(Jandirus.Server.GameServer srv, int eu)
	{
		Zoom(3);
		await Segundos(0.5);
		srv.PalcoSY_Bp(eu, 1_000_000);
		srv.PalcoBB_Controle423(eu, true);
		srv.PalcoT_FotografoNaCarencia(eu, 0);
		try
		{
			bool escuro = await Ate(() => World.NoBreu422 && Iluminacao.Escuridao > .9f, 5);
			await Segundos(.7);
			Fotografar("user://dbabidi-5a-escuridao.png");
			bool quieto = World.Instancia?.DrenoVisivel421("aviso") == false && World.Instancia?.DrenoVisivel421("dreno") == false;
			Conferir(escuro && quieto, $"D422.B. O planeta do Yakon e escuro, na base nao ha dreno [escuro {Iluminacao.Escuridao}, quieto {quieto}]");
			srv.PalcoBB_Carregar421(eu, true);
			await Segundos(.5);
			bool Apagado() => World.Instancia is { } lugar && Achar<Aura>(lugar, a => a.EnergiaDeTeste > 0) == null
				&& !lugar.DrenoVisivel421("aviso") && !lugar.DrenoVisivel421("dreno");
			Conferir(Apagado(), "D423.B. O C na base nao ilumina nem atrai Yakon");
			Fotografar("user://dbabidi-5ab-base-c.png");
			srv.PalcoBB_Carregar421(eu, false);
			srv.PalcoL_Forma(eu, "ssj1");
			await Segundos(1.4);
			Conferir(Apagado(), "D423.F. SSJ parado sem o C nao ilumina nem atrai Yakon");
			Fotografar("user://dbabidi-5ac-forma-sem-c.png");
			srv.PalcoBB_Carregar421(eu, true);
			bool aviso = await Ate(() => World.Instancia?.DrenoVisivel421("aviso") == true, 3);
			if (aviso)
			{
				await Segundos(0.3);
				Fotografar("user://dbabidi-5b-yakon-aviso.png");
			}
			Conferir(aviso && Disse("Vou devorar o seu Ki") && srv.PalcoSY_Chefe("pui_pui") == null && srv.PalcoSY_Chefe("yakon") != null
					 && !srv.PalcoSY_Observando("yakon") && srv.PalcoSY_Chefe("dabura") == null && srv.PalcoSY_Chefe(SagaDoBuu.Molde) == null,
					 $"Y421.3. O Pui Pui caiu, Yakon avisa e Dabura aguarda [aviso {aviso}; ouvi: {UltimasDitas()}]");

			bool viajando = await Ate(() => World.Instancia?.DrenoVisivel421("dreno") == true, 3);
			if (viajando)
			{
				await Segundos(1.55);
				bool luz = World.Instancia is { } w && Achar<Aura>(w, a => a.EnergiaDeTeste > 0) != null;
				Conferir(luz, "D422.L. A forma ilumina a arena com a tecla C");
				// (2026-12-17, o pedido 422) Conferir tambem a luz na posicao do chefe.
				bool chega = World.Instancia is { } mundo && Achar<Aura>(mundo, a => a.LuzA422(3 * T) >= .60f) != null;
				Conferir(chega, "D422.R. A forma ilumina tambem o Yakon a tres blocos");
				viajando = srv.PalcoSY_Chefe("yakon") is { } emPe && !emPe.Corpo.Ficha.dead && World.Instancia?.DrenoVisivel421("dreno") == true;
				Fotografar("user://dbabidi-5c-yakon-succao.png");
			}
			srv.PalcoSY_Bp(eu, BpDePalco);
			bool clarao = await Ate(() => World.Instancia?.DrenoVisivel421("explosao") == true, 2);
			if (clarao)
			{
				srv.PalcoT_FotografoNaCarencia(eu, SegundosDeEscudo);
				await Segundos(0.11);
				Fotografar("user://dbabidi-5d-yakon-explosao.png");
			}
			bool caiu = await Ate(() => srv.PalcoSY_Chefe("yakon") == null && Disse("Yakon cai, derrotado")
				&& srv.PalcoSY_Chefe("dabura") == null, 5);
			Conferir(viajando && clarao && caiu,
					 $"Y421.4. A sobrecarga derruba o Yakon e libera o Dabura [succao {viajando}; clarao {clarao}; queda {caiu}; ouvi: {UltimasDitas()}]");
		}
		finally
		{
			srv.PalcoBB_Carregar421(eu, false);
			srv.PalcoBB_Controle423(eu, false);
			srv.PalcoL_Forma(eu, Jandirus.Core.Forms.Catalogo.IdBase);
			srv.PalcoT_FotografoNaCarencia(eu, SegundosDeEscudo);
			Zoom(ZoomDasFotos);
		}
		// Uma falha em Y421.4 nao pode pular os testes do Boo.
		if (srv.PalcoSY_Chefe("yakon") is { } y) srv.PalcoBB_Fechar422(y.Corpo.Id, eu);
	}

	// (2026-12-17, o pedido 421) Conferir a cor no atlas que o motor importou, antes da iluminacao e dos efeitos do mundo.
	private static bool MesmoQuadro421(SpriteFrames? folha, string repouso, string referencia)
	{
		if (folha == null || !folha.HasAnimation(repouso) || !folha.HasAnimation(referencia)
			|| folha.GetFrameTexture(repouso, 0) is not AtlasTexture a || folha.GetFrameTexture(referencia, 0) is not AtlasTexture b
			|| a.Atlas != b.Atlas || a.Region.Size != b.Region.Size) return false;
		using var imagem = a.Atlas.GetImage();
		if (imagem == null || imagem.IsEmpty()) return false;
		for (int y = 0; y < a.Region.Size.Y; y++)
			for (int x = 0; x < a.Region.Size.X; x++)
			{
				Color p = imagem.GetPixel((int)a.Region.Position.X + x, (int)a.Region.Position.Y + y);
				Color q = imagem.GetPixel((int)b.Region.Position.X + x, (int)b.Region.Position.Y + y);
				if (p.A != q.A || (p.A > 0 && p != q)) return false;
			}
		return true;
	}

	private static bool CorDaFolha421(SpriteFrames? folha, string nome, int x, int y, string rgb, int indice = 0)
	{
		if (folha == null || !folha.HasAnimation(nome) || folha.GetFrameCount(nome) <= indice
			|| folha.GetFrameTexture(nome, indice) is not AtlasTexture quadro) return false;
		using var imagem = quadro.Atlas.GetImage();
		if (imagem == null || imagem.IsEmpty()) return false;
		int px = (int)quadro.Region.Position.X + x, py = (int)quadro.Region.Position.Y + y;
		string cor = imagem.GetPixel(px, py).ToHtml(false);
		GD.Print($"[dbabidi]   cor {nome} ({x},{y}) {cor}");
		return string.Equals(cor, rgb, StringComparison.OrdinalIgnoreCase);
	}

	// (2026-12-17, o pedido 425) Medir o sprite vestido de verdade, inclusive a escala interna da camada.
	private static AnimatedSprite2D? Camada425(CharacterVisual v) => v.CamadasDeTeste().FirstOrDefault(c => c.Nome == "corpo").Sprite;

	private static bool RetratoInteiro425()
	{
		if (CenaDaChegada.NaTelaDeTeste is not { } cena || Achar<CharacterVisual>(cena, v => v.FolhaDoCorpoDeTeste == FolhaDoYakon) is not { } retrato
			|| !retrato.IsVisibleInTree() || retrato.GetParent() is not Control moldura || Camada425(retrato) is not { } corpo) return false;
		// Quadro de frente: arte de x = 1 a 54 e y = 9 a 54, inclusive, num atlas de 56 px por pose.
		Transform2D desenho = retrato.Transform * corpo.Transform;
		Vector2 inicio = desenho * (corpo.Offset + new Vector2(-27, -19));
		Vector2 fim = desenho * (corpo.Offset + new Vector2(27, 27));
		Rect2 recorte = new(Vector2.Zero, moldura.Size);
		return recorte.HasPoint(inicio) && recorte.HasPoint(fim) && (fim.X - inicio.X) is >= 161.9f and <= 186.4f
			&& ((inicio + fim) * .5f).DistanceTo(new Vector2(100, 125)) < .1f;
	}

	// (2026-12-18, o pedido 431) Demon, Dabura.dmi tem 7 colunas. Direcoes sul, norte, leste, oeste intercaladas a cada passo.
	private static bool AnimacaoDmi431(SpriteFrames? folha, string nome, int inicio, int salto, bool repete, params int[] decimos)
	{
		if (folha == null || !folha.HasAnimation(nome) || folha.GetFrameCount(nome) != decimos.Length) return false;
		var modo = folha.GetAnimationLoopMode(nome);
		if (repete ? modo != SpriteFrames.LoopMode.Linear : modo != 0) return false;
		double velocidade = folha.GetAnimationSpeed(nome);
		if (velocidade <= 0) return false;
		for (int i = 0; i < decimos.Length; i++)
		{
			int indice = inicio + i * salto;
			if (folha.GetFrameTexture(nome, i) is not AtlasTexture quadro
				|| quadro.Region != new Rect2(indice % 7 * 32, indice / 7 * 32, 32, 32)
				|| Math.Abs(folha.GetFrameDuration(nome, i) / velocidade - decimos[i] / 10.0) > 0.001) return false;
		}
		return true;
	}

	// (2026-12-18, o pedido 431) Comparar os 48 desenhos com a folha entregue pelo dono. Ignorar o RGB invisivel que o importador estende.
	private static bool ArteDmi431(SpriteFrames? folha)
	{
		if (folha == null || !folha.HasAnimation("default_south") || folha.GetFrameTexture("default_south", 0) is not AtlasTexture q) return false;
		using var imagem = q.Atlas.GetImage();
		if (imagem == null || imagem.GetSize() != new Vector2I(224, 224)) return false;
		if (imagem.IsCompressed()) imagem.Decompress();
		ulong assinatura = 1469598103934665603UL;
		for (int i = 0; i < 48; i++)
		for (int y = 0; y < 32; y++)
		for (int x = 0; x < 32; x++)
		{
			Color c = imagem.GetPixel(i % 7 * 32 + x, i / 7 * 32 + y);
			assinatura = unchecked((assinatura ^ (c.A > 0 ? c.ToRgba32() : 0U)) * 1099511628211UL);
		}
		GD.Print($"[dbabidi]   assinatura de Demon, Dabura.dmi {assinatura:x16}");
		return assinatura == 0xf63f86101aeda0d6UL;
	}

	private async Tarefa Dupla421(Jandirus.Server.GameServer srv, int eu, bool perfil)
	{
		List<int> dupla = srv.PalcoBB_Dupla421(eu, perfil);
		try
		{
			bool juntos = await Ate(() => dupla.Count == 2 && FolhaNaTela(dupla[0]) == FolhaDoYakon && FolhaNaTela(dupla[1]) == FolhaDoDabura
				&& dupla.All(id => Boneco(id) is { } b && b.IsVisibleInTree() && NoQuadro(b, 100)), 5);
			await Segundos(0.8);
			string pose = perfil ? "13c-dupla-perfil" : "13b-dupla-frente";
			Fotografar($"user://dbabidi-{pose}.png");
			Conferir(juntos, $"T9d. As duas folhas novas aparecem juntas no quadro [{pose}; {dupla.Count} corpos]");
			if (juntos && Boneco(dupla[0]) is { } monstro && Boneco(dupla[1]) is { } reiDaFoto)
			{
				Vector2 local = perfil ? new Vector2(15, -18) : new Vector2(0, -20);
				bool boca = Camada425(monstro) is { } pele && monstro.BocaDoYakon421.IsEqualApprox(pele.Position + pele.Scale * local);
				Conferir(boca, $"Y425.3. O dreno acompanha a boca na pose {pose} [{monstro.BocaDoYakon421}]");
				bool lado = Mathf.IsEqualApprox(reiDaFoto.PorteDeTeste, 1f) && Mathf.Abs(monstro.GlobalPosition.Y - reiDaFoto.GlobalPosition.Y) < 1f;
				Conferir(lado, $"Y425.4. Dupla na mesma linha com o porte normal de Dabura [{pose}]");
			}
			if (juntos && perfil && Boneco(dupla[0]) is { } yakon)
			{
				var folhaY = yakon.FolhaDoCorpo;
				bool camadas = CorDaFolha421(folhaY, "default_north", 38, 15, "469928")
					&& CorDaFolha421(folhaY, "default_north", 23, 20, "42a9dd")
					&& CorDaFolha421(folhaY, "default_north", 32, 20, "42a9dd")
					&& CorDaFolha421(folhaY, "default_north", 23, 25, "091112")
					&& CorDaFolha421(folhaY, "default_north", 28, 24, "c6e864")
					&& CorDaFolha421(folhaY, "default_west", 31, 17, "091112")
					&& CorDaFolha421(folhaY, "default_west", 36, 16, "c6e864");
				Conferir(camadas, "Y421.6. A raiz do chifre cobre o ombro so de costas, com ombro por cima de perfil");
				bool detalhes = CorDaFolha421(folhaY, "default_south", 14, 16, "c6e864")
					&& CorDaFolha421(folhaY, "default_south", 19, 25, "091112")
					&& CorDaFolha421(folhaY, "default_west", 36, 16, "c6e864")
					&& CorDaFolha421(folhaY, "default_west", 21, 23, "091112")
					&& CorDaFolha421(folhaY, "default_east", 19, 16, "c6e864")
					&& CorDaFolha421(folhaY, "default_east", 34, 23, "091112");
				Conferir(detalhes, "Y421.10. Espinhos curtos nos ombros e pregas ao redor do rosto na frente e nos dois perfis");
				bool parado = folhaY != null;
				foreach (string dir in new[] { "north", "south", "east", "west" })
				foreach (string acao in new[] { "default_", "walk_", "attack_" })
					parado &= MesmoQuadro421(folhaY, "default_" + dir, acao + dir) && folhaY?.GetFrameCount(acao + dir) == 1;
				srv.PalcoBB_Costas421(dupla[0]);
				bool virou = await Ate(() => yakon.AnimacaoDeTeste == "default_north", 2);
				if (virou) Fotografar("user://dbabidi-13e-yakon-costas.png");
				Conferir(parado && virou, $"Y421.7. Yakon apenas gira [parado {parado}, virou {virou}]");
			}
			if (juntos && perfil && Boneco(dupla[1]) is { } rei)
			{
				var folha = rei.FolhaDoCorpo;
				// (2026-12-18, o pedido 431) Conferir as poses da folha original no lugar das poses exclusivas do desenho anterior.
				string[] direcoes = ["south", "north", "east", "west"];
				bool repouso = true, fases = true;
				for (int i = 0; i < direcoes.Length; i++)
				{
					string dir = direcoes[i];
					repouso &= AnimacaoDmi431(folha, "default_" + dir, 24 + i, 4, true, 35, 2);
					fases &= AnimacaoDmi431(folha, "walk_" + dir, i, 4, true, 2, 2, 2, 2)
						&& AnimacaoDmi431(folha, "attack_" + dir, 16 + i, 4, false, 1)
						&& AnimacaoDmi431(folha, "blast_" + dir, 20 + i, 4, false, 1)
						&& AnimacaoDmi431(folha, "flight_mov_" + dir, 38 + i, 4, true, 1);
				}
				Conferir(repouso, "D431.1. As quatro vistas em repouso usam os dois quadros originais por 3,5 s e 0,2 s");
				Conferir(repouso && ArteDmi431(folha), "Y421.8. O repouso e os 48 desenhos coincidem com Demon, Dabura.dmi");
				bool adicionais = AnimacaoDmi431(folha, "ko", 32, 1, false, 1)
					&& AnimacaoDmi431(folha, "kb", 33, 1, false, 1, 1, 1, 1)
					&& AnimacaoDmi431(folha, "meditate", 37, 1, true, 1)
					&& AnimacaoDmi431(folha, "train", 42, 1, true, 1, 1, 1, 1, 1, 1);
				Conferir(adicionais, "D431.2. Nocaute, arremesso, meditacao e treino mantem quadros e tempos do DMI");
				bool botas = CorDaFolha421(folha, "walk_south", 17, 30, "ffffcc", 1)
					&& CorDaFolha421(folha, "walk_south", 14, 30, "010101", 1)
					&& CorDaFolha421(folha, "walk_south", 14, 30, "ffffcc", 3)
					&& CorDaFolha421(folha, "walk_south", 17, 30, "010101", 3);
				Conferir(botas, "Y421.9. As botas alternam o apoio na passada do DMI");
				srv.PalcoBB_Golpe421(dupla[1]);
				bool saiu = await Ate(() => rei.AnimacaoDeTeste == "attack_west", 2);
				if (saiu)
				{
					await Segundos(0.06);
					Fotografar("user://dbabidi-13d-dabura-golpe.png");
				}
				bool voltou = await Ate(() => rei.AnimacaoDeTeste == "default_west", 2);
				Conferir(fases && saiu && voltou, $"Y421.5. Passo, golpe, disparo e voo do Dabura acompanham o DMI [fases {fases}, golpe {saiu}, volta {voltou}]");
			}
		}
		finally { srv.PalcoGN_TirarOsSeis(dupla); }
	}

	/// <summary>As reguas da tela nos quatro da foto -- a ordem e a do palco: Pui Pui, Dabura, Babidi, e o Demon comum.</summary>
	private void OsTresNaTela(List<int> tres)
	{
		CharacterVisual? puiPui = Boneco(tres[0]), dabura = Boneco(tres[1]), babidi = Boneco(tres[2]), comum = Boneco(tres[3]);
		Conferir(puiPui?.FolhaDoCorpoDeTeste == FolhaDoPuiPui && dabura?.FolhaDoCorpoDeTeste == FolhaDoDabura && babidi?.FolhaDoCorpoDeTeste == FolhaDoBabidi,
				 "T9a. AS TRES FOLHAS NA TELA: o Pui Pui (`Aliens/Alien 6`), o Dabura (`Capangas421/Dabura`) e o Babidi (`Misc/Babidi`) "
				 + $"[{Arquivo(puiPui?.FolhaDoCorpoDeTeste)}, {Arquivo(dabura?.FolhaDoCorpoDeTeste)}, {Arquivo(babidi?.FolhaDoCorpoDeTeste)}]");

		bool? Cabelo(CharacterVisual? v) => v?.TemCabeloVisivelDeTeste;
		Conferir(new[] { puiPui, dabura, babidi }.All(v => v != null && !v.TemCabeloVisivelDeTeste),
				 $"T9b. OS TRES CARECAS NA TELA [cabelo na tela: Pui Pui {Cabelo(puiPui)}, Dabura {Cabelo(dabura)}, Babidi {Cabelo(babidi)}]");

		// A lista da raca ainda traz o Demon comum com a folha original e os olhos de gente.
		bool? Olhos(CharacterVisual? v) => v?.OlhosVisiveisDeTeste;
		Conferir(new[] { puiPui, dabura, babidi }.All(v => v != null && !v.OlhosVisiveisDeTeste)
				 && comum?.FolhaDoCorpoDeTeste == FolhaDoDemonComum && Olhos(comum) == true,
				 "T9c. OS TRES SEM OS OLHOS DE GENTE POR CIMA e o Demon comum na folha original da raca, COM olhos "
				 + $"[olhos na tela: Pui Pui {Olhos(puiPui)}, Dabura {Olhos(dabura)}, Babidi {Olhos(babidi)}; Demon comum {Olhos(comum)}, na folha "
				 + $"{Arquivo(comum?.FolhaDoCorpoDeTeste)}]");
	}

	// =====================================================================
	// O QUE A TELA SABE
	// =====================================================================
	/// <summary>O id do chefe deste molde que esta no mundo agora (0 = nao esta).</summary>
	private static int IdDoChefe(Jandirus.Server.GameServer srv, string molde) => srv.PalcoSY_Chefe(molde) is { } c ? c.Corpo.Id : 0;

	/// <summary>A cena de chegada que esta na tela agora e a de alguem com este nome?</summary>
	private static bool CenaDe(string nome) =>
		CenaDaChegada.NaTelaDeTeste is { } c && c.NomeDeTeste.Contains(nome, StringComparison.OrdinalIgnoreCase);

	/// <summary>O boneco deste corpo na minha tela, pela mesma busca que o jogo usa (nulo = fora do meu mundo).</summary>
	private static CharacterVisual? Boneco(int id) =>
		id != 0 ? World.Instancia?.CorpoDeTeste(id)?.GetNodeOrNull<CharacterVisual>("Visual") : null;

	/// <summary>A folha do corpo deste id desenhado na minha tela ("" = nao desenhado).</summary>
	private static string FolhaNaTela(int id) => Boneco(id)?.FolhaDoCorpoDeTeste ?? "";

	/// <summary>A cena de forma deste corpo acabou na minha tela (a do servidor acaba antes da poeira do estouro aqui)?</summary>
	private static bool CenaAcabouNaTela(int id) => World.Instancia?.CenaEmCursoDeTeste(id) == null;

	/// <summary>Esta arte e a da nave do Babidi?</summary>
	private static bool EhANave(string arte) => arte.EndsWith(ArteDaNave, StringComparison.Ordinal);

	/// <summary>
	/// A NAVE ESTA DESENHADA NESTA CELULA? O node de obra que nao esta de saida (a lista de obras e refeita inteira, e o velho fica na arvore
	/// ate o fim do quadro), visivel, com a arte dela.
	/// </summary>
	private static bool NaveNaTela(int cx, int cy) =>
		World.Instancia?.ObraDeTeste(cx, cy) is { } o && !o.IsQueuedForDeletion() && o.IsVisibleInTree() && EhANave(o.Arte);

	/// <summary>
	/// O MEIO DO DESENHO DA OBRA NO MEIO DA CELULA DELA (x) e o pe na base (y), em pixels de mundo -- a regua do `--diagcellpod`. A arte da
	/// nave tem 90 px de largura sobre uma celula de 32: sem o deslocamento do dado (`pixelX` -29) ela sai torta, quase um tile pra direita.
	/// </summary>
	private static bool Centrada(ObraDesenhada? o, int cx, int cy)
	{
		if (o?.GetChildren().OfType<AnimatedSprite2D>().FirstOrDefault() is not { SpriteFrames: { } folha } sprite
			|| folha.GetFrameTexture(sprite.Animation, 0) is not { } quadro) return false;
		float meio = o!.Position.X + sprite.Position.X + quadro.GetSize().X / 2f, pe = o.Position.Y + sprite.Position.Y + quadro.GetSize().Y;
		return Mathf.Abs(meio - (cx * T + T / 2f)) < 0.5f && Mathf.Abs(pe - (cy + 1) * T) < 0.5f;
	}

	/// <summary>Ha algum boneco com a folha do Babidi desenhado no meu mundo?</summary>
	private static bool HaBabidiNaTela() =>
		World.Instancia is { } w && Achar<CharacterVisual>(w, v => v.FolhaDoCorpoDeTeste == FolhaDoBabidi && v.IsVisibleInTree()) != null;

	/// <summary>O PONTO DESTE NODE CAI DENTRO DA FOTO? O quadro e o da viewport, com a camera ja aplicada (a regua do `--diagbuu`).</summary>
	private static bool NoQuadro(Node2D n, float margem) =>
		n.GetViewport() is { } v && v.GetVisibleRect().Grow(-margem).HasPoint(n.GetGlobalTransformWithCanvas().Origin);

	/// <summary>O que a minha tela sabe de um boneco, pra frase de uma regua.</summary>
	private static string NaTelaDiag(CharacterVisual? v) =>
		v == null ? "fora da minha tela"
				  : $"folha {Arquivo(v.FolhaDoCorpoDeTeste)}, cabelo {v.TemCabeloVisivelDeTeste}, olhos de gente {v.OlhosVisiveisDeTeste}";

	private static string Arquivo(string? caminho) => caminho is { Length: > 0 } c ? System.IO.Path.GetFileNameWithoutExtension(c) : "-";

	private static float Tiles(Vec2 a, Vec2 b) => (a - b).Length / T;

	/// <summary>Quantos tiles separam dois corpos no servidor (99 = um deles nao esta no mundo).</summary>
	private static float TilesEntre(Jandirus.Server.GameServer srv, int a, int b) =>
		srv.PalcoSY_PosicaoDe(a) is { } pa && srv.PalcoSY_PosicaoDe(b) is { } pb ? Tiles(pa, pb) : 99f;

	private static bool NaTela(GameClient cli, ZoneKey z) =>
		cli.Zone.Equals(z) && World.Instancia?.ZonaMontadaDeTeste == z.Hash && TelaDeCarregamento.Instancia?.NoAr != true;

	private static N? Achar<N>(Node raiz, Func<N, bool> serve) where N : Node
	{
		if (raiz is N n && !n.IsQueuedForDeletion() && serve(n)) return n;
		foreach (Node filho in raiz.GetChildren())
			if (Achar(filho, serve) is { } achado) return achado;
		return null;
	}

	// =====================================================================
	// AS MAOS
	// =====================================================================
	/// <summary>
	/// O FOTOGRAFO NUM PONTO LIVRE PERTO DESTE, E A CAMERA LA: o salto e do palco (`PalcoSY_PertoDe`), e a espera e a do meu corpo chegar -- a
	/// correcao do salto -- e assentar. O robo nao anda ate lugar nenhum: nada aqui depende de sorte de posicao.
	/// </summary>
	private async System.Threading.Tasks.Task<bool> LevarOFotografo(Jandirus.Server.GameServer srv, int eu, Vec2 onde)
	{
		srv.PalcoSY_PertoDe(eu, onde);
		if (srv.PalcoSY_PosicaoDe(eu) is not { } la) return false;
		var alvo = new Vector2(la.X, la.Y);
		bool chegou = await Ate(() => World.Instancia?.PosicaoLocal is { } p && p.DistanceTo(alvo) < 24f, 6);
		await Segundos(0.6);
		return chegou;
	}

	/// <summary>O zoom da camera, pelo caminho do menu de pausa (a preferencia e a camera juntas, como o `--diagginyu`).</summary>
	private static void Zoom(int z)
	{
		Boot.Config.Zoom = z;
		World.Instancia?.AplicarZoom(z);
	}

	/// <summary>
	/// UM SOCO DE VERDADE DO JOGADOR: a tecla de ataque (o evento do `InputMap`, o caminho de quem joga: o corpo local toca a pose e manda o
	/// pacote); se o servidor nao registrar o golpe em 0,4 s, o pacote de golpe leve do cliente direto (`GameClient.SendAction`, o mesmo pacote
	/// da tecla). Quem diz que o soco SAIU e o servidor (o prazo da pose de ataque do corpo andou) -- a vida intacta do Babidi sozinha nao
	/// separa "nada o atinge" de "ninguem bateu". Devolve por onde saiu ("" = nao saiu).
	/// </summary>
	private async System.Threading.Tasks.Task<string> Socar(GameClient cli, Jandirus.Server.GameServer srv, int eu)
	{
		long antes = srv.PalcoBB_UltimoGolpeDe(eu);
		Input.ParseInputEvent(new InputEventAction { Action = "attack", Pressed = false });
		Input.ParseInputEvent(new InputEventAction { Action = "attack", Pressed = true });
		bool pelaTecla = await Ate(() => srv.PalcoBB_UltimoGolpeDe(eu) != antes, 0.4);
		Input.ParseInputEvent(new InputEventAction { Action = "attack", Pressed = false });
		if (pelaTecla) return "tecla";
		cli.SendAction(Protocol.Golpe.Leve);
		return await Ate(() => srv.PalcoBB_UltimoGolpeDe(eu) != antes, 0.6) ? "pacote" : "";
	}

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
		foreach (string l in _linhas) GD.Print("[dbabidi] " + l);
		GD.Print(_falhas.Count == 0 ? "[dbabidi] ===== TUDO OK =====" : $"[dbabidi] ===== {_falhas.Count} FALHA(S) =====");
		foreach (string f in _falhas) GD.Print("[dbabidi]   - " + f);
		GetTree().Quit(_falhas.Count == 0 ? 0 : 1);
	}
}
