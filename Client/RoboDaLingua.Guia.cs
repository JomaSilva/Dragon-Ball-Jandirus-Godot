using Godot;
using System.Text.Json;
using Jandirus.Core.Lingua;

namespace Jandirus.Client;

// (2026-12-14, o pedido 376) A varredura geral ve o indice. Aqui se abre cada cartao e se le tambem o texto sem traducao automatica.
public partial class RoboDaLingua
{
	private static string VistoNoGuia(Control c, string texto) => c.CanAutoTranslate() ? c.Atr(texto) : texto;

	private static void LerRotulosDoGuia(Control pagina, string id, List<string> erros)
	{
		foreach (var c in Todos(pagina).OfType<Control>())
		{
			if (c.IsQueuedForDeletion() || !c.IsVisibleInTree()) continue;
			if (c is RichTextLabel) erros.Add($"{id} com RichTextLabel");
			foreach (string texto in TextosDe(c))
			{
				if (texto.Length == 0) continue;
				string visto = VistoNoGuia(c, texto);
				if (Idioma.Tradutor.ParecePortugues(visto) || visto.Contains('{') || visto.Contains('}'))
					erros.Add($"{id} {c.GetType().Name} '{visto}'");
			}
		}
	}

	// Conferir a frase inteira contra a linha de ingles, preenchida aqui com as teclas atuais. Isso pega ate uma traducao cortada no meio.
	private static bool ParagrafoEmIngles(Label l, TextoDoGuia t, JsonElement linhas)
	{
		if (l.GetMeta("guia_texto").AsString() != t.Molde || !linhas.TryGetProperty(t.Molde, out var linha)
			|| linha.ValueKind != JsonValueKind.String || linha.GetString() is not { Length: > 0 } esperado) return false;
		string visto = VistoNoGuia(l, l.Text);
		for (int i = 0; i < t.Teclas.Length; i++)
		{
			string nome = Teclas.NomeDaAcao(t.Teclas[i]);
			if (Teclas.Teclado(t.Teclas[i]).Length == 0) nome = Idioma.T(nome);
			if (!visto.Contains(nome, StringComparison.Ordinal)) return false;
			esperado = esperado.Replace("{" + i + "}", nome, StringComparison.Ordinal);
		}
		return visto == esperado;
	}

	private async System.Threading.Tasks.Task OGuiaEmIngles(MenuJogo menu)
	{
		GuiaDoJogo guia = MenuJogo.LerOGuia();
		using var doc = JsonDocument.Parse(Godot.FileAccess.GetFileAsString(Idioma.ArquivoDoIngles));
		JsonElement linhas = doc.RootElement.GetProperty("textos");
		var erros = new List<string>();
		int lidas = 0, comTecla = 0;
		menu.IrPara(MenuJogo.AbaDoGuia);
		await Quadros(3);
		Control? Pagina() => menu.Visible && menu.AbaDeTeste == MenuJogo.AbaDoGuia && menu.PaginaDeTeste(MenuJogo.AbaDoGuia) is { } pg
			&& pg.IsVisibleInTree() ? pg : null;
		if (Pagina() is { } indice) LerRotulosDoGuia(indice, "indice", erros);
		foreach (SecaoDoGuia secao in guia.Secoes)
		{
			var cartao = Pagina() is { } lista ? Cartao(lista, "guia", c => c.HasMeta("guia") && c.GetMeta("guia").AsString() == secao.Id) : null;
			if (cartao == null || cartao.GetChildCount() == 0 || cartao.GetChild(0) is not Button { Disabled: false } abrir || !abrir.IsVisibleInTree())
			{
				erros.Add($"{secao.Id} sem cartao");
				continue;
			}
			await Clicar(abrir);
			if (Pagina() is { } pg && menu.SecaoDoGuiaDeTeste == secao.Id)
			{
				lidas++;
				LerRotulosDoGuia(pg, secao.Id, erros);
				var rotulos = Todos(pg).OfType<Label>().Where(l => l.IsVisibleInTree() && !l.IsQueuedForDeletion() && l.HasMeta("guia_texto")).ToArray();
				var textos = secao.Partes.SelectMany(p => p.Textos).ToArray();
				if (textos.Length == 0 || rotulos.Length != textos.Length) erros.Add($"{secao.Id} {rotulos.Length}/{textos.Length} paragrafos");
				for (int i = 0; i < Math.Min(textos.Length, rotulos.Length); i++)
				{
					if (textos[i].Teclas.Length > 0) comTecla++;
					if (!ParagrafoEmIngles(rotulos[i], textos[i], linhas)) erros.Add($"{secao.Id} paragrafo {i + 1} difere do dicionario");
				}
				if (secao.Id is "comecar" or "racas") await Foto("guia-" + secao.Id);
			}
			else erros.Add($"{secao.Id} nao abriu");

			if (Pagina() is { } atual && Botao(atual, MenuJogo.VoltarDoGuia) is { Disabled: false } voltar) await Clicar(voltar);
			if (menu.SecaoDoGuiaDeTeste.Length > 0) { erros.Add($"{secao.Id} sem volta"); break; }
		}
		Checa("L376. todos os rotulos do guia em ingles, com paragrafos inteiros e teclas de agora",
			Idioma.EmIngles && lidas == guia.Secoes.Length && comTecla > 0 && erros.Count == 0,
			$"{lidas} secoes, {comTecla} paragrafos com tecla, {erros.Count} erros. " + string.Join(" | ", erros.Take(5)));
	}
}
