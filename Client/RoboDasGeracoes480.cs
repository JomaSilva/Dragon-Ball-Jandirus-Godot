#if DEBUG
using System.Threading.Tasks;
using Godot;
using Jandirus.Core.Appearance;
using Jandirus.Core.World;
using Demonio480 = Jandirus.Core.Races.EvolucaoDemonio;
using Saga480 = Jandirus.Core.Races.SagaDoMajin;
using Chefe480 = Jandirus.Core.Npc.SagaDoBuu;

namespace Jandirus.Client;

// (2026-12-21, o pedido 480) Retratos de corpo inteiro e coreografia da copia de demonstracao, sem conta e sem rede.
// O CharacterVisual escolhe a pose em todas as camadas. A bancada fixa somente a fase, para a captura independer da GPU.
public partial class RoboDasGeracoes480 : Node
{
	private const string Prefixo = "user://geracoes480-";
	private const string Buff = CorposDeForma.MusculosoClaro;
	private const string Regata = "Clothes_TankTopandPants";
	private const string Escola = "Clothes_TurtleSuit";
	private const string Armadura = "Clothes_SaiyanSuit";
	private const string Faixa = "Clothes_GohanGi";
	private const string Claro = "edf6ff", Ouro = "ffd087", Azul = "90d8ff";
	private const int Total = 160;
	private VisualCatalog _cat = null!;
	private int _buff;
	private int _ok;
	private readonly HashSet<string> _falhas = [];
	private readonly HashSet<string> _checadas = [];
	private readonly HashSet<string> _aprovados = [];

	private sealed record Modelo(string Nome, string Corte, string Roupa, string Raca = "Human", bool Mulher = false,
		bool Jovem = false, bool Forte = false, bool Cauda = false, int Corpo = 0, int Tom = 0);
	private sealed record Cartao(Modelo Figura, string Titulo, string Estado = "default", int Fase = 0,
		Facing Esquerda = Facing.South, Facing Direita = Facing.East);
	private sealed record Trecho(string Id, string Nome, int Quadros, int Ciclos = 1);
	private static readonly Modelo Homem = new("Masculino", "Shallot", Regata);
	private static readonly Modelo Mulher = new("Feminino", "Bulma Long", Regata, Mulher: true);
	private static readonly Modelo Forte = new("Buff", "Shallot", Regata, Forte: true);
	private static readonly Modelo Guerreiro = new("Saiyajin", "Cumber", Armadura, "Saiyan", Cauda: true);
	private static readonly Modelo Jovem = new("Meio-saiyajin", "Gotenks", Escola, "Halfbreed", Jovem: true, Cauda: true);
	private static readonly Modelo Verde = new("Namekuseijin", "Bald", Faixa, "Namekian");

	private void Provar(bool ok, string texto)
	{
		if (ok)
		{
			if (!_falhas.Contains(texto) && _aprovados.Add(texto)) _ok++;
			if (texto.StartsWith("REVISAO481", StringComparison.Ordinal)) GD.Print("[geracoes480] ok " + texto);
			return;
		}
		if (_aprovados.Remove(texto)) _ok--;
		if (_falhas.Add(texto) && _falhas.Count <= 200) GD.Print("[geracoes480] FALHA " + texto);
	}

	public override async void _Ready()
	{
		try
		{
			if (DisplayServer.GetName() == "headless") throw new InvalidOperationException("Use a bancada com janela.");
			_cat = VisualCatalog.Parse(Godot.FileAccess.GetFileAsString("res://Assets/Data/visual.json"));
			// O catalogo e privado da foto. Nao mexer nas opcoes de criacao do jogador.
			var homens = _cat.CorposDe("Human").Masculino;
			if (!homens.Contains(Buff)) homens.Add(Buff);
			_buff = homens.IndexOf(Buff);
			await Poses481();
			bool soPoses = OS.GetCmdlineArgs().Contains("--so-poses481");
			if (!soPoses)
			{
				await Fotos();
				await Mistura480();
				await Evolucoes480();
				await RevisarCintura480();
			}
			if (!soPoses && !OS.GetCmdlineArgs().Contains("--so-fotos480"))
			{
				await Filme(false);
				await Filme(true);
				await Filme(false, 1);
				await Filme(false, 2);
				for (int i = 3; i <= 9; i++) await Filme(false, i);
			}
			GD.Print($"[geracoes480] {_checadas.Count} combinacoes de pose e camada, {_falhas.Count} falhas distintas.");
		}
		catch (Exception erro)
		{
			Provar(false, erro.ToString());
		}
		GD.Print($"[geracoes480] ===== {_ok} OK, {_falhas.Count} FALHA(S) =====");
		GetTree().Quit(_falhas.Count == 0 ? 0 : 1);
	}

	private SubViewport Tela(int altura = 720)
	{
		var tela = new SubViewport
		{
			Size = new Vector2I(1280, altura), World2D = new World2D(), Disable3D = true,
			CanvasItemDefaultTextureFilter = Viewport.DefaultCanvasItemTextureFilter.Nearest,
			RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
			RenderTargetClearMode = SubViewport.ClearMode.Always,
		};
		AddChild(tela);
		Caixa(tela, 0, 0, 1280, altura, "0c1929");
		Caixa(tela, 0, 0, 1280, 5, "ffb85a");
		return tela;
	}

	private static ColorRect Caixa(Node pai, int x, int y, int w, int h, string cor, int z = -100)
	{
		var fundo = new ColorRect { Position = new Vector2(x, y), Size = new Vector2(w, h), Color = new Color(cor), ZIndex = z };
		pai.AddChild(fundo);
		return fundo;
	}

	private static Label Texto(Node pai, int x, int y, int w, string texto, int tam, string tinta, bool esquerda = false)
	{
		var l = new Label
		{
			Position = new Vector2(x, y), Size = new Vector2(w, 36), Text = texto, AutoTranslateMode = AutoTranslateModeEnum.Disabled,
			HorizontalAlignment = esquerda ? HorizontalAlignment.Left : HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center, ZIndex = 30
		};
		l.AddThemeFontSizeOverride("font_size", tam);
		l.AddThemeColorOverride("font_color", new Color(tinta));
		pai.AddChild(l);
		return l;
	}

	private static void Topo(Node pai, string titulo, string sub, string indice)
	{
		Texto(pai, 34, 19, 1002, titulo, 30, Claro, true);
		Texto(pai, 35, 56, 1140, sub, 17, "afc6dd", true);
		Texto(pai, 1050, 21, 205, indice, 18, Ouro);
	}

