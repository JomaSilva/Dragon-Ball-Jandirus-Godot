using Godot;

namespace Jandirus.Client;

/// <summary>
/// (2026-12-14, o pedido 377) O jornal e as quests tem um unico holograma. O mesmo material que vai ao palco do
/// aquecimento continua vivo no jogo, para a primeira abertura de qualquer um dos dois aproveitar a pipeline de la.
/// </summary>
internal static class Holograma
{
	public const double SegundosDoTremor = 0.45;

	private const string Codigo = "shader_type canvas_item;\n"
		+ "void fragment() {\n"
		+ "  float linha = step(2.0, mod(FRAGCOORD.y, 4.0));\n"
		+ "  float faixa = 1.0 - smoothstep(0.0, 0.06, abs(fract(TIME * 0.18) - UV.y));\n"
		+ "  COLOR = vec4(0.55, 1.0, 1.0, 0.035 * linha + 0.07 * faixa);\n"
		+ "}\n";

	public static ShaderMaterial Material { get; } = new() { Shader = new Shader { Code = Codigo } };

	public static ColorRect NovaVarredura() => new()
	{
		AnchorRight = 1, AnchorBottom = 1, MouseFilter = Control.MouseFilterEnum.Ignore, Material = Holograma.Material,
	};

	public static StyleBoxFlat Caixa(int sombra, int canto, int margem)
	{
		var caixa = new StyleBoxFlat
		{
			BgColor = JornalGalactico.CianoFundo,
			BorderColor = JornalGalactico.CianoBorda,
			ShadowColor = new Color(0.3f, 0.9f, 1f, 0.35f),
			ShadowSize = sombra,
		};
		caixa.SetBorderWidthAll(2);
		caixa.SetCornerRadiusAll(canto);
		caixa.SetContentMarginAll(margem);
		return caixa;
	}

	public static float AlfaDoTremor(double desde) =>
		desde >= SegundosDoTremor ? 1f : 0.55f + 0.45f * Mathf.Abs(Mathf.Sin((float)desde * 38f));
}
