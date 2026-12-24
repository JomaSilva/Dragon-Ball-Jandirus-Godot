using System.Globalization;
using System.Text.Json;
using Godot;

namespace Jandirus.Client;

// (2026-12-18, o pedido 449) Toda folha de cabelo passa pela mesma porta, inclusive as miniaturas que nao usam o shader do personagem.
// A tabela recupera os tons originais antes da tinta da forma. O cinza separado deixa os adornos fora da escolha de cor do jogador.
internal static class Cabelos449
{
	private const string Pasta = "res://Assets/Sprites/Hair/";
	private const string Neutras = "res://Assets/Sprites/Cabelos449/";
	private const string Arquivo = "res://Assets/Data/cabelos449.json";

	private readonly record struct Tom(byte R, byte G, byte B, bool Adorno);
	private sealed record Receita(string Png, string Folha, Tom?[] Tons);
	private sealed record Par(Texture2D Colorida, Texture2D? Mascara);
	private static readonly Dictionary<string, Par?> Cache = new(StringComparer.OrdinalIgnoreCase);
	private static Dictionary<string, Receita>? _receitas;
	private static Dictionary<string, Receita> Receitas => _receitas ??= Ler();
	internal static IEnumerable<string> Caminhos => Receitas.Keys;

	// (2026-12-18, o pedido 450) Somente SSJ1, seu grau dominado e SSJ2 usam estas silhuetas.
	// Blue, Rose, Beast e outras formas compartilham os sufixos, mas continuam com as folhas anteriores.
	private const string Novas = Neutras + "SSJ450/";
	private static bool CorteBase(string? caminho) =>
		caminho is Neutras + "Hair_Zelos.png" or Neutras + "HairShaggy.png" or Neutras + "BlackSSJhair.png";

	internal static bool Dourada(string? caminho) => caminho?.StartsWith(Novas, StringComparison.Ordinal) == true || CorteBase(caminho);

	internal static string? DaForma(string? cabelo, string sufixo, Jandirus.Core.Forms.FormaDef? forma)
	{
		if (string.IsNullOrEmpty(cabelo) || forma == null || Cabelos480.Novo(cabelo)) return null;
		bool primeiro = forma.Id == "ssj1" && sufixo is "SSj" or Jandirus.Core.Forms.Catalogo.SufixoDoSuperSaiyajinPleno;
		if (!primeiro && !(forma.Id == "ssj2" && sufixo == "SSj2")) return null;
		string corte = cabelo.GetFile().GetBaseName();
		string png = Novas + corte + (primeiro ? "SSj.png" : "SSj2.png");
		if (Receitas.TryGetValue(png, out var receita)) return receita.Folha;
		string original = Neutras + corte + ".png";
		return primeiro && CorteBase(original) && Jandirus.Core.Forms.Catalogo.CorDoCabeloSemArte(forma) != null ? original : null;
	}

	// (2026-12-18, o pedido 450) Zelos, Shaggy e Super conservam o recorte da base. No Super os fios
	// escuros internos ganham luz, sem atravessar o contorno ou ler o quadro vizinho.
	private static int NivelDourado(byte[] pixels, int i, int largura, bool super)
	{
		if (pixels[i] >= 78) return pixels[i] < 156 ? 131 : pixels[i] < 227 ? 192 : 249;
		if (!super) return 42;
		int x = i / 4 % largura % 32, y = i / 4 / largura % 32;
		bool Dentro(int dx, int dy) => (uint)(x + dx) < 32 && (uint)(y + dy) < 32 && pixels[i + 4 * (dx + largura * dy) + 3] != 0;
		if (!Dentro(-1, 0) || !Dentro(1, 0) || !Dentro(0, -1) || !Dentro(0, 1)) return 42;
		return Dentro(0, -2) && Dentro(-2, 0) ? 131 : 192;
	}

