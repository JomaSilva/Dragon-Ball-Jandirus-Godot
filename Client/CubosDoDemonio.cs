using Godot;
using Jandirus.Core.Races;

namespace Jandirus.Client;

// (2026-12-16, o pedido 406) Uma foto composta no proprio renderizador preserva roupa, tons, pose e altura.
// Cada frente da malha carrega o seu trecho dessa foto. As duas faces expostas giram em profundidade.
// O tempo e so visual, o salto e a esquiva ja foram resolvidos no servidor.
public partial class CubosDoDemonio : Node2D, INaoSomeComOCorpo
{
	private const int Lado = 48, Passo = 3;
	private const float Metade = Lado / 2f;
	private static readonly Vector2 Centro = new(Metade, Metade);
	private static Shader? _relevo;
	private CharacterVisual _vis = null!;
	private Node2D _ator = null!;
	private Vector2 _origem, _chegada, _altura;
	private bool _devolver, _chegou;
	private uint _camada;
	private double _tempo;
	private Texture2D _foto = null!;
	private Color[] _cores = [];
	private readonly Vector2[] _uv = new Vector2[4], _face = new Vector2[4];
	private readonly Color[] _tom = new Color[4];

	internal static int CriadosDeTeste { get; private set; }
	internal static float FaseDeTeste = -1;
	internal bool EsquivaDeTeste { get; private set; }
	internal int CorpoDeTeste { get; private set; }

	// (2026-12-16, o pedido 406) Na frente o pixel vem intacto. Ao girar, cada celula ocupada ganha faces inteiras, sem furos.
	// A luz e a sombra nos chanfros seguem o giro e deixam de aparecer quando as faces se assentam.
	private const string Relevo = """
		shader_type canvas_item;
		render_mode unshaded;
		varying vec4 face;
		void vertex() { face = COLOR; }
		void fragment() {
			vec4 texel = texture(TEXTURE, UV);
			vec2 local = fract(UV * 16.0);
			float giro = face.a;
			float solto = smoothstep(0.0, 0.14, giro);
			float alfa = 1.0 - smoothstep(0.68, 0.998, giro);
			vec2 canto = floor(UV * 16.0) * 3.0;
			vec4 meio = texture(TEXTURE, (canto + vec2(1.5,1.5))/48.0)
				+ texture(TEXTURE, (canto + vec2(0.5,1.5))/48.0)
				+ texture(TEXTURE, (canto + vec2(2.5,1.5))/48.0)
				+ texture(TEXTURE, (canto + vec2(1.5,0.5))/48.0)
				+ texture(TEXTURE, (canto + vec2(1.5,2.5))/48.0);
			float bloco = step(1.5, meio.a);
			vec3 pigmento = meio.rgb / max(1.0, meio.a);
			vec3 frente = mix(pigmento * 0.82, texel.rgb, texel.a);
			float costura = min(min(local.x,local.y),min(1.0-local.x,1.0-local.y));
			float tamanho = max(fwidth(local.x),fwidth(local.y));
			float luz = smoothstep(0.0,min(0.14,tamanho * 0.45),costura);
			bool principal = face.r > 0.999 && face.g > 0.999 && face.b > 0.999;
			vec3 cor = principal ? frente : face.rgb * (0.84 + 0.22 * (1.0 - local.y));
			float borda = (1.0 - luz) * solto;
			float risco = smoothstep(0.94,1.0,1.0 - min(local.x, local.y)) * solto;
			COLOR = vec4(cor * (1.0 - 0.43 * borda) + 0.23 * risco, mix(texel.a,bloco,solto) * alfa);
		}
		""";

	internal static bool Elegivel(Node2D corpo) => corpo.GetNodeOrNull<CharacterVisual>("Visual") is { } v
		&& EvolucaoDemonio.EhCorpoEvoluido(v.CorpoParaZanzoken);

	internal static bool Iniciar(Node2D corpo, Vector2 origem, Vector2 destino, bool esquiva)
	{
		if (corpo.GetNodeOrNull<CharacterVisual>("Visual") is not { } vis) return false;
		int indice = vis.CorpoParaZanzoken;
		if (!EvolucaoDemonio.EhCorpoEvoluido(indice)) return false;
		if (corpo.GetNodeOrNull<CubosDoDemonio>(nameof(CubosDoDemonio)) is { } anterior) anterior.Encerrar();
		if (!vis.IsVisibleInTree() || vis.VisibilityLayer == 0) return false;
		var foto = vis.Fotografar();
		if (foto.GetChildCount() == 0) { foto.Free(); return false; }
		var quadro = new SubViewport
		{
			Size = new Vector2I(Lado, Lado), TransparentBg = true, Disable3D = true,
			RenderTargetUpdateMode = SubViewport.UpdateMode.Once,
			CanvasItemDefaultTextureFilter = Viewport.DefaultCanvasItemTextureFilter.Nearest,
		};
		foto.Position = Centro;
		quadro.AddChild(foto);
		_relevo ??= new Shader { Code = Relevo };
		static Color Cor(Jandirus.Core.Appearance.Rgb rgb) => new(rgb.R / 255f, rgb.G / 255f, rgb.B / 255f);
		Color prim = Cor(vis.Roxo430), sec = Cor(vis.Vermelho430);
		var efeito = new CubosDoDemonio
		{
			Name = nameof(CubosDoDemonio), Material = new ShaderMaterial { Shader = _relevo },
			TextureFilter = TextureFilterEnum.Nearest, ZIndex = vis.ZIndex, EsquivaDeTeste = esquiva, CorpoDeTeste = indice,
			_vis = vis, _ator = corpo, _origem = origem, _chegada = destino, _altura = vis.Position, _devolver = true,
			// (2026-12-18, o pedido 430) Arestas claras e faces em sombra da mesma dupla de cores do corpo.
			_cores = [prim.Lightened(0.35f), sec, prim.Darkened(0.32f), sec.Lightened(0.4f)],
		};
		efeito.AddChild(quadro);
		corpo.AddChild(efeito);
		efeito._foto = quadro.GetTexture();
		// (2026-12-16, o pedido 406) A esquiva comum e a gosma guardam e restauram Visible.
		// Os cubos so tiram o desenho da camada. Assim nenhum dos dois herda uma pose invisivel.
		efeito._camada = vis.VisibilityLayer;
		vis.VisibilityLayer = 0;
		CriadosDeTeste++;
		return true;
	}

