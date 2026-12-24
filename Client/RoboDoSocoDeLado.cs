using System.Threading.Tasks;
using Godot;
using Jandirus.Core.Appearance;
using Jandirus.Core.World;
using Jandirus.Net;
using FormasDeFrost = Jandirus.Core.Races.FormasDeFrost;

namespace Jandirus.Client;

/// <summary>
/// ============================ BANCADA DA ROUPA NO SOCO DE LADO (`--diagsocodelado`, o pedido 286) ============================
/// O dono (2026-12-05), com a foto de um Saiyajin de armadura vermelha socando pro leste: *"ao usar um soco ou ataque de ki enquanto ta
/// de lado, a roupa n acompanha a mudanca de posicao e fica bugada virada pro lado errado"*. O corpo-base desenha o `attack_east` com o
/// TRONCO DE FRENTE; a peca sem desenho de soco (a `RedArmor` e mais 25) descia a escada do `CharacterVisual.Escolher` ate o parado de
/// PERFIL. A regra nova: no soco/tiro de lado, a roupa sem soco nem tiro desenhados empresta o parado DE FRENTE -- so quando o corpo a
/// vista faz a pose de frente (a lista medida do `CorposDeFrente`, `VisualCatalog.SocoDeFrente`/`TiroDeFrente`).
///
///     &lt;godot&gt; --path . --position 1920,0 --resolution 640x360 --diagsocodelado
///
/// Sem rede e sem mundo: o catalogo, as folhas e o `CharacterVisual` de producao (`Vestir`, `SetMotion`, `RestartState`, `SetPose`).
/// As reguas leem a CAMADA (nome da animacao, quadro, meta `sync`) e o PIXEL das folhas (o quadro que a camada escolheu); so as fotos
/// precisam de desenho, por isso a janela.
///   (1) o NOME que cada roupa/armadura do catalogo escolhe no soco e no tiro, leste e oeste, num corpo da lista: as 26 sem soco nem
///       tiro vao pro parado de frente, e TODAS as outras escolhem exatamente o que a escada de antes escolhe (o botao de defeito).
///   (2) a COBERTURA DO TRONCO das 19 pecas de tronco da familia (armaduras e trajes): piso e ganho, medidos fora do jogo.
///   (3) as guardas: corpo fora da lista, soco x tiro, o corpo da forma a vista, norte e sul, cabelo/rabo/olhos/o que se usa, as outras
///       poses, o quadro congelado e a volta ao parado de perfil quando o soco acaba.
///   (4) a lista do `CorposDeFrente` bate com o pixel de toda folha que vira corpo (a mesma conta do `pedido/286/mede_socos_286.py`).
///   (5) fotos pro dono em `Trailer/bruto/pedido286/roupa/`.
/// CONTRA-EXEMPLO: `CharacterVisual.SocoEmprestaDePerfilDeTeste` (a escada de antes) -- as reguas (1) e (2) tem que reprovar com ele.
///
/// (2026-12-23, o pedido 481) AGORA HA DUAS ARTES. O corpo novo soca de PERFIL, tem quatro golpes, e toda peca do catalogo traz os mesmos quadros
/// dele: nao ha o que emprestar. As reguas (1) a (3) continuam num corpo que conserva a arte antiga (o Frost do jogador, `CorpoAntigo`), com os
/// limites de sempre. A (4) mede a folha que o jogo veste, nova ou antiga. E entrou a do corpo novo, no adulto e no jovem:
///   (6) cada peca do catalogo, nos quatro golpes e no tiro, nas quatro direcoes: a MESMA pose e o mesmo quadro do corpo, com o tronco (e as pernas,
///       na calca) cobertos como no parado. CONTRA-EXEMPLOS: a peca que fica parada enquanto o corpo bate, e a peca da outra idade.
/// </summary>
public partial class RoboDoSocoDeLado : Node
{
	private const string Tag = "[dsoco]";

	/// <summary>
	/// O corpo do Saiyajin da foto: `NewTanMale` (o `Corpo = 1` do Saiyajin no `visual.json`). (2026-12-23, o pedido 481) Ele veste a folha nova, que
	/// soca e atira de perfil: e o corpo da regua (6).
	/// </summary>
	private const int CorpoMoreno = 1;
	private const string FolhaDoCorpoMoreno = "res://Assets/Sprites/Character Icons/NewTanMale.tres";

	/// <summary>
	/// (2026-12-23, o pedido 481) O CORPO DAS REGUAS (1) A (3): o Frost do jogador conserva a arte antiga, que soca e atira de frente. O tronco do
	/// `Changeling Frieza Form 4` cai nas mesmas linhas do `NewTanMale` de antes, e os limites do pedido 286 valem sem mexer. O `Changeling 5 Kold`
	/// soca de perfil e fica fora da lista; o `GoldIcer` e a unica forma de Frost com folha nova.
	/// </summary>
	private const string CorpoAntigo = "Changeling Frieza Form 4", FormaDePerfil = "Changeling 5 Kold", FormaNova = "GoldIcer";
	private static readonly string FolhaDoCorpoAntigo = FormasDeFrost.Caminho(CorpoAntigo);

	/// <summary>A armadura da foto do dono (achada pela mascara de pixel, `pedido/286/leitor_a/acha_peca.py`).</summary>
	private const string ArmaduraDaFoto = "res://Assets/Sprites/Clothes/Armor/RedArmor.tres";

	/// <summary>
	/// UMA PECA SEM SOCO E SEM VOO (2026-12-06, a rodada at1): a `Turtle Shell` so tem `walk_*`. Das 26 pecas sem soco nem tiro, seis nao
	/// tem desenho de voo (esta, `Angel Wings`, `Halo`, `ToSWingsBlack`, `Abdominal_Machinegun`, `Armor`): voando de lado elas descem a
	/// escada ate o degrau do pedido 286, e e a cerca "so soco e tiro" que as deixa no parado de LADO. A `RedArmor` tem voo desenhado e
	/// nunca chega la -- so com ela a regua (3f) passava sem a cerca.
	/// </summary>
	private const string CascoSemVoo = "res://Assets/Sprites/Clothes/Turtle Shell.tres";

	/// <summary>
	/// O TRONCO do corpo de arte antiga no quadro 0 do `attack_east`/`attack_west`: as linhas 18 a 24, abaixo do braco do soco e acima do calcao
	/// (85 px opacos dos dois lados no `NewTanMale` de 2026-12-05). (2026-12-23, o pedido 481) No `Changeling Frieza Form 4` sao 89. Medido fora do
	/// jogo nas 19 pecas de <see cref="PecasDeTronco"/>: com a escada de antes a cobertura vai de 0,17 (`Armor_Elite`) a 0,56 (os trajes); com o parado
	/// de frente, de 0,51 (`Armor_Elite`) a 0,90 (os trajes). A `RedArmor` da foto: 0,26 -> 0,78.
	/// </summary>
	private const int TroncoDe = 18, TroncoAte = 24;

	/// <summary>A cobertura minima do tronco com o conserto: abaixo do menor medido (0,51) e acima de toda armadura Saiyajin sem ele (ate 0,44).</summary>
	private const double PisoDoTronco = 0.50;

	/// <summary>O ganho minimo de cobertura sobre a escada de antes, peca a peca: o menor medido foi 0,34 (os trajes, 0,56 -> 0,90).</summary>
	private const double GanhoMinimoDoTronco = 0.25;

	/// <summary>O deslize horizontal do criterio de "pose de frente", em px por 32 de largura (o mesmo do `mede_socos_286.py`).</summary>
	private const int DeslizePor32 = 3;

	/// <summary>As pecas de TRONCO da familia (as que vestem o peito): as 15 armaduras Saiyajin e os 4 trajes.</summary>
	private static readonly string[] PecasDeTronco =
	[
		"res://Assets/Sprites/Clothes/Blue Armor.tres",
		"res://Assets/Sprites/Clothes/Blue suit.tres",
		"res://Assets/Sprites/Clothes/GinsDynastyArmorRed.tres",
		"res://Assets/Sprites/Clothes/Gray suit.tres",
		"res://Assets/Sprites/Clothes/Red Armor.tres",
		"res://Assets/Sprites/Clothes/Red cool Custom Suit(edited).tres",
		"res://Assets/Sprites/Clothes/TurlesArmor.tres",
		"res://Assets/Sprites/Clothes/Yellow suit.tres",
		"res://Assets/Sprites/Clothes/Armor/Armor.tres",
		"res://Assets/Sprites/Clothes/Armor/Armor_Elite.tres",
		"res://Assets/Sprites/Clothes/Armor/Armor_Rit1.tres",
		"res://Assets/Sprites/Clothes/Armor/Armor_Rit2.tres",
		"res://Assets/Sprites/Clothes/Armor/BlueArmor.tres",
		"res://Assets/Sprites/Clothes/Armor/GinsDynastyArmorRed.tres",
		"res://Assets/Sprites/Clothes/Armor/Nappa Armor.tres",
		"res://Assets/Sprites/Clothes/Armor/RaditzArmorTobiUchiha.tres",
		"res://Assets/Sprites/Clothes/Armor/RedArmor.tres",
		"res://Assets/Sprites/Clothes/Armor/TurlesArmorTobiUchiha.tres",
		"res://Assets/Sprites/Clothes/Armor/WTFArmor.tres",
	];

