using Godot;
using Jandirus.Net;

namespace Jandirus.Client;

/// <summary>
/// (2026-11-01, o pedido 216) O AVISO URGENTE NA TELA -- o dono: *"o player deus da destruição recebe um aviso urgente q alguem ta matando um
/// kaioshin"*. Um cartao VERMELHO na pilha dos pedidos (o canto inferior direito, a mesma do aviso do jornal), aceso por toda fala do servidor
/// no tom `Fala.AvisoUrgente`; a linha sai no chat tambem, pintada (`Chat`). O aviso mais novo troca o texto (o chat guarda todos), e o cartao
/// some no "Ciente" ou em <see cref="SegundosNaTela"/> s. Quem fala nesse tom e o servidor (`GameServer.VidaLigada.cs`).
/// </summary>
public partial class AvisoUrgenteNaTela : PanelContainer
{
	public static AvisoUrgenteNaTela? Instancia { get; private set; }

	/// <summary>Quanto o cartao fica na tela sem ninguem tocar -- o dobro do aviso do jornal: este e o aviso que nao se pode perder.</summary>
	public const double SegundosNaTela = 90;

	/// <summary>O vermelho do aviso -- o mesmo da linha do chat (`Chat.CorDoUrgente`).</summary>
	public static readonly Color Vermelho = new(Chat.CorDoUrgente);

	private Label _texto = null!;
	private double _restante;

	public bool NaTela => Visible;
	public string TextoDesenhado => _texto.Text;

	public override void _Ready()
	{
		Instancia = this;
		CustomMinimumSize = new Vector2(300, 0);
		var caixa = new StyleBoxFlat
		{
			BgColor = new Color(0.22f, 0.03f, 0.08f, 0.94f),
			BorderColor = Vermelho,
			ShadowColor = new Color(1f, 0.23f, 0.42f, 0.35f),
			ShadowSize = 10,
		};
		caixa.SetBorderWidthAll(2);
		caixa.SetCornerRadiusAll(5);
		caixa.SetContentMarginAll(10);
		AddThemeStyleboxOverride("panel", caixa);
		MouseFilter = MouseFilterEnum.Stop;

		var v = new VBoxContainer();
		v.AddThemeConstantOverride("separation", 6);
		AddChild(v);
		var titulo = new Label { Text = "AVISO URGENTE" };
		titulo.AddThemeFontSizeOverride("font_size", 15);
		titulo.AddThemeColorOverride("font_color", Vermelho);
		v.AddChild(titulo);
		_texto = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(276, 0) };
		_texto.AddThemeFontSizeOverride("font_size", 13);
		_texto.AddThemeColorOverride("font_color", new Color(1f, 0.9f, 0.92f));
		v.AddChild(_texto);
		var botoes = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
		v.AddChild(botoes);
		var ciente = new Button { Text = "Ciente" };
		ciente.Pressed += Esconder;
		botoes.AddChild(ciente);

		Visible = false;
		SetProcess(false);
		if (GameClient.Instance is { } cli) cli.Falou += AoOuvir;
	}

	public override void _ExitTree()
	{
		if (GameClient.Instance is { } cli) cli.Falou -= AoOuvir;
		if (Instancia == this) Instancia = null;
	}

	/// <summary>So o tom urgente acende o cartao; o texto ja chega na lingua desta tela (`GameClient`, `Idioma.DoServidor`).</summary>
	private void AoOuvir(Protocol.Fala canal, string quem, string texto)
	{
		if (canal != Protocol.Fala.AvisoUrgente) return;
		_texto.Text = texto;
		_restante = SegundosNaTela;
		Visible = true;
		SetProcess(true);
	}

	public override void _Process(double delta)
	{
		_restante -= delta;
		if (_restante <= 0) Esconder();
	}

	public void Esconder()
	{
		Visible = false;
		SetProcess(false);
	}
}