	// (2026-12-18, o pedido 450) As 71 folhas foram desenhadas na grade de 62 poses da mesma animacao.
	// Copiar regioes e tempos uma vez por corte, sem trocar o atlas de quem esta usando o modelo.
	internal static SpriteFrames? MontarForma(string caminho)
	{
		string baseDoCorte = caminho.GetFile().GetBaseName();
		string modelo = CorteBase(caminho) ? baseDoCorte : "SSJ Hairs/Hair_VegetaSSj";
		var fonte = FolhasPresas.Carregar(Pasta + modelo + ".tres");
		if (fonte == null || DisplayServer.GetName() == "headless") return fonte;
		if (De(caminho) is not { } par) return null;
		return CopiarQuadros(fonte, par.Colorida, caminho);
	}

	// (2026-12-20, o pedido 477) A mesma folha pode servir ao SSJ comum, ao pleno e ao Blue ao mesmo tempo.
	// Outra textura, recortes e tempos iguais. Nao substituir o atlas da cache das outras formas.
	private static SpriteFrames CopiarQuadros(SpriteFrames fonte, Texture2D atlas, string caminho)
	{
		var folha = new SpriteFrames();
		folha.RemoveAnimation("default");
		foreach (string nome in fonte.GetAnimationNames())
		{
			using var anim = new StringName(nome);
			folha.AddAnimation(anim);
			folha.SetAnimationSpeed(anim, fonte.GetAnimationSpeed(anim));
			folha.SetAnimationLoopMode(anim, fonte.GetAnimationLoopMode(anim));
			for (int i = 0; i < fonte.GetFrameCount(anim); i++)
			{
				var q = (AtlasTexture)fonte.GetFrameTexture(anim, i);
				var quadro = new AtlasTexture { Atlas = atlas, Region = q.Region, Margin = q.Margin, FilterClip = q.FilterClip };
				folha.AddFrame(anim, quadro, fonte.GetFrameDuration(anim, i));
			}
		}
		folha.SetPathCache(caminho);
		return folha;
	}

	private static Dictionary<string, Receita> Ler()
	{
		var receitas = new Dictionary<string, Receita>(StringComparer.OrdinalIgnoreCase);
		try
		{
			using var mapa = JsonDocument.Parse(Godot.FileAccess.GetFileAsString(Arquivo));
			foreach (var item in mapa.RootElement.EnumerateObject())
			{
				var tons = new Tom?[256];
				foreach (var entrada in item.Value.EnumerateObject())
				{
					string hex = entrada.Value.GetString() ?? "";
					bool adorno = hex.StartsWith('!');
					if (adorno) hex = hex[1..];
					if (!byte.TryParse(entrada.Name, out byte i) || tons[i] != null || hex.Length != 6
						|| !uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint rgb))
						throw new FormatException($"Tom invalido em {item.Name}: {entrada.Name}");
					tons[i] = new Tom((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, adorno);
				}
				string folha = item.Name.StartsWith("SSJ450/", StringComparison.Ordinal)
					? Neutras + item.Name : Pasta + item.Name.GetBaseName() + ".tres";
				receitas.Add(folha, new Receita(item.Name, folha, tons));
			}
		}
		catch (Exception erro) when (erro is JsonException or FormatException or InvalidOperationException or ArgumentException)
		{
			GD.PushError($"[cabelos] {Arquivo}: {erro.Message}");
		}
		return receitas;
	}

	// (2026-12-18, o pedido 449) A busca por sufixo pode pedir SSj para um arquivo SSJ. O pacote exportado distingue os dois.
	// Preservar os nomes logicos das fichas e da tabela de sobrancelhas, usando a grafia do disco ao consultar ou abrir o arquivo.
	internal static string NomeDaFolha(string caminho) =>
		caminho.StartsWith(Pasta, StringComparison.OrdinalIgnoreCase) && Receitas.TryGetValue(caminho, out var r) ? r.Folha : caminho;