	/// <summary>Onde as fotos vao (o orquestrador manda pro dono). `Trailer` tem `.gdignore`: o editor nao importa o que cai la.</summary>
	private const string PastaDasFotos = "res://Trailer/bruto/pedido286/roupa";

	private static readonly (string Fam, Facing Lado)[] PosesDeLado =
		[("attack", Facing.East), ("attack", Facing.West), ("blast", Facing.East), ("blast", Facing.West)];

	/// <summary>As poses que nao sao soco nem tiro, das reguas (3f) e (6d).</summary>
	private static readonly Protocol.Pose[] OutrasPoses =
		[Protocol.Pose.Nocauteado, Protocol.Pose.Meditando, Protocol.Pose.Voando, Protocol.Pose.Treinando, Protocol.Pose.Normal];

	private VisualCatalog _cat = null!;
	private Node2D _bancada = null!;
	private int _ok, _falhou;

	private void Regua(bool passou, string rotulo, string medido)
	{
		if (passou) _ok++; else _falhou++;
		GD.Print($"{Tag} {(passou ? "OK   " : "FALHA")} {rotulo}: {medido}");
	}

	private static void Nota(string s) => GD.Print($"{Tag}       {s}");

	public override void _ExitTree() => CharacterVisual.SocoEmprestaDePerfilDeTeste = false;

	public override async void _Ready()
	{
		GD.Print($"{Tag} ==== A ROUPA NO SOCO E NO TIRO DE LADO (o pedido 286, 2026-12-05) ====");
		try
		{
			if (VistosDeGente.Catalogo is not { } cat)
			{
				Regua(false, "(montagem) o catalogo visual carrega", "sem `res://Assets/Data/visual.json`");
				return;
			}
			_cat = cat;
			_bancada = new Node2D { Name = "Bancada", Visible = false };
			AddChild(_bancada);
			// (2026-12-23, o pedido 481) as reguas (1) a (3) pedem um corpo de arte antiga que esteja na lista, e a (6) um corpo de folha nova
			bool antigo = DeFrente(FolhaDoCorpoAntigo), novo = Geracoes480.CorpoDe(FolhaDoCorpoMoreno, false) != null;
			Regua(antigo && novo && _cat.SocoDeFrente.Count >= 50,
				  "(montagem) a lista `CorposDeFrente` tem o corpo antigo das reguas (1) a (3), e o corpo da foto veste a folha nova",
				  $"soco {_cat.SocoDeFrente.Count} folhas, tiro {_cat.TiroDeFrente.Count}; "
				  + $"{CorpoAntigo} de arte antiga e nas duas listas {antigo}, NewTanMale de folha nova {novo}");

			OsNomes();
			ACoberturaDoTronco();
			AsGuardas();
			OCorpoNovo();
			AListaBateComOPixel();
			await AsFotos();
		}
		catch (Exception e)
		{
			Regua(false, "a bancada rodou ate o fim", e.ToString());
		}
		finally
		{
			CharacterVisual.SocoEmprestaDePerfilDeTeste = false;
			GD.Print(_falhou == 0
				? $"{Tag} ===== TUDO OK ({_ok} reguas) ====="
				: $"{Tag} ===== {_falhou} FALHA(S) em {_ok + _falhou} reguas =====");
			GetTree().Quit(_falhou == 0 ? 0 : 1);
		}
	}

	// =====================================================================
	// O BONECO E AS CAMADAS
	// =====================================================================
	/// <summary>Um boneco vestido pelo `Vestir` de producao, parado (o relogio dele so anda quando a regua chama o `_Process`).</summary>
	private CharacterVisual Boneco(Node pai, string raca, int corpo, string cabelo, bool rabo, bool scouter, params string[] pecas)
	{
		CharacterVisual vis = Vestido(pai, raca, new Appearance { Cabelo = cabelo, Corpo = corpo, ScouterNoRosto = scouter }, pecas);
		if (rabo) vis.MostrarRabo(true);
		return vis;
	}

	/// <summary>(2026-12-23, o pedido 481) O corpo de arte antiga das reguas (1) a (3): um Frost com as tres formas (base, 1a e 2a Evolucao).</summary>
	private CharacterVisual Antigo(Node pai, params string[] pecas) =>
		Vestido(pai, FormasDeFrost.Raca, new Appearance { FormasDeFrost = [CorpoAntigo, FormaDePerfil, FormaNova] }, pecas);

	private CharacterVisual Vestido(Node pai, string raca, Appearance ficha, string[] pecas)
	{
		var vis = new CharacterVisual { Name = "Boneco" };
		pai.AddChild(vis);
		vis.SetProcess(false);
		ficha.Roupa = [.. pecas.Select(p => new PecaDeRoupa(p))];
		vis.Vestir(_cat, ficha, raca, "Male");
		return vis;
	}

	/// <summary>(2026-12-23, o pedido 481) Este corpo conserva a arte antiga e esta nas duas listas: soca e atira de frente?</summary>
	private bool DeFrente(string folha) =>
		Geracoes480.CorpoDe(folha, false) == null && _cat.SocoDeFrente.Contains(folha) && _cat.TiroDeFrente.Contains(folha);

	private static AnimatedSprite2D? Roupa(CharacterVisual vis, int i = 0)
	{
		foreach ((string nome, AnimatedSprite2D s) in vis.CamadasDeTeste())
			if (nome == $"roupa{i}") return s;
		return null;
	}

	/// <summary>Poe o boneco na pose (soco = `RestartState("attack")`, tiro = `RestartState("blast")`, o caminho do `World`) e devolve a animacao da roupa 0.</summary>
	private static string NaPose(CharacterVisual vis, string fam, Facing lado)
	{
		vis.SetMotion(lado, false);
		vis.RestartState(fam);
		return Roupa(vis)?.Animation.ToString() ?? "(sem camada)";
	}

	/// <summary>A mesma pose com a escada de ANTES (o botao de defeito), e o botao desligado de novo.</summary>
	private static string NaPoseDeAntes(CharacterVisual vis, string fam, Facing lado)
	{
		CharacterVisual.SocoEmprestaDePerfilDeTeste = true;
		try { return NaPose(vis, fam, lado); }
		finally
		{
			CharacterVisual.SocoEmprestaDePerfilDeTeste = false;
			vis.RestartState(fam);   // devolve o boneco a escada de hoje
		}
	}

	/// <summary>A folha nao tem NENHUM desenho de soco nem de tiro (`attack*`/`blast*`, com ou sem direcao)? A familia do pedido.</summary>
	private static bool SemSocoNemTiro(SpriteFrames f) =>
		!f.GetAnimationNames().Any(a => a.StartsWith("attack", StringComparison.Ordinal) || a.StartsWith("blast", StringComparison.Ordinal));

	private static string ParadoDeFrente(SpriteFrames f) => f.HasAnimation("default_south") ? "default_south" : "walk_south";

	private static string Curto(string caminho) => caminho.GetFile().GetBaseName();

	// =====================================================================
	// (1) O NOME QUE CADA PECA ESCOLHE
	// =====================================================================
	private void OsNomes()
	{
		var todas = _cat.Roupas.Concat(_cat.Armaduras).ToList();
		int familia = 0, familiaCerta = 0, outras = 0, comparadas = 0, antesDePerfil = 0;
		var erradasDaFamilia = new List<string>();
		var diferencas = new List<string>();
		int familiaDeAntes = 0;   // o contra-exemplo: a mesma regua com a escada de antes
		foreach (string peca in todas)
		{
			CharacterVisual vis = Antigo(_bancada, peca);
			try
			{
				SpriteFrames? f = Roupa(vis)?.SpriteFrames;
				if (f == null) { diferencas.Add($"{Curto(peca)}: nao vestiu"); continue; }
				bool daFamilia = SemSocoNemTiro(f);
				if (daFamilia) familia++; else outras++;
				bool todasCertas = true, todasCertasAntes = true;
				foreach ((string fam, Facing lado) in PosesDeLado)
				{
					string hoje = NaPose(vis, fam, lado);
					string antes = NaPoseDeAntes(vis, fam, lado);
					comparadas++;
					if (daFamilia)
					{
						if (hoje != ParadoDeFrente(f)) { todasCertas = false; erradasDaFamilia.Add($"{Curto(peca)} {fam}_{lado}: '{hoje}'"); }
						if (antes != ParadoDeFrente(f)) todasCertasAntes = false;
						if (antes.EndsWith("_east", StringComparison.Ordinal) || antes.EndsWith("_west", StringComparison.Ordinal)) antesDePerfil++;
					}
					else if (hoje != antes) diferencas.Add($"{Curto(peca)} {fam}_{lado}: hoje '{hoje}', antes '{antes}'");
				}
				if (daFamilia && todasCertas) familiaCerta++;
				if (daFamilia && todasCertasAntes) familiaDeAntes++;
			}
			finally { vis.QueueFree(); }
		}
		Regua(familia > 0 && familiaCerta == familia && erradasDaFamilia.Count == 0,
			  "(1a) NO SOCO E NO TIRO DE LADO, AS PECAS SEM SOCO NEM TIRO VESTEM O PARADO DE FRENTE",
			  $"medido {familiaCerta} de {familia} pecas (esperado 26), em 4 poses cada; erradas: {string.Join("; ", erradasDaFamilia.Take(6))}");
		Regua(diferencas.Count == 0 && outras > 0,
			  "(1b) TODAS AS OUTRAS PECAS ESCOLHEM O MESMO QUE A ESCADA DE ANTES",
			  $"medido {diferencas.Count} diferenca(s) em {outras} pecas x 4 poses ({comparadas} poses no total); primeiras: {string.Join("; ", diferencas.Take(6))}");
		Regua(familiaDeAntes == 0 && antesDePerfil == familia * 4,
			  "(defeito injetado: a escada de antes) a mesma regua (1a) REPROVA",
			  $"com o defeito {familiaDeAntes} de {familia} pecas no parado de frente e {antesDePerfil} de {familia * 4} poses no parado de PERFIL");
	}

