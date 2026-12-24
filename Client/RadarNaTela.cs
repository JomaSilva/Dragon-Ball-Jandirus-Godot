using Godot;
using Jandirus.Core.Magic;

namespace Jandirus.Client;

/// <summary>
/// O DISCO DO DRAGON RADAR, no canto inferior direito do HUD.
///
/// O dono (2026-10-10): *"quando tiver radar do dragao no canto inferior direito vai aparecer um circulo
/// igual um radar com as bolinhas amarelas a onde as esferas estao em relacao a voce"*.
///
/// ============================ ELE SO DESENHA O QUE O SERVIDOR MANDOU ============================
/// O disco aparece quando o `GameClient.RadarLigado` acende -- e quem acende e o pacote
/// `S2C.RadarDeEsferas`, que so sai pra quem tem o Dragon Radar na mochila. Nao ha conta de mochila aqui,
/// nem leitura das esferas que a zona desenha no chao: sem o pacote, este node nao sabe de esfera nenhuma.
///
/// VOCE E O CENTRO, O NORTE E EM CIMA. Cada bolinha amarela e uma esfera ACORDADA deste mundo, na direcao
/// e na distancia dela (`RadarDeEsferas.NoDisco`); a que esta alem do alcance fica presa na borda, menor,
/// do lado certo. A que alguem carrega ganha um anel; as que estao na SUA mao ficam em roda do centro.
/// Um clique no disco troca o alcance (`RadarDeEsferas.AlcancesEmTiles`), como o botao do radar do anime.
///
/// (2026-12-19, o pedido 457) A carcaca e a grade verde vem do sprite montado. O feixe, o brilho e as
/// esferas continuam no canvas, sempre em relacao ao centro do vidro, abaixo do botao.
///
/// ================================================================================================
///
/// O LUGAR: um quadrado de <see cref="Diametro"/> px a <see cref="Margem"/> px do canto. O convite do
/// torneio, que mora no mesmo canto, encosta a esquerda dele enquanto o disco esta na tela
/// (<see cref="LarguraOcupada"/>); o seletor de pagamento do modo de construir fica ACIMA.
/// </summary>
public partial class RadarNaTela : Control
{
	/// <summary>O lado do quadrado que o disco ocupa, em px de tela.</summary>
	public const float Diametro = 170f;

	/// <summary>A folga entre o disco e as bordas direita e de baixo da tela -- a mesma dos paineis do HUD.</summary>
	public const float Margem = 14f;

	public static RadarNaTela? Instancia { get; private set; }

	/// <summary>
	/// QUANTO DO CANTO INFERIOR DIREITO O DISCO TOMA AGORA, na horizontal (0 com ele escondido). Quem divide
	/// o canto com ele (o convite do torneio) se afasta isto da borda.
	/// </summary>
	public static float LarguraOcupada => Instancia is { Visible: true } ? Diametro + Margem + 8f : 0f;

	// (2026-12-19, o pedido 457) Os 93 px opacos de altura do sprite de 96 cabem no mesmo quadrado.
	// O vidro vai de (11,18) a (84,87). O alcance deixa espaco pro brilho e pro anel da esfera carregada.
	private static readonly Rect2 Aparelho = new(-3, -2, 176, 176);
	private const float Escala = 176f / 96f;
	private const float RaioVidro = 35f * Escala;
	private Texture2D _radar = null!;
	private readonly Godot.Bitmap _recorte = new();
	private static readonly Color Letra = new("eefff3");
	private static readonly Color Sombra = new("0a2716");
	private static readonly Color Feixe = new("7dffa8");
	private static readonly Color Eu = new("e9fff0");
	public static readonly Color Amarelo = new("ffd23a");
	// (2026-10-21) As Black Star em VERMELHO, as comuns em amarelo (dono: *"faca no radar do dragao vermelho ser as black star dragon ball
	// e amarelo as normais"*).
	public static readonly Color Vermelho = new("ff3b30");
	private static readonly Color Contorno = new("3a2a00d9");

	/// <summary>(2026-10-21) DEFEITO INJETADO (robo `--diagnegra`): o disco ignora a marca da Black Star e pinta tudo de amarelo, o jogo de
	/// antes. Falso em jogo, sempre.</summary>
	public static bool PintaTudoDeAmareloDeTeste;

	/// <summary>A tinta de um ponto: vermelho a Black Star, amarelo a comum.</summary>
	public static Color TintaDo(Ponto p) => p.Negra && !PintaTudoDeAmareloDeTeste ? Vermelho : Amarelo;

