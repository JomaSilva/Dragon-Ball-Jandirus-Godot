using Godot;
using Jandirus.Core.Appearance;

namespace Jandirus.Client;

// (2026-12-20, o pedido 470) O PNG guarda uma chave cinza por tom. A folha compartilhada recupera a arte
// original uma vez. A mascara de tinta so nasce quando alguem altera uma familia, e nunca leva a cor do dono.
internal static class AtlasDeRoupa470
{
	// (2026-12-21, o pedido 480) O caminho da ficha e o mesmo, mas cada idade tem seu proprio corte. O do corpo novo mora no `Geracoes480`.
	private static readonly Dictionary<string, Texture2D> Mapas = new(StringComparer.Ordinal);

	private static Image Pixels(Texture2D textura)
	{
		var imagem = textura.GetImage();
		if (imagem.IsCompressed()) imagem.Decompress();
		if (imagem.HasMipmaps()) imagem.ClearMipmaps();
		if (imagem.GetFormat() != Image.Format.Rgba8) imagem.Convert(Image.Format.Rgba8);
		return imagem;
	}

	internal static void Aplicar(string caminho, SpriteFrames folha)
	{
		if (!caminho.StartsWith("res://Assets/Sprites/Clothes/", StringComparison.Ordinal) || PaletaRoupa470.Canais(caminho) == 0
			|| PaletaRoupa470.EmCor(caminho) || DisplayServer.GetName() == "headless") return;
		if (!folha.HasAnimation("enrage") || folha.GetFrameTexture("enrage", 0) is not AtlasTexture { Atlas: { } cinza })
		{
			GD.PushError($"[roupa] sem quadro enrage em {caminho}");
			return;
		}
		if (cinza is ImageTexture) return;   // ja restaurada

		var tons = new Rgb?[256];
		foreach (var t in PaletaRoupa470.Tons(caminho)) tons[t.Cinza] = t.Cor;
		using var imagem = Pixels(cinza);
		byte[] px = imagem.GetData();
		for (int i = 0; i < px.Length; i += 4)
		{
			if (px[i + 3] == 0) { px[i] = px[i + 1] = px[i + 2] = 0; continue; }
			if (px[i] != px[i + 1] || px[i] != px[i + 2] || tons[px[i]] is not { } cor)
			{
				GD.PushError($"[roupa] pixel sem paleta em {caminho}, indice {i / 4}");
				return;
			}
			px[i] = cor.R;
			px[i + 1] = cor.G;
			px[i + 2] = cor.B;
		}
		imagem.SetData(imagem.GetWidth(), imagem.GetHeight(), false, Image.Format.Rgba8, px);
		var restaurada = ImageTexture.CreateFromImage(imagem);
		restaurada.SetPathCache(cinza.ResourcePath);
		foreach (string nome in folha.GetAnimationNames())
		{
			using var anim = new StringName(nome);
			int n = folha.GetFrameCount(anim);
			for (int i = 0; i < n; i++)
				if (folha.GetFrameTexture(anim, i) is AtlasTexture q && q.Atlas == cinza) q.Atlas = restaurada;
		}
	}

	private static int Chave(byte r, byte g, byte b) => r << 16 | g << 8 | b;

	// (2026-12-20, o pedido 470) Cada RGB da arte pertence a uma unica familia. Usar o atlas ja residente
	// evita guardar outra copia de todas as roupas ou reler o PNG no primeiro clique do seletor.
	internal static Texture2D? Mascara(string caminho, bool jovem, bool nova = true, bool feminina = false, bool bulk = false)
	{
		if (DisplayServer.GetName() == "headless") return null;
		if (nova && !Geracoes480.OriginaisDaBancada && Geracoes480.MascaraDaPeca(caminho, jovem, feminina, bulk) is { } doCorteNovo) return doCorteNovo;
		if (Mapas.TryGetValue(caminho, out var pronta)) return pronta;
		var folha = FolhasPresas.Carregar(caminho);
		if (folha == null || !folha.HasAnimation("enrage") || folha.GetFrameTexture("enrage", 0) is not AtlasTexture { Atlas: { } atlas }) return null;
		var tintas = new Dictionary<int, (byte Luz, byte Canal)>();
		foreach (var t in PaletaRoupa470.Tons(caminho))
			if (t.Canal >= 0)
				tintas.TryAdd(Chave(t.Cor.R, t.Cor.G, t.Cor.B), (t.Luz, (byte)(((t.Canal + 1) * 255 + 4) / 8)));   // dois tons da mesma cor: vale o primeiro

		using var imagem = Pixels(atlas);
		byte[] px = imagem.GetData();
		for (int i = 0; i < px.Length; i += 4)
		{
			var tom = px[i + 3] == 0 ? default : tintas.GetValueOrDefault(Chave(px[i], px[i + 1], px[i + 2]));
			px[i] = px[i + 1] = px[i + 2] = tom.Luz;
			px[i + 3] = tom.Canal;
		}
		imagem.SetData(imagem.GetWidth(), imagem.GetHeight(), false, Image.Format.Rgba8, px);
		return Mapas[caminho] = ImageTexture.CreateFromImage(imagem);
	}
}
