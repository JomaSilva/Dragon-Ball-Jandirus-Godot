using System.Globalization;
using System.Text.Json;
using Godot;
using Jandirus.Core.Appearance;

namespace Jandirus.Client;

// (2026-12-21, o pedido 480) Quadros de Generations alinhados pelos pes. As folhas altas conservam oito pixels de folga acima da celula. A
// troca da idade nao muda a ficha.
// (2026-12-22, o pedido 481) TODO CABELO QUE UM CORPO NOVO VESTE SAI DAQUI, tambem o corte que o Generations nao tem: ele ganhou folha na
// cabeca nova, com o desenho de sempre e as mesmas poses. O PNG e cinza e cabelos.json diz, por chave, a cor, a luz que recebe a tinta do
// jogador (vazia no laco e na faixa) e o tom do Super Saiyajin dourado. Ha tres pastas: Adulto, Jovem e Corpo antigo, esta com os cortes novos
// na cabeca das racas que conservam o desenho de antes.
internal static class Cabelos480
{
	private const string Pasta = Cortes480.Pasta;
	private const string Adulto = "Adulto/", Jovem = "Jovem/", CorpoAntigo = "Corpo antigo/";
	internal static bool Novo(string? caminho) => caminho?.StartsWith(Pasta, StringComparison.Ordinal) == true;

	/// <summary>O que uma folha de cabelo pode mostrar: a arte, o dourado quente, o dourado de quem dominou o SSJ1, ou so a luz (a fusao que pinta por cima).</summary>
	internal enum Plano { Arte, Ouro, Dominio, Luz }

	private readonly record struct Tom(byte Chave, int Cor, int Luz, int Ouro);
	private sealed record Tabela(int CorDaArte, Tom[] Tons);

	// Corte do jogo -> [base, SSJ, SSJ2, SSJ3] no Generations. Vazio = o grau que ele nao tem, e a folha de sempre continua a mandar.
	private static readonly Dictionary<string, string[]> Cortes;
	// Toda folha antiga que um corpo novo ainda pode pedir -> o nome da folha na cabeca nova.
	private static readonly Dictionary<string, string> Folhas;
	private static readonly Dictionary<string, Tabela> Cores = new(StringComparer.Ordinal);
	private static readonly Dictionary<string, double[][]> PosesAntigas = Geracoes480.Ler<Dictionary<string, double[][]>>("poses_corpo_antigo");

	static Cabelos480()
	{
		using var doc = JsonDocument.Parse(Godot.FileAccess.GetFileAsString(Geracoes480.Pasta + "cabelos.json"));
		Cortes = doc.RootElement.GetProperty("cortes").Deserialize<Dictionary<string, string[]>>()!;
		// Sem maiuscula nem minuscula: rodando da pasta no Windows, o resolvedor das formas acha "Hair_CloudSSJ.tres" pedindo "Hair_CloudSSj.tres".
		Folhas = new(doc.RootElement.GetProperty("folhas").Deserialize<Dictionary<string, string>>()!, StringComparer.OrdinalIgnoreCase);
		static int Hex(string s) => int.Parse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
		foreach (var folha in doc.RootElement.GetProperty("cores").EnumerateObject())
		{
			int arte = 0;
			var tons = new List<Tom>();
			foreach (var t in folha.Value.EnumerateObject())
			{
				if (t.Name == "tom") { arte = Hex(t.Value.GetString()!); continue; }
				string[] p = t.Value.GetString()!.Split('/');
				tons.Add(new Tom(byte.Parse(t.Name, CultureInfo.InvariantCulture), Hex(p[0]), p[1].Length == 0 ? -1 : int.Parse(p[1], CultureInfo.InvariantCulture),
					Hex(p[2])));
			}
			Cores.Add(folha.Name, new Tabela(arte, [.. tons]));
		}
	}

