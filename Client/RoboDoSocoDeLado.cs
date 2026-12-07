using System.Threading.Tasks;
using Godot;
using Jandirus.Core.Appearance;
using Jandirus.Core.World;
using Jandirus.Net;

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
/// </summary>
public partial class RoboDoSocoDeLado : Node
{
	private const string Tag = "[dsoco]";

	/// <summary>O corpo do Saiyajin da foto: `NewTanMale` (o `Corpo = 1` do Saiyajin no `visual.json`), que soca e atira de frente.</summary>
	private const int CorpoMoreno = 1;
	private const string FolhaDoCorpoMoreno = "res://Assets/Sprites/Character Icons/NewTanMale.tres";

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
	/// O TRONCO do `NewTanMale` no quadro 0 do `attack_east`/`attack_west`: as linhas 18 a 24 (85 px opacos dos dois lados) -- abaixo do
	/// braco do soco e acima do calcao. Medido fora do jogo (2026-12-05) nas 19 pecas de <see cref="PecasDeTronco"/>: HOJE a cobertura vai
	/// de 0,16 (`Armor_Elite`) a 0,58 (os trajes); com o parado de frente, de 0,52 (`Armor_Elite`) a 0,89 (os trajes). A `RedArmor` da
	/// foto: 0,26 -> 0,79.
	/// </summary>
	private const int TroncoDe = 18, TroncoAte = 24;

	/// <summary>A cobertura minima do tronco com o conserto: abaixo do menor medido (0,52) e acima de toda armadura Saiyajin de hoje (ate 0,44).</summary>
	private const double PisoDoTronco = 0.50;

	/// <summary>O ganho minimo de cobertura sobre a escada de antes, peca a peca: o menor medido foi 0,31 (os trajes, 0,58 -> 0,89).</summary>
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
			Regua(_cat.SocoDeFrente.Contains(FolhaDoCorpoMoreno) && _cat.TiroDeFrente.Contains(FolhaDoCorpoMoreno) && _cat.SocoDeFrente.Count >= 50,
				  "(montagem) a lista `CorposDeFrente` tem o corpo da foto no soco e no tiro",
				  $"soco {_cat.SocoDeFrente.Count} folhas, tiro {_cat.TiroDeFrente.Count}; "
				  + $"NewTanMale soco {_cat.SocoDeFrente.Contains(FolhaDoCorpoMoreno)} tiro {_cat.TiroDeFrente.Contains(FolhaDoCorpoMoreno)}");