	// =====================================================================
	// (2) A COBERTURA DO TRONCO
	// =====================================================================
	private void ACoberturaDoTronco()
	{
		// o contra-exemplo: com o botao, o "depois" do jogo E a escada de antes -- a cobertura cai pro "antes" e o ganho pra zero
		var abaixoComDefeito = new List<string>();
		int reprovadasComDefeito = 0;
		foreach (string peca in PecasDeTronco)
		{
			if (!_cat.Roupas.Contains(peca) && !_cat.Armaduras.Contains(peca))
			{
				Regua(false, $"(2) COBERTURA DO TRONCO {Curto(peca)}", "a peca saiu do catalogo");
				continue;
			}
			CharacterVisual vis = Antigo(_bancada, peca);
			try
			{
				double menorDepois = 1, menorGanho = 1, menorAntes = 1;
				foreach ((string fam, Facing lado) in PosesDeLado)
				{
					NaPose(vis, fam, lado);
					double depois = Cobertura(vis);
					CharacterVisual.SocoEmprestaDePerfilDeTeste = true;
					double antes;
					try { vis.RestartState(fam); antes = Cobertura(vis); }
					finally { CharacterVisual.SocoEmprestaDePerfilDeTeste = false; vis.RestartState(fam); }
					menorDepois = Math.Min(menorDepois, depois);
					menorGanho = Math.Min(menorGanho, depois - antes);
					menorAntes = Math.Min(menorAntes, antes);
				}
				Regua(menorDepois >= PisoDoTronco && menorGanho >= GanhoMinimoDoTronco,
					  $"(2) COBERTURA DO TRONCO {Curto(peca)}",
					  $"medido {menorDepois:0.00} (piso {PisoDoTronco:0.00}), ganho {menorGanho:+0.00;-0.00} sobre a escada de antes "
					  + $"(minimo {GanhoMinimoDoTronco:0.00}); antes {menorAntes:0.00}");
				if (menorAntes < PisoDoTronco) abaixoComDefeito.Add(Curto(peca));
				// a mesma conta da regua com o "antes" no lugar do "depois": piso pelo antes, ganho zero
				if (!(menorAntes >= PisoDoTronco && 0 >= GanhoMinimoDoTronco)) reprovadasComDefeito++;
			}
			finally { vis.QueueFree(); }
		}
		Regua(abaixoComDefeito.Contains("RedArmor") && abaixoComDefeito.Count == 15 && reprovadasComDefeito == PecasDeTronco.Length,
			  "(defeito injetado: a escada de antes) a mesma regua (2) REPROVA",
			  $"com o defeito {reprovadasComDefeito} de {PecasDeTronco.Length} reprovadas, {abaixoComDefeito.Count} abaixo do piso (esperado 15, as armaduras; "
			  + $"a RedArmor entre elas: {abaixoComDefeito.Contains("RedArmor")})");
	}

	/// <summary>
	/// A fracao do TRONCO do corpo (linhas <see cref="TroncoDe"/>..<see cref="TroncoAte"/> do quadro 0 do corpo) coberta por pixel opaco
	/// da roupa 0, no quadro que ela escolheu. -1 = nao deu pra medir (sem camada, ou folhas de tamanhos diferentes).
	/// </summary>
	private static double Cobertura(CharacterVisual vis)
	{
		if (vis.QuadroDoCorpoDeTeste(primeiro: true) is not { } corpo || Roupa(vis) is not { } r || r.SpriteFrames is not { } f) return -1;
		bool[]? peca = Mascara(f, r.Animation, r.Frame, out int w, out int h);
		if (peca == null || w != corpo.GetWidth() || h != corpo.GetHeight()) return -1;
		int tronco = 0, coberto = 0;
		for (int y = TroncoDe; y <= TroncoAte && y < h; y++)
			for (int x = 0; x < w; x++)
			{
				if (corpo.GetPixel(x, y).A <= 0) continue;
				tronco++;
				if (peca[y * w + x]) coberto++;
			}
		return tronco == 0 ? -1 : (double)coberto / tronco;
	}

