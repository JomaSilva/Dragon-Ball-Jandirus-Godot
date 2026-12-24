using Godot;
using Jandirus.Core.Appearance;
using Jandirus.Core.Races;
using Jandirus.Net;

namespace Jandirus.Client;

/// <summary>
/// A TELA DOS TRES SLOTS, entre entrar na conta e pisar no mundo.
///
/// Cada slot mostra o personagem montado de verdade -- o retrato NAO e uma foto guardada, e
/// o mesmo boneco em camadas que vai andar no mundo. Slot vazio abre a criacao.
///
/// So existe DEPOIS do login porque so o servidor sabe o que a conta tem. E por isso que a
/// criacao de personagem mudou de lugar: antes ela vinha antes de conectar e nao tinha como
/// saber em qual slot ia parar.
/// </summary>
public partial class CharacterSelect : CanvasLayer
{
    public event Action<int>? Jogar;         // slot ocupado escolhido
    public event Action<int>? Criar;         // slot vazio escolhido
    public event Action<int, OfertaDeBebe>? CriarComoFilho;   // (2026-10-17) slot vazio, nascendo de um bebe a caminho
    public event Action? Sair;

    /// <summary>
    /// (2026-10-17) O BEBE A CAMINHO que o servidor oferece (o fim do `S2C.SlotList`), ou nulo. Com ele, "Criar personagem" pergunta
    /// antes se a pessoa quer nascer dele. Ver <see cref="PerguntarSeNasceDoBebe"/>.
    /// </summary>
    public OfertaDeBebe? Bebe;

    private VisualCatalog? _cat;
    private List<SlotInfo> _slots = [];

    /// <summary>A confirmacao de apagar, enquanto estiver na tela. Nulo = nenhuma aberta.</summary>
    private Control? _pergunta;

    /// <summary>
    /// (2026-10-24) O MOTIVO DA ULTIMA RECUSA DO "JOGAR", escrito em vermelho entre as vagas e o rodape -- vazio = nenhum (e o rotulo nem
    /// ocupa lugar). Mora num campo, e nao so no rotulo, porque a tela se remonta inteira a cada lista de vagas. Ver <see cref="MostrarARecusa"/>.
    /// </summary>
    private string _motivo = "";
    private Label? _rotuloDoMotivo;

    /// <summary>(2026-10-24) O "Jogar" foi apertado e a tela espera o servidor: a recusa que chegar agora e dele.</summary>
    private bool _esperandoOJogar;

    /// <summary>
    /// DEFEITO INJETADO (`--diagv030`, familia RA): a vaga livre volta a dizer a raca sorteada -- o jogo de antes. Falso em
    /// jogo, sempre.
    /// </summary>
    public static bool SorteioNaVagaDeTeste;

    public void Mostrar(List<SlotInfo> slots)
    {
        _slots = slots;
        if (IsNodeReady()) Remontar();
    }

    /// <summary>
    /// ============================ A RECUSA DO "JOGAR" APARECE AQUI (2026-10-24) ============================
    /// O "Jogar" sobe a cobertura (`Boot.CobrirEntrada`) com esta tela de pe por baixo. Quando o servidor RECUSAVA a entrada -- o erro
    /// dele no `Entrar`, o login que caiu no meio, o slot que mudou --, a cobertura caia e o motivo ia pro rotulo do LOGIN, escondido
    /// desde a lista de vagas: o jogador voltava pra esta tela sem saber por que. O dono ("Consertar", o mesmo defeito da tela cinza da
    /// criacao): o motivo aparece AQUI, em vermelho, entre as vagas e o rodape -- e em ingles pra quem joga em ingles (o rotulo passa
    /// pela traducao do Godot, como todo texto de tela).
    ///
    /// Devolve se a recusa era do "Jogar": so o pedido que esta tela mandou volta pra ela (`_esperandoOJogar`).
    /// ======================================================================================================
    /// </summary>
    public bool MostrarARecusa(string motivo)
    {
        if (!_esperandoOJogar) return false;
        _esperandoOJogar = false;
        _motivo = motivo;
        if (_rotuloDoMotivo != null && IsInstanceValid(_rotuloDoMotivo))
        {
            _rotuloDoMotivo.Text = motivo;
            _rotuloDoMotivo.Visible = motivo.Length > 0;
        }
        return true;
    }