			OsNomes();
			ACoberturaDoTronco();
			AsGuardas();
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
		var vis = new CharacterVisual { Name = "Boneco" };
		pai.AddChild(vis);
		vis.SetProcess(false);
		vis.Vestir(_cat, new Appearance { Cabelo = cabelo, Corpo = corpo, ScouterNoRosto = scouter, Roupa = [.. pecas.Select(p => new PecaDeRoupa(p))] },
				   raca, "Male");
		if (rabo) vis.MostrarRabo(true);
		return vis;
	}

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
			CharacterVisual vis = Boneco(_bancada, "Saiyan", CorpoMoreno, "Goku", rabo: true, scouter: false, peca);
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
			CharacterVisual vis = Boneco(_bancada, "Saiyan", CorpoMoreno, "Bald", rabo: false, scouter: false, peca);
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
		// (3a) o corpo que soca de perfil: o Yardrat (nenhuma das duas listas)
		const string FolhaDoYardrat = "res://Assets/Sprites/Character Icons/Yardrat.tres";
		CharacterVisual yard = Boneco(_bancada, "Yardrat", 0, "Bald", rabo: false, scouter: false, ArmaduraDaFoto);
		try
		{
			var lidas = PosesDeLado.Select(p => (Hoje: NaPose(yard, p.Fam, p.Lado), Antes: NaPoseDeAntes(yard, p.Fam, p.Lado))).ToList();
			Regua(yard.FolhaDoCorpoDeTeste == FolhaDoYardrat && !_cat.SocoDeFrente.Contains(FolhaDoYardrat) && !_cat.TiroDeFrente.Contains(FolhaDoYardrat)
				  && lidas.All(l => l.Hoje == l.Antes && (l.Hoje.EndsWith("_east", StringComparison.Ordinal) || l.Hoje.EndsWith("_west", StringComparison.Ordinal))),
				  "(3a) NUM CORPO QUE SOCA DE PERFIL (Yardrat, fora da lista) A ARMADURA FICA NO PARADO DE LADO",
				  $"corpo {Curto(yard.FolhaDoCorpoDeTeste)}; medido {string.Join(", ", lidas.Select(l => l.Hoje))}");
		}
		finally { yard.QueueFree(); }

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

		// (3c) o corpo A VISTA decide: o `Majin` soca de frente; a Forma Pura (`MajinForm5`, por cima dele) soca de lado
		CharacterVisual majin = Boneco(_bancada, "Majin", 0, "Bald", rabo: false, scouter: false, ArmaduraDaFoto);
		try
		{
			string base0 = NaPose(majin, "attack", Facing.East);
			majin.CorpoDaForma(Jandirus.Core.Forms.CorpoDeForma.MajinPuro);
			string naForma = NaPose(majin, "attack", Facing.East);
			bool formaVestida = majin.AnimacaoDaFormaDeTeste.Length > 0;
			majin.CorpoDaForma(Jandirus.Core.Forms.CorpoDeForma.Nenhum);
			string deVolta = NaPose(majin, "attack", Facing.East);
			Regua(formaVestida && !_cat.SocoDeFrente.Contains(Jandirus.Core.Races.SagaDoMajin.FolhaDaFormaPura)
				  && base0 == "walk_south" && naForma == "walk_east" && deVolta == "walk_south",
				  "(3c) QUEM DECIDE E O CORPO A VISTA: no Majin a armadura vai de frente, na Forma Pura (soco de lado) fica de lado, e volta",
				  $"medido base '{base0}', forma '{naForma}' (forma vestida {formaVestida}), sem a forma '{deVolta}'");
		}
		finally { majin.QueueFree(); }

		// (3d) norte e sul nao mudam; (3e) cabelo sem soco (Raphtalia), rabo, olhos e o scouter nao mudam; (3f) as outras poses nao mudam
		CharacterVisual sai = Boneco(_bancada, "Saiyan", CorpoMoreno, "Raphtalia", rabo: true, scouter: true, ArmaduraDaFoto);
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

			var outrasCamadas = new List<string>();
			string lidas = "";
			foreach ((string fam, Facing lado) in PosesDeLado)
			{
				NaPose(sai, fam, lado);
				string hoje = ForaDaRoupa(sai);
				CharacterVisual.SocoEmprestaDePerfilDeTeste = true;
				string antes;
				try { sai.RestartState(fam); antes = ForaDaRoupa(sai); }
				finally { CharacterVisual.SocoEmprestaDePerfilDeTeste = false; sai.RestartState(fam); }
				if (hoje != antes) outrasCamadas.Add($"{fam}_{lado}: [{hoje}] x [{antes}]");
				lidas = hoje;
			}
			// as tres que nao tem soco nem tiro desenhados -- as que o filtro `_roupa` da regra protege -- tem que estar entre as lidas
			bool vestidas = lidas.Contains("Hair_Raphtalia:") && lidas.Contains("Tail:") && lidas.Contains("Scouter:");
			Regua(outrasCamadas.Count == 0 && vestidas,
				  "(3e) CORPO, CABELO SEM SOCO (Raphtalia), RABO, OLHOS E SCOUTER NAO MUDAM NO SOCO/TIRO DE LADO",
				  $"medido {outrasCamadas.Count} diferenca(s) em 4 poses (Raphtalia, rabo e scouter vestidos: {vestidas}); "
				  + $"{string.Join("; ", outrasCamadas.Take(3))} [{lidas}]");

			var poses = new List<string>();
			Protocol.Pose[] outras = [Protocol.Pose.Nocauteado, Protocol.Pose.Meditando, Protocol.Pose.Voando, Protocol.Pose.Treinando, Protocol.Pose.Normal];
			void AsOutrasPoses(CharacterVisual vis, string quem)
			{
				foreach (Protocol.Pose pose in outras)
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
			CharacterVisual casco = Boneco(_bancada, "Saiyan", CorpoMoreno, "Bald", rabo: false, scouter: false, CascoSemVoo);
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
		CharacterVisual giro = Boneco(_bancada, "Saiyan", CorpoMoreno, "Goku", rabo: true, scouter: false, ArmaduraDaFoto);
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
		}
		finally { giro.QueueFree(); }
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
				SpriteFrames? f = FolhasPresas.Carregar(p);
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

		// 01-04: o Saiyajin de cabelo e rabo com a RedArmor, ANTES (o botao) | DEPOIS
		int n = 0;
		foreach ((string fam, Facing lado) in PosesDeLado)
		{
			n++;
			var corpo = new Node2D { Name = "Corpo", Position = Centro };
			palco.AddChild(corpo);
			var vis = new CharacterVisual { Name = "Visual" };
			corpo.AddChild(vis);
			vis.SetProcess(false);
			vis.Vestir(_cat, new Appearance { Cabelo = "Goku", Corpo = CorpoMoreno, Roupa = [new PecaDeRoupa(ArmaduraDaFoto)] }, "Saiyan", "Male");
			vis.MostrarRabo(true);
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
			var vis = new CharacterVisual { Name = "Visual" };
			corpo.AddChild(vis);
			vis.SetProcess(false);
			vis.Vestir(_cat, new Appearance { Cabelo = "Goku", Corpo = CorpoMoreno, Roupa = [new PecaDeRoupa(familia[i])] }, "Saiyan", "Male");
			vis.MostrarRabo(true);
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

		Regua(gravadas == 5, "(5) AS FOTOS PRO DONO", $"medido {gravadas} de 5 gravadas em {pasta}");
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
