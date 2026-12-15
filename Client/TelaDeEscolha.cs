using System.Globalization;
using Godot;
using Jandirus.Core.Skills;
using Jandirus.Net;

namespace Jandirus.Client;

/// <summary>
/// (2026-12-07, o pedido 312) A JANELA DE ESCOLHA DE UMA SKILL -- o `input()` do DM que o port respondia no chat mandando DIGITAR
/// `Skill:argumento`, e o chat do port nao digita verbo (o texto vira fala). O dono: "Telepathy e outras skills como na imagem n estao
/// funcionando como deveriam". Uma janela so pra todas: Telepathy, Observe, Expand_Body, DirectSSJ, Magic_Words, Restore_Youth,
/// Instant_Transmission, Study_Other, Focus_Skill e Write_Teachings.
///
/// ELA NAO DECIDE NADA. Abre quando o servidor manda a escolha (`S2C.EscolhaDaTecnica`, corpo no `Net/FioDaEscolha.cs`), a resposta ao
/// aperto nu; cada opcao e um botao que manda o PEDIDO dela pelo `C2S.Habilidade` de sempre (`Telepathy:#7:`, `Expand_Body:2`). A opcao
/// que pede texto abre a <see cref="CaixaDeTexto"/> (a mensagem da Telepathy, a frase do Magic_Words) e a que pede numero abre o
/// <see cref="TecladoNumerico"/> (a idade do Restore_Youth): o pedido vai com a resposta colada no fim. A janela DIRETA (uma opcao so,
/// que pede valor) abre a caixa sem a lista. Quem confere tudo de novo e o servidor; a resposta vem no chat.
///
/// UMA JANELA POR VEZ, no meio da tela, no tema da tela do Kai Kai: abrir esta fecha a tela de destinos e o menu P, e a tela de destinos
/// fecha esta. Fecha ao escolher, no "Fechar" e no ESC -- com a caixa aberta o ESC tambem fecha tudo (nao se volta pra lista). Nome de
/// gente e frase de jogador (`RotuloCru`/`DetalheCru`) nao passam pelo tradutor; o resto chega em portugues do servidor e se traduz
/// sozinho. Nenhum botao pega o foco do teclado (ENTER e a tecla de falar); so a caixa pega, e ela ja cala os atalhos do jogo
/// (`CaixaDeTexto.Digitando`). Robo: `--diagtelepatia` (`RoboDaTelepatia`).
/// </summary>
public partial class TelaDeEscolha : CanvasLayer
{
	/// <summary>A janela viva, ou nula antes do mundo. E por aqui que o `GameClient` e o robo a alcancam.</summary>
	public static TelaDeEscolha? Instancia { get; private set; }

	/// <summary>DEFEITO INJETADO (robo `--diagtelepatia`): a escolha chega e a janela NAO abre. Falso em jogo, sempre.</summary>
	public static bool NaoAbreDeTeste;

	/// <summary>DEFEITO INJETADO (robo `--diagtelepatia`): o clique numa opcao que pede texto manda so o pedido, sem abrir a caixa.
	/// Falso em jogo, sempre.</summary>
	public static bool SemTextoDeTeste;

	/// <summary>DEFEITO INJETADO (robo `--diagtelepatia`, T5d): a letra de dentro da opcao volta a ser a de painel, sem contorno.
	/// Falso em jogo, sempre.</summary>
	public static bool LetraDePainelDeTeste;

	private const int Largura = 780;
	private const int Margem = 36;

	private Control _raiz = null!;
	private PanelContainer _painel = null!;
	private Label _titulo = null!;
	private Label _subtitulo = null!;
	private VBoxContainer _lista = null!;
	// a caixa de texto ou o teclado, num `CenterContainer` por cima de tudo (o painel da lista sai da frente)
	private CenterContainer? _pergunta;
	private readonly List<Button> _botoes = [];

	public bool Visivel => IsInstanceValid(_raiz) && _raiz.Visible;

	/// <summary>A lista de botoes esta a vista? Falso com a caixa ou o teclado na frente (e na janela direta).</summary>
	public bool ListaNaTela => Visivel && _painel.Visible;

	/// <summary>A ultima escolha que o servidor mandou (aberta ou nao) -- o robo le por aqui.</summary>
	public EscolhaDeTecnica? Escolha { get; private set; }