	private static Image? LerImagem(string caminho)
	{
		if (ResourceLoader.Exists(caminho) && ResourceLoader.Load<Texture2D>(caminho)?.GetImage() is { } pronta)
			return pronta;

		// (2026-12-18, o pedido 449) A bancada tambem roda antes de a primeira importacao do editor gerar as texturas.
		if (!Godot.FileAccess.FileExists(caminho)) return null;
		var bruta = new Image();
		if (bruta.LoadPngFromBuffer(Godot.FileAccess.GetFileAsBytes(caminho)) == Error.Ok) return bruta;
		bruta.Dispose();
		return null;
	}

	private static Par? Falha(string png, string motivo)
	{
		GD.PushError($"[cabelos] {png}: {motivo}");
		return null;
	}

	// (2026-12-20, o pedido 477) Tons medidos na referencia do dono: contorno, sombra, ouro e brilho.
	private static readonly Tom Contorno477 = new(173, 91, 41, false);
	private static readonly Tom Sombra477 = new(255, 147, 66, false);
	private static readonly Tom Ouro477 = new(255, 222, 36, false);
	private static readonly Tom Luz477 = new(255, 239, 149, false);
	internal static Vector3 OuroDaCauda480 => new Vector3(Ouro477.R, Ouro477.G, Ouro477.B) / 255f;
	internal static Vector3 Sobrancelha477 => new Vector3(Contorno477.R, Contorno477.G, Contorno477.B) / 255f;
	private static readonly Dictionary<string, SpriteFrames> Cortes477 = new(StringComparer.OrdinalIgnoreCase);

	private static Tom Aquecer477(Tom tom, int nivel)
	{
		// Os pontos verdes e turquesa das folhas antigas nao sao mechas. Lacos e faixas tem marca propria.
		if (tom.Adorno || tom.G > tom.R + 30) return tom;
		// A mesma cor ocupa niveis diferentes na paleta de Caulifla, na de Goku e nas folhas do 450.
		if (tom is { R: 148, G: 140, B: 8 }) return Contorno477;
		if (tom is { R: 198, G: 181, B: 8 }) return Sombra477;
		if (tom is { R: 247, G: 222, B: 41 }) return Ouro477;
		if (tom is { R: 247, G: 239, B: 148 }) return Luz477;
		return nivel switch
		{
			<= 110 => Contorno477,
			< 174 => Sombra477,
			< 227 => Ouro477,
			_ => Luz477
		};
	}


	internal static Vector3 SombraPlena480 => new Vector3(148, 140, 8) / 255f;

	internal static SpriteFrames ComOuro477(string caminho, SpriteFrames fonte)
	{
		if (Cortes477.TryGetValue(caminho, out var pronta)) return pronta;
		if (DisplayServer.GetName() == "headless") return fonte;
		if (ReceitaDe(caminho) is not { } receita || Montar(receita, true) is not { } par) return fonte;
		return Cortes477[caminho] = CopiarQuadros(fonte, par.Colorida, caminho);
	}

