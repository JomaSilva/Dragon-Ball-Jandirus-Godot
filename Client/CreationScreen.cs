using Godot;
using Jandirus.Core.Appearance;
using Jandirus.Core.Races;

namespace Jandirus.Client;

/// <summary>
/// CRIACAO DE PERSONAGEM com PREVIA AO VIVO.
///
/// O boneco fica na tela e muda NA HORA a cada escolha -- cabelo, cor, pele, roupa. Tudo
/// acontece ANTES de conectar: so no fim o cliente abre a conexao e manda a ficha inteira,
/// e o servidor confere. Isso significa que esta tela nao depende de rede nenhuma, e que o
/// jogador nunca ocupa uma vaga no servidor enquanto decide o penteado.
///
/// A tela e so COLETA e DESENHO. Quem decide stat, BP e classe e o servidor, com o mesmo
/// RaceCatalog -- a classe continua sendo sorteio cego, por isso ela nao aparece aqui. (2026-10-19) Menos a do
/// Frost Demon: o DM a diz na escolha da raca e a tela de formas depende dela -- ver `PaginaDeFormas`.
/// </summary>
public partial class CreationScreen : CanvasLayer
{
	public event Action<CharacterDraft, Appearance>? Pronto;
	public event Action? Cancelado;

	/// <summary>Nome ja digitado na tela de login -- nao faz o jogador digitar duas vezes.</summary>
	public string NomeInicial = "";

	private readonly CharacterDraft _ficha = new();
	private readonly Appearance _visual = new();
	private RaceCatalog? _racas;
	private VisualCatalog? _cat;

	private OptionButton _corpo = null!;
	private GridContainer _gradeCabelo = null!, _gradeRoupa = null!;
	private GridContainer _gradeRaca = null!;
	private VBoxContainer _caixaLinhagem = null!;
	private LineEdit _nome = null!;
	private TextEdit _historia = null!;
	private SpinBox _idade = null!;
	private Label _notaDoJovem481 = null!;
	private Label _descricao = null!, _erro = null!, _notaDaIdade = null!, _contaLetras = null!;
	private HBoxContainer _linhaCorpo = null!;
	private VBoxContainer _blocoCabelo = null!;

	/// <summary>O sexo escolhido na etapa propria. "Male" pras racas que nao tem o passo.</summary>
	private string _generoEscolhido = "Male";

	/// <summary>
	/// (v0.3.0) A RACA SORTEADA DA VAGA, no modo de racas aleatorias do servidor (`SlotInfo.RacaSorteada`), e a sub-raca dela.
	/// Vazia = o jogador escolhe. Com ela, as etapas de mundo, raca e linhagem somem (`Etapa.Cabe`) e a criacao abre no berco.
	/// </summary>
	private string _racaSorteada = "", _linhagemSorteada = "";

	/// <summary>DEFEITO INJETADO (`--diagv030`, RA): a tela ignora o sorteio na hora de esconder as etapas -- o jogo de antes.</summary>
	internal static bool EtapasDoSorteioVisiveisDeTeste;

	/// <summary>
	/// (2026-10-17) O BEBE de quem este personagem nasce -- a criacao do filho (<see cref="ReabrirComoFilho"/>) --, ou nulo. Como no
	/// sorteio, a raca vem dada; a linhagem so aparece quando o bebe oferece mais de uma, e o berco nao se escolhe.
	/// </summary>
	private OfertaDeBebe? _filho;

	/// <summary>A RACA JA VEM DADA -- pelo sorteio da vaga ou pelo bebe --, e as etapas de mundo e raca somem (`Etapa.Cabe`).</summary>
	private bool RacaDada => (_racaSorteada.Length > 0 || _filho != null) && !EtapasDoSorteioVisiveisDeTeste;

	/// <summary>(2026-10-19) A escolha dos corpos do Frost Demon -- as abas e a grade, num componente que a tela em jogo tambem usa.</summary>
	private EscolhaDeFormasDoFrost _escolhaDeFormas = null!;

	/// <summary>
	/// (2026-10-19) A CLASSE DE FROST DEMON QUE O SERVIDOR SORTEOU PRA ESTA VAGA (`SlotInfo.ClasseDoFrost`) -- tres corpos ou sete.
	/// Normal quando a vaga nao disse nada (o filho, a tela montada antes da lista de vagas). Ver `Reabrir`.
	/// </summary>
	private string _classeDoFrost = FormasDeFrost.ClasseNormal;
	private HBoxContainer _linhaCorCabelo = null!, _linhaCorOlho = null!;
	private ColorPickerButton _corCabelo = null!, _corOlho = null!;
	private CheckBox _tingirCabelo = null!, _tingirOlho = null!;
	private VBoxContainer _blocoCores481 = null!;
	private GradeDeCores481 _cores481 = null!;
	private CharacterVisual _boneco = null!;
	private VBoxContainer _listaRoupa = null!;

	public override void _Ready()
	{
		// acima da tela de login (que fica na camada 1). O Boot ainda esconde a de login,
		// mas duas telas empilhadas na MESMA camada dependem da ordem de criacao pra decidir
		// quem fica na frente -- e isso e o tipo de coisa que volta a quebrar sozinha.
		Layer = 2;

		_racas = Carregar("res://Assets/Data/races.json", RaceCatalog.Parse);
		_cat = Carregar("res://Assets/Data/visual.json", VisualCatalog.Parse);
		if (_racas == null) GD.PushWarning("[criacao] sem races.json -- rode o AssetPipeline (comando 'races')");
		if (_cat == null) GD.PushWarning("[criacao] sem visual.json -- rode o AssetPipeline (comando 'visual')");

		Montar();
		MontarGrades();
		EscolherPlaneta(CharacterDraft.Planetas[0]);
		MostrarEtapa();
	}

	private static T? Carregar<T>(string caminho, Func<string, T> parse) where T : class =>
		Godot.FileAccess.FileExists(caminho) ? parse(Godot.FileAccess.GetFileAsString(caminho)) : null;

	// =====================================================================
	// LAYOUT
	// =====================================================================
	private void Montar()
	{
		var fundo = new ColorRect { Color = Tema.Fundo, AnchorRight = 1, AnchorBottom = 1 };
		AddChild(fundo);

		var centro = new CenterContainer
		{
			AnchorRight = 1, AnchorBottom = 1,
			GrowHorizontal = Control.GrowDirection.Both,
			GrowVertical = Control.GrowDirection.Both,
		};
		AddChild(centro);

		Tema.Aplicar(centro);

		var colunas = new HBoxContainer();
		colunas.AddThemeConstantOverride("separation", 24);
		centro.AddChild(colunas);
		_colunas481 = colunas;

		_palco = MontarPalco();
		colunas.AddChild(_palco);
		colunas.AddChild(MontarFormulario());
		colunas.MinimumSizeChanged += CaberOAnuncio481;   // a pagina que cresce depois de aberta (a recusa em vermelho, por exemplo)
	}

	/// <summary>A coluna do boneco. Escondida na etapa do planeta -- ver `MostrarEtapa`.</summary>
	private Control? _palco;
	private bool _previaJovem480;
	private bool _menorDeIdade481;
	private HBoxContainer _idadesDaPrevia480 = null!;

	// (2026-12-23, o pedido 482) a pagina do tamanho: a lista de cartoes, a nota da raca, e se ela esta aberta
	private Control _paginaDoTamanho482 = null!;
	private VBoxContainer _tamanhos482 = null!;
	private Label _notaDoTamanho482 = null!;
	private bool _vendoOTamanho482;

	// (2026-12-22, o pedido 481) No jogo o corpo e o da idade. A previa acompanha a caixa quando ela cruza a idade de adulto da raca, e os dois
	// botoes continuam pra comparar as pecas nos dois tamanhos em qualquer pagina.
	private void AcompanharAIdade481()
	{
		bool menor = Envelhecimento.CorpoJovem(_ficha.Race, _idade.Value);
		if (menor == _menorDeIdade481) return;
		_menorDeIdade481 = menor;
		MostrarIdadeNaPrevia482(menor);
	}

	private void MostrarIdadeNaPrevia482(bool jovem)
	{
		_previaJovem480 = jovem;
		_idadesDaPrevia480.GetChild<Button>(jovem ? 1 : 0).SetPressedNoSignal(true);
		_idadesDaPrevia480.GetChild<Button>(jovem ? 0 : 1).SetPressedNoSignal(false);
		Previa();
	}

	/// <summary>(2026-12-23, o pedido 482) O QUE A TELA DIZ DA IDADE E DO TAMANHO, refeito a cada raca: cada uma vira adulta numa idade.</summary>
	private void DizerAIdadeDaRaca482(string raca)
	{
		int anos = Envelhecimento.IdadeDeAdulto(raca);
		foreach (Button b in _idadesDaPrevia480.GetChildren().OfType<Button>())
			b.TooltipText = $"Muda só a prévia. No jogo, o personagem usa o corpo jovem até completar {anos} anos.";
		_notaDoTamanho482.Text = anos > 0
			? $"O tamanho vale no corpo de adulto. Até completar {anos} anos, o personagem é sempre Small."
			: "Esta raça já nasce com o corpo de adulto.";
		// so estas duas tem forma que incha o corpo (`Catalogo.CorpoAVista`); os nomes delas sao descoberta de quem joga
		if (raca is "Saiyan" or "Halfbreed") _notaDoTamanho482.Text += " Algumas formas deixam o corpo Large enquanto duram.";
	}

	/// <summary>A nota da pagina da idade, que muda com o corpo tambem: nem todo corpo tem a folha de jovem, e a crianca e Small em todos.</summary>
	private void DizerOCorpoDaIdade482()
	{
		int anos = Envelhecimento.IdadeDeAdulto(_ficha.Race);
		_notaDoJovem481.Visible = anos > 0;
		_notaDoJovem481.Text = TemCorpoJovem481() ? $"Até completar {anos} anos, o personagem usa o corpo jovem, no tamanho Small."
			: $"Até completar {anos} anos, o personagem é sempre Small.";
	}

	/// <summary>Este corpo tem a versao jovem? So nas racas que envelhecem, e nos corpos que ganharam a folha.</summary>
	private bool TemCorpoJovem481() =>
		_cat != null && Envelhecimento.CorpoJovem(_ficha.Race, 1) && PaletaCorpo481.TemJovem(_cat.CorpoSprite(_visual, _ficha.Race, Genero()));

	/// <summary>O palco da previa: o boneco grande, girando com as setas.</summary>
	private Control MontarPalco()
	{
		var caixa = new VBoxContainer { CustomMinimumSize = new Vector2(230, 0) };

		var moldura = new PanelContainer { CustomMinimumSize = new Vector2(230, 260) };
		// a previa fica num painel de borda VIVA: e o assunto da tela, nao um acessorio
		moldura.AddThemeStyleboxOverride("panel", Tema.Caixa(Tema.PainelClaro, Tema.BordaViva, 10));
		caixa.AddChild(moldura);

		// RECORTA: o boneco e um Node2D e ignora o layout do container -- sem isto ele escorre
		// por cima dos botoes de girar quando o sprite e alto
		var palco = new Control { ClipContents = true };
		moldura.AddChild(palco);

		// escala 5x: o sprite tem 32 px e a ideia e ver o penteado, nao adivinhar
		_boneco = new CharacterVisual { Name = "Previa", Scale = new Vector2(5, 5) };
		palco.AddChild(_boneco);

		// A POSICAO SEGUE O PAINEL, e nao um par de numeros cravados.
		//
		// Estava `Position = (115, 170)` -- metade de 230 e um pouco abaixo de metade de 260, os
		// valores do `CustomMinimumSize`. Mas `CustomMinimumSize` e um MINIMO: quem decide o
		// tamanho real do painel e o layout, e ele cresce com a janela e com o conteudo ao lado.
		// Assim que o painel deixa de ter exatamente 230x260, o boneco sai do centro -- desce,
		// escorrega pro lado, e em painel mais baixo chega a ser cortado pelo `ClipContents`.
		// Numero cravado contra caixa elastica so acerta na resolucao em que foi medido.
		//
		// Os pes ficam num terco a partir de baixo em vez do centro exato: o personagem tem
		// cabelo pra cima e nada pra baixo, entao centrar o QUADRO deixa a figura visualmente
		// baixa. Centrar onde o olho ve o corpo e o que parece centrado.
		void Centralizar()
		{
			Vector2 tam = palco.Size;
			if (tam.X <= 0 || tam.Y <= 0) return;
			_boneco.Position = new Vector2(tam.X * 0.5f, tam.Y * 0.62f);
		}
		palco.Resized += Centralizar;
		palco.Ready += Centralizar;

		var giro = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
		foreach ((string txt, Jandirus.Core.World.Facing dir) in new[]
				 {
					 ("◀", Jandirus.Core.World.Facing.West), ("▼", Jandirus.Core.World.Facing.South),
					 ("▲", Jandirus.Core.World.Facing.North), ("▶", Jandirus.Core.World.Facing.East),
				 })
		{
			var b = new Button { Text = txt, CustomMinimumSize = new Vector2(46, 0) };
			Jandirus.Core.World.Facing d = dir;
			b.Pressed += () =>
			{
				_facingAtual = d;   // (2026-12-21, o pedido 480) Conservar o mesmo angulo entre a previa adulta e a jovem.
				_boneco.SetMotion(d, _andando430);
			};
			giro.AddChild(b);
		}
		caixa.AddChild(giro);

		var andar = new CheckBox { Text = "andando", ButtonPressed = false };
		andar.Toggled += on => { _andando430 = on; _boneco.SetMotion(_facingAtual, on); };
		caixa.AddChild(andar);

		// (2026-12-21, o pedido 480) Apenas a previa. Duas opcoes na coluna de 230 px, abaixo do giro.
		_idadesDaPrevia480 = new HBoxContainer { Name = "IdadesDaPrevia480" };
		var grupo = new ButtonGroup();
		foreach (bool jovem in new[] { false, true })
		{
			var botao = new Button
			{
				Text = jovem ? "Jovem" : "Adulto", ToggleMode = true, ButtonGroup = grupo, ButtonPressed = !jovem,
				SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			};
			botao.Pressed += () =>
			{
				_previaJovem480 = jovem;
				Previa();
			};
			_idadesDaPrevia480.AddChild(botao);
		}
		caixa.AddChild(_idadesDaPrevia480);

		return caixa;
	}

	private Jandirus.Core.World.Facing _facingAtual = Jandirus.Core.World.Facing.South;

	// =====================================================================
	// O ASSISTENTE
	// =====================================================================
	/// <summary>
	/// UMA ETAPA DA CRIACAO: o titulo, a pagina, e se ela vale pra este personagem.
	///
	/// O `Cabe` e o que faz o assistente pular sozinho o que nao se aplica -- linhagem so existe
	/// em tres racas, genero nao existe em cinco, e cabelo nao existe em seis. Uma etapa vazia com
	/// "nada a escolher aqui" seria um passo a mais pra atravessar sem motivo.
	/// </summary>
	private sealed record Etapa(string Titulo, string Dica, Control Pagina, Func<bool> Cabe);

	private readonly List<Etapa> _etapas = [];
	private int _passo;
	private Label _tituloEtapa = null!, _dicaEtapa = null!, _trilha = null!;

	/// <summary>
	/// (v0.3.0) O ANUNCIO DE QUEM NAO PEDIU A CRIACAO: a volta da reencarnacao abre esta tela sozinha, e a frase do Enma fica
	/// em cima dizendo por que (`Boot.AoSerDespedido`). Vazio, ele nem aparece.
	/// </summary>
	private Label _anuncio = null!;
	private Button _btVoltar = null!, _btAvancar = null!;
	private VBoxContainer _pilha = null!;

