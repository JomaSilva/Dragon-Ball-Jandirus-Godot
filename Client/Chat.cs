using Godot;
using Jandirus.Net;

namespace Jandirus.Client;

/// <summary>
/// O CHAT, no canto de baixo a esquerda.
///
/// Os canais sao os do BYOND, com os mesmos numeros e os mesmos alcances (ver
/// <see cref="Protocol.Fala"/> e GameServer.Chat.cs). O painel HTML do original separava as
/// falas em ABAS por categoria -- "say", "rp", "ooc", "looc" -- e essa divisao esta aqui como
/// FILTRO: tudo chega na mesma janela e os botoes de cima escolhem o que fica visivel. Numa
/// janela pequena, trocar de aba pra descobrir que ninguem falou nada e pior que rolar.
///
/// TRANSPARENTE, e mais ainda quando ninguem esta escrevendo: o chat fica em cima do mundo, e
/// no meio de uma luta o que importa e o que esta atras dele. Ao abrir a linha de digitacao a
/// opacidade sobe, porque ai o assunto passa a ser o texto.
///
/// A LINHA DE DIGITACAO SO EXISTE QUANDO SE VAI FALAR. ENTER abre, ENTER manda, ESC desiste.
/// Enquanto ela esta aberta o personagem NAO se mexe -- <see cref="Digitando"/> e lido pelo
/// <see cref="LocalPlayer"/>. Sem isso, escrever "sai da frente" faria o personagem andar pra
/// direita, treinar e meditar no meio da frase.
/// </summary>
public partial class Chat : CanvasLayer
{
	/// <summary>O chat vivo. Quem quiser escrever uma linha de sistema passa por aqui.</summary>
	public static Chat? Instancia { get; private set; }

	/// <summary>
	/// TEM ALGUEM ESCREVENDO? O teclado do jogo e o mesmo teclado do chat, e
	/// <c>Input.IsActionPressed</c> nao sabe que ha um campo de texto com foco -- ele le a
	/// tecla fisica. Quem anda, soca, treina e mira consulta isto antes de agir.
	/// </summary>
	public static bool Digitando { get; private set; }

	/// <summary>
	/// DEFEITO INJETADO (bancada `--diagv020`): o campo que perde o foco NAO fecha a linha -- o chat de antes de
	/// 2026-10-12, em que um clique num botao de outro menu deixava o `Digitando` aceso sem campo nenhum com o
	/// teclado. Falso em jogo, sempre.
	/// </summary>
	public static bool FocoPerdidoNaoFechaDeTeste;

	private const int MaxLinhas = 300;

	/// <summary>Uma fala guardada. Sao guardadas TODAS; o filtro decide o que se desenha.</summary>
	private readonly record struct Linha(Protocol.Fala Canal, string Autor, string Texto, string Hora);

	private readonly List<Linha> _linhas = [];

	/// <summary>
	/// (2026-12-11, o pedido 373) OS AVISOS QUE ACENDEM UMA TELA, alem da linha: o urgente (o cartao, `AvisoUrgenteNaTela`) e o anuncio do
	/// admin (a tela do meio, `AnuncioNaTela`). Moram na aba Sistema (a linha dela no <see cref="Filtros"/>). Propriedade, e nao campo: a lista
	/// nasce a cada leitura, sem depender da ordem dos inicializadores estaticos.
	/// </summary>
	private static Protocol.Fala[] AvisosNaTela => [Protocol.Fala.AvisoUrgente, Protocol.Fala.AnuncioDoAdmin];

	/// <summary>Os filtros de cima. Cada um e um conjunto de canais.</summary>
	private static readonly (string Nome, Protocol.Fala[] Canais)[] Filtros =
	[
		("Tudo", []),
		("Fala", [Protocol.Fala.Diz, Protocol.Fala.Sussurro]),
		("RP", [Protocol.Fala.Emote, Protocol.Fala.Pensa]),
		("OOC", [Protocol.Fala.Ooc, Protocol.Fala.Looc]),
		("Sistema", [Protocol.Fala.Sistema, Protocol.Fala.AvisoDeRaiva, Protocol.Fala.AvisoDeZenkai, .. AvisosNaTela, Protocol.Fala.AvisoDeAquecimento]),
	];

	private int _filtro;

