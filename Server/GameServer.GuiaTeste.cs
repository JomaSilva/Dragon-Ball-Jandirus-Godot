using System.Text.Json;
using System.Text.RegularExpressions;
using Jandirus.Core.Forms;
using Jandirus.Core.Lingua;
using Jandirus.Core.Races;
using Jandirus.Core.Ranks;
using MenuJogo = Jandirus.Client.MenuJogo;
using Teclas = Jandirus.Client.Teclas;

namespace Jandirus.Server;

// (2026-12-14, o pedido 376) O mesmo livro, dicionario e teclado da tela, na bancada --traducaoteste.
public sealed partial class GameServer
{
	private void TrGuia(Tradutor t)
	{
		GuiaDoJogo guia = MenuJogo.LerOGuia();
		string[] textos = guia.Textos().ToArray();
		var campos = new List<TextoDoGuia> { new(guia.Abertura, []) };
		var ids = new HashSet<string>(StringComparer.Ordinal);
		var erros = new List<string>();
		if (guia.Secoes.Length == 0) erros.Add("sem secoes");
		if (string.IsNullOrWhiteSpace(guia.Abertura)) erros.Add("sem abertura");
		foreach (var s in guia.Secoes)
		{
			if (!Regex.IsMatch(s.Id, @"\A[a-z]+\z") || !ids.Add(s.Id)) erros.Add($"id invalido ou repetido '{s.Id}'");
			if (string.IsNullOrWhiteSpace(s.Titulo) || string.IsNullOrWhiteSpace(s.Resumo) || s.Partes.Length == 0)
				erros.Add($"secao incompleta '{s.Id}'");
			campos.Add(new(s.Titulo, []));
			campos.Add(new(s.Resumo, []));
			foreach (var p in s.Partes)
			{
				if (string.IsNullOrWhiteSpace(p.Titulo) || p.Textos.Length == 0 || p.Textos.Any(x => string.IsNullOrWhiteSpace(x.Molde)))
					erros.Add($"parte incompleta '{s.Id}/{p.Titulo}'");
				campos.Add(new(p.Titulo, []));
				campos.AddRange(p.Textos);
			}
		}
		// Conta tambem uma eventual repeticao. O indice e os titulos entram nas mesmas reguas dos paragrafos.
		if (!textos.Order(StringComparer.Ordinal).SequenceEqual(campos.Select(x => x.Molde).Order(StringComparer.Ordinal)))
			erros.Add("Textos() nao corresponde ao livro");
		TrErrosDoGuia("G1. montagem do guia", erros, $"{ids.Count} secoes, {textos.Length} textos");

		// A traducao por partes pode dar certo ate sem a linha. Por isso conferimos tambem a chave literal no disco.
		using var doc = JsonDocument.Parse(Godot.FileAccess.GetFileAsString("res://Assets/Data/lingua-en.json"));
		var linhas = new Dictionary<string, string>(StringComparer.Ordinal);
		foreach (var p in doc.RootElement.GetProperty("textos").EnumerateObject())
			if (p.Value.ValueKind == JsonValueKind.String) linhas[p.Name] = p.Value.GetString() ?? "";

		// Sem secoes a montagem ja reprovou. A ajuda e o cargo continuam mensuraveis.
		if (guia.Secoes.Length > 0)
		{
			TrTextosDoGuia(guia, t, campos, textos, linhas);
			TrRacasDoGuia(guia, t, textos, linhas);
		}

		string tecla = Teclas.NomeDaAcao("ui_guia");
		var nome = new Regex(TrPalavrasDoGuia([tecla]));
		bool ajuda = Teclas.Acao("ui_guia") != null
			&& Teclas.Ajuda().Any(l => nome.IsMatch(l.Tecla) && l.Oque.Contains("guia do jogo", StringComparison.Ordinal));
		AfirmarTr("G10. o TAB mostra a tecla e o nome do guia juntos", ajuda, tecla);

		const string pt = "Ensina a Buster Shell e a Autodestruição.";
		const string en = "Teaches Buster Shell and Self-Destruct.";
		RankDef? kaio = Cargos.Get("ekai");
		bool certo = kaio != null && kaio.Desc == pt && !kaio.Desc.Contains("Explosão de Ki", StringComparison.Ordinal)
			&& kaio.Concede.Contains("Buster Shell") && kaio.Concede.Contains("Autodestruição")
			&& linhas.GetValueOrDefault(kaio.Desc) == en && t.Traduzir(kaio.Desc) == en;
		AfirmarTr("G11. o Kaio do Leste ensina os ataques da descricao nos dois idiomas", certo,
			kaio == null ? "sem ekai" : $"{kaio.Desc} / {t.Traduzir(kaio.Desc)} / {string.Join(", ", kaio.Concede)}");
	}