	internal static IEnumerable<string> Nomes => Cores.Keys;
	internal static IEnumerable<string> CortesDoJogo => Cortes.Keys;
	internal static IEnumerable<KeyValuePair<string, string>> FolhasDoJogo => Folhas;

	private static string Caminho(string nome) => Pasta + Adulto + nome + ".png";
	private static string Nome(string caminho) => caminho.GetFile().GetBaseName();

	/// <summary>A folha que a cabeca deste corpo veste: a nova na idade dele, ou a de Corpo antigo quando ele conserva o desenho de antes.</summary>
	internal static string Encaixar(string caminho, bool corpoNovo, bool jovem)
	{
		string? nome = Novo(caminho) ? Nome(caminho) : Folhas.GetValueOrDefault(caminho);
		if (nome == null || (!corpoNovo && !Novo(caminho))) return caminho;
		// O cabelo do SSJ4 e um so nas duas idades: a forma nunca e jovem.
		string pasta = !corpoNovo ? CorpoAntigo : jovem && Cores.ContainsKey(Jovem + nome) ? Jovem : Adulto;
		return Pasta + pasta + nome + ".png";
	}

	/// <summary>A folha do Generations pra esta forma, ou nulo quando o corte nao tem esse grau.</summary>
	internal static string? Variante(string? caminho, string sufixo)
	{
		int grau = sufixo switch { "SSj" or "SSjFP" => 1, "SSj2" or "USSj" or "LSSj" => 2, "SSj3" => 3, _ => 0 };
		return grau > 0 && caminho != null && Cortes.TryGetValue(caminho, out var graus) && graus[grau].Length > 0 ? Caminho(graus[grau]) : null;
	}

	// As formas universais, o SSJ3 sem folha e as formas sem sufixo conservam o resolvedor habitual.
	internal static string? DaForma(string caminho, string sufixo)
	{
		if (!Novo(caminho)) return null;
		string nome = Nome(caminho);
		if (sufixo is "SSj2" or "USSj" or "LSSj" && Cores.ContainsKey(Adulto + nome + "_SSj2")) return Caminho(nome + "_SSj2");
		return sufixo is "SSj" or "SSjFP" or "SSj2" or "USSj" or "LSSj" && Cores.ContainsKey(Adulto + nome + "_SSj") ? Caminho(nome + "_SSj") : null;
	}

	// O corte do corpo antigo tem as cores do adulto.
	private static Tabela? CoresDe(string caminho) =>
		Novo(caminho) ? Cores.GetValueOrDefault(caminho[Pasta.Length..].GetBaseName()) ?? Cores.GetValueOrDefault(Adulto + Nome(caminho)) : null;

	internal static string Png(string caminho) => "Cabelos/" + caminho[Pasta.Length..].GetBaseName();

	/// <summary>As cores da arte por chave de cinza, ou nulo quando o caminho nao e de um corte novo.</summary>
	internal static uint[]? CoresDaArte(string caminho)
	{
		if (CoresDe(caminho) is not { } tabela) return null;
		var cores = new uint[256];
		foreach (var t in tabela.Tons) cores[t.Chave] = Geracoes480.Tinta(new Rgb((byte)(t.Cor >> 16), (byte)(t.Cor >> 8), (byte)t.Cor));
		return cores;
	}

	/// <summary>(2026-12-23, o pedido 481) A folha ja foi desenhada no ouro quente do Super Saiyajin, com a sombra laranja?</summary>
	internal static bool JaVemQuente(string caminho) =>
		CoresDe(caminho) is { } t && Array.Exists(t.Tons, x => x.Cor == 0xff9342) && Array.Exists(t.Tons, x => x.Cor == 0xffde24);

	/// <summary>Cor mais frequente da arte, antes da tinta (0..1).</summary>
	internal static Vector3? CorDaArte(string caminho) =>
		CoresDe(caminho) is { } t ? new Vector3(t.CorDaArte >> 16, (t.CorDaArte >> 8) & 255, t.CorDaArte & 255) / 255f : null;