	// =====================================================================
	// (3) AS GUARDAS
	// =====================================================================
	private void AsGuardas()
	{
		// (3a) o corpo que soca de perfil. (2026-12-23, o pedido 481) O Yardrat ganhou folha nova; aqui ficam os dois que o dono mandou manter, o
		// `DemonForm1` e o Fat Boo, nenhum deles nas listas
		foreach ((string raca, int indice, string folha) in new[]
				 {
					 ("Demon", Jandirus.Core.Races.EvolucaoDemonio.CorpoInicial, Jandirus.Core.Races.EvolucaoDemonio.FolhaInicial),
					 ("Majin", Jandirus.Core.Races.SagaDoMajin.PrimeiroCorpo, Jandirus.Core.Races.SagaDoMajin.Corpos[0]),
				 })
		{
			CharacterVisual perfil = Boneco(_bancada, raca, indice, "Bald", rabo: false, scouter: false, ArmaduraDaFoto);
			try
			{
				var lidas = PosesDeLado.Select(p => (Hoje: NaPose(perfil, p.Fam, p.Lado), Antes: NaPoseDeAntes(perfil, p.Fam, p.Lado))).ToList();
				string vistas = string.Join(", ", lidas.Select(l => l.Hoje));
				Regua(perfil.FolhaDoCorpoDeTeste == folha && Geracoes480.CorpoDe(folha, false) == null
					  && !_cat.SocoDeFrente.Contains(folha) && !_cat.TiroDeFrente.Contains(folha)
					  && lidas.All(l => l.Hoje == l.Antes) && vistas == "walk_east, walk_west, walk_east, walk_west",
					  $"(3a) NUM CORPO QUE SOCA DE PERFIL ({Curto(folha)}, fora da lista) A ARMADURA FICA NO PARADO DE LADO",
					  $"corpo {Curto(perfil.FolhaDoCorpoDeTeste)}; medido {vistas}");
			}
			finally { perfil.QueueFree(); }
		}

		// (3b) soco e tiro sao duas listas: o androide (`GochekAndroid`) soca de frente e atira de lado
		const string FolhaDoAndroide = "res://Assets/Sprites/NPCs/GochekAndroid.tres";
		CharacterVisual andr = Boneco(_bancada, "Android", 0, "Bald", rabo: false, scouter: false, ArmaduraDaFoto);
		try
		{
			string soco = NaPose(andr, "attack", Facing.East), tiro = NaPose(andr, "blast", Facing.East);
			Regua(andr.FolhaDoCorpoDeTeste == FolhaDoAndroide && _cat.SocoDeFrente.Contains(FolhaDoAndroide) && !_cat.TiroDeFrente.Contains(FolhaDoAndroide)
				  && soco == "walk_south" && tiro == "walk_east",
				  "(3b) SOCO E TIRO SAO MEDIDOS A PARTE: o androide soca de frente (armadura de frente) e atira de lado (armadura de lado)",
				  $"corpo {Curto(andr.FolhaDoCorpoDeTeste)}; medido soco '{soco}', tiro '{tiro}'");
		}
		finally { andr.QueueFree(); }

		// (3c) o corpo A VISTA decide. (2026-12-23, o pedido 481) O Majin e a Forma Pura ganharam folha nova: quem ainda vai do soco de frente pro de
		// lado na arte antiga e o Frost, da base pra 1a Evolucao
		string folhaDePerfil = FormasDeFrost.Caminho(FormaDePerfil);
		CharacterVisual frost = Antigo(_bancada, ArmaduraDaFoto);
		try
		{
			string base0 = NaPose(frost, "attack", Facing.East);
			frost.CorpoDaForma(Jandirus.Core.Forms.Catalogo.Def("frost6"));
			string naForma = NaPose(frost, "attack", Facing.East);
			bool formaVestida = frost.AnimacaoDaFormaDeTeste.StartsWith("attack", StringComparison.Ordinal);
			frost.CorpoDaForma(Jandirus.Core.Forms.CorpoDeForma.Nenhum);
			string deVolta = NaPose(frost, "attack", Facing.East);
			Regua(formaVestida && !_cat.SocoDeFrente.Contains(folhaDePerfil) && Geracoes480.CorpoDe(folhaDePerfil, false) == null
				  && base0 == "walk_south" && naForma == "walk_east" && deVolta == "walk_south",
				  "(3c) QUEM DECIDE E O CORPO A VISTA: na base do Frost a armadura vai de frente, na forma que soca de lado fica de lado, e volta",
				  $"medido base '{base0}', forma '{naForma}' (forma vestida {formaVestida}), sem a forma '{deVolta}'");
		}
		finally { frost.QueueFree(); }

		// ...e a forma de folha NOVA por cima de um corpo antigo troca tambem a folha da peca: no Fat Boo a armadura e a antiga, na Forma Pura e a nova
		CharacterVisual majin = Boneco(_bancada, "Majin", Jandirus.Core.Races.SagaDoMajin.PrimeiroCorpo, "Bald", rabo: false, scouter: false, ArmaduraDaFoto);
		try
		{
			string Lida() => (Roupa(majin)?.SpriteFrames?.HasMeta("g480") == true ? "nova " : "antiga ") + NaPose(majin, "attack", Facing.East);
			string gordo = Lida();
			majin.CorpoDaForma(Jandirus.Core.Forms.CorpoDeForma.MajinPuro);
			string puro = Lida();
			majin.CorpoDaForma(Jandirus.Core.Forms.CorpoDeForma.Nenhum);
			string outraVez = Lida();
			Regua(gordo == "antiga walk_east" && puro == "nova attack_east" && outraVez == "antiga walk_east",
				  "(3c) A FOLHA DA ARMADURA TAMBEM SEGUE O CORPO A VISTA: antiga no Fat Boo, nova na Forma Pura, e volta",
				  $"medido Fat Boo '{gordo}', Forma Pura '{puro}', de volta '{outraVez}'");
		}
		finally { majin.QueueFree(); }

		// (3d) norte e sul nao mudam; (3e) cabelo sem soco (Raphtalia), rabo, olhos e o scouter nao mudam; (3f) as outras poses nao mudam
		CharacterVisual sai = Antigo(_bancada, ArmaduraDaFoto);
		try
		{
			var norteSul = new List<string>();
			foreach (string fam in new[] { "attack", "blast" })
				foreach (Facing lado in new[] { Facing.North, Facing.South })
				{
					string hoje = NaPose(sai, fam, lado), antes = NaPoseDeAntes(sai, fam, lado);
					if (hoje != antes) norteSul.Add($"{fam}_{lado}: '{hoje}' x '{antes}'");
				}
			Regua(norteSul.Count == 0, "(3d) NORTE E SUL NAO MUDAM (soco e tiro)", $"medido {norteSul.Count} diferenca(s) {string.Join("; ", norteSul)}");

			AsOutrasCamadas();

			var poses = new List<string>();
			void AsOutrasPoses(CharacterVisual vis, string quem)
			{
				foreach (Protocol.Pose pose in OutrasPoses)
					foreach (Facing lado in new[] { Facing.East, Facing.West })
					{
						vis.SetMotion(lado, false);
						vis.SetPose(Protocol.Pose.Normal);
						vis.SetPose(pose);
						string hoje = Roupa(vis)?.Animation.ToString() ?? "";
						CharacterVisual.SocoEmprestaDePerfilDeTeste = true;
						string antes;
						try { vis.SetPose(Protocol.Pose.Normal); vis.SetPose(pose); antes = Roupa(vis)?.Animation.ToString() ?? ""; }
						finally { CharacterVisual.SocoEmprestaDePerfilDeTeste = false; }
						if (hoje != antes) poses.Add($"{quem} {pose}/{lado}: '{hoje}' x '{antes}'");
					}
			}
			AsOutrasPoses(sai, "RedArmor");
			// (2026-12-06, a rodada at1) ...e numa peca SEM VOO desenhado, a que chega ao degrau do pedido 286 fora do soco -- ver `CascoSemVoo`
			CharacterVisual casco = Antigo(_bancada, CascoSemVoo);
			string vooDoCasco;
			try
			{
				AsOutrasPoses(casco, "Turtle Shell");
				casco.SetMotion(Facing.East, false);
				casco.SetPose(Protocol.Pose.Normal);
				casco.SetPose(Protocol.Pose.Voando);
				vooDoCasco = Roupa(casco)?.Animation.ToString() ?? "";
			}
			finally { casco.QueueFree(); }
			Regua(poses.Count == 0 && vooDoCasco == "walk_east", "(3f) KO, MEDITAR, VOO, TREINO E PARADO NAO MUDAM",
				  $"medido {poses.Count} diferenca(s) {string.Join("; ", poses)}; a `Turtle Shell` (sem voo desenhado) voando pro leste veste '{vooDoCasco}'");
		}
		finally { sai.QueueFree(); }

		// (3g) a peca emprestada fica CONGELADA no quadro 0 enquanto o corpo soca; (3h) acabado o soco, volta ao parado de lado
		CharacterVisual giro = Antigo(_bancada, ArmaduraDaFoto);
		try
		{
			giro.SetMotion(Facing.East, false);
			giro.SetPose(Protocol.Pose.Normal);
			string paradoAntes = Roupa(giro)?.Animation.ToString() ?? "";
			giro.RestartState("attack");
			AnimatedSprite2D? r = Roupa(giro);
			bool sincronizada = r != null && r.GetMeta("sync", true).AsBool();
			int maiorQuadroDaRoupa = 0, passos = 0;
			string corpoAntes = giro.AnimacaoDeTeste;
			// o relogio a mao: 0,02 s por passo, ate o `flick` acabar (no maximo 6 s de jogo)
			while (!giro.FlickAcabouDeTeste && passos < 300)
			{
				giro._Process(0.02);
				passos++;
				if (!giro.FlickAcabouDeTeste && r != null) maiorQuadroDaRoupa = Math.Max(maiorQuadroDaRoupa, r.Frame);
			}
			string paradoDepois = Roupa(giro)?.Animation.ToString() ?? "";
			Regua(r != null && !sincronizada && maiorQuadroDaRoupa == 0 && corpoAntes.StartsWith("attack", StringComparison.Ordinal) && passos > 1,
				  "(3g) A PECA EMPRESTADA FICA CONGELADA NO QUADRO 0 durante o soco",
				  $"medido sync {sincronizada}, maior quadro da roupa {maiorQuadroDaRoupa} em {passos} passos de 0,02 s (corpo em '{corpoAntes}')");
			Regua(giro.FlickAcabouDeTeste && paradoDepois == paradoAntes && paradoDepois == "walk_east",
				  "(3h) ACABADO O SOCO A PECA VOLTA AO PARADO DE LADO",
				  $"medido antes do soco '{paradoAntes}', depois '{paradoDepois}' (soco acabou {giro.FlickAcabouDeTeste})");

			// (3i) (2026-12-23, o pedido 481) o jogo sorteia um de quatro golpes, e a folha antiga so tem o soco: os quatro caem nele
			var golpes = new List<string>();
			for (int g = 0; g < Tiro; g++)
			{
				Golpear(giro, g);
				golpes.Add($"{giro.AnimacaoDeTeste}/{Roupa(giro)?.Animation}");
			}
			Regua(golpes.Count == 4 && golpes.All(g => g == "attack_east/walk_south"),
				  "(3i) NO CORPO ANTIGO OS QUATRO GOLPES SAO O MESMO SOCO, com a armadura no parado de frente",
				  $"medido corpo/armadura {string.Join(", ", golpes)}");
		}
		finally { giro.QueueFree(); }
	}

	/// <summary>
	/// (3e) SO A ROUPA EMPRESTA O PARADO DE FRENTE. (2026-12-23, o pedido 481) O Frost nao tem cabelo: esta regua pede o primeiro corpo de raca com
	/// cabelo que conserva a arte antiga e esta nas duas listas (hoje o `Demon4`).
	/// </summary>
	private void AsOutrasCamadas()
	{
		const string rotulo = "(3e) CORPO, CABELO SEM SOCO (Raphtalia), RABO, OLHOS E SCOUTER NAO MUDAM NO SOCO/TIRO DE LADO";
		var comCabelo = _cat.Corpos.Where(r => VisualCatalog.TemCabelo(r.Key))
			.SelectMany(r => r.Value.Masculino.Select((folha, i) => (Raca: r.Key, Corpo: i, Folha: folha)))
			.Where(c => DeFrente(c.Folha)).ToList();
		if (comCabelo.Count == 0)
		{
			Regua(false, rotulo, "nenhum corpo de raca com cabelo conserva a arte antiga e soca de frente");
			return;
		}
		CharacterVisual gente = Boneco(_bancada, comCabelo[0].Raca, comCabelo[0].Corpo, "Raphtalia", rabo: true, scouter: true, ArmaduraDaFoto);
		try
		{
			var outrasCamadas = new List<string>();
			string lidas = "";
			foreach ((string fam, Facing lado) in PosesDeLado)
			{
				NaPose(gente, fam, lado);
				string hoje = ForaDaRoupa(gente);
				CharacterVisual.SocoEmprestaDePerfilDeTeste = true;
				string antes;
				try { gente.RestartState(fam); antes = ForaDaRoupa(gente); }
				finally { CharacterVisual.SocoEmprestaDePerfilDeTeste = false; gente.RestartState(fam); }
				if (hoje != antes) outrasCamadas.Add($"{fam}_{lado}: [{hoje}] x [{antes}]");
				lidas = hoje;
			}
			// as tres que nao tem soco nem tiro desenhados -- as que o filtro `_roupa` da regra protege -- tem que estar entre as lidas
			bool vestidas = lidas.Contains("Hair_Raphtalia:") && lidas.Contains("Tail:") && lidas.Contains("Scouter:");
			// ...e a armadura do mesmo boneco tem que ter ido de frente: sem isso a regra nem rodou neste corpo
			string daArmadura = NaPose(gente, "attack", Facing.East);
			Regua(outrasCamadas.Count == 0 && vestidas && daArmadura == "walk_south", rotulo,
				  $"medido {outrasCamadas.Count} diferenca(s) em 4 poses (Raphtalia, rabo e scouter vestidos: {vestidas}; armadura '{daArmadura}'); "
				  + $"{string.Join("; ", outrasCamadas.Take(3))} [{lidas}]");
		}
		finally { gente.QueueFree(); }
	}