	private CharacterVisual Vestir(SubViewport pai, Modelo m, int x, int y, int escala)
	{
		var v = new CharacterVisual { Position = new Vector2(x, y), Scale = Vector2.One * escala, ProcessMode = ProcessModeEnum.Disabled };
		pai.AddChild(v);
		var ap = new Appearance { Corpo = m.Forte ? _buff : m.Corpo, Cabelo = m.Corte, Jovem480 = m.Jovem, Tom = m.Tom };
		if (m.Roupa.Length > 0) ap.Roupa.Add(new PecaDeRoupa("res://Assets/Sprites/Clothes/" + m.Roupa + ".tres"));
		v.Vestir(_cat, ap, m.Raca, m.Mulher ? "Female" : "Male");
		if (m.Cauda) v.MostrarRabo(true);
		var camadas = v.CamadasDeTeste();
		Provar(camadas.Any(c => c.Nome == "corpo" && c.Sprite.Visible), "Corpo " + m);
		Provar(camadas.Any(c => c.Nome == "roupa0" && c.Sprite.Visible) == (m.Roupa.Length > 0), "Roupa " + m);
		if (m.Cauda) Provar(camadas.Any(c => c.Nome == "rabo" && c.Sprite.Visible), "Cauda " + m);
		if (m.Corte != "Bald")
		{
			string? esperado = _cat.SpriteDoCabelo(m.Corte);
			Provar(v.TemCabeloVisivelDeTeste && v.CabeloDeTeste == esperado, $"Corte {m.Corte} jovem={m.Jovem} em {m.Raca}");
		}
		return v;
	}

	// (2026-12-22, o pedido 481) O id de uma peca nova e o caminho do PNG dela.
	private static string Traje(bool jovem, string nome, bool bulk = false) => (jovem ? "Roupas/Jovem" : "Roupas/Adulto") + (bulk ? " musculoso/" : "/") + nome;

	private static bool RaboOriginal480(CharacterVisual v) =>
		v.CamadasDeTeste().Single(c => c.Nome == "rabo").Sprite.SpriteFrames == FolhasPresas.Original(CharacterVisual.SpriteDoRabo);

	// Células conferidas na folha, inclusive as três fases por direção de Held.
	private static int CelulaDoSaiyajin(int i, bool jovem) => jovem ? i : i switch
	{
		20 => 21, 21 => 20, 22 => 23, 23 => 22,
		149 => 150, 150 => 149, 151 => 152, 152 => 151,
		>= 165 and <= 167 or >= 171 and <= 173 => i+3,
		>= 168 and <= 170 or >= 174 and <= 176 => i-3,
		_ => i
	};

	private void Pose(CharacterVisual v, Facing dir, string estado, int fase, double passoEfeitos = 0)
	{
		v.SetMotion(dir, estado == "walk");
		v.SetState(estado == "walk" ? "default" : estado);
		var camadas = v.CamadasDeTeste();
		var formaAtiva = camadas.FirstOrDefault(c => c.Nome == "corpodaforma").Sprite;
		bool bulk = formaAtiva?.SpriteFrames?.GetMeta("g480", "").AsString().Contains("Musculo", StringComparison.Ordinal) == true;
		var corpo = bulk ? formaAtiva! : camadas.First(c => c.Nome == "corpo").Sprite;
		string pedido = estado is "meditate" or "enrage" ? estado : estado + "_" + MoveRules.FacingSuffix(dir);
		string atual = corpo.Animation.ToString();
		int n = corpo.SpriteFrames.GetFrameCount(corpo.Animation);
		if (estado is ("kb" or "dodge" or "held") && v.BaseDoPainel.Saiyajin && !v.Jovem480)
		{
			int alvo = CelulaDoSaiyajin((int)Geracoes480.Poses[pedido][fase][0],false);
			var textura = corpo.SpriteFrames.GetFrameTexture(corpo.Animation,fase) as AtlasTexture;
			Provar(atual.StartsWith(estado+"_") && n==Geracoes480.Poses[pedido].Length && v.FacingDesenhadoDeTeste==dir &&
				textura?.Region == new Rect2(alvo%16*32,alvo/16*32,32,32), $"Sentido de {pedido} quadro {fase}, recebido {atual}");
		}
		else Provar(atual == pedido && n > 0, $"Corpo {pedido} recebido {atual}");
		int quadro = Math.Clamp(fase, 0, Math.Max(0, n - 1));
		// Antes da foto, afastar cada camada um quadro e deixar o compasso real traze-la de volta.
		// O teste falha se a roupa, a cauda ou o cabelo congelar, mesmo na segunda foto da mesma pose.
		foreach (var (nome, s) in camadas)
			if (nome is not ("olho" or "rabo") && s.Visible && s.SpriteFrames?.GetFrameCount(s.Animation) == n && n > 1)
				s.Frame = (quadro + 1) % n;
		v.QuadroDoCorpoPresoDeTeste = quadro;
		v._Process(passoEfeitos);
		v.QuadroDoCorpoPresoDeTeste = null;
		foreach (var (nome, s) in camadas)
		{
			string recurso = s.GetMeta("src", "").AsString();
			string id = $"{recurso}|{(v.Jovem480 ? "J" : "A")}|{nome}|{pedido}";
			if (nome == "rabo")
			{
				Provar(s.Visible && RaboOriginal480(v) && !s.SpriteFrames.HasMeta("g480"), "Tail.tres " + id);
				Provar(Geracoes480.EncaixeDaCauda(corpo, s, v.Jovem480, out var pos) && s.Offset == pos,
					$"Cintura {id} quadro {quadro} cauda {s.Animation} {s.Frame}");
				if (v.FolhaDoCorpoDaFormaDeTeste == CorposDeForma.Ssj4)
					Provar(v.TintaDoRaboDeTeste is { } tom && tom.IsEqualApprox(new Vector3(.6f,0,0)), "Cauda unica do SSJ4 " + id);
				continue;
			}
			if (bulk && nome == "corpo")
				Provar(!s.Visible && s.SpriteFrames != null, "Bulk sem segunda silhueta " + id);
			else if (nome is "corpo" or "roupa0" or "cabelo" or "rabo" or "corpodaforma" or "roupa1")
				Provar(s.Visible && s.SpriteFrames != null, "Camada visivel " + id);
			if (!s.Visible || s.SpriteFrames == null) continue;
			var f = s.SpriteFrames;
			bool acompanha = f.HasAnimation(atual);
			int qtd = f.GetFrameCount(s.Animation);
			if (_checadas.Add(id))
			{
				// Olhos e adornos antigos podem ter so um quadro. Uma camada que tem a pose deve recebe-la.
				if (nome is "corpo" or "roupa0" or "corpodaforma" or "roupa1" || (nome == "cabelo" && Cabelos480.Novo(recurso)))
					Provar(acompanha, "Faltou a pose " + id);
				if (acompanha) Provar(s.Animation.ToString() == atual && qtd > 0, "Camada fora da pose " + id);
				if (acompanha && nome is ("cabelo" or "roupa0" or "corpodaforma" or "roupa1"))
					Provar(qtd == n, "Comprimento da pose " + id);
			}
			// A aura do Lendário continua correndo enquanto o quadro do corpo está preso.
			if (nome.StartsWith("colada", StringComparison.Ordinal))
			{
				double fim = 0;
				double vel = Math.Max(.01, f.GetAnimationSpeed(s.Animation));
				var tempos = new double[qtd];
				for (int q = 0; q < qtd; ++q)
					tempos[q] = fim += f.GetFrameDuration(s.Animation, q) / vel;
				double instante = fim > 0 ? v.TempoDosEfeitosDeTeste480 % fim : 0;
				Provar(qtd > 0 && s.Frame == Array.FindIndex(tempos,t=>t>instante)
					&& f.GetFrameTexture(s.Animation,s.Frame)!=null, "Relógio da aura " + id);
				continue;
			}
			if (!acompanha || qtd == 0) continue;
			if (nome != "olho")
				Provar(s.Frame == quadro, $"Compasso real {id} quadro {quadro}");
			// Fixar a captura mesmo se o teste acima acusar falha, para manter os arquivos reproduziveis.
			s.Frame = Math.Min(quadro, qtd - 1);
			if (nome != "olho")
				Provar(s.Frame == quadro && f.GetFrameTexture(s.Animation, s.Frame) != null, "Quadro da camada " + id);
		}
	}

