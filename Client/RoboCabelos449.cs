#if DEBUG
using System.Threading.Tasks;
using Godot;
using Jandirus.Core.Appearance;
using Jandirus.Core.Forms;
using Jandirus.Core.Social;
using Jandirus.Core.World;
using Formas = Jandirus.Core.Forms.Catalogo;

namespace Jandirus.Client;

/// <summary>
/// (2026-12-18, o pedido 449) --cabelos449, com janela, sem mundo. A fonte da prova e o PNG antigo.
/// Primeiro a folha inteira. Depois o cabelo que o CharacterVisual montou e, ao lado, a mesma pose
/// com a pintura anterior. O ultimo teste mede os tons novos em pixels da janela, inclusive a faixa.
/// </summary>
public partial class RoboCabelos449 : Node
{
	private int _ok, _falhas;
	private VisualCatalog _cat = null!;
	private readonly Dictionary<string, Texture2D> _originais = new(StringComparer.OrdinalIgnoreCase);
	private readonly List<Par> _pares = [];
	private const int PorLinha = 24;
	private static readonly Rgb Escolha = new(143, 57, 199);

	private void Provar(bool passou, string prova)
	{
		GD.Print($"[cabelos449] {(passou ? "ok" : "FALHA")} {prova}");
		if (passou) _ok++; else _falhas++;
	}

	public override async void _Ready()
	{
		try
		{
			if (DisplayServer.GetName() == "headless") throw new InvalidOperationException("Esta bancada precisa de janela.");
			_cat = VistosDeGente.Catalogo ?? throw new InvalidOperationException("Falta visual.json.");
			ConferirFolhas();
			Conferir450();
			Conferir480();
			await ConferirPersonagens();
			await Fotos();
			await Fotos450();
		}
		catch (Exception e)
		{
			Provar(false, $"C449.EXECUCAO. {e}");
		}
		GD.Print($"[cabelos449] ===== {_ok} OK, {_falhas} FALHA(S) =====");
		GetTree().Quit(_falhas == 0 ? 0 : 1);
	}

	// (2026-12-18, o pedido 449) O RGB do fundo transparente varia com a importacao. O alfa nunca pode variar.
	private static Image Ler(Texture2D t)
	{
		var img = t.GetImage();
		if (img.IsCompressed() && img.Decompress() != Error.Ok) throw new InvalidOperationException("Textura ilegivel.");
		img.Convert(Image.Format.Rgba8);
		return img;
	}

	// (2026-12-21, o pedido 480) Os recortes novos tem 40 de altura. Os pares do 449 exercitam os 58 cortes de 32x32 de antes.
	// (2026-12-22, o pedido 481) Todo corte da ficha, nas duas idades e em toda forma que troca o cabelo: no corpo novo a folha e sempre da cabeca
	// nova, com as poses dele, e o corte (o que a ficha e a maestria leem) nao muda com a idade. No corpo antigo os cortes novos tem folha propria.
	private void Conferir480()
	{
		var novos = _cat.Cabelos.Where(c => Cabelos480.Novo(c.Sprite)).ToArray();
		Provar(novos.Length == 24 && _cat.CortesDoSorteio == _cat.Cabelos.Count - 24 && _cat.Cabelos.Select(c => c.Nome).Distinct().Count() == _cat.Cabelos.Count,
			$"C480.CATALOGO. {novos.Length} cortes novos, no fim da lista");
		var palco = new Node2D { Position = new Vector2(-512, -512) };
		AddChild(palco);
		var vistas = new HashSet<string>();
		foreach (var (nome, sprite) in _cat.Cabelos)
		{
			if (string.IsNullOrEmpty(sprite)) continue;
			foreach (bool jovem in new[] { false, true })
			{
				var v = Vestir(palco, nome, Escolha, "Halfbreed", jovem: jovem);
				var cabelo = v.CamadasDeTeste().First(c => c.Nome == "cabelo").Sprite;
				string pasta = Cortes480.Pasta + (jovem ? "Jovem/" : "Adulto/");
				string primeira = "";
				var erros = new List<string>();
				foreach (var (id, plena) in new[] { ("", false), ("ssj1", false), ("ssj1", true), ("ssj2", false), ("ssj3", false), ("legendary", false), ("", false) })
				{
					var forma = id.Length == 0 ? null : Formas.Def(id);
					v.VestirCabeloComDominio(forma, plena);
					string rota = cabelo.GetMeta("src", "").AsString(), plano = id.Length == 0 || id == "legendary" ? "" : plena ? "pleno" : "ouro";
					if (id.Length == 0 && primeira.Length == 0) primeira = rota;
					var folha = cabelo.SpriteFrames;
					var q = folha.GetFrameTexture("superform_south", 0) as AtlasTexture;
					bool ok = v.TemCabeloVisivelDeTeste && rota.StartsWith(pasta, StringComparison.Ordinal) && q?.Region.Size == new Vector2(32, 40)
						&& folha.GetAnimationNames().Length == Geracoes480.Poses.Count && Sobrancelhas.CorDaArte(rota) != null && vistas.Add(rota) | true;
					string arte = q?.Atlas.ResourcePath ?? "";
					ok &= plano switch { "ouro" => arte == rota + "|Ouro", "pleno" => arte == rota || arte == rota + "|Dominio", _ => arte == rota };
					if (id.Length == 0) ok &= rota == primeira && v.CabeloDeTeste == sprite && cabelo.Material is ShaderMaterial m
						&& Cabelos480.Mascara(rota) != null && PeleNeutra419.Ler(m) == Cabelos480.Mascara(rota);
					if (!ok) erros.Add($"{id}{(plena ? " pleno" : "")} {rota.GetFile()} {arte.GetFile()}");
				}
				Provar(erros.Count == 0, $"C480.CORTE. {nome}, jovem={jovem} [{string.Join(", ", erros)}]");
				v.Free();
			}
			var antigo = Vestir(palco, nome, Escolha, "Halfbreed", moldeAntigo: true);
			var fio = antigo.CamadasDeTeste().First(c => c.Nome == "cabelo").Sprite;
			var ruins = new List<string>();
			foreach (string id in new[] { "", "ssj1", "ssj2", "ssj3", "" })
			{
				antigo.VestirCabeloDaForma(id.Length == 0 ? null : Formas.Def(id));
				string rota = fio.GetMeta("src", "").AsString();
				bool ok = antigo.TemCabeloVisivelDeTeste && fio.SpriteFrames.HasAnimation("walk_south") && (Cabelos480.Novo(rota)
					? Cabelos480.Novo(sprite) && rota.StartsWith(Cortes480.Pasta + "Corpo antigo/", StringComparison.Ordinal) : !Cabelos480.Novo(sprite) || id == "ssj3");
				if (!ok) ruins.Add(id + " " + rota.GetFile());
			}
			Provar(ruins.Count == 0, $"C480.CORPOANTIGO. {nome} [{string.Join(", ", ruins)}]");
			antigo.Free();
		}
		foreach (bool jovem in new[] { false, true })
		{
			var v = Vestir(palco, "Vegito", null, "Halfbreed", jovem: jovem);
			v.MarcarFusao(TipoDeFusao.Potara);
			var cabelo = v.CamadasDeTeste().First(c => c.Nome == "cabelo").Sprite;
			foreach (string id in new[] { "blue", "rose" })
			{
				v.VestirCabeloDaForma(Formas.Def(id));
				string arte = ((AtlasTexture)cabelo.SpriteFrames.GetFrameTexture("superform_south", 0)).Atlas.ResourcePath;
				Provar(arte.Contains("/Vegito_SSj", StringComparison.Ordinal) && arte.EndsWith("|Luz", StringComparison.Ordinal),
					$"C480.FUSAO. {id}, jovem={jovem}: {arte.GetFile()}");
			}
			v.Free();
		}
		GD.Print($"[cabelos449] {vistas.Count} folhas da cabeca nova vestidas");
		palco.Free();
	}

