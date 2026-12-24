using Godot;
using Jandirus.Core.Races;

namespace Jandirus.Client;

public partial class CharacterVisual
{
	// (2026-12-20, o pedido 466) A forma de repouso e a primeira da lista tanto na criacao como no mundo.
	// Na outra camada vale o degrau real, pois o mesmo desenho pode aparecer varias vezes com paletas diferentes.
	private static readonly Dictionary<string, Texture2D> MapasFrost466 = new(StringComparer.Ordinal);

	private bool PintarFrost466(AnimatedSprite2D camada, string folha, bool repouso)
	{
		if (_ficha is not { } f || !f.TemTintasFrost466() || !FormasDeFrost.EhFrost(_racaDaFicha)) return false;
		int slot = repouso ? 0 : FormasDeFrost.SlotDoDegrau(_degrauDoFrost, f.FormasDeFrost.Count);
		if (slot < 0 || slot >= f.FormasDeFrost.Count) return false;
		string nome = f.FormasDeFrost[slot];
		if (FormasDeFrost.Caminho(nome) != folha) return false;
		Vector3[]? tons = null;
		for (int i = 0, n = PaletaFrost466.Canais(nome); i < n; i++)
		{
			if (f.CorFrost466(slot, i) is not { } cor) continue;
			tons ??= [.. Enumerable.Repeat(-Vector3.One, 8)];
			tons[i] = Tinta.DaFicha(cor).Cor;
		}
		if (tons == null) return false;
		string fonte = PaletaFrost466.Fonte(nome);
		var mapa = Geracoes480.Mascara(folha, Jovem480);
		if (mapa == null && !MapasFrost466.TryGetValue(fonte, out mapa))
		{
			mapa = ResourceLoader.Load<Texture2D>(Presets465.CoresFrost(fonte));
			if (mapa == null) return false;
			MapasFrost466.Add(fonte, mapa);
		}
		camada.SelfModulate = Colors.White;
		Tingir(camada, Tinta.Nenhuma with { Pele = mapa, Bio = tons });
		return true;
	}
}