	private void TrErrosDoGuia(string titulo, IEnumerable<string> falhas, string sucesso)
	{
		string[] erros = falhas.Distinct(StringComparer.Ordinal).ToArray();
		AfirmarTr(titulo, erros.Length == 0, erros.Length == 0 ? sucesso : $"{erros.Length} falta(s) | {string.Join(" | ", erros.Take(5))}");
	}

	private static IEnumerable<string> TrFaltasDoGuia(IEnumerable<TextoDoGuia> campos, Tradutor t, IReadOnlyDictionary<string, string> linhas)
	{
		foreach (var x in campos)
		{
			string pt = x.Teclas.Length == 0 ? x.Molde : GuiaDoJogo.Montado(x, Teclas.NomeDaAcao);
			string en = t.Traduzir(pt);
			if (string.IsNullOrWhiteSpace(linhas.GetValueOrDefault(x.Molde)) || string.IsNullOrWhiteSpace(en) || t.ParecePortugues(en))
				yield return x.Molde;
		}
	}

	// A borda vale mesmo quando o nome termina em pontuacao. O nome mais comprido ganha antes de consultar a permissao.
	private static string TrPalavrasDoGuia(IEnumerable<string> nomes)
	{
		var opcoes = nomes.Where(n => !string.IsNullOrWhiteSpace(n)).Distinct(StringComparer.Ordinal).OrderByDescending(n => n.Length).Select(Regex.Escape);
		return @"(?<!\w)(?:" + string.Join("|", opcoes.DefaultIfEmpty("(?!)")) + @")(?!\w)";
	}

	private const string BuracoDoGuia = @"\{[0-9]+\}";

	private static bool TrNumeroNoGuia(string molde, Regex nomes)
	{
		string resto = Regex.Replace(nomes.Replace(molde, " "), BuracoDoGuia, " ");
		return Regex.IsMatch(resto, @"[\d%=+*^×÷]");
	}

	private static bool TrBuracosDoGuia(string molde, int n)
	{
		var todos = Regex.Matches(molde, BuracoDoGuia);
		if (todos.Count != n || Regex.IsMatch(Regex.Replace(molde, BuracoDoGuia, ""), "[{}]")) return false;
		var presentes = todos.Select(m => m.Value).ToHashSet(StringComparer.Ordinal);
		return Enumerable.Range(0, n).All(i => presentes.Contains("{" + i + "}"));
	}

	private static bool TrTeclasNaTelaDoGuia(TextoDoGuia x, string? traducao, Tradutor t)
	{
		string pt = GuiaDoJogo.Montado(x, Teclas.NomeDaAcao);
		// A comparacao independente de cada posicao pega tambem duas teclas trocadas entre si.
		string Esperado(string molde, bool ingles = false)
		{
			for (int i = 0; i < x.Teclas.Length; i++)
			{
				string nome = Teclas.NomeDaAcao(x.Teclas[i]);
				// O nome da tecla fica como veio. O aviso de acao sem tecla e texto da interface e ganha traducao.
				if (ingles && Teclas.Teclado(x.Teclas[i]).Length == 0) nome = t.Traduzir(nome);
				molde = molde.Replace("{" + i + "}", nome, StringComparison.Ordinal);
			}
			return molde;
		}
		if (Regex.IsMatch(pt, "[{}]") || pt != Esperado(x.Molde)) return false;
		// Sem linha inglesa valida a regua de montagem ainda mede o portugues.
		if (traducao == null) return true;
		string en = t.Traduzir(pt);
		return !Regex.IsMatch(en, "[{}]") && !t.ParecePortugues(en) && en == Esperado(traducao, ingles: true);
	}

