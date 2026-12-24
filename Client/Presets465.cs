using Godot;

namespace Jandirus.Client;

// (2026-12-20, o pedido 465) As fichas conservam a escolha original. Os recortes de cada .tres apontam para a arte comum.
// O tom usa os niveis da mascara cinza. O atlas pintado pertence a escolha, nunca se escreve na textura da base.
internal static class Presets465
{
	private const string Raiz = "res://Assets/Sprites/";
	private const string Icones = "Character Icons/";
	private const string Corpos = Raiz + Icones;
	private const string Frost = Corpos + "Frost Demons/";
	private const string Pasta = Raiz + "Peles/";
	private sealed record Modelo(string Fonte, Dictionary<int, int>? Tons = null, string? Detalhes = null, bool MapaProprio = false);
	private static readonly Dictionary<string, Modelo> Modelos = new(StringComparer.Ordinal)
	{
		[Corpos + "NewTanMale.tres"] = new(Corpos + "NewPaleMale.tres",
			new() { [85] = 0x9f6d48, [153] = 0xbe9770, [192] = 0xcca880, [237] = 0xd3b992 },
			"NewTanMale-detalhes.png", true),
		[Corpos + "NewBlackMale.tres"] = new(Corpos + "NewPaleMale.tres",
			new() { [85] = 0x794f39, [153] = 0x9e6d49, [192] = 0xb18154, [237] = 0xbe8b65 },
			"NewBlackMale-detalhes.png"),
		[Corpos + "NewTanFemale.tres"] = new(Corpos + "NewPaleFemale.tres",
			new() { [91] = 0x956644, [150] = 0xc09a74, [192] = 0xcdac87, [237] = 0xd5b993 }),
		[Corpos + "NewBlackFemale.tres"] = new(Corpos + "NewPaleFemale.tres",
			new() { [91] = 0x6f4633, [150] = 0x9e6d49, [192] = 0xb18154, [237] = 0xbe8b65 }),
		[Corpos + "BaseTanMale.tres"] = new(Corpos + "BaseWhiteMale.tres",
			new() { [85] = 0x653907, [153] = 0x8d5f25, [192] = 0xc9913d, [237] = 0xf4bc5e }),
		[Corpos + "BaseBlackMale.tres"] = new(Corpos + "BaseWhiteMale.tres",
			new() { [85] = 0x513907, [153] = 0x6d491d, [192] = 0x916728, [237] = 0x8a5e0b }),
		[Corpos + "BaseTanFemale.tres"] = new(Corpos + "BaseWhiteFemale.tres",
			new() { [91] = 0x653907, [150] = 0x8d5f25, [192] = 0xc9913d, [237] = 0xf4bc5e },
			"BaseTanFemale-detalhes.png", true),
		[Corpos + "BaseBlackFemale.tres"] = new(Corpos + "BaseWhiteFemale.tres",
			new() { [91] = 0x513307, [150] = 0x6d491d, [192] = 0x916728, [237] = 0x8a5e0b }),
		[Frost + "Changeling Form 3.tres"] = new(Frost + "Frostdemon Form 3.tres"),
		[Frost + "Changeling Form 4 Orange.tres"] = new(Frost + "Frostdemon Form 4.tres",
			new() { [71] = 0xff9933, [106] = 0xff9900, [105] = 0xff9933, [171] = 0xffcc66 }),
		[Frost + "Changeling Form 4.tres"] = new(Frost + "Frostdemon Form 4.tres"),
		[Frost + "Changeling Frieza Form 3, 2.tres"] = new(Frost + "Frostdemon Form 3.tres"),
		[Frost + "Changeling Full Power.tres"] = new(Frost + "Changeling Frieza 100% 2.tres"),
		[Frost + "Changeling.tres"] = new(Frost + "Changeling Frieza 2.tres"),
		[Frost + "Changling - Form 2 Orange.tres"] = new(Frost + "Changling - Form 2.tres",
			new() { [96] = 0xff6600, [67] = 0xff3300 }),
		[Frost + "Changling - Form 3.tres"] = new(Frost + "Changling - Form 3 Orange.tres",
			new() { [74] = 0x663366, [114] = 0x763ab1, [113] = 0xcc9900, [60] = 0x660066, [116] = 0x800080 }),
		[Frost + "Changling - Form 6.tres"] = new(Frost + "Changling - Form 6 - Orange.tres",
			new() { [107] = 0x3399ff, [108] = 0x33ccff, [70] = 0x003399, [92] = 0x00008c, [200] = 0xadd6ff, [112] = 0x66ffff }),
		[Frost + "Cooler Form 4.tres"] = new(Frost + "Changeling Koola Form 3, 2.tres"),
		[Frost + "Frostdemon Kold.tres"] = new(Frost + "Changeling Kold 2.tres"),
		[Frost + "Frostdemon Koola.tres"] = new(Frost + "Changeling Koola 2.tres"),
		[Frost + "Frostdemon.tres"] = new(Frost + "Changeling Frieza 2.tres"),
		[Frost + "King Kold Form 2 Orange.tres"] = new(Frost + "Changeling 5 Kold.tres",
			new() { [68] = 0xcc6600, [105] = 0xffcc00, [126] = 0xff9933, [151] = 0xffcc00, [66] = 0xcc6600 }),
		[Frost + "King Kold Form 2.tres"] = new(Frost + "Changeling 5 Kold.tres"),
		[Frost + "Koola Final Form.tres"] = new(Frost + "Changeling Koola Form 4, 3.tres"),
	};