/// <summary>
/// (2026-12-11, o pedido 373) O ANUNCIO DO ADMIN NO MEIO DA TELA -- o dono: *"faca com q announcement de adm apareca no meio da tela dos
/// jogadores e nao so no chat"*, *"em baixo da mensagem no centro da tela dos jogadores, vai tocar esse video ... em loop ate a mensagem
/// sair da tela"* e *"quando o audio terminar o anuncio termina tb"*. A frase vermelha no meio da tela, o video do dono embaixo dela dando
/// a volta e o som do anuncio, acesos por toda fala do servidor no tom `Fala.AnuncioDoAdmin` (o `/announce`, o cartao "Aviso ao
/// servidor" e o `anunciar` do terminal); a linha sai no chat tambem, vermelha e grande (`Chat`). Mora neste arquivo, ao lado do cartao
/// do aviso urgente (o outro aviso que acende uma tela): a casa nao cria arquivo novo.
///
/// A CAMADA FICA SEMPRE ACESA, e quem abre e fecha e a RAIZ, um filho: o preludio do Super Saiyajin 2 apaga toda camada acesa e acende
/// de novo no fim (`FundoDaEstreia`), e uma tela que fechasse no meio dele voltaria acesa, com a frase velha e o video parado.
///
/// O FIM VAI PELO RELOGIO DO JOGO, e nao pelo `Finished` do som: a tela fica o comprimento do som (o `GetLength` do mp3, uns 5,9 s -- o
/// dono disse 5), contado com o `delta` de cada quadro desde o quadro em que a fala chegou, o da chegada incluso. O `Finished` vem do
/// misturador de audio, que anda no relogio de parede (e, nas bancadas, no driver mudo). Ao fechar, o video e o som param juntos. Sem
/// o som (o mp3 sem o import do Godot) a tela fica <see cref="SegundosSemSom"/> s, e o log avisa.
///
/// A CUTSCENE DE TRANSFORMACAO tira da tela a interface que mostra algo quando nasce (`Transformacao.TirarAInterfaceDaTela`): o anuncio
/// que ja estava aberto sai com ela (o som continua, e o anuncio novo que chega com ele fora da tela fica fora tambem) e volta quando a
/// raiz apaga ou a cena acaba; o que chega com a tela fechada aparece por cima da cena.
/// </summary>
public partial class AnuncioNaTela : CanvasLayer
{
	public static AnuncioNaTela? Instancia { get; private set; }

	/// <summary>O video do dono, em pe (282x498, uns 3,9 s, sem som). Theora: o Godot o le direto, sem import.</summary>
	public const string CaminhoDoVideo = "res://Assets/videos/CkTlB85U.ogv";

	/// <summary>O som do anuncio (uns 5,9 s). O comprimento dele e o tempo da tela.</summary>
	public const string CaminhoDoSom = "res://Assets/Sounds/Anuncio/ALERTA DE RESENHA.mp3";

	/// <summary>O tempo na tela quando o som nao carregou: os 5 s que o dono disse.</summary>
	public const double SegundosSemSom = 5;

	/// <summary>A letra da frase do meio da tela (a do chat e 15, e a da linha do anuncio nele, `Chat.TamanhoDoAnuncio`).</summary>
	public const int TamanhoDaLetra = 40;

	/// <summary>A altura do video, na base de 1280x720 da tela. A largura segue a proporcao do arquivo.</summary>
	public const float AlturaDoVideo = 288;

	/// <summary>A largura da frase, que quebra em linhas.</summary>
	private const float LarguraDaFrase = 900;

	private Control _raiz = null!;
	private Label _frase = null!;
	private VideoStreamPlayer _video = null!;
	private AudioStreamPlayer _som = null!;
	private double _aberto, _duracao;

	public bool NaTela => _raiz.Visible;
	public string TextoDesenhado => _frase.Text;

	// as pecas, pra bancada (`--diagadmin`)
	public Control RaizDeTeste => _raiz;
	public Label FraseDeTeste => _frase;
	public VideoStreamPlayer VideoDeTeste => _video;
	public AudioStreamPlayer SomDeTeste => _som;

	/// <summary>Quantas vezes a tela abriu (ou recomecou) desde que nasceu. SO PRA BANCADA (`--diagadmin`).</summary>
	public int AcesosDeTeste { get; private set; }