	/// <summary>
	/// COMANDOS DE CANAL. E o jeito do BYOND: o jogador nao troca de modo, ele escreve o modo.
	/// Quem preferir o botao tem o seletor ao lado da caixa -- os dois mexem na mesma coisa.
	/// </summary>
	private static readonly (string Cmd, Protocol.Fala Canal)[] Comandos =
	[
		("/ooc", Protocol.Fala.Ooc),
		("/looc", Protocol.Fala.Looc),
		("/w", Protocol.Fala.Sussurro),
		("/sussurro", Protocol.Fala.Sussurro),
		("/me", Protocol.Fala.Emote),
		("/pensa", Protocol.Fala.Pensa),
		("/diz", Protocol.Fala.Diz),
		("/s", Protocol.Fala.Diz),
		// (2026-10-22) os mesmos canais com o nome em ingles -- a ajuda do chat em ingles cita estes (ver `Idioma`)
		("/whisper", Protocol.Fala.Sussurro),
		("/think", Protocol.Fala.Pensa),
		("/say", Protocol.Fala.Diz),
	];

	private PanelContainer _painel = null!;
	private RichTextLabel _texto = null!;
	private LineEdit _entrada = null!;
	private OptionButton _canal = null!;

	/// <summary>(2026-10-27) O BOTAO DA LINGUA DO SAY (o pedido 118): diz a lingua de agora e, clicado, pede a proxima que eu falo inteira.</summary>
	private Button _lingua = null!;
	private HBoxContainer _rodape = null!;
	private readonly List<Button> _abas = [];

	public override void _Ready()
	{
		Instancia = this;
		Layer = 2;   // acima do HUD (camada 1), abaixo do menu de pause (20)
		Montar();

		if (GameClient.Instance is { } cli) cli.Falou += Receber;

		Sistema("ENTER fala  ·  /ooc /looc /w /me /pensa trocam de canal");
	}

	public override void _ExitTree()
	{
		if (Instancia == this) Instancia = null;
		Digitando = false;
		if (GameClient.Instance is { } cli) cli.Falou -= Receber;
		SoltarORedimensionar();   // as assinaturas de vida longa do arranjo (Chat.Tamanho.cs)
		SoltarAsSugestoes();      // ...e as das sugestoes de comando (Chat.Comandos.cs)
	}

	// =====================================================================
	// MONTAGEM
	// =====================================================================
	private void Montar()
	{
		var raiz = new Control
		{
			AnchorRight = 1, AnchorBottom = 1,
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		Tema.Aplicar(raiz);
		AddChild(raiz);

		// UM POUCO MAIOR QUE ANTES (470 x 224) porque a letra cresceu: com 15 px, o mesmo painel mostraria
		// seis linhas em vez de dez.
		_painel = new PanelContainer
		{
			AnchorTop = 1, AnchorBottom = 1,
			OffsetLeft = 12, OffsetRight = 12 + 540,
			OffsetTop = -292, OffsetBottom = -12,
			MouseFilter = Control.MouseFilterEnum.Pass,
		};
		_painel.AddThemeStyleboxOverride("panel", _fundo);
		raiz.AddChild(_painel);

		var coluna = new VBoxContainer();
		coluna.AddThemeConstantOverride("separation", 4);
		_painel.AddChild(coluna);

		// ---- filtros ----
		var linhaAbas = new HBoxContainer();
		linhaAbas.AddThemeConstantOverride("separation", 2);
		coluna.AddChild(linhaAbas);
		for (int i = 0; i < Filtros.Length; i++)
		{
			int qual = i;
			var b = new Button
			{
				Text = Filtros[i].Nome,
				ToggleMode = true,
				ButtonPressed = i == 0,
				FocusMode = Control.FocusModeEnum.None,   // senao o botao rouba o foco da caixa
			};
			b.AddThemeFontSizeOverride("font_size", 12);
			b.Pressed += () => TrocarFiltro(qual);
			linhaAbas.AddChild(b);
			_abas.Add(b);
		}

		// ---- o texto ----
		_texto = new RichTextLabel
		{
			// (2026-12-17, o pedido 424) Texto misto de avisos ja localizados e fala livre. A traducao nao deve passar nele de novo.
			AutoTranslateMode = Node.AutoTranslateModeEnum.Disabled,
			BbcodeEnabled = true,
			ScrollFollowing = true,
			SelectionEnabled = true,
			SizeFlagsVertical = Control.SizeFlags.ExpandFill,
			CustomMinimumSize = new Vector2(0, 150),
		};
		// ============================ LEGIVEL EM CIMA DO MUNDO (dono, 2026-09-25) ============================
		// O chat fica sobre o jogo o tempo todo -- grama clara, neve, o clarao de um raio --, e 12 px sem
		// contorno sumiam nesses fundos. O contorno e a sombra sao a receita da legenda do HUD (`Tema.Legenda`):
		// a letra se le contra qualquer cor. OS QUATRO ESTILOS NO MESMO TAMANHO: so o normal tinha override, e o
		// italico (sussurro, emote, pensamento) e o negrito caiam no 14 do tema -- linhas de tamanhos diferentes.
		// ==============================================================================================
		foreach (string estilo in new[] { "normal_font_size", "bold_font_size", "italics_font_size", "bold_italics_font_size" })
			_texto.AddThemeFontSizeOverride(estilo, 15);
		_texto.AddThemeConstantOverride("outline_size", 4);
		_texto.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0, 0.85f));
		_texto.AddThemeColorOverride("font_shadow_color", new Color(0, 0, 0, 0.6f));
		_texto.AddThemeConstantOverride("shadow_offset_x", 1);
		_texto.AddThemeConstantOverride("shadow_offset_y", 1);
		_texto.AddThemeConstantOverride("line_separation", 2);
		coluna.AddChild(_texto);