    /// <summary>(2026-10-24) O "Jogar" foi apertado: o motivo da tentativa anterior sai, e a recusa que chegar agora e desta.</summary>
    private void EsperarOServidor()
    {
        _esperandoOJogar = true;
        LimparOMotivo();
    }

    private void LimparOMotivo()
    {
        _motivo = "";
        if (_rotuloDoMotivo == null || !IsInstanceValid(_rotuloDoMotivo)) return;
        _rotuloDoMotivo.Text = "";
        _rotuloDoMotivo.Visible = false;
    }

    /// <summary>(2026-10-24, robo `--diagtelacinza --jogar`) O rotulo do motivo da recusa do "Jogar" -- nulo antes da primeira montagem.</summary>
    internal Label? RotuloDoMotivoDeTeste => _rotuloDoMotivo != null && IsInstanceValid(_rotuloDoMotivo) ? _rotuloDoMotivo : null;

    public override void _Ready()
    {
        Layer = 3;
        const string dados = "res://Assets/Data/visual.json";
        if (Godot.FileAccess.FileExists(dados))
            _cat = VisualCatalog.Parse(Godot.FileAccess.GetFileAsString(dados));
        Remontar();
    }

    private void Remontar()
    {
        foreach (Node n in GetChildren()) n.QueueFree();
        // A CONFIRMACAO E FILHA DESTA CAMADA, entao o laco acima ja a apagou -- soltar a referencia
        // aqui evita ficar apontando pra um node liberado (e o ESC tentar fechar o que nao existe).
        _pergunta = null;

        AddChild(new ColorRect { Color = Tema.Fundo, AnchorRight = 1, AnchorBottom = 1 });

        // O TITULO DO JOGO NO ALTO, como no menu principal, e a tela se centra no que sobra -- ver `TituloDoJogo`.
        // E filho desta camada: some com ela, e fica por baixo do veu do "excluir personagem".
        AddChild(new TituloDoJogo());

        var centro = new CenterContainer
        {
            AnchorTop = TituloDoJogo.FaixaDoTopo,
            AnchorRight = 1, AnchorBottom = 1,
            GrowHorizontal = Control.GrowDirection.Both,
            GrowVertical = Control.GrowDirection.Both,
        };
        Tema.Aplicar(centro);
        AddChild(centro);

        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 16);
        centro.AddChild(col);

        var titulo = new Label { Text = "SEUS PERSONAGENS", HorizontalAlignment = HorizontalAlignment.Center };
        titulo.AddThemeFontSizeOverride("font_size", 26);
        col.AddChild(titulo);

        var sub = new Label
        {
            Text = "tres vagas neste servidor",
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        sub.AddThemeFontSizeOverride("font_size", 12);
        sub.AddThemeColorOverride("font_color", Tema.TextoFraco);
        col.AddChild(sub);

        var fileira = new HBoxContainer();
        fileira.AddThemeConstantOverride("separation", 16);
        col.AddChild(fileira);

        for (int i = 0; i < _slots.Count; i++) fileira.AddChild(MontarSlot(i, _slots[i]));

        // (2026-10-24) O MOTIVO DA RECUSA DO "JOGAR" -- ver `MostrarARecusa`. Sem motivo o rotulo nem aparece, e a tela fica como era.
        _rotuloDoMotivo = new Label
        {
            Text = _motivo,
            Visible = _motivo.Length > 0,
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.Word,
        };
        _rotuloDoMotivo.AddThemeColorOverride("font_color", Tema.Perigo);
        col.AddChild(_rotuloDoMotivo);

        var rodape = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        rodape.AddThemeConstantOverride("separation", 6);
        col.AddChild(rodape);
        var voltar = new Button { Text = "Trocar de servidor" };
        voltar.Pressed += () => Sair?.Invoke();
        rodape.AddChild(voltar);

        // OPCOES E SAIR, a segunda das tres telas do lobby. Elas nao herdam nada da tela de login --
        // aquela fica INVISIVEL enquanto esta esta no ar (`Boot.AoReceberSlots`), entao um botao
        // posto so la nao existiria aqui. Ver `BotoesDoLobby`.
        rodape.AddChild(BotoesDoLobby.Montar(this));
    }