	/// <summary>Quantas escolhas o servidor ja mandou (abrindo a janela ou nao) -- o robo sabe por aqui que a resposta chegou.</summary>
	public int Recebidas { get; private set; }

	/// <summary>Os botoes das opcoes, na ordem da escolha.</summary>
	public IReadOnlyList<Button> Botoes => _botoes;

	/// <summary>A caixa de texto aberta agora (nula = nenhuma).</summary>
	public CaixaDeTexto? CaixaAberta { get; private set; }

	/// <summary>O teclado numerico aberto agora (nulo = nenhum).</summary>
	public TecladoNumerico? TecladoAberto { get; private set; }

	/// <summary>A pergunta da caixa ou do teclado aberto ("" = nenhum).</summary>
	public string PerguntaAberta { get; private set; } = "";

	/// <summary>O que o ultimo clique mandou ao servidor -- o robo confere o pedido por aqui.</summary>
	public string UltimoPedido { get; private set; } = "";

	public string TituloNaTela => _titulo.Text;

	public string SubtituloNaTela => _subtitulo.Visible ? _subtitulo.Text : "";

	/// <summary>Os textos escritos num botao de opcao, na ordem: o rotulo e, se houver, o detalhe.</summary>
	public static List<Label> TextosDe(Button b) => [.. b.GetChildren().OfType<VBoxContainer>().SelectMany(v => v.GetChildren().OfType<Label>())];

	/// <summary>O robo aperta a opcao `i` pelo sinal do botao, como o clique.</summary>
	public void ClicarDeTeste(int i) => _botoes[i].EmitSignal(BaseButton.SignalName.Pressed);

	public override void _Ready()
	{
		Layer = 5;
		Instancia = this;
		Montar();
	}

	public override void _ExitTree()
	{
		if (Instancia == this) Instancia = null;
	}

	// =====================================================================
	// ABRIR, ESCOLHER E FECHAR
	// =====================================================================
	/// <summary>A escolha do servidor chegou: desenha e abre. O menu do P e a tela de destinos saem da frente (uma janela por vez).</summary>
	public void Abrir(EscolhaDeTecnica e)
	{
		Escolha = e;
		Recebidas++;
		TirarAPergunta();
		Desenhar(e);
		if (NaoAbreDeTeste) return;
		if (MenuJogo.NaFrenteDoJogo) MenuJogo.Instancia?.Fechar();
		TelaDoKaiKai.Instancia?.Fechar();
		_raiz.Visible = true;
		// a janela DIRETA: uma opcao so, que pede um valor -- a caixa (ou o teclado) abre sem a lista
		if (e.Direta && e.Opcoes.Count == 1 && e.Opcoes[0].Valor != ValorDaOpcao.Nenhum) Perguntar(e.Opcoes[0]);
		else _painel.Visible = true;
	}

	public void Fechar()
	{
		TirarAPergunta();
		if (Visivel) _raiz.Visible = false;
	}

	/// <summary>ESC fecha tudo -- o "Nevermind" do menu do DM. Vem antes do ESC da propria caixa, e da no mesmo.</summary>
	public override void _Input(InputEvent evento)
	{
		if (!Visivel) return;
		if (evento is not InputEventKey { Pressed: true, Echo: false } k || k.Keycode != Key.Escape) return;
		Fechar();
		GetViewport().SetInputAsHandled();
	}

	/// <summary>O CLIQUE NUMA OPCAO: a que nao pede nada manda o pedido; a que pede texto ou numero pergunta antes.</summary>
	private void Escolher(OpcaoDeTecnica o)
	{
		if (o.Valor == ValorDaOpcao.Nenhum || (SemTextoDeTeste && o.Valor == ValorDaOpcao.Texto))
		{
			Mandar(o.Pedido);
			return;
		}
		Perguntar(o);
	}