		// ---- a linha de digitacao (escondida ate alguem falar) ----
		_rodape = new HBoxContainer { Visible = false };
		_rodape.AddThemeConstantOverride("separation", 4);
		coluna.AddChild(_rodape);

		_canal = new OptionButton { FocusMode = Control.FocusModeEnum.None };
		_canal.AddThemeFontSizeOverride("font_size", 12);
		foreach (Protocol.Fala f in new[]
				 {
					 Protocol.Fala.Diz, Protocol.Fala.Sussurro, Protocol.Fala.Emote,
					 Protocol.Fala.Pensa, Protocol.Fala.Ooc, Protocol.Fala.Looc,
				 })
			_canal.AddItem(NomeDoCanal(f), (int)f);
		_canal.Selected = 0;
		_rodape.AddChild(_canal);

		// (2026-10-27) A LINGUA DO SAY: o botao alterna entre as linguas que eu falo inteiras (a Galactica, a nativa, a dos Deuses...). Quem
		// decide e o servidor; o botao so pede a proxima e mostra a que voltou (`S2C.Linguas`). Ver `Core/Races/Linguas.cs`.
		_lingua = new Button
		{
			FocusMode = Control.FocusModeEnum.None,
			TooltipText = "A língua do say. Quem não a entende inteira lê embaralhado — e aprende um pouco a cada fala que ouve.",
		};
		_lingua.AddThemeFontSizeOverride("font_size", 12);
		_lingua.Pressed += ProximaLingua;
		_rodape.AddChild(_lingua);
		MostrarALingua();
		if (GameClient.Instance is { } cliDaLingua) cliDaLingua.LinguasMudaram += MostrarALingua;

		_entrada = new LineEdit
		{
			MaxLength = Protocol.MaxFala,
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			PlaceholderText = "falar...",
		};
		_entrada.TextSubmitted += Enviar;
		_entrada.FocusExited += AoPerderOCampo;
		_rodape.AddChild(_entrada);

		Opacidade(false);

