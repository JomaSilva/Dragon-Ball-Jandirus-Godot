using Godot;

namespace Jandirus.Client;

// (2026-12-17, o pedido 419) A camada neutra tem as mesmas coordenadas da folha original. O alfa reserva olhos, roupa e detalhes.
// (2026-12-17, o pedido 419) Uma textura por folha, compartilhada por todas as cores, poses, copias e retratos.
internal static class PeleNeutra419
{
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

	internal static Texture2D? De(string folha, bool jovem = false) => Geracoes480.Mascara(folha, jovem) ?? Original(folha);

	// (2026-12-21, o pedido 480) Os estados exclusivos conservam as coordenadas de cor do atlas que os desenha.
	internal static Texture2D? Original(string folha)
	{
		folha = Presets465.FonteDoMapa(folha);
		if (Carregadas.TryGetValue(folha, out var anterior)) return anterior;
		string caminho;
		if (folha == Janemba) caminho = "res://Assets/Sprites/Demon430/Janemba-cores.png";
		else if (IndiceBio448(folha) is int i && i >= 0) caminho = "res://Assets/Sprites/Bio448/" + Mascaras448[i] + ".png";
		else if (Presets465.Mapa(folha) is { } mapa) caminho = mapa;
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