	/// <summary>Toda camada do boneco que NAO e roupa (corpo, forma, rabo, cabelo, olhos, o que se usa), como `folha:animacao`.</summary>
	private static string ForaDaRoupa(CharacterVisual vis)
	{
		var roupas = vis.CamadasDeTeste().Where(c => c.Nome.StartsWith("roupa", StringComparison.Ordinal)).Select(c => c.Sprite).ToList();
		var fora = new List<string>();
		foreach (Node n in vis.GetChildren())
			if (n is AnimatedSprite2D s && !roupas.Contains(s))
				fora.Add($"{Curto(s.SpriteFrames?.ResourcePath ?? "?")}:{s.Animation}:{s.Visible}");
		return string.Join(" ", fora);
	}

	// =====================================================================
	// (6) O CORPO NOVO: A PECA NA POSE DO CORPO, COBRINDO O QUE COBRIA PARADA (2026-12-23, o pedido 481)
	// =====================================================================
	/// <summary>Os quatro golpes na ordem do `RestartState(..., golpe)` -- soco, soco de esquerda, chute, chute de esquerda -- e o tiro por ultimo.</summary>
	private static readonly string[] Golpes = ["attack", "lpunch", "kick", "lkick", "blast"];
	private const int Tiro = 4, Parado = 5;
	private static readonly Facing[] QuatroLados = [Facing.South, Facing.North, Facing.East, Facing.West];

	/// <summary>As regioes do corpo no mapa `Generations/Membros`: o tronco (torso e abdomen) e as duas pernas.</summary>
	private const int Tronco = 0, Pernas = 1;

	/// <summary>Uma peca VESTE a regiao quando cobre 90% dela com o corpo parado, somadas as quatro direcoes.</summary>
	private const double Veste = 0.90;

	/// <summary>O manto aberto na frente: a perna que chuta sai dele, desenhada assim nas duas idades (-0,107 no chute).</summary>
	private static readonly string[] Mantos = ["Clothes_HoodedCloak", "Clothes_HoodlessCloak", "DragonAkatsukiOutfit", "Clothes Guardian"];

	/// <summary>
	/// QUANTO A COBERTURA PODE CAIR DO PARADO PRO GOLPE, somadas as direcoes e os quadros dele. Medido fora do jogo (2026-12-23), a pior peca de cada
	/// conta: no adulto, tronco -0,047 no golpe (`Armadura Bardock 3`) e -0,116 no tiro (as armaduras Saiyajin), pernas -0,022 e -0,010; no jovem,
	/// tronco -0,105 (`Armor Bardock`) e -0,133, pernas -0,056 e -0,008. A folga e de 0,02 a 0,03.
	/// </summary>
	private static double Folga(bool jovem, int regiao, int golpe, string peca) => (regiao, golpe) switch
	{
		(Tronco, Tiro) => jovem ? 0.16 : 0.14,
		(Tronco, _) => jovem ? 0.13 : 0.07,
		(_, Tiro) => 0.04,
		_ => Mantos.Contains(Curto(peca)) ? 0.13 : jovem ? 0.08 : 0.05,
	};

	/// <summary>Quantas pecas tem que vestir a regiao: medidas 75 no tronco e 49 nas pernas do adulto, 62 e 49 no jovem.</summary>
	private static int Minimo(bool jovem, int regiao) => regiao == Pernas ? 46 : jovem ? 59 : 72;

	private enum Defeito { Nenhum, PecaParada, OutraIdade }

	/// <summary>O que uma peca fez no corpo novo: as olhadas em que ela nao estava na pose do corpo, e os pontos dele que cobriu.</summary>
	private sealed class Medida481
	{
		public readonly List<string> Erradas = [];
		public int Olhadas, Quadros;
		/// <summary>[regiao, golpe], com o <see cref="Parado"/> na ultima coluna.</summary>
		public readonly int[,] Cobertos = new int[2, 6], Pontos = new int[2, 6];
		public double Cobre(int regiao, int golpe) => Pontos[regiao, golpe] == 0 ? 0 : (double)Cobertos[regiao, golpe] / Pontos[regiao, golpe];
	}

	/// <summary>O corpo da foto na folha nova, adulto ou jovem, com a peca.</summary>
	private CharacterVisual Novo(bool jovem, string peca) =>
		Vestido(_bancada, "Saiyan", new Appearance { Cabelo = "Bald", Corpo = CorpoMoreno, Jovem480 = jovem }, [peca]);

	/// <summary>Um golpe pelo caminho do `World.AoGolpe`: `RestartState("attack")` com o golpe da vez. O ultimo e o tiro.</summary>
	private static void Golpear(CharacterVisual vis, int golpe)
	{
		if (golpe == Tiro) vis.RestartState("blast");
		else vis.RestartState("attack", 0, golpe);
	}

	/// <summary>O canto do quadro que a camada mostra AGORA, na folha dela. Toda folha nova de corpo e de roupa tem a mesma grade.</summary>
	private static Vector2I? Canto(AnimatedSprite2D s) =>
		s.SpriteFrames?.GetFrameTexture(s.Animation, s.Frame) is AtlasTexture t ? (Vector2I)t.Region.Position : null;

	private const int LarguraDaFolha = 512;

	/// <summary>A folha nova inteira em RGBA, lida uma vez: quadro a quadro, cada leitura traria 1 MB da placa. Nula = nao e a grade de 16 colunas.</summary>
	private static byte[]? Folha(SpriteFrames f)
	{
		if ((f.GetFrameTexture("default_south", 0) as AtlasTexture)?.Atlas?.GetImage() is not { } img || img.GetWidth() != LarguraDaFolha) return null;
		if (img.GetFormat() != Image.Format.Rgba8) img.Convert(Image.Format.Rgba8);
		return img.GetData();
	}

	/// <summary>
	/// UMA PECA NO CORPO NOVO: parada, nos quatro golpes e no tiro, nas quatro direcoes. O relogio anda de 0,05 em 0,05 s ate o golpe acabar, e a cada
	/// passo a peca tem que estar na animacao, no quadro e na celula do corpo; acabado o golpe, os dois voltam ao parado. Cada quadro soma uma vez na
	/// conta da cobertura. Nula = o corpo ou a peca nao vestiu folha nova.
	/// </summary>
	private Medida481? Medir481(string peca, bool jovem, Defeito defeito = Defeito.Nenhum)
	{
		CharacterVisual vis = Novo(jovem, peca);
		try
		{
			AnimatedSprite2D corpo = vis.CamadasDeTeste().First(c => c.Nome == "corpo").Sprite;
			if (Roupa(vis) is not { } roupa) return null;
			if (defeito == Defeito.OutraIdade) roupa.SpriteFrames = Geracoes480.Obter(peca, !jovem);
			if (corpo.SpriteFrames?.HasMeta("g480") != true || roupa.SpriteFrames?.HasMeta("g480") != true) return null;
			if (Folha(corpo.SpriteFrames) is not { } pxDoCorpo || Folha(roupa.SpriteFrames) is not { } pxDaPeca) return null;
			byte[] membros = Geracoes480.Membros(jovem).Pontos;
			var m = new Medida481();

			void Olhar(string pose, int conta)
			{
				Vector2I? doCorpo = Canto(corpo), daPeca = Canto(roupa);
				string noCorpo = corpo.Animation.ToString(), naPeca = roupa.Animation.ToString();
				m.Olhadas++;
				if (noCorpo != pose || naPeca != pose || !roupa.Visible || roupa.Frame != corpo.Frame || doCorpo == null || doCorpo != daPeca)
					m.Erradas.Add($"{Curto(peca)} {pose}: corpo '{noCorpo}' quadro {corpo.Frame}, peca '{naPeca}' quadro {roupa.Frame}");
				if (conta < 0 || doCorpo is not { } c || daPeca is not { } p) return;
				if (conta != Parado) m.Quadros++;
				for (int i = 0; i < 32 * 32; i++)
				{
					int ponto = (c.Y + i / 32) * LarguraDaFolha + c.X + i % 32;
					if (pxDoCorpo[ponto * 4 + 3] == 0) continue;
					int regiao = (membros[ponto * 3] / 40) switch { 1 or 2 => Tronco, 5 or 6 => Pernas, _ => -1 };
					if (regiao < 0) continue;
					m.Pontos[regiao, conta]++;
					if (pxDaPeca[((p.Y + i / 32) * LarguraDaFolha + p.X + i % 32) * 4 + 3] != 0) m.Cobertos[regiao, conta]++;
				}
			}

			foreach (Facing lado in QuatroLados)
			{
				string dir = MoveRules.FacingSuffix(lado);
				vis.SetMotion(lado, false);
				vis.SetPose(Protocol.Pose.Normal);
				Olhar($"default_{dir}", Parado);
				for (int g = 0; g < Golpes.Length; g++)
				{
					string pose = $"{Golpes[g]}_{dir}";
					int visto = -1, quadros = 0;
					Golpear(vis, g);
					for (int passo = 0; passo < 100; passo++)
					{
						if (defeito == Defeito.PecaParada) { roupa.Animation = $"default_{dir}"; roupa.Frame = 0; }
						bool outro = corpo.Frame != visto;
						Olhar(pose, outro ? g : -1);
						if (outro) quadros++;
						visto = corpo.Frame;
						if (g == Tiro) break;
						vis._Process(0.05);
						if (vis.FlickAcabouDeTeste) break;
					}
					int desenhados = Geracoes480.Poses[pose].Length;
					if (quadros != desenhados) m.Erradas.Add($"{Curto(peca)} {pose}: passou por {quadros} de {desenhados} quadros");
					if (g != Tiro) Olhar($"default_{dir}", -1);
				}
			}
			return m;
		}
		// na hora, e nao no fim do quadro: a prateleira das folhas novas so solta a que nenhum boneco veste, e aqui passam mais de quatrocentas
		finally { vis.Free(); }
	}