	private static Par? Montar(Receita receita, bool aquecer = false)
	{
		string caminho = Neutras + receita.Png;
		using var img = LerImagem(caminho);
		if (img == null || img.IsEmpty()) return Falha(caminho, "folha em cinza ausente ou vazia");
		if (img.IsCompressed() && img.Decompress() != Error.Ok) return Falha(caminho, "textura comprimida ilegivel");
		if (img.HasMipmaps()) img.ClearMipmaps();
		if (img.GetFormat() != Image.Format.Rgba8) img.Convert(Image.Format.Rgba8);

		int w = img.GetWidth(), h = img.GetHeight();
		byte[] dados = img.GetData();
		byte[]? mascara = null;
		bool baseDourada = CorteBase(receita.Folha), super = receita.Png == "BlackSSJhair.png";
		for (int i = 0; i < dados.Length; i += 4)
		{
			if (dados[i + 3] == 0) continue;
			byte nivel = dados[i];
			int luz = baseDourada ? NivelDourado(dados, i, w, super) : nivel;
			if (nivel != dados[i + 1] || nivel != dados[i + 2] || receita.Tons[luz] is not { } tom)
				return Falha(caminho, $"pixel sem receita em {i / 4 % w},{i / 4 / w}");
			if (aquecer) tom = Aquecer477(tom, luz);
			else if (tom.Adorno)
			{
				mascara ??= img.GetData();
				mascara[i + 3] = 0;
			}
			dados[i] = tom.R;
			dados[i + 1] = tom.G;
			dados[i + 2] = tom.B;
		}

		using var colorida = Image.CreateFromData(w, h, false, Image.Format.Rgba8, dados);
		if (mascara != null) img.SetData(w, h, false, Image.Format.Rgba8, mascara);
		var arte = ImageTexture.CreateFromImage(colorida);
		// (2026-12-18, o pedido 449) O retrato reconhece a folha pelo caminho. Nao tomar o lugar da PNG original no ResourceLoader.
		arte.SetPathCache(Dourada(receita.Folha) ? caminho : Pasta + receita.Png);
		if (aquecer) return new Par(arte, null);
		var cinza = ImageTexture.CreateFromImage(img);
		cinza.SetPathCache(caminho);
		return new Par(arte, cinza);
	}

	private static Par? De(string caminho)
	{
		if (string.IsNullOrEmpty(caminho) || !(caminho.StartsWith(Pasta, StringComparison.OrdinalIgnoreCase) || Dourada(caminho))) return null;
		if (Cache.TryGetValue(caminho, out var par)) return par;
		if (DisplayServer.GetName() == "headless") return null;
		return Cache[caminho] = ReceitaDe(caminho) is { } receita ? Montar(receita) : Falha(caminho, "falta a paleta");
	}

	private static Receita? ReceitaDe(string caminho)
	{
		if (CorteBase(caminho))
		{
			string png = caminho.GetFile();
			if (!Receitas.TryGetValue(Novas + png.GetBaseName() + "SSj2.png", out var paleta)) return null;
			return new Receita(png, caminho, paleta.Tons);
		}
		return Receitas.GetValueOrDefault(caminho);
	}

	internal static Texture2D? Cinza(string caminhoTres) =>
		Cabelos480.Novo(caminhoTres) ? Cabelos480.Mascara(caminhoTres) : De(caminhoTres)?.Mascara;

	// (2026-12-18, o pedido 449) Conservar os AtlasTexture, suas regioes e todos os tempos. Trocar so a textura compartilhada.
	internal static void Aplicar(string caminho, SpriteFrames folha)
	{
		if (De(caminho) is not { } par) return;
		var quadros = new HashSet<AtlasTexture>();
		foreach (string nome in folha.GetAnimationNames())
		{
			using var anim = new StringName(nome);
			int n = folha.GetFrameCount(anim);
			for (int i = 0; i < n; i++)
			{
				if (folha.GetFrameTexture(anim, i) is not AtlasTexture q || q.Atlas == null || q.Atlas.GetSize() != par.Colorida.GetSize())
				{
					GD.PushError($"[cabelos] {caminho}: quadro incompativel em {anim} {i}");
					return;
				}
				quadros.Add(q);
			}
		}
		foreach (AtlasTexture quadro in quadros) quadro.Atlas = par.Colorida;
	}

	internal static bool Aplicada(SpriteFrames folha)
	{
		if (!Cache.TryGetValue(folha.ResourcePath, out var par) || par == null) return false;
		int total = 0;
		foreach (string nome in folha.GetAnimationNames())
		{
			using var anim = new StringName(nome);
			int n = folha.GetFrameCount(anim);
			for (int i = 0; i < n; i++)
			{
				if (folha.GetFrameTexture(anim, i) is not AtlasTexture q || q.Atlas != par.Colorida) return false;
				total++;
			}
		}
		return total > 0;
	}
}