	public override void _Ready()
	{
		Instancia = this;
		Layer = 7;   // acima do painel (1), do chat (2), do menu (3) e das telas (4 a 6); abaixo da pausa (20) e do carregamento (90)

		// nenhuma peca prende o mouse: a tela inteira fica por cima do jogo, e o clique e a roda passam
		_raiz = new Control { MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
		_raiz.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		AddChild(_raiz);
		var meio = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		meio.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_raiz.AddChild(meio);
		var coluna = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		coluna.AddThemeConstantOverride("separation", 12);
		meio.AddChild(coluna);

		// a frase: a linha como chegou (ja na lingua desta tela), no vermelho do chat, com o contorno da legenda
		_frase = Tema.Legenda("", new Color(Chat.CorDoAnuncio), TamanhoDaLetra);
		_frase.AddThemeConstantOverride("outline_size", 8);
		_frase.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		_frase.HorizontalAlignment = HorizontalAlignment.Center;
		_frase.CustomMinimumSize = new Vector2(LarguraDaFrase, 0);
		_frase.AutoTranslateMode = Node.AutoTranslateModeEnum.Disabled;
		_frase.MouseFilter = Control.MouseFilterEnum.Ignore;
		coluna.AddChild(_frase);

		// o video, embaixo da frase e no meio dela
		_video = new VideoStreamPlayer
		{
			Stream = GD.Load<VideoStream>(CaminhoDoVideo),
			Loop = true,
			Expand = true,
			CustomMinimumSize = new Vector2(AlturaDoVideo * 282f / 498f, AlturaDoVideo),
			SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		coluna.AddChild(_video);

		// o som pela porta dos sons (`SonsPresos`), no barramento Master: o dos efeitos fica mudo no espaco
		_som = new AudioStreamPlayer { Stream = SonsPresos.Carregar(CaminhoDoSom), Bus = "Master" };
		AddChild(_som);
		if (_som.Stream == null)
			GD.PushWarning($"[anuncio] o som {CaminhoDoSom} nao carregou (falta o import do Godot?): o anuncio fica {SegundosSemSom} s na tela");

		if (GameClient.Instance is { } cli) cli.Falou += AoOuvir;
	}

	public override void _ExitTree()
	{
		if (GameClient.Instance is { } cli) cli.Falou -= AoOuvir;
		if (Instancia == this) Instancia = null;
	}

	/// <summary>
	/// So o tom do anuncio acende a tela; o texto ja chega na lingua desta tela (`GameClient`, `Idioma.DoServidor`). O anuncio que chega com
	/// outro na tela RECOMECA: a frase nova, o tempo do zero, o video e o som do comeco (o `Play` dos dois comeca do inicio, mesmo tocando).
	/// </summary>
	private void AoOuvir(Protocol.Fala canal, string quem, string texto)
	{
		if (canal != Protocol.Fala.AnuncioDoAdmin) return;
		_frase.Text = texto;
		_aberto = 0;
		double doSom = _som.Stream?.GetLength() ?? 0;
		_duracao = doSom > 0 ? doSom : SegundosSemSom;
		_raiz.Visible = true;
		_video.Play();
		_som.Play();   // um som de cada vez: o Play corta o que ainda tocava e comeca do inicio
		AcesosDeTeste++;
	}

	/// <summary>O tempo da tela, no relogio do jogo. O quadro da chegada conta: a fala chega antes deste `_Process`, no do `GameClient`.</summary>
	public override void _Process(double delta)
	{
		if (!_raiz.Visible) return;
		_aberto += delta;
		if (_aberto >= _duracao) Fechar();
	}

	/// <summary>A tela fecha: a raiz apaga, e o video e o som param juntos.</summary>
	private void Fechar()
	{
		_raiz.Visible = false;
		_video.Stop();   // em volta, o video daria voltas escondido pra sempre
		_som.Stop();   // o misturador anda no relogio de parede: o fim do som que ainda nao tocou para aqui, com a tela
	}
}
