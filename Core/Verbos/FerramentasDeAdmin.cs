using System.Globalization;
using System.Reflection;
using System.Text.Json.Serialization;
using Jandirus.Core.Items;
using Jandirus.Core.Stats;

namespace Jandirus.Core.Verbos;

/// <summary>
/// ============================ A FICHA PELO NOME DO CAMPO (2026-11-26, o pedido 257) ============================
/// O dono: *"faca todas as opcoes de debug q sao bons ao qual adms tenham pra testar tudo do jogo e editar oq quiser"*. O `/get` le
/// e o `/set` escreve um campo SIMPLES da ficha (`Fighter`) pelo nome dele: numero (`double`, `int`, `long`) ou sim/nao (`bool`).
///
/// O QUE NAO SE ESCREVE (<see cref="Travados"/>): o que tem porta propria e quebraria por fora dela -- a vida (e a media dos
/// membros), o caido e o morto (relogios, guarda, o Outro Mundo), a velhice, o zeni do bolso (o `/zeni`), o bit de vilao (o
/// `/villain`) -- e o que nao vai pro save (`[JsonIgnore]`: o jogo recalcula a cada tique). Texto, lista e dicionario nao sao campo
/// simples: nem aparecem (o nome, a raca e a classe moram tambem no corpo).
///
/// OS DE BASE (<see cref="DeBase"/>) sao os que o jogo le e nao recalcula: tem faixa, e o `/set` recusa fora dela. Os outros campos
/// simples sao aceitos com o AVISO de que o jogo pode recalcular por cima (os derivados do `Statify` e do `PowerLevel`, os canais
/// que um buff aceso desfaz ao apagar).
/// ================================================================================================================
/// </summary>
public static class CamposDaFicha
{
	/// <summary>Um campo de base: o nome exato na ficha e a faixa que o `/set` aceita.</summary>
	public sealed record CampoDeBase(string Nome, double Min, double Max);

	/// <summary>
	/// OS CAMPOS DE BASE, com a faixa de cada um. O BP nao desce de 1 (com 0 o `Statify` e o `PowerLevel` saem cedo e a ficha congela);
	/// multiplicador nao chega a 0 (o `MaxKi` entra num logaritmo).
	/// </summary>
	public static readonly CampoDeBase[] DeBase =
	[
		new("BP", 1, 1e18), new("BPMod", 0.01, 1000), new("BPadd", 0, 1e18), new("hiddenpotential", 0, 1e18), new("UPMod", 0.01, 100),
		new("physoff", 0.01, 1e6), new("physdef", 0.01, 1e6), new("technique", 0.01, 1e6), new("speed", 0.01, 1e6),
		new("kioff", 0.01, 1e6), new("kidef", 0.01, 1e6), new("kiskill", 0.01, 1e6), new("magiskill", 0.01, 1e6),
		new("baseKi", 1, 1e12), new("KiMod", 0.01, 1000), new("Ki", 0, 1e15), new("stamina", 0, 1e9), new("CurrentNutrition", 0, 1e6),
		new("Idade", 0, 1000), new("GravMastered", 0, 1e6), new("techskill", 0, Jandirus.Core.Tech.CatalogoDeObras.TechMaximoDoDm), new("ZeniBanco", 0, 1e15),
		new("flightability", 0, 1e6), new("swimmastery", 0, 1e6), new("ResurrectedCount", 0, 1000), new("planetasDestruidos", 0, 1000),
		new("KeepsBody", 0, 1),
		// os tres do vigor tem PISO: com zero o `Statify` leva o teto do vigor a zero, a conta do ganho de treino divide zero por zero, e o
		// NaN nao sai mais (voltar o campo a 1 nao desfaz)
		new("maxstamina", 1, 1e9), new("staminagainMod", 0.01, 1000), new("satiationMod", 0.01, 1000),
	];

	/// <summary>O que o `/set` recusa sempre: tem porta propria (um comando, um verb) e por fora dela a ficha fica com duas verdades.</summary>
	public static readonly string[] Travados = ["HP", "dead", "KO", "aged_out", "IsInFight", "dashing", "isconcealed", "Zeni", "isVillain"];