	/// <summary>A regua da cobertura: passa com o minimo de pecas vestindo a regiao e nenhuma perdendo mais que a folga num golpe.</summary>
	private static (bool Passa, int Vestem, List<string> Caem, double Maior) Cobrem(Dictionary<string, Medida481> medidas, bool jovem, int regiao)
	{
		int vestem = 0;
		double maior = 0;
		var caem = new List<string>();
		foreach ((string peca, Medida481 m) in medidas)
		{
			double parada = m.Cobre(regiao, Parado);
			if (parada < Veste) continue;
			vestem++;
			string? queda = null;
			for (int g = 0; g < Golpes.Length; g++)
			{
				double perde = parada - m.Cobre(regiao, g);
				maior = Math.Max(maior, perde);
				if (perde > Folga(jovem, regiao, g, peca)) queda ??= $"{Curto(peca)} {Golpes[g]} ({parada:0.00} -> {m.Cobre(regiao, g):0.00})";
			}
			if (queda != null) caem.Add(queda);
		}
		return (vestem >= Minimo(jovem, regiao) && caem.Count == 0, vestem, caem, maior);
	}

	private void OCorpoNovo()
	{
		var pecas = _cat.Roupas.Concat(_cat.Armaduras).Distinct().ToList();
		int porPeca = QuatroLados.Sum(l => Golpes.Sum(g => Geracoes480.Poses[$"{g}_{MoveRules.FacingSuffix(l)}"].Length));
		foreach (bool jovem in new[] { false, true })
		{
			string idade = jovem ? "JOVEM" : "ADULTO";
			var medidas = new Dictionary<string, Medida481>(StringComparer.Ordinal);
			var semFolha = new List<string>();
			foreach (string peca in pecas)
			{
				if (Medir481(peca, jovem) is { } medida) medidas[peca] = medida;
				else semFolha.Add(Curto(peca));
			}
			var erradas = medidas.Values.SelectMany(v => v.Erradas).ToList();
			int quadros = medidas.Values.Sum(v => v.Quadros);
			Regua(semFolha.Count == 0 && erradas.Count == 0 && pecas.Count > 0 && quadros == pecas.Count * porPeca,
				  $"(6a) NO CORPO NOVO {idade} CADA PECA VESTE A POSE E O QUADRO DO CORPO, nos quatro golpes e no tiro, nas quatro direcoes",
				  $"medido {erradas.Count} erro(s) em {medidas.Values.Sum(v => v.Olhadas)} olhadas, {quadros} quadros em {medidas.Count} de {pecas.Count} pecas "
				  + $"({porPeca} por peca); sem folha nova: {string.Join(", ", semFolha.Take(6))}; erros: {string.Join("; ", erradas.Take(4))}");
			foreach ((int regiao, string nome) in new[] { (Tronco, "(6b) O TRONCO"), (Pernas, "(6c) AS PERNAS") })
			{
				(bool passa, int vestem, List<string> caem, double maior) = Cobrem(medidas, jovem, regiao);
				Regua(passa, $"{nome} DO CORPO NOVO {idade}: NO GOLPE E NO TIRO A PECA COBRE O QUE COBRIA PARADA",
					  $"medido {vestem} pecas que vestem a regiao (minimo {Minimo(jovem, regiao)}), maior perda {maior:0.000}, "
					  + $"{caem.Count} alem da folga: {string.Join("; ", caem.Take(4))}");
			}
			if (medidas.TryGetValue(ArmaduraDaFoto, out Medida481? foto))
				Nota($"a RedArmor no tronco do {idade}: parada {foto.Cobre(Tronco, Parado):0.00}, "
					 + string.Join(", ", Golpes.Select((nome, g) => $"{nome} {foto.Cobre(Tronco, g):0.00}")));
			if (jovem) continue;

			// os defeitos injetados, nas pecas que vestem o tronco ou as pernas
			var vestidas = medidas.Where(v => v.Value.Cobre(Tronco, Parado) >= Veste || v.Value.Cobre(Pernas, Parado) >= Veste).Select(v => v.Key).ToList();
			foreach (Defeito defeito in new[] { Defeito.PecaParada, Defeito.OutraIdade })
			{
				var ruins = new Dictionary<string, Medida481>(StringComparer.Ordinal);
				foreach (string peca in vestidas)
					if (Medir481(peca, jovem, defeito) is { } medida) ruins[peca] = medida;
				int foraDaPose = ruins.Values.Count(v => v.Erradas.Count > 0);
				var tronco = Cobrem(ruins, jovem, Tronco);
				var pernas = Cobrem(ruins, jovem, Pernas);
				string medido = $"medido {foraDaPose} de {ruins.Count} pecas fora da pose; tronco: {tronco.Vestem} vestem, {tronco.Caem.Count} caem; "
								+ $"pernas: {pernas.Vestem} vestem, {pernas.Caem.Count} caem";
				// medido fora do jogo: a peca parada derruba 68 de 75 no tronco e 48 de 49 nas pernas (as outras cobrem o boneco inteiro)
				if (defeito == Defeito.PecaParada)
					Regua(ruins.Count > 0 && ruins.Count == vestidas.Count && foraDaPose == ruins.Count && tronco.Caem.Count >= 60 && pernas.Caem.Count >= 44,
						  "(defeito injetado: a peca fica parada enquanto o corpo bate) as reguas (6a), (6b) e (6c) REPROVAM", medido);
				// a pose esta certa, e so a cobertura enxerga a folha trocada
				else
					Regua(ruins.Count > 0 && ruins.Count == vestidas.Count && foraDaPose == 0 && !tronco.Passa && !pernas.Passa,
						  "(defeito injetado: a peca da outra idade) as reguas (6b) e (6c) REPROVAM, com a pose certa", medido);
			}
		}

		// (6d) as outras poses, na armadura da foto e na `Turtle Shell`, que na arte antiga nao tinha voo
		var fora = new List<string>();
		string vooDoCasco = "";
		foreach (string peca in new[] { ArmaduraDaFoto, CascoSemVoo })
		{
			CharacterVisual vis = Novo(false, peca);
			try
			{
				foreach (Protocol.Pose pose in OutrasPoses)
					foreach (Facing lado in QuatroLados)
					{
						vis.SetMotion(lado, false);
						vis.SetPose(Protocol.Pose.Normal);
						vis.SetPose(pose);
						string noCorpo = vis.AnimacaoDeTeste, naPeca = Roupa(vis)?.Animation.ToString() ?? "";
						if (noCorpo != naPeca || Roupa(vis) is not { Visible: true }) fora.Add($"{Curto(peca)} {pose}/{lado}: corpo '{noCorpo}', peca '{naPeca}'");
						if (peca == CascoSemVoo && pose == Protocol.Pose.Voando && lado == Facing.East) vooDoCasco = naPeca;
					}
			}
			finally { vis.QueueFree(); }
		}
		Regua(fora.Count == 0 && vooDoCasco == "flight_east", "(6d) NO CORPO NOVO, KO, MEDITAR, VOO, TREINO E PARADO TAMBEM SAO OS DO CORPO",
			  $"medido {fora.Count} diferenca(s) {string.Join("; ", fora.Take(4))}; a `Turtle Shell` voando pro leste veste '{vooDoCasco}'");

		// (6e) A FORMA DE FOLHA NOVA POR CIMA DE UM CORPO ANTIGO: quem aparece e o `GoldIcer`, e a pose tem que ser a dele. A base escondida so tem o
		// passo, o soco e o tiro: se for ela que escolhe, o Frost dourado para no meio do passo e nao se mexe em tres dos quatro golpes
		CharacterVisual ouro = Antigo(_bancada, ArmaduraDaFoto);
		try
		{
			ouro.CorpoDaForma(Jandirus.Core.Forms.Catalogo.Def("frost7"));
			AnimatedSprite2D? forma = ouro.CamadasDeTeste().FirstOrDefault(c => c.Nome == "corpodaforma").Sprite;
			int total = QuatroLados.Length * (Golpes.Length + 1);
			(int Certas, List<string> Erradas) Contar()
			{
				int certas = 0;
				var erradas = new List<string>();
				foreach (Facing lado in QuatroLados)
					for (int g = 0; g <= Parado; g++)
					{
						string pose = $"{(g == Parado ? "default" : Golpes[g])}_{MoveRules.FacingSuffix(lado)}";
						ouro.SetMotion(lado, false);
						if (g == Parado) ouro.SetPose(Protocol.Pose.Normal);
						else Golpear(ouro, g);
						string naForma = forma?.Animation.ToString() ?? "(sem a forma)", naPeca = Roupa(ouro)?.Animation.ToString() ?? "(sem camada)";
						if (naForma == pose && naPeca == pose) certas++;
						else erradas.Add($"{pose}: forma '{naForma}', armadura '{naPeca}'");
					}
				return (certas, erradas);
			}
			var (certas, paradas) = Contar();
			CharacterVisual.BaseEscondidaMandaDeTeste = true;
			var (comDefeito, _) = Contar();
			CharacterVisual.BaseEscondidaMandaDeTeste = false;
			Regua(forma?.SpriteFrames?.HasMeta("g480") == true && certas == total && comDefeito < total,
				  "(6e) O FROST DOURADO (folha nova sobre base antiga) TEM O PARADO, OS QUATRO GOLPES E O TIRO, com a armadura na mesma pose",
				  $"medido {certas} de {total} poses certas; com a base escondida mandando, {comDefeito}; erradas: {string.Join("; ", paradas.Take(6))}");
		}
		finally { CharacterVisual.BaseEscondidaMandaDeTeste = false; ouro.QueueFree(); }
	}