	private async Task Salvar(SubViewport tela, string nome, bool foto, int altura = 720)
	{
		if (foto) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
		await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
		using var img = tela.GetTexture().GetImage();
		string alvo = Prefixo + nome + ".png";
		if (img == null || img.GetSize() != new Vector2I(1280, altura) || img.SavePng(alvo) != Error.Ok)
			throw new InvalidOperationException("Falha na captura " + alvo);
		if (foto) GD.Print("[geracoes480] FOTO " + alvo);
		Provar(true, alvo);
	}

	private async Task Painel(string codigo, string titulo, string sub, Cartao[] entrada)
	{
		var tela = Tela();
		try
		{
			Topo(tela, titulo, sub, "GENERATIONS    /    " + codigo[..2]);
			for (int i = 0; i < entrada.Length; i++)
			{
				var c = entrada[i];
				int x = 24 + 310 * (i % 4), y = 106 + 292 * (i / 4);
				Caixa(tela, x, y, 300, 278, i % 2 == 0 ? "516f88" : "455f79");
				Caixa(tela, x, y, 300, 40, "1a344c");
				Caixa(tela, x, y + 232, 300, 46, "1a344c");
				Caixa(tela, x + 25, y + 227, 250, 5, "314b63");
				Texto(tela, x, y + 2, 300, c.Titulo, 18, c.Figura.Jovem ? Ouro : Claro);
				Texto(tela, x, y + 237, 300, c.Figura.Nome + "  ·  " + (c.Figura.Jovem ? "Jovem" : "Adulto"), 16, Azul);
				for (int z = 0; z < 2; z++)
				{
					bool fim = c.Estado == "enrage";
					var v = Vestir(tela, c.Figura, x + (fim ? 70 : 78) + z * 144, y + 147, 5);
					if (fim && z == 1) v.PedirEnrage(true);
					Pose(v, z == 0 ? c.Esquerda : c.Direita, fim && z == 0 ? "powerupf" : c.Estado, c.Fase);
				}
			}
			await Salvar(tela, codigo, true);
		}
		finally { tela.Free(); }
	}

	// (2026-12-21, o pedido 480) A mesma peca precisa voltar ao atlas anterior ao trocar a base.
	private async Task Mistura480()
	{
		var tela = Tela();
		try
		{
			Topo(tela, "Dois moldes de roupa", "A mesma armadura acompanha a base. No segundo grupo, os quatro estágios do chefe.", "GENERATIONS    /    08");
			string[] formas = ["Changling - Form 1", "Changling - Form 2", "Changling - Form 3", "Changeling Form 4"];
			var troca = new CharacterVisual { Position = new Vector2(-500, -500), ProcessMode = ProcessModeEnum.Disabled };
			tela.AddChild(troca);
			void Prova(CharacterVisual v, string raca, int corpo, bool jovem, bool novo, string forma = "", bool chefe = false)
			{
				var ap = new Appearance { Corpo = corpo, Cabelo = "Bald", Jovem480 = jovem, Freeza480 = chefe };
				if (forma.Length != 0) ap.FormasDeFrost = [forma];
				if (!chefe) ap.Roupa.Add(new PecaDeRoupa("res://Assets/Sprites/Clothes/" + Armadura + ".tres"));
				v.Vestir(_cat, ap, raca, "Male");
				v.SetMotion(Facing.South, false);
				var pilha = v.CamadasDeTeste();
				var baseAtual = pilha.First(c => c.Nome == "corpo").Sprite.SpriteFrames;
				string caso = $"{raca} {corpo} {forma} chefe={chefe} jovem={jovem}";
				Provar(baseAtual != null && baseAtual.HasMeta("g480") == novo, "Molde de corpo " + caso);
				if (chefe) return;
				var roupa = pilha.First(c => c.Nome == "roupa0").Sprite.SpriteFrames;
				Provar(roupa != null && roupa.HasMeta("g480") == novo, "Molde de roupa " + caso);
				if (novo) Provar(roupa?.GetMeta("g480", "").AsString().StartsWith("Roupas/Jovem/") == (raca == "Majin" ? corpo == Chefe480.CorpoDoKidBoo
					: raca != "BioAndroid" && jovem), "Medida da roupa " + caso);
			}

			Prova(troca, "Human", 0, false, true);
			Prova(troca, "Demon", 3, true, false);
			Prova(troca, "Demon", 111, false, true);
			Prova(troca, "Majin", 101, false, false);
			foreach (int etapa in new[] { 102, 103, 104 }) Prova(troca, "Majin", etapa, false, true);
			Prova(troca, "Majin", 204, false, true);
			Prova(troca, "Majin", 1, true, true);
			Prova(troca, "BioAndroid", 0, true, false);
			foreach (int corpo in new[] { 1, 2, 3 })
				foreach (bool jovem in new[] { false, true })
					Prova(troca, "BioAndroid", corpo, jovem, true);
			foreach (string forma in Jandirus.Core.Races.FormasDeFrost.Catalogo)
				Prova(troca, "Frost Demon", 0, false, forma == "GoldIcer", forma);
				// (2026-12-22, o pedido 480) o dono: a dourada e a forma final do Generations pintada de loiro
			Prova(troca, "Human", 0, true, true);
			Prova(troca, "Human", 0, false, true);
			string[] rotulos = ["Humano adulto", "Humano jovem", "Frost do jogador", "Demônio jovem", "Primeira forma", "Segunda forma", "Terceira forma", "Forma final"];
			for (int i = 0; i < 8; i++)
			{
				int x = 24 + 310 * (i % 4), y = 106 + 292 * (i / 4);
				Caixa(tela, x, y, 300, 278, i % 2 == 0 ? "516f88" : "455f79");
				Caixa(tela, x, y, 300, 40, "1a344c");
				Caixa(tela, x, y + 232, 300, 46, "1a344c");
				Texto(tela, x, y + 2, 300, rotulos[i], 18, Claro);
				Texto(tela, x, y + 237, 300, i >= 4 ? "Freeza" : i == 2 ? "Molde original" : "Molde novo", 16, i == 2 ? Ouro : Azul);
				for (int d = 0; d < 2; d++)
				{
					var v = new CharacterVisual { Position = new Vector2(x + 78 + d * 144, y + 147), Scale = Vector2.One * 5, ProcessMode = ProcessModeEnum.Disabled };
					tela.AddChild(v);
					if (i == 3) Prova(v, "Demon", 1, true, true);
					else if (i < 2) Prova(v, "Human", 0, i == 1, true);
					else Prova(v, "Frost Demon", 0, false, i >= 4, formas[i == 2 ? 3 : i - 4], i >= 4);
					v.SetMotion(d == 0 ? Facing.South : Facing.East, false);
					v._Process(0);
				}
			}
			await Salvar(tela, "08-mistura", true);
		}
		finally { tela.Free(); }
	}