	// (2026-12-21, o pedido 480) Algumas folhas do Generations ja vem com o dourado quente gravado. A maestria restaura a paleta do SSJ1. Adornos
	// e a arte ja amarela da fusao ficam intactos.
	private static int Dominado(int cor)
	{
		int r = cor >> 16, g = (cor >> 8) & 255, b = cor & 255;
		if (r < 150 || g < 65 || r <= g || g <= b || cor == 0xc6b508 || (r == 247 && (g == 222 || g == 239))) return cor;
		return g switch { <= 107 => 0x948c08, <= 167 => 0xc6b508, <= 225 => 0xf7de29, _ => 0xf7ef94 };
	}

	private static Func<RefCounted> Montar(string caminho, Tabela tabela, Plano plano) => () =>
	{
		var cores = new uint[256];
		foreach (var t in tabela.Tons)
		{
			int cor = plano switch
			{
				Plano.Ouro => t.Ouro,
				Plano.Dominio => Dominado(t.Cor),
				Plano.Luz => t.Luz * 0x010101,      // o adorno (-1) nao entra: quem pinta por cima so mexe no fio
				_ => t.Cor
			};
			if (plano != Plano.Luz || t.Luz >= 0) cores[t.Chave] = Geracoes480.Tinta(new Rgb((byte)(cor >> 16), (byte)(cor >> 8), (byte)cor));
		}
		using var img = Geracoes480.Colorir(Png(caminho), cores);
		var tex = Geracoes480.NaPlaca(img);
		tex.SetPathCache(plano == Plano.Arte ? caminho : caminho + "|" + plano);
		return caminho.StartsWith(Pasta + CorpoAntigo, StringComparison.Ordinal)
			? Geracoes480.Quadros(tex, caminho, PosesAntigas, 8, 40) : Geracoes480.Quadros(tex, caminho, Geracoes480.Poses, 16, 40);
	};

	internal static SpriteFrames? Folha(string caminho, Plano plano = Plano.Arte) =>
		CoresDe(caminho) is { } t ? Geracoes480.Pegar<SpriteFrames>("cabelo " + plano + " " + caminho, Montar(caminho, t, plano)) : null;

	internal static bool Adiantar(string caminho, Plano plano = Plano.Arte)
	{
		if (CoresDe(caminho) is not { } t) return false;
		Geracoes480.Encomendar("cabelo " + plano + " " + caminho, Montar(caminho, t, plano));
		return true;
	}

	/// <summary>A luz do fio, com o adorno de fora: e nela que entra a cor que o jogador escolheu.</summary>
	internal static Texture2D? Mascara(string caminho) =>
		CoresDe(caminho) is { } t ? Geracoes480.Pegar<ImageTexture>("luz " + caminho, MontarLuz(caminho, t)) : null;

	/// <summary>
	/// (2026-12-23, o pedido 481) A luz pedida antes da hora, pra quem tem cor de cabelo escolhida. Sem isto ela era montada na thread principal, no
	/// quadro em que o corpo nascia, uma vez por corte e por idade.
	/// </summary>
	internal static void AdiantarMascara(string caminho)
	{
		if (!Geracoes480.MapaForaDoPedidoDeTeste && CoresDe(caminho) is { } t) Geracoes480.Encomendar("luz " + caminho, MontarLuz(caminho, t));
	}

	private static Func<RefCounted> MontarLuz(string caminho, Tabela tabela) => () =>
	{
		var pares = new ushort[256];
		foreach (var t in tabela.Tons) if (t.Luz >= 0) pares[t.Chave] = (ushort)(t.Luz | 0xFF00);
		using var img = Geracoes480.Mapear("Cabelos/" + caminho[Pasta.Length..].GetBaseName(), pares);
		return Geracoes480.NaPlaca(img);
	};
}