	/// <summary>A CAIXA (texto) OU O TECLADO (numero), no meio da tela; o painel da lista sai da frente.</summary>
	private void Perguntar(OpcaoDeTecnica o)
	{
		TirarAPergunta();
		_painel.Visible = false;
		PerguntaAberta = o.Pergunta;
		_pergunta = new CenterContainer { Name = "Pergunta", AnchorRight = 1, AnchorBottom = 1 };
		if (o.Valor == ValorDaOpcao.Texto)
		{
			// o teto e o que sobra do fio do `C2S.Habilidade` depois do pedido (`Telepathy:#7:` + a mensagem cabem nas 256 letras)
			int teto = Math.Max(1, FioDaHabilidade.MaxId - o.Pedido.Length);
			CaixaAberta = new CaixaDeTexto(o.Pergunta, o.Inicial, teto, texto => Responder(o, texto), Fechar);
			_pergunta.AddChild(CaixaAberta);
		}
		else
		{
			TecladoAberto = new TecladoNumerico(o.Pergunta, o.Min, o.Max,
				v => Mandar(o.Pedido + ((int)v).ToString(CultureInfo.InvariantCulture)), Fechar);
			_pergunta.AddChild(TecladoAberto);
		}
		_raiz.AddChild(_pergunta);
	}

	/// <summary>
	/// A CAIXA CONFIRMOU. A mensagem VAZIA da Telepathy nao vai: o servidor so mandaria a janela direta de novo. (A frase vazia do
	/// Magic_Words vai, e apaga a frase -- a regra dela.)
	/// </summary>
	private void Responder(OpcaoDeTecnica o, string texto)
	{
		if (texto.Trim().Length == 0 && Escolha?.Verbo == "Telepathy") return;
		Mandar(o.Pedido + texto);
	}

	/// <summary>O PEDIDO VAI, e a janela fecha (como o `input()` do DM). O resto e do servidor.</summary>
	private void Mandar(string pedido)
	{
		UltimoPedido = pedido;
		Fechar();   // a janela some no clique
		GameClient.Instance?.SendHabilidade(pedido);
	}

	/// <summary>
	/// A caixa (ou o teclado) SAI DA ARVORE NA HORA, e nao so no fim do quadro: o `_ExitTree` da caixa velha desliga o
	/// `CaixaDeTexto.Digitando`, e uma caixa nova aberta no mesmo quadro (a janela direta por cima da caixa da lista) ficaria com os
	/// atalhos do jogo ligados -- as letras digitadas virariam teclas.
	/// </summary>
	private void TirarAPergunta()
	{
		if (_pergunta != null)
		{
			_raiz.RemoveChild(_pergunta);
			_pergunta.QueueFree();
		}
		_pergunta = null;
		CaixaAberta = null;
		TecladoAberto = null;
		PerguntaAberta = "";
	}

	// =====================================================================
	// MONTAGEM
	// =====================================================================
	private static Label Texto(string texto, int tamanho, Color cor)
	{
		var l = new Label { Text = texto, MouseFilter = Control.MouseFilterEnum.Ignore };
		l.AddThemeFontSizeOverride("font_size", tamanho);
		l.AddThemeColorOverride("font_color", cor);
		return l;
	}

	/// <summary>
	/// (2026-12-08, o pedido 312) A LETRA DE DENTRO DA OPCAO E A DO BOTAO do tema: clara, com o contorno roxo escuro. A de painel
	/// (`Tema.Texto`/`TextoFraco`, sem contorno) sumia na chapa azul clara do botao -- as fotos da calibracao cb1.
	/// </summary>
	private static Label LetraDeBotao(string texto, int tamanho, Color cor, int contorno)
	{
		if (LetraDePainelDeTeste) return Texto(texto, tamanho, Tema.Texto);
		Label l = Texto(texto, tamanho, cor);
		l.AddThemeColorOverride("font_outline_color", Tema.ContornoDaLetraDoBotao);
		l.AddThemeConstantOverride("outline_size", contorno);
		return l;
	}