	// (2026-12-21, o pedido 480) Mesmo zoom e mesma linha dos pes nas duas idades. Os chefes so existem adultos.
	private async Task Humanoides480(bool jovem)
	{
		const int altura = 1024;
		const string exercito = "Armor/Armor 8";
		Modelo[] figuras =
		[
			Homem with { Nome = "Humano", Corte = "Future Gohan" },
			Mulher with { Nome = "Humana" },
			Guerreiro with { Corte = "Vegeta" },
			Jovem with { Corte = "Goku" },
			Verde, Verde with { Nome = "Namekuseijin albino", Tom = 3, Roupa = "ClothesNamekJacket" },
			new("Konatsu", "Bald", "Clothes Elder Kaio", "Alien"),
			new("Kai", "Izuna", Regata, "Kai", Mulher: true),
			new("Kanassa", "Bald", Regata, "Kanassa"),
			new("Yardrat", "Bald", Faixa, "Yardrat"),
			new("Makyo", "Bald", Escola, "Makyo"),
			new("Spirit Doll", "Bald", Armadura, "SpiritDoll"),
			new("Demônio", "Bald", Armadura, "Demon", Corpo: 1),
			new("Immecka", "Bald", exercito, "Alien", Corpo: 5),
			jovem ? new("Demônio Skully", "Bald", Faixa, "Demon") : new("Cui", "Bald", exercito, "Alien", Corpo: 217),
			jovem ? new("Humano · Corte Goten", "Goten", Escola, "Human", Corpo: 2) : new("Ginyu", "Bald", exercito, "Alien", Corpo: 218)
		];
		var tela = Tela(altura);
		try
		{
			Topo(tela, jovem ? "Humanoides   /   Jovens" : "Humanoides   /   Adultos",
				"Cada par mostra o mesmo corpo de frente e de perfil. Todos usam a mesma escala.",
				"GENERATIONS    /    " + (jovem ? "13" : "12"));
			for (int i = 0; i < figuras.Length; i++)
			{
				var m = figuras[i] with { Jovem = jovem };
				int x = 24 + 310 * (i % 4), y = 106 + 226 * (i / 4);
				Caixa(tela, x, y, 300, 216, i % 2 == 0 ? "516f88" : "455f79");
				Caixa(tela, x, y, 300, 36, "1a344c");
				Caixa(tela, x + 16, y + 196, 268, 5, "314b63");
				Texto(tela, x, y, 300, m.Nome, 18, jovem ? Ouro : Claro);
				for (int lado = 0; lado < 2; lado++)
				{
					var v = Vestir(tela, m, x + 75 + lado * 141, y + 116, 5);
					Pose(v, lado == 0 ? Facing.South : Facing.East, "default", 0);
					var baseAtual = v.CamadasDeTeste().First(c => c.Nome == "corpo").Sprite.SpriteFrames;
					string id = baseAtual.GetMeta("g480", "").AsString();
					Provar(id.StartsWith(jovem ? "J" : "A"), $"Idade de {m.Nome} {id}, jovem={jovem}");
					int n = m.Nome switch
					{
						"Humano" or "Saiyajin" or "Meio-saiyajin" => 41, "Humana" => 40, "Humano · Corte Goten" => 39,
						"Namekuseijin" => 37, "Namekuseijin albino" => 36, "Konatsu" => 5, "Kai" => 0, "Immecka" => 24,
						"Cui" => 121, "Ginyu" => 122, "Demônio Skully" => 15, "Demônio" => 16,
						"Spirit Doll" => 44, "Makyo" => 31, "Kanassa" => 26, "Yardrat" => 48, _ => -1
					};
					Provar(n >= 0 && id == (jovem ? "J" : "A") + n, $"Base de {m.Nome} {id}, esperado {n}");
				}
			}
			await Salvar(tela, jovem ? "13-humanoides-jovens" : "12-humanoides-adultos", true, altura);
		}
		finally { tela.Free(); }
	}

	// (2026-12-21, o pedido 480) Retratos das folhas que a ficha realmente escolhe, sem roupas ou tintas extras.
	private sealed record Forma480(string Nome, int Corpo, string Folha, bool Feminina = false, bool Pura = false, bool Nova = false);
	private async Task Galeria480(string arquivo, string titulo, string detalhe, string raca, Forma480[] formas)
	{
		int altura = 172 + formas.Length * 225;
		var tela = Tela(altura);
		try
		{
			Topo(tela, titulo, detalhe, "GENERATIONS    /    " + arquivo[..2]);
			string[] colunas = ["Frente", "Perfil direito", "Perfil esquerdo", "Costas", "Golpe"];
			Facing[] lados = [Facing.South, Facing.East, Facing.West, Facing.North, Facing.East];
			for (int c = 0; c < lados.Length; c++)
				Texto(tela, 260 + c * 200, 102, 196, colunas[c], 18, Claro);
			for (int r = 0; r < formas.Length; r++)
			{
				var f = formas[r];
				int y = 148 + r * 225;
				Caixa(tela, 24, y, 232, 214, "1a344c");
				Caixa(tela, 24, y, 4, 214, f.Nova ? Ouro : Azul);
				Texto(tela, 42, y + 58, 210, f.Nome, 20, Claro, true);
				Texto(tela, 42, y + 100, 210, f.Nova ? "Base Generations" : "Base original", 16, f.Nova ? Ouro : Azul, true);
				for (int c = 0; c < lados.Length; c++)
				{
					int x = 260 + c * 200;
					Caixa(tela, x, y, 196, 214, (r + c) % 2 == 0 ? "516f88" : "455f79");
					Caixa(tela, x + 14, y + 203, 168, 4, "314b63");
					var v = new CharacterVisual
					{
						Position = new Vector2(x + 98, y + 107), Scale = Vector2.One * 6, ProcessMode = ProcessModeEnum.Disabled
					};
					tela.AddChild(v);
					v.Vestir(_cat, new Appearance { Corpo = f.Corpo, Cabelo = "Bald" }, raca, f.Feminina ? "Female" : "Male");
					if (f.Pura) v.CorpoDaForma(Jandirus.Core.Forms.CorpoDeForma.MajinPuro);
					v.SetMotion(lados[c], false);
					v.SetState(c == 4 ? "attack" : "default");
					v._Process(0);
					var sprite = v.CamadasDeTeste().First(a => a.Nome == (f.Pura ? "corpodaforma" : "corpo")).Sprite;
					string folha = f.Pura ? v.FolhaDoCorpoDaFormaDeTeste : v.FolhaDoCorpoDeTeste;
					string id = $"{arquivo} {f.Nome} {colunas[c]}";
					Provar(folha == f.Folha && sprite.Visible && f.Pura != v.CorpoBaseVisivelDeTeste, $"Folha {id} {folha}");
					Provar(sprite.SpriteFrames.HasMeta("g480") == f.Nova, $"Molde {id}");
					var anim = sprite.Animation;
					int n = sprite.SpriteFrames.GetFrameCount(anim);
					Provar(n > 0 && sprite.SpriteFrames.GetFrameTexture(anim, 0) != null, $"Quadros {id} {anim}");
					sprite.Frame = c == 4 && n > 1 ? 1 : 0;
					GD.Print($"[geracoes480] VISTA {id} {anim} {sprite.Frame}/{n}");
				}
			}
			await Salvar(tela, arquivo, true, altura);
		}
		finally { tela.Free(); }
	}