	/// <summary>
	/// A CRIACAO EM ETAPAS, e nao um formulario so.
	///
	/// ============================ POR QUE MUDOU ============================
	/// Era uma coluna unica com nome, dois dropdowns, idade, corpo, tres seletores de cor e duas
	/// grades roláveis -- tudo visivel ao mesmo tempo. O dono resumiu em quatro palavras: "a criacao
	/// de personagem ta mt simples". O problema nao era falta de opcao, era que TUDO tinha o mesmo
	/// peso: escolher o planeta onde a sua historia comeca parecia tao importante quanto marcar uma
	/// caixinha de tingir olho.
	///
	/// O original faz uma pergunta por tela (`ui_choose` do `CreationUI.dm`), com ICONE em cada
	/// resposta, e e isso que da peso a escolha. Aqui cada etapa e uma pagina; o boneco da previa
	/// fica ao lado o tempo todo, entao ninguem perde o que ja montou.
	/// =======================================================================
	/// </summary>
	private Control MontarFormulario()
	{
		PanelContainer painel = Tema.Painel1(18);
		var caixa = new VBoxContainer { CustomMinimumSize = new Vector2(470, 470) };
		caixa.AddThemeConstantOverride("separation", 7);
		painel.AddChild(caixa);

		_anuncio = new Label
		{
			HorizontalAlignment = HorizontalAlignment.Center,
			AutowrapMode = TextServer.AutowrapMode.Word,
			Visible = false,
		};
		_anuncio.AddThemeColorOverride("font_color", Tema.Destaque);
		caixa.AddChild(_anuncio);

		_tituloEtapa = new Label { HorizontalAlignment = HorizontalAlignment.Center };
		_tituloEtapa.AddThemeFontSizeOverride("font_size", 24);
		caixa.AddChild(_tituloEtapa);

		_dicaEtapa = new Label
		{
			HorizontalAlignment = HorizontalAlignment.Center,
			AutowrapMode = TextServer.AutowrapMode.Word,
		};
		_dicaEtapa.AddThemeColorOverride("font_color", Tema.TextoFraco);
		_dicaEtapa.AddThemeFontSizeOverride("font_size", 13);
		caixa.AddChild(_dicaEtapa);
		caixa.AddChild(new HSeparator());

		// A PILHA: todas as paginas vivem aqui, e so a da vez fica visivel. Nao se destroi nada --
		// voltar uma etapa tem que devolver exatamente o que o jogador tinha escolhido.
		_pilha = new VBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
		caixa.AddChild(_pilha);

		MontarEtapas();

		_descricao = new Label { AutowrapMode = TextServer.AutowrapMode.Word, CustomMinimumSize = new Vector2(0, 46) };
		_descricao.AddThemeColorOverride("font_color", Tema.TextoFraco);
		_descricao.AddThemeFontSizeOverride("font_size", 13);
		caixa.AddChild(_descricao);

		_erro = new Label { HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.Word };
		_erro.AddThemeColorOverride("font_color", Tema.Perigo);
		caixa.AddChild(_erro);

		_trilha = new Label { HorizontalAlignment = HorizontalAlignment.Center };
		_trilha.AddThemeColorOverride("font_color", Tema.TextoFraco);
		_trilha.AddThemeFontSizeOverride("font_size", 12);
		caixa.AddChild(_trilha);

		var botoes = new HBoxContainer();
		_btVoltar = new Button { Text = "Voltar", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		_btVoltar.Pressed += Retroceder;
		botoes.AddChild(_btVoltar);

		_btAvancar = new Button { Text = "Avançar", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		_btAvancar.Pressed += Avancar;
		botoes.AddChild(_btAvancar);
		caixa.AddChild(botoes);

		// OPCOES E SAIR, a terceira das tres telas do lobby -- e a que mais precisa: e aqui que o
		// jogador passa mais tempo antes de entrar no mundo, com a trilha do menu tocando. Fica numa
		// linha ABAIXO do par Voltar/Avancar de proposito: sao botoes de outro assunto, e mistura-los
		// na mesma fileira do assistente faria "Sair do jogo" parecer "sair da criacao".
		caixa.AddChild(BotoesDoLobby.Montar(this));

		return painel;
	}

	private void MontarEtapas()
	{
		// ============================ ESTA ETAPA NAO E MAIS "ONDE VOCE NASCE" ============================
		// Ela nunca foi, na verdade: `pl.Planeta` so filtra QUAIS RACAS aparecem e nunca decidiu lugar
		// nenhum de jogo. Enquanto todo mundo nascia na Terra cravada, o titulo era so impreciso;
		// agora que existe a etapa "O BERCO", que decide de verdade, dois passos prometendo a mesma
		// coisa e uma tela contradizendo a si mesma -- um Frost Demon escolhido nesta pagina sob
		// "Vegeta" nasce em Icer, e nada explicaria isso ao jogador.
		// ==========================================================================================
		_etapas.Add(new Etapa("DE ONDE VEM O SEU POVO?",
			"O mundo que você escolhe aqui decide quais povos podem te gerar -- onde você "
			+ "vai acordar quem diz é o seu povo, mais adiante.", PaginaDePlaneta(), () => !RacaDada));

		// (v0.3.0) AS TRES PRIMEIRAS SOMEM COM A RACA SORTEADA: no modo de racas aleatorias do servidor quem decide mundo, raca e
		// linhagem e o sorteio da vaga (`GameServer.ModoDeRacas.cs`), e uma etapa sem escolha seria um passo a mais sem motivo.
		_etapas.Add(new Etapa("ESCOLHA SUA RAÇA",
			"O que você é importa mais que tudo o que vier depois.", PaginaDeRaca(), () => !RacaDada));

		_etapas.Add(new Etapa("LINHAGEM",
			"O sangue de onde você vem, dentro do seu próprio povo.", PaginaDeLinhagem(),
			() => _filho != null ? _filho.Linhagens.Length > 1 : !RacaDada && CharacterDraft.EscolhasDeClasse(_ficha.Race).Length > 0));

		// O BERCO VEM DEPOIS DA LINHAGEM, e a ordem e a da regra: o planeta e funcao da RACA (e, nas
		// duas excecoes, da classe que ainda vai ser sorteada). Perguntar antes de a raca existir
		// seria mostrar o berco de outro corpo -- o mesmo erro que a etapa do planeta ja teve com a
		// descricao da raca (ver `DescreverRacasDoPlaneta`).
		_etapas.Add(new Etapa("O BERÇO",
			"Onde o seu povo te põe no mundo -- e se você prefere acordar longe dele.",
			// (2026-10-17) O FILHO NAO ESCOLHE BERCO: nasce do lado da mae (ou, com ela fora do jogo, no berco da raca).
			PaginaDeBerco(), () => _filho == null));

		_etapas.Add(new Etapa("GÊNERO", "", PaginaDeGenero(), () => _ficha.TemGenero));

		_etapas.Add(new Etapa("APARÊNCIA",
			"O corpo, a pele e o cabelo.", PaginaDeAparencia(),
			() => !Jandirus.Core.Races.FormasDeFrost.EhFrost(_ficha.Race)));

		// (2026-12-18, o pedido 430) O corpo DemonForm1 e o unico que tem Evoluir. Os demais pulam esta etapa.
		_etapas.Add(new Etapa("CORES DA EVOLUÇÃO", "Esta é uma prévia. Você começa na forma inicial.", PaginaDaEvolucao430(), PodeEvoluir430));

		// A ETAPA QUE SO O FROST DEMON VE, e ela SUBSTITUI a de aparencia.
		_etapas.Add(new Etapa("AS SUAS FORMAS",
			"Um Frost Demon não tem um corpo: tem vários. Escolha o de cada degrau.",
			PaginaDeFormas(), () => Jandirus.Core.Races.FormasDeFrost.EhFrost(_ficha.Race)));

		_etapas.Add(new Etapa("ROUPA",
			$"Até {Appearance.MaxRoupa} peças. Escolha as cores de cada uma.", PaginaDeRoupa(), () => true));

		_etapas.Add(new Etapa("TAMANHO DO CORPO",
			"A ÚNICA escolha desta tela que mexe em atributo -- e ela é permanente.",
			_paginaDoTamanho482 = PaginaDePorte(), () => CharacterDraft.EscolheTamanho(_ficha.Race)));

		_etapas.Add(new Etapa("QUEM É VOCÊ?",
			"Nome, idade e a história que te trouxe até aqui.", PaginaDeIdentidade(), () => true));
	}

	/// <summary>A pagina da etapa atual, escondendo as outras.</summary>
	private void MostrarEtapa()
	{
		_passo = Math.Clamp(_passo, 0, _etapas.Count - 1);
		Etapa e = _etapas[_passo];

		for (int i = 0; i < _etapas.Count; i++) _etapas[i].Pagina.Visible = i == _passo;

		_tituloEtapa.Text = e.Titulo;
		_dicaEtapa.Text = _ficha.Race == "Demon" && e.Titulo == "APARÊNCIA" ? "Escolha DemonForm1 para personalizar a evolução." : e.Dica;
		_dicaEtapa.Visible = e.Dica.Length > 0;
		bool evolucao = e.Pagina == _paginaDaEvolucao430;
		if (_previaDaEvolucao430 != evolucao)
		{
			_previaDaEvolucao430 = evolucao;
			_facingAtual = Jandirus.Core.World.Facing.South;
			Previa();
		}
		// (2026-12-23, o pedido 482) A PAGINA DO TAMANHO MOSTRA O ADULTO, que e em quem ele aparece; ao sair, a previa volta pra idade da caixa.
		if (_vendoOTamanho482 != (e.Pagina == _paginaDoTamanho482))
		{
			_vendoOTamanho482 = !_vendoOTamanho482;
			MostrarIdadeNaPrevia482(!_vendoOTamanho482 && _menorDeIdade481);
		}
		_erro.Text = "";

		// ============================ O BONECO SO APARECE QUANDO HA BONECO ============================
		// Na etapa do PLANETA nao ha personagem nenhum ainda -- o corpo ao lado era o padrao de uma
		// raça que o jogador nao escolheu, e ele ficava ali sugerindo que aquela ja era a escolha.
		// A tela de "onde voce nasce" e sobre o mundo, e nao sobre um humano palido de sunga.
		// ==============================================================================================
		bool temCorpo = _passo > 0;
		if (_palco != null) _palco.Visible = temCorpo;

		// O RODAPE FALA DO QUE A TELA PERGUNTA: no planeta, dos povos dele; no resto, da raça.
		_descricao.Text = _passo == 0 ? DescreverRacasDoPlaneta(_ficha.Planet) : Descrever(_ficha.Race);

		// A TRILHA CONTA SO AS ETAPAS QUE ESTE PERSONAGEM TEM. Mostrar "4 de 9" pra um Namekuseijin
		// que nunca vera genero nem aparencia de frost seria prometer telas que nao existem.
		int total = _etapas.Count(x => x.Cabe());
		int aqui = _etapas.Take(_passo + 1).Count(x => x.Cabe());
		_trilha.Text = $"etapa {aqui} de {total}";

		_btVoltar.Text = PrimeiraEtapa ? "Cancelar" : "Voltar";
		_btAvancar.Text = UltimaEtapa ? "Entrar no mundo" : "Avançar";
		MostrarAnuncio481();
	}

	/// <summary>
	/// (2026-12-23, o pedido 481) O ANUNCIO DO ALTO (a frase do Enma, o filho de quem) SAI DA PAGINA EM QUE ELE NAO CABE. A APARENCIA de quem tem
	/// cabelo ocupa sozinha a janela de 720 pontos, e com tres linhas em cima os botoes de baixo saiam da tela. Na primeira etapa, que e onde se
	/// le, ele fica sempre: com a raca sorteada ela e o berco, e a altura daquela pagina conta com ele (ver `PaginaDeBerco`).
	/// </summary>
	private void MostrarAnuncio481()
	{
		_anuncio.Visible = _anuncio.Text.Length > 0;
		CaberOAnuncio481();
	}

	/// <summary>So esconde: quem mostra de novo e a troca de etapa. Assim a pagina que cresce nao o faz piscar.</summary>
	private void CaberOAnuncio481()
	{
		if (!_anuncio.Visible || PrimeiraEtapa || AnuncioNaoSaiDeTeste) return;
		if (_colunas481.GetCombinedMinimumSize().Y > GetViewport().GetVisibleRect().Size.Y) _anuncio.Visible = false;
	}

	/// <summary>
	/// DEFEITOS INJETADOS (`--telas481`): o anuncio fica em toda pagina; as cores da criacao cancelada passam pra seguinte; e a janela de cores da
	/// roupa mostra o corpo adulto de quem vai nascer jovem. Falsos em jogo, sempre.
	/// </summary>
	internal static bool AnuncioNaoSaiDeTeste, CoresFicamDeTeste, JovemSoNaPreviaDeTeste;

	/// <summary>
	/// (v0.3.0) NAO HA ETAPA ANTES DESTA pra este personagem? Era `_passo == 0` -- e com a raca sorteada a primeira etapa e o
	/// berco, e nao o mundo: o "Voltar" da primeira levaria a uma etapa que nao existe pra ele.
	/// </summary>
	private bool PrimeiraEtapa
	{
		get
		{
			for (int i = _passo - 1; i >= 0; i--)
				if (_etapas[i].Cabe()) return false;
			return true;
		}
	}

	private bool UltimaEtapa
	{
		get
		{
			for (int i = _passo + 1; i < _etapas.Count; i++)
				if (_etapas[i].Cabe()) return false;
			return true;
		}
	}

	private void Avancar()
	{
		string erro = ConferirEtapa();
		if (erro.Length > 0) { _erro.Text = erro; return; }

		if (UltimaEtapa) { Confirmar(); return; }

		do { _passo++; } while (_passo < _etapas.Count - 1 && !_etapas[_passo].Cabe());
		MostrarEtapa();
	}

	private void Retroceder()
	{
		if (PrimeiraEtapa) { Visible = false; Cancelado?.Invoke(); return; }

		do { _passo--; } while (_passo > 0 && !_etapas[_passo].Cabe());
		MostrarEtapa();
	}

	/// <summary>
	/// O QUE FALTA NESTA ETAPA -- vazio quer dizer "pode seguir".
	///
	/// A conferencia e por etapa, e nao so no fim, pelo motivo obvio: descobrir na ultima tela que
	/// o nome era curto demais e ter que voltar sete paginas e o jeito de fazer alguem desistir.
	/// </summary>
	private string ConferirEtapa() => _etapas[_passo].Titulo switch
	{
		"ESCOLHA SUA RAÇA" => _ficha.Race.Length == 0 ? "escolha uma raça" : "",
		"QUEM É VOCÊ?" => ConferirIdentidade(),
		_ => "",
	};

	private string ConferirIdentidade()
	{
		_ficha.Name = _nome.Text.Trim();
		_ficha.Age = (int)_idade.Value;
		_ficha.Backstory = _historia.Text;
		return _ficha.Validar();
	}

	/// <summary>
	/// A LISTA DAS PECAS VESTIDAS, uma linha por peca: nome, cor e "tirar".
	///
	/// ============================ A COR E POR PECA, E MORA NA PECA ============================
	/// Pedido do dono: "cada roupa q vc selecionar pode ter a cor alterada". A cor nao e um estado
	/// desta tela -- ela e um campo de `PecaDeRoupa`, dentro da `Appearance`. E por isso que ela
	/// sobrevive de graca ao save, a rede, a troca de zona e ao olhar dos outros: tudo isso ja
	/// carrega a aparencia inteira.
	///
	/// A LINHA E LIGADA POR CAMINHO, e nao por indice. A lista e reconstruida do zero a cada
	/// mexida, e o `Sanear` pode reordenar ou remover: um widget preso ao indice 0 acabaria
	/// pintando a peca errada.
	/// =========================================================================================
	/// </summary>
	private void RedesenharRoupa()
	{
		foreach (Node n in _listaRoupa.GetChildren()) n.QueueFree();
		foreach (PecaDeRoupa peca in _visual.Roupa.ToArray())
		{
			string alvo = peca.Caminho;
			var h = new HBoxContainer();
			string nome = NomeDeArquivo(alvo);
			h.AddChild(new Label
			{
				Text = "  " + nome, TooltipText = nome, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
				VerticalAlignment = VerticalAlignment.Center, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			});

			// (2026-12-20, o pedido 470) As amostras seguem as familias da folha, inclusive em areas separadas.
			int canais = PaletaRoupa470.Canais(alvo);
			for (int j = 0; j < canais; j++)
			{
				Rgb rgb = peca.Cor470(j) ?? peca.Cor ?? PaletaRoupa470.Padrao(alvo, j);
				h.AddChild(new ColorRect
				{
					Color = new Color(rgb.ToString()), TooltipText = rgb.ToString(), CustomMinimumSize = new Vector2(11, 16),
					SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
				});
			}
			var cores = new Button
			{
				Name = "CoresPeca470", Text = "Cores", CustomMinimumSize = new Vector2(72, 0),
				Disabled = canais == 0 && peca.Cor == null
			};
			cores.Pressed += () => AbrirCoresDaRoupa470(alvo);
			h.AddChild(cores);
			var x = new Button { Text = "tirar" };
			x.Pressed += () =>
			{
				_visual.Roupa.RemoveAll(p => p.Caminho == alvo);
				if (_botoesRoupa433.TryGetValue(alvo, out var botao)) botao.ButtonPressed = false;
				Repintar();
			};
			h.AddChild(x);
			_listaRoupa.AddChild(h);
		}
	}

	// =====================================================================
	// AS PAGINAS
	// =====================================================================
	private VBoxContainer NovaPagina()
	{
		var p = new VBoxContainer { Visible = false, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
		p.AddThemeConstantOverride("separation", 6);
		_pilha.AddChild(p);
		return p;
	}

	/// <summary>(2026-10-23) A grade dos cinco mundos -- o `Reabrir` volta a marcar o primeiro quando desfaz o mundo do bebe.</summary>
	private GridContainer _gradePlaneta = null!;

	/// <summary>
	/// OS CINCO MUNDOS, com o icone de cada um.
	///
	/// Os icones ja existiam e nao eram usados aqui: `Assets/Sprites/Misc/Planets.tres` e o mesmo
	/// atlas que desenha a galaxia no espaco (ver `CeuDoEspaco`), com um estado por planeta. A
	/// criacao mostrava os cinco como texto num `OptionButton` -- e o original mostra o disco de
	/// cada mundo desde sempre (`CreationUI.dm:339-343` monta os icones a partir dos proprios
	/// objetos de planeta).
	/// </summary>
	private Control PaginaDePlaneta()
	{
		VBoxContainer p = NovaPagina();
		var grade = _gradePlaneta = new GridContainer { Columns = 3 };
		grade.AddThemeConstantOverride("h_separation", 10);
		grade.AddThemeConstantOverride("v_separation", 10);
		p.AddChild(grade);

		for (int i = 0; i < CharacterDraft.Planetas.Length; i++)
		{
			string planeta = CharacterDraft.Planetas[i];
			Button b = CartaoGrande(IconeDePlaneta(planeta), NomeBonito(planeta), DescreverPlaneta(planeta));
			b.Pressed += () => { MarcarSelecionado(grade, b); EscolherPlaneta(planeta); };
			grade.AddChild(b);
			if (i == 0) b.ButtonPressed = true;
		}
		return p;
	}

	/// <summary>
	/// O QUE ESTE MUNDO OFERECE -- os povos que nascem nele.
	///
	/// A ETAPA DO PLANETA FALAVA DA RACA ERRADA. O rodape mostra a descricao da raça SELECIONADA, e
	/// na primeira tela ainda nao ha raça escolhida -- so a primeira da lista, que o jogador nem
	/// viu. Ele lia "Comeca forte. Linhagens possiveis: Legendary, Elite..." embaixo de uma tela que
	/// pergunta onde ele nasce, falando de um Saiyajin que ele nao escolheu.
	///
	/// O que a tela do planeta tem a dizer e QUEM nasce ali.
	/// </summary>
	private static string DescreverRacasDoPlaneta(string planeta)
	{
		string[] racas = CharacterDraft.RacasDoPlaneta(planeta);
		if (racas.Length == 0) return "";
		return $"Povos deste mundo: {string.Join(", ", racas.Select(NomeBonito))}.";
	}

	/// <summary>As racas do planeta escolhido, cada uma com o proprio corpo como retrato.</summary>
	private Control PaginaDeRaca()
	{
		VBoxContainer p = NovaPagina();
		_gradeRaca = new GridContainer { Columns = 4 };
		_gradeRaca.AddThemeConstantOverride("h_separation", 8);
		_gradeRaca.AddThemeConstantOverride("v_separation", 8);
		p.AddChild(Rolagem(_gradeRaca, 300));
		return p;
	}

	private Control PaginaDeLinhagem()
	{
		VBoxContainer p = NovaPagina();
		_caixaLinhagem = new VBoxContainer();
		_caixaLinhagem.AddThemeConstantOverride("separation", 6);
		p.AddChild(_caixaLinhagem);
		return p;
	}

	// =====================================================================
	// O BERCO
	// =====================================================================
	private VBoxContainer _caixaBerco = null!;

	/// <summary>
	/// ONDE ESTE CORPO VAI NASCER -- e a unica escolha desta tela que muda o MUNDO em vez do corpo.
	///
	/// ============================ O CLIENTE CALCULA ISTO SOZINHO ============================
	/// Nada aqui vem do servidor, e nao e economia de pacote: e a regra 0.2. O planeta natal e uma
	/// tabela pura (<see cref="Bercos.PlanetaNatal"/>) e as irmas de um pre-feito saem so do nome
	/// dele (`Sistemas.Ancorar` deriva tudo de `Hash64(nome)`), entao esta tela chega no MESMO
	/// resultado que o servidor sem trocar um byte -- inclusive antes de existir conexao, que e
	/// quando esta tela roda.
	///
	/// O QUE ELA NAO SABE E QUAL DAS IRMAS SAI, e isso e de proposito: a gravidade do berco vira
	/// `GravMastered` de graca no nascimento (`race.dm:130-131`), entao um cliente que escolhesse o
	/// mundo escolheria um atributo permanente. Ele mostra o SORTEIO inteiro e manda um BIT
	/// (<see cref="CharacterDraft.PertoDeCasa"/>); quem sorteia e o servidor.
	/// ====================================================================================
	/// </summary>
	private Control PaginaDeBerco()
	{
		VBoxContainer p = NovaPagina();
		_caixaBerco = new VBoxContainer();
		_caixaBerco.AddThemeConstantOverride("separation", 8);
		// (2026-12-23, o pedido 481) Era 320: com a frase do Enma e a da raca sorteada em cima, a pagina passava da janela.
		p.AddChild(Rolagem(_caixaBerco, 290));
		return p;
	}

	/// <summary>
	/// Refaz a pagina do berco pra raca escolhida. Chamada do <see cref="EscolherRaca"/> porque e
	/// a raca que decide TUDO aqui -- o natal, as irmas e se ha escolha.
	/// </summary>
	private void AtualizarBerco()
	{
		if (_caixaBerco == null) return;
		foreach (Node n in _caixaBerco.GetChildren()) n.QueueFree();

		// O PADRAO E CASA, e ele e reafirmado a cada troca de raca. Sem esta linha, marcar "vizinho"
		// como Saiyajin e depois voltar pra escolher Kai deixaria o pedido ligado numa raca que nem
		// mostra a opcao -- o servidor o ignoraria, mas o save carregaria uma escolha fantasma que o
		// renascimento leria pra sempre.
		_ficha.PertoDeCasa = false;

		string natal = Bercos.PlanetaNatal(_ficha.Race);
		List<Jandirus.Core.World.PlanetaNoEspaco> irmas = Bercos.IrmasDoNatal(natal);

		var titulo = new Label
		{
			Text = $"VOCÊ NASCE EM {NomeDeMundo(natal).ToUpperInvariant()}",
			AutowrapMode = TextServer.AutowrapMode.Word,
		};
		titulo.AddThemeColorOverride("font_color", Tema.Destaque);
		titulo.AddThemeFontSizeOverride("font_size", 16);
		_caixaBerco.AddChild(titulo);

		var lore = new Label { Text = LoreDoBerco(_ficha.Race), AutowrapMode = TextServer.AutowrapMode.Word };
		lore.AddThemeColorOverride("font_color", Tema.TextoFraco);
		lore.AddThemeFontSizeOverride("font_size", 13);
		_caixaBerco.AddChild(lore);

		// ============================ A RACA QUE NAO TEM VIZINHANCA ============================
		// Paraiso e Inferno existem como ZONA e nao como CORPO -- no DM sao `area/afterlifeareas` e
		// nao planetas --, entao nao ha orbita irma a oferecer. O `Bercos.Vizinho` devolveria o
		// proprio natal; esconder a opcao e dizer a mesma coisa antes, em vez de aceitar um pedido
		// e nao cumpri-lo.
		// ==================================================================================
		if (irmas.Count == 0)
		{
			var so = new Label
			{
				Text = $"Não há para onde ser mandado: {NomeDeMundo(natal)} não é um corpo no mapa do "
					 + "universo, é um plano. Daqui não se decola -- daqui se renasce.",
				AutowrapMode = TextServer.AutowrapMode.Word,
			};
			so.AddThemeFontSizeOverride("font_size", 13);
			_caixaBerco.AddChild(so);
			return;
		}

		string nomes = string.Join(", ", irmas.Select(i => i.Nome));
		var opcoes = new VBoxContainer();
		opcoes.AddThemeConstantOverride("separation", 6);
		_caixaBerco.AddChild(opcoes);

		Button casa = CartaoLargo($"Em casa — {NomeDeMundo(natal)}",
			"O mundo do seu povo, com o chão que alguém desenhou à mão.");
		casa.Pressed += () => { MarcarSelecionado(opcoes, casa); _ficha.PertoDeCasa = false; };
		opcoes.AddChild(casa);

		// A LISTA DAS CANDIDATAS E O QUE FAZ A OPCAO SIGNIFICAR ALGUMA COISA. "Um planeta aleatorio"
		// sem dizer quais e um botao que promete o desconhecido; com os nomes, o jogador sabe que sao
		// dois ou tres mundos concretos da estrela de casa -- e o numero MUDA por raca (Icer tem uma
		// irma so, medido), o que e informacao de jogo e nao enfeite.
		Button perto = CartaoLargo(
			$"Num mundo vizinho — {irmas.Count} possível{(irmas.Count > 1 ? "eis" : "")}: {nomes}",
			"Mesma estrela, outro chão: um mundo gerado, sem cidade e sem ninguém. Qual deles "
			+ "é sorteio do berço, e você só descobre ao abrir os olhos.");
		perto.Pressed += () => { MarcarSelecionado(opcoes, perto); _ficha.PertoDeCasa = true; };
		opcoes.AddChild(perto);

		casa.ButtonPressed = true;

		// ============================ O AVISO DO SANGUE SAIYAJIN ============================
		// As duas excecoes do dono dependem da CLASSE, e a classe e sorteada pelo servidor e nunca
		// mostrada (e por isso que existe a "dica de classe" no chat). Entao esta tela nao pode
		// prometer Vegeta a um Saiyajin -- ela mentiria pra 46% deles.
		//
		// O TEXTO DIZ AS DUAS REGRAS E NAO DIZ QUAL E A SUA. Isso e sabor e nao limitacao: o
		// classe-baixa despachado e o Lendario exilado sao as duas historias mais conhecidas da
		// raca, e le-las aqui faz o jogador ENTENDER o berco estranho em vez de achar que o jogo
		// quebrou. O que ele nao recebe e a confirmacao -- o berco vira mais uma pista, do mesmo
		// tamanho da dica de classe, e nao uma ficha aberta.
		// ================================================================================
		if (Bercos.PlanetaNatal(_ficha.Race) == "Vegeta" && _ficha.Race == "Saiyan")
		{
			var sangue = new Label
			{
				Text = "MAS NEM TODO SAIYAJIN NASCE EM VEGETA. O de classe baixa é despachado ainda "
					 + "bebê para um mundo fraco de se conquistar -- a Terra --, e o Lendário não é "
					 + "criado em lugar nenhum que se possa procurar: puseram o berço numa cápsula e "
					 + "a cápsula num rumo que ninguém anotou, porque tinham medo dele.\n"
					 + "Nada disso se escolhe aqui. O seu sangue decide, e você só saberá ao acordar.",
				AutowrapMode = TextServer.AutowrapMode.Word,
			};
			sangue.AddThemeColorOverride("font_color", Tema.Perigo);
			sangue.AddThemeFontSizeOverride("font_size", 12);
			_caixaBerco.AddChild(sangue);
		}
	}

	/// <summary>De onde cada povo vem, na voz do mundo. O planeta em si sai do <see cref="Bercos"/>.</summary>
	private static string LoreDoBerco(string raca) => raca switch
	{
		"Saiyan" or "Tsujin" or "Saibaman" =>
			"O mundo vermelho dos guerreiros, e o chão mais pesado onde alguém escolhe morar.",
		"Namekian" or "Gray" or "Kanassa" or "Yardrat" =>
			"O planeta verde, de três sóis e nenhuma noite.",
		"Frost Demon" => "O mundo gelado da estirpe que cobrou tributo do universo inteiro.",
		"Arlian" => "Arlia, o mundo dos insetos -- pequeno, duro e esquecido.",
		"Makyo" => "A Estrela Makyo, que só se aproxima da Terra a cada cinco mil anos.",
		"Kai" => "O Paraíso. Não se chega aqui de nave.",
		"Demon" => "O Inferno. Não se chega aqui de nave.",
		"Alien" =>
			"O seu povo não tem lar: os mundos que ele conhece são todos de passagem. Você começa "
			+ "no porto mais movimentado que existe.",
		"Android" or "BioAndroid" or "SpiritDoll" =>
			"Você não nasce: alguém te monta. Sem um criador, o mundo te deixa onde deixa todo mundo.",
		"Halfbreed" =>
			"Sangue misturado não tem mundo próprio. Nascido de gravidez, você herdaria o planeta de "
			+ "quem te gerou; nascido aqui, começa na Terra.",
		_ => "O lar do seu povo.",
	};

	/// <summary>O nome de um mundo como gente escreve: `Makyo_Star` vira "Makyo Star".</summary>
	private static string NomeDeMundo(string zona) => zona switch
	{
		"Earth" => "Terra",
		"Heaven" => "Paraíso",
		"Hell" => "Inferno",
		_ => zona.Replace('_', ' '),
	};

	private Control PaginaDeGenero()
	{
		VBoxContainer p = NovaPagina();
		var h = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
		h.AddThemeConstantOverride("separation", 16);
		p.AddChild(h);

		foreach ((string rotulo, string valor) in new[] { ("Masculino", "Male"), ("Feminino", "Female") })
		{
			string g = valor;
			Button b = CartaoGrande(null, rotulo, "");
			b.Pressed += () => { MarcarSelecionado(h, b); _generoEscolhido = g; AoTrocarGenero(); };
			h.AddChild(b);
			if (g == "Male") b.ButtonPressed = true;
		}
		return p;
	}

	private Control PaginaDeAparencia()
	{
		VBoxContainer p = NovaPagina();

		_corpo = new OptionButton { Name = "CorpoDaCriacao" };
		_corpo.ItemSelected += i =>
		{
			if (i < 0 || i >= _corpo.ItemCount) return;
			bool antes = PodeEvoluir430();
			_visual.Corpo = (int)i;
			_visual.Tom = _ficha.Race == "Majin" ? 0 : (int)i;
			// (2026-12-22, o pedido 481) O outro corpo mostra as cores dele. Majin e Kai guardam a escolha, como antes.
			if (_cat?.CorposDe(_ficha.Race).CorLivre != true) LimparCores481();
			MostrarCores481();
			Repintar();
			if (antes != PodeEvoluir430()) MostrarEtapa();
		};
		_linhaCorpo = Linha("Corpo", _corpo);
		p.AddChild(_linhaCorpo);

		// COR OPCIONAL. O padrao e NAO tingir: os sprites ja vem coloridos, com realce e
		// sombra desenhados. Quando o jogador liga a cor, ela e SOMADA por cima (o ICON_ADD
		// do jogo) -- multiplicar apagaria o desenho e o cabelo viraria uma silhueta.
		// (2026-12-22, o pedido 481) As familias de cor da folha nova, no lugar da linha unica. Cada uma parte da cor original.
		_blocoCores481 = new VBoxContainer();
		_blocoCores481.AddChild(Tema.Rotulo("Cores do corpo"));
		_cores481 = new GradeDeCores481();
		_cores481.Mudou += Previa;
		_blocoCores481.AddChild(_cores481);
		p.AddChild(_blocoCores481);

		// CABELO: grade de icones. Ver o penteado antes de escolher e o ponto todo -- um
		// dropdown com 59 nomes ("Kylin 2"?) nao diz nada.
		_blocoCabelo = new VBoxContainer();
		_gradeCabelo = Grade433(_blocoCabelo, cabelo: true);
		p.AddChild(_blocoCabelo);

		(_linhaCorCabelo, _tingirCabelo, _corCabelo) = LinhaDeCor("Colorir o cabelo", new Color("8a4b2a"),
			() => { _visual.CorCabelo = _tingirCabelo.ButtonPressed ? DeCor(_corCabelo.Color) : null; Previa(); });
		p.AddChild(_linhaCorCabelo);

		(_linhaCorOlho, _tingirOlho, _corOlho) = LinhaDeCor("Colorir os olhos", new Color("2857c8"),
			() => { _visual.CorOlho = _tingirOlho.ButtonPressed ? DeCor(_corOlho.Color) : null; Previa(); });
		p.AddChild(_linhaCorOlho);

		return p;
	}

	/// <summary>
	/// A APARENCIA DO FROST DEMON: um corpo por degrau da escada dele.
	///
	/// ============================ ELE NAO TEM "UM CORPO" ============================
	/// Todas as outras racas escolhem um sprite e pronto; a transformacao delas troca cabelo e
	/// aura. A do Frost Demon troca o CORPO INTEIRO -- e por isso o original pula o passo de corpo
	/// pra ele e abre o `formchoose` (`body_custom.dm:197-203`). O dono confirmou com todas as
	/// letras: "a aparencia do frost demon e onde ele escolhe as formas dele".
	///
	/// (2026-10-19) SAO TRES SLOTS PRO NORMAL E SETE PRO MUTANTE, como no DM (`form_pick_slots`, `body_custom.dm:197-203`).
	/// Esta linha dizia "tres, e nao sete: ninguem sabe AINDA se sera um, a classe e sorteada no servidor" -- e o Mutante
	/// escolhia os tres corpos do normal e ganhava as quatro supressoes no padrao (o dono: *"frost demon mutante deveria ter
	/// como escolher todas as transformaçoes na criaçao de personagem assim como era nesse projeto"*). No DM a classe do Frost
	/// Demon sai NA ESCOLHA DA RACA (`statfrost`) e a tela de formas ja abre sabendo; aqui o servidor sorteia a classe da vaga
	/// quando manda a lista de vagas (`SlotInfo.ClasseDoFrost`, guardada na conta) e o nascimento usa a mesma.
	///
	/// AS ABAS E A GRADE MORAM NUM COMPONENTE (<see cref="EscolhaDeFormasDoFrost"/>), porque o DM abre esta mesma tela de novo
	/// em jogo (o `Icer_Form_Settings`) -- e a `TelaDeFormasDoFrost` e essa segunda porta.
	/// ================================================================================
	/// </summary>
	private Control PaginaDeFormas()
	{
		VBoxContainer p = NovaPagina();
		_escolhaDeFormas = new EscolhaDeFormasDoFrost();
		_escolhaDeFormas.Mudou += Previa;
		_escolhaDeFormas.TrocouCorpo466 += slot => _visual.LimparFrost466(slot);
		_escolhaDeFormas.EditarCores466 += AbrirCoresFrost466;
		p.AddChild(_escolhaDeFormas);
		return p;
	}

	// (2026-12-20, o pedido 466) Na criacao, Aplicar grava no rascunho. O envio continua no fim do assistente.
	private TelaDeCoresFrost466? _coresFrost466;

	private void AbrirCoresFrost466()
	{
		if (!FormasDeFrost.EhFrost(_ficha.Race)) return;
		if (_coresFrost466 == null)
		{
			_coresFrost466 = new TelaDeCoresFrost466 { Name = "CoresNaCriacao466" };
			AddChild(_coresFrost466);
		}
		_coresFrost466.AbrirNaCriacao(_visual, Genero(), _escolhaDeFormas.SlotAberto, (cores, slot) =>
		{
			if (!_visual.FormasDeFrost.SequenceEqual(cores.FormasDeFrost)) return;
			_visual.CopiarCoresFrost466(cores);
			_escolhaDeFormas.AbrirAba466(slot);
		});
	}

	internal Appearance VisualFrost466DeTeste => _visual.Copiar();

	internal void AbrirFormas466DeTeste()
	{
		if (!FormasDeFrost.EhFrost(_ficha.Race)) return;
		Layer = 8;
		_passo = _etapas.FindIndex(e => e.Pagina == _escolhaDeFormas.GetParent());
		MostrarEtapa();
	}

	/// <summary>
	/// (2026-10-19) A LISTA DE CORPOS DO FROST DEMON, nos padroes da classe DESTA vaga, e a escolha aberta nela. Chamada na troca
	/// de raca (a ida e a volta do Frost Demon) e no `Reabrir` (a vaga nova pode ser de outra classe que a anterior).
	/// </summary>
	private void PrepararFormasDoFrost()
	{
		_visual.LimparFrost466();
		_visual.FormasDeFrost.Clear();
		foreach (int degrau in Jandirus.Core.Races.FormasDeFrost.DegrausDe(_classeDoFrost))
			_visual.FormasDeFrost.Add(Jandirus.Core.Races.FormasDeFrost.Padrao(_classeDoFrost, degrau));
		_escolhaDeFormas.Abrir(_classeDoFrost, _visual.FormasDeFrost, emJogo: false);
	}

	/// <summary>A escolha dos corpos da etapa de formas. Pra bancada (`--diagmutante`).</summary>
	internal EscolhaDeFormasDoFrost EscolhaDeFormasDeTeste => _escolhaDeFormas;

	/// <summary>
	/// DEFEITO INJETADO (bancada `--diagmutante`): a criacao ignora a classe da vaga e abre os tres corpos do Frost Demon normal pra
	/// todo mundo -- o jogo de antes. Lido pelo <see cref="Reabrir"/>. Falso em jogo, sempre.
	/// </summary>
	internal static bool ClasseDoFrostIgnoradaDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (bancada `--diagmutante`): a descricao do Frost Demon volta a dizer que o combate revela a classe -- o jogo de
	/// antes, que desmentia o aviso do Mutante na mesma tela. Lido pelo <see cref="Descrever"/>. Falso em jogo, sempre.
	/// </summary>
	internal static bool ClasseDoFrostNoCombateDeTeste;

	// (2026-12-20, o pedido 470) O seletor so entrega a peca editada quando o jogador confirma.
	private TelaDeCoresRoupa470? _coresRoupa470;

	private void AbrirCoresDaRoupa470(string caminho)
	{
		int slot = _visual.Roupa.FindIndex(p => p.Caminho == caminho);
		if (slot < 0) return;
		if (!IsInstanceValid(_coresRoupa470))
		{
			_coresRoupa470 = new TelaDeCoresRoupa470 { Name = "CoresNaCriacao470" };
			AddChild(_coresRoupa470);
		}
		_coresRoupa470!.AbrirNaCriacao(AparenciaDaPrevia470(), _ficha.Race, Genero(), slot, peca =>
		{
			int i = _visual.Roupa.FindIndex(p => p.Caminho == peca.Caminho);
			if (i < 0) return;
			_visual.Roupa[i] = peca;
			Repintar();
		});
	}

#if DEBUG
	internal void VestirNaCriacao470DeTeste(string caminho)
	{
		Layer = 8;
		_passo = _etapas.FindIndex(e => e.Pagina == _listaRoupa.GetParent());
		MostrarEtapa();
		_botoesRoupa433[caminho].ButtonPressed = true;
		_botoesRoupa433[caminho].EmitSignal(BaseButton.SignalName.Pressed);
	}
#endif

	private Control PaginaDeRoupa()
	{
		VBoxContainer p = NovaPagina();
		_gradeRoupa = Grade433(p, cabelo: false);
		_listaRoupa = new VBoxContainer();
		p.AddChild(_listaRoupa);
		return p;
	}

	/// <summary>
	/// O PORTE -- Medium, Small ou Large. E o passo "TIPO DE CORPO" do original, que nunca foi
	/// portado, e a unica escolha desta tela que muda numero.
	///
	/// O TEXTO DIZ O PRECO, e nao so o beneficio. Um "agil: mais rapido!" faria todo mundo escolher
	/// Small; o original avisa em maiuscula que a mudanca e permanente e lista as duas metades da
	/// troca, porque a escolha so e interessante se doer.
	/// </summary>
	private Control PaginaDePorte()
	{
		VBoxContainer p = NovaPagina();
		VBoxContainer caixa = _tamanhos482 = new VBoxContainer();
		caixa.AddThemeConstantOverride("separation", 8);
		p.AddChild(caixa);

		// (2026-12-23, o pedido 482) com o nome que a aba Stats e os avisos usam, e o que muda no desenho
		(string, string, string)[] opcoes =
		[
			("Medium", "Medium (padrão)", "Nenhum ajuste de atributos. O corpo que a sua raça te deu."),
			("Small", "Small (ágil)", "Um pouco menor. Acerta, esquiva, corre e recupera fôlego com mais facilidade. Em troca, "
									+ "corte severo em força e resistência física."),
			("Large", "Large (gigante)", "Um pouco maior. Resistência e força enormes. Em troca, mais lento, recupera devagar "
									   + "e é mais fácil de acertar."),
		];

		foreach ((string valor, string titulo, string texto) in opcoes)
		{
			string v = valor;
			Button b = CartaoLargo(titulo, texto);
			b.Pressed += () => { MarcarSelecionado(caixa, b); _ficha.Porte = v; Previa(); };
			caixa.AddChild(b);
			if (v == "Medium") b.ButtonPressed = true;
		}
		p.AddChild(_notaDoTamanho482 = new Label { AutowrapMode = TextServer.AutowrapMode.Word });
		return p;
	}

	/// <summary>
	/// NOME, IDADE E HISTORIA -- o formulario "QUEM E VOCE?" do original (CreationUI.dm:148-157).
	///
	/// A HISTORIA E TEXTO LIVRE de 10 a 500 caracteres, e nao um menu de origens com bonus. Ver
	/// `CharacterDraft.Backstory`: transformar isso em build mudaria o que a caixa significa.
	///
	/// A IDADE TEM TETO POR RACA, e o teto e o AUGE dela: um Saibaman para em 10, um Kai vai a
	/// 75 mil. Era um 1-200 igual pra todo mundo. Ver `Envelhecimento`.
	/// </summary>
	private Control PaginaDeIdentidade()
	{
		VBoxContainer p = NovaPagina();

		_nome = new LineEdit { PlaceholderText = "nome do personagem", MaxLength = 24, Text = NomeInicial };
		p.AddChild(Linha("Nome", _nome));

		_idade = new SpinBox { MinValue = 1, MaxValue = 200, Value = 18 };
		_idade.ValueChanged += _ => AcompanharAIdade481();
		p.AddChild(Linha("Idade", _idade));
		_notaDoJovem481 = new Label { AutowrapMode = TextServer.AutowrapMode.Word };
		p.AddChild(_notaDoJovem481);

		_notaDaIdade = new Label { AutowrapMode = TextServer.AutowrapMode.Word };
		_notaDaIdade.AddThemeColorOverride("font_color", Tema.TextoFraco);
		_notaDaIdade.AddThemeFontSizeOverride("font_size", 12);
		p.AddChild(_notaDaIdade);

		p.AddChild(Tema.Rotulo("História"));
		_historia = new TextEdit
		{
			PlaceholderText = "quem é você, de onde veio, o que quer",
			CustomMinimumSize = new Vector2(0, 150),
			WrapMode = TextEdit.LineWrappingMode.Boundary,
		};
		p.AddChild(_historia);

		_contaLetras = new Label { HorizontalAlignment = HorizontalAlignment.Right };
		_contaLetras.AddThemeColorOverride("font_color", Tema.TextoFraco);
		_contaLetras.AddThemeFontSizeOverride("font_size", 12);
		p.AddChild(_contaLetras);

		_historia.TextChanged += AtualizarContagem;
		AtualizarContagem();
		return p;
	}

	private void AtualizarContagem()
	{
		int n = _historia.Text.Trim().Length;
		_contaLetras.Text = n < CharacterDraft.BackstoryMin
			? $"{n} de {CharacterDraft.BackstoryMin} caracteres no mínimo"
			: $"{n} / {CharacterDraft.BackstoryMax}";
		_contaLetras.AddThemeColorOverride("font_color",
			n > CharacterDraft.BackstoryMax ? Tema.Perigo : Tema.TextoFraco);
	}

	// =====================================================================
	// PECAS DAS PAGINAS
	// =====================================================================
	/// <summary>Um cartao alto: icone grande em cima, nome embaixo, descricao no tooltip.</summary>
	private static Button CartaoGrande(Texture2D? icone, string titulo, string dica)
	{
		var b = new Button
		{
			CustomMinimumSize = new Vector2(132, 116),
			Text = titulo,
			TooltipText = dica,
			ToggleMode = true,
			IconAlignment = HorizontalAlignment.Center,
			VerticalIconAlignment = VerticalAlignment.Top,
			ExpandIcon = true,
		};
		if (icone != null) b.Icon = icone;
		return b;
	}

	/// <summary>Um cartao largo de uma linha de titulo e um paragrafo -- o porte usa tres deles.</summary>
	private static Button CartaoLargo(string titulo, string texto)
	{
		var b = new Button
		{
			Text = $"{titulo}\n{texto}",
			ToggleMode = true,
			AutowrapMode = TextServer.AutowrapMode.Word,
			CustomMinimumSize = new Vector2(0, 74),
			Alignment = HorizontalAlignment.Left,
		};
		b.AddThemeFontSizeOverride("font_size", 13);
		return b;
	}

	/// <summary>
	/// O DISCO DO PLANETA, tirado do mesmo atlas que desenha a galaxia. Os nomes dos estados sao
	/// minusculos com underscore (ver `CeuDoEspaco`), e nao os nomes bonitos.
	/// </summary>
	private static Texture2D? IconeDePlaneta(string planeta)
	{
		var f = FolhasPresas.Carregar("res://Assets/Sprites/Misc/Planets.tres");
		if (f == null) return null;
		string estado = planeta.ToLowerInvariant();
		return f.HasAnimation(estado) && f.GetFrameCount(estado) > 0 ? f.GetFrameTexture(estado, 0) : null;
	}

	private static string DescreverPlaneta(string p) => p switch
	{
		"Earth" => "O lar dos Humanos.",
		"Namek" => "O planeta verde dos Namekuseijins.",
		"Vegeta" => "O mundo-berço dos Saiyajins.",
		"Heaven" => "O plano celestial.",
		"Hell" => "O submundo.",
		_ => "",
	};

	// =====================================================================
	// GRADES DE ICONE
	// =====================================================================
	/// <summary>Uma area rolavel com altura fixa -- 59 cabelos nao cabem numa tela.</summary>
	internal static ScrollContainer Rolagem(Control dentro, int altura)
	{
		var sc = new ScrollContainer
		{
			CustomMinimumSize = new Vector2(0, altura),
			HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
		};
		dentro.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
		sc.AddChild(dentro);
		return sc;
	}

	/// <summary>
	/// O primeiro quadro de um SpriteFrames, virado textura -- e o icone do botao.
	/// Barato: o AtlasTexture aponta pro mesmo PNG ja carregado, nao copia pixel nenhum.
	///
	/// A FOLHA VEM DA PORTA (`FolhasPresas`), e aqui isso e o conserto inteiro: esta funcao fica com UM quadro e
	/// larga a folha. Solta, a folha morria na coleta seguinte e o quadro sobrevivia so pelo botao -- e, quando a
	/// tela saia, so pelo involucro C#. Era o estado de 225 das 227 miniaturas desta tela na entrada no mundo,
	/// bem na hora em que os habitantes sao vestidos com as mesmas folhas.
	/// </summary>
	internal static Texture2D? Miniatura(string caminho)
	{
		if (Geracoes480.Retrato(caminho) is { } novo) return novo;   // (2026-12-22, o pedido 481) um quadro solto, sem a folha
		var f = FolhasPresas.Carregar(caminho);
		if (f == null) return null;

		// A ordem importa: a pose PARADA de frente e o melhor retrato. Mas nem toda peca tem
		// uma -- depois que a caminhada virou um estado separado (`walk_*`), varias so tem
		// essa. Procurar so por `default_south` deixava a grade quase toda sem icone.
		foreach (string anim in new[] { "default_south", "walk_south", "default_east", "walk_east" })
			if (f.HasAnimation(anim) && f.GetFrameCount(anim) > 0)
				return f.GetFrameTexture(anim, 0);

		// ultimo recurso: o primeiro quadro de qualquer animacao que exista
		foreach (StringName anim in f.GetAnimationNames())
			if (f.GetFrameCount(anim) > 0)
				return f.GetFrameTexture(anim, 0);

		return null;
	}

	internal static Button BotaoIcone(Texture2D? icone, string dica)
	{
		var b = new Button
		{
			CustomMinimumSize = new Vector2(48, 48),
			TooltipText = dica,
			IconAlignment = HorizontalAlignment.Center,
			ExpandIcon = true,
			ToggleMode = true,
		};
		if (icone != null) b.Icon = icone;
		else b.Text = dica.Length > 4 ? dica[..4] : dica;
		return b;
	}

	// (2026-12-18, o pedido 433) Cada grupo usa a chave do catalogo. Reordenar as folhas nao muda a categoria.
	// Uma peca nova sem grupo continua visivel na lista completa e na busca pelo nome.
	private static int Grupo433(string nome) => nome switch
	{
		"Future Gohan" or "Teen Gohan" or "GT Trunks" or "GT Vegeta" or "Stylish" or "Trump" or "Kidd" or "Muse" or "Chie" or "Hope" or
			"Headband" => 1,   // Curtos
		"Cell Gohan" or "Yamcha" or "Messy" or "Wavy" or "Bangless" or "Shaggy" or "Afro" or "S17" or "Bushy" => 2,   // Medios
		"Raditz" or "Long" or "Female Long" or "Female Long 2" or "Alucard" or "Raim" or "Raphtalia" or "Kylin" or "Mezu" or "Broly" => 3,   // Longos
		"Goku" or "Vegeta" or "Kid Gohan" or "Mohawk" or "Spike" or "Lan" or "Cloud" or "Also Cloud" or "Roxas" or "Spiked2" or "Toushiro" or
			"Zelos" or "Inferno" or "Caulifla" or "Kale" or "Vegito" or "Super" or "Hitsugaya" or "Bedhead" => 4,   // Espetados
		"Lyndis" or "Ponytail" or "Ronin" or "Blue" or "Female Ponytail" or "Side-tail" or "Anime" or "Ren" or "FemBroly" => 5,   // Presos
		// (2026-12-21, o pedido 480) Os cortes de Generations entram nas categorias do pente.
		"Shop" or "Short" or "Yamcha GT" or "Female Short" => 1,
		"Android 18" or "Bulma Afro" or "Mrs. Brief" or "Trunks" => 2,
		"Bulma Long" or "Izuna" or "Maximillia" or "Yamcha Wild" => 3,
		"Cumber" or "Gogeta" or "Goten" or "Gotenks" or "Granola" or "Shallot" or "Zancrus" or "Vegeta Jr" or "Strange" => 4,
		"Kefla" or "Pig Tail" or "Trunks Ponytail" => 5,
		"Bald" => 6,   // Sem cabelo
		"Android17 Suit" or "Black Goku Suit Fixed" or "Blue suit" or "Clothes Daimaou" or "Clothes Elder Kaio" or "Clothes Guardian" or
			"Clothes Tuxedo" or "Clothes, Kimono" or "ClothesAssassin" or "ClothesAssassinHoodless" or "ClothesFullYardrat" or
			"ClothesGiFemale" or "ClothesKimono" or "ClothesNaraku" or "ClothesSaiyanSuit" or "ClothesTsurusennin" or "ClothesTuxedo" or
			"ClothesWolfHermit" or "Clothes CelesRobe" or "Clothes CloudSOLDIER" or "Clothes GiCustom" or "Clothes GohanGi" or
			"Clothes GokuDBSSuit" or "Clothes GokuJacketandPants" or "Clothes Hit" or "Clothes Jotaro" or "Clothes KaioSuit" or "Clothes Ronin" or
			"Clothes RoshiSuit" or "Clothes SaiyanSuit" or "Clothes TankTopandPants" or "Clothes TurtleSuit" or "Crane Hermit suit" or
			"DragonAkatsukiOutfit" or "El Hermano Suit" or "Gray suit" or "Jiraya Chill Clothe black + blue" or "Jumpsuit" or
			"Pride Trooper Suit" or "Red cool Custom Suit(edited)" or "spacesuit" or "Suraya Gi Two Piece" or "Tien Clothes" or "TuffleTux" or
			"Yellow suit" => 1,   // Conjuntos
		"Blue Armor" or "BobaFett" or "Clothes FusionPads" or "DarkJango" or "GinsDynastyArmorRed" or "PhoenixFull" or "PhoenixFullMakyo" or
			"PhoenixFullMoonlight" or "PhoenixFullNegative" or "PhoenixFullNegativeMakyo" or "PhoenixPauldrons" or "PhoenixPauldronsMakyo" or
			"PhoenixTorso" or "PhoenixTorsoMakyo" or "Red Armor" or "TurlesArmor" or "Uncoloured Armour Plating" or "Armadura Bardock 3" => 2,   // Armaduras
		"Clothes Kung Fu Shirt" or "ClothesFemaleShirt" or "ClothesKaioShirt" or "ClothesNamekJacket" or "ClothesNeroJacket" or
			"Clothes Bustier" or "Clothes GiTop" or "Clothes Heros Tunic" or "Clothes Jacket" or "Clothes LongSleeveShirt" or
			"Clothes ShortSleeveShirt" or "Clothes TankTop" or "Clothes TimePatrolCoat" or "Jacket2" or "Metamoran Vest" or "Nier Torso" or
			"SSj4 Body" or "Tunic" => 3,   // Tronco
		"BrolyWaistrobe" or "ClothesFemaleShorts" or "ClothesUnderwear" or "Clothes GiBottom" or "Clothes Pants" or "Clothes WaistRobe" or
			"Clothes WarriorPants" or "Leather pants white strips" => 4,   // Pernas
		"ClothesCape2" or "ClothesDaimaouCape" or "Clothes Cape" or "Clothes Cape2" or "Clothes Hooded Cloak 2" or "Clothes HoodedCloak" or
			"Clothes HoodlessCloak" or "Clothes KingVegetaCape" or "FlowingCape" or "ItemPiccoloCape" or "Side Cape" => 5,   // Capas
		"Chained Arms" or "Clothes Arm Pads" or "Clothes Armbands" or "Clothes, Demon Arm" or "Clothes, Saiyan Gloves" or
			"ClothesSaiyanGloves" or "Clothes ArmBands" or "Clothes Gloves" or "Clothes Wristband" or "Mega Buster" or "PredatorWristBracerR" or
			"VVGauntletBlack" or "Wristbands" => 6,   // Maos
		"Clothes, Saiyan Shoes" or "ClothesSaiyanShoes" or "Clothes Boots" or "Clothes Shoes" or "Zangya Boots" => 7,   // Pes
		"Clothes Helmet" or "Clothes, Neko" or "Clothes, Ninja Mask" or "ClothesGoggles" or "ClothesHorns" or "ClothesNeko" or
			"ClothesNinjaMask" or "ClothesNinjaMask2" or "ClothesPimpHat" or "Clothes Bandana" or "Clothes Headband" or "Clothes Headband2" or
			"Clothes Heros Hat" or "Clothes Hood" or "Clothes JotaroCap" or "Clothes pantsuhat" or "Clothes SaiyanMask" or "Clothes Shades" or
			"Clothes ShadesCool" or "Clothes Turban" or "Clothes WhiteandRedMask" or "Clothing WhiteandRedMask" or "EyePatchL" or "EyePatchR" or
			"Halo" or "Hat" or "ItemSunGlassess" or "Kitsune" or "Mandalorianhelmet" or "Marisa Hat" or "Mask" or "PredatorMask" or "ReibiFace" or
			"stonemask" or "TechHelm(1)" or "Bandana Bardock" => 8,   // Cabeca
		"Abdominal Machinegun" or "Angel Wings" or "Clothes Backpack" or "ClothesBook" or "Clothes Belt" or "Clothes BeltBuckle" or
			"Clothes Book" or "Clothes NamekianScarf" or "Clothes Sash" or "Clothes Scarf" or "NekoCollar" or "Sword Trunks" or "ToSWingsBlack" or
			"Turtle Shell" or "Turtle Shell 2" => 9,   // Acessorios
		_ => 0,
	};

	private static string Chave433(string texto) =>
		new string(texto.Normalize(System.Text.NormalizationForm.FormD).Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

	private Action? _limparFiltros433;
	private readonly Dictionary<string, Button> _botoesRoupa433 = new();

	private GridContainer Grade433(VBoxContainer pagina, bool cabelo)
	{
		string tipo = cabelo ? "Cabelo" : "Roupa";
		string[] categorias = cabelo
			? ["Todos os estilos", "Curtos", "Médios", "Longos", "Espetados", "Presos", "Sem cabelo"]
			: ["Todas as peças", "Conjuntos", "Armaduras", "Tronco", "Pernas", "Capas", "Mãos", "Pés", "Cabeça", "Acessórios"];
		var barra = new HBoxContainer();
		barra.AddThemeConstantOverride("separation", 8);
		var busca = new LineEdit
		{
			Name = "Busca" + tipo + "433", PlaceholderText = cabelo ? "Buscar cabelo" : "Buscar roupa",
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MaxLength = 64, ClearButtonEnabled = true,
		};
		var grupo = new OptionButton { Name = "Grupo" + tipo + "433", CustomMinimumSize = new Vector2(164, 0) };
		foreach (string nome in categorias) grupo.AddItem(nome);
		grupo.Select(0);
		var total = new Label
		{
			Name = "Total" + tipo + "433", HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
			CustomMinimumSize = new Vector2(64, 0), AutoTranslateMode = Node.AutoTranslateModeEnum.Disabled,
		};
		total.AddThemeFontSizeOverride("font_size", 12);
		total.AddThemeColorOverride("font_color", Tema.TextoFraco);
		barra.AddChild(busca);
		barra.AddChild(grupo);
		barra.AddChild(total);
		pagina.AddChild(barra);

		var grade = new GridContainer { Name = cabelo ? "Cabelos433" : "Roupas433", Columns = cabelo ? 5 : 4 };
		grade.AddThemeConstantOverride("h_separation", 5);
		grade.AddThemeConstantOverride("v_separation", 5);
		const int altura = AlturaDaGrade433;
		var rolagem = Rolagem(grade, altura);
		if (cabelo) _rolagemCabelo481 = rolagem;
		rolagem.FollowFocus = true;
		rolagem.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
		pagina.AddChild(rolagem);
		var vazio = new Label
		{
			Name = "Vazio" + tipo + "433", Text = cabelo ? "Nenhum cabelo encontrado." : "Nenhuma roupa encontrada.",
			HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
			CustomMinimumSize = new Vector2(0, altura), SizeFlagsVertical = Control.SizeFlags.ExpandFill, Visible = false,
		};
		vazio.AddThemeColorOverride("font_color", Tema.TextoFraco);
		pagina.AddChild(vazio);

		// Filtrar so esconde botoes. O penteado, as pecas vestidas e os seletores de cor ficam intactos.
		void Filtrar()
		{
			string termo = Chave433(busca.Text);
			int vistos = 0;
			foreach (Button b in grade.GetChildren().OfType<Button>())
			{
				string nome = b.TooltipText;
				int indice = Grupo433(nome);
				string categoria = indice > 0 ? categorias[indice] : "";
				b.Visible = (grupo.Selected == 0 || grupo.Selected == indice)
					&& (termo.Length == 0 || Chave433(nome + categoria).Contains(termo)
						|| Chave433((cabelo ? nome : Idioma.T(nome)) + Idioma.T(categoria)).Contains(termo));
				if (b.Visible) vistos++;
			}
			total.Text = $"{vistos} / {grade.GetChildCount()}";
			vazio.Visible = vistos == 0;
			rolagem.Visible = vistos > 0;
			rolagem.ScrollVertical = 0;
		}
		busca.TextChanged += _ => Filtrar();
		grupo.ItemSelected += _ => Filtrar();
		_limparFiltros433 += () => { busca.Text = ""; grupo.Select(0); Filtrar(); };
		return grade;
	}

	// So o icone da criacao perde a margem transparente. O recorte aponta para o mesmo atlas,
	// sem alterar o quadro original do personagem e sem esticar a largura ou a altura da peca.
	private static Button Opcao433(Texture2D? icone, string nome, bool cabelo)
	{
		// (2026-12-22, o pedido 481) O icone da arte nova ja e o quadro solto, e perde a margem do mesmo jeito.
		if (icone != null)
		{
			(Texture2D atlas, Rect2 quadro) = icone is AtlasTexture { Atlas: { } a } folha ? (a, folha.Region) : (icone, new Rect2(Vector2.Zero, icone.GetSize()));
			using var pixels = icone.GetImage();
			if (pixels != null)
			{
				Rect2I tinta = pixels.GetUsedRect();
				if (tinta.Size.X > 0 && tinta.Size.Y > 0 && quadro.Size == (Vector2)pixels.GetSize())
					icone = new AtlasTexture
					{
						Atlas = atlas, Region = new Rect2(quadro.Position + (Vector2)tinta.Position, (Vector2)tinta.Size), FilterClip = true,
					};
			}
		}
		Button b = BotaoIcone(icone, nome);
		b.CustomMinimumSize = new Vector2(cabelo ? 80 : 96, 72);
		b.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
		b.TextureFilter = CanvasItem.TextureFilterEnum.Nearest;
		if (cabelo && nome == "Bald")
		{
			b.Text = "Sem cabelo";
			b.AddThemeFontSizeOverride("font_size", 10);
		}
		return b;
	}

	/// <summary>Monta as duas grades UMA VEZ. Trocar de raca so muda quais ficam visiveis.</summary>
	private void MontarGrades()
	{
		if (_cat == null) return;

		foreach ((string nome, string? sprite) in _cat.Cabelos)
		{
			Button b = Opcao433(sprite == null ? null : Miniatura(sprite), nome, cabelo: true);
			// (2026-12-06, o pedido 303) O NOME DO PENTEADO E NOME PROPRIO do catalogo ("Roxas", "Cloud", "Inferno") e nao se traduz: com o
			// jogo em ingles a dica do penteado "Inferno" saia "Hell"
			if (nome != "Bald") b.AutoTranslateMode = Node.AutoTranslateModeEnum.Disabled;
			b.ButtonPressed = nome == _visual.Cabelo;
			string estilo = nome;
			b.Pressed += () =>
			{
				_visual.Cabelo = estilo;
				MarcarSelecionado(_gradeCabelo, b);
				Repintar();
			};
			_gradeCabelo.AddChild(b);
		}

		foreach (string peca in _cat.Roupas)
		{
			Button b = Opcao433(Miniatura(peca), NomeDeArquivo(peca), cabelo: false);
			_botoesRoupa433[peca] = b;
			string alvo = peca;
			b.Pressed += () =>
			{
				if (_visual.Roupa.RemoveAll(p => p.Caminho == alvo) > 0) { b.ButtonPressed = false; Repintar(); return; }
				if (_visual.Roupa.Count >= Appearance.MaxRoupa)
				{
					b.ButtonPressed = false;
					_erro.Text = $"o guarda-roupa leva no maximo {Appearance.MaxRoupa} pecas";
					return;
				}
				_visual.Roupa.Add(new PecaDeRoupa(alvo));
				b.ButtonPressed = true;
				_erro.Text = "";
				Repintar();
			};
			_gradeRoupa.AddChild(b);
		}
		_limparFiltros433?.Invoke();
	}

	/// <summary>Grade de escolha unica: so um botao fica apertado.</summary>
	internal static void MarcarSelecionado(Node grade, Button escolhido)
	{
		foreach (Node n in grade.GetChildren())
			if (n is Button b) b.ButtonPressed = ReferenceEquals(b, escolhido);
	}

	/// <summary>
	/// Uma linha de "colorir isto?": a caixa liga a cor, o seletor escolhe qual. Desligada
	/// (o padrao) o sprite fica com a cor que o artista desenhou.
	/// </summary>
	private static (HBoxContainer, CheckBox, ColorPickerButton) LinhaDeCor(string rotulo, Color inicial, Action aoMudar)
	{
		var h = new HBoxContainer();
		var caixa = new CheckBox { Text = rotulo, CustomMinimumSize = new Vector2(190, 0) };
		var cor = new ColorPickerButton
		{
			Color = inicial,
			CustomMinimumSize = new Vector2(0, 26),
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			Disabled = true,
			EditAlpha = false,
		};
		caixa.Toggled += on => { cor.Disabled = !on; aoMudar(); };
		cor.ColorChanged += _ => aoMudar();
		h.AddChild(caixa);
		h.AddChild(cor);
		return (h, caixa, cor);
	}

	private static HBoxContainer Linha(string rotulo, Control campo)
	{
		var h = new HBoxContainer();
		Label r = Tema.Rotulo(rotulo);
		r.CustomMinimumSize = new Vector2(130, 0);
		r.VerticalAlignment = VerticalAlignment.Center;
		h.AddChild(r);
		campo.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
		h.AddChild(campo);
		return h;
	}

	private static string NomeDeArquivo(string res) =>
		res.Substring(res.LastIndexOf('/') + 1).Replace(".tres", "").Replace('_', ' ');

	/// <summary>
	/// Planeta ou raca -> o nome que o jogador le. OS PLANETAS moram aqui (so esta tela os traduz); AS
	/// RACAS saem do Core (`NomeDaRaca.Bonito`): a tabela delas era daqui, privada, e a tela de slots --
	/// que nao a enxergava -- mostrava "Icer" (dono, 2026-09-15). Uma tabela so, lida por todas as telas.
	/// </summary>
	private static string NomeBonito(string s) => s switch
	{
		"Earth" => "Terra", "Vegeta" => "Vegeta", "Namek" => "Namek",
		"Heaven" => "Outro Mundo", "Hell" => "Inferno",
		_ => Jandirus.Core.Races.NomeDaRaca.Bonito(s),
	};

	private static Rgb DeCor(Color c) => new((byte)(c.R * 255), (byte)(c.G * 255), (byte)(c.B * 255));

	// =====================================================================
	// REACAO AS ESCOLHAS
	// =====================================================================
	/// <summary>Trocar de mundo troca QUEM pode te gerar: a grade de racas e refeita.</summary>
	private void EscolherPlaneta(string planeta)
	{
		_ficha.Planet = planeta;

		foreach (Node n in _gradeRaca.GetChildren()) n.QueueFree();
		string[] racas = CharacterDraft.RacasDoPlaneta(planeta);

		for (int i = 0; i < racas.Length; i++)
		{
			string raca = racas[i];
			Button b = CartaoGrande(IconeDeRaca(raca), NomeBonito(raca), Descrever(raca));
			b.Pressed += () => { MarcarSelecionado(_gradeRaca, b); EscolherRaca(raca); };
			_gradeRaca.AddChild(b);
			if (i == 0) b.ButtonPressed = true;
		}

		EscolherRaca(racas.Length > 0 ? racas[0] : "");
	}

	private void EscolherRaca(string raca)
	{
		_ficha.Race = raca;
		// LINHAGEM: so nas tres racas em que o jogador escolhe de verdade. A pagina inteira e
		// pulada quando nao ha o que escolher (ver `Etapa.Cabe`), entao aqui so se monta a lista.
		MontarLinhagens(CharacterDraft.EscolhasDeClasse(raca));

		// AS RACAS SEM GENERO CRAVAM MASCULINO -- a etapa some, e o valor tem que ir junto.
		if (!_ficha.TemGenero) _generoEscolhido = "Male";

		// O BERCO E FUNCAO DA RACA, entao ele se refaz junto com ela -- inclusive pra ZERAR o pedido
		// de vizinho quando a raca nova nao tem vizinhanca. Ver `AtualizarBerco`.
		AtualizarBerco();

		// A FAIXA DE IDADE E DA RACA. Trocar de raca reaperta o teto, e um valor que ficou acima
		// dele desce sozinho: deixar 200 numa raca que vive 15 anos so adiaria o erro pro fim.
		int teto = Envelhecimento.IdadeMaximaNaCriacao(raca);
		_idade.MaxValue = teto;
		if (_idade.Value > teto) _idade.Value = teto;
		double vida = Envelhecimento.TempoDeVida(raca);
		_notaDaIdade.Text = Envelhecimento.NaoEnvelhece(raca)
			? "esta raça não envelhece: o corpo nunca declina."
			: $"o auge desta raça é aos {teto} anos, e ela vive cerca de {vida:0}. "
			  + "Antes do auge o corpo ainda está crescendo, e depois dele começa a declinar.";

		// O FROST DEMON NAO PASSA PELA APARENCIA COMUM: os corpos dele sao as formas.
		//
		// A LISTA E REFEITA AQUI, e nao uma vez na montagem da pagina. Sair do Frost Demon pra
		// outra raca LIMPA a lista (senao um Humano viajaria carregando tres corpos de Icer), e
		// voltar pra ele encontraria a grade vazia -- ela le `FormasDeFrost[slot]` pra saber o que
		// marcar. Preencher na troca de raca cobre a ida e a volta.
		if (Jandirus.Core.Races.FormasDeFrost.EhFrost(raca)) PrepararFormasDoFrost();
		else
		{
			_visual.FormasDeFrost.Clear();
			_visual.LimparFrost466();
		}

		AoTrocarGenero();
		DizerAIdadeDaRaca482(raca);
		AcompanharAIdade481();
		_descricao.Text = Descrever(raca);
	}

	private static string DescreverLinhagem(string l) => l switch
	{
		"Saiyan" => "O sangue comum de Vegeta.",
		"Primal Saiyan" => "O caminho do Oozaru -- e o único que chega ao Super Saiyajin 4.",
		"Warrior clan" => "Os melhores lutadores de Namek.",
		"Demon clan" => "Conjuradores agressivos, na linhagem do Rei Piccolo.",
		"Dragon clan" => "Curandeiros e criadores, com regeneração incomparável.",
		"New Generation" => "Nascido depois da guerra, sem as cicatrizes dela.",
		"Future Lineage" => "Veio de um tempo que ainda não aconteceu.",
		"Prodigial" => "Nasceu pronto -- e isso assusta os mais velhos.",
		_ => "",
	};

	/// <summary>
	/// O RETRATO DE CADA RACA -- o corpo dela, e nao um icone abstrato. E o que o original faz
	/// (`CreationUI.dm:328-338` monta o card com o proprio `icon` do `/obj/race`).
	///
	/// Pergunta ao catalogo o corpo masculino da raca; quem nao tem entrada propria cai no corpo
	/// padrao, que e exatamente o que o jogo desenharia mesmo. O Frost Demon e a excecao util: ele
	/// nao tem corpo no catalogo, e o retrato dele e a primeira forma.
	/// </summary>
	private Texture2D? IconeDeRaca(string raca)
	{
		// O RETRATO TEM TABELA PROPRIA, e nao sai do catalogo de corpos. O catalogo so conhece as
		// racas que TEM passo de escolha de corpo, e seis das sete de Vegeta nao tem -- por isso
		// Saiyan, Tsujin, Saibamen, Heran, Meta e Alien apareciam como o mesmo humano palido. Ver
		// `IconesDeRaca`.
		if (IconesDeRaca.De(raca) is { } proprio) return Miniatura(proprio);

		string? corpo = _cat?.CorposDe(raca).Para("Male").FirstOrDefault();
		return corpo == null ? null : Miniatura(corpo);
	}

	/// <summary>Trocar de raca ou de sexo troca a lista de corpos -- e o que a tela oferece.</summary>
	private void AoTrocarGenero()
	{
		string genero = Genero();
		BodyOptions b = _cat?.CorposDe(_ficha.Race) ?? new BodyOptions();

		// quando a raca tem TONS (pele clara/morena/negra, verdes do Namekuseijin) o rotulo e
		// o tom; senao e o proprio corpo, que ai e escolha de silhueta
		// (2026-12-21, o pedido 480) O terceiro indice masculino e reservado aos saves antigos. A lista do catalogo permanece inteira.
		List<string> rotulos = _ficha.Race == "Majin"
			? [.. b.Para(genero).Take(2).Select((_, i) => $"Majin {i + 1}")]
			: b.Tons.Count > 0
			? b.Tons
			: [.. b.Para(genero).Select(NomeDeArquivo)];

		_corpo.Clear();
		foreach (string r in rotulos) _corpo.AddItem(r);
		if (_corpo.ItemCount > 0) _corpo.Selected = 0;
		_visual.Corpo = 0;
		_visual.Tom = 0;
		_linhaCorpo.Visible = _corpo.ItemCount > 1;

		LimparCores481();
		MostrarCores481();

		// cabelo: seis racas nao tem, e o Saiyajin nao colore (o sprite dele JA e preto,
		// com realce -- tingir de preto apagaria o desenho)
		bool temCabelo = VisualCatalog.TemCabelo(_ficha.Race);
		_blocoCabelo.Visible = temCabelo;
		_linhaCorCabelo.Visible = temCabelo && !VisualCatalog.CabeloNatural(_ficha.Race);
		if (!temCabelo) _visual.Cabelo = "Bald";
		foreach (Button botao in _gradeCabelo.GetChildren().OfType<Button>())
			botao.ButtonPressed = botao.TooltipText == _visual.Cabelo;
		if (VisualCatalog.CabeloNatural(_ficha.Race))
		{
			_tingirCabelo.ButtonPressed = false;
			_visual.CorCabelo = null;
		}

		// (2026-10-19) olhos: a raca cuja folha ja traz os olhos desenhados (o Saibaman) nao veste a camada de olhos -- nao ha o que colorir
		bool olhosNaFolha = VisualCatalog.OlhosNaFolhaDaRaca(_ficha.Race);
		_linhaCorOlho.Visible = !olhosNaFolha;
		if (olhosNaFolha)
		{
			_tingirOlho.ButtonPressed = false;
			_visual.CorOlho = null;
		}

		Repintar();
	}

	private string Genero() => !_ficha.TemGenero ? "Male" : _generoEscolhido;

	private void LimparCores481()
	{
		_visual.CorPele = null;
		_visual.LimparCores481();
	}

	// (2026-12-22, o pedido 481) O corpo aberto diz as familias. O Frost, o Bio e o Janemba tem a tela deles.
	private void MostrarCores481()
	{
		int familias = _cores481.Mostrar(_visual, _cat == null ? null : PaletaCorpo481.Da(_cat.FolhaDeRepouso481(_visual, _ficha.Race, Genero())));
		_blocoCores481.Visible = familias > 0;
		// (2026-12-23, o pedido 481) Com tres familias ou mais a pagina passava da janela de 720 pontos: as linhas a mais saem da grade de cabelos.
		int linhas = Math.Max(0, (familias + 1) / 2 - 1);
		_rolagemCabelo481.CustomMinimumSize = new Vector2(0, Math.Max(AlturaDaGrade433 / 2, AlturaDaGrade433 - 54 * linhas));
	}

	private const int AlturaDaGrade433 = 154;
	private ScrollContainer _rolagemCabelo481 = null!;
	private Control _colunas481 = null!;

	internal Rect2 Painel481DeTeste => _colunas481.GetGlobalRect();
	internal (GradeDeCores481 Grade, bool Visivel, CharacterVisual Boneco) Cores481DeTeste => (_cores481, _blocoCores481.Visible, _boneco);

	/// <summary>A PREVIA AO VIVO: remonta as camadas do boneco com a ficha atual.</summary>
	private void Repintar()
	{
		RedesenharRoupa();
		Previa();
	}

	/// <summary>
	/// So o BONECO, sem remontar a lista de pecas.
	///
	/// Existe pro seletor de cor: `Repintar` reconstroi a lista inteira, e reconstruir a linha
	/// embaixo do seletor que o jogador esta arrastando fecharia o seletor a cada pixel.
	/// </summary>
	private void Previa()
	{
		if (_cat == null) return;
		_idadesDaPrevia480.Visible = TemCorpoJovem481();
		DizerOCorpoDaIdade482();
		// (2026-12-23, o pedido 482) o tamanho escolhido, so no boneco: as janelas de cor mostram as pecas de perto, no tamanho do meio
		Appearance mostrar = AparenciaDaPrevia470().Copiar();
		mostrar.Tamanho = Tamanhos.Da(_ficha.Porte);
		_boneco.Vestir(_cat, mostrar, _ficha.Race, Genero());
		_boneco.SetMotion(_facingAtual, _andando430);
	}

	// (2026-12-20, o pedido 470) O provador parte do mesmo corpo que esta visivel na criacao.
	private Appearance AparenciaDaPrevia470()
	{

		// ============================ O FROST DEMON MOSTRA A FORMA QUE ESTA SENDO EDITADA ============================
		// `VisualCatalog.CorpoSprite` devolve SEMPRE a forma base -- e certo pro jogo (e nela que o
		// personagem anda), e errado pra esta tela: quem abre a aba "2ª Evolução" e clica num corpo
		// via o boneco continuar na base, como se o clique nao tivesse funcionado.
		//
		// A COPIA E LOCAL, e nao um estado novo: troca-se a base pelo slot aberto SO pra desenhar, e
		// a escolha de verdade continua em `_visual`. Mexer no `_visual` faria a previa reordenar a
		// lista que vai pro servidor.
		Appearance mostrar = _visual;
		int slotAberto = _escolhaDeFormas.SlotAberto;
		if (Jandirus.Core.Races.FormasDeFrost.EhFrost(_ficha.Race)
			&& slotAberto > 0 && slotAberto < _visual.FormasDeFrost.Count)
		{
			mostrar = TelaDeCoresFrost466.ParaPrevia(_visual, slotAberto);
		}

		// (2026-12-18, o pedido 430) Somente a copia da previa evolui. O personagem sempre nasce com o corpo escolhido.
		if (_previaDaEvolucao430 && PodeEvoluir430())
		{
			mostrar = _visual.Copiar();
			mostrar.Corpo = EvolucaoDemonio.PrimeiroCorpo;
			mostrar.Tom = 0;
		}
		// (2026-12-23, o pedido 481) A idade entra aqui, e nao so no boneco: a janela de cores da roupa parte desta mesma ficha.
		// (o pedido 482) O corpo sem a folha de jovem nao tem os botoes, e segue a caixa da idade: a crianca dele tambem e pequena.
		if ((TemCorpoJovem481() ? _previaJovem480 : _menorDeIdade481 && !_vendoOTamanho482) && !JovemSoNaPreviaDeTeste)
		{
			mostrar = mostrar.Copiar();
			mostrar.Jovem480 = true;
		}
		return mostrar;
	}

	/// <summary>O que da pra dizer sem entregar a classe (que e sorteio cego).</summary>
	private string Descrever(string raca)
	{
		RaceProto? p = _racas?.Get(raca);
		if (p == null) return "";

		double bp = p.MiscStat("Starting BP");
		// (2026-10-18) O "None" DO DM E A FALTA DE LINHAGEM, NAO UM NOME: o `spread` do Saibaman, do Makyo, do Kanassa, do Shapeshifter e da
		// Spirit Doll e `"None" = 100` (o do Bio-Androide, `"None" = 80`), e a tela escrevia "Linhagens possíveis: None." -- a foto da criacao do
		// Saibaman (robo `--diagcorposderaca`). Ele sai da lista, e quem fica sem nenhuma nao ouve que "a sua e revelada".
		string[] linhagens = [.. p.ClassSpread.Select(c => c.Classe).Where(c => NoneNaListaDeTeste || c != "None")];
		string classes = linhagens.Length > 0
			? $"Linhagens possíveis: {string.Join(", ", linhagens)}{(linhagens.Length < p.ClassSpread.Count ? " (ou nenhuma)" : "")}."
			: "Sem variação de linhagem.";
		// (2026-10-17) O FILHO COM A LINHAGEM DADA -- uma so, a de quem o gerou (o cla do ovo de Namekuseijin, os dois Saiyajins da mesma
		// linhagem) -- nao escolhe: a tela nem mostra a etapa.
		// (2026-10-19) A CLASSE DO FROST DEMON JA ESTA SORTEADA quando a criacao abre (`SlotInfo.ClasseDoFrost`, guardada na conta), e a etapa
		// das formas a diz em vermelho pro Mutante: a frase do combate desmentia o aviso da mesma tela. O filho nao tem vaga, e fica com ela.
		string escolhe = _filho is { Linhagens.Length: 1 } filho && filho.Linhagens[0] != "None" ? $" A sua vem de quem te gerou: {filho.Linhagens[0]}."
			: CharacterDraft.EscolhasDeClasse(raca).Length > 0
			? " Você escolhe a sua."
			: _filho == null && Jandirus.Core.Races.FormasDeFrost.EhFrost(raca) && !ClasseDoFrostNoCombateDeTeste
			? " A sua já está sorteada: se for Mutante, a etapa das formas avisa."
			: linhagens.Length > 0
			? " A sua é revelada quando o combate mostrar do que você é feito."
			: "";

		// SEM O NUMERO. Eu tinha decidido manter ("e ficha de RACA, nao BP de ninguem"), mas o
		// dono pediu TODA referencia de BP escondida, e ele tem razao pelo lado que importa: o
		// jogador nao distingue "poder inicial da especie" de "meu poder" -- ve um numero de
		// poder de luta na tela e aprende que numero de poder e coisa que se le.
		//
		// A FAIXA continua servindo pra comparar raca com raca, que era o unico uso legitimo.
		string inicio = bp >= 400 ? "Começa MUITO forte."
					   : bp >= 100 ? "Começa forte."
					   : bp >= 30 ? "Começa mediano."
					   : "Começa fraco.";
		return $"{inicio} {classes}{escolhe}{(CharacterDraft.EscolheTamanho(raca) ? "" : " O corpo é sempre Small.")}";
	}

	private void Confirmar()
	{
		_ficha.Name = _nome.Text.Trim();
		_ficha.Age = (int)_idade.Value;
		_ficha.Gender = Genero();
		_ficha.Backstory = _historia.Text.Trim();

		// A LINHAGEM SO VALE NAS RACAS QUE ESCOLHEM. Ela e escrita quando a raca muda, mas trocar
		// de raca DEPOIS de ter passado pela etapa deixaria a escolha antiga colada -- e o servidor
		// recusa linhagem em raca que nao escolhe ("essa raca nao escolhe linhagem").
		if (CharacterDraft.EscolhasDeClasse(_ficha.Race).Length == 0) _ficha.ChosenClass = "";

		string erro = _ficha.Validar();
		if (erro.Length > 0) { _erro.Text = erro; return; }

		// sanear ANTES de mandar: o servidor vai rodar a mesma conferencia, e e melhor o
		// jogador ver o ajuste aqui do que descobrir depois que a roupa nao veio
		if (!PodeEvoluir430()) _visual.CorJanemba = _visual.CorJanemba2 = null;
		if (_ficha.Race == "Majin")
		{
			_visual.Jovem480 = false;
			_visual.Corpo = _corpo.Selected == 1 ? 1 : 0;
		}
		_cat?.Sanear(_visual, _ficha.Race, _ficha.Gender);

		Visible = false;
		// (2026-10-23) A FICHA FOI PRO SERVIDOR: a recusa que vier agora reabre ESTA tela (`ReabrirComOMotivo`).
		_esperandoOServidor = true;
		Pronto?.Invoke(_ficha, _visual);
	}

	/// <summary>
	/// (2026-10-23) O "Entrar no mundo" ja mandou a ficha e a tela espera a resposta do servidor: o mundo (e a tela some de vez) ou a
	/// recusa (e ela volta). Falso de novo quando volta, e a cada criacao nova (`Reabrir`).
	/// </summary>
	private bool _esperandoOServidor;

	/// <summary>
	/// ============================ A RECUSA DO SERVIDOR REABRE A CRIACAO (2026-10-23) ============================
	/// O relato: *"alguns jogadores caem em uma tela cinza na criacao"*. O `Confirmar` esconde esta tela no clique e a cobertura sobe;
	/// quando o servidor RECUSAVA a ficha (nome de alguem em jogo -- os moradores do mundo inclusos --, a raca fora do mundo, a ficha
	/// invalida, o erro do proprio servidor), a cobertura caia e o motivo ia pro rotulo do LOGIN, escondido desde a lista de vagas. Sobrava
	/// o fundo chapado e o selo da versao: a tela cinza, sem saida e sem dizer por que.
	///
	/// O dono escolheu *"So mostrar o motivo"*: a tela volta com o RASCUNHO INTACTO (nada daqui e refeito -- o nome, a historia, a roupa e
	/// as escolhas do jogador estao como ele deixou, pra trocar o que foi recusado e tentar de novo) e com o motivo no rotulo vermelho que a
	/// tela ja tinha, logo acima do "Entrar no mundo" -- o mesmo das recusas da propria tela. Volta na ULTIMA etapa, "QUEM E VOCE?", que e
	/// a do nome: a recusa mais comum e o nome, e o resto do rascunho continua a um "Voltar" de distancia. Quem joga em ingles le o motivo
	/// em ingles: o rotulo passa pela traducao do Godot, como todo texto de tela (`Idioma`), e as recusas estao no dicionario.
	///
	/// Devolve se reabriu: so a tela que mandou a ficha (`_esperandoOServidor`) volta -- a recusa do login, de antes da criacao, continua
	/// onde estava.
	/// ==========================================================================================================
	/// </summary>
	public bool ReabrirComOMotivo(string motivo)
	{
		if (!_esperandoOServidor) return false;
		_esperandoOServidor = false;
		_passo = _etapas.Count - 1;
		while (_passo > 0 && !_etapas[_passo].Cabe()) _passo--;
		MostrarEtapa();
		_erro.Text = motivo;
		Visible = true;
		return true;
	}

	/// <summary>
	/// Volta a aparecer. A TELA NAO E DESTRUIDA ao sair -- e o que tira a travadinha de abrir.
	///
	/// Montar esta tela custa alguns milissegundos: dois catalogos em JSON, uns quarenta
	/// Controls e o boneco da previa, que puxa os SpriteFrames de corpo, cabelo e roupa do
	/// disco. Feito no clique, isso e um engasgo bem no quadro em que o jogador esta olhando.
	/// A tela e montada ANTES, escondida, enquanto ele le a lista de slots -- e abrir vira
	/// trocar um booleano.
	/// </summary>
	/// <param name="anuncio">(v0.3.0) A frase que vai em cima -- a do Enma, na volta da reencarnacao. Vazio = nenhuma.</param>
	/// <param name="racaSorteada">(v0.3.0) A raca sorteada da vaga (modo de racas aleatorias). Vazia = o jogador escolhe.</param>
	/// <param name="linhagemSorteada">(v0.3.0) A sub-raca sorteada junto (Primal Saiyan, o cla do Namekuseijin), ou vazia.</param>
	/// <param name="classeDoFrost">(2026-10-19) A classe de Frost Demon que o servidor sorteou pra esta vaga (`SlotInfo.ClasseDoFrost`):
	/// a etapa de formas abre com sete corpos pro Mutante e tres pro normal. Vazia = normal.</param>
	public void Reabrir(string anuncio = "", string racaSorteada = "", string linhagemSorteada = "", string classeDoFrost = "")
	{
		// (2026-10-19) A CLASSE DO FROST DEMON DA VAGA ENTRA ANTES DA RACA SORTEADA (que pode ser o proprio Icer), e a lista de corpos
		// se refaz se a raca que ficou da criacao anterior ja e o Frost Demon -- a vaga nova pode ser de outra classe.
		_coresFrost466?.Fechar();
		_coresRoupa470?.Fechar();
		_visual.LimparFrost466();
		_classeDoFrost = classeDoFrost == Jandirus.Core.Races.FormasDeFrost.ClasseMutante && !ClasseDoFrostIgnoradaDeTeste
			? Jandirus.Core.Races.FormasDeFrost.ClasseMutante : Jandirus.Core.Races.FormasDeFrost.ClasseNormal;
		if (Jandirus.Core.Races.FormasDeFrost.EhFrost(_ficha.Race)) PrepararFormasDoFrost();

		// (2026-10-17) A CRIACAO COMUM NAO E A DO FILHO: a tela nao e destruida, e sem isto o bebe de uma criacao desistida -- e a
		// idade travada em zero -- ficavam colados na proxima. Ver `ReabrirComoFilho`.
		bool vinhaDoFilho = _filho != null;
		_filho = null;
		_esperandoOServidor = false;   // (2026-10-23) criacao nova: a recusa de uma ficha de antes nao a reabre
		_ficha.FilhoDe = 0;
		// (2026-12-23, o pedido 482) o tamanho tambem volta ao do meio: o segundo personagem nascia com o do primeiro
		_ficha.Porte = "Medium";
		MarcarSelecionado(_tamanhos482, _tamanhos482.GetChild<Button>(0));
		// (2026-10-24) A IDADE DO BEBE E LIDA ANTES DE O MINIMO SUBIR: o `MinValue = 1` grampeia o zero do filho em 1 na hora, e o "< 1"
		// de depois nunca mais o via -- a criacao comum depois da do filho abria com 1 ano, e nao com os 18 de sempre (o dono: "Consertar").
		bool idadeDoBebe = _idade.Value < 1 && !IdadeDoBebeFicaDeTeste;
		_idade.MinValue = 1;
		_idade.Editable = true;
		if (idadeDoBebe) _idade.Value = 18;

		// ZERA O GUARDA-ROUPA. Esta tela nao e destruida (e o que tira a travadinha de abrir) e a
		// `Appearance` dela e um campo unico: sem isto, criar um segundo personagem comecava com a
		// roupa, as cores e os botoes marcados do primeiro.
		_visual.Roupa.Clear();
		// (2026-12-18, o pedido 430) Outra vaga comeca com as cores originais. ReabrirComOMotivo preserva o rascunho.
		RestaurarCores430();
		// (2026-12-23, o pedido 481) e as familias do corpo tambem: so trocar de raca ou de corpo as limpava, e a calca pintada na criacao
		// cancelada nascia na vaga seguinte
		if (!CoresFicamDeTeste)
		{
			LimparCores481();
			MostrarCores481();
			Previa();
		}
		_limparFiltros433?.Invoke();
		foreach (Node n in _gradeRoupa.GetChildren()) if (n is Button b) b.ButtonPressed = false;
		RedesenharRoupa();

		// (v0.3.0) A RACA SORTEADA ENTRA ANTES DE TUDO: as etapas que sobram (genero, corpo, cabelo, as formas do Frost Demon)
		// dependem dela, e o mundo de origem vai junto pra ficha nao dizer "Terra" de um Namekuseijin.
		_racaSorteada = racaSorteada;
		_linhagemSorteada = linhagemSorteada;
		if (_racaSorteada.Length > 0)
		{
			EscolherPlaneta(SorteioDeRaca.PlanetaDaRaca(_racaSorteada));
			EscolherRaca(_racaSorteada);
			_ficha.ChosenClass = _linhagemSorteada;
		}
		// (2026-10-23) O MUNDO E A RACA DO BEBE NAO FICAM pra criacao comum. A do filho escreve a raca dos pais na ficha por fora das
		// grades (`ReabrirComoFilho`), e o meio-Saiyajin nem esta em grade nenhuma: "Nascer como filho(a)", desistir e "Criar outro
		// personagem" deixava `Race = "Halfbreed"` com o mundo Terra, as etapas mostrando o Humano marcado -- e o servidor recusava a
		// ficha ("raca nao pertence a esse planeta") toda vez, sem o jogador ter como ver o porque. A criacao comum volta ao mundo de
		// fabrica, o primeiro, como a tela recem-montada (o `_Ready`).
		else if (vinhaDoFilho && !MundoDoFilhoFicaDeTeste)
		{
			if (_gradePlaneta.GetChildCount() > 0 && _gradePlaneta.GetChild(0) is Button primeiro) MarcarSelecionado(_gradePlaneta, primeiro);
			EscolherPlaneta(CharacterDraft.Planetas[0]);
		}

		// VOLTA PRA PRIMEIRA ETAPA. A tela nao e destruida entre um personagem e outro, entao sem
		// isto o segundo comecaria na pagina em que o primeiro terminou -- "QUEM E VOCE?" com tudo
		// ja preenchido, e as escolhas de mundo e raca do anterior valendo em silencio. (v0.3.0) A primeira QUE EXISTE pra
		// este personagem: com a raca sorteada, o berco.
		_passo = 0;
		while (_passo < _etapas.Count - 1 && !_etapas[_passo].Cabe()) _passo++;
		MostrarEtapa();

		_erro.Text = "";
		string sorteio = _racaSorteada.Length > 0
			? $"Neste servidor a raça é sorteada: você nasceu {NomeBonito(_racaSorteada)}"
			  + (_linhagemSorteada.Length > 0 ? $" ({_linhagemSorteada})" : "") + "."
			: "";
		string texto = anuncio.Length > 0 && sorteio.Length > 0 ? anuncio + "\n" + sorteio : anuncio + sorteio;
		_anuncio.Text = texto;
		MostrarAnuncio481();
		Visible = true;
	}

	/// <summary>
	/// (2026-10-17) A CRIACAO DO FILHO -- o "Nascer como filho(a)" da pergunta do bebe (`CharacterSelect.PerguntarSeNasceDoBebe`). O
	/// dono: *"assim nascendo com 0 anos, ele claro escolhe o cabelo etc"*. A raca e a dos pais e nao se escolhe; a linhagem so
	/// aparece quando o bebe oferece mais de uma (o meio-Saiyajin escolhe uma das tres; o filho de Saiyajins de linhagens diferentes,
	/// uma das duas); a idade e ZERO, travada; o berco nao se escolhe. Genero, corpo, cabelo, roupa, porte, nome e historia sao dele.
	/// O servidor confere tudo de novo (`GameServer.BebeParaNascer`).
	/// </summary>
	public void ReabrirComoFilho(OfertaDeBebe bebe, string anuncio = "")
	{
		Reabrir(anuncio);
		_filho = bebe;
		// O BEBE ENTRA NA FICHA JA AQUI, e nao no `Confirmar`: o "Entrar no mundo" confere a etapa antes (`ConferirIdentidade`), e a
		// idade 0 so vale pro filho (`CharacterDraft.Validar`) -- escrito so no fim, filho nenhum nascia pela tela.
		_ficha.FilhoDe = bebe.Id;
		string planeta = SorteioDeRaca.PlanetaDaRaca(bebe.Raca);
		EscolherPlaneta(planeta.Length > 0 ? planeta : "Earth");   // o meio-Saiyajin nao esta em lista de planeta nenhum
		EscolherRaca(bebe.Raca);
		MontarLinhagens(bebe.Linhagens);
		_ficha.PertoDeCasa = false;
		_idade.MinValue = 0;
		_idade.Value = 0;
		_idade.Editable = false;
		_notaDaIdade.Text = "o bebê nasce com 0 anos.";

		_passo = 0;
		while (_passo < _etapas.Count - 1 && !_etapas[_passo].Cabe()) _passo++;
		MostrarEtapa();

		string linhagem = bebe.Linhagens.Length == 1 ? $" ({bebe.Linhagens[0]})" : "";
		string texto = bebe.DeOvo
			? $"Você vai nascer do ovo de {bebe.Mae}: {NomeBonito(bebe.Raca)}{linhagem}, com 0 anos."
			: $"Você vai nascer como filho(a) de {bebe.Pai} e {bebe.Mae}: {NomeBonito(bebe.Raca)}{linhagem}, com 0 anos.";
		_anuncio.Text = anuncio.Length > 0 ? anuncio + "\n" + texto : texto;
		MostrarAnuncio481();
	}

	/// <summary>
	/// OS CARTOES DE LINHAGEM, com o primeiro marcado: as da raca na criacao comum, e (2026-10-17) as do bebe na do filho
	/// (<see cref="ReabrirComoFilho"/>).
	/// </summary>
	private void MontarLinhagens(string[] opcoes)
	{
		foreach (Node n in _caixaLinhagem.GetChildren()) n.QueueFree();
		_ficha.ChosenClass = opcoes.Length > 0 ? opcoes[0] : "";

		for (int i = 0; i < opcoes.Length; i++)
		{
			string o = opcoes[i];
			Button b = CartaoLargo(o, DescreverLinhagem(o));
			b.Pressed += () => { MarcarSelecionado(_caixaLinhagem, b); _ficha.ChosenClass = o; };
			_caixaLinhagem.AddChild(b);
			if (i == 0) b.ButtonPressed = true;
		}
	}

	/// <summary>(2026-10-17) A idade e a ficha do filho na tela. Pra o robo `--diagfilho`.</summary>
	internal (int Idade, bool IdadeTravada, int FilhoDe, string Linhagem) FilhoDeTeste => ((int)_idade.Value, !_idade.Editable, _ficha.FilhoDe, _ficha.ChosenClass);

	/// <summary>(2026-10-17) A recusa que a tela mostra agora (vazio = nenhuma). Pro rodape do robo `--diagfilho`.</summary>
	internal string ErroDeTeste => _erro.Text;

	/// <summary>(2026-10-23, robo `--diagtelacinza`) O rotulo vermelho das recusas: o texto DESENHADO (`Atr`), a cor e o lugar.</summary>
	internal Label RotuloDoErroDeTeste => _erro;

	/// <summary>(2026-10-23, robo `--diagtelacinza`) O rascunho que o jogador deixou: o nome, a historia e quantas pecas de roupa.</summary>
	internal (string Nome, string Historia, int Pecas) RascunhoDeTeste => (_nome.Text, _historia.Text, _visual.Roupa.Count);

	/// <summary>
	/// (2026-10-23, robo `--diagtelacinza`) O mundo e a raca da ficha contra o que a tela mostra: o cartao de mundo marcado, se a raca e
	/// uma das do mundo, e o cartao de raca marcado.
	/// </summary>
	internal (string Mundo, string MundoMarcado, string Raca, bool RacaDoMundo, string RacaMarcada) MundoDaFichaDeTeste =>
		(_ficha.Planet,
		 _gradePlaneta.GetChildren().OfType<Button>().FirstOrDefault(b => b.ButtonPressed)?.Text ?? "",
		 _ficha.Race,
		 Array.IndexOf(CharacterDraft.RacasDoPlaneta(_ficha.Planet), _ficha.Race) >= 0,
		 _gradeRaca.GetChildren().OfType<Button>().FirstOrDefault(b => b.ButtonPressed && !b.IsQueuedForDeletion())?.Text ?? "");

	/// <summary>
	/// DEFEITO INJETADO (robo `--diagtelacinza`): o `Reabrir` deixa o mundo e a raca da criacao do filho na criacao comum -- o jogo de
	/// antes (o meio-Saiyajin no mundo Terra, recusado sempre). Lido pelo <see cref="Reabrir"/>. Falso em jogo, sempre.
	/// </summary>
	internal static bool MundoDoFilhoFicaDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (robo `--diagtelacinza`): o `Reabrir` volta a perguntar a idade do bebe DEPOIS de subir o minimo -- o jogo de
	/// antes, a criacao comum depois da do filho com 1 ano. Lido pelo <see cref="Reabrir"/>. Falso em jogo, sempre.
	/// </summary>
	internal static bool IdadeDoBebeFicaDeTeste;

	/// <summary>(2026-10-24, robo `--diagtelacinza --emingles`) O rodape da raca, como o Godot o desenha (`Atr`).</summary>
	internal Label RotuloDaDescricaoDeTeste => _descricao;

	/// <summary>(v0.3.0) O titulo da etapa na tela, a trilha e a raca/linhagem da ficha. Pra bancada `--diagv030` (RA).</summary>
	internal string TituloDaEtapaDeTeste => _tituloEtapa.Text;

	/// <summary>(robo `--diagcorposderaca`) O texto da raca na etapa aberta -- o `Descrever`.</summary>
	internal string DescricaoDeTeste => _descricao.Text;

	/// <summary>(2026-10-19, robo `--diagcorposderaca`) A linha "Colorir os olhos" esta na etapa da aparencia? E a previa veste os olhos de gente?</summary>
	internal bool ColorirOsOlhosDeTeste => _linhaCorOlho.Visible;
	internal bool OlhosNaPreviaDeTeste => _boneco.OlhosVisiveisDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (robo `--diagcorposderaca`): o "None" do DM volta pra lista de linhagens -- "Linhagens possíveis: None.", o jogo de
	/// antes. Lido pelo `Descrever`. Falso em jogo, sempre.
	/// </summary>
	internal static bool NoneNaListaDeTeste;
	internal string TrilhaDeTeste => _trilha.Text;
	internal (string Raca, string Linhagem) FichaDeTeste => (_ficha.Race, _ficha.ChosenClass);

#if DEBUG
	// (2026-12-23, o pedido 481) O robo das telas escolhe pelos controles do jogador e para na etapa pedida.
	internal bool Montar481DeTeste(string raca, string genero, int corpo, string cabelo, int idade, string etapa, string[] roupas)
	{
		Layer = 8;
		_visual.Roupa.Clear();
		EscolherRaca(raca);
		_generoEscolhido = genero;
		AoTrocarGenero();
		if (corpo < _corpo.ItemCount)
		{
			_corpo.Select(corpo);
			_corpo.EmitSignal(OptionButton.SignalName.ItemSelected, (long)corpo);
		}
		if (_gradeCabelo.GetChildren().OfType<Button>().FirstOrDefault(b => b.TooltipText == cabelo) is { } corte && VisualCatalog.TemCabelo(raca))
			corte.EmitSignal(BaseButton.SignalName.Pressed);
		_idade.Value = idade;
		foreach (string r in roupas) _visual.Roupa.Add(new PecaDeRoupa(r));
		int p = _etapas.FindIndex(e => e.Titulo == etapa);
		bool cabe = p >= 0 && _etapas[p].Cabe();
		if (cabe) _passo = p;
		MostrarEtapa();
		Repintar();
		return cabe;
	}

	internal Appearance Rascunho481DeTeste => _visual;

	/// <summary>(2026-12-23, o pedido 482) Clica no cartao deste tamanho.</summary>
	internal bool EscolherTamanho482DeTeste(string porte)
	{
		if (Array.IndexOf(CharacterDraft.Portes, porte) is not (>= 0 and int i) || i >= _tamanhos482.GetChildCount()) return false;
		_tamanhos482.GetChild<Button>(i).EmitSignal(BaseButton.SignalName.Pressed);
		return _ficha.Porte == porte;
	}
	internal (string Porte, int Cartao) Tamanho482DeTeste =>
		(_ficha.Porte, _tamanhos482.GetChildren().OfType<Button>().ToList().FindIndex(b => b.ButtonPressed));
	internal string NotaDoTamanho482DeTeste => _notaDoTamanho482.Text;
	internal string NotaDaIdade482DeTeste => _notaDoJovem481.Visible ? _notaDoJovem481.Text : "";

	/// <summary>As etapas que este personagem tem, na ordem.</summary>
	internal string[] Etapas481DeTeste => [.. _etapas.Where(e => e.Cabe()).Select(e => e.Titulo)];
	/// <summary>A altura da rolagem do berco: com a antiga, 320, a pagina com o anuncio passa da janela.</summary>
	internal float AlturaDoBerco481DeTeste { set => ((Control)_caixaBerco.GetParent()).CustomMinimumSize = new Vector2(0, value); }
	internal string[] Racas481DeTeste => [.. CharacterDraft.Planetas.SelectMany(CharacterDraft.RacasDoPlaneta).Distinct()];

	/// <summary>Abre a janela de cores da primeira peca vestida e devolve o corpo que ela mostra.</summary>
	internal string CorpoNasCoresDaRoupa481DeTeste()
	{
		AbrirCoresDaRoupa470(_visual.Roupa[0].Caminho);
		string folha = _coresRoupa470!.PreviaDeTeste.FolhaDoCorpo?.GetMeta("g480", "").AsString() ?? "";
		_coresRoupa470.Fechar();
		return folha;
	}

	/// <summary>Os botoes de uma das grades, cada um com o caminho da arte que o icone dele mostra.</summary>
	internal List<(string Caminho, Button Botao)> GradeDeIcones481DeTeste(bool cabelo) => cabelo
		? [.. _gradeCabelo.GetChildren().OfType<Button>().Zip(_cat!.Cabelos, (b, c) => (c.Sprite ?? "", b))]
		: [.. _botoesRoupa433.Select(p => (p.Key, p.Value))];

	// (2026-12-21, o pedido 480) Passar pela previa jovem antes de escolher Majin. A tela de teste nao tem ligacao com a rede.
	internal static bool ConferirMajins480DeTeste(Node palco)
	{
		var tela = new CreationScreen { Visible = false };
		palco.AddChild(tela);
		try
		{
			if (tela._cat is not { } cat) return false;
			tela.EscolherRaca("Human");
			var jovem = tela._idadesDaPrevia480.GetChild<Button>(1);
			jovem.ButtonPressed = true;
			jovem.EmitSignal(BaseButton.SignalName.Pressed);
			if (!tela._boneco.Jovem480) return false;
			// (2026-12-22, o pedido 481) A caixa de idade manda no corpo ao cruzar os 18 anos, nos dois sentidos.
			tela._idade.Value = 17;
			if (!tela._boneco.Jovem480 || !jovem.ButtonPressed) return false;
			tela._idade.Value = 18;
			if (tela._boneco.Jovem480 || jovem.ButtonPressed) return false;
			tela.EscolherRaca("BioAndroid");
			if (tela._idadesDaPrevia480.Visible) return false;
			tela.EscolherRaca("Human");
			tela.EscolherRaca("Majin");
			if (tela._idadesDaPrevia480.Visible || !tela._idade.Editable) return false;
			foreach (string genero in new[] { "Male", "Female" })
			{
				tela._generoEscolhido = genero;
				tela.AoTrocarGenero();
				if (tela._corpo.ItemCount != 2 || !tela._linhaCorpo.Visible) return false;
				for (int i = 0; i < 2; i++)
				{
					tela._corpo.Select(i);
					tela._corpo.EmitSignal(OptionButton.SignalName.ItemSelected, (long)i);
					string id = "A" + ((genero == "Male" ? 131 : 133) + i);
					if (tela._visual.Corpo != i || tela._boneco.Jovem480 || tela._boneco.FolhaDoCorpo?.GetMeta("g480", "").AsString() != id) return false;
				}
				tela._corpo.EmitSignal(OptionButton.SignalName.ItemSelected, 2L);
				if (tela._visual.Corpo != 1) return false;
			}

			bool ok = false;
			tela.Pronto += (f, ap) => ok = f.Race == "Majin" && f.Gender == "Female" && f.Age == 17 && ap.Corpo == 1 && !ap.Jovem480;
			tela._nome.Text = "Teste Majin";
			tela._historia.Text = "Teste de criacao do Majin.";
			tela._idade.Value = 17;
			tela.Confirmar();
			tela.EscolherRaca("Human");
			if (!ok || !tela._idadesDaPrevia480.Visible || !tela._boneco.Jovem480) return false;

			var legado = new Appearance { Corpo = 2, Cabelo = "Bald" };
			cat.Sanear(legado, "Majin", "Male");
			return legado.Corpo == 2 && cat.CorpoSprite(legado, "Majin", "Male") == "res://Assets/Sprites/DU/Mobs/Kid Buu.tres";
		}
		finally { tela.QueueFree(); }
	}
#endif

	/// <summary>O anuncio que esta na tela agora (vazio = nenhum). Pra bancada `--diagv030`.</summary>
	internal string AnuncioDeTeste => _anuncio != null && _anuncio.Visible ? _anuncio.Text : "";
}