	// =====================================================================
	// (4) A LISTA DO CorposDeFrente BATE COM O PIXEL
	// =====================================================================
	/// <summary>Toda folha que pode virar corpo: os corpos das racas, os ramos proprios do `CorpoSprite`, os bichos e os corpos de forma.</summary>
	private IEnumerable<string> FolhasDeCorpo()
	{
		foreach (BodyOptions b in _cat.Corpos.Values)
			foreach (string p in b.Masculino.Concat(b.Feminino)) yield return p;
		foreach (string p in VisualCatalog.FolhasDeRamoProprio()) yield return p;
		for (int i = 0; i < Jandirus.Core.Npc.Animais.Folhas.Length; i++) yield return Jandirus.Core.Npc.Animais.CaminhoDaFolha(i);
		foreach (string p in CorposDeForma.Todas) yield return p;
		yield return Jandirus.Core.Races.BioAndroids.CorpoGoldenPerfect;
		yield return Jandirus.Core.Races.BioAndroids.CorpoMax;
		// e as da lista, mesmo que nenhum caminho acima as aponte mais: folha listada que soca de lado tambem reprova
		foreach (string p in _cat.SocoDeFrente.Concat(_cat.TiroDeFrente)) yield return p;
	}

	private void AListaBateComOPixel()
	{
		var folhas = FolhasDeCorpo().Distinct().OrderBy(p => p, StringComparer.Ordinal).ToList();
		foreach ((string fam, IReadOnlySet<string> lista, string rotulo) in new[]
				 { ("attack", _cat.SocoDeFrente, "(4a) A LISTA DO SOCO"), ("blast", _cat.TiroDeFrente, "(4b) A LISTA DO TIRO") })
		{
			int medidas = 0, deFrente = 0;
			var foraDaLista = new List<string>();
			var naListaDeLado = new List<string>();
			foreach (string p in folhas)
			{
				// (2026-12-23, o pedido 481) a folha que o jogo VESTE: a nova quando ha uma (a pelagem e os musculosos tambem), senao a antiga
				SpriteFrames? f = Geracoes480.Obter(p, false) ?? FolhasPresas.Carregar(p);
				if (f == null)
				{
					if (lista.Contains(p)) naListaDeLado.Add($"{Curto(p)} (nao carrega)");
					continue;
				}
				(double? sL, double? lL) = Medida(f, fam, "east");
				(double? sO, double? lO) = Medida(f, fam, "west");
				bool frente = sL != null && sO != null && sL > lL && sO > lO;
				if (sL != null || sO != null) medidas++;
				if (frente) deFrente++;
				if (frente && !lista.Contains(p)) foraDaLista.Add($"{Curto(p)} ({sL:0.00}/{lL:0.00})");
				if (!frente && lista.Contains(p)) naListaDeLado.Add($"{Curto(p)} ({sL:0.00}/{lL:0.00})");
			}
			Regua(foraDaLista.Count == 0 && naListaDeLado.Count == 0 && deFrente == lista.Count && medidas > 0,
				  $"{rotulo} (`CorposDeFrente`) BATE COM O PIXEL DE TODA FOLHA QUE VIRA CORPO",
				  $"medido {deFrente} de frente em {medidas} folhas com a pose de lado ({folhas.Count} folhas), {lista.Count} na lista; "
				  + $"de frente e fora da lista: {string.Join(", ", foraDaLista.Take(6))}; na lista e de lado: {string.Join(", ", naListaDeLado.Take(6))}");
			if (naListaDeLado.Count > 6) Nota($"na lista e de lado, as {naListaDeLado.Count}: {string.Join(", ", naListaDeLado)}");
		}
	}

	/// <summary>
	/// A POSE DE LADO DESTA FOLHA E DE FRENTE? -- a mesma conta do `pedido/286/mede_socos_286.py`: a pose que a escada do
	/// `CharacterVisual.Escolher` da ao CORPO (so os degraus do soco/tiro; a pose sem lado nao conta), e o melhor IoU da metade de baixo
	/// do quadro 0 com o parado de frente (S) e com o parado de lado (L), deslizando a pose ate 3 px por 32. Nulos = a pose nao conta.
	/// </summary>
	private static (double? S, double? L) Medida(SpriteFrames f, string fam, string dir)
	{
		string? pose = f.HasAnimation($"{fam}_{dir}") ? $"{fam}_{dir}"
			: fam == "blast" && f.HasAnimation($"attack_{dir}") ? $"attack_{dir}"
			: f.HasAnimation(fam) ? null                                       // a crua e desenhada pro sul: a regra nao se aplica
			: f.HasAnimation($"{fam}_mov_{dir}") ? $"{fam}_mov_{dir}"
			: null;
		string? frente = f.HasAnimation("default_south") ? "default_south" : f.HasAnimation("walk_south") ? "walk_south" : null;
		string? deLado = f.HasAnimation($"default_{dir}") ? $"default_{dir}" : f.HasAnimation($"walk_{dir}") ? $"walk_{dir}" : null;
		if (pose == null || frente == null || deLado == null) return (null, null);
		bool[]? P = Mascara(f, pose, 0, out int w, out int h);
		bool[]? S = Mascara(f, frente, 0, out int ws, out int hs);
		bool[]? L = Mascara(f, deLado, 0, out int wl, out int hl);
		if (P == null || S == null || L == null || ws != w || wl != w || hs != h || hl != h) return (null, null);
		int y0 = -1, y1 = -1;
		for (int y = 0; y < h; y++)
			for (int x = 0; x < w; x++)
				if (S[y * w + x]) { if (y0 < 0) y0 = y; y1 = y; break; }
		if (y0 < 0) return (null, null);
		int meio = y0 + (y1 - y0 + 1) / 2;
		int k = Math.Max(1, (int)Math.Round(DeslizePor32 * w / 32.0));
		double Melhor(bool[] b)
		{
			double melhor = 0;
			for (int dx = -k; dx <= k; dx++)
			{
				int inter = 0, uniao = 0;
				for (int y = meio; y <= y1; y++)
					for (int x = 0; x < w; x++)
					{
						int xo = x - dx;   // a pose deslizada dx px pra direita: o pixel (x) vem de (x - dx)
						bool p = xo >= 0 && xo < w && P[y * w + xo];
						bool q = b[y * w + x];
						if (p && q) inter++;
						if (p || q) uniao++;
					}
				double iou = uniao == 0 ? 0 : (double)inter / uniao;
				if (iou > melhor) melhor = iou;
			}
			return melhor;
		}
		return (Melhor(S), Melhor(L));
	}