	private async Task JanembaEMajins480()
	{
		Provar(CreationScreen.ConferirMajins480DeTeste(this), "Majins 2+2 na criacao, terceira opcao preservada no save");
		const string pasta = "res://Assets/Sprites/Character Icons/Majins/";
		await Galeria480("14-janemba", "Janemba   /   Evolve", "O mesmo demônio antes e depois da evolução, com as cores padrão.", "Demon",
		[
			new("Forma inicial", Demonio480.CorpoInicial, Demonio480.FolhaInicial),
			new("Janemba evoluído", Demonio480.PrimeiroCorpo, Demonio480.Corpos[0], Nova: true)
		]);
		await Galeria480("15-majins", "Majins   /   Criação", "Os quatro corpos mantêm a aparência adulta em qualquer idade. Cores originais, sem roupa extra.", "Majin",
		[
			new("Masculino 1", 0, pasta + "Majin.tres", Nova: true),
			new("Masculino 2", 1, pasta + "Majin1.tres", Nova: true),
			new("Feminino 1", 0, pasta + "Female Majin.tres", Feminina: true, Nova: true),
			new("Feminino 2", 1, pasta + "female majin base (small).tres", Feminina: true, Nova: true)
		]);
		await Galeria480("19-legado", "Majins   /   Personagens salvos", "A terceira opção masculina dos saves antigos continua disponível para quem já a usava.",
			"Majin",
		[
			new("Masculino 3", 2, "res://Assets/Sprites/DU/Mobs/Kid Buu.tres", Nova: true),
			new("Forma Pura", Saga480.CorpoDaForma(4), Saga480.FolhaDaFormaPura, Pura: true, Nova: true)
		]);
		await Galeria480("16-corrompido", "Majin corrompido   /   Evolução", "As quatro etapas do personagem e a Forma Pura.", "Majin",
		[
			new("Forma 1", Saga480.CorpoDaForma(1), Saga480.Corpos[0]),
			new("Forma 2", Saga480.CorpoDaForma(2), Saga480.Corpos[1], Nova: true),
			new("Forma 3", Saga480.CorpoDaForma(3), Saga480.Corpos[2], Nova: true),
			new("Forma 4", Saga480.CorpoDaForma(4), Saga480.Corpos[3], Nova: true),
			new("Forma Pura", Saga480.CorpoDaForma(4), Saga480.FolhaDaFormaPura, Pura: true, Nova: true)
		]);
		await Galeria480("17-buu", "Buu   /   Chefe da saga", "As três etapas do chefe. A última usa a mesma folha da Forma Pura do Majin corrompido.", "Majin",
		[
			new("Fat Buu", Chefe480.CorpoDoFatBoo, Saga480.Corpos[0]),
			new("Super Buu", Chefe480.CorpoDoSuperBoo, Saga480.Corpos[2], Nova: true),
			new("Kid Buu", Chefe480.CorpoDoKidBoo, Saga480.FolhaDaFormaPura, Nova: true)
		]);
	}