	private void Montar()
	{
		// A RAIZ NAO PEGA O MOUSE: fora do painel, a tela e do jogo.
		_raiz = new Control { AnchorRight = 1, AnchorBottom = 1, Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
		Tema.Aplicar(_raiz);
		AddChild(_raiz);

		// o painel da tela do Kai Kai: no meio, com a altura da tela, fundo opaco por cima do chat
		_painel = new PanelContainer { Name = "Painel", MouseFilter = Control.MouseFilterEnum.Stop };
		_painel.AddThemeStyleboxOverride("panel", Tema.Caixa(new Color(Tema.Painel, 1f), Tema.Borda, 14));
		_painel.AnchorLeft = 0.5f;
		_painel.AnchorRight = 0.5f;
		_painel.AnchorTop = 0;
		_painel.AnchorBottom = 1;
		_painel.OffsetLeft = -Largura / 2f;
		_painel.OffsetRight = Largura / 2f;
		_painel.OffsetTop = Margem;
		_painel.OffsetBottom = -Margem;
		_raiz.AddChild(_painel);

		var tudo = new VBoxContainer();
		tudo.AddThemeConstantOverride("separation", 6);
		_painel.AddChild(tudo);

		_titulo = Texto("", 22, Tema.Destaque);
		_titulo.HorizontalAlignment = HorizontalAlignment.Center;
		tudo.AddChild(_titulo);
		_subtitulo = Texto("", 13, Tema.TextoFraco);
		_subtitulo.HorizontalAlignment = HorizontalAlignment.Center;
		_subtitulo.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		tudo.AddChild(_subtitulo);
		tudo.AddChild(new HSeparator());

		var rolagem = new ScrollContainer
		{
			Name = "Rolagem",
			SizeFlagsVertical = Control.SizeFlags.ExpandFill,
			HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
		};
		tudo.AddChild(rolagem);
		_lista = new VBoxContainer { Name = "Opcoes", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		_lista.AddThemeConstantOverride("separation", 6);
		rolagem.AddChild(_lista);

		tudo.AddChild(new HSeparator());
		var pe = new HBoxContainer();
		pe.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
		var fechar = new Button { Text = "Fechar", Name = "Fechar", FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(140, 0) };
		fechar.Pressed += Fechar;
		pe.AddChild(fechar);
		tudo.AddChild(pe);
	}

	/// <summary>
	/// REFAZ A LISTA com a escolha de agora. Os nos velhos SAEM da arvore na hora (e nao so no fim do quadro, como o `QueueFree` faria):
	/// o robo que varre a arvore logo depois de um redesenho veria a lista velha junto da nova.
	/// </summary>
	private void Desenhar(EscolhaDeTecnica e)
	{
		_titulo.Text = e.Titulo;
		_subtitulo.Text = e.Subtitulo;
		_subtitulo.Visible = e.Subtitulo.Length > 0;
		foreach (Node n in _lista.GetChildren())
		{
			_lista.RemoveChild(n);
			n.QueueFree();
		}
		_botoes.Clear();
		foreach (OpcaoDeTecnica o in e.Opcoes) _lista.AddChild(Botao(o));
	}

	/// <summary>
	/// UMA OPCAO: um botao com o rotulo e, embaixo, o detalhe em letra pequena. O `Button` so tem uma linha de texto, entao os dois vao em
	/// dois `Label` por cima dele, sem pegar o mouse (o clique e do botao).
	/// </summary>
	private Button Botao(OpcaoDeTecnica o)
	{
		bool comDetalhe = o.Detalhe.Length > 0;
		var b = new Button
		{
			Name = "Opcao" + _botoes.Count,
			FocusMode = Control.FocusModeEnum.None,
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			CustomMinimumSize = new Vector2(0, comDetalhe ? 52 : 36),
		};
		var textos = new VBoxContainer
		{
			AnchorRight = 1,
			AnchorBottom = 1,
			OffsetLeft = 12,
			OffsetRight = -12,
			Alignment = BoxContainer.AlignmentMode.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		textos.AddThemeConstantOverride("separation", 0);
		Label rotulo = LetraDeBotao(o.Rotulo, 15, Tema.LetraDoBotao, 4);
		rotulo.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
		if (o.RotuloCru) rotulo.AutoTranslateMode = Node.AutoTranslateModeEnum.Disabled;   // nome de gente: o tradutor nao mexe
		textos.AddChild(rotulo);
		if (comDetalhe)
		{
			Label detalhe = LetraDeBotao(o.Detalhe, 11, Tema.LetraDoBotaoApagado, 3);
			detalhe.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
			if (o.DetalheCru) detalhe.AutoTranslateMode = Node.AutoTranslateModeEnum.Disabled;   // a frase do jogador: idem
			textos.AddChild(detalhe);
		}
		b.AddChild(textos);
		OpcaoDeTecnica esta = o;
		b.Pressed += () => Escolher(esta);
		_botoes.Add(b);
		return b;
	}
}