	private void ConferirFolhas()
	{
		var caminhos = Cabelos449.Caminhos.Where(c => c.EndsWith(".tres", StringComparison.Ordinal)).ToHashSet(StringComparer.Ordinal);
		var fichas = _cat.Cabelos.Where(c => !string.IsNullOrEmpty(c.Sprite) && !Cabelos480.Novo(c.Sprite)).ToArray();
		Provar(caminhos.Count == 119 && fichas.Length == 58 && fichas.All(c => caminhos.Contains(c.Sprite!)),
			$"C449.CATALOGO. {caminhos.Count} folhas, {fichas.Length} cortes e Bald");
		long visiveis = 0;
		int quadros = 0;
		foreach (var caminho in caminhos.OrderBy(c => c, StringComparer.Ordinal))
		{
			var original = ResourceLoader.Load<Texture2D>(caminho[..^5] + ".png");
			_originais.Add(caminho, original);
			var folha = FolhasPresas.Carregar(caminho);
			var cinza = Cabelos449.Cinza(caminho);
			if (folha == null || cinza == null || !Cabelos449.Aplicada(folha))
			{
				Provar(false, $"C449.ATLAS. sem reconstrucao ou sem mapa em {caminho}");
				continue;
			}
			Texture2D? atlas = null;
			bool recortes = true;
			var limites = new Rect2(Vector2.Zero, original.GetSize());
			foreach (var nome in folha.GetAnimationNames())
			for (int i = 0; i < folha.GetFrameCount(nome); i++)
			{
				quadros++;
				if (folha.GetFrameTexture(nome, i) is not AtlasTexture t) { recortes = false; continue; }
				atlas ??= t.Atlas;
				recortes &= t.Atlas == atlas && t.Region.Size == new Vector2(32, 32) && limites.Encloses(t.Region);
			}
			if (!recortes || atlas == null || atlas == original || atlas.GetSize() != original.GetSize() || cinza.GetSize() != original.GetSize())
			{
				Provar(false, $"C449.ATLAS. dimensoes, origem ou recortes de {caminho}");
				continue;
			}
			using var imgA = Ler(original);
			using var imgB = Ler(atlas);
			using var imgC = Ler(cinza);
			byte[] a = imgA.GetData(), b = imgB.GetData(), c = imgC.GetData();
			int erros = 0, errosMascara = 0, fios = 0;
			for (int p = 0; p < original.GetWidth() * original.GetHeight() * 4; p += 4)
			{
				bool visivel = a[p + 3] != 0;
				if (visivel) visiveis++;
				if (a[p + 3] != b[p + 3] || visivel && (a[p] != b[p] || a[p + 1] != b[p + 1] || a[p + 2] != b[p + 2])) erros++;
				if (c[p + 3] == 0) continue;
				fios++;
				if (!visivel || c[p] != c[p + 1] || c[p] != c[p + 2]) errosMascara++;
			}
			Provar(erros == 0 && errosMascara == 0 && fios > 0, $"C449.ATLAS. {caminho} | RGBA {erros}, mascara {errosMascara}, fios {fios}");
		}
		GD.Print($"[cabelos449] {quadros} recortes, {visiveis} pixels visiveis");
	}

