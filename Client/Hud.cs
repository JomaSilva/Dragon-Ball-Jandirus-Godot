using Godot;
using Jandirus.Net;

namespace Jandirus.Client;

/// <summary>
/// O PAINEL DE STATUS. Substitui o statpanel do BYOND (que morreu no meio do caminho e virou
/// aba HTML la) por nodes do Godot.
///
/// TRES CANTOS, e a divisao nao e estetica:
///
///   ESQUERDA  -- quem eu sou e como estou: nome, classe, poder, vida, Ki. E o que se olha
///                entre uma luta e outra.
///   DIREITA   -- o corpo em partes e onde estou mirando. E o que se olha DURANTE a luta, e
///                fica do lado oposto pra os dois nao disputarem o mesmo canto de olho.
///   BAIXO     -- o relato do ultimo golpe, que aparece e some.
///
/// A AJUDA DE TECLAS ficava aberta ocupando quatro linhas. Virou um lembrete de uma linha, e
/// o painel inteiro abre no TAB. Interface de jogo nao e manual: quem ja sabe as teclas nao
/// deveria continuar lendo elas a partida toda.
///
/// O PODER DE LUTA E SEGREDO, e este painel e o primeiro lugar onde isso aparece: sem scouter
/// o BP le "???". Nao e a interface sendo modesta -- e a regra do jogo (HUD.dm:28 do BYOND faz
/// exatamente isto, `if(!usr.scouteron) bptext = "???"`), e ela vale pro proprio poder tambem.
/// Quando o servidor tambem para de MANDAR o numero (ver Server/GameServer.Sigilo.cs), ele
/// chega como ausencia de dado e nem ha o que esconder aqui.
///
/// A CLASSE NAO APARECE, e por isso nao ha linha de classe neste painel. No BYOND inteiro a
/// `Class` so e lida por codigo, nunca impressa: a unica pista que o jogador recebe e uma
/// frase no chat, uma vez, na criacao do personagem.
/// </summary>
public partial class Hud : CanvasLayer
{
	/// <summary>O painel vivo -- quem precisa dele (a chave do torneio, os robos) nao procura o node.</summary>
	public static Hud? Instancia { get; private set; }

	private Label _nome = null!, _bp = null!, _atividade = null!;

	/// <summary>(2026-10-31, o robo `--diagbionome`) o nome que o painel do canto desenhou por ultimo.</summary>
	public string NomeDesenhadoDeTeste => _nome?.Text ?? "";
	/// <summary>(2026-12-09, o pedido 358, o robo `--diagespacovoo`) o que o canto da hora desenhou por ultimo.</summary>
	public string HoraDesenhadaDeTeste => _hora?.Text ?? "";
	private Label _mira = null!, _letal = null!, _hora = null!, _efetivo = null!;
	private Label _aquecimento = null!;
	internal Label RelogioDoTreinoDeTeste => _aquecimento;
	internal Rect2 EfetivoNaTelaDeTeste => _efetivo.GetGlobalRect();
	private LuaNoCeu _lua = null!;
	// (2026-12-18, o pedido 437) A tecla do rabo segue a mesma silhueta que o clique.
	private ZonePicker _seletor = null!;
	internal bool PodeMirarRabo => _seletor?.PodeMirarRabo == true;

	/// <summary>O mostrador da lua. A bancada confere que ele so aparece com a lua no ceu.</summary>
	public LuaNoCeu Lua => _lua;
	private Barra _hp = null!, _ki = null!, _vigor = null!, _nutricao = null!;

	/// <summary>A chapa das letras, debaixo do painel de luta: a caixa que se ve do painel de status (o canto que o escala mora no canto dela).</summary>
	private PanelContainer _chapaDasLetras = null!;

	/// <summary>A barra VIDA ja mostrou a vida que vem do CORPO (a pior parte), e nao a media da ficha? Ver <see cref="MostrarAVida"/>.</summary>
	private bool _vidaDoCorpo;

	/// <summary>SO PRA BANCADA (`--diagbarra`): a proxima vida que vier do corpo conta de novo como a PRIMEIRA (o login de quem entra ferido).</summary>
	public void EsquecerOCorpoDeTeste() => _vidaDoCorpo = false;

	/// <summary>(2026-12-01, o pedido 277) O painel de luta do canto: o rosto, o nome e as quatro barras. Pra bancada (`--diagbarra`).</summary>
	public PainelDeLuta PainelDeLutaDeTeste => _luta;
	private PainelDeLuta _luta = null!;

	/// <summary>
	/// A BARRA DE KI DESENHADA. Pra bancada: ela media `Sheet.Ki / Sheet.MaxKi` e afirmava que
	/// aquilo era "o que a barra do HUD desenha" -- e o corte em 100% morava DEPOIS disso, dentro
	/// do widget. Com esta porta a checagem passa a ler o que saiu na tela. Ver <see cref="Barra.TextoDeTeste"/>.
	/// </summary>
	public Barra BarraDeKi => _ki;

	/// <summary>
	/// AS OUTRAS TRES BARRAS DESENHADAS, pela mesma razao da <see cref="BarraDeKi"/>.
	///
	/// A DE NUTRICAO E A QUE PRECISA DISTO DE VERDADE: ela nasce cheia e uma barra congelada em
	/// 100% desenha o MESMO pixel que uma barra correta. Sem uma porta que devolva o que ela
	/// ESCREVEU, a unica prova possivel seria "o campo existe na ficha" -- que era exatamente o
	/// que a bancada media quando o corte de Ki atravessou quatro mil checagens verdes.
	///
	/// VIDA E VIGOR entram junto porque elas sao o CONTRA-EXEMPLO do teto: as tres tem que
	/// continuar sem teto de carga (1,0) enquanto so o Ki tem o roxo de quem passou dos 100%.
	/// </summary>
	public Barra BarraDeNutricao => _nutricao;
	public Barra BarraDeVida => _hp;
	public Barra BarraDeVigor => _vigor;

