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
///   T2. a nave do Babidi na Terra (a `Puran Ship`), desenhada e solida -- foto `dbabidi-2-a-nave`;
///   T3. sete dias depois o Pui Pui e o Dabura saem dela: as duas cenas de chegada EM FILA (`dbabidi-3-cena-pui-pui`,
///       `dbabidi-4-cena-dabura`) e os dois ao lado da nave, cada um na vaga dele, o Dabura so observando (`dbabidi-5-os-dois-na-nave`) -- as
///       folhas do dono, sem cabelo e sem os olhos de gente por cima;
///   T4. um de cada vez: o Pui Pui cai, e o Dabura entra na luta com a fala dele -- foto `dbabidi-6-dabura-entra`;
///   T5. o Dabura cai, o selo se quebra, e o Boo desperta FAT BOO ao lado da nave (`dbabidi-7-cena-boo`), com o BABIDI atras dele
///       (`dbabidi-8-fat-boo-e-babidi`);
///   T6. nada atinge o Babidi: o soco de verdade do jogador, colado nele, nao tira vida nem encosta -- foto `dbabidi-9-babidi-intocavel`;
///   T7. o Babidi segue o Boo: o Boo levado pra longe, e o Babidi chega andando -- foto `dbabidi-10-babidi-segue`;
///   T7b. (o pedido 232j) o Boo da saga nao se absorve antes do Kid: o Fat Boo em pedacos, o "Absorver" do jogador pelo pacote do cliente,
///       e o jogo recusa -- foto `dbabidi-10b-boo-nao-se-absorve`;
///   T8. a divisao: o jogo fala que o Majin Boo matou o Babidi, antes da frase da divisao, e ele some da tela e do servidor
///       (`dbabidi-11-boo-mata-o-babidi`); passada a cena, o Super Boo sem Babidi nenhum (`dbabidi-12-super-boo-sem-babidi`);
///   T9. os tres lado a lado, de frente, e um Demon comum com a mesma folha do Dabura, de contra-exemplo -- foto `dbabidi-13-os-tres`;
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
	/// AS FOLHAS QUE O DONO APONTOU (*"o sprite do pui pui fica no [Aliens/Alien 6.png] e do dabura [Demons/Demon - Form 1.png]"*) e a do
	/// Babidi, ESCRITAS AQUI e nao lidas do `CapangasDoBabidi.Folhas`: a regua que le a constante da producao passa com a constante trocada.
	/// </summary>
	private const string FolhaDoPuiPui = "res://Assets/Sprites/Character Icons/Aliens/Alien 6.tres";
	private const string FolhaDoDabura = "res://Assets/Sprites/Character Icons/Demons/Demon - Form 1.tres";
	private const string FolhaDoBabidi = "res://Assets/Sprites/Character Icons/Misc/Babidi.tres";

	/// <summary>O fim do caminho da arte da nave -- a `Puran Ship`, a escolha do dono.</summary>
	private const string ArteDaNave = "Puran Ship.tres";

	/// <summary>
	/// O BP DE PALCO do jogador, passado o marco: muito acima do Pui Pui (1 bi), do Dabura (5 bi) e do Boo (30 e 45 bi) -- o dano que ele
	/// leva escala com a razao dos poderes, e a gosma do Super Boo so pega quem e mais fraco que ela.
	/// </summary>
	private const double BpDePalco = 500_000_000_000;

	/// <summary>
	/// O ESCUDO DO FOTOGRAFO (a carencia de quem renasce, `PalcoT_FotografoNaCarencia`): o Dabura que entra na luta caca o jogador com o golpe
	/// letal, e um golpe que o arremessa leva a camera embora da foto. Passa do roteiro inteiro; o soco da T6 a gasta, e ela volta depois.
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
		GD.Print("[dbabidi] ===== A NAVE DO BABIDI: O PUI PUI, O DABURA E O BABIDI ATRAS DO FAT BOO (dono, 2026-11-13, o pedido 232) =====");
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
		srv.PalcoSY_Bp(eu, 1_500_000_000);
		bool avisou = await Ate(() => Disse("nave do mago BABIDI pousou na Terra"), 6);
		await Segundos(0.6);
		Fotografar("user://dbabidi-1-marco.png");
		bool naveNoAviso = srv.NaveDaSagaDeTeste(Elo) != null && cli.Obras.Any(o => EhANave(o.Arte));
		Conferir(calado && avisou && Disse("acontecerá em 7 dias") && srv.PalcoSY_Fase(Elo) == "Contando" && naveNoAviso,
				 "T1. COM 1,5 BI COMECA A SAGA DO BOO, E A NAVE DO BABIDI APARECE NO AVISO (o dono, perguntado: *\"No aviso dos 7 dias\"*): com 1,4 bi "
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
		bool ninguemSaiu = srv.PalcoSY_Chefe("pui_pui") == null && srv.PalcoSY_Chefe("dabura") == null && srv.PalcoSY_Chefe(SagaDoBuu.Molde) == null;
		string armadura = double.IsPositiveInfinity(nave.Armadura) ? "infinita" : nave.Armadura.ToString("0");
		Conferir(la && naLista && desenhada && centrada && bloqueia && longe <= 4.5f && ninguemSaiu,
				 "T2. A NAVE DO BABIDI NA TERRA (*\"esses inimigos vao aparecer primeiro perto da nave do babidi\"*; a arte e a `Puran Ship`): a obra "
				 + "desenhada ao lado do jogador com a folha dela (e nao o retangulo cinza de quem nao tem arte), dentro do quadro da foto, o desenho "
				 + "centrado na celula dela e de pe na base, a celula solida na minha copia do mapa -- e ninguem saiu dela antes dos 7 dias "
				 + $"[na lista {naLista}; desenhada {desenhada} (arte {Arquivo(desenho?.Arte)}, {desenho?.CamadasDeTeste ?? 0} camada(s)); centrada {centrada}; solida {bloqueia}; "
				 + $"a {longe:0.#} tiles de mim; ninguem saiu {ninguemSaiu}; servidor: tipo {nave.Tipo}, armadura {armadura}]");

		// ---------------------------------------------------------------- T3: o setimo dia -- o Pui Pui e o Dabura saem da nave
		srv.PalcoSY_PularDias(7);
		int puiPui = IdDoChefe(srv, "pui_pui"), dabura = IdDoChefe(srv, "dabura");
		// O PUI PUI SEM CEREBRO ATE CAIR: chefe de saga caca o jogador assim que nasce, e a foto e dos DOIS AO LADO DA NAVE. O que se mede dele
		// e o lugar onde nasce, a folha e a queda; a luta de um chefe e das bancadas de IA. No mesmo quadro do nascimento: nenhum tique da
		// mente dele passou.
		srv.PalcoGosma_SemCerebro(puiPui, true);
		Vec2 nasceuP = srv.PalcoSY_PosicaoDe(puiPui).GetValueOrDefault(), nasceuD = srv.PalcoSY_PosicaoDe(dabura).GetValueOrDefault();
		bool cenaP = await Ate(() => CenaDe("Pui"), 8);
		await Segundos(1.6);
		Fotografar("user://dbabidi-3-cena-pui-pui.png");
		bool cenaD = await Ate(() => CenaDe("Dabura"), 12);
		await Segundos(1.6);
		Fotografar("user://dbabidi-4-cena-dabura.png");
		// AS DUAS CENAS VAO EM FILA (uma a cada 7 s), E A ULTIMA SAI DA FILA ANTES DE APARECER: a fila do servidor esvazia quando a do Dabura e
		// mandada, e o cliente so a desenha depois (a r4 e a r5 do `--diagginyu` fotografaram nessa fresta). A fila esvazia, a ultima cena
		// aparece, e sai -- so entao a foto do mundo.
		await Ate(() => !srv.PalcoGN_CenasNaFila(), 20);
		await Ate(() => CenaDaChegada.NaTelaDeTeste != null, 3);
		await Ate(() => CenaDaChegada.NaTelaDeTeste == null, 10);
		bool osDoisNaTela = await Ate(() => Boneco(puiPui) != null && Boneco(dabura) != null, 4);
		await Segundos(0.5);
		Fotografar("user://dbabidi-5-os-dois-na-nave.png");
		Conferir(puiPui != 0 && dabura != 0 && cenaP && cenaD && Disse("saem da nave do Babidi"),
				 "T3. NO SETIMO DIA O PUI PUI E O DABURA SAEM DA NAVE (*\"antes de enfrentar o majin boo tera a luta contra pui pui, dabura etc\"*): o "
				 + "chat conta, e as duas cenas de chegada saem EM FILA -- a do Pui Pui e, depois dela, a do Dabura "
				 + $"[Pui Pui #{puiPui}, cena {cenaP}; Dabura #{dabura}, cena {cenaD}; ouvi: {UltimasDitas()}]");
		CharacterVisual? vp = Boneco(puiPui), vd = Boneco(dabura);
		Conferir(osDoisNaTela && vp?.FolhaDoCorpoDeTeste == FolhaDoPuiPui && vd?.FolhaDoCorpoDeTeste == FolhaDoDabura
				 && vp is { TemCabeloVisivelDeTeste: false, OlhosVisiveisDeTeste: false } && vd is { TemCabeloVisivelDeTeste: false, OlhosVisiveisDeTeste: false },
				 "T3a. AS FOLHAS DO DONO NA TELA (*\"o sprite do pui pui fica no [Aliens/Alien 6.png] e do dabura [Demons/Demon - Form 1.png]\"*), "
				 + "carecas e SEM OS OLHOS DE GENTE POR CIMA (as duas folhas ja trazem o rosto) "
				 + $"[Pui Pui: {NaTelaDiag(vp)}; Dabura: {NaTelaDiag(vd)}]");
		float pDaNave = Tiles(nasceuP, daNave), dDaNave = Tiles(nasceuD, daNave), entreOsDois = Tiles(nasceuP, nasceuD);
		float dDoLugar = srv.PalcoSY_PosicaoDe(dabura) is { } ondeD ? Tiles(ondeD, nasceuD) : 99f;
		Conferir(pDaNave <= 3f && dDaNave <= 3f && entreOsDois >= 2f && dDoLugar <= 1f && srv.PalcoSY_Observando("dabura") && !srv.PalcoSY_Observando("pui_pui"),
				 "T3b. OS DOIS AO LADO DA NAVE, CADA UM NA VAGA DELE, E SO O PUI PUI E DA LUTA (o dono, perguntado: *\"Um de cada vez\"*): os dois nasceram "
				 + "a ate tres tiles dela e longe um do outro, e o Dabura so observa, parado onde nasceu "
				 + $"[Pui Pui a {pDaNave:0.#} tiles da nave, Dabura a {dDaNave:0.#}; {entreOsDois:0.#} tiles um do outro; o Dabura a {dDoLugar:0.#} de onde "
				 + $"nasceu, observando {srv.PalcoSY_Observando("dabura")}; o Pui Pui observando {srv.PalcoSY_Observando("pui_pui")}]");
		// O PARCEIRO LONGE, e o Dabura continua NA VAGA DELE: a licao da fila das pods (a r4 do agente `ginyu`) -- a nave e obra solida, e quem
		// espera "ao lado dela" pelo passo generico de quem observa (cinco tiles atras do parceiro) pode parar ali so porque bateu nela. Com o
		// Pui Pui onze tiles ao sul, o passo generico levaria o Dabura embora pelo chao livre; o da vaga o deixa onde esta.
		srv.PalcoSY_ChefePerto("pui_pui", daNave + new Vec2(0, 11 * T));
		await Segundos(3.0);
		float dDaVaga = srv.PalcoSY_PosicaoDe(dabura) is { } ondeAgora ? Tiles(ondeAgora, nasceuD) : 99f;
		Conferir(srv.PalcoSY_Observando("dabura") && dDaVaga <= 1f,
				 "T3c. ...E ELE ESPERA A VEZ NA VAGA DELE, AO LADO DA NAVE, e nao atras de quem luta: com o Pui Pui levado onze tiles ao sul por tres "
				 + $"segundos, o Dabura nao sai do lugar [o Dabura a {dDaVaga:0.#} tiles de onde nasceu; observando {srv.PalcoSY_Observando("dabura")}]");
		srv.PalcoSY_ChefePerto("pui_pui", nasceuP);   // de volta a vaga dele: e ao lado da nave que ele cai

		// ---------------------------------------------------------------- T4: um de cada vez -- o Pui Pui cai, o Dabura entra
		srv.PalcoSY_Derrubar("pui_pui", eu);
		bool entrou = await Ate(() => Disse("Agora quem luta é o Rei dos Demônios") && !srv.PalcoSY_Observando("dabura"), 6);
		await Segundos(1.0);
		Fotografar("user://dbabidi-6-dabura-entra.png");
		Conferir(entrou && Disse("Pui Pui cai, derrotado") && srv.PalcoSY_Chefe("pui_pui") == null && srv.PalcoSY_Chefe("dabura") != null
				 && srv.PalcoSY_Chefe(SagaDoBuu.Molde) == null,
				 "T4. UM DE CADA VEZ: o Pui Pui cai, e so entao o Dabura para de observar e entra na luta, com a fala dele -- e o Boo ainda dorme "
				 + $"[entrou {entrou}; ouvi: {UltimasDitas()}]");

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

	/// <summary>As reguas da tela nos quatro da foto -- a ordem e a do palco: Pui Pui, Dabura, Babidi, e o Demon comum.</summary>
	private void OsTresNaTela(List<int> tres)
	{
		CharacterVisual? puiPui = Boneco(tres[0]), dabura = Boneco(tres[1]), babidi = Boneco(tres[2]), comum = Boneco(tres[3]);
		Conferir(puiPui?.FolhaDoCorpoDeTeste == FolhaDoPuiPui && dabura?.FolhaDoCorpoDeTeste == FolhaDoDabura && babidi?.FolhaDoCorpoDeTeste == FolhaDoBabidi,
				 "T9a. AS TRES FOLHAS NA TELA: o Pui Pui (`Aliens/Alien 6`), o Dabura (`Demons/Demon - Form 1`) e o Babidi (`Misc/Babidi`) "
				 + $"[{Arquivo(puiPui?.FolhaDoCorpoDeTeste)}, {Arquivo(dabura?.FolhaDoCorpoDeTeste)}, {Arquivo(babidi?.FolhaDoCorpoDeTeste)}]");

		bool? Cabelo(CharacterVisual? v) => v?.TemCabeloVisivelDeTeste;
		Conferir(new[] { puiPui, dabura, babidi }.All(v => v != null && !v.TemCabeloVisivelDeTeste),
				 $"T9b. OS TRES CARECAS NA TELA [cabelo na tela: Pui Pui {Cabelo(puiPui)}, Dabura {Cabelo(dabura)}, Babidi {Cabelo(babidi)}]");

		// O CONTRA-EXEMPLO E A PROVA DE QUE A REGUA VE OLHO QUANDO HA: o Demon comum veste a MESMA folha do Dabura, tirada da lista da raca no
		// catalogo e nao do indice reservado -- e nele a camada de olhos de gente esta acesa
		bool? Olhos(CharacterVisual? v) => v?.OlhosVisiveisDeTeste;
		Conferir(new[] { puiPui, dabura, babidi }.All(v => v != null && !v.OlhosVisiveisDeTeste)
				 && comum?.FolhaDoCorpoDeTeste == FolhaDoDabura && Olhos(comum) == true,
				 "T9c. OS TRES SEM OS OLHOS DE GENTE POR CIMA -- e o Demon comum, com a MESMA folha do Dabura (a da lista da raca Demon), COM eles: o "
				 + "indice reservado e o que separa O Dabura de um Demon de mesma folha "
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