	private void TrTextosDoGuia(GuiaDoJogo guia, Tradutor t, List<TextoDoGuia> campos, string[] textos, Dictionary<string, string> linhas)
	{
		string[] tela = [MenuJogo.AbaDoGuia, MenuJogo.VerboDoGuia, MenuJogo.FraseDoVerboDoGuia, MenuJogo.VoltarDoGuia,
			MenuJogo.AnteriorDoGuia, MenuJogo.ProximaDoGuia, Teclas.Acao("ui_guia")?.Rotulo ?? ""];
		var rotulos = tela.Concat(Teclas.Ajuda().Where(l => l.Oque.Contains("guia do jogo", StringComparison.Ordinal)).Select(l => l.Oque));
		var tudo = campos.Concat(rotulos.Select(r => new TextoDoGuia(r, []))).ToArray();
		TrErrosDoGuia("G2. cada texto e cada rotulo tem linha e sai em ingles", TrFaltasDoGuia(tudo, t, linhas), $"{tudo.Length} textos e rotulos");

		// So o nome e os apelidos do NPC. As etapas de chefe ficam de fora.
		var nomes = Catalogo.Todas.Select(f => f.Nome).ToHashSet(StringComparer.Ordinal);
		if (_moldes != null)
			foreach (var m in _moldes.Todos)
			{
				nomes.Add(m.Nome);
				nomes.UnionWith(m.Nomes);
			}
		var nomesPt = new Regex(TrPalavrasDoGuia(nomes));
		var nomesEn = new Regex(TrPalavrasDoGuia(nomes.Select(t.Traduzir)));
		var ingles = textos.Where(linhas.ContainsKey).Select(pt => linhas[pt]);
		TrErrosDoGuia("G3. sem numero nem conta no portugues", textos.Where(x => TrNumeroNoGuia(x, nomesPt)), "portugues");
		TrErrosDoGuia("G4. sem numero nem conta no ingles", ingles.Where(x => TrNumeroNoGuia(x, nomesEn)), "ingles");

		// So o verbo ignora a caixa. Em "aperte e segure", o "e" nao e a tecla "E".
		string teclas = TrPalavrasDoGuia(Teclas.Todas.Where(a => !a.Fixa).SelectMany(a => a.Padrao).Select(Teclas.Nome));
		var maoPt = new Regex(@"(?i:\b(?:aperte|segure|solte|tecla|menu))\s+" + teclas, RegexOptions.CultureInvariant);
		var maoEn = new Regex(@"(?i:\b(?:press|hold|release|key|menu))\s+" + teclas, RegexOptions.CultureInvariant);
		var invalidas = new List<string>();
		var montagem = new List<string>();
		int montados = 0;
		foreach (var x in campos)
		{
			int n = x.Teclas.Length;
			bool acao = x.Teclas.All(id => Teclas.Acao(id) != null);
			bool pt = TrBuracosDoGuia(x.Molde, n);
			string en = linhas.GetValueOrDefault(x.Molde, "");
			bool buracosEn = TrBuracosDoGuia(en, n);
			if (!acao || !pt || maoPt.IsMatch(x.Molde)) invalidas.Add("pt | " + x.Molde);
			if (en.Length > 0 && (!buracosEn || maoEn.IsMatch(en))) invalidas.Add("en | " + en);
			// A falta de uma linha pertence ao dicionario e buraco errado pertence ao molde.
			if (n == 0 || !acao || !pt) continue;
			if (buracosEn) montados++;
			if (!TrTeclasNaTelaDoGuia(x, buracosEn ? en : null, t)) montagem.Add(x.Molde);
		}
		TrErrosDoGuia("G5. acoes, buracos e teclas escritas a mao", invalidas, $"{campos.Count} campos");
		if (montados == 0) montagem.Add("nenhum paragrafo com tecla montado");
		TrErrosDoGuia("G6. o caminho da tela conserva cada tecla nos dois idiomas", montagem, $"{montados} paragrafos");

		var paragrafos = guia.Secoes.SelectMany(s => s.Partes).SelectMany(p => p.Textos).Take(1).ToArray();
		var copia = new Dictionary<string, string>(linhas, StringComparer.Ordinal);
		foreach (var p in paragrafos) copia.Remove(p.Molde);
		var semLinha = new Tradutor(copia);
		bool acusou = paragrafos.Length == 1 && TrFaltasDoGuia(paragrafos, semLinha, copia).Contains(paragrafos[0].Molde);
		AfirmarTr("G7a. a linha ausente faz falta", acusou, paragrafos.Length == 1 ? paragrafos[0].Molde : "sem paragrafo");
		AfirmarTr("G7b. o algarismo reprova e a palavra passa",
			TrNumeroNoGuia("Treine 10 vezes", nomesPt) && !TrNumeroNoGuia("Treine dez vezes", nomesPt), "10 / dez");
		AfirmarTr("G7c. a tecla escrita a mao reprova", maoPt.IsMatch("Aperte P pra abrir o menu.") && !maoPt.IsMatch("Aperte e segure."), "P / e");
	}