	/// <summary>O degrau do zoom. Do PROCESSO, e nao do node: relogar nao devolve o alcance de fabrica.</summary>
	private static int _degrau = RadarDeEsferas.AlcanceDeFabrica;

	private static readonly string[] Rotulos = [.. RadarDeEsferas.AlcancesEmTiles.Select(t => $"{t} tiles")];

	private readonly float[] _larguras = new float[Rotulos.Length];
	private double _varredura;
	private Font? _fonte;

	/// <summary>Um ponto do disco, ja em pixels deste node. E o que o `_Draw` pinta -- e o que a bancada le.</summary>
	public readonly record struct Ponto(Vector2 Onde, bool NaBorda, bool Carregada, bool Comigo, bool Negra = false);

	private readonly List<Ponto> _pontos = [];

	/// <summary>Os pontos que o ultimo quadro desenhou. So pras bancadas.</summary>
	public IReadOnlyList<Ponto> PontosDeTeste => _pontos;

	/// <summary>O alcance em uso, em tiles. So pras bancadas.</summary>
	public int AlcanceDeTeste => RadarDeEsferas.AlcancesEmTiles[_degrau];

	/// <summary>O centro do disco e o raio util (onde a borda prende os sinais), em pixels deste node.</summary>
	public Vector2 Centro => Aparelho.Position + new Vector2(48, 53) * Escala;
	public float RaioUtil => RaioVidro - 10f;

	public override void _Ready()
	{
		Instancia = this;
		AnchorLeft = AnchorRight = AnchorTop = AnchorBottom = 1;
		OffsetLeft = -(Diametro + Margem);
		OffsetRight = -Margem;
		OffsetTop = -(Diametro + Margem);
		OffsetBottom = -Margem;
		MouseFilter = MouseFilterEnum.Stop;
		TextureFilter = TextureFilterEnum.Nearest;
		_radar = GD.Load<Texture2D>("res://Assets/UI/RadarDoDragao.png");
		using var imagem = _radar.GetImage();
		if (imagem != null && !imagem.IsEmpty()) _recorte.CreateFromImageAlpha(imagem);
		TooltipText = "Dragon Radar: as Esferas do Dragão ACORDADAS deste mundo. Você é o centro; o norte é em cima.\n"
					+ "Clique para trocar o alcance.";
		_fonte = ThemeDB.FallbackFont;
		for (int i = 0; i < Rotulos.Length; i++)
			_larguras[i] = _fonte.GetStringSize(Rotulos[i], HorizontalAlignment.Left, -1, 10).X;
		Visible = false;
	}

	public override void _ExitTree()
	{
		if (Instancia == this) Instancia = null;
	}

	// (2026-12-19, o pedido 457) O botao de cima e o disco aceitam o clique. A parte transparente deixa marcar alvo no mundo.
	public override bool _HasPoint(Vector2 ponto)
	{
		if (!new Rect2(Vector2.Zero, Size).HasPoint(ponto)) return false;
		Vector2I pixel = (Vector2I)((ponto - Aparelho.Position) / Escala);
		return _recorte.GetSize() != Vector2I.Zero && _recorte.GetBit(pixel.X, pixel.Y);
	}

	public override void _GuiInput(InputEvent e)
	{
		if (e is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) return;
		TrocarOAlcance();
		AcceptEvent();
	}

	/// <summary>O proximo degrau do zoom, dando a volta. O clique no disco; publico pra bancada.</summary>
	public void TrocarOAlcance() => _degrau = (_degrau + 1) % RadarDeEsferas.AlcancesEmTiles.Length;

	/// <summary>DEFEITO INJETADO (bancada --diagmapa): o disco continua na tela por baixo da janela de desejos.</summary>
	public static bool DiscoPorBaixoDaJanelaDeTeste;

	public override void _Process(double delta)
	{
		GameClient? cli = GameClient.Instance;

		// A JANELA DE DESEJOS MORA NO MESMO CANTO, e em 1280x720 nao sobra altura pras duas: ela cobria o disco
		// pela metade. Com a janela aberta o disco sai (com o dragao de pe as sete esferas estao aos pes de quem
		// invocou: ele nao teria o que contar) e volta sozinho quando ela fecha.
		bool ligado = cli is { RadarLigado: true, Connected: true }
					  && (DiscoPorBaixoDaJanelaDeTeste || MenuDeDesejos.Instancia is not { NaTela: true });
		if (Visible != ligado) Visible = ligado;
		if (!ligado) return;

		_varredura = (_varredura + delta * Math.Tau / RadarDeEsferas.SegundosPorVolta) % Math.Tau;
		Recalcular(cli!);
		QueueRedraw();
	}