	/// <summary>
	/// AS DUAS LABELS DA LINHA DO BP, como elas sairam na tela. Pra bancada, e so pra ela.
	///
	/// O BP e o campo do SIGILO ("???" sem scouter) e a % efetivo e a que o dono pediu -- e as
	/// duas so valem alguma coisa comparadas com o que a MESMA informacao virou no menu P. Ler a
	/// ficha nos dois lados provaria que a ficha e uma so, que nunca esteve em duvida: a queixa
	/// do dono foi sobre duas TELAS discordando.
	/// </summary>
	public string TextoDeBpDeTeste => _bp.Text;
	public string TextoDeEfetivoDeTeste => _efetivo.Text;

	private PanelContainer _ajuda = null!;
	private GridContainer _gradeAjuda = null!;

	/// <summary>
	/// TENHO SCOUTER? So ele destrava a leitura de BP em numero, e quem diz e o SERVIDOR: o bit
	/// vem na ficha lenta (<see cref="Protocol.Poder.Scouter"/>), nunca de uma decisao daqui.
	/// Fosse do cliente, bastaria mexer nele pra passar a ler poder de luta.
	/// </summary>
	private bool _temScouter;

	/// <summary>A ultima ficha recebida -- o painel se redesenha quando o scouter vai ou vem.</summary>
	private SheetState _ficha;

	// (2026-12-20, o pedido 476) O vidro cobre o mundo e fica sob os paineis. Nao captura o mouse.
	private VisorScouter _visorScouter = null!;
	internal static VisorScouter? Visor476 => Instancia?._visorScouter;