	internal static string FonteDoMapa(string folha) => Modelos.TryGetValue(folha, out var m) && !m.MapaProprio ? m.Fonte : folha;

	// (2026-12-20, o pedido 474) Espelhar o caminho do corpo evita confundir folhas de mesmo nome em pastas diferentes.
	private static string Caminho(string folha, string sufixo) => Pasta + folha[Raiz.Length..^5] + sufixo;

	internal static string CoresFrost(string fonte) => Caminho(Jandirus.Core.Races.FormasDeFrost.Caminho(fonte), "-cores.png");

	internal static string? Mapa(string folha)
	{
		if (!folha.StartsWith(Raiz, StringComparison.Ordinal) || !folha.EndsWith(".tres", StringComparison.Ordinal)) return null;
		string candidato = Caminho(folha, ".png");
		return ResourceLoader.Exists(candidato) || Godot.FileAccess.FileExists(candidato) ? candidato : null;
	}

	private static Image Imagem(Texture2D textura)
	{
		Image imagem = textura.GetImage();
		if (imagem.IsCompressed()) imagem.Decompress();
		imagem.Convert(Image.Format.Rgba8);
		return imagem;
	}

	// (2026-12-20, o pedido 465) Uma montagem por recurso carregado, antes de entrar no cache de FolhasPresas.
	internal static void Aplicar(string caminho, SpriteFrames folha)
	{
		if (!Modelos.TryGetValue(caminho, out var modelo) || modelo.Tons is not { } tons) return;
		var quadro = (AtlasTexture)folha.GetFrameTexture("enrage", 0);
		if (quadro.Atlas is ImageTexture) return;
		if (PeleNeutra419.De(caminho) is not { } pele) throw new InvalidOperationException("Sem mapa de pele de " + caminho);
		using Image arte = Imagem(quadro.Atlas);
		using Image mascara = Imagem(pele);
		int w = mascara.GetWidth(), h = mascara.GetHeight();
		if (arte.GetWidth() != w || arte.GetHeight() > h) throw new InvalidOperationException("Grade de pele de " + caminho);
		byte[] cores = arte.GetData(), cinzas = mascara.GetData();
		Array.Resize(ref cores, cinzas.Length);
		for (int k = 0; k < cores.Length; k += 4)
		{
			if (cinzas[k + 3] == 0 || !tons.TryGetValue(cinzas[k], out int rgb)) continue;
			cores[k] = (byte)(rgb >> 16);
			cores[k + 1] = (byte)(rgb >> 8);
			cores[k + 2] = (byte)rgb;
		}
		using var final = Image.CreateFromData(w, h, false, Image.Format.Rgba8, cores);
		if (modelo.Detalhes != null)
		{
			// (2026-12-20, o pedido 465) So as diferencas de olho, costura ou os quadros exclusivos scit_d da BaseTanFemale.
			using var extras = Imagem(ResourceLoader.Load<Texture2D>(Pasta + Icones + modelo.Detalhes));
			final.BlendRect(extras, new Rect2I(0, 0, w, h), Vector2I.Zero);
		}
		var textura = ImageTexture.CreateFromImage(final);
		foreach (string nome in folha.GetAnimationNames())
			for (int i = 0; i < folha.GetFrameCount(nome); i++)
				((AtlasTexture)folha.GetFrameTexture(nome, i)).Atlas = textura;
	}
}
