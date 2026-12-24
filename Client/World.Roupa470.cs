using Jandirus.Core.Appearance;

namespace Jandirus.Client;

public partial class World
{
	// (2026-12-20, o pedido 470) A paleta da roupa so abre com o proprio corpo e a mochila de acordo.
	// O chamador copia a ficha uma vez. Esta consulta tambem roda com a janela aberta para detectar uma troca.
	internal (string Raca, string Genero, Appearance Ap)? MinhaRoupa470()
	{
		if (GameClient.Instance is not { Connected: true } cli || FusaoDaZona(cli.LocalId) != null
			|| !_looks.TryGetValue(cli.LocalId, out var visto) || _nomes.GetValueOrDefault(cli.LocalId) != cli.LocalName
			|| visto.Raca != cli.Atributos.Raca || !visto.Ap.Roupa.SequenceEqual(cli.Vestindo)) return null;
		return visto;
	}

	// (2026-12-22, o pedido 481) O proprio corpo, quando a folha dele tem familia aberta. A forma nao conta: a cor e do corpo de repouso. O Neo
	// Tuffle anda na folha do Baby pra sempre, e por isso nao tem o que pintar aqui.
	internal (string Raca, string Genero, Appearance Ap, PaletaCorpo481.Folha481 Folha)? MeuCorpo481(bool copia = true)
	{
		if (GameClient.Instance is not { Connected: true } cli || FusaoDaZona(cli.LocalId) != null || VistosDeGente.Catalogo is not { } cat
			|| !_looks.TryGetValue(cli.LocalId, out var visto) || _nomes.GetValueOrDefault(cli.LocalId) != cli.LocalName || visto.Raca != cli.Atributos.Raca
			|| visto.Ap.CorpoDoTuffle && !TelaDeCoresCorpo481.TufflePintaDeTeste
			|| PaletaCorpo481.Da(cat.FolhaDeRepouso481(visto.Ap, visto.Raca, visto.Genero)) is not { } folha
			|| !Enumerable.Range(0, PaletaCorpo481.Casas).Any(folha.Pinta)) return null;
		return (visto.Raca, visto.Genero, copia ? visto.Ap.Copiar() : visto.Ap, folha);
	}
}