	private async Task TrajesEMetamorfoses480()
	{
		var sala = Tela();
		try
		{
			var v = new CharacterVisual { ProcessMode = ProcessModeEnum.Disabled };
			sala.AddChild(v);
			for (int i = 1; i <= 4; i++)
			{
				v.Vestir(_cat, new Appearance { Corpo = Saga480.CorpoDaForma(i), Cabelo = "Bald", CorPele = new Rgb(180, 100, 205) }, "Majin", "Male");
				var (folha, estado) = i == 4 ? Saga480.PassagemDaPura : Saga480.PassagemPara(i + 1)!.Value;
				Provar(v.TocarPassagem(folha, estado, 12) && v.PassagemDeTeste != null &&
					v.LarguraDaPassagemDeTeste == (i == 2 ? 64 : 32), "Passagem Majin " + estado + " largura " + v.LarguraDaPassagemDeTeste);
				v.EncerrarPassagem();
				var normal = FolhasPresas.Original(folha)!;
				var volta = PedacosDoMajin.FolhaDaReconstrucao(v.FolhaDoCorpo);
				Provar(volta?.HasAnimation(PedacosDoMajin.AnimDaReconstrucao) == true &&
					volta.ResourcePath == (normal.HasAnimation("regenerate") ? folha : PedacosDoMajin.FolhaDosPedacos), "Regeneracao Majin " + i);
			}
			for (int i = 0; i < 4; i++)
			{
				v.Vestir(_cat, new Appearance { Corpo = i % 2, Cabelo = "Bald" }, "Majin", i < 2 ? "Male" : "Female");
				var volta = PedacosDoMajin.FolhaDaReconstrucao(v.FolhaDoCorpo);
				Provar(volta?.HasAnimation("regenerate") == true && volta.ResourcePath == v.FolhaDoCorpoDeTeste, "Regeneracao criacao " + i);
			}
			foreach (bool idade in new[] { false, true })
			{
				foreach ((int corpo, bool mulher, int atlas) in new[]
				{
					(0, false, 131), (1, false, 132), (2, false, 51), (0, true, 133), (1, true, 134),
					(102, false, 135), (103, false, 136), (104, false, 137)
				})
				{
					var majin = new Appearance { Corpo = corpo, Jovem480 = idade, Cabelo = "Bald" };
					majin.Roupa.Add(new PecaDeRoupa("res://Assets/Sprites/Clothes/" + Regata + ".tres"));
					v.Vestir(_cat, majin, "Majin", mulher ? "Female" : "Male");
					string Id(string camada) => v.CamadasDeTeste().First(c => c.Nome == camada).Sprite.SpriteFrames.GetMeta("g480", "").AsString();
					string roupa = Traje(false, Regata + (mulher ? " feminina" : ""));
					Provar(!v.Jovem480 && Id("corpo") == "A" + atlas && Id("roupa0") == roupa, $"Majin adulto {atlas}, idade={idade}");
					if (corpo == 104)
					{
						v.CorpoDaForma(Jandirus.Core.Forms.CorpoDeForma.MajinPuro);
						Provar(Id("corpodaforma") == "A138" && Id("roupa0") == Traje(true, Regata), "Kid Buu na Forma Pura");
						Provar(v.BaseDoPainel.Folha == Saga480.FolhaDaFormaPura && Silhueta.DaFolha(v.BaseDoPainel.Folha, false).Numero == 116,
							$"Mira e ferimentos do Kid Buu, idade={idade}");
						v.CorpoDaForma(Jandirus.Core.Forms.CorpoDeForma.Nenhum);
						Provar(Id("corpo") == "A137" && Id("roupa0") == roupa, "Traje adulto na volta da Forma Pura");
						Provar(v.BaseDoPainel.Folha == Saga480.Corpos[3] && Silhueta.DaFolha(v.BaseDoPainel.Folha, false).Numero == 115,
							$"Volta da silhueta da quarta forma, idade={idade}");
					}
				}
			}
			for (int id = 111; id <= 113; id++)
			{
				v.Vestir(_cat, new Appearance { Corpo = id }, "Demon", "Male");
				Provar(v.FolhaDoCorpo?.GetMeta("g480", "").AsString() == "A130", "Janemba da ficha " + id);
			}
		}
		finally { sala.Free(); }
		var m1 = new Modelo("Masculino 1", "Bald", Escola, "Majin");
		var m2 = new Modelo("Masculino 2", "Bald", Armadura, "Majin", Corpo: 1);
		var f1 = new Modelo("Feminino 1", "Bald", Regata, "Majin", Mulher: true);
		var f2 = new Modelo("Feminino 2", "Bald", Faixa, "Majin", Mulher: true, Corpo: 1);
		await Painel("18-trajes-majin", "Majins   /   Roupas e defesa", "Acima, frente e perfil. Abaixo, os mesmos trajes durante o bloqueio.",
		[
			new(m1, "Escola Tartaruga"), new(m2, "Armadura"), new(f1, "Regata e calça"), new(f2, "Traje de treino"),
			new(m1, "Escola Tartaruga", "block"), new(m2, "Armadura", "block"),
			new(f1, "Regata e calça", "block"), new(f2, "Traje de treino", "block")
		]);
	}

	private async Task Fotos()
	{
		await JanembaEMajins480();
		await TrajesEMetamorfoses480();
		await Humanoides480(false);
		await Humanoides480(true);
		var cortes = new[] { "Goku", "Vegeta", "Raditz", "Future Gohan" };
		await Painel("07-catalogo", "Cortes do Generations   /   Nova base", "Frente e perfil nos dois tamanhos, no mesmo traje.",
			[.. Enumerable.Range(0, 8).Select(i => new Cartao(Homem with { Corte = cortes[i % 4], Jovem = i > 3, Roupa = Escola }, cortes[i % 4]))]);
		var normalF = Mulher with { Corte = "Mrs. Brief", Roupa = Escola };
		var vega = Homem with { Corte = "Vegeta", Roupa = Escola };
		var gohan = Homem with { Corte = "Future Gohan", Roupa = Escola };
		await Painel("10-cortes", "Vegeta e Future Gohan   /   Generations", "Os dois perfis e a linha da testa no corpo novo. Abaixo, as versões jovens.",
		[
			new(vega, "Vegeta", Direita: Facing.North), new(vega, "Vegeta", Esquerda: Facing.West),
			new(gohan, "Future Gohan", Direita: Facing.North), new(gohan, "Future Gohan", Esquerda: Facing.West),
			new(vega with { Jovem = true }, "Vegeta", Direita: Facing.North), new(vega with { Jovem = true }, "Vegeta", Esquerda: Facing.West),
			new(gohan with { Jovem = true }, "Future Gohan", Direita: Facing.North), new(gohan with { Jovem = true }, "Future Gohan", Esquerda: Facing.West)
		]);
		var kanassa = new Modelo("Kanassa", "Bald", Regata, "Kanassa");
		var yardrat = new Modelo("Yardrat", "Bald", Faixa, "Yardrat");
		var doll = new Modelo("Spirit Doll", "Bald", Armadura, "SpiritDoll");
		var kai = new Modelo("Kai", "Bald", Escola, "Kai");
		await Painel("11-bases", "Mais humanoides   /   Adulto e jovem", "Trajes sobre as bases raciais, sem cabelo, de frente e de perfil.",
		[
			new(kanassa, "Regata e calça"), new(yardrat, "Traje de treino"), new(doll, "Armadura"), new(kai, "Escola Tartaruga"),
			new(kanassa with { Jovem = true }, "Regata e calça"), new(yardrat with { Jovem = true }, "Traje de treino"),
			new(doll with { Jovem = true }, "Armadura"), new(kai with { Jovem = true }, "Escola Tartaruga")
		]);
		var medio = Jovem with { Jovem = false };
		var jovem = Guerreiro with { Jovem = true };
		var k = new Modelo("Kai", "Izuna", Regata, "Kai", Mulher: true);
		var m = new Modelo("Makyo", "Bald", Escola, "Makyo");
		var d = new Modelo("Demônio", "Bald", Armadura, "Demon", Corpo: 1);
		await Painel("01-corpos", "Humanoide   /   Adulto e jovem", "O mesmo corte nas duas idades, de frente e de perfil.",
		[
			new(Homem, "Shallot"), new(Mulher, "Bulma Long"), new(Homem with { Corte = "Goten", Corpo = 1 }, "Goten"), new(normalF, "Mrs. Brief"),
			new(Homem with { Jovem = true }, "Shallot"), new(Mulher with { Jovem = true }, "Bulma Long"),
			new(Homem with { Jovem = true, Corte = "Goten", Corpo = 1 }, "Goten"), new(normalF with { Jovem = true }, "Mrs. Brief")
		]);
		await Painel("02-buff", "Porte e cauda", "O corpo padrão e o Buff vestem a mesma roupa. A segunda linha mostra as costas.",
		[
			new(Homem, "Humanoide"), new(Forte, "Humanoide Buff"), new(Guerreiro, "Cumber"), new(Jovem, "Gotenks"),
			new(Homem, "Humanoide", Esquerda: Facing.North, Direita: Facing.West),
			new(Forte, "Humanoide Buff", Esquerda: Facing.North, Direita: Facing.West),
			new(Guerreiro, "Cumber", Esquerda: Facing.North, Direita: Facing.West), new(Jovem, "Gotenks", Esquerda: Facing.North, Direita: Facing.West)
		]);
		await Painel("03-racas", "Raças   /   Adulto e jovem", "Corpos e trajes na mesma escala, de frente e de perfil.",
		[
			new(Verde, "Traje de treino"), new(k, "Regata e calça"), new(m, "Escola Tartaruga"), new(d, "Armadura"),
			new(Verde with { Jovem = true }, "Traje de treino"), new(k with { Jovem = true }, "Regata e calça"),
			new(m with { Jovem = true }, "Escola Tartaruga"), new(d with { Jovem = true }, "Armadura")
		]);
		await Painel("04-trajes", "Trajes em movimento", "Passada na primeira linha e guarda na segunda. A roupa acompanha o giro do corpo.",
		[
			new(Homem, "Regata e calça", "walk", 1), new(Mulher with { Roupa = Escola }, "Escola Tartaruga", "walk", 1),
			new(medio with { Roupa = Faixa }, "Traje de treino", "walk", 1), new(Guerreiro, "Armadura", "walk", 1),
			new(Homem with { Jovem = true }, "Regata e calça", "block"), new(normalF with { Jovem = true }, "Escola Tartaruga", "block"),
			new(Jovem with { Roupa = Faixa }, "Traje de treino", "block"), new(jovem, "Armadura", "block")
		]);
		await Painel("09-jovens", "Jovens   /   Encaixe em combate", "Os quatro trajes na defesa e no ataque, vistos de frente e de perfil.",
		[
			new(Verde with { Jovem = true }, "Defesa", "block"), new(k with { Jovem = true }, "Defesa", "block"),
			new(m with { Jovem = true }, "Defesa", "block"), new(d with { Jovem = true }, "Defesa", "block"),
			new(Verde with { Jovem = true }, "Soco esquerdo", "lpunch", 1), new(k with { Jovem = true }, "Treino", "train", 1),
			new(m with { Jovem = true }, "Chute", "kick", 1), new(d with { Jovem = true }, "Soco", "attack", 1)
		]);
		var nomes = new[] { "Soco direito", "Soco esquerdo", "Chute direito", "Chute esquerdo", "Voo", "Defesa", "Carga", "Poder e fúria" };
		string[] estados = ["attack", "lpunch", "kick", "lkick", "flight", "block", "charge", "enrage"];
		foreach (var (alvo, codigo) in new[] { (Guerreiro, "05-golpes"), (Jovem, "06-jovem") })
			await Painel(codigo, alvo.Nome + "   /   Combate", "Duas vistas por movimento. O último quadro compara o aumento de poder e a fúria.",
				[.. estados.Select((e, i) => new Cartao(alvo, nomes[i], e, 1, Facing.South, e == "enrage" ? Facing.South : Facing.East))]);
	}