	/// <summary>A mascara de alfa (alfa maior que zero) de um quadro da folha. Nula quando o quadro nao existe ou nao le.</summary>
	private static bool[]? Mascara(SpriteFrames f, string anim, int quadro, out int w, out int h)
	{
		w = h = 0;
		if (!f.HasAnimation(anim) || f.GetFrameCount(anim) <= quadro) return null;
		if (f.GetFrameTexture(anim, quadro)?.GetImage() is not { } img || img.IsEmpty()) return null;
		var c = (Image)img.Duplicate();
		if (c.IsCompressed()) c.Decompress();
		c.Convert(Image.Format.Rgba8);
		w = c.GetWidth();
		h = c.GetHeight();
		var m = new bool[w * h];
		for (int y = 0; y < h; y++)
			for (int x = 0; x < w; x++)
				m[y * w + x] = c.GetPixel(x, y).A > 0;
		return m;
	}

	// =====================================================================
	// (5) AS FOTOS PRO DONO
	// =====================================================================
	private const int Lado = 160;
	private const float Zoom = 4f;
	private const int Amplia = 2;
	private static readonly Vector2 Centro = new(400, 300);

	private async Task AsFotos()
	{
		if (DisplayServer.GetName() == "headless")
		{
			Regua(false, "(5) AS FOTOS PRO DONO", "headless nao desenha: rode com janela");
			return;
		}
		var tela = new SubViewport { Name = "PalcoDoSoco", World2D = new World2D() };
		AddChild(tela);
		// as propriedades DEPOIS de entrar na arvore, e o filtro do jogo (nearest) -- a licao do `RoboDaCorDoRastro`
		tela.Size = new Vector2I(Lado, Lado);
		tela.CanvasItemDefaultTextureFilter = Viewport.DefaultCanvasItemTextureFilter.Nearest;
		tela.TransparentBg = false;
		tela.Disable3D = true;
		tela.RenderTargetClearMode = SubViewport.ClearMode.Always;
		tela.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
		var palco = new Node2D { Name = "Palco" };
		tela.AddChild(palco);
		palco.AddChild(new ColorRect
		{
			Name = "Fundo", Color = new Color(0.45f, 0.55f, 0.35f), Position = Centro - new Vector2(200, 200), Size = new Vector2(400, 400), ZIndex = -100,
		});
		tela.AddChild(new Camera2D { Name = "Camera", Position = Centro, Zoom = new Vector2(Zoom, Zoom) });

		string pasta = ProjectSettings.GlobalizePath(PastaDasFotos);
		DirAccess.MakeDirRecursiveAbsolute(pasta);
		int gravadas = 0;

		// 01-04: a RedArmor no soco e no tiro de lado, ANTES (o botao) | DEPOIS. (2026-12-23, o pedido 481) No corpo antigo; o Saiyajin da foto veste a
		// folha nova e esta na prancha 06
		int n = 0;
		foreach ((string fam, Facing lado) in PosesDeLado)
		{
			n++;
			var corpo = new Node2D { Name = "Corpo", Position = Centro };
			palco.AddChild(corpo);
			CharacterVisual vis = Antigo(corpo, ArmaduraDaFoto);
			NaPose(vis, fam, lado);
			Image depois = await Foto(tela);
			CharacterVisual.SocoEmprestaDePerfilDeTeste = true;
			Image antes;
			try { vis.RestartState(fam); antes = await Foto(tela); }
			finally { CharacterVisual.SocoEmprestaDePerfilDeTeste = false; }
			string nome = $"{n:00}_{(fam == "attack" ? "soco" : "tiro")}_{(lado == Facing.East ? "leste" : "oeste")}_RedArmor_antes_e_depois.png";
			if (Gravar(Lado2(antes, depois), pasta, nome)) gravadas++;
			corpo.QueueFree();
			await Quadros(2);
		}

		// 05: a prancha da familia -- cada peca sem soco nem tiro, no soco pro leste: ANTES | DEPOIS, quatro pares por linha
		var familia = _cat.Roupas.Concat(_cat.Armaduras).Where(p => FolhasPresas.Carregar(p) is { } f && SemSocoNemTiro(f)).ToList();
		const int PorLinha = 4;
		int linhas = (familia.Count + PorLinha - 1) / PorLinha;
		Image prancha = Image.CreateEmpty(PorLinha * (2 * Lado + 8), Math.Max(1, linhas) * (Lado + 8), false, Image.Format.Rgba8);
		prancha.Fill(new Color(0.12f, 0.12f, 0.12f));
		for (int i = 0; i < familia.Count; i++)
		{
			var corpo = new Node2D { Name = "Corpo", Position = Centro };
			palco.AddChild(corpo);
			CharacterVisual vis = Antigo(corpo, familia[i]);
			NaPose(vis, "attack", Facing.East);
			Image depois = await Foto(tela);
			CharacterVisual.SocoEmprestaDePerfilDeTeste = true;
			Image antes;
			try { vis.RestartState("attack"); antes = await Foto(tela); }
			finally { CharacterVisual.SocoEmprestaDePerfilDeTeste = false; }
			var em = new Vector2I(i % PorLinha * (2 * Lado + 8), i / PorLinha * (Lado + 8));
			prancha.BlitRect(antes, new Rect2I(0, 0, Lado, Lado), em);
			prancha.BlitRect(depois, new Rect2I(0, 0, Lado, Lado), em + new Vector2I(Lado, 0));
			Nota($"prancha 05, linha {i / PorLinha + 1} par {i % PorLinha + 1}: {Curto(familia[i])} (antes | depois)");
			corpo.QueueFree();
			await Quadros(1);
		}
		prancha.Resize(prancha.GetWidth() * Amplia, prancha.GetHeight() * Amplia, Image.Interpolation.Nearest);
		if (Gravar(prancha, pasta, "05_prancha_familia_sem_soco_soco_leste_antes_e_depois.png")) gravadas++;

		// 06: (2026-12-23, o pedido 481) o corpo novo com a RedArmor e com um gi: uma linha por direcao; parado, os quatro golpes e o tiro nas colunas
		if (Gravar(await PranchaDoCorpoNovo(tela, palco), pasta, "06_prancha_corpo_novo_quatro_golpes_e_tiro.png")) gravadas++;

		Regua(gravadas == 6, "(5) AS FOTOS PRO DONO", $"medido {gravadas} de 6 gravadas em {pasta}");
	}

	private async Task<Image> PranchaDoCorpoNovo(SubViewport tela, Node2D palco)
	{
		string[] pecas = [ArmaduraDaFoto, "res://Assets/Sprites/Clothes/Clothes_KaioSuit.tres"];
		Image prancha = Image.CreateEmpty((Golpes.Length + 1) * Lado, pecas.Length * QuatroLados.Length * Lado, false, Image.Format.Rgba8);
		for (int p = 0; p < pecas.Length; p++)
		{
			var corpo = new Node2D { Name = "Corpo", Position = Centro };
			palco.AddChild(corpo);
			CharacterVisual vis = Boneco(corpo, "Saiyan", CorpoMoreno, "Goku", rabo: true, scouter: false, pecas[p]);
			for (int l = 0; l < QuatroLados.Length; l++)
				for (int coluna = 0; coluna <= Golpes.Length; coluna++)
				{
					vis.SetMotion(QuatroLados[l], false);
					if (coluna == 0) vis.SetPose(Protocol.Pose.Normal);
					else Golpear(vis, coluna - 1);
					// o golpe tem dois quadros, e o segundo e o do impacto
					for (int i = 0; coluna > 0 && coluna <= Tiro && i < 100 && vis.QuadroDeTeste481 == 0; i++) vis._Process(0.05);
					prancha.BlitRect(await Foto(tela), new Rect2I(0, 0, Lado, Lado), new Vector2I(coluna * Lado, (p * QuatroLados.Length + l) * Lado));
				}
			corpo.QueueFree();
			await Quadros(2);
		}
		return prancha;
	}

	private async Task Quadros(int n)
	{
		for (int i = 0; i < n; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
	}

	private async Task<Image> Foto(SubViewport tela)
	{
		await Quadros(3);
		Image img = tela.GetTexture().GetImage();
		img.Convert(Image.Format.Rgba8);
		return img;
	}

	/// <summary>ANTES | DEPOIS lado a lado, com uma faixa no meio, ampliado (o boneco de 32 px sai com 256).</summary>
	private static Image Lado2(Image antes, Image depois)
	{
		Image dupla = Image.CreateEmpty(2 * Lado + 8, Lado, false, Image.Format.Rgba8);
		dupla.Fill(new Color(0.12f, 0.12f, 0.12f));
		dupla.BlitRect(antes, new Rect2I(0, 0, Lado, Lado), Vector2I.Zero);
		dupla.BlitRect(depois, new Rect2I(0, 0, Lado, Lado), new Vector2I(Lado + 8, 0));
		dupla.Resize(dupla.GetWidth() * Amplia, dupla.GetHeight() * Amplia, Image.Interpolation.Nearest);
		return dupla;
	}

	private static bool Gravar(Image img, string pasta, string nome)
	{
		string caminho = pasta.PathJoin(nome);
		bool ok = img.SavePng(caminho) == Error.Ok;
		Nota(ok ? $"foto: {caminho}" : $"a foto `{caminho}` NAO gravou");
		return ok;
	}
}