    private Control MontarSlot(int indice, SlotInfo s)
    {
        // SLOT VAZIO E SLOT CHEIO NAO SAO A MESMA COISA e nao devem parecer: o cheio tem
        // borda viva e fundo mais claro (e um personagem seu), o vazio fica apagado e
        // tracejado por dentro (e um convite, nao um card).
        var painel = new PanelContainer { CustomMinimumSize = new Vector2(216, 344) };
        painel.AddThemeStyleboxOverride("panel", s.Ocupado
            ? Tema.Caixa(Tema.PainelClaro, Tema.BordaViva, 12)
            : Tema.Caixa(new Color("161a24"), Tema.Borda, 12));

        var caixa = new VBoxContainer();
        caixa.AddThemeConstantOverride("separation", 3);
        painel.AddChild(caixa);

        // O retrato e um Node2D dentro de um Control: ele NAO respeita o layout do container
        // e desenha por cima do que vier depois. Duas coisas seguram isso -- a moldura precisa
        // caber o sprite inteiro (32 px x escala) e precisa RECORTAR o que passar. Sem isso o
        // boneco escorria por cima do nome logo abaixo.
        const int escala = 4;
        const int lado = 32 * escala;
        var moldura = new Control
        {
            CustomMinimumSize = new Vector2(200, lado + 24),   // (2026-12-23, o pedido 482) cabe a cabeca do corpo Large
            ClipContents = true,
        };
        caixa.AddChild(moldura);

        if (s.Ocupado && _cat != null)
        {
            // o retrato E o personagem: mesmas camadas, mesma pilha do jogo
            var boneco = new CharacterVisual
            {
                Position = new Vector2(100, lado / 2 + 16),
                Scale = new Vector2(escala, escala),
            };
            moldura.AddChild(boneco);
            s.Visual.Jovem480 = Jandirus.Core.Races.Envelhecimento.CorpoJovem(s.Raca, s.Idade);   // (2026-12-22, o pedido 481)
            (s.Visual.Tamanho, s.Visual.Bebe) = (s.Tamanho, s.Bebe);
            s.Visual.CabeloDeVelho = Jandirus.Core.Races.Envelhecimento.PassouDoAuge(s.Raca, s.Idade);
            boneco.Vestir(_cat, s.Visual, s.Raca, s.Genero);
        }
        else
        {
            var vazio = new Label
            {
                Text = "+",
                AnchorRight = 1, AnchorBottom = 1,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            vazio.AddThemeFontSizeOverride("font_size", 56);
            vazio.AddThemeColorOverride("font_color", new Color("39405a"));
            moldura.AddChild(vazio);
        }

        if (s.Ocupado)
        {
            // o nome e de quem o escolheu: nao se traduz com o jogo em ingles (ver `Idioma`)
            var nome = new Label { Text = s.Nome, HorizontalAlignment = HorizontalAlignment.Center, AutoTranslateMode = Node.AutoTranslateModeEnum.Disabled };
            nome.AddThemeFontSizeOverride("font_size", 19);
            caixa.AddChild(nome);

            // NEM CLASSE NEM BP. Aqui nao existe personagem em jogo, logo nao existe scouter --
            // e a CLASSE nunca aparece em situacao nenhuma, com scouter ou sem. O servidor ja
            // manda os dois campos censurados (`SlotVisivel`); apagar os rotulos e o outro lado
            // da mesma regra, pra que ninguem os reponha achando que o dado esta ali.
            //
            // O que sobra e o que identifica o personagem sem entregar o jogo: nome, raca, idade.
            caixa.AddChild(new HSeparator());
            caixa.AddChild(Info(RotuloDoSlot(s)));

            caixa.AddChild(new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill });
            var jogar = new Button { Text = "Jogar" };
            int alvo = indice;
            jogar.Pressed += () =>
            {
                // (2026-10-24) uma tentativa nova: o motivo da anterior sai, e a recusa que chegar agora e desta (`MostrarARecusa`)
                EsperarOServidor();
                Jogar?.Invoke(alvo);
            };
            caixa.AddChild(jogar);

            // APAGAR FICA LONGE DE JOGAR, e discreto de proposito: e o unico botao desta tela que
            // destroi alguma coisa, e ele divide espaco com o que se aperta toda vez que se entra
            // no jogo. Rotulo pequeno, cor de aviso, e a confirmacao pedindo o NOME.
            var apagar = new Button
            {
                Text = "Excluir personagem",
                TooltipText = "apaga este personagem para sempre",
            };
            apagar.AddThemeFontSizeOverride("font_size", 12);
            apagar.AddThemeColorOverride("font_color", new Color("c96a6a"));
            apagar.Pressed += () => PerguntarSeApaga(alvo, s.Nome);
            caixa.AddChild(apagar);
        }
        else
        {
            var livre = new Label { Text = "vaga livre", HorizontalAlignment = HorizontalAlignment.Center };
            livre.AddThemeColorOverride("font_color", Tema.TextoFraco);
            caixa.AddChild(livre);

            // (v0.3.0) O MODO DE RACAS ALEATORIAS: a vaga ja vem com a raca sorteada (`GameServer.ModoDeRacas.cs`) -- e ela NAO
            // aparece aqui. O dono: *"o jogo n deveria te falar na selecao de slot qual q ele sorteou, vc deveria clicar pra
            // criar um personagem e ai q vc ia descobrir oq sorteou"*. A vaga so avisa que a raca e sorteada; quem a revela e a
            // criacao (o aviso do topo dela, `CreationScreen.Reabrir`) -- e e pra ela que o sorteio continua vindo pelo fio.
            if (!string.IsNullOrEmpty(s.RacaSorteada))
            {
                var sorteada = new Label
                {
                    Text = SorteioNaVagaDeTeste
                        ? $"raça sorteada: {Jandirus.Core.Races.NomeDaRaca.Bonito(s.RacaSorteada)}"
                          + (string.IsNullOrEmpty(s.LinhagemSorteada) ? "" : $" ({s.LinhagemSorteada})")
                        : "raça sorteada -- você descobre ao criar",
                    HorizontalAlignment = HorizontalAlignment.Center,
                    AutowrapMode = TextServer.AutowrapMode.Word,
                };
                sorteada.AddThemeColorOverride("font_color", Tema.Destaque);
                caixa.AddChild(sorteada);
            }

            caixa.AddChild(new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill });
            var criar = new Button { Text = "Criar personagem" };
            int alvo = indice;
            criar.Pressed += () =>
            {
                LimparOMotivo();   // (2026-10-24) o motivo de um "Jogar" recusado nao fica na volta da criacao
                if (Bebe is { } bebe) PerguntarSeNasceDoBebe(alvo, bebe);
                else Criar?.Invoke(alvo);
            };
            caixa.AddChild(criar);
        }