	private static readonly FieldInfo[] Simples =
	[
		.. typeof(Fighter).GetFields(BindingFlags.Public | BindingFlags.Instance)
			.Where(f => f.FieldType == typeof(double) || f.FieldType == typeof(int) || f.FieldType == typeof(long) || f.FieldType == typeof(bool))
			.OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase),
	];

	/// <summary>Os nomes de todos os campos simples, em ordem -- os que o `/get` le.</summary>
	public static IEnumerable<string> Legiveis => Simples.Select(f => f.Name);

	/// <summary>Os nomes que o `/set` aceita: os de base na frente (os que valem a pena), depois o resto que nao esta travado.</summary>
	public static IEnumerable<string> Editaveis =>
		DeBase.Select(c => c.Nome).Concat(Simples.Where(PodeEscrever).Select(f => f.Name).Where(n => !Array.Exists(DeBase, c => c.Nome == n)));

	private static bool PodeEscrever(FieldInfo f) => f.GetCustomAttribute<JsonIgnoreAttribute>() == null && Array.IndexOf(Travados, f.Name) < 0;

	/// <summary>
	/// O campo com este nome, sem distinguir maiusculas: na ficha nenhum par de campos simples so difere pela caixa das letras (a
	/// `--ferramentasteste` guarda isso -- e que nenhum e `readonly`).
	/// </summary>
	private static FieldInfo? Achar(string nome) => Array.Find(Simples, f => string.Equals(f.Name, nome, StringComparison.OrdinalIgnoreCase));

	private static string Escrito(object? valor) => valor switch
	{
		bool b => b ? "sim" : "nao",
		double d => d.ToString("0.######", CultureInfo.InvariantCulture),
		_ => valor?.ToString() ?? "",
	};

	/// <summary>O nome deste campo como a ficha o escreve ("bp" e "BP"), ou nulo se ela nao tem campo simples com esse nome.</summary>
	public static string? NomeDe(string campo) => Achar(campo.Trim())?.Name;

	/// <summary>O valor de um campo, como texto ("BP = 1500000"). Nulo = a ficha nao tem campo simples com esse nome.</summary>
	public static string? Ler(Fighter f, string campo) => Achar(campo.Trim()) is { } fi ? $"{fi.Name} = {Escrito(fi.GetValue(f))}" : null;

	/// <summary>
	/// ESCREVE UM CAMPO. Devolve o MOTIVO de nao ter escrito (e nada muda), ou nulo -- e ai o <paramref name="dito"/> conta o que
	/// mudou ("BP: 100 -> 5000"), com o aviso de que o jogo pode recalcular por cima se o campo nao e de base, e o
	/// <paramref name="nome"/> e o do campo como a ficha o escreve. O numero aceita virgula ou ponto; o sim/nao aceita sim, nao, true,
	/// false, 1 e 0.
	/// </summary>
	public static string? Por(Fighter f, string campo, string valor, out string dito, out string nome)
	{
		dito = nome = "";
		if (Achar(campo.Trim()) is not { } fi) return $"a ficha nao tem o campo '{campo.Trim()}'.";
		if (!PodeEscrever(fi)) return $"o campo {fi.Name} nao se escreve por aqui: ele tem porta propria (um comando ou um verb) ou nao vai pro save.";

		string texto = valor.Trim().Replace(',', '.');
		double numero;
		if (fi.FieldType == typeof(bool))
		{
			if (texto.ToLowerInvariant() is "sim" or "true" or "1") numero = 1;
			else if (texto.ToLowerInvariant() is "nao" or "false" or "0") numero = 0;
			else return $"{fi.Name} e sim ou nao.";
		}
		else if (!double.TryParse(texto, NumberStyles.Float, CultureInfo.InvariantCulture, out numero) || !double.IsFinite(numero))
			return $"'{valor.Trim()}' nao e numero.";

		CampoDeBase? faixa = Array.Find(DeBase, c => c.Nome == fi.Name);
		if (faixa != null && (numero < faixa.Min || numero > faixa.Max))
			return $"{fi.Name} fica entre {Escrito(faixa.Min)} e {Escrito(faixa.Max)}.";
		// o campo inteiro: sem parte quebrada, e dentro do que o tipo guarda (o `long` -- um instante em milissegundos -- vai ate onde o
		// `double` ainda conta de um em um)
		double teto = fi.FieldType == typeof(int) ? int.MaxValue : 9e15;
		if (fi.FieldType != typeof(double) && fi.FieldType != typeof(bool) && (numero != Math.Floor(numero) || Math.Abs(numero) > teto))
			return $"{fi.Name} e numero inteiro (ate {Escrito(teto)}).";

		string antes = Escrito(fi.GetValue(f));
		// (cada ramo ja como `object`: juntos num `?:` so, o inteiro viraria `double` -- e o campo `int` nao aceita um `double` na caixa)
		object novo = fi.FieldType == typeof(bool) ? numero != 0
					: fi.FieldType == typeof(int) ? (object)(int)numero
					: fi.FieldType == typeof(long) ? (object)(long)numero
					: (object)numero;
		fi.SetValue(f, novo);
		// (2026-12-15, o pedido 401) A edicao no teto nao deixa XP guardado nem informa um valor que a ficha descartou.
		if (fi.Name is nameof(Fighter.techskill) or nameof(Fighter.techXp))
		{
			f.NormalizarTecnologia();
			novo = fi.GetValue(f)!;
		}
		nome = fi.Name;
		dito = $"{fi.Name}: {antes} -> {Escrito(novo)}" + (faixa == null ? " (este campo nao e de base: o jogo pode recalcular por cima)" : "");
		return null;
	}
}