	private void Encerrar()
	{
		Devolver();
		if (GetParent() is { } pai) pai.RemoveChild(this);
		QueueFree();
	}

	private void Devolver()
	{
		if (_devolver && IsInstanceValid(_vis) && _vis.VisibilityLayer == 0) _vis.VisibilityLayer = _camada;
		_devolver = false;
	}

	public override void _ExitTree() => Devolver();

	public override void _Process(double delta)
	{
		if (!IsInstanceValid(_vis) || !_vis.IsVisibleInTree() || _vis.CorpoParaZanzoken != CorpoDeTeste) { Encerrar(); return; }
		_tempo = FaseDeTeste >= 0 ? FaseDeTeste : _tempo + delta / (EsquivaDeTeste ? 0.32 : 0.58);
		if (_tempo >= 1) { Encerrar(); return; }
		// (2026-12-16, o pedido 406) O destino acompanha o jogador quando o movimento ja chegou a esta tela.
		_chegou |= EsquivaDeTeste || _ator.GlobalPosition.DistanceSquaredTo(_chegada) < _ator.GlobalPosition.DistanceSquaredTo(_origem);
		QueueRedraw();
	}

	public override void _Draw()
	{
		if (_foto == null || !_devolver || !IsInstanceValid(_vis)) return;
		float t = (float)_tempo;
		if (t < 0.58f) Fragmentos(ToLocal(_origem + _altura), t / 0.58f, 1);
		if (t > 0.42f) Fragmentos(ToLocal((_chegou ? _ator.GlobalPosition : _chegada) + _vis.Position), (1 - t) / 0.58f, -1);
	}

	private void Fragmentos(Vector2 onde, float fase, float sentido)
	{
		// (2026-12-16, o pedido 406) Uma borda se abre primeiro. O centro e o contorno nao somem em bloco.
		for (int y = 0; y < Lado; y += Passo)
		for (int x = 0; x < Lado; x += Passo)
		{
			var p = new Vector2(x + Passo / 2f, y + Passo / 2f) - Centro;
			int chave = ((x + 3) * 107 + (y + 7) * 53 + x * y * 11) % 701;
			float s = chave / 701f;
			float atraso = Mathf.Clamp((16 - p.X * sentido) * 0.008f + s * 0.19f, 0, 0.43f);
			float a = Mathf.Clamp((fase - atraso) / (1 - atraso), 0, 1);
			float giro = a * a * (3 - 2 * a);
			if (giro > 0.995f) continue;
			float arco = Mathf.Sin(giro * Mathf.Pi);
			Vector2 v = (p + Vector2.Right * (sentido * 6)).Normalized().Rotated((s - 0.5f) * 1.4f);
			float d = (EsquivaDeTeste ? 11 : 24) * (0.7f + s);
			Vector2 c = onde + p + d * giro * v + new Vector2(4 * sentido, -8 * s) * arco;
			float lado = Passo * (1 + arco * (s * 0.45f - 0.08f) - 0.58f * giro * giro);
			float ax = sentido * (0.72f + 0.56f * s) * Mathf.Sqrt(giro);
			float ay = (-0.78f - 0.38f * Mathf.Sin(chave)) * Mathf.Sqrt(giro);
			float az = sentido * (s - 0.5f) * 1.8f * giro;
			Vector2 u = new Vector2(Mathf.Cos(ax), Mathf.Sin(ax) * Mathf.Sin(ay)).Rotated(az) * lado;
			Vector2 w = new Vector2(0, Mathf.Cos(ay)).Rotated(az) * lado;
			Vector2 z = new Vector2(Mathf.Sin(ax), -Mathf.Cos(ax) * Mathf.Sin(ay)).Rotated(az) * lado;
			Vector2 o = c - (u + w + z) * 0.5f;
			_uv[0] = new Vector2(x, y) / Lado;
			_uv[1] = new Vector2(x + Passo, y) / Lado;
			_uv[2] = new Vector2(x + Passo, y + Passo) / Lado;
			_uv[3] = new Vector2(x, y + Passo) / Lado;
			if (giro > 0.008f)
			{
				Cara(o + w, u, z, _cores[chave % 3 == 0 ? 3 : 0], giro);
				Cara(sentido > 0 ? o + u : o, z, w, _cores[1 + chave % 3], giro);
			}
			Cara(o, u, w, Colors.White, giro);
		}
	}

	private void Cara(Vector2 o, Vector2 u, Vector2 w, Color cor, float giro)
	{
		_face[0] = o;
		_face[1] = o + u;
		_face[2] = o + u + w;
		_face[3] = o + w;
		System.Array.Fill(_tom, new Color(cor, giro));
		DrawPrimitive(_face, _tom, _uv, _foto);
	}
}
