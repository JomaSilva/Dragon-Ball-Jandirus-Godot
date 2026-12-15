using System.Text.Json;

namespace Jandirus.Core.Races;

/// <summary>
/// Carrega os prototipos raciais do `races.json` que o Tools/AssetPipeline extraiu do DM.
///
/// Usa System.Text.Json (que e da BCL do net8.0, entao o Core continua sem dependencia
/// externa). Cliente e servidor carregam o MESMO arquivo: um personagem gerado numa ponta
/// e reproduzivel na outra, que e o que a validacao de "cliente calcula, servidor valida"
/// precisa quando a criacao de personagem entrar na conta.
/// </summary>
public sealed class RaceCatalog
{
	private readonly Dictionary<string, RaceProto> _protos = new(StringComparer.OrdinalIgnoreCase);

	public IReadOnlyDictionary<string, RaceProto> Protos => _protos;
	public int Count => _protos.Count;

	public RaceProto? Get(string nome) => _protos.GetValueOrDefault(nome);

	/// <summary>
	/// (2026-11-02, o pedido 227) UMA RACA QUE NAO ESTA NO ARQUIVO: a raca procedural de um mundo com civilizacao (`RacaProcedural.Proto`),
	/// posta pelo servidor quando o mundo dela nasce. Quem ja esta no catalogo nao e trocado.
	/// </summary>
	public void Registrar(RaceProto p)
	{
		if (p.Name.Length > 0) _protos.TryAdd(p.Name, p);
	}

	/// <summary>
	/// DE ONDE SAEM OS NUMEROS DESTE CORPO. O meio-Saiyajin nao tem prototipo: a raca gravada e
	/// <c>Halfbreed</c>, e o corpo e o do Saiyajin. As linhagens New Generation, Future Lineage e
	/// Prodigial moram na entrada do Saiyajin por isso.
	/// </summary>
	public static string ProtoDoCorpo(string raca) =>
		raca.Equals("Halfbreed", StringComparison.OrdinalIgnoreCase)
		|| raca.Equals("Half-Saiyan", StringComparison.OrdinalIgnoreCase)
		|| raca.Equals("Half-Breed", StringComparison.OrdinalIgnoreCase)
			? "Saiyan"
			: raca;

	/// <summary>O prototipo de <see cref="ProtoDoCorpo"/>, ou nulo se essa raca nao esta no catalogo.</summary>
	public RaceProto? Corpo(string raca) => Get(ProtoDoCorpo(raca));

	public static RaceCatalog Parse(string json)
	{
		var cat = new RaceCatalog();
		using JsonDocument doc = JsonDocument.Parse(json);

		foreach (JsonElement e in doc.RootElement.EnumerateArray())
		{
			var p = new RaceProto { Name = e.GetProperty("nome").GetString() ?? "" };
			if (p.Name.Length == 0) continue;

			LerMapa(e, "stats", p.Stats);
			LerMapa(e, "misc", p.Misc);

			if (e.TryGetProperty("classes", out JsonElement classes))
				foreach (JsonProperty cls in classes.EnumerateObject())
				{
					var d = new Dictionary<string, double>(StringComparer.Ordinal);
					foreach (JsonProperty kv in cls.Value.EnumerateObject())
						d[kv.Name] = kv.Value.GetDouble();
					p.ClassStats[cls.Name] = d;
				}

			if (e.TryGetProperty("spread", out JsonElement spread))
				foreach (JsonElement par in spread.EnumerateArray())
				{
					if (par.GetArrayLength() < 2) continue;
					p.ClassSpread.Add((par[0].GetString() ?? "None", par[1].GetInt32()));
				}

			cat._protos[p.Name] = p;
		}

		// (2026-10-18) A INTELIGENCIA DO DONO por cima do DM: o Humano dobrada, o Tsufurujin o dobro dela. Ver `InteligenciaDaRaca`.
		// (2026-12-08, o pedido 327) A CLASSE DO CORPO ROUBADO SE CHAMA "Saiyan Kai"; o `races.json` e gerado do DM, onde ela e "Kaio", e a
		// chave gerada nao muda (a proxima extracao a refaria). O nome novo le o MESMO bloco de stats.
		if (cat._protos.TryGetValue("Saiyan", out RaceProto? saiyajin)
			&& saiyajin.ClassStats.TryGetValue(Forms.Catalogo.ClasseRoseLegada, out Dictionary<string, double>? doKaio))
			saiyajin.ClassStats[Forms.Catalogo.ClasseRose] = doKaio;
		InteligenciaDaRaca.Aplicar(cat);
		return cat;
	}

	private static void LerMapa(JsonElement pai, string chave, Dictionary<string, double> destino)
	{
		if (!pai.TryGetProperty(chave, out JsonElement m)) return;
		foreach (JsonProperty kv in m.EnumerateObject()) destino[kv.Name] = kv.Value.GetDouble();
	}

	/// <summary>
	/// Cria um personagem de raca PURA: sorteia a classe pelo spread do proto e devolve o
	/// genoma pronto. Equivale ao caminho de menu do BYOND (peso 100 = neutro).
	/// </summary>
	public Genome NewPureCharacter(string raca, Random rng, string? classeForcada = null)
	{
		Genome g = Genome.Pure(raca);
		RaceProto? proto = Get(raca);
		g.Class = classeForcada ?? (proto != null ? proto.RollClass(rng) : "None");
		return g;
	}
}