		// O CHAT REDIMENSIONAVEL: a borda de cima e a da direita se puxam, e o tamanho fica gravado. Ver `Chat.Tamanho.cs`.
		MontarORedimensionar(raiz);
		// (2026-11-26, o pedido 257) AS SUGESTOES DE COMANDO, em cima da linha de digitar: so pra admin. Ver `Chat.Comandos.cs`.
		MontarAsSugestoes(raiz);
	}

	/// <summary>
	/// O fundo do painel. Mais transparente que o dos outros paineis de proposito: este fica
	/// sobre o MUNDO o tempo todo, e o que esta atras dele e o jogo.
	/// </summary>
	private readonly StyleBoxFlat _fundo = CaixaDeVidro();

	private static StyleBoxFlat CaixaDeVidro()
	{
		var s = new StyleBoxFlat
		{
			BorderColor = new Color(Tema.Borda, 0.55f),
			ContentMarginLeft = 8, ContentMarginRight = 8,
			ContentMarginTop = 6, ContentMarginBottom = 6,
		};
		s.SetBorderWidthAll(1);
		s.SetCornerRadiusAll(Tema.RaioCanto);
		return s;
	}

	/// <summary>
	/// QUEM ESMAECE E O FUNDO, E NAO A LETRA. Antes o painel inteiro ia a 72% de `Modulate` fora da
	/// digitacao -- e o `Modulate` apaga o texto junto, que era justamente o que precisava ser lido. O fundo
	/// fica mais claro parado e mais fechado digitando; a letra fica sempre inteira.
	/// </summary>
	private void Opacidade(bool escrevendo) =>
		_fundo.BgColor = new Color(0.05f, 0.06f, 0.09f, escrevendo ? 0.85f : 0.55f);

	// =====================================================================
	// ABRIR, FECHAR, ENVIAR
	// =====================================================================
	public override void _Input(InputEvent e)
	{
		if (e is not InputEventKey { Pressed: true } k) return;
		// (2026-11-26, o pedido 257) A TECLA SEGURADA (a repeticao) so vale pras sugestoes de comando -- a seta que anda de novo, o Tab
		// que e engolido (`Chat.Comandos.cs`). O resto do chat continua ouvindo so a primeira batida.
		if (k.Echo)
		{
			if (Digitando && TeclaDasSugestoes(k)) GetViewport().SetInputAsHandled();
			return;
		}

		if (Digitando)
		{
			// ESC desiste da frase. Precisa ser consumido AQUI: o menu de pause escuta a mesma
			// tecla em _UnhandledInput, e sair do chat nao pode abrir o menu junto.
			if (k.Keycode == Key.Escape)
			{
				Fechar();
				GetViewport().SetInputAsHandled();
			}
			// (2026-11-26, o pedido 257) TAB E AS SETAS SAO DAS SUGESTOES DE COMANDO, quando ha alguma na tela (`Chat.Comandos.cs`):
			// consumidas aqui, antes do campo e do foco da interface.
			else if (TeclaDasSugestoes(k)) GetViewport().SetInputAsHandled();
			return;   // o resto e do campo de texto
		}

		// ============================ O CHAT TAMBEM E UM ATALHO ============================
		// Este era o unico dos seis caminhos que nao perguntava NADA: com um embate correndo, ENTER
		// abria a caixa de texto por cima do quick time event -- e a partir dali o `Foco.Digitando`
		// calava o proprio embate, entao a caixa aberta por acidente custava o resto das letras.
		//
		// O PORTAO FICA AQUI E NAO NO TOPO de proposito: acima dele esta o ramo de quem JA esta
		// escrevendo, e la o ESC precisa continuar fechando a caixa. Barrar tudo no topo trancaria o
		// jogador dentro do campo que ele quis fechar -- o mesmo erro que o `MenuJogo` ja documenta.
		// ==================================================================================
		if (Foco.AtalhosMudos) return;

		switch (k.Keycode)
		{
			case Key.Enter or Key.KpEnter:
				Abrir("");
				GetViewport().SetInputAsHandled();
				break;
			case Key.Slash:
				// abre JA com a barra: quem digita "/" quer um comando, nao uma fala
				Abrir("/");
				GetViewport().SetInputAsHandled();
				break;
		}
	}

	private void Abrir(string comeco)
	{
		Digitando = true;
		_rodape.Visible = true;
		Opacidade(true);
		// O RASCUNHO que um clique fora deixou pra tras (`AoPerderOCampo`) volta com o ENTER; a barra do comando
		// comeca do zero, como sempre.
		if (comeco.Length > 0 || _entrada.Text.Length == 0) _entrada.Text = comeco;
		_entrada.GrabFocus();
		_entrada.CaretColumn = _entrada.Text.Length;
		AtualizarAsSugestoes();   // (pedido 257) a linha que ja abre com a barra, ou com um comando guardado
	}

	/// <param name="guardarORascunho">A frase pela metade fica no campo escondido, pro proximo ENTER. So quem fecha por PERDER o foco pede isso.</param>
	private void Fechar(bool guardarORascunho = false)
	{
		Digitando = false;
		_rodape.Visible = false;
		if (!guardarORascunho) _entrada.Text = "";
		_entrada.ReleaseFocus();
		Opacidade(false);
		EsconderAsSugestoes();
	}

	/// <summary>
	/// O CAMPO PERDEU O FOCO SEM ENTER NEM ESC: alguem clicou num botao de outra tela (o menu da tecla E, a
	/// mochila) ou no mundo. A linha de digitacao FECHA -- o `Digitando` e "ha um campo de texto com o teclado",
	/// e ele nao pode ficar aceso sem campo nenhum.
	///
	/// ============================ ERA O CORPO TRAVADO DO PLAYTEST DE 2026-10-12 ============================
	/// O dono: *"caso vc abra um menu de interaçao como quebrar um minerio pra recurso, antes de vc clicar em
	/// qualquer opçao vc apertar enter e abrir o chat e dps selecionar uma opçao, o personagem fica parado e
	/// nenhum botao funciona, como se tivesse digitando no chat so resolvendo quando clica na caixa de texto do
	/// chat e enviando uma mensagem"*. O clique no botao levava o foco do campo; o `Digitando` (ligado no
	/// `Abrir`, desligado so no `Fechar`) continuava verdadeiro, e todo ponto de leitura de tecla do jogo
	/// (`Foco.Digitando`) seguia mudo -- com as letras indo pra lugar nenhum.
	///
	/// A FRASE PELA METADE NAO SE PERDE: fica no campo escondido e volta no proximo ENTER (ver `Abrir`).
	/// =======================================================================================================
	/// </summary>
	private void AoPerderOCampo()
	{
		if (!Digitando || FocoPerdidoNaoFechaDeTeste) return;
		Fechar(guardarORascunho: true);
	}

	/// <summary>A linha de digitacao esta na tela? So pra bancada (`--diagv020`).</summary>
	public bool LinhaAbertaDeTeste => _rodape.Visible;

	/// <summary>O que esta escrito no campo (aberto ou guardado). So pra bancada (`--diagv020`).</summary>
	public string RascunhoDeTeste => _entrada.Text;

	/// <summary>Escreve no campo aberto, como um teclado faria. So pra bancada (`--diagv020`).</summary>
	public void EscreverDeTeste(string texto) { if (Digitando) { _entrada.Text = texto; _entrada.CaretColumn = texto.Length; _entrada.EmitSignal(LineEdit.SignalName.TextChanged, texto); } }

	private void Enviar(string texto)
	{
		texto = texto.Trim();
		Fechar();
		if (texto.Length == 0) return;

		Protocol.Fala canal = (Protocol.Fala)_canal.GetItemId(_canal.Selected);

		// "/ooc oi" -> canal OOC, texto "oi". O comando tambem MUDA o seletor: quem falou em
		// OOC uma vez costuma falar de novo, e obrigar a repetir a barra e ruido.
		if (texto.StartsWith('/'))
		{
			int esp = texto.IndexOf(' ');
			string cmd = (esp < 0 ? texto : texto[..esp]).ToLowerInvariant();

			// ============================ O CANAL DOS CARGOS (`RankChat`) ============================
			// Ele NAO e um `Protocol.Fala`: quem ouve nao e decidido por distancia nem por filtro, e
			// sim por CARREGAR UM CARGO -- e isso e uma pergunta do servidor, que e quem tem a lista
			// de tronos. Entao ele viaja pelo canal de verbs (`cargo_falar`), como o resto do sistema
			// de cargos, e nao como uma fala.
			//
			// A porta e a barra e nao um botao porque falar exige TEXTO, e o painel de verbs so tem
			// botoes -- a caixa de chat ja e o lugar onde se escreve. E o `RankChat` do DM
			// (`RankTree.dm:14`), a unica skill que os trinta cargos concedem.
			if (cmd is "/cargos" or "/rank")
			{
				string msg = esp < 0 ? "" : texto[(esp + 1)..].Trim();
				if (msg.Length == 0) { Sistema("escreva a mensagem depois de /cargos."); return; }
				GameClient.Instance?.SendVerbo("cargo_falar", msg);
				return;
			}
			// (2026-11-26, o pedido 257) OS COMANDOS DE ADMIN (`/tp`, `/bring`, e um por verb da aba Admin). SO PRA QUEM E ADMIN: pra
			// quem nao e, isto devolve falso sem fazer nada, e a linha segue pro "comando desconhecido" de sempre -- o jogador comum nao
			// tem como saber que eles existem. Ver `ComandosDoChat`.
			if (ComandosDoChat.Executar(texto)) return;
			foreach ((string c, Protocol.Fala f) in Comandos)
			{
				if (c != cmd) continue;
				canal = f;
				texto = esp < 0 ? "" : texto[(esp + 1)..].Trim();
				SelecionarCanal(f);
				break;
			}
			if (texto.StartsWith('/'))
			{
				Sistema($"comando desconhecido: {texto.Split(' ')[0]}");
				return;
			}
			if (texto.Length == 0) return;
		}

		GameClient.Instance?.SendChat(canal, texto);
	}

	private void SelecionarCanal(Protocol.Fala f)
	{
		for (int i = 0; i < _canal.ItemCount; i++)
			if (_canal.GetItemId(i) == (int)f) { _canal.Selected = i; return; }
	}

	// =====================================================================
	// RECEBER E DESENHAR
	// =====================================================================
	private void Receber(Protocol.Fala canal, string autor, string texto) =>
		Somar(new Linha(canal, autor, texto, Hora()));

	/// <summary>
	/// UMA LINHA SO PRA MIM. E por onde passam os avisos que antes so existiam no
	/// <c>GD.Print</c>: "zona carregada", "sem Ki pro dash", "voce acertou o braco". O console
	/// e do desenvolvedor; o jogador precisa ler isso na tela.
	/// </summary>
	public static void Sistema(string texto) =>
		Instancia?.Somar(new Linha(Protocol.Fala.Sistema, "", Idioma.T(texto), Instancia.Hora()));

	private void Somar(Linha l)
	{
		_linhas.Add(l);
		_totalDeLinhas++;
		if (_linhas.Count > MaxLinhas) _linhas.RemoveRange(0, _linhas.Count - MaxLinhas);
		if (Passa(l.Canal)) _texto.AppendText(Formatar(l) + "\n");
	}

	private bool Passa(Protocol.Fala canal) =>
		Filtros[_filtro].Canais.Length == 0 || Array.IndexOf(Filtros[_filtro].Canais, canal) >= 0;

	private void TrocarFiltro(int qual)
	{
		_filtro = qual;
		for (int i = 0; i < _abas.Count; i++) _abas[i].ButtonPressed = i == qual;

		_texto.Clear();
		foreach (Linha l in _linhas)
			if (Passa(l.Canal)) _texto.AppendText(Formatar(l) + "\n");
	}

	private string Hora() => Time.GetTimeStringFromSystem()[..5];

	/// <summary>
	/// A LINHA COMO ELA APARECE. As formas de frase sao as do `sayType()`: "Fulano diz, '...'",
	/// "*Fulano faz alguma coisa*", "Fulano pensa consigo mesmo, '...'".
	///
	/// O TEXTO DO JOGADOR E ESCAPADO. O painel le BBCode -- sem escapar, um "[color=red]" no
	/// meio de uma frase pintaria o chat alheio, e um "[img]" faria coisa pior.
	/// </summary>
	private static string Formatar(Linha l)
	{
		// A HORA E O AVISO DO SISTEMA MAIS CLAROS (2026-09-25): `#4d566e` e `#8f9ab5` eram os tons mais apagados
		// do chat, e o aviso e o que o jogador mais precisa ler (a recusa de um gesto, o que aconteceu com ele).
		string hora = $"[color=#6c7690]{l.Hora}[/color] ";
		string quem = Esc(l.Autor);
		// (2026-12-17, o pedido 424) O chat e desenhado em BBCode. Apenas os avisos do jogo, antes de escapar os colchetes.
		bool aviso = l.Canal >= Protocol.Fala.Sistema && l.Canal != Protocol.Fala.AnuncioDoAdmin;
		string oque = Esc(aviso ? Idioma.ParaExibir(l.Texto) : l.Texto);
		// (2026-10-22) EM INGLES, OS VERBOS DO ORIGINAL (`Talking.dm`: "says", "yells", "whispers", "thinks to themselves"). Ficam
		// aqui e nao no dicionario: a frase do meio e de quem falou, e o tradutor nao pode encostar nela. Ver `Idioma`.
		bool en = Idioma.EmIngles;

		return l.Canal switch
		{
			Protocol.Fala.Sistema =>
				$"{hora}[color=#{Tema.Destaque.ToHtml(false)}]»[/color] [color=#c9d2e8]{oque}[/color]",

			// (2026-10-15) OS AVISOS QUE O JOGADOR NAO PODE PERDER, cada um na sua cor -- o "»" e o texto pintados. A raiva no
			// vermelho-fogo, o zenkai no dourado: *"aviso de raiva, zenkai etc deveriam ter cor propria no chat"*.
			Protocol.Fala.AvisoDeRaiva =>
				$"{hora}[color=#{CorDaRaiva}]» {oque}[/color]",

			Protocol.Fala.AvisoDeZenkai =>
				$"{hora}[color=#{CorDoZenkai}]» {oque}[/color]",

			// (2026-12-10, o pedido 364) O AVISO DO AQUECIDO, no amarelo-limao (longe do dourado do zenkai) -- o dono: *"o jogo avisa com uma
			// cor amarela no chat q ele esta aquecido"*. Ver `AquecimentoDoTreino`.
			Protocol.Fala.AvisoDeAquecimento =>
				$"{hora}[color=#{CorDoAquecimento}]\u00bb {oque}[/color]",

			// (2026-12-11, o pedido 373) O ANUNCIO DO ADMIN, VERMELHO E GRANDE -- o dono: *"no chat deve aparecer com uma cor vermelha e bem
			// grande o texto"*. O vermelho puro (longe do rosado do urgente e do fogo da raiva), na letra `TamanhoDoAnuncio` (a do chat e 15);
			// a hora fica pequena. A tela do meio sai junto (`AnuncioNaTela`).
			Protocol.Fala.AnuncioDoAdmin =>
				$"{hora}[font_size={TamanhoDoAnuncio}][color=#{CorDoAnuncio}]\u00bb {oque}[/color][/font_size]",

			// (2026-11-01, o pedido 216) O AVISO URGENTE, em negrito no vermelho-rosado (longe do vermelho-fogo da raiva): o Deus da
			// Destruicao sabendo que alguem mata os Kaioshins. O cartao da tela sai junto (`AvisoUrgenteNaTela`).
			Protocol.Fala.AvisoUrgente =>
				$"{hora}[b][color=#{CorDoUrgente}]» {oque}[/color][/b]",

			Protocol.Fala.Ooc =>
				$"{hora}[color=#6fb6e8](OOC) {quem}:[/color] [color=#dfe4f0]{oque}[/color]",

			Protocol.Fala.Looc =>
				$"{hora}[color=#5f93b0](LOOC) {quem}:[/color] [color=#c8cede]{oque}[/color]",

			// sem texto = o teaser: alguem sussurrou e eu estava perto o bastante pra notar
			Protocol.Fala.Sussurro when l.Texto.Length == 0 =>
				$"{hora}[color=#77809a][i]- {quem} {(en ? "whispers something..." : "sussurra alguma coisa...")}[/i][/color]",

			Protocol.Fala.Sussurro =>
				$"{hora}[color=#9aa4bd][i]* {quem} {(en ? "whispers" : "sussurra")}: {oque}[/i][/color]",

			Protocol.Fala.Emote =>
				$"{hora}[color=#e8d06f][i]* {quem} {oque}[/i][/color]",

			Protocol.Fala.Pensa =>
				$"{hora}[color=#9d8fc4][i]{quem} {(en ? "thinks to themselves" : "pensa consigo mesmo")}, '{oque}'[/i][/color]",

			// "!" no texto e grito -- a MESMA regra que o servidor usa pra esticar o alcance
			_ when l.Texto.Contains('!') =>
				$"{hora}[color=#f0a041]{quem} {(en ? "yells" : "grita")}, '{oque}'[/color]",

			_ => $"{hora}[color=#e6e9f2]{quem} {(en ? "says" : "diz")}, '[/color][color=#ffffff]{oque}[/color][color=#e6e9f2]'[/color]",
		};
	}

	private static string Esc(string s) => s.Replace("[", "[lb]");

	/// <summary>A cor do aviso de raiva (2026-10-15). Publica pra bancada (`--diagv030`).</summary>
	public const string CorDaRaiva = "ff5a3c";

	/// <summary>A cor do aviso de zenkai (2026-10-15). Publica pra bancada (`--diagv030`).</summary>
	public const string CorDoZenkai = "ffcf4a";

	/// <summary>(2026-11-01, o pedido 216) A cor do aviso urgente -- a do chat e a do cartao (`AvisoUrgenteNaTela`). Publica pra bancada.</summary>
	public const string CorDoUrgente = "ff3b6b";

	/// <summary>(2026-12-10, o pedido 364) A cor do aviso do aquecido: o amarelo do pedido, longe do dourado do zenkai. Publica pra bancada.</summary>
	public const string CorDoAquecimento = "fff44f";

	/// <summary>(2026-12-11, o pedido 373) A cor do anuncio do admin -- a da linha do chat e a da frase da tela do meio (`AnuncioNaTela`): o
	/// vermelho do pedido. Publica pra bancada (`--diagadmin`).</summary>
	public const string CorDoAnuncio = "ff2020";

	/// <summary>(2026-12-11, o pedido 373) A letra do anuncio no chat: "bem grande", quase o dobro dos 15 do chat. Publica pra bancada.</summary>
	public const int TamanhoDoAnuncio = 26;

	/// <summary>A LINHA COMO ELA SAI NO PAINEL, pra uma fala do servidor sem autor. SO PRA BANCADA (`--diagv030`).</summary>
	public static string FormatarDeTeste(Protocol.Fala canal, string texto) => Formatar(new Linha(canal, "", texto, "00:00"));

	/// <summary>As linhas que o chat guardou (canal e texto), da mais velha a mais nova. SO PRA BANCADA (`--diagv030`).</summary>
	public static List<(Protocol.Fala Canal, string Texto)> LinhasDeTeste() =>
		Instancia == null ? [] : [.. Instancia._linhas.Select(l => (l.Canal, l.Texto))];

	/// <summary>
	/// Quantas linhas o chat ja recebeu desde que o jogo abriu -- SEM o teto do historico (que guarda so as ultimas). SO PRA BANCADA
	/// (`--diagadmin`): com ele o robo colhe todas as linhas e conta por diferenca sem errar quando a mais velha sai pelo teto.
	/// </summary>
	public static long TotalDeLinhasDeTeste => _totalDeLinhas;
	private static long _totalDeLinhas;

	/// <summary>A aba de nome dado mostra este canal? SO PRA BANCADA (`--diagv030`).</summary>
	public static bool AbaMostraDeTeste(string aba, Protocol.Fala canal) =>
		Array.Find(Filtros, f => f.Nome == aba) is { Nome: not null } f && (f.Canais.Length == 0 || Array.IndexOf(f.Canais, canal) >= 0);

	private static string NomeDoCanal(Protocol.Fala f) => f switch
	{
		Protocol.Fala.Diz => "Diz",
		Protocol.Fala.Sussurro => "Sussurra",
		Protocol.Fala.Emote => "Emote",
		Protocol.Fala.Pensa => "Pensa",
		Protocol.Fala.Ooc => "OOC",
		Protocol.Fala.Looc => "LOOC",
		_ => f.ToString(),
	};

	/// <summary>
	/// (2026-10-27) O botao diz a lingua do say de agora, e a dica dele diz o QUANTO eu sei de cada lingua que conheco -- a maestria do
	/// pedido 118 (*"de 0% entendendo NADA, ate 100% q vc entende tudo"*), uma por linha.
	/// </summary>
	private void MostrarALingua()
	{
		if (_lingua == null || !IsInstanceValid(_lingua)) return;
		GameClient? cli = GameClient.Instance;
		string rotulo = Jandirus.Core.Races.Linguas.Rotulo(cli?.LinguaDaFala ?? Jandirus.Core.Races.Linguas.Galactica);
		_lingua.Text = char.ToUpperInvariant(rotulo[0]) + rotulo[1..];

		var dica = new System.Text.StringBuilder("A língua do say. Quem não a entende inteira lê embaralhado — e aprende um pouco a cada fala que ouve.\n");
		if (cli != null)
			foreach ((string id, float maestria, bool ensinada) in cli.LinguasConhecidas)
			{
				string quanto = (maestria * 100).ToString(maestria >= 1 ? "0" : "0.0#", System.Globalization.CultureInfo.InvariantCulture);
				string deQual = Jandirus.Core.Races.Linguas.Rotulo(id);
				dica.Append('\n').Append(ensinada ? $"{deQual}: {quanto}% (ensinada: 2x mais rápido)" : $"{deQual}: {quanto}%");
			}
		_lingua.TooltipText = dica.ToString();
	}

	/// <summary>(2026-10-27) Pede ao servidor a proxima lingua que eu falo inteira, na ordem da lista que ele mandou.</summary>
	private void ProximaLingua()
	{
		if (GameClient.Instance is not { } cli) return;
		List<string> fala = [.. cli.LinguasConhecidas.Where(l => l.Maestria >= 1).Select(l => l.Id)];
		if (fala.Count == 0) fala.Add(Jandirus.Core.Races.Linguas.Galactica);
		int i = fala.IndexOf(cli.LinguaDaFala);
		cli.SendHabilidade("lingua_falar:" + fala[(i + 1) % fala.Count]);
	}
}