	private static void Paisagem(Node tela)
	{
		// Os planos ficam atras dos bonecos. As duas linhas no piso deixam visivel a altura de cada salto.
		for (int i = 0; i < 18; i++)
		{
			var cor = new Color("26466c").Lerp(new Color("85c1cf"), i / 17f);
			Caixa(tela, 0, 111 + 23 * i, 1280, 23, cor.ToHtml(false), -98);
		}
		for (int i = 0; i < 2; i++)
		{
			var picos = new List<Vector2> { new(0, 537) };
			for (int j = 0; j <= 16; j++)
			{
				int topo = 414 + 37 * i - (j % 2 == 0 ? 16 : 68) - (j * 37 + i * 41) % 59;
				picos.Add(new Vector2(j * 80, topo));
			}
			picos.Add(new Vector2(1280, 537));
			tela.AddChild(new Polygon2D { Polygon = [.. picos], Color = new Color(i == 0 ? "5286a1" : "395f7c"), ZIndex = -97 + i });
		}
		Caixa(tela, 0, 495, 1280, 78, "54879a", -93);
		Caixa(tela, 0, 495, 1280, 4, "79b5be", -92);
		Caixa(tela, 0, 561, 1280, 12, "31546c", -92);
		for (int i = 0; i < 4; i++)
		{
			Caixa(tela, 75 + i * 320, 518, 170, 10, "31556d", -91);
			Caixa(tela, 94 + i * 320, 527, 132, 4, "416c81", -91);
		}
	}

