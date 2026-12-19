using Godot;

namespace Jandirus.Client;

// (2026-12-17, o pedido 419) A camada neutra tem as mesmas coordenadas da folha original. O alfa reserva olhos, roupa e detalhes.
// (2026-12-17, o pedido 419) Uma textura por folha, compartilhada por todas as cores, poses, copias e retratos.
internal static class PeleNeutra419
{
	private const string Pasta = "res://Assets/Sprites/Pele419/";
	private static readonly Dictionary<string, string> Arquivos = new(StringComparer.Ordinal)
	{
		["res://Assets/Sprites/Character Icons/White Male.tres"] = "White Male.png",
		["res://Assets/Sprites/Character Icons/Whitefemale.tres"] = "Whitefemale.png",
		["res://Assets/Sprites/Character Icons/BaseWhiteMale.tres"] = "BaseWhiteMale.png",
		["res://Assets/Sprites/Character Icons/BaseWhiteFemale.tres"] = "BaseWhiteFemale.png",
		["res://Assets/Sprites/Character Icons/NewPaleMale.tres"] = "NewPaleMale.png",
		["res://Assets/Sprites/Character Icons/NewPaleFemale.tres"] = "NewPaleFemale.png",
		["res://Assets/Sprites/Character Icons/Aliens/Konatsu.tres"] = "Konatsu.png",
		["res://Assets/Sprites/Character Icons/Aliens/Alien 10.tres"] = "Alien 10.png",
		["res://Assets/Sprites/Character Icons/Majins/Majin.tres"] = "Majin.png",
		["res://Assets/Sprites/Character Icons/Majins/Majin1.tres"] = "Majin1.png",
		["res://Assets/Sprites/Character Icons/Majins/Female Majin.tres"] = "Female Majin.png",
		["res://Assets/Sprites/Character Icons/Majins/female majin base (small).tres"] = "female majin base (small).png",
		["res://Assets/Sprites/DU/Mobs/Kid Buu.tres"] = "Kid Buu.png",
		["res://Assets/Sprites/Character Icons/Majins/MajinForm5.tres"] = "MajinForm5.png",
	};
	internal static readonly string Janemba = Jandirus.Core.Races.EvolucaoDemonio.Corpos[0];
	private static readonly StringName Segunda = "segunda_cor";
	private static readonly Dictionary<string, Texture2D> Carregadas = new(StringComparer.Ordinal);
	private static readonly StringName Usar = "pele_seletiva", Mapa = "pele_neutra";

	// (2026-12-18, o pedido 448) As duas divinas sao folhas de forma. As quatro primeiras sao o proprio corpo.
	private static readonly string[] Bio448 = [.. Jandirus.Core.Races.BioAndroids.Corpos,
		Jandirus.Core.Races.BioAndroids.CorpoGoldenPerfect, Jandirus.Core.Races.BioAndroids.CorpoMax];
	private static readonly string[] Mascaras448 = ["Larva", "Imperfeito", "Semiperfeito", "Perfeito", "GoldenPerfect", "Max"];
	private static readonly StringName Seletivo448 = "bio_seletivo448", Tons448 = "tons_bio448";
	internal static int IndiceBio448(string folha) => Array.IndexOf(Bio448, folha);

	internal static Vector3[]? Cores448(ShaderMaterial m) =>
		Ler(m) != null && m.GetShaderParameter(Seletivo448).AsBool() ? m.GetShaderParameter(Tons448).AsVector3Array() : null;

	internal static Texture2D? De(string folha)
	{
		if (Carregadas.TryGetValue(folha, out var anterior)) return anterior;
		string caminho;
		if (folha == Janemba) caminho = "res://Assets/Sprites/Demon430/Janemba-cores.png";
		else if (IndiceBio448(folha) is int i && i >= 0) caminho = "res://Assets/Sprites/Bio448/" + Mascaras448[i] + ".png";
		else if (Arquivos.TryGetValue(folha, out var nome)) caminho = Pasta + nome;
		else return null;
		Texture2D? pele = null;
		if (ResourceLoader.Exists(caminho)) pele = ResourceLoader.Load<Texture2D>(caminho);
		// (2026-12-17, o pedido 419) A bancada tambem roda antes da primeira importacao da arte no editor.
		if (pele == null && Godot.FileAccess.FileExists(caminho))
		{
			using var imagem = new Image();
			if (imagem.LoadPngFromBuffer(Godot.FileAccess.GetFileAsBytes(caminho)) == Error.Ok)
				pele = ImageTexture.CreateFromImage(imagem);
		}
		if (pele != null) Carregadas.Add(folha, pele);
		else GD.PushError($"[visual] falta a pele neutra de {folha}");
		return pele;
	}

	internal static Texture2D? Ler(ShaderMaterial m) => m.GetShaderParameter(Mapa).AsGodotObject() as Texture2D;

	internal static Vector3? Secundaria(ShaderMaterial m)
	{
		if (Ler(m) == null) return null;
		Vector3 cor = m.GetShaderParameter(Segunda).AsVector3();
		return cor.X < 0 ? null : cor;
	}

	internal static void Aplicar(ShaderMaterial m, Texture2D? pele, Vector3? segunda = null, Vector3[]? tons = null)
	{
		if (pele == null && Ler(m) == null) return;
		m.SetShaderParameter(Mapa, pele == null ? default(Variant) : pele);
		m.SetShaderParameter(Usar, pele != null);
		m.SetShaderParameter(Seletivo448, tons != null);
		if (tons != null) m.SetShaderParameter(Tons448, tons);
		m.SetShaderParameter(Segunda, segunda ?? -Vector3.One);
	}
}