	private SubViewport Tela(int largura, int altura)
	{
		var tela = new SubViewport { World2D = new World2D() };
		AddChild(tela);
		tela.Size = new Vector2I(largura, altura);
		tela.TransparentBg = true;
		tela.Disable3D = true;
		tela.CanvasItemDefaultTextureFilter = Viewport.DefaultCanvasItemTextureFilter.Nearest;
		tela.RenderTargetClearMode = SubViewport.ClearMode.Always;
		tela.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
		return tela;
	}

	private async Task<Image> Fotografar(SubViewport tela)
	{
		for (int i = 0; i < 3; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
		return Ler(tela.GetTexture());
	}

	private CharacterVisual Vestir(Node pai, string nome, Rgb? cor = null, string raca = "Saiyan", bool mulher = false, bool jovem = false, bool moldeAntigo = false)
	{
		var v = new CharacterVisual { ProcessMode = ProcessModeEnum.Disabled };
		pai.AddChild(v);
		var ficha = new Appearance { Cabelo = nome, CorCabelo = cor, Jovem480 = jovem };
		ficha.Roupa.Add(new PecaDeRoupa("res://Assets/Sprites/Clothes/Clothes_TankTopandPants.tres"));
		// (2026-12-21, o pedido 480) Exercitar as folhas originais de 32 no corpo de antes. Os cortes na cabeca nova se medem em `Conferir480`.
		Geracoes480.OriginaisDaBancada = moldeAntigo;
		try { v.Vestir(_cat, ficha, raca, mulher ? "Female" : "Male"); }
		finally { Geracoes480.OriginaisDaBancada = false; }
		v.SetMotion(Facing.South, false);
		return v;
	}

	// (2026-12-18, o pedido 449) Reconstituir a tinta antiga sem ler os valores do material que esta sendo testado.
	private static (Vector3 Tinta, int Modo) Antes(FormaDef? d, bool trocou, TipoDeFusao? fusao, Rgb? ficha)
	{
		string? hex = d?.Id switch
		{
			"ssg" or "rose_ssg" => "e00a14",
			"blue" => "3392c7",
			"blue_evolution" => "082b8d",
			"rose" or "rose2" => "d15694",
			"legendary" or "primal_legendary" or "primal_legendary2" or "primal_legendary3" => "7ba81f",
			"beast" => "b6bac4",
			"ui_perfected" when !trocou => "b9becb",
			"ultra_ego" => "8c32be",
			_ => null,
		};
		int modo = trocou && hex != null ? 1 : 0;
		if (fusao == TipoDeFusao.Danca && d?.Id == "ssj4") hex = "aa2615";
		if (!trocou && Formas.CorDoCabeloSemArte(d) != null) hex = "dada26";
		if (hex == null) return (ficha is { } f ? new Vector3(f.R, f.G, f.B) / 255f : Vector3.Zero, 0);
		var c = new Color(hex);
		return (new Vector3(c.R, c.G, c.B), modo);
	}

	private sealed record Par(string Nome, string Caminho, Rect2 Regiao, Rgb? Escolhida, bool MaterialCerto, bool Faixa, bool Ouro);

	private static Vector2I Posicao(int i) => new(i % PorLinha * 64, i / PorLinha * 32);

	private void MontarPar(SubViewport tela, CharacterVisual v, string nome, string corte, FormaDef? d = null,
		Rgb? ficha = null, bool mulher = false, bool dominada = false, TipoDeFusao? fusao = null)
	{
		string caminho = _cat.SpriteDoCabelo(corte)!;
		string sufixo = Formas.SufixoDoCabeloDe(d, dominada);
		string? novo = _esperados450.GetValueOrDefault((corte, d?.Id ?? ""));
		string? variante = novo ?? CabelosDeForma.De(caminho, sufixo, mulher, fusao != null);
		caminho = variante ?? caminho;
		// (2026-12-20, o pedido 477) O pleno precisa do estado real, inclusive quando nao troca de folha.
		bool ouro = (d?.Id == "ssj1" && !dominada) || d?.Id is "grade2" or "grade3" or "ssj2" or "ssj3";
		v.MarcarFusao(fusao);
		v.VestirCabeloComDominio(d, dominada);

		var cabelo = v.CamadasDeTeste().First(c => c.Nome == "cabelo").Sprite;
		var quadro = (AtlasTexture)cabelo.SpriteFrames.GetFrameTexture(cabelo.Animation, cabelo.Frame);
		var atual = (ShaderMaterial)cabelo.Material;
		var anterior = new ShaderMaterial { Shader = ResourceLoader.Load<Shader>("res://Assets/Shaders/Personagem.gdshader") };
		Rgb? escolhida = d == null ? ficha : null;
		var (tinta, modo) = ouro ? (Vector3.Zero, 0) : Antes(d, variante != null, fusao, escolhida.HasValue || novo != null ? null : ficha);
		anterior.SetShaderParameter("tinta", tinta);
		anterior.SetShaderParameter("tinta_modo", modo);

		bool certo = v.CabeloDeTeste == caminho && v.TemCabeloVisivelDeTeste
			&& atual.GetShaderParameter("pele_seletiva").AsBool() == escolhida.HasValue
			&& (escolhida.HasValue ? PeleNeutra419.Ler(atual) == Cabelos449.Cinza(caminho)
				: v.TintaDoCabeloDeTeste is { } real && real.Modo == modo && real.Tinta.IsEqualApprox(tinta));

		// (2026-12-18, o pedido 449) Congelar o material antes de vestir a forma seguinte no mesmo corpo.
		Vector2 pos = Posicao(_pares.Count);
		tela.AddChild(new Sprite2D
		{
			Position = pos, Centered = false, Texture = quadro, Material = (ShaderMaterial)atual.Duplicate(),
			SelfModulate = cabelo.SelfModulate, Modulate = cabelo.Modulate,
		});
		tela.AddChild(new Sprite2D
		{
			Position = pos + new Vector2(32, 0), Centered = false, Material = anterior,
			Texture = new AtlasTexture { Atlas = _originais[caminho], Region = quadro.Region },
		});
		_pares.Add(new Par(nome, caminho, quadro.Region, escolhida, certo, corte == "Headband", ouro));
	}

	private async Task ConferirPersonagens()
	{
		var formas = Formas.Todas.Where(d => Formas.ModoDoCabelo(d) != ModoDoCabelo.Base).ToArray();
		Provar(formas.Length == 29, $"C449.FORMAS. {formas.Length} formas que mudam o cabelo");
		var tela = Tela(PorLinha * 64, 32);
		var banco = new Node2D { Position = new Vector2(-1024, -1024) };
		tela.AddChild(banco);

		foreach (var (corte, sprite) in _cat.Cabelos)
		{
			if (string.IsNullOrEmpty(sprite) || Cabelos480.Novo(sprite)) continue;   // 32x40 em Conferir480
			var v = Vestir(banco, corte, moldeAntigo: true);
			MontarPar(tela, v, $"C449.NATURAL. {corte}", corte);
			foreach (var d in formas) MontarPar(tela, v, $"C449.FORMA. {corte} {d.Id}", corte, d);
			foreach (string id in new[] { "grade2", "grade3", "ssj2", "ssj3" })
				MontarPar(tela, v, $"C477.DOMINADA. {corte} {id}", corte, Formas.Def(id), dominada: true);
			MontarPar(tela, v, $"C477.ANTES. {corte}", corte, Formas.Def("ssj1"));
			MontarPar(tela, v, $"C449.FP. {corte}", corte, Formas.Def("ssj1"), dominada: true);
			MontarPar(tela, v, $"C477.DEPOIS. {corte}", corte, Formas.Def("ssj1"));
			v.Free();

			v = Vestir(banco, corte, Escolha, "Human", moldeAntigo: true);
			MontarPar(tela, v, $"C449.COR. {corte}", corte, ficha: Escolha);
			v.Free();
		}
		// (2026-12-18, o pedido 449) Pedir por outra grafia deve devolver a mesma folha ja carregada.
		const string pasta = "res://Assets/Sprites/Hair/SSJ Hairs/";
		string pedido = pasta + "Hair_CloudSSj.tres", arquivo = pasta + "Hair_CloudSSJ.tres";
		Provar(Cabelos449.NomeDaFolha(pedido) == arquivo
			&& FolhasPresas.Carregar(pedido) == FolhasPresas.Carregar(arquivo), "C449.CAMINHO. SSj e SSJ na exportacao");

		// (2026-12-18, o pedido 449) Uma forma que preserva o corte tambem admite trocar a folha avulsa e voltar.
		var avulso = Vestir(banco, "Goku", Escolha, "Halfbreed");
		avulso.VestirCabeloDaForma(Formas.Todas.First(d => Formas.ModoDoCabelo(d) == ModoDoCabelo.Base));
		var material = (ShaderMaterial)avulso.CamadasDeTeste().First(c => c.Nome == "cabelo").Sprite.Material;
		var mascara = PeleNeutra419.Ler(material);
		bool variante = avulso.CabeloDaForma("SSj") && PeleNeutra419.Ler(material) == null;
		avulso.CabeloDaForma("");
		Provar(mascara != null && variante && PeleNeutra419.Ler(material) == mascara, "C449.AVULSA. folha e mascara trocam juntas");
		var careca = Vestir(banco, "Bald");
		careca.VestirCabeloDaForma(Formas.Def("ssj3"));
		Provar(!careca.TemCabeloDeTeste, "C449.BALD. careca sem folha");
		var feminino = Vestir(banco, "Female Long", mulher: true, moldeAntigo: true);
		MontarPar(tela, feminino, "C449.SSJ4. feminino", "Female Long", Formas.Def("ssj4"), mulher: true);
		var fusao = Vestir(banco, "Goku", moldeAntigo: true);
		foreach (var tipo in new[] { TipoDeFusao.Danca, TipoDeFusao.Potara })
			MontarPar(tela, fusao, $"C449.SSJ4. {tipo}", "Goku", Formas.Def("ssj4"), fusao: tipo);

		var mestico = Vestir(banco, "Goku", Escolha, "Halfbreed", moldeAntigo: true);
		foreach (var d in formas) MontarPar(tela, mestico, $"C449.MESTICO. {d.Id}", "Goku", d, Escolha);
		MontarPar(tela, mestico, "C449.VOLTA. mestico", "Goku", ficha: Escolha);
		foreach (var cor in new[] { Rgb.Branco, Rgb.Preto })
		{
			var v = Vestir(banco, "Goku", cor, "Human", moldeAntigo: true);
			string prova = cor.R == 255 ? "BRANCO" : "PRETO";
			MontarPar(tela, v, $"C449.{prova}. Goku inicio", "Goku", ficha: cor);
			MontarPar(tela, v, $"C449.BLUE. sobre {prova}", "Goku", Formas.Def("blue"), cor);
			MontarPar(tela, v, $"C449.{prova}. Goku volta do Blue", "Goku", ficha: cor);
		}
		foreach (string corte in new[] { "Zelos", "Super", "Shaggy", "Headband", "Cell Gohan" })
		{
			var v = Vestir(banco, corte, Escolha, "Halfbreed", moldeAntigo: true);
			foreach (string id in new[] { "ssj1", "blue", "ssj2", "rose", "ssj1", "beast", "ssj2" })
			{
				var def = Formas.Def(id);
				if (_esperados450.TryGetValue((corte, id), out string? esperado))
					Provar(v.FolhasDaForma(def).Contains(esperado), $"C450.TROCA. {corte} {id} antes da cena");
				else
					Provar(!v.FolhasDaForma(def).Any(Cabelos449.Dourada), $"C450.OUTRAS. {corte} {id} preserva a arte anterior");
				MontarPar(tela, v, $"C450.MESTICO. {corte} {id}", corte, def, Escolha);
			}
			MontarPar(tela, v, $"C450.VOLTA. {corte}", corte, ficha: Escolha);
		}
		banco.Free();

		tela.Size = new Vector2I(PorLinha * 64, Posicao(_pares.Count - 1).Y + 32);
		using var img = await Fotografar(tela);
		int antes = _falhas;
		for (int i = 0; i < _pares.Count; i++)
		{
			var par = _pares[i];
			Vector2I pos = Posicao(i);
			using var a = img.GetRegion(new Rect2I(pos, new Vector2I(32, 32)));
			using var b = img.GetRegion(new Rect2I(pos.X + 32, pos.Y, 32, 32));
			bool pixels = par.Ouro ? ConferirOuro477(par, a, b) : par.Escolhida is { } c ? ProvarTons(par, c, a, b) : a.GetData().AsSpan().SequenceEqual(b.GetData());
			bool passou = par.MaterialCerto && pixels && a.GetUsedRect().HasArea();
			if (!passou || par.Nome.Contains("Goku") || par.Escolhida.HasValue || par.Nome.StartsWith("C449.SSJ4."))
				Provar(passou, $"{par.Nome} | material {par.MaterialCerto}, pixels {pixels}");
		}
		Provar(_falhas == antes, $"C449.PARES. {_pares.Count} pares na tela");
		tela.Free();
	}

	// (2026-12-18, o pedido 449) Na base o teste e numerico. Amostrar o mapa no atlas, nunca no pixel da tela.
	// O nivel 192 recebe a cor escolhida. As sombras sobrevivem no branco e os reflexos sobrevivem no preto.
	// (2026-12-20, o pedido 477) Confrontar cada recorte renderizado com o antigo e o cinza.
	// Os quatro tons classicos tem correspondencia exata mesmo onde o indice de luz muda.
	private static bool ConferirOuro477(Par par, Image atual, Image antes)
	{
		using var mapa = Ler(Cabelos449.Cinza(par.Caminho)!);
		int fios = 0;
		for (int y = 0; y < 32; y++)
		for (int x = 0; x < 32; x++)
		{
			var cor = antes.GetPixel(x, y);
			var nova = atual.GetPixel(x, y);
			if (nova.A8 != cor.A8) return false;
			if (cor.A8 != 255) continue;
			var m = mapa.GetPixel((int)par.Regiao.Position.X + x, (int)par.Regiao.Position.Y + y);
			if (m.A8 == 0 || cor.G8 > cor.R8 + 30)
			{
				if (nova != cor) return false;
				continue;
			}
			uint esperada = (cor.ToRgba32() >> 8) switch
			{
				0x948c08 => 0xad5b29u,
				0xc6b508 => 0xff9342u,
				0xf7de29 => 0xffde24u,
				0xf7ef94 => 0xffef95u,
				_ => m.R8 < 111 ? 0xad5b29u : m.R8 < 174 ? 0xff9342u : m.R8 < 227 ? 0xffde24u : 0xffef95u
			};
			if (nova.ToRgba32() >> 8 != esperada) return false;
			fios++;
		}
		return fios > 0;
	}

	private static bool ProvarTons(Par par, Rgb cor, Image atual, Image antigo)
	{
		if (Cabelos449.Cinza(par.Caminho) is not { } mapa) return false;
		using var mascara = Ler(mapa);
		int fios = 0, falhas = 0, faixa = 0;
		var tons = new HashSet<uint>();
		for (int y = 0; y < 32; y++)
		for (int x = 0; x < 32; x++)
		{
			var a = atual.GetPixel(x, y);
			var b = antigo.GetPixel(x, y);
			if (a.A8 != b.A8) falhas++;
			if (b.A8 != 255) continue;
			var m = mascara.GetPixel((int)par.Regiao.Position.X + x, (int)par.Regiao.Position.Y + y);
			if (par.Faixa && (b.ToRgba32() >> 8) is 0x001831 or 0x08395a or 0x105284 or 0x2973a5)
			{
				faixa++;
				if (m.A8 != 0) falhas++;
			}
			if (m.A8 == 0)
			{
				if (a != b) falhas++;
				continue;
			}
			fios++;
			tons.Add(a.ToRgba32());
			int luz = m.R8;
			float Tom(byte t) => luz <= 192 ? t * luz / 192f : t + (255 - t) * (luz - 192) / 255f;
			if (Math.Abs(a.R8 - Tom(cor.R)) > 1 || Math.Abs(a.G8 - Tom(cor.G)) > 1 || Math.Abs(a.B8 - Tom(cor.B)) > 1) falhas++;
		}
		return fios > 0 && falhas == 0 && (!par.Faixa || faixa > 0) && (!par.Nome.Contains("Goku") || tons.Count > 1);
	}

	// (2026-12-18, o pedido 449) Nas fotos o corpo completo veste o mesmo cabelo dos pares, com escala inteira.
	private static void Fundo(Node pai, int x, int y, int w, int h, string cor)
	{
		pai.AddChild(new ColorRect { Position = new Vector2(x, y), Size = new Vector2(w, h), Color = new Color(cor), ZIndex = -100 });
	}

	private static void Legenda(Node pai, int x, int y, int w, string texto, int tamanho, string cor)
	{
		var l = new Label
		{
			Text = texto, Position = new Vector2(x, y), Size = new Vector2(w, 32),
			HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
		};
		l.AddThemeFontSizeOverride("font_size", tamanho);
		l.AddThemeColorOverride("font_color", new Color(cor));
		pai.AddChild(l);
	}

	private sealed record Foto(string Nome, string Corte = "Goku", string? Id = null, Rgb? Cor = null, bool Danca = false, bool Dominada = false, bool Perfil = false);

	private async Task Grade(string nome, string titulo, List<Foto> fotos)
	{
		var tela = Tela(1280, 744);
		Fundo(tela, 0, 0, 1280, 744, "101d30");
		Legenda(tela, 0, 15, 1280, titulo, 24, "a3e6ff");
		for (int i = 0; i < fotos.Count; i++)
		{
			var f = fotos[i];
			int x = 24 + 248 * (i % 5), y = 62 + 222 * (i / 5);
			Fundo(tela, x, y, 240, 214, "2e4c67");
			Fundo(tela, x, y + 176, 240, 38, "1b314a");
			Legenda(tela, x, y + 178, 240, f.Nome, 17, "eef8ff");
			var v = Vestir(tela, f.Corte, f.Cor, f.Id == null ? "Human" : "Saiyan", f.Corte == "Female Long");
			v.Position = new Vector2(x + 120, y + 88);
			v.Scale = new Vector2(5, 5);
			if (f.Danca) v.MarcarFusao(TipoDeFusao.Danca);
			if (f.Perfil) v.SetMotion(Facing.East, false);
			var d = Formas.Def(f.Id);
			if (f.Id != null && d == null) throw new InvalidOperationException(f.Id);
			v.VestirCabeloComDominio(d, f.Dominada);
		}
		using var img = await Fotografar(tela);
		string arquivo = $"user://cabelos449-{nome}.png";
		Provar(img.SavePng(arquivo) == Error.Ok, $"C449.FOTO. {arquivo}");
		tela.Free();
	}

	// (2026-12-18, o pedido 450) Conferir a arte aprovada independentemente da busca de variantes e da paleta.
	private readonly Dictionary<(string Corte, string Forma), string> _esperados450 = [];
	private static readonly (int Id, string Nome)[] Cortes450 =
		[
			(8, "Cell Gohan"), (10, "Female Long 2"), (11, "GT Trunks"), (15, "Lan"), (17, "Alucard"),
			(19, "Also Cloud"), (20, "Lyndis"), (21, "Messy"), (22, "Ponytail"), (23, "Raim"),
			(24, "Raphtalia"), (25, "Ronin"), (26, "Roxas"), (27, "Spiked2"), (28, "Stylish"),
			(29, "Toushiro"), (30, "Trump"), (31, "Wavy"), (32, "Zelos"), (33, "Blue"),
			(35, "Kidd"), (36, "Kylin"), (37, "Side-tail"), (38, "Bangless"), (39, "Muse"),
			(41, "Ren"), (42, "Shaggy"), (43, "Chie"), (44, "Hope"),
			(46, "Mezu"), (49, "FemBroly"), (52, "Super"), (54, "Hitsugaya"),
			(55, "S17"), (56, "Headband"), (57, "Bushy"), (58, "Bedhead"),
		];

	private void Conferir450()
	{
		const string pasta = "res://Assets/Sprites/Cabelos449/";
		const string modelo = "res://Assets/Sprites/Hair/SSJ Hairs/Hair_VegetaSSj.tres";
		var cabelos = _cat.Cabelos.ToArray();
		using var soma = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
		int novas = 0, poses = 0, originais = 0;
		foreach (var (id, corte) in Cortes450)
		foreach (string forma in new[] { "ssj1", "ssj2" })
		{
			var ficha = cabelos[id];
			string arquivo = ficha.Sprite!.GetFile().GetBaseName();
			bool baseIgual = forma == "ssj1" && corte is "Zelos" or "Shaggy" or "Super";
			string caminho = baseIgual ? pasta + arquivo + ".png" : pasta + "SSJ450/" + arquivo + (forma == "ssj1" ? "SSj.png" : "SSj2.png");
			_esperados450.Add((corte, forma), caminho);
			var fonte = FolhasPresas.Carregar(baseIgual ? ficha.Sprite : modelo)!;
			FolhasPresas.Adiantar(caminho);
			var alvo = FolhasPresas.Carregar(caminho)!;
			bool certo = ficha.Nome == corte && alvo != fonte && Cabelos449.Aplicada(alvo)
				&& alvo.GetAnimationNames().SequenceEqual(fonte.GetAnimationNames()) && Sobrancelhas.CorDaArte(caminho) != null;
			Texture2D? atlas = null;
			foreach (string anim in fonte.GetAnimationNames())
			{
				certo &= alvo.GetFrameCount(anim) == fonte.GetFrameCount(anim) && alvo.GetAnimationSpeed(anim) == fonte.GetAnimationSpeed(anim)
					&& alvo.GetAnimationLoopMode(anim) == fonte.GetAnimationLoopMode(anim);
				for (int i = 0; i < fonte.GetFrameCount(anim); i++)
				{
					var q = (AtlasTexture)alvo.GetFrameTexture(anim, i);
					var refQ = (AtlasTexture)fonte.GetFrameTexture(anim, i);
					atlas ??= q.Atlas;
					certo &= q.Atlas == atlas && atlas != refQ.Atlas && atlas.GetSize() == refQ.Atlas.GetSize() && q.Region == refQ.Region
						&& q.Margin == refQ.Margin && q.FilterClip == refQ.FilterClip && alvo.GetFrameDuration(anim, i) == fonte.GetFrameDuration(anim, i);
					if (!baseIgual) poses++;
				}
			}
			_originais.Add(caminho, atlas!);
			using var img = Ler(atlas!);
			byte[] rgba = img.GetData();
			if (baseIgual)
			{
				originais++;
				using var antes = Ler(_originais[ficha.Sprite]);
				byte[] a = antes.GetData();
				for (int i = 0; i < a.Length; i += 4)
				{
					certo &= a[i + 3] == rgba[i + 3];
					if (a[i + 3] == 0) continue;
					int cor = (rgba[i] << 16) | (rgba[i + 1] << 8) | rgba[i + 2];
					certo &= cor is 0x948c08 or 0xc6b508 or 0xf7de29 or 0xf7ef94;
				}
			}
			else
			{
				novas++;
				for (int i = 0; i < rgba.Length; i += 4)
					if (rgba[i + 3] == 0) rgba[i] = rgba[i + 1] = rgba[i + 2] = 0;
				soma.AppendData(rgba);
			}
			Provar(certo, $"C450.ANIMACAO. {corte} {forma} recortes, tempos, atlas e sobrancelha");
		}
		// (2026-12-18, o pedido 450) SHA-256 das folhas douradas da revisao 2 na ordem acima, zerando o RGB invisivel.
		const string aprovado = "025F6541486EB50355ACC3B4A9DA113D69313B2B93D18522D7739193D5907C11";
		string atual = Convert.ToHexString(soma.GetHashAndReset());
		Provar(novas == 71 && originais == 3 && poses == 4402 && Cabelos449.Caminhos.Count() == 190 && atual == aprovado,
			$"C450.ATLAS. {novas} folhas, {poses} poses e {originais} cortes base, SHA-256 {atual}");
	}

	// (2026-12-18, o pedido 450) Mesma ordem e numeracao da segunda previa. Cada par mostra frente e perfil no cliente.
	private async Task Fotos450()
	{
		var cortes = Cortes450;
		int inicio = 0;
		for (int pagina = 1; pagina <= 8; pagina++)
		{
			int fim = inicio + (pagina <= 5 ? 5 : 4);
			await Painel450($"cortes-{pagina:00}", $"Cabelos Saiyajin   /   Frente e perfil   /   {pagina} de 8", cortes[inicio..fim]);
			inicio = fim;
		}
		var destaques = cortes.Where(c => c.Nome is "Zelos" or "Shaggy" or "Super").ToArray();
		await Painel450("destaques", "Zelos, Shaggy e Super   /   SSJ1 com o corte original em dourado", destaques);
	}

	private async Task Painel450(string nome, string titulo, (int Id, string Nome)[] cortes)
	{
		FormaDef?[] formas = [null, Formas.Def("ssj1"), Formas.Def("ssj2")];
		if (formas[1] == null || formas[2] == null) throw new InvalidOperationException("Faltou SSJ1 ou SSJ2 no catalogo.");
		string[] colunas = ["Base", "SSJ1", "SSJ2"];
		int altura = 116 + 184 * cortes.Length;
		var tela = Tela(1280, altura);
		try
		{
			Fundo(tela, 0, 0, 1280, altura, "101d30");
			Fundo(tela, 0, 0, 1280, 4, "ffd359");
			Legenda(tela, 0, 17, 1280, titulo, 24, "eef8ff");
			Legenda(tela, 16, 65, 210, "Corte", 20, "b9eaff");
			for (int j = 0; j < formas.Length; j++)
				Legenda(tela, 232 + 346 * j, 65, 340, colunas[j], 21, j == 0 ? "b9eaff" : "ffde69");

			for (int i = 0; i < cortes.Length; i++)
			{
				var (id, corte) = cortes[i];
				int y = 108 + 184 * i;
				Legenda(tela, 16, y + 53, 210, $"#{id:00}", 16, "81cee8");
				Legenda(tela, 16, y + 83, 210, corte, 20, "eef8ff");
				for (int j = 0; j < formas.Length; j++)
				{
					int x = 232 + 346 * j;
					Fundo(tela, x, y, 340, 174, j == 1 ? "425c75" : "3b556e");
					for (int vista = 0; vista < 2; vista++)
					{
						var v = Vestir(tela, corte);
						v.Position = new Vector2(x + 85 + 170 * vista, y + 87);
						v.Scale = new Vector2(5, 5);
						v.VestirCabeloDaForma(formas[j]);
						v.SetMotion(vista == 0 ? Facing.South : Facing.East, false);
					}
				}
			}
			using var img = await Fotografar(tela);
			string arquivo = $"user://cabelos449-450-{nome}.png";
			Provar(img.SavePng(arquivo) == Error.Ok, $"C450.FOTO. {arquivo}");
		}
		finally { tela.Free(); }
	}

	private async Task Fotos()
	{
		var bases = new List<Foto>();
		foreach (string corte in new[] { "Goku", "Female Long", "Headband" })
		{
			bases.Add(new(corte, corte));
			bases.Add(new("Preto", corte, Cor: Rgb.Preto));
			bases.Add(new("Branco", corte, Cor: Rgb.Branco));
			bases.Add(new("Violeta", corte, Cor: Escolha));
			bases.Add(new("Turquesa", corte, Cor: new Rgb(19, 205, 183)));
		}
		await Grade("bases", "Cabelos de base   /   Original e quatro cores escolhidas", bases);
		// (2026-12-20, o pedido 477) Mesma direcao e escala para comparar a troca e o pleno.
		foreach (string corte in new[] { "Goku", "Vegeta", "Headband", "Zelos", "Female Long" })
		{
			var amostras = new List<Foto>();
			foreach (bool plena in new[] { false, true })
			foreach (var (id, rotulo) in new[] { ("ssj1", "SSJ1"), ("grade2", "Grade 2"), ("grade3", "Grade 3"), ("ssj2", "SSJ2"), ("ssj3", "SSJ3") })
				amostras.Add(new Foto(plena ? rotulo + " dominado" : rotulo, corte, id, Dominada: plena));
			foreach (var (id, rotulo) in new[] { ("", "Base"), ("ssj1", "SSJ1"), ("ssj1", "SSJ1 pleno"), ("ssj2", "SSJ2"), ("ssj3", "SSJ3") })
				amostras.Add(new Foto(rotulo + " de perfil", corte, id == "" ? null : id, Dominada: rotulo == "SSJ1 pleno", Perfil: true));
			await Grade("477-" + corte.Replace(" ", "-"), "Super Saiyajin   /   " + corte, amostras);
		}
		await Grade("formas-1", "Cabelos nas formas   /   1 de 2",
		[
			new("SSJ", Id: "ssj1"), new("Grade 2", Id: "grade2"), new("Grade 3", Id: "grade3"), new("SSJ2", Id: "ssj2"), new("SSJ3", Id: "ssj3"),
			new("SSJ4", Id: "ssj4"), new("SSJ4 Full Power", Id: "ssj4_full_power"), new("SSJ4 Limit Breaker", Id: "ssj4_limit_breaker"),
			new("SSJ4 na dança", Id: "ssj4", Danca: true), new("SSJ do futuro", Id: "future_ssj"),
			new("Tipo C", Id: "c_type"), new("Lendário", Id: "legendary"), new("Deus", Id: "ssg"), new("Blue", Id: "blue"), new("Evolution", Id: "blue_evolution"),
		]);
		await Grade("formas-2", "Cabelos nas formas   /   2 de 2",
		[
			new("Deus Rosé", Id: "rose_ssg"), new("Rosé", Id: "rose"), new("Rosé 2", Id: "rose2"), new("Beast", Id: "beast"), new("Ultra Ego", Id: "ultra_ego"),
			new("Instinto Sinal", Id: "ui_sign"), new("Instinto Completo", Id: "ui_perfected"), new("Oozaru dourado", Id: "oozaru_dourado"),
			new("Primal Tipo C", Id: "primal_c_type"), new("Primal LSSJ", Id: "primal_legendary"),
			new("Primal LSSJ2", Id: "primal_legendary2"), new("Primal LSSJ3", Id: "primal_legendary3"), new("Primal LSSJ4", Id: "primal_legendary4"),
			new("Primal 4 Full Power", Id: "primal_legendary4_full_power"), new("Primal 4 Limit Breaker", Id: "primal_legendary4_limit_breaker"),
		]);
	}
}
#endif