	private async Task Filme(bool pequenos, int lote = 0)
	{
		Trecho[] roteiro =
		[
			new("default", "Posição inicial", 8), new("walk", "Passada", 16, 2), new("train", "Treino", 14),
			new("attack", "Soco direito", 8), new("lpunch", "Soco esquerdo", 8), new("kick", "Chute direito", 8),
			new("lkick", "Chute esquerdo", 8), new("block", "Defesa", 8), new("jump", "Salto", 10),
			new("flight", "Voo", 16, 2), new("dodge", "Esquiva", 6), new("charge", "Carga de energia", 8),
			new("blast", "Disparo", 8), new("powerupf", "Aumento de poder", 12, 3), new("superform", "Transformação", 8),
			new("enrage", "Fúria", 8), new("default", "Repouso", 6)
		];
		if (roteiro.Sum(x => x.Quadros) != Total) throw new InvalidOperationException("Duracao incorreta.");
		var tela = Tela();
		try
		{
			Paisagem(tela);
			var legenda = Texto(tela, 34, 26, 920, "", 32, Claro, true);
			Texto(tela, 35, 67, 900, lote switch
			{
				1 => "Majins   /   Corpos da criação",
				2 => "Janemba e Majin corrompido   /   Evoluções",
				3 => "Bio-Androides   /   Estágios e Super Saiyajin 4",
				4 => "Super Saiyajin 4   /   Pelagem e variações do Perfeito",
				5 => "Fusões   /   Dança e Potara",
				6 => "Cauda original   /   Trajes das fusões jovens",
				7 => "Super Saiyajin   /   Sobrancelhas e braços",
				8 => "Fusões no Lendário   /   Dança e Potara",
				9 => "Fusões   /   Outros cortes e cores",
				_ => pequenos ? "Movimentos e trajes   /   Jovens" : "Movimentos e trajes   /   Adulto e jovem"
			}, 17, Azul, true);
			var etapa = Texto(tela, 1012, 39, 228, "", 21, Ouro);
			Modelo[] modelos = pequenos
				? [Verde with { Jovem = true }, new("Kai", "Izuna", Regata, "Kai", Mulher: true, Jovem: true),
					new("Makyo", "Bald", Escola, "Makyo", Jovem: true), new("Demônio", "Bald", Armadura, "Demon", Jovem: true, Corpo: 1)]
				: [Homem, Forte, Guerreiro, Jovem];
			string[] nomes = pequenos ? ["Namekuseijin", "Kai", "Makyo", "Demônio"] : ["Humanoide", "Buff", "Saiyajin", "Meio-saiyajin"];
			string[] trajes = ["Traje de treino", "Regata e calça", "Escola Tartaruga", "Armadura"];
			if (lote == 1)
			{
				modelos = [new("Masculino 1", "Bald", "", "Majin"), new("Masculino 2", "Bald", "", "Majin", Corpo: 1),
					new("Feminino 1", "Bald", "", "Majin", Mulher: true), new("Feminino 2", "Bald", "", "Majin", Mulher: true, Corpo: 1)];
			}
			if (lote == 2)
			{
				modelos = [new("Janemba", "Bald", "", "Demon", Corpo: 111), new("Forma 2", "Bald", "", "Majin", Corpo: 102),
					new("Forma 3", "Bald", "", "Majin", Corpo: 103), new("Forma 4", "Bald", "", "Majin", Corpo: 104)];
			}
			Amostra480[]? extra = lote switch
			{
				3 => [Bios[0], Bios[1], Bios[2], Pelagens[0]],
				4 => [Pelagens[2], Pelagens[1], Bios[3], Bios[4]],
				5 => Fusoes, _ => null
			};
			string chave = lote switch { 1 => "majins-", 2 => "evolucoes-", 3 => "bios-", 4 => "ssj4-", 5 => "fusoes-", 6 => "revisao-", 7 => "formas-", 8 =>
				"lendario-", 9 => "transformadas-", _ => pequenos ? "jovens-" : "video-" };
			var visuais = new List<CharacterVisual>();
			for (int i = 0; i < modelos.Length; i++)
			{
				if (lote is 8 or 9)
				{
					string[] ids = ["ssj1","ssj2","blue_evolution","rose"];
					string[] titulos = ["Dança jovem","Potara jovem","Dança adulta","Potara adulta"];
					string[] subtitulos = ["SSJ1","SSJ2","Blue Evolution","Rosé"];
					visuais.Add(CriarFusao480(tela,i,160+i*320,395,8,lote==8?"legendary":ids[i]));
					Texto(tela,i*320,589,320,titulos[i],23,Claro);
					Texto(tela,i*320,631,320,lote==8?"LSSJ":subtitulos[i],17,Azul);
					continue;
				}
				if (lote == 7)
				{
					string[] ids = ["ssj1","grade2","grade3","legendary"];
					string[] titulos = ["SSJ1 jovem","Grade 2","Grade 3","Lendário"];
					var ator = Vestir(tela,new Modelo("Saiyajin","Vegeta",Regata,"Saiyan",Jovem:i==0,Cauda:true),160+i*320,395,8);
					MudarForma480(ator, ids[i]);
					visuais.Add(ator);
					Texto(tela,i*320,589,320,titulos[i],23,Claro);
					Texto(tela,i*320,631,320,i==0?"Perfil jovem":i==1?"Corpo do SSJ1":"Corpo Bulk",17,Azul);
					continue;
				}
				if (lote == 6)
				{
					int[] montar = [0,1,3,4];
					string[] tipos = ["Base adulta","Base jovem","Dança jovem","Potara jovem"];
					string[] detalhe = ["Cauda original", "Cauda original", "Colete e faixa", "Traje e brincos"];
					visuais.Add(MontarRevisao480(tela,montar[i],160+i*320,395,8));
					Texto(tela,i*320,589,320,tipos[i],23,Claro);
					Texto(tela,i*320,631,320,detalhe[i],17,Azul);
					continue;
				}
				if (extra != null)
				{
					var e = extra[i];
					visuais.Add(Preparar480(tela, e, 160 + i * 320, 395, 8));
					Texto(tela, i * 320, 589, 320, e.Titulo, 23, Claro);
					Texto(tela, i * 320, 631, 320, e.Legenda, 17, Azul);
					continue;
				}
				var m = modelos[i];
				visuais.Add(Vestir(tela, m, 160 + i * 320, 395, 8));
				Texto(tela, i * 320, 589, 320, lote == 0 ? nomes[i] : m.Nome, 23, Claro);
				if (lote != 0)
				{
					Texto(tela, i * 320, 631, 320, lote == 1 ? "Majin" : i == 0 ? "Evolve" : "Majin corrompido", 17, Azul);
					continue;
				}
				Texto(tela, i * 320, 631, 320, (pequenos ? trajes[i] : m.Corte) + "   /   " + (m.Jovem ? "Jovem" : "Adulto"), 17, m.Jovem ? Ouro : Azul);
			}
			Caixa(tela, 34, 688, 1212, 5, "32495f");
			var progresso = Caixa(tela, 34, 688, 1, 5, "ffb85a", -90);
			int frame = 0;
			for (int p = 0; p < roteiro.Length; p++)
			{
				var t = roteiro[p];
				legenda.Text = t.Nome;
				etapa.Text = $"GENERATIONS    /    {p + 1:00}";
				if (t.Id == "enrage") foreach (var v in visuais) v.PedirEnrage(true);
				for (int j = 0; j < t.Quadros; j++)
				{
					float fase = (float)j / t.Quadros;
					float arco = Mathf.Sin(Mathf.Pi * j / (t.Quadros - 1f));
					for (int i = 0; i < visuais.Count; i++)
					{
						var v = visuais[i];
						Facing dir = t.Id is "default" or "powerupf" or "superform" or "enrage" ? Facing.South
							: i % 2 == 0 ? Facing.East : Facing.West;
						int n = Geracoes480.Poses[t.Id == "enrage" ? t.Id : t.Id + "_" + MoveRules.FacingSuffix(dir)].Length;
						int q = (int)(fase * t.Ciclos * n) % n;
						Pose(v, dir, t.Id, q, lote is 8 or 9 && frame > 0 ? 1.0 / 12 : 0);
						float salto = t.Id switch
						{
							"jump" => arco * 99f,
							"flight" => arco * (118f + 12f * Mathf.Sin(fase * Mathf.Tau * 2)),
							_ => 0
						};
						float passo = t.Id switch
						{
							"attack" or "lpunch" or "kick" or "lkick" => arco * 16,
							"walk" or "flight" => arco * 27,
							"dodge" => -arco * 24,
							_ => 0
						};
						v.Position = new Vector2(160 + i * 320 + (i % 2 == 0 ? 1 : -1) * Mathf.Round(passo), 395 - Mathf.Round(salto));
					}
					progresso.Size = new Vector2(1212 * (frame + 1) / Total, 5);
					await Salvar(tela, chave + $"{frame:000}", frame == 0);
					frame++;
				}
				if (t.Id == "enrage") foreach (var v in visuais) v.PedirEnrage(false);
				GD.Print($"[geracoes480] VIDEO {frame}/{Total} {t.Id}");
			}
			Provar(frame == Total, chave + "160 quadros a 12 fps");
		}
		finally { tela.Free(); }
	}
}
#endif