	/// <summary>
	/// Onde cada sinal cai, em pixels. Fora do `_Draw` porque a bancada precisa da MESMA lista que foi
	/// pintada -- e reusando a lista, pra nao alocar por quadro.
	/// </summary>
	private void Recalcular(GameClient cli)
	{
		_pontos.Clear();

		// OS SINAIS SAO DESTE MUNDO? Depois de trocar de zona os antigos nao valem -- ver `ZonaDoRadar`.
		if (cli.ZonaDoRadar != cli.Zone.Hash || World.Instancia?.PosicaoLocal is not { } eu) return;

		float alcance = RadarDeEsferas.AlcanceEmPx(_degrau), raio = RaioUtil;
		IReadOnlyList<SinalDeEsfera> sinais = cli.SinaisDoRadar;
		int comigo = 0;
		for (int i = 0; i < sinais.Count; i++)
		{
			SinalDeEsfera s = sinais[i];
			if (s.Comigo)
			{
				// AS QUE EU CARREGO ficam em roda do centro, e nao em cima dele: tres na mao tem que ler tres.
				float a = comigo++ * (Mathf.Tau / 7f) - Mathf.Pi / 2f;
				_pontos.Add(new Ponto(Centro + new Vector2(MathF.Cos(a), MathF.Sin(a)) * 11f, false, true, true, s.Negra));
				continue;
			}

			(float x, float y, bool naBorda) = RadarDeEsferas.NoDisco(s.X - eu.X, s.Y - eu.Y, alcance);
			_pontos.Add(new Ponto(Centro + new Vector2(x, y) * raio, naBorda, s.Carregada, false, s.Negra));
		}
	}

	public override void _Draw()
	{
		Vector2 c = Centro;
		float r = RaioVidro - 2f;
		DrawTextureRect(_radar, Aparelho, false);

		// A VARREDURA: a linha da frente e o rastro que apaga atras dela.
		const int Rastro = 16;
		for (int i = Rastro; i >= 0; i--)
		{
			double ang = _varredura - i * 0.055;
			float forca = 1f - i / (float)(Rastro + 1);
			DrawLine(c, c + new Vector2((float)Math.Cos(ang), (float)Math.Sin(ang)) * r,
					 new Color(Feixe, i == 0 ? 0.75f : 0.22f * forca * forca), i == 0 ? 1.6f : 3.2f);
		}

		// (2026-12-19, o pedido 457) Os rotulos ficam sobre o metal e os sinais tem a ultima palavra dentro do vidro.
		if (_fonte != null)
		{
			Legenda("N", new Vector2(c.X - 4f, 26f), 11);
			Legenda(Rotulos[_degrau], new Vector2(Mathf.Round(c.X - _larguras[_degrau] / 2f), 164f), 10);
		}

		// EU, no centro -- ANTES dos sinais: a esfera que esta em cima de mim tem de aparecer por cima do ponto.
		DrawCircle(c, 3.4f, Contorno);
		DrawCircle(c, 2.4f, Eu);

		// OS SINAIS. O que a varredura acabou de varrer brilha um instante -- e o "ping" do aparelho.
		for (int i = 0; i < _pontos.Count; i++)
		{
			Ponto p = _pontos[i];
			Vector2 d = p.Onde - c;
			double atras = (_varredura - Math.Atan2(d.Y, d.X) + Math.Tau * 2) % Math.Tau;
			float brilho = p.Comigo ? 0f : (float)Math.Exp(-atras * 1.6);
			float raio = p.Comigo ? 2.8f : p.NaBorda ? 3.2f : 4.4f;

			Color tinta = TintaDo(p);
			if (brilho > 0.05f) DrawCircle(p.Onde, raio + 4f, new Color(tinta, 0.30f * brilho));
			DrawCircle(p.Onde, raio + 1.2f, Contorno);
			DrawCircle(p.Onde, raio, p.NaBorda ? tinta.Darkened(0.12f) : tinta);
			if (p.Carregada && !p.Comigo) DrawArc(p.Onde, raio + 3.2f, 0, Mathf.Tau, 20, tinta, 1.2f, true);
		}
	}

	private void Legenda(string texto, Vector2 posicao, int tamanho)
	{
		DrawStringOutline(_fonte!, posicao, texto, HorizontalAlignment.Left, -1, tamanho, 3, Sombra);
		DrawString(_fonte!, posicao, texto, HorizontalAlignment.Left, -1, tamanho, Letra);
	}
}