	private static bool TrFormaOcultaNoGuia(string texto, Regex formas, HashSet<string> visiveis) =>
		formas.Matches(texto).Any(m => !visiveis.Contains(m.Value));

	private void TrRacasDoGuia(GuiaDoJogo guia, Tradutor t, string[] textos, Dictionary<string, string> linhas)
	{
		var racas = _racas;
		var erros = new List<string>();
		var criacao = CharacterDraft.Planetas.SelectMany(CharacterDraft.RacasDoPlaneta).ToHashSet(StringComparer.Ordinal);
		var conhecidas = criacao.Append("Halfbreed").ToHashSet(StringComparer.Ordinal);
		if (racas == null) erros.Add("catalogo de racas ausente");
		else conhecidas.UnionWith(racas.Protos.Keys);
		var partes = guia.Secoes.Where(s => s.Id == "racas").SelectMany(s => s.Partes).ToArray();
		foreach (string r in criacao)
		{
			int n = partes.Count(p => p.Raca == r);
			if (n != 1) erros.Add($"{r} com {n} partes");
		}
		foreach (var p in guia.Secoes.SelectMany(s => s.Partes).Where(p => p.Raca.Length > 0))
			if (!conhecidas.Contains(p.Raca) || p.Titulo != NomeDaRaca.Bonito(p.Raca)) erros.Add($"{p.Raca} / {p.Titulo}");

		// A lista que a criacao mostra vale para o livro inteiro. Inclui ainda as linhagens de escolha livre.
		var ocultas = new HashSet<string>(StringComparer.Ordinal);
		if (racas != null)
		{
			var protos = racas.Protos.Values;
			ocultas.UnionWith(protos.SelectMany(p => p.ClassStats.Keys));
			ocultas.ExceptWith(protos.SelectMany(p => p.ClassSpread).Select(c => c.Classe));
			ocultas.ExceptWith(conhecidas.SelectMany(CharacterDraft.EscolhasDeClasse));
			ocultas.ExceptWith(conhecidas);
			ocultas.ExceptWith(conhecidas.Select(NomeDaRaca.Bonito));
			ocultas.ExceptWith(["Kaio", "Normal", "None"]);
		}
		var classes = new Regex(TrPalavrasDoGuia(ocultas));
		var formas = Catalogo.Todas.Select(f => f.Nome).Where(n => n != "Base").ToArray();
		var formasPt = new Regex(TrPalavrasDoGuia(formas));
		var formasEn = new Regex(TrPalavrasDoGuia(formas.Select(t.Traduzir)));
		var visiveisPt = guia.FormasCitadas.ToHashSet(StringComparer.Ordinal);
		var visiveisEn = guia.FormasCitadas.Select(t.Traduzir).ToHashSet(StringComparer.Ordinal);
		AfirmarTr("G7d. a linhagem escondida reprova", classes.IsMatch("a linhagem Legendary Primal Saiyan"), "Legendary Primal Saiyan");
		AfirmarTr("G7e. o nome mais longo vence", TrFormaOcultaNoGuia("Super Saiyajin 2", formasPt, ["Super Saiyajin"]), "Super Saiyajin 2");

		var ingles = textos.Where(linhas.ContainsKey).Select(pt => linhas[pt]);
		TrErrosDoGuia("G8. uma parte por raca da criacao e o nome da ficha", erros, $"{criacao.Count} racas da criacao");
		TrErrosDoGuia("G9a. sigilo das classes nos dois idiomas", textos.Concat(ingles).Where(x => classes.IsMatch(x)), $"{ocultas.Count} classes ocultas");
		var pt = textos.Where(x => TrFormaOcultaNoGuia(x, formasPt, visiveisPt));
		var en = ingles.Where(x => TrFormaOcultaNoGuia(x, formasEn, visiveisEn));
		TrErrosDoGuia("G9b. sigilo da escada de formas nos dois idiomas", pt.Concat(en), $"{visiveisPt.Count} formas citaveis");
	}
}
