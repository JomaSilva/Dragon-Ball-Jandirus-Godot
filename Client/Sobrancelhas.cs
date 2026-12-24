using Godot;

namespace Jandirus.Client;

/// <summary>
/// ============================ A SOBRANCELHA NA COR DO CABELO (2026-12-06, o pedido 304) ============================
/// O dono: *"as sobrancelhas deveriam ficar na mesma cor do cabelo do personagem na transformacao q ele ta, so q ao piscar os olhos a
/// sobrancelha muda entao tem q ter cuidado pra mover o efeito de cor junto com ela sincronizado com a animacao de piscar. (Ssj3 a
/// sobrancelha fica da mesma cor da pele do personagem ou seja e como se n tivesse sobrancelhas)"*.
///
/// A SOBRANCELHA NAO TEM CAMADA: ela e desenhada na folha do CORPO (o traco escuro duas linhas acima do olho), e o piscar e do corpo --
/// o `default_*` tem quatro quadros `1,1,1,30`, e nos tres primeiros o traco desce ate virar a palpebra. A camada dos olhos fica parada.
/// Por isso a cor vai no material do corpo, por uma MASCARA DO TAMANHO DA FOLHA PNG: todo sprite e um `AtlasTexture`, o `UV` do shader
/// cobre a folha inteira, e o pixel da mascara no mesmo `UV` e o do quadro que esta na tela -- o piscar, o voo, o arremessado e o caido
/// vem junto, sem nada por quadro aqui.
///
/// OS PIXELS FORAM MEDIDOS NAS FOLHAS (`pedido/304/gera_sobrancelhas.py`, que escreve o `Assets/Data/sobrancelhas.json`), so nas 13
/// folhas do molde humano das racas com cabelo, conferidas quadro a quadro, e nas 3 folhas do corpo MUSCULOSO de forma (o USSJ grau 2 e 3
/// e o Lendario: uma folha inteira por cima do corpo, e a sobrancelha que se ve e a dela). Cada pixel leva pra onde fica a testa (o Super Saiyajin 3
/// pinta a sobrancelha com a pele de cima) e se ele some no SSJ3 (o traco unico do olho fechado e a palpebra: fica). O json traz tambem o
/// tom mais frequente de cada folha de cabelo -- a cor "de que e feito este cabelo", que a tinta do cabelo transforma na cor da tela.
///
/// AS MASCARAS NASCEM NA PARTIDA DO PROCESSO (`Aquecimento._Ready`, depois das filas pedidas): 16 texturas criadas e mandadas a placa
/// antes de existir tela, e nao no quadro em que o primeiro corpo de gente e vestido. Como ato do ensaio do lobby elas chegavam tarde:
/// a tela de criacao veste um boneco antes de o ensaio rodar, e quem entra depressa no mundo ve os primeiros corpos com ele ainda no meio.
/// ==================================================================================================================
/// </summary>
public static class Sobrancelhas
{
	private const string Arquivo = "res://Assets/Data/sobrancelhas.json";

	private static Dictionary<string, ImageTexture>? _mascaras;
	private static Dictionary<string, Vector3>? _cores;

	/// <summary>Quem leu o arquivo primeiro: "o aquecimento" (a partida do processo) ou "um corpo" (o primeiro boneco vestido). So pra bancada.</summary>
	public static string QuemLeuPrimeiroDeTeste { get; private set; } = "";

	/// <summary>Quantas mascaras de corpo estao montadas. So pra bancada.</summary>
	public static int MascarasDeTeste => _mascaras?.Count ?? 0;

	/// <summary>A PARTIDA DO PROCESSO (`Aquecimento._Ready`): le o arquivo e monta as mascaras, antes de qualquer boneco ser vestido.</summary>
	public static void Montar() => Ler("o aquecimento");

	/// <summary>A mascara da folha de corpo (o caminho do `.tres`), ou nula: folha sem sobrancelha medida fica como sempre foi.</summary>
	public static Texture2D? Mascara(string folhaDoCorpo)
	{
		Ler("um corpo");
		return _mascaras!.GetValueOrDefault(folhaDoCorpo);
	}

	/// <summary>O tom mais frequente da arte desta folha de cabelo (0..1), ou nulo pra folha que o json nao conhece.</summary>
	public static Vector3? CorDaArte(string folhaDoCabelo)
	{
		Ler("um corpo");
		return _cores!.TryGetValue(folhaDoCabelo, out Vector3 c) ? c : Cabelos480.CorDaArte(folhaDoCabelo);
	}

	/// <summary>
	/// A TABELA, LIDA UMA VEZ. Falha alto e nao em silencio (o molde da `ArteDeEstrela`): sem o arquivo, nenhuma sobrancelha muda de cor e
	/// o aviso diz o comando que o refaz.
	/// </summary>
	private static void Ler(string quem)
	{
		if (_mascaras != null) return;
		QuemLeuPrimeiroDeTeste = quem;
		_mascaras = [];
		_cores = [];
		if (!Godot.FileAccess.FileExists(Arquivo))
		{
			GD.PushWarning("[sobrancelhas] sem sobrancelhas.json -- rode: python pedido/304/gera_sobrancelhas.py");
			return;
		}
		Variant json = Json.ParseString(Godot.FileAccess.GetFileAsString(Arquivo));
		if (json.VariantType != Variant.Type.Dictionary)
		{
			GD.PushWarning("[sobrancelhas] sobrancelhas.json nao e um objeto -- as sobrancelhas ficam na cor da folha");
			return;
		}
		var raiz = (Godot.Collections.Dictionary)json;
		foreach ((Variant folha, Variant v) in (Godot.Collections.Dictionary)raiz["corpos"])
		{
			var d = (Godot.Collections.Dictionary)v;
			var tamanho = (Godot.Collections.Array)d["tamanho"];
			int w = (int)tamanho[0], h = (int)tamanho[1];
			var px = (Godot.Collections.Array)d["px"];
			// RGB8: R = e sobrancelha; G = some no SSJ3; B = a direcao da testa x 64 (0 cima, 1 direita, 2 baixo, 3 esquerda)
			byte[] dados = new byte[w * h * 3];
			for (int i = 0; i + 2 < px.Count; i += 3)
			{
				int x = (int)px[i], y = (int)px[i + 1], codigo = (int)px[i + 2];
				int o = (y * w + x) * 3;
				dados[o] = 255;
				dados[o + 1] = (byte)((codigo & 4) != 0 ? 255 : 0);
				dados[o + 2] = (byte)((codigo & 3) * 64);
			}
			_mascaras[(string)folha] = ImageTexture.CreateFromImage(Image.CreateFromData(w, h, false, Image.Format.Rgb8, dados));
		}
		foreach ((Variant folha, Variant v) in (Godot.Collections.Dictionary)raiz["cabelos"])
		{
			Color c = Color.FromHtml("#" + (string)v);
			_cores[(string)folha] = new Vector3(c.R, c.G, c.B);
		}
	}
}
