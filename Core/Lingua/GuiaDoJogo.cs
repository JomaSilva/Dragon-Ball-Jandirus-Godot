using System.Text.Json;

namespace Jandirus.Core.Lingua;

// (2026-12-14, o pedido 376) A ordem do arquivo e a de leitura. Os nomes das teclas so entram na hora de mostrar o texto.
public sealed record TextoDoGuia(string Molde, string[] Teclas);
public sealed record ParteDoGuia(string Titulo, string Raca, string[] Fontes, TextoDoGuia[] Textos);
public sealed record SecaoDoGuia(string Id, string Titulo, string Resumo, ParteDoGuia[] Partes);

public sealed class GuiaDoJogo
{
	public string Abertura { get; }
	public SecaoDoGuia[] Secoes { get; }
	public string[] FormasCitadas { get; }

	private readonly string[] _teclas;

	private GuiaDoJogo(string abertura, SecaoDoGuia[] secoes, string[] formasCitadas)
	{
		Abertura = abertura;
		Secoes = secoes;
		FormasCitadas = formasCitadas;

		// A assinatura do menu pergunta a cada ficha. Basta consultar uma vez cada acao, mesmo que apareca em varias secoes.
		_teclas = secoes.SelectMany(s => s.Partes).SelectMany(p => p.Textos).SelectMany(t => t.Teclas).Distinct().ToArray();
	}

	public static GuiaDoJogo Parse(string json)
	{
		using JsonDocument doc = JsonDocument.Parse(json);
		JsonElement raiz = doc.RootElement;
		SecaoDoGuia[] secoes = raiz.TryGetProperty("secoes", out JsonElement lista) && lista.ValueKind == JsonValueKind.Array
			? lista.EnumerateArray().Select(LerSecao).ToArray() : [];
		return new GuiaDoJogo(Campo(raiz, "abertura"), secoes, Lista(raiz, "formas_citadas", Letras));
	}

	private static string Letras(JsonElement valor) => valor.ValueKind == JsonValueKind.String ? valor.GetString() ?? "" : "";

	private static string Campo(JsonElement pai, string nome) =>
		pai.TryGetProperty(nome, out JsonElement valor) ? Letras(valor) : "";

	private static T[] Lista<T>(JsonElement pai, string nome, Func<JsonElement, T> ler) =>
		pai.TryGetProperty(nome, out JsonElement valor) && valor.ValueKind == JsonValueKind.Array
			? valor.EnumerateArray().Select(ler).ToArray() : [];

	private static SecaoDoGuia LerSecao(JsonElement s) =>
		new(Campo(s, "id"), Campo(s, "titulo"), Campo(s, "resumo"), Lista(s, "partes", LerParte));

	private static ParteDoGuia LerParte(JsonElement p) =>
		new(Campo(p, "titulo"), Campo(p, "raca"), Lista(p, "fontes", Letras), Lista(p, "textos", LerTexto));

	private static TextoDoGuia LerTexto(JsonElement t) =>
		t.ValueKind == JsonValueKind.Object ? new(Campo(t, "texto"), Lista(t, "teclas", Letras)) : new(Letras(t), []);

	/// <summary>So o que precisa de traducao. A chave de um paragrafo com tecla e o molde, antes de preencher os buracos.</summary>
	public IEnumerable<string> Textos()
	{
		yield return Abertura;
		foreach (SecaoDoGuia secao in Secoes)
		{
			yield return secao.Titulo;
			yield return secao.Resumo;
			foreach (ParteDoGuia parte in secao.Partes)
			{
				yield return parte.Titulo;
				foreach (TextoDoGuia texto in parte.Textos) yield return texto.Molde;
			}
		}
	}

	public IEnumerable<string> TeclasCitadas() => _teclas;

	public static string Montado(TextoDoGuia t, Func<string, string> nomeDaTecla)
	{
		string texto = t.Molde;
		for (int i = 0; i < t.Teclas.Length; i++)
			texto = texto.Replace("{" + i + "}", nomeDaTecla(t.Teclas[i]), StringComparison.Ordinal);
		return texto;
	}
}