/// <summary>
/// (pedido 257) OS LUGARES A QUE O ADMIN VAI PELO NOME (`/planet`): as zonas pre-feitas em que se joga. De fora as que tem regra de
/// entrada propria (a Sala do Tempo, a mente, a prisao da Patrulha, o mundo divino) e as que nao sao lugar de jogo.
/// </summary>
public static class LugaresDoAdmin
{
	public static readonly string[] Todos =
	[
		"Earth", "Namek", "Vegeta", "Icer", "Arconia", "Arlia", "Makyo_Star", "Desert", "Hera", "Lookout", "Big_Geti_Star",
		"Small_Space_Station", "Large_Space_Station", "Afterlife", "Heaven", "Hell",
	];

	/// <summary>O nome CANONICO de um lugar da lista (a chave da zona distingue maiusculas: "earth" seria uma zona fantasma), ou nulo.</summary>
	public static string? Achar(string nome) => Array.Find(Todos, l => string.Equals(l, nome.Trim(), StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// (pedido 257) OS ITENS DO ADMIN (`/giveitem`). O item aposentado nao se da porque o catalogo nao o conhece mais (medido na
/// `--ferramentasteste`; o "Staff" de hoje e o cajado da magia, outro item).
/// </summary>
public static class ItensDoAdmin
{
	/// <summary>
	/// Os itens que o chat SUGERE, com o id e o nome de cada um: os das duas listas do catalogo -- os escritos a mao e as obras. (Um id
	/// pode estar nas duas: sai uma vez.)
	/// </summary>
	public static IEnumerable<ItemDef> Todos =>
		CatalogoDeItens.Todos.Select(i => i.Id).Concat(CatalogoDeItens.Obras?.Todas.Select(c => c.Id) ?? [])
			.Distinct(StringComparer.OrdinalIgnoreCase).Select(CatalogoDeItens.Get).OfType<ItemDef>();

	/// <summary>
	/// O item deste id (sem distinguir maiusculas), SE ELE SE DA: o que o catalogo conhece -- os das duas listas e os que so se fabricam
	/// (o pente e a tinta da bancada de criacao) --, MENOS A ESFERA DO DRAGAO. O catalogo monta a ficha dela pelo id (o slot da mochila
	/// e desenhado assim), mas ela mora no set: na mochila seria uma pilha falsa, e o espaco dela la e derivado.
	/// </summary>
	public static ItemDef? Achar(string id) =>
		CatalogoDeItens.Get(id.Trim()) is { } item && Jandirus.Core.Magic.EsferaNaMochila.Ler(item.Id) == null ? item : null;
}