	public override void _Ready()
	{
		Instancia = this;
		var raiz = new Control
		{
			AnchorRight = 1, AnchorBottom = 1,
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		Tema.Aplicar(raiz);
		AddChild(raiz);

		_visorScouter = new VisorScouter { Name = "VisorScouter", AnchorRight = 1, AnchorBottom = 1,
			MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
		raiz.AddChild(_visorScouter);
		MontarEsquerda(raiz);
		MontarDireita(raiz);
		// (2026-12-14, o pedido 377) O painel do corpo comanda a escala do holograma logo abaixo dele.
		_questsDoHud = new PainelDeQuests { Name = "Quests" };
		raiz.AddChild(_questsDoHud);
		MontarRodape(raiz);
		// O CONVITE DO TORNEIO, no canto inferior direito (pedido do dono, 2026-09-06). Ver `PainelDoTorneio`.
		_torneio = new PainelDoTorneio { Name = "Torneio" };
		raiz.AddChild(_torneio);
		// OS PEDIDOS QUE ESPERAM RESPOSTA (convite de mestre, licao, fusao...), no mesmo canto e logo acima do convite
		// do torneio (dono, 2026-10-13). Ver `PainelDePedidos`.
		var pedidos = new PainelDePedidos { Name = "Pedidos" };
		raiz.AddChild(pedidos);
		_pilhaDoHud = pedidos;
		// (2026-10-31, o pedido 198) O AVISO DO JORNAL GALACTICO mora na MESMA pilha dos pedidos (o canto inferior direito que o dono pediu):
		// a pilha ja sabe nao tapar o convite do torneio, e um cartao a mais cresce pra cima como os outros. Ver `JornalGalactico`.
		pedidos.AddChild(new AvisoDoJornal { Name = "AvisoDoJornal" });
		// (2026-11-01, o pedido 216) O AVISO URGENTE (o cartao vermelho: alguem esta matando os Kaioshins) na mesma pilha. Ver `AvisoUrgenteNaTela`.
		pedidos.AddChild(new AvisoUrgenteNaTela { Name = "AvisoUrgente" });
		// O DISCO DO DRAGON RADAR, no mesmo canto (dono, 2026-10-10): so aparece pra quem tem o aparelho, e o
		// convite do torneio encosta a esquerda dele. Ver `RadarNaTela`.
		raiz.AddChild(new RadarNaTela { Name = "RadarDeEsferas" });
		// O RASTRO DO SENSE (2026-10-19): o selo no alto e no meio, e a seta em volta do corpo. Ver `RastroNaTela`.
		raiz.AddChild(new RastroNaTela { Name = "Rastro" });
		// O CHAVEAMENTO (centro, abre sozinho quando a chave nasce) e o canto "Assistir torneio"
		// (inferior esquerdo, pra quem espera a vez ou nao participa). Dono, 2026-09-07.
		// O CHAVEAMENTO MORA NUMA CAMADA ACIMA DO CHAT (o chat e a camada 2, o HUD a 1): e uma janela, e
		// a foto da bancada mostrou o chat desenhado POR CIMA dela. Abaixo do menu de pause (20).
		_chave = new PainelDaChave { Name = "Chave" };
		var camadaDaChave = new CanvasLayer { Name = "CamadaDaChave", Layer = 3 };
		AddChild(camadaDaChave);
		camadaDaChave.AddChild(_chave);
		// (2026-10-31, o pedido 198) A JANELA DO JORNAL GALACTICO, na mesma camada acima do chat (e uma janela, como o chaveamento).
		camadaDaChave.AddChild(new JornalGalactico { Name = "Jornal" });
		_assistir = new PainelDeAssistir { Name = "Assistir" };
		raiz.AddChild(_assistir);

		if (GameClient.Instance is { } cli)
		{
			cli.ConviteDeTorneio += AoConviteDeTorneio;
			cli.ConviteDeTorneioFechou += AoFecharConviteDeTorneio;
			cli.ChaveDeTorneio += AoChaveDeTorneio;
			cli.SheetUpdated += Mostrar;
			cli.MeuNomeMudou += MostrarMeuNome;   // (2026-10-31) o renome do bio-androide recem-nascido
			cli.CorpoAtualizado += AoMudarCorpo;
			cli.PoderEmUsoMudou += MostrarOPoderEmUso;
			cli.AtributosRecebidos += MostrarPoderes;
			cli.ActivityChanged += MostrarAtividade;
			cli.MiraMudou += AoMudarMira;
			cli.LetalidadeMudou += AoMudarLetalidade;
			MostrarPoderes(cli.Atributos);
			Mostrar(cli.Sheet);
		}
		MostrarCombate();
		// OS DOIS PAINEIS DO TOPO EM ESCALA (o canto de cada um se arrasta; dono, 2026-10-10). Ver `Hud.Escala.cs`.
		MontarAsEscalas(raiz);

		// (2026-12-17, o pedido 426) A rota e informativa. O clique continua indo para o mundo ou para o menu.
		_moldura426 = Tema.Caixa(new Color("11232ef2"), MapaDoLugarNaTela.CorDaPraca426, 0);
		_rota426 = new Control { Name = "Rota426", AnchorRight = 1, AnchorBottom = 1, Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
		_rota426.Draw += DesenharRota426;
		raiz.AddChild(_rota426);
	}

	public override void _ExitTree()
	{
		if (Instancia == this)
		{
			Instancia = null;
			GameClient.Instance?.Marcar426(null);
		}
		SoltarAsEscalas();
		if (GameClient.Instance is not { } cli) return;
		cli.SheetUpdated -= Mostrar;
		cli.MeuNomeMudou -= MostrarMeuNome;
		cli.CorpoAtualizado -= AoMudarCorpo;
		cli.PoderEmUsoMudou -= MostrarOPoderEmUso;
		cli.AtributosRecebidos -= MostrarPoderes;
		cli.ActivityChanged -= MostrarAtividade;
		// ESTES DOIS FALTAVAM, e faltavam por serem lambdas: `-=` precisa do mesmo delegate, e
		// lambda nova nunca e igual a anterior. Viraram metodos nomeados por isso.
		cli.MiraMudou -= AoMudarMira;
		cli.LetalidadeMudou -= AoMudarLetalidade;
		cli.ConviteDeTorneio -= AoConviteDeTorneio;
		cli.ConviteDeTorneioFechou -= AoFecharConviteDeTorneio;
		cli.ChaveDeTorneio -= AoChaveDeTorneio;
	}

	private PainelDaChave? _chave;
	private PainelDeAssistir? _assistir;

	/// <summary>O retrato chega: os dois paineis e o mundo (a camera do espectador) leem o mesmo pacote.</summary>
	private void AoChaveDeTorneio(ChaveNaTela c)
	{
		int eu = GameClient.Instance?.LocalId ?? 0;
		_chave?.Receber(c, eu);
		_assistir?.Receber(c, eu);
		World.Instancia?.AoReceberChave(c);
	}

	/// <summary>ABRE/FECHA O CHAVEAMENTO. Sem chave na mao, pede ao servidor (`trn_chave`).</summary>
	public void AlternarChave()
	{
		if (_chave is { TemChave: true }) _chave.Alternar();
		else GameClient.Instance?.SendVerbo("trn_chave");
	}

	private PainelDoTorneio? _torneio;
	private void AoConviteDeTorneio(byte tipo, int segundos, string titulo) => _torneio?.Convidar(tipo, segundos, titulo);
	private void AoFecharConviteDeTorneio() => _torneio?.Fechar();

	private void AoMudarMira(byte _) => MostrarCombate();
	private void AoMudarLetalidade(bool _) => MostrarCombate();

	// =====================================================================
	// CANTO ESQUERDO: identidade e condicao
	// =====================================================================
	private void MontarEsquerda(Control raiz)
	{
		// ============================ (2026-12-01, o pedido 277) O PAINEL NO JEITO DA FOTO DO DONO ============================
		// Era uma chapa escura de 268 px com o nome, um separador e quatro barras empilhadas. O dono mandou a foto do canto de um jogo de
		// luta e pediu o painel "inspirado nessa aparencia (...) o mais proximo possivel da foto": o ROSTO atual do personagem, a vida
		// comprida, o Ki amarelo que a 100% pulsa e acima disso e coberto de roxo, e o vigor e a nutricao embaixo -- o `PainelDeLuta`.
		//
		// O QUE ELE GUARDA DO ANTIGO, porque os vizinhos e as bancadas contam com isso (`Hud.Escala.cs`): continua um `PanelContainer`
		// (agora SEM moldura: a foto nao tem caixa), no mesmo canto, o primeiro filho da raiz, do tamanho do que cabe dentro dele --
		// a faixa do radio e o chat leem o retangulo dele, e nada e desenhado fora. (O canto que ESCALA o painel mora no canto da chapa
		// das letras, a caixa que se ve -- ver `AlcasSeguemOsPaineis`, no `Hud.Escala.cs`.)
		// ====================================================================================================================
		var painel = new PanelContainer();
		painel.AddThemeStyleboxOverride("panel", new StyleBoxEmpty());
		painel.OffsetLeft = 14; painel.OffsetTop = 14;
		painel.MouseFilter = Control.MouseFilterEnum.Ignore;
		raiz.AddChild(painel);
		_painelDeStatus = painel;

		var pilha = new VBoxContainer();
		pilha.AddThemeConstantOverride("separation", 4);
		painel.AddChild(pilha);

		_luta = new PainelDeLuta { Name = "Luta" };
		pilha.AddChild(_luta);
		_nome = _luta.Nome;

		// (2026-10-27, o pedido 127) com o TRACO no ponto do desmaio: a barra e a pior parte vital (`MostrarAVida`), e abaixo do traco ela derruba
		_hp = _luta.Vida;
		_hp.Limiar = Jandirus.Core.Combat.Regras.LimiarQuebra;
		_ki = _luta.Ki;

		// VIGOR embaixo do Ki de proposito: e ele que LIMITA o Ki agora (carregar gasta folego e
		// para sozinho quando acaba), entao ler de cima pra baixo conta a historia na ordem certa.
		_vigor = _luta.Vigor;

		// ============================ A NUTRICAO FECHA A CADEIA ============================
		// E a quarta e ultima da pilha, e ela continua a mesma leitura de cima pra baixo: o Ki e
		// limitado pelo VIGOR, e o vigor so volta as custas DESTE tanque. Sem ela o jogador ve o
		// folego minguar e nao tem como saber que a causa e fome -- uma barra caindo sem causa na
		// tela e o jogo deixando de responder sem dizer por que.
		_nutricao = _luta.Nutricao;

		// ============================ A CHAPA DAS LETRAS (o pedido 277) ============================
		// O que o painel antigo dizia em letra e ninguem mandou tirar -- o BP e a % de poder efetivo, o poder em uso, a raiva, a
		// atividade, a hora e os avisos do corpo -- continua logo abaixo do painel de luta, numa chapa do mesmo azul-noite da faixa
		// dele. A chapa e o que segura a leitura: sem a caixa do painel antigo, essas linhas ficariam soltas em cima do mundo. Ela tem
		// a largura do painel antigo (268 px), que e a que os avisos de duas linhas ja usavam pra quebrar.
		// ==========================================================================================
		var chapa = new PanelContainer
		{
			Name = "Letras",
			CustomMinimumSize = new Vector2(268, 0),
			SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		chapa.AddThemeStyleboxOverride("panel", Tema.Caixa(new Color(Tema.FaixaDeLuta, 0.8f), Colors.Transparent, 8));
		pilha.AddChild(chapa);
		_chapaDasLetras = chapa;

		var v = new VBoxContainer();
		v.AddThemeConstantOverride("separation", 4);
		chapa.AddChild(v);

		// ============================ O BP GANHOU COMPANHIA ============================
		// A % de poder EFETIVO fica na MESMA linha do BP e alinhada a direita, porque as duas
		// respondem a mesma pergunta em dois tempos: quanto eu valho, e quanto disso eu estou
		// conseguindo colocar pra fora agora. Duas Labels e nao uma string so pra a % poder mudar de
		// cor sozinha -- um corpo a 40% precisa gritar sem pintar a palavra "BP" de vermelho.
		var linhaBp = new HBoxContainer();
		linhaBp.AddThemeConstantOverride("separation", 8);
		v.AddChild(linhaBp);

		// (2026-12-15, o pedido 390) Alinhado ao efetivo, sem reservar altura antes de aquecer.
		_aquecimento = new Label { Name = "Aquecimento", Visible = false, HorizontalAlignment = HorizontalAlignment.Right };
		_aquecimento.AddThemeFontSizeOverride("font_size", 13);
		_aquecimento.AddThemeColorOverride("font_color", new Color(Chat.CorDoAquecimento));
		v.AddChild(_aquecimento);
		MontarOPoderEmUso(v);   // a linha "USANDO 40% DO PODER" / "PODER ESCONDIDO", logo abaixo do BP -- so aparece fora do padrao. Ver `Hud.PoderEmUso.cs`

		_bp = new Label { Text = "" };
		_bp.AddThemeFontSizeOverride("font_size", 13);
		linhaBp.AddChild(_bp);

		_efetivo = new Label
		{
			Text = "",
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			HorizontalAlignment = HorizontalAlignment.Right,
		};
		_efetivo.AddThemeFontSizeOverride("font_size", 13);
		linhaBp.AddChild(_efetivo);

		var linha = new HBoxContainer();
		linha.AddThemeConstantOverride("separation", 10);
		v.AddChild(linha);

		_atividade = new Label { Text = "" };
		_atividade.AddThemeFontSizeOverride("font_size", 12);
		_atividade.AddThemeColorOverride("font_color", Tema.TextoFraco);
		linha.AddChild(_atividade);

		_hora = new Label { Text = "", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
							HorizontalAlignment = HorizontalAlignment.Right };
		_hora.AddThemeFontSizeOverride("font_size", 12);
		_hora.AddThemeColorOverride("font_color", Tema.TextoFraco);
		linha.AddChild(_hora);

		MontarOsAvisosDoCorpo(v);   // "GUARDA LEVANTADA", "ATORDOADO", o agarrao -- so aparecem quando valem. Ver `Hud.Avisos.cs`
	}

	// =====================================================================
	// CANTO DIREITO: o corpo e a mira
	// =====================================================================
	private void MontarDireita(Control raiz)
	{
		PanelContainer painel = Tema.Painel1(8);

		// ============================ O PAINEL CRESCE PRA ESQUERDA ============================
		// Ele tinha LARGURA FIXA, calculada a mao a partir do que havia dentro. Bastou a lua
		// entrar na linha pra o conteudo passar do tamanho e o boneco ser empurrado pra fora da
		// tela -- e nao era um valor errado, era o metodo: largura cravada nao sobrevive a nada
		// que se acrescente.
		//
		// Ancorado nas duas pontas a direita e crescendo pra `Begin`, o painel passa a ter o
		// tamanho do que cabe dentro dele e se estica pra esquerda. E o que tambem resolve a lua
		// APARECER E SUMIR: de dia ela nao existe, o painel encolhe sozinho e nao fica buraco.
		// ======================================================================================
		painel.AnchorLeft = 1; painel.AnchorRight = 1;
		painel.OffsetLeft = -14; painel.OffsetRight = -14;
		painel.GrowHorizontal = Control.GrowDirection.Begin;
		painel.OffsetTop = 14;
		painel.MouseFilter = Control.MouseFilterEnum.Pass;   // o seletor precisa do clique
		raiz.AddChild(painel);
		_painelDoCorpo = painel;

		var v = new VBoxContainer();
		v.AddThemeConstantOverride("separation", 4);
		painel.AddChild(v);

		var linha = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
		linha.AddThemeConstantOverride("separation", 8);
		v.AddChild(linha);

		// A LUA VEM PRIMEIRO NA LINHA, à esquerda da mira e do boneco. Ela só aparece de noite
		// (ver `LuaNoCeu`), e o painel encolhe sozinho quando ela some -- por isso ela pode
		// dividir a linha sem empurrar nada de lugar durante o dia.
		_lua = new LuaNoCeu { Name = "Lua" };
		linha.AddChild(_lua);

		linha.AddChild(_seletor = new ZonePicker { Name = "Mira" });
		linha.AddChild(new BodyDoll { Name = "Corpo" });

		_mira = new Label { Text = "", HorizontalAlignment = HorizontalAlignment.Center };
		_mira.AddThemeFontSizeOverride("font_size", 12);
		v.AddChild(_mira);

		_letal = new Label { Text = "", HorizontalAlignment = HorizontalAlignment.Center };
		_letal.AddThemeFontSizeOverride("font_size", 12);
		v.AddChild(_letal);
	}

	// =====================================================================
	// RODAPE: a ajuda
	// =====================================================================
	// ============================ O GOLPE NAO SE ESCREVE MAIS (dono, 2026-09-25) ============================
	// Aqui morava o RELATO DO GOLPE -- "acertou 12,3 em Braco", "aparado com Perna (4,1)", "voce esquivou" --,
	// no meio da tela e no chat, a cada golpe que me envolvia. O pedido: *"a informacao de dano que voce da ou
	// recebe nao precisa aparecer no chat ou na tela, e pra block tambem"*. Quem conta a luta agora e o CORPO:
	// o clarao e a faisca do acerto, o empurrao, as feridas pintadas no sprite, o boneco do corpo no HUD, o
	// escudo do parry e os sons -- ver o `World.AoGolpe`, que desenha tudo isso a partir do mesmo `S2C.Hit`.
	// ======================================================================================================
	private void MontarRodape(Control raiz)
	{
		// O PAINEL DE TECLAS, fechado. Abre no TAB.
		_ajuda = Tema.Painel1();
		_ajuda.AnchorLeft = 0.5f; _ajuda.AnchorRight = 0.5f;
		_ajuda.AnchorTop = 1; _ajuda.AnchorBottom = 1;
		_ajuda.OffsetLeft = -230; _ajuda.OffsetRight = 230;
		// (2026-12-14, o pedido 376) Na foto de 720 linhas a voz cobria o rodape e o F1 ficava fora da tela.
		// A grade dita a altura minima. Crescer para cima conserva a margem inferior com todas as teclas.
		_ajuda.OffsetTop = -268; _ajuda.OffsetBottom = -56;
		_ajuda.GrowVertical = Control.GrowDirection.Begin;
		_ajuda.Visible = false;
		_ajuda.MouseFilter = Control.MouseFilterEnum.Ignore;
		// (2026-12-14, o pedido 376) A primeira coluna da ajuda coincide com o chat, que fica na camada 2.
		// Somente a lista sobe de camada. A dica de rodape fica no HUD e o painel conserva o tema que herdava da raiz.
		var camadaDaAjuda = new CanvasLayer { Name = "CamadaDaAjuda", Layer = 3 };
		AddChild(camadaDaAjuda);
		Tema.Aplicar(_ajuda);
		camadaDaAjuda.AddChild(_ajuda);

		_gradeAjuda = new GridContainer { Columns = 2 };
		_gradeAjuda.AddThemeConstantOverride("h_separation", 18);
		_gradeAjuda.AddThemeConstantOverride("v_separation", 5);
		_ajuda.AddChild(_gradeAjuda);
		MontarAjuda();

		Label dica = Tema.Legenda($"{Teclas.NomeDaAcao("ui_ajuda")}  teclas", Tema.TextoFraco, 12);
		dica.AnchorLeft = 0.5f; dica.AnchorRight = 0.5f;
		dica.AnchorTop = 1; dica.AnchorBottom = 1;
		dica.OffsetLeft = -60; dica.OffsetRight = 60;
		dica.OffsetTop = -34; dica.OffsetBottom = -14;
		dica.HorizontalAlignment = HorizontalAlignment.Center;
		dica.MouseFilter = Control.MouseFilterEnum.Ignore;
		raiz.AddChild(dica);
	}

	/// <summary>
	/// A LISTA DO TAB. Ela LE o registro de teclas em vez de escrever "C" e "ALT" na mao: quem
	/// religou o carregar de Ki pro G tem que ver G aqui, senao a ajuda passa a ensinar errado
	/// justamente o jogador que a mudou. Ver `Teclas.Ajuda`.
	/// </summary>
	private void MontarAjuda()
	{
		foreach (Node n in _gradeAjuda.GetChildren()) n.QueueFree();

		foreach ((string tecla, string oque) in Teclas.Ajuda())
		{
			var k = new Label { Text = tecla };
			k.AddThemeColorOverride("font_color", Tema.Destaque);
			k.AddThemeFontSizeOverride("font_size", 12);
			_gradeAjuda.AddChild(k);

			var d = new Label { Text = oque };
			d.AddThemeFontSizeOverride("font_size", 12);
			_gradeAjuda.AddChild(d);
		}
	}

	public override void _Input(InputEvent e)
	{
		// TAB no meio de uma frase e navegacao de campo, nao atalho -- e no meio de um embate ele e
		// mais uma tela abrindo por cima do quick time event. Ver `Foco.AtalhosMudos`.
		if (Foco.AtalhosMudos) return;
		if (e is not InputEventKey { Pressed: true, Echo: false } k) return;
		if (Teclas.ParaOVisor476(k) && PauseMenu.Instancia?.Aberto != true &&
			GameClient.Instance is { Connected: true } cli && cli.Atributos.Tem(Protocol.Poder.Scouter))
		{
			cli.AlternarScouter();
			GetViewport().SetInputAsHandled();
			return;
		}
		if (!Teclas.Bate("ui_ajuda", k)) return;

		// REMONTA AO ABRIR. A lista e feita uma vez no boot; sem isto, quem trocasse uma tecla na
		// pausa e abrisse o TAB leria a tecla ANTIGA -- uma tela dizendo o contrario da tela que
		// acabou de mudar.
		if (!_ajuda.Visible) MontarAjuda();
		_ajuda.Visible = !_ajuda.Visible;
		GetViewport().SetInputAsHandled();
	}

	// =====================================================================
	// ATUALIZACAO
	// =====================================================================
	private void MostrarAtividade(Protocol.Activity a)
	{
		_atividade.Text = a switch
		{
			Protocol.Activity.Treinando => "TREINANDO",
			Protocol.Activity.Meditando => "MEDITANDO",
			Protocol.Activity.Minerando => "MINERANDO",
			_ => "",
		};
		_atividade.AddThemeColorOverride("font_color",
			a == Protocol.Activity.Parado ? Tema.TextoFraco : Tema.Bom);
	}

	private void MostrarCombate()
	{
		if (GameClient.Instance is not { } cli) return;
		string zona = cli.ZonaMirada == 0 ? "livre" : Protocol.ZonaDe(cli.ZonaMirada);
		_mira.Text = $"mira: {zona}";
		_mira.AddThemeColorOverride("font_color", cli.ZonaMirada == 0 ? Tema.TextoFraco : Tema.Texto);

		_letal.Text = cli.Letal ? "GOLPE LETAL" : "nao-letal";
		_letal.AddThemeColorOverride("font_color", cli.Letal ? Tema.Perigo : Tema.TextoFraco);
	}

	/// <summary>
	/// O scouter chegou (ou foi embora). Redesenha a leitura de BP na hora: o BYOND tratava
	/// esse mesmo caso -- tirar o scouter com o painel aberto tinha que apagar o numero.
	/// </summary>
	private void MostrarPoderes(Protocol.AtributosState a)
	{
		bool antes = _temScouter;
		_temScouter = a.Tem(Protocol.Poder.Scouter);
		if (antes != _temScouter) Mostrar(_ficha);
	}

	/// <summary>(2026-10-31) O nome mudou no meio da sessao (o parto do bio-androide): o painel troca na hora, sem esperar a ficha.</summary>
	private void MostrarMeuNome() => _nome.Text = GameClient.Instance?.LocalName ?? "";

	private void Mostrar(SheetState f)
	{
		_ficha = f;
		_nome.Text = GameClient.Instance?.LocalName ?? "";
		_bp.Text = $"BP {Leitura(f.ExpressedBP)}";

		// ============================ A % DE PODER EFETIVO ============================
		// Ela APARECE MESMO SEM SCOUTER, e nao e furo no sigilo: e RAZAO, e o DM e explicito em nao
		// esconder multiplicador ("x2,5 de forma", "netBuff 80%"). Sem aparelho o BP ao lado le
		// "???" e esta linha e a unica leitura de condicao que sobra -- que e exatamente o papel
		// que o original dava aos numeros relativos.
		//
		// QUEM CALCULA E O SERVIDOR (`Fighter.Inteireza`, pelo `peakexBP`). Aqui nao ha conta
		// nenhuma pra copiar: sem scouter o cliente nem recebe os dois lados da fracao.
		_efetivo.Text = $"{f.Inteireza * 100:0}% efetivo";
		int tempo = f.AquecimentoS;
		_aquecimento.Text = tempo > 0 ? $"Aquecimento {tempo / 60}:{tempo % 60:00}" : "";
		_aquecimento.Visible = tempo > 0;
		_efetivo.AddThemeColorOverride("font_color",
			f.Inteireza >= 0.9 ? Tema.Bom : f.Inteireza <= 0.5 ? Tema.Perigo : Tema.Texto);

		MostrarAVida(f);

		// O TETO ANTES DO VALOR: e ele que diz quanto da barra o roxo de quem passou dos 100% cobre. Ver `Barra.Teto`.
		_ki.Teto = f.TrilhoDeKi;
		_ki.Valor = f.RazaoDeKi;

		_vigor.Valor = f.RazaoDeVigor;
		_nutricao.Valor = f.RazaoDeNutricao;
		MostrarOsAvisosDoCorpo(f);
	}

	/// <summary>
	/// (2026-10-27, o pedido 127) A BARRA VIDA E A PARTE QUE DERRUBA: a pior entre cabeca, torso e abdomen (`Body.VidaQueDerruba`, pelo corpo que o
	/// servidor manda so pro dono), e nao mais a media do corpo inteiro -- o dono: *"pra assim o jogador saber se vai desmaiar mesmo ou nao"*. O
	/// traco dos 20% (`Barra.Limiar`) e a linha do desmaio. Sem corpo na mao (os primeiros quadros), vale a ficha como era.
	///
	/// (2026-12-01, o pedido 277) A PRIMEIRA VIDA DO CORPO NAO E GOLPE: a media da ficha e a pior parte do corpo sao contas diferentes (a
	/// cabeca a 40% num corpo a 85%), e a barra que passa de uma pra outra RECOMECA -- sem isso, quem entra no jogo ferido via o palha de
	/// um golpe que nao levou.
	/// </summary>
	private void MostrarAVida(SheetState f)
	{
		bool doCorpo = GameClient.Instance?.Corpo != null;
		if (doCorpo && !_vidaDoCorpo) _hp.Recomecar();
		_vidaDoCorpo = doCorpo;
		_hp.Valor = VidaNaTela(f) / 100.0;
	}

	/// <summary>
	/// (2026-10-27, o pedido 127) A VIDA QUE SE MOSTRA, 0-100: a pior parte que derruba, ou a ficha enquanto o corpo nao chegou. A MESMA conta
	/// pra barra VIDA daqui e pra Vida do menu P -- a barra da aba Stats e a faixa da aba Corpo (o dono: *"Faz o menu P seguir a do HUD"*).
	/// Duas telas, uma regua.
	/// </summary>
	public static double VidaNaTela(SheetState f)
	{
		List<Protocol.ParteState>? corpo = GameClient.Instance?.Corpo;
		double? pior = corpo == null ? null : Jandirus.Core.Combat.Body.VidaQueDerruba(corpo.Select(p => (p.Nome, (double)p.Vida, p.Decepado)));
		return pior ?? f.HP;
	}

	/// <summary>O corpo por membro chegou (`S2C.Corpo`): a barra VIDA se redesenha na hora, sem esperar a proxima ficha.</summary>
	private void AoMudarCorpo(List<Protocol.ParteState> _) => MostrarAVida(_ficha);

	/// <summary>
	/// O BP COMO ELE PODE SER LIDO. Duas portas, e as duas fecham do mesmo jeito:
	///
	///   1. O NUMERO NEM VEIO. O servidor manda ausencia de dado (NaN) pra quem nao tem como
	///      ler poder -- ver <c>GameServer.Sigilo.SemLeitura</c>. Nao ha o que esconder porque
	///      nao ha o que mostrar, e nem um cliente modificado tira numero de onde nao tem.
	///   2. O NUMERO VEIO MAS EU NAO TENHO SCOUTER. Enquanto o corte do servidor nao estiver
	///      ligado nos dois envios de ficha, a tela nao pode contradizer a regra. (2026-10-24) ESTA PORTA
	///      SAIU: o corte esta nos dois envios (`GameServer.FichaVisivel`), e sem scouter o numero passou a
	///      chegar de proposito pra quem tem o Sense no nivel 4 -- o proprio poder (`SenteOProprioPoder`).
	///      Quem decide e o servidor; a tela escreve o que chega.
	///
	/// So o BP EXPRESSO e mostrado, e e o que o HUD do BYOND fazia (HUD.dm:24-28: `beepee =
	/// usr.expressedBP`). O BP base e a conta interna do treino; quem le poder le o que o corpo
	/// esta expressando AGORA.
	/// </summary>
	private string Leitura(double bp) =>
		double.IsNaN(bp) ? "???" : Numero(bp);

	// (2026-12-17, o pedido 426) Uma bussola pequena fora do circulo da seta do Sense. A marca continua ao fechar o menu.
	private Control _rota426 = null!;
	private StyleBoxFlat _moldura426 = null!;
	private int _distancia426 = -1;
	private string _idioma426 = "", _legenda426 = "";
	private Vector2 _tamanho426;
	internal Rect2? RotaNaTela426 { get; private set; }
	internal Vector2 RumoDaRota426 { get; private set; }
	internal string TextoDaRota426 => RotaNaTela426 != null ? _legenda426 : "";

	private void Acompanhar426()
	{
		if (GameClient.Instance is { Marca426: not null, Connected: false } fora) fora.Marcar426(null);
		bool ativa = GameClient.Instance?.Marca426 != null;
		if (_rota426.Visible != ativa) _rota426.Visible = ativa;
		if (ativa) _rota426.QueueRedraw();
		else { RotaNaTela426 = null; RumoDaRota426 = Vector2.Zero; }
	}

	private Rect2? EspacoDaRota426(Vector2 centro)
	{
		// Os paineis podem ser escalados pelo jogador. Tentar primeiro abaixo do corpo, depois acima ou nas laterais.
		Rect2 tela = new(Vector2.Zero, _rota426.Size);
		bool Livre(Rect2 candidato)
		{
			Rect2 faixa = candidato.Grow(5);
			bool Toca(Rect2? area) => area is { } a && faixa.Intersects(a);
			bool Cobre(Control? c) => c != null && c.IsVisibleInTree() && Toca(c.GetGlobalRect());
			return tela.Encloses(faixa) && faixa.Position.Y >= 58 && faixa.End.Y <= tela.End.Y - 70
				&& !Toca(RetanguloDasQuests) && !Toca(RetanguloDoCorpo) && !Toca(RetanguloDoStatus) && !Toca(RetanguloDasLetras)
				&& !Toca(Chat.RetanguloNaTela) && !Cobre(_pilhaDoHud) && !Cobre(_torneio) && !Cobre(RadarNaTela.Instancia) && !Cobre(_ajuda);
		}
		Rect2 Em(Vector2 deslocamento) => new((centro + deslocamento - _tamanho426 / 2).Round(), _tamanho426);
		float folga = RastroNaTela.RaioDaSeta + RastroNaTela.TamanhoDaSeta + 18;
		Vector2 y = Vector2.Down * (folga + _tamanho426.Y / 2), x = Vector2.Right * (folga + _tamanho426.X / 2);
		Rect2 r = Em(y);
		if (Livre(r)) return r;
		r = Em(-y);
		if (Livre(r)) return r;
		r = Em(x);
		if (Livre(r)) return r;
		r = Em(-x);
		return Livre(r) ? r : null;
	}

	private void DesenharRota426()
	{
		RotaNaTela426 = null;
		RumoDaRota426 = Vector2.Zero;
		if (GameClient.Instance is not { Marca426: { } destino } cli || World.Instancia is not { } mundo
			|| !mundo.LugarMontado.Zona.Equals(cli.Zone) || mundo.PosicaoLocal is not { } aqui) return;
		// Mesmo raio de atendimento e arredondamento de NaPraca412 e MenuCidade412. O servidor ainda confere cada acao.
		int distancia = Mathf.CeilToInt(aqui.DistanceTo(destino) / Jandirus.Core.World.ZoneCollision.TileSize);
		bool chegou = distancia <= 6;
		var fonte = ThemeDB.FallbackFont;
		if (_distancia426 != distancia || _idioma426 != Idioma.Atual)
		{
			_distancia426 = distancia;
			_idioma426 = Idioma.Atual;
			_legenda426 = Idioma.Desenhar(chegou ? "Você chegou à praça." : $"Centro cívico · {distancia} células");
			_tamanho426 = new Vector2(42 + Mathf.Ceil(fonte.GetStringSize(_legenda426, fontSize: 13).X), 28);
		}
		Transform2D tela = mundo.GetViewport().GetCanvasTransform();
		Vector2 eu = tela * aqui;
		if (EspacoDaRota426(eu) is not { } caixa) return;
		RotaNaTela426 = caixa;
		_rota426.DrawStyleBox(_moldura426, caixa);
		Vector2 centro = caixa.Position + new Vector2(16, 14);
		if (chegou)
			_rota426.DrawPolyline([centro + new Vector2(-6, 0), centro + new Vector2(-2, 4), centro + new Vector2(6, -5)], MapaDoLugarNaTela.CorDaPraca426, 3, true);
		else
		{
			RumoDaRota426 = (tela * destino - eu).Normalized();
			MapaDoLugarNaTela.Agulha426(_rota426, centro, RumoDaRota426);
		}
		_rota426.DrawString(fonte, caixa.Position + new Vector2(32, 19), _legenda426, HorizontalAlignment.Left, -1, 13, Tema.Texto);
	}

	public override void _Process(double delta)
	{
		Acompanhar426();
		// A HORA E O CLIMA. A FASE DA LUA NAO ENTRA AQUI: ela tem mostrador proprio no canto
		// direito (ver `LuaNoCeu`), com o disco desenhado -- repetir o nome dela nesta linha seria
		// dizer duas vezes a mesma coisa em dois cantos da tela.
		if (World.Instancia?.Ceu is { } ceu)
		{
			// (2026-12-09, o pedido 358 do dono: "tira o poente no espaco") NO ESPACO O CANTO DA HORA FICA VAZIO: o vacuo nao tem ceu, e o
			// `Ceu.RelogioDaZona` o da como o crepusculo parado -- a hora que o `NomeDaHora` chama de "poente". A lua ja some la sozinha.
			bool noEspaco = GameClient.Instance is { } cli && Jandirus.Core.World.Espaco.EhEspaco(cli.Zone);
			string txt = noEspaco ? "" : Jandirus.Core.World.Ceu.NomeDaHora(ceu.Hora);
			if (World.Instancia.TempoQueFaz is { Ativo: true } tq)
				txt += " · " + Jandirus.Core.World.Clima.Nome(tq.Tipo);
			_hora.Text = txt;

			_lua.Aplicar(ceu, World.Instancia.TempoQueFaz?.Encobre ?? 0, World.Instancia.EuEstouSobTeto);
		}
	}

	/// <summary>BP fica em bilhoes rapido: notacao curta em vez de 14 digitos na tela.</summary>
	private static string Numero(double v) => v switch
	{
		>= 1e12 => $"{v / 1e12:0.##} T",
		>= 1e9 => $"{v / 1e9:0.##} B",
		>= 1e6 => $"{v / 1e6:0.##} M",
		>= 1e3 => $"{v / 1e3:0.##} k",
		_ => v.ToString("0.#"),
	};
}