        return painel;
    }

    /// <summary>
    /// A CONFIRMACAO DE APAGAR: pede o NOME digitado, e nao um "tem certeza?".
    ///
    /// ============================ POR QUE NAO BASTA SIM/NAO ============================
    /// Quem clicou em "Excluir" por engano clica em "Sim" por engano tambem -- os dois botoes ficam
    /// no mesmo lugar da tela e o dedo ja esta em movimento. Digitar o nome obriga a LER qual dos
    /// tres personagens vai morrer, que e exatamente a informacao que falta em um clique errado.
    ///
    /// E o botao so acende quando o texto BATE. Assim o erro nao chega nem a ser possivel de
    /// cometer: nao ha "confirmar" pra apertar enquanto o nome estiver errado.
    ///
    /// O servidor confere de novo (`GameServer.DeleteChar`) -- esta tela e conveniencia, nao trava.
    /// ==================================================================================
    ///
    /// ==================== POR QUE ELA NAO E MAIS UM `ConfirmationDialog` ====================
    /// O dono: *"a tela de DELETAR PERSONAGEM ta TODA TORTA, e se eu coloco em FULL SCREEN o jogo e
    /// dps em JANELA, ela MUDA DE POSICAO e fica todo torto"*. Eram DOIS defeitos, e os dois vinham
    /// do TIPO DO NODE, nao de uma conta de posicao errada:
    ///
    /// 1. SOBREPOSICAO. Um `AcceptDialog` da a TODO filho Control o retangulo INTEIRO da area de
    ///    conteudo -- o mesmo retangulo onde o Label do `DialogText` ja esta. Medido: aviso e campo
    ///    ocupavam o mesmo `[P: (8,8), S: (538,101)]`, 100% de sobreposicao. Por isso o nome digitado
    ///    saia por cima do texto de aviso na foto dele.
    /// 2. DESLOCAMENTO. `PopupCentered()` centra UMA VEZ, na hora de abrir, e a subjanela embutida
    ///    guarda a posicao em pixels absolutos: trocar de tela cheia pra janela nao re-centra nada.
    ///    Medido: abrir em 1920x1080 e voltar pra 1280x720 deixava o dialogo 320 x 180 px fora do
    ///    centro (a regra e `(viewport_da_abertura - viewport_atual) / 2`).
    ///
    /// O CONSERTO E USAR O MOLDE QUE O RESTO DO JOGO JA USA e que se centra sozinho de graça:
    /// `Control` ancorado (0..1) -> `CenterContainer` -> `Tema.Painel1` -> `VBoxContainer`. E o mesmo
    /// do `PauseMenu`, do `TelaDeInventario`, da criacao -- e o da propria fileira de slots, tres
    /// linhas acima. Ancora nao tem "hora de centrar": ela e recalculada a cada resize.
    /// =======================================================================================
    /// </summary>
    private void PerguntarSeApaga(int slot, string nome)
    {
        FecharPergunta();   // nunca duas na tela ao mesmo tempo

        // O FUNDO ESCURO NAO E ENFEITE: ele e o que faz a caixa ser MODAL sem uma subjanela --
        // um Control com `MouseFilter` de parar come o clique, entao nao da pra apertar "Jogar"
        // num slot atras da pergunta de apagar outro.
        var fundo = new ColorRect
        {
            Color = new Color(0, 0, 0, 0.72f),
            AnchorRight = 1, AnchorBottom = 1,
            GrowHorizontal = Control.GrowDirection.Both,
            GrowVertical = Control.GrowDirection.Both,
        };
        Tema.Aplicar(fundo);   // o dialogo do Godot nascia CINZA, fora da paleta do jogo
        AddChild(fundo);
        _pergunta = fundo;

        var centro = new CenterContainer
        {
            AnchorRight = 1, AnchorBottom = 1,
            GrowHorizontal = Control.GrowDirection.Both,
            GrowVertical = Control.GrowDirection.Both,
        };
        fundo.AddChild(centro);

        PanelContainer painel = Tema.Painel1(20);
        centro.AddChild(painel);

        // UMA COLUNA SO, e tudo empilhado nela. A largura fixa e o que segura o aviso: sem ela o
        // VBox cresce ate o tamanho da linha mais longa e o texto vira uma tira.
        var col = new VBoxContainer { CustomMinimumSize = new Vector2(420, 0) };
        col.AddThemeConstantOverride("separation", 12);
        painel.AddChild(col);

        var titulo = new Label { Text = "EXCLUIR PERSONAGEM", HorizontalAlignment = HorizontalAlignment.Center };
        titulo.AddThemeFontSizeOverride("font_size", 22);
        titulo.AddThemeColorOverride("font_color", Tema.Perigo);
        col.AddChild(titulo);
        col.AddChild(new HSeparator());

        // O NOME EM DESTAQUE E SOZINHO: e a informacao que falta em um clique errado -- QUAL dos
        // tres vai morrer. Ele estava afogado no meio do paragrafo de aviso.
        var alvo = new Label { Text = nome, HorizontalAlignment = HorizontalAlignment.Center };
        alvo.AddThemeFontSizeOverride("font_size", 26);
        alvo.AddThemeColorOverride("font_color", Tema.Destaque);
        col.AddChild(alvo);

        var aviso = new Label
        {
            Text = "vai ser apagado PARA SEMPRE — o BP, as skills, os itens e os cargos "
                 + "deste personagem nao voltam.",
            AutowrapMode = TextServer.AutowrapMode.Word,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        aviso.AddThemeColorOverride("font_color", Tema.TextoFraco);
        col.AddChild(aviso);

        col.AddChild(new HSeparator());

        // O CAMPO GANHOU ROTULO PROPRIO. Antes a instrucao era a ultima linha do paragrafo de aviso,
        // e o campo desenhava POR CIMA dela.
        col.AddChild(Tema.Rotulo("digite o nome do personagem para confirmar"));

        var campo = new LineEdit
        {
            PlaceholderText = nome,
            MaxLength = 32,
            CustomMinimumSize = new Vector2(0, 34),
        };
        col.AddChild(campo);

        // OS DOIS BOTOES LADO A LADO, do mesmo tamanho e no fim da coluna. O de apagar nasce
        // APAGADO e so acende quando o texto BATE -- a regra nao mudou, so mudou onde ela mora
        // (era `caixa.GetOkButton()`, do Godot; agora e um botao nosso).
        var linha = new HBoxContainer();
        linha.AddThemeConstantOverride("separation", 10);
        col.AddChild(linha);

        var cancelar = new Button
        {
            Text = "Cancelar",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        cancelar.Pressed += FecharPergunta;
        linha.AddChild(cancelar);

        var excluir = new Button
        {
            Text = "Excluir",
            Disabled = true,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        excluir.AddThemeColorOverride("font_color", Tema.Perigo);
        linha.AddChild(excluir);

        bool Bate(string t) => string.Equals(t.Trim(), nome, StringComparison.OrdinalIgnoreCase);

        void Apagar()
        {
            if (!Bate(campo.Text)) return;
            GameClient.Instance?.SendDeleteChar(slot, campo.Text.Trim());
            // A PERGUNTA MORRE COM A RESPOSTA -- sem isto cada clique deixaria um node na arvore.
            FecharPergunta();
        }

        campo.TextChanged += t => excluir.Disabled = !Bate(t);
        campo.TextSubmitted += _ => Apagar();   // Enter faz o mesmo que o botao, e so se bater
        excluir.Pressed += Apagar;

        campo.GrabFocus();
    }

    /// <summary>
    /// ESC DESISTE DE APAGAR -- e o que o dialogo do Godot fazia de graça e agora e nosso.
    ///
    /// ============================ POR QUE `_Input` E NAO `_UnhandledKeyInput` ============================
    /// **MEDIDO** (`--diagapagar`): com o `_UnhandledKeyInput`, o ESC fechava a caixa **sem o campo em
    /// foco e nao fechava com ele** -- `[com o campo em foco=False, sem foco=True]`. E a caixa abre
    /// SEMPRE com o campo em foco (`campo.GrabFocus()`, no fim do `PerguntarSeApaga`), entao a unica
    /// saida de teclado da tela mais destrutiva do jogo nunca funcionou no estado em que ela existe.
    ///
    /// A causa e a ordem do motor: um `LineEdit` COM FOCO recebe a tecla pelo `gui_input` e o evento
    /// nao chega ao `_unhandled_*` de ninguem. Por isso as outras telas com campo de texto deste
    /// projeto ja liam pelo `_Input` -- ver `Chat._Input:207`, com o comentario que diz a mesma coisa.
    ///
    /// CONSUMIR AQUI E OBRIGATORIO (`SetInputAsHandled`): o menu de pause escuta a MESMA tecla no
    /// `_UnhandledInput`, e desistir de apagar nao pode abrir o menu junto.
    /// ===================================================================================================
    /// </summary>
    public override void _Input(InputEvent evento)
    {
        if (_pergunta == null) return;
        if (evento is not InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape }) return;
        FecharPergunta();
        GetViewport().SetInputAsHandled();
    }

    /// <summary>
    /// (2026-10-17) A PERGUNTA DO BEBE -- o dono: *"o proximo jogador q for entrar criar um personagem mesmo q seja no modo de raça
    /// random, vai aparecer uma mensagem perguntando se ele quer ser o filho do jogador x e y"*.
    ///
    /// No DM era uma opcao da tela de planeta ("Nascer de Gravidez/Ovo", `CreationUI.dm:345-381`), e so pra quem a procurasse.
    /// Aqui e uma caixa no caminho de TODA criacao enquanto houver um bebe a caminho, no molde da de apagar (ver
    /// <see cref="PerguntarSeApaga"/>): o fundo escuro, a coluna centrada pelas ancoras. "Nascer como filho(a)" abre a criacao do
    /// bebe; "Criar outro personagem", a de sempre. O OVO (a resposta do dono, 2026-10-17: *"as raças q poe ovos podem ter filhos
    /// sozinhos"*) tem um pai so, e a caixa fala dele.
    /// </summary>
    public void PerguntarSeNasceDoBebe(int slot, OfertaDeBebe bebe)
    {
        FecharPergunta();

        var fundo = new ColorRect
        {
            Color = new Color(0, 0, 0, 0.72f),
            AnchorRight = 1, AnchorBottom = 1,
            GrowHorizontal = Control.GrowDirection.Both,
            GrowVertical = Control.GrowDirection.Both,
        };
        Tema.Aplicar(fundo);
        AddChild(fundo);
        _pergunta = fundo;

        var centro = new CenterContainer
        {
            AnchorRight = 1, AnchorBottom = 1,
            GrowHorizontal = Control.GrowDirection.Both,
            GrowVertical = Control.GrowDirection.Both,
        };
        fundo.AddChild(centro);

        PanelContainer painel = Tema.Painel1(20);
        centro.AddChild(painel);

        var col = new VBoxContainer { CustomMinimumSize = new Vector2(440, 0) };
        col.AddThemeConstantOverride("separation", 12);
        painel.AddChild(col);

        var titulo = new Label { Text = bebe.DeOvo ? "UM OVO VAI CHOCAR" : "UM BEBÊ ESTÁ A CAMINHO", HorizontalAlignment = HorizontalAlignment.Center };
        titulo.AddThemeFontSizeOverride("font_size", 22);
        titulo.AddThemeColorOverride("font_color", Tema.Destaque);
        col.AddChild(titulo);
        col.AddChild(new HSeparator());

        Label pais = RotuloDosPais(bebe);
        pais.AddThemeFontSizeOverride("font_size", 26);
        pais.AddThemeColorOverride("font_color", Tema.Destaque);
        col.AddChild(pais);

        string linhagem = bebe.Linhagens.Length switch
        {
            0 => "",
            1 => $", da linhagem {bebe.Linhagens[0]}",
            _ => $", e escolhe a linhagem entre {string.Join(", ", bebe.Linhagens[..^1])} e {bebe.Linhagens[^1]}",
        };
        var texto = new Label
        {
            Text = bebe.DeOvo
                ? $"pôs um ovo. Quer nascer dele? Você nasce {NomeDaRaca.Bonito(bebe.Raca)}, com 0 anos{linhagem}. O nome, o corpo e a "
                  + "história são seus."
                : $"esperam um bebê {NomeDaRaca.Bonito(bebe.Raca)}. Quer nascer como o filho deles? Você nasce com 0 anos, "
                  + $"da raça dos pais{linhagem}. O nome, o corpo, o cabelo e a história são seus.",
            AutowrapMode = TextServer.AutowrapMode.Word,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        texto.AddThemeColorOverride("font_color", Tema.TextoFraco);
        col.AddChild(texto);

        col.AddChild(new HSeparator());

        var linha = new HBoxContainer();
        linha.AddThemeConstantOverride("separation", 10);
        col.AddChild(linha);

        var outro = new Button { Text = "Criar outro personagem", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        outro.Pressed += () => { FecharPergunta(); Criar?.Invoke(slot); };
        linha.AddChild(outro);

        var filho = new Button { Text = "Nascer como filho(a)", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        filho.AddThemeColorOverride("font_color", Tema.Destaque);
        filho.Pressed += () => { FecharPergunta(); CriarComoFilho?.Invoke(slot, bebe); };
        linha.AddChild(filho);
    }

    /// <summary>
    /// (2026-12-06, o pedido 303) OS PAIS DO BEBE, no alto da pergunta: so a mae (o ovo), ou "pai e mae". O "{0} e {1}" nao pode ser
    /// molde do tradutor (uma letra fixa so), e o "e" ficava em portugues com o jogo em ingles. O texto nasce aqui na lingua de quem
    /// joga, e o rotulo nao passa pelo tradutor: sao nomes de gente.
    /// </summary>
    internal static Label RotuloDosPais(OfertaDeBebe bebe) => new()
    {
        Text = bebe.DeOvo ? bebe.Mae : Idioma.EmIngles ? $"{bebe.Pai} and {bebe.Mae}" : $"{bebe.Pai} e {bebe.Mae}",
        HorizontalAlignment = HorizontalAlignment.Center,
        AutoTranslateMode = Node.AutoTranslateModeEnum.Disabled,
    };

    /// <summary>(2026-10-17) A pergunta do bebe esta na tela? E o botao de cada resposta. Pra o robo `--diagfilho`.</summary>
    internal bool PerguntaDoBebeAbertaDeTeste => BotaoDaPerguntaDeTeste("Nascer como filho(a)") != null;

    /// <summary>(2026-10-17) Os textos da pergunta na tela, um rotulo por linha (vazio = sem pergunta). Pra o robo `--diagfilho` (o ovo).</summary>
    internal string TextoDaPerguntaDeTeste =>
        _pergunta == null || !IsInstanceValid(_pergunta) ? ""
        : string.Join("\n", _pergunta.FindChildren("*", "Label", true, false).OfType<Label>().Select(l => l.Text));

    internal Button? BotaoDaPerguntaDeTeste(string texto)
    {
        if (_pergunta == null || !IsInstanceValid(_pergunta)) return null;
        foreach (Node n in _pergunta.FindChildren("*", "Button", true, false))
            if (n is Button b && b.Text == texto) return b;
        return null;
    }

    private void FecharPergunta()
    {
        _pergunta?.QueueFree();
        _pergunta = null;
    }

    /// <summary>
    /// O QUE O SLOT DIZ DO PERSONAGEM ALEM DO NOME: a raca como o JOGADOR a conhece, e a idade.
    ///
    /// ============================ "APARECE COMO ICER A RACA NO SLOT" (dono, 2026-09-15) ============================
    /// O fio traz a CHAVE do `races.json` (`SlotInfo.Raca` = "Icer", "Saibaman", "Kanassa"...), que e o
    /// nome interno do port e nunca foi o nome do jogo: no DM a raca se chama "Frost Demon" em todos os
    /// lugares em que aparece, e "Icer" so sobrevive em nome de arquivo (`icer.dm`, `IcerTransform.dm`).
    /// A tela de criacao ja traduzia (`CreationScreen.NomeBonito`); esta nao -- e foi esta que o dono
    /// viu. A tabela agora mora no Core (`NomeDaRaca.Bonito`), pra que as duas telas, a aba Stats e a
    /// aba People (que vazavam a mesma chave) leiam da mesma linha.
    ///
    /// E UMA FUNCAO PURA porque a bancada `--diagslot` a chama com o `SlotInfo` que chegou do fio E le
    /// o rotulo DESENHADO pela tela de producao -- os dois tem que dizer a mesma coisa.
    /// ==============================================================================================================
    /// </summary>
    public static string RotuloDoSlot(SlotInfo s) => $"{NomeDaRaca.Bonito(s.Raca)}  ·  {Jandirus.Core.Races.Envelhecimento.Anos(s.Idade)}";

    /// <summary>
    /// A REGRA QUE A BANCADA INJETA: nenhum pedaco do rotulo pode ser uma chave crua de raca que tem
    /// nome proprio. "Human" passa (a chave E o nome); "Icer" reprova.
    /// </summary>
    public static bool RotuloSemChaveCrua(string rotulo)
    {
        foreach (string pedaco in rotulo.Split([' ', '·'], StringSplitOptions.RemoveEmptyEntries))
            if (NomeDaRaca.EhChaveCrua(pedaco)) return false;
        return true;
    }

    private static Label Info(string t)
    {
        var l = new Label { Text = t, HorizontalAlignment = HorizontalAlignment.Center };
        l.AddThemeFontSizeOverride("font_size", 13);
        l.AddThemeColorOverride("font_color", Tema.TextoFraco);
        return l;
    }

    private static string Numero(double v) => v switch
    {
        >= 1e12 => $"{v / 1e12:0.##} T",
        >= 1e9 => $"{v / 1e9:0.##} B",
        >= 1e6 => $"{v / 1e6:0.##} M",
        >= 1e3 => $"{v / 1e3:0.##} k",
        _ => v.ToString("0.#"),
    };
}
