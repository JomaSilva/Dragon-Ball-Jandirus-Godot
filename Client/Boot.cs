using Godot;
using Jandirus.Core.Races;

namespace Jandirus.Client;

/// <summary>
/// Entrada do jogo. Tres telas, nesta ordem:
///
///     LOGIN (servidor + conta + senha)  ->  SELECAO (3 slots)  ->  MUNDO
///
/// LOGIN POR SERVIDOR (decisao do dono): nao ha conta global. Em cada servidor voce tem um
/// perfil, e nele cabem tres personagens -- o modelo do Project Zomboid. Por isso a criacao
/// de personagem acontece DEPOIS de conectar: so o servidor sabe quais slots estao livres.
///
/// Toda a UI e feita com nodes do Godot, substituindo as abas HTML do BYOND.
/// </summary>
public partial class Boot : Node2D
{
	private LineEdit _conta = null!;
	private LineEdit _host = null!;
	private LineEdit _senha = null!;
	private CheckBox _lembrar = null!;
	private Label _status = null!;
	private Control _painel = null!;
	private VBoxContainer _listaPerfis = null!;

	private CharacterSelect? _selecao;
	private CreationScreen? _criacao;
	private int _slotAlvo = -1;

	/// <summary>
	/// A ULTIMA LISTA DE SLOTS que o servidor mandou. Ela existe pra a tela de carregamento saber
	/// QUE NOME escrever no clique em "Jogar" -- o evento `Jogar` traz o indice, e nao o
	/// personagem. Guardar em campo e nao capturar na lambda porque o `AoReceberSlots` roda de
	/// novo a cada volta pro lobby, e a lambda so e criada na primeira vez: uma lista capturada
	/// ficaria congelada na do primeiro login.
	/// </summary>
	private List<Jandirus.Net.SlotInfo> _slotsAtuais = [];

	private bool _auto;

	/// <summary>
	/// (v0.3.0) A VAGA EM QUE A CRIACAO ABRE SOZINHA na proxima lista de slots, e a frase que vai em cima dela: a volta da
	/// reencarnacao (`AoSerDespedido`). Nulo = a selecao de sempre.
	/// </summary>
	private int? _criarNoSlot;
	private string _anuncioDaCriacao = "";
	private string _autoNome = "Guerreiro", _autoRaca = "Human";

	/// <summary>As preferencias desta maquina. Uma so, lida por quem precisar.</summary>
	public static Settings Config { get; private set; } = new();

	// ============================ ESTAS DUAS TELAS VIVEM NO LOBBY **E** NO MUNDO ============================
	// Elas nasciam no `AoEntrarNoMundo` e por isso nao existiam antes de entrar -- o que deixava o
	// lobby sem tela de opcoes nenhuma (*"as vezes quero mudar o volume no lobby e n da"*). Agora
	// nascem aqui, atravessam a entrada no mundo e SOBREVIVEM a volta ao login (ver
	// `VoltarAoLogin`, que as poupa do `QueueFree`).
	//
	// Nao ha custo de mundo nelas: a `TelaDeTeclas` le duas fontes que ja saem vazias sem cliente
	// (`FormasDespertas.Minhas()` e `Verbos.Da`), e a `PauseMenu` se ajusta sozinha ao contexto.
	// ==========================================================================================
	private PauseMenu? _pause;
	private TelaDeTeclas? _teclas;

	// ============================ E A TELA DE CARREGAMENTO VIVE NO LOBBY TAMBEM ============================
	// Ela nascia no `AoEntrarNoMundo`, 32 linhas DEPOIS do `new World` -- e por isso a coisa mais
	// cara do jogo (montar o mundo pela primeira vez) era a unica que ela nao cobria. Pior: quando
	// o `World.AoEntrar` rodava, `TelaDeCarregamento.Instancia` ainda era nulo.
	//
	// Aqui em cima ela existe desde antes do primeiro clique, atravessa a entrada no mundo e
	// sobrevive a volta ao login (ver `VoltarAoLogin`), exatamente como a pausa e a tela de teclas.
	// A `Instancia` estatica continua servindo a troca de mapa sem mudar uma linha la.
	// =======================================================================================================
	private TelaDeCarregamento? _carga;
	private Aquecimento? _aquece;

	public override void _Ready()
	{
		// ============================ O X DA JANELA PASSA A SER UMA PORTA NOSSA ============================
		// Com o `auto_accept_quit` ligado (o padrao) o fechamento da janela mata o processo sem
		// passar por nada: nao gravava o servidor local, nao avisava o servidor remoto. Desligado,
		// ele vira uma notificacao que o `_Notification` daqui atende. Ver `Saida.Encerrar`.
		//
		// **A CONTRAPARTIDA E SERIA E ESTA TRATADA LA**: enquanto isto for falso, uma excecao no
		// caminho de saida deixaria a janela sem X que funcione -- por isso o `Saida.Encerrar`
		// engole erro e sai de qualquer jeito.
		if (GetTree() is { } arv) arv.AutoAcceptQuit = false;

		try
		{
			string dll = System.Reflection.Assembly.GetExecutingAssembly().Location;
			if (dll.Length > 0 && System.IO.File.Exists(dll))
				GD.Print($"[build] {System.IO.File.GetLastWriteTime(dll):dd/MM HH:mm:ss}  ({dll.GetFile()})");
		}
		catch (Exception e) { GD.Print($"[build] nao deu pra ler a data do binario: {e.Message}"); }

		// O CONFIG VEM ANTES DAS TECLAS, e a ordem inverteu de proposito: as teclas agora saem do
		// `Teclas`, que le a tabela de fabrica E o que o jogador religou -- e o que ele religou mora
		// no config. Registrar antes de carregar daria o padrao a todo mundo, sempre.
		Config = Settings.Carregar();
		Teclas.Aplicar(Config);
		Config.Aplicar();
		// A LINGUA ANTES DA PRIMEIRA TELA: quem joga em ingles nao ve o login em portugues piscar. Ver `Idioma.cs`.
		Idioma.Aplicar(Config.Lingua);

		// ============================ `--semfoco`: A JANELA DA BANCADA NAO ROUBA O TECLADO ============================
		// A regra da casa manda a janela de bancada nascer no SEGUNDO monitor pra nao atrapalhar o dono
		// -- e isso resolvia a metade da tela. A outra metade e o TECLADO: a primeira rodada da
		// `--diagskills` saiu com o menu de PAUSA aberto, o zoom trocado e o menu do P fechado no meio
		// do roteiro, e nada no roteiro aperta ESC. Foram teclas do dono, digitando no monitor
		// principal, chegando numa janela que tinha ficado com o foco. Com a bandeira `NoFocus` a
		// janela continua desenhando e fotografando, mas nunca vira a dona do teclado.
		// ================================================================================================
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--semfoco") >= 0)
			DisplayServer.WindowSetFlag(DisplayServer.WindowFlags.NoFocus, true);

		// `--diagcoletor [s]`: O COLETOR DO .NET, MEDIDO DE DENTRO -- quantas pausas, de quem e por que. Nasce
		// AQUI, antes da porta do servidor dedicado, porque a pergunta "de quem e a pausa" so se responde
		// rodando a MESMA bancada nos tres tipos de processo (host, cliente puro e servidor sem janela), e as
		// outras bancadas nascem depois do `return` de baixo. Ver RoboDoColetor.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagcoletor") >= 0)
			AddChild(new RoboDoColetor { Name = "RoboDoColetor" });

		// processo servidor nao abre janela de login
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--server") >= 0)
		{
			GD.Print("[boot] modo servidor: sem interface");
			if (DecidirSeEDedicadoDeProducao(OS.GetCmdlineArgs()))
			{
				AddChild(new VigiaDoConsole { Name = "VigiaDoConsole" });   // o dedicado de producao GRAVA ao fechar (o X e o console) -- ver Boot.Dedicado.cs
				AddChild(new Jandirus.Server.TerminalDoServidor { Name = "TerminalDoServidor" });   // ...e ATENDE o que o dono digita no console (admin, banir, parar) -- ver Server/TerminalDoServidor.cs
			}
			return;
		}

		// diagnostico das camadas de sprite, sem janela e sem rede
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagvisual") >= 0)
		{
			AddChild(new VisualDiag { Name = "Diag" });
			return;
		}

		// --diagflick: o soco toca UMA vez (como o `flick` do BYOND) e o KO do Oozaru deita como o de
		// todo mundo. Dois bonecos, sem janela e sem rede -- so o `CharacterVisual`. Ver RoboDoFlick.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagflick") >= 0)
		{
			AddChild(new RoboDoFlick { Name = "RoboDoFlick" });
			return;
		}

#if DEBUG
		// (2026-12-20, o pedido 471) Ensaio independente dos trajes de NPC.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--coresnpc471") >= 0)
		{
			_ = ConferirCores471();
			return;
		}
		// (2026-12-21, o pedido 480) Fotos e sequencia de movimentos na copia de avaliacao.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--geracoes480") >= 0)
		{
			AddChild(new RoboDasGeracoes480 { Name = "RoboDasGeracoes480" });
			return;
		}
		// (2026-12-18, o pedido 449) Conferir as paletas e os pixels das formas na janela, sem mundo.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--atlas480") >= 0)
		{
			AddChild(new RoboAtlas480 { Name = "RoboAtlas480" });
			return;
		}
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--cabelos449") >= 0)
		{
			AddChild(new RoboCabelos449 { Name = "RoboCabelos449" });
			return;
		}
#endif

		// A COR DO RASTRO, DA MIRAGEM E DO RABO: a copia que a corrida e o Zanzoken largam tem que sair na
		// cor que o corpo TEM, e nao na da folha. Mora aqui em cima com as bancadas sem mundo -- ela so
		// precisa do catalogo, das folhas e do `CharacterVisual` --, mas PRECISA de janela: o que ela mede e
		// pixel. Ver `RoboDaCorDoRastro`.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagcorrastro") >= 0)
		{
			AddChild(new RoboDaCorDoRastro { Name = "RoboDaCorDoRastro" });
			return;
		}

		// (v0.3.0, adendo 13) O LABORATORIO DA AURA POR SHADER: oito corpos com a chama nova, fotografados. Sem rede e sem
		// mundo, mas com janela -- ver `RoboDoLaboratorioDaAura`.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--labaura") >= 0)
		{
			AddChild(new RoboDoLaboratorioDaAura { Name = "RoboDoLaboratorioDaAura" });
			return;
		}

		// QUEM A FUSAO E: nome, roupa, cabelo e o vermelho do SSJ4. Mora aqui em cima com as bancadas
		// sem mundo porque ela nao precisa de rede, de zona nem de login -- so do catalogo, das folhas
		// e do `CharacterVisual`. E ela NAO precisa de janela: o que ela le sao caminhos de arte e o
		// que o caminho de producao escreveu no material. Ver `RoboDeFusaoLook` pro que ela NAO prova.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagfusaolook") >= 0)
		{
			AddChild(new RoboDeFusaoLook { Name = "RoboDeFusaoLook" });
			return;
		}

		// --diagcapa: (2026-12-05, o pedido 289) A CAPA SENTADA, CAIDA E AO VENTO DA AURA DE CARGA -- trocas de quadro por segundo de cada camada
		// num relogio proprio, num boneco de laboratorio e no mundo (o meu corpo e um alheio, com a tecla C de producao); tira as fotos. Nasce aqui,
		// SEM o `return` (como a `--diagmutante`): o laboratorio roda antes do mundo, e o robo espera o mundo que o `--host` monta -- e nasce uma
		// vez so (o `MontarMundo` roda a cada entrada). Hospedando, com janela. Ver RoboDaCapa.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagcapa") >= 0)
			AddChild(new RoboDaCapa { Name = "RoboDaCapa" });

		// A ROUPA SEM DESENHO DEITADO, COM O CORPO NO CHAO: como a de cima, so o catalogo, as folhas e o
		// `CharacterVisual` -- sem rede e sem janela. Ver `RoboDaRoupaDeitada`.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagroupadeitada") >= 0)
		{
			AddChild(new RoboDaRoupaDeitada { Name = "RoboDaRoupaDeitada" });
			return;
		}

		// (2026-12-05, o pedido 286) A ROUPA NO SOCO E NO TIRO DE LADO: o catalogo, as folhas e o `CharacterVisual`, sem rede -- mas
		// COM janela, pelas fotos. Ver `RoboDoSocoDeLado`.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagsocodelado") >= 0)
		{
			AddChild(new RoboDoSocoDeLado { Name = "RoboDoSocoDeLado" });
			return;
		}

		// A CINEMATICA DA FUSAO: a luz sobre os dois, as ondas, a pedra e o branco que escoa. Mora
		// aqui em cima ao lado da `--diagfusaolook` e pela mesma razao -- ela nao precisa de rede, de
		// zona nem de login, so do Core, das folhas e de dois `CharacterVisual`. E ela roda a cena no
		// PROPRIO relogio (`SetProcess(false)` + `_Process` a mao), entao tambem nao precisa de
		// janela. A metade do SERVIDOR (o `Fundir` que so roda na virada) e a `--cenafusaoteste`.
		// Ver `RoboDeCenaDeFusao`.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagcenafusao") >= 0)
		{
			AddChild(new RoboDeCenaDeFusao { Name = "RoboDeCenaDeFusao" });
			return;
		}

		// A TINTA DO CABELO E DO RABO, medida na TELA. Vive aqui em cima com as outras bancadas sem
		// mundo porque ela nao precisa de rede nem de zona -- so da folha, do shader e de um quadro
		// --diagrolagemlab: a ROLAGEM DO CENARIO medida NO LABORATORIO. Irma da `--diagrolagem` (que
		// nasce dentro do mundo) e vizinha da `--diagtinta` pelo mesmo motivo das outras daqui: a
		// pergunta e de DESENHO -- de quanto em quanto o cenario pode rolar --, e ela nao precisa de
		// rede, de zona nem de login. So de uma camera, de um corpo e de um chao com textura.
		//
		// ELA E O JUIZ MAIS FRACO DAS DUAS, e o relatorio dela diz isso: nao atravessa o
		// `LocalPlayer._Process`, entao nao prova que o jogo CHAMA a grade certa. Existe porque uma
		// medicao que so roda com o mundo de pe morre junto com ele. Ver RoboDeRolagem.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagrolagemlab") >= 0)
		{
			AddChild(new RoboDeRolagem { Name = "RoboDeRolagem", Laboratorio = true });
			return;
		}

		// --diagfluidez: a FLUIDEZ DO CORPO REMOTO, no laboratorio. Um `RemotePlayer` de producao
		// alimentado com snapshots sinteticos (jitter, dois pacotes num quadro, o degrau do tique,
		// corpo movido pelo servidor, voo, teleporte) a 352 e a 1760 px/s, medindo o passo por
		// quadro da posicao DESENHADA. Vive aqui em cima com as bancadas sem mundo porque a pergunta
		// e de interpolacao, e ela nao precisa de rede, de zona nem de janela. A metade com DOIS
		// PROCESSOS e o `--fluidez a|b`, la embaixo. Ver RoboDeFluidez e `testar-fluidez.bat`.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagfluidez") >= 0)
		{
			AddChild(new RoboDeFluidez { Name = "RoboDeFluidez", Laboratorio = true });
			return;
		}

		// desenhado. E ela PRECISA de janela: e a foto que responde.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagtinta") >= 0)
		{
			AddChild(new RoboDeTinta { Name = "RoboDeTinta" });
			return;
		}

		// `--diaginvolucro`: O "Handle is not initialized" QUE O MOTOR LOGA AO VESTIR UM CORPO. Mora aqui em cima
		// com as bancadas sem mundo porque ela nao precisa de rede, de zona nem de login: so da `CreationScreen`
		// de verdade (montada e solta como o lobby faz), do catalogo e de `CharacterVisual` novos. PRECISA de
		// janela pras fotos; sem ela os erros sao contados e a conta de pixel diz que nao mediu. Ver RoboDoInvolucro.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diaginvolucro") >= 0)
		{
			AddChild(new RoboDoInvolucro { Name = "RoboDoInvolucro" });
			return;
		}

		// A ARTE DOS ATAQUES DE KI. Mora aqui em cima, junto da `--diagtinta`, pela mesma razao:
		// arte de tiro nao precisa de rede, de zona nem de login -- so de estilo, shader e um quadro
		// desenhado. As familias 1 e 2 (a tabela, e todo estilo se vestindo) rodam no HEADLESS; da 2b em
		// diante elas medem o pixel e precisam de janela. Ver RoboDeArteDeKi.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagartedeki") >= 0)
		{
			AddChild(new RoboDeArteDeKi { Name = "RoboDeArteDeKi" });
			return;
		}

		// A LUZ DOS ATAQUES DE KI -- irma da `--diagartedeki` e vizinha dela por isso: aquela mede o
		// que o tiro DESENHA, esta mede o que ele ACENDE. Familias 1 a 3 (mecanismo, luz orfa, teto)
		// rodam no headless; as 4 e 5 (custo por quadro e o pixel do chao) precisam de janela.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagluzdeki") >= 0)
		{
			AddChild(new RoboDeLuzDeKi { Name = "RoboDeLuzDeKi" });
			return;
		}

		// A GOTA NA TELA -- a ondulacao da entrada e da saida do transe. Ela e IRMA da `--diagluzdeki`
		// no argumento: as duas medem PIXEL porque as duas respondem perguntas que so o pixel
		// responde. Precisa de janela; no headless ela diz que nao mediu em vez de passar de graca.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diaggota") >= 0)
		{
			AddChild(new RoboDaGota { Name = "RoboDaGota" });
			return;
		}

		// A AGONIA DE UM PLANETA -- a crosta de magma, as rachaduras e a mega explosao vistas do
		// espaco. Vizinha da `--diaggota` pela mesma razao das outras daqui: todas as perguntas dela
		// sao sobre PIXEL, entao ela precisa de janela e nao precisa de rede nenhuma.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagagonia") >= 0)
		{
			AddChild(new RoboDaAgonia { Name = "RoboDaAgonia" });
			return;
		}

		// diagnostico da SOMBRA: confere o leque contra o raycast, celula a celula
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagvisao") >= 0)
		{
			AddChild(new VisaoDiag { Name = "DiagVisao" });
			return;
		}

		// O VAZIO DA SALA DO TEMPO (13.3): anda mil tiles pra fora do quarto desenhado e confere que
		// o chao continua vindo, que a colisao nao barra, que a volta do planeta nao dispara e que o
		// numero de pedacos vivos para de crescer. Vive aqui em cima com as outras bancadas sem
		// mundo: ela monta a cena do z13 na mao e nao precisa de rede nem de personagem.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagvazio") >= 0)
		{
			AddChild(new RoboDeVazio { Name = "RoboDeVazio" });
			return;
		}

		// O INTERIOR DA CAPITAL SHIP: a metade que so o CLIENTE ve. As bancadas de servidor provam que
		// a planta existe e que o casco segura; esta prova que a sala e DESENHADA -- um `SetCell` num
		// tile que o tileset nao tem nao desenha e nao reclama. Vive aqui em cima com as outras
		// bancadas sem mundo: ela monta a cena na mao e nao precisa de rede nem de personagem.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagnave") >= 0)
		{
			AddChild(new RoboDeNave { Name = "RoboDeNave" });
			return;
		}

		// A VOZ, no lado que se OUVE: ida e volta pelo codec de producao, e a abafada da parede medida
		// em AMOSTRAS (energia em 3 kHz contra energia em 300 Hz). Vive aqui em cima com as outras
		// bancadas sem mundo -- ela nao precisa de rede, de personagem nem de microfone, e e por nao
		// precisar de microfone que ela pode rodar na maquina de qualquer um. O corte de alcance e do
		// servidor e se prova no `--vozteste`.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagvoz") >= 0)
		{
			AddChild(new RoboDeVoz { Name = "RoboDeVoz" });
			return;
		}

		// O RADIO DO SCOUTER, no lado que se OUVE: o ouvido esquerdo e o efeito (banda, saturacao, chiado,
		// estalos) medidos em amostras, a tecla e a regra das duas teclas. Irma da de cima e sem mundo pelo
		// mesmo motivo. O corte e do servidor (`--radioteste`) e o fio e da `--radiovivo`. Ver RoboDeRadio.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagradio") >= 0)
		{
			AddChild(new RoboDeRadio { Name = "RoboDeRadio" });
			return;
		}

		// ============================ ESTA BANCADA VIVE ANTES DO MUNDO ============================
		// `--diagslot` dirige a TELA DE SELECAO -- criar, apagar, relogar. As outras bancadas sao
		// registradas em `AoEntrarNoMundo`, e la ela nunca rodaria: quando aquele metodo e chamado, a
		// tela de selecao ja passou. Foi exatamente o que aconteceu na primeira tentativa (nenhuma
		// linha de log). Aqui, junto das que tambem nao precisam de mundo.
		//
		// NAO montar o login: quem conecta e o robo, com conta e senha proprias.
		// =========================================================================================
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagslot") >= 0)
		{
			AddChild(new RoboDeSlot { Name = "RoboDeSlot" });
			return;
		}

		// `--diagapagar` mede a TELA de apagar (a caixa de confirmacao): onde ela para na tela, o que
		// ela desenha por cima do que, e se a trava do nome e trava ou enfeite. Vive aqui pelo mesmo
		// motivo da `--diagslot` -- a tela que ela dirige some quando o mundo comeca.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagapagar") >= 0)
		{
			AddChild(new RoboDaTelaDeApagar { Name = "RoboDaTelaDeApagar" });
			return;
		}

		// `--diagfilho` (2026-10-17): a PERGUNTA DO BEBE na selecao e a CRIACAO DO FILHO, apertadas como o dedo do jogador aperta,
		// com foto. Vive aqui pelo motivo da `--diagapagar`: as telas que ele dirige somem quando o mundo comeca. Ver RoboDoFilho.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagfilho") >= 0)
		{
			AddChild(new RoboDoFilho { Name = "RoboDoFilho" });
			return;
		}

		// `--diagki`: a METADE VIVA da bancada do sistema de ki -- conta nova pelo fio, tecnica
		// montada por verbo de rede, o cliente MENTINDO e o relogin. Anda junto do `--kideponta` do
		// servidor, que mede a outra metade e deixa o boneco de pe.
		//
		// AQUI EM CIMA, com a `--diagslot`, e pelo mesmo motivo dela mais um proprio: ela RELOGA, e
		// entrar pelo caminho normal montaria um `World` novo a cada volta. Ver `RoboDeKi`.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagki") >= 0)
		{
			AddChild(new RoboDeKi { Name = "RoboDeKi" });
			return;
		}

		// `--diagmutante` (2026-10-19): o FROST DEMON MUTANTE da criacao ao mundo -- a vaga com a classe, a etapa das formas com sete
		// corpos, o C duplo e o X pelo teclado, a cena vermelha do descontrole, a aura do ki travado e o `Icer Form Settings`, com foto.
		// Nasce aqui em cima, como a `--diagfilho`, mas SEM o `return`: ele passa pelas telas de producao deste `Boot` (o login montado
		// logo abaixo, a selecao, a criacao) e continua no mundo que elas abrem. Ver RoboDoMutante.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagmutante") >= 0)
			AddChild(new RoboDoMutante { Name = "RoboDoMutante" });

		// `--diagtelacinza` (2026-10-23): a RECUSA DA CRIACAO -- o nome de um morador do mundo, o erro do servidor, a criacao do filho
		// desistida -- reabre a criacao com o motivo, e o nome trocado entra no mundo; `--emingles`, o mesmo em ingles. Como a
		// `--diagmutante`, SEM o `return`: passa pelas telas de producao deste `Boot`. Ver RoboDaTelaCinza.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagtelacinza") >= 0)
			AddChild(new RoboDaTelaCinza { Name = "RoboDaTelaCinza" });

		// AS OPCOES ANTES DA PRIMEIRA TELA. A ordem importa em duas pontas: os botoes do lobby
		// procuram a `PauseMenu.Instancia` na hora de montar, e a `PauseMenu` pergunta pela
		// `TelaDeTeclas.Instancia` pra decidir se o botao de teclas fica vivo.
		AddChild(_teclas = new TelaDeTeclas { Name = "Teclas" });
		_pause = new PauseMenu { Name = "Pause" };
		_pause.Desconectar += VoltarAoLogin;
		AddChild(_pause);

		// A TELA DE CARREGAMENTO ANTES DA PRIMEIRA TELA -- ver o campo `_carga`. Ela precisa existir
		// antes do clique que fecha a criacao, e nao depois do mundo que ela deveria cobrir.
		AddChild(_carga = new TelaDeCarregamento { Name = "Carregando" });

		MontarLogin();

		// ============================ O AQUECIMENTO COMECA COM O LOBBY ============================
		// Daqui pra frente o jogador digita conta, senha e passa por oito paginas de criacao -- sao
		// segundos em que a maquina nao esta fazendo nada. Ver `Aquecimento`: o tileset (~630 ms), os
		// shaders do mundo e as chapas do HUD sao carregados numa thread de fundo AGORA, pra que o
		// `World._Ready` os encontre prontos em vez de paga-los na cara do jogador.
		//
		// Depois do `MontarLogin` de proposito: a tela do jogador aparece primeiro, e so entao a
		// maquina vai trabalhar por baixo dela.
		// ==========================================================================================
		//
		// `--semaquecimento` e o irmao do `--semcobertura`: ele desliga o pre-carregamento pra que a
		// bancada possa medir o ANTES e o DEPOIS no mesmo binario, sem apagar arquivo nenhum. Ver
		// `RoboDeCarga` -- e ele que responde quantos dos ~1,4 s o aquecimento tirou da frente.
		//
		// `--semensaio` e o mais novo dos tres, e o mais estreito: os recursos carregam como sempre e so o
		// ENSAIO dos efeitos de ki nao roda -- o jogo de antes dele, em que o primeiro tiro que acertava
		// compilava os shaders na hora. Liga o defeito de bancada `Aquecimento.SemEnsaioDeTeste`, que a
		// `--diagestouro` desliga de volta no `finally` dela. Ver `RoboDoPrimeiroEstouro`.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--semensaio") >= 0)
		{
			Aquecimento.SemEnsaioDeTeste = true;
			GD.Print("[aquece] SEM O ENSAIO dos efeitos de ki, por --semensaio (o defeito injetado da --diagestouro)");
		}

		// `--semensaiodacena` e o irmao dele pra CINEMATICA de transformacao, e mais estreito ainda: o resto do
		// aquecimento roda inteiro, e so as folhas e o ensaio da cena ficam de fora -- o jogo de antes, em que o
		// quadro da primeira transformacao com cena de cada processo travava a tela. Liga o defeito de bancada
		// `Aquecimento.SemEnsaioDaCenaDeTeste`, que a `--diagestouro --temas` desliga de volta no `finally` dela.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--semensaiodacena") >= 0)
		{
			Aquecimento.SemEnsaioDaCenaDeTeste = true;
			GD.Print("[aquece] SEM O ENSAIO DA CINEMATICA, por --semensaiodacena (o defeito injetado da --diagestouro --temas)");
		}

		// `--semadiantaracena` e o terceiro da familia, e o da cena DEPOIS de nascer: o aquecimento roda inteiro, com o
		// ensaio, e so fica de fora o que a cinematica usa do segundo quadro em diante -- a cratera, a fumaca e os
		// sons dos beats, e o penteado da forma. Liga o defeito de bancada `Aquecimento.SemAdiantarACenaDeTeste`, que
		// a `--diagestouro --temas` desliga de volta no `finally` dela.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--semadiantaracena") >= 0)
		{
			Aquecimento.SemAdiantarACenaDeTeste = true;
			GD.Print("[aquece] SEM ADIANTAR O QUE A CINEMATICA USA, por --semadiantaracena (o defeito injetado da --diagestouro --temas)");
		}

		// `--semensaiodoborrao` e o do BORRAO do rastro (a investida, a corrida): o aquecimento roda inteiro, menos o
		// shader dele na fila de carga e o ato que o desenha no lobby -- o jogo de antes, em que o primeiro borrao do
		// processo lia o `Borrao.gdshader` do disco e o compilava no meio da luta. Liga o defeito de bancada
		// `Aquecimento.SemEnsaioDoBorraoDeTeste`, que a `--diagestouro --pecas` desliga de volta no `finally` dela.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--semensaiodoborrao") >= 0)
		{
			Aquecimento.SemEnsaioDoBorraoDeTeste = true;
			GD.Print("[aquece] SEM O SHADER E SEM O ENSAIO DO BORRAO, por --semensaiodoborrao (o defeito injetado da --diagestouro --pecas)");
		}

		// `--semensaiodamiragem` e o da MIRAGEM do Zanzoken (o vulto de quem tem a Afterimage): o aquecimento roda inteiro,
		// menos o shader dela na fila de carga e o ato que a desenha no lobby -- o jogo de antes, em que a primeira miragem
		// do processo lia o `Zanzoken.gdshader` do disco e o compilava no meio da luta. Liga o defeito de bancada
		// `Aquecimento.SemEnsaioDaMiragemDeTeste`, que a `--diagestouro --pecas` desliga de volta no `finally` dela.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--semensaiodamiragem") >= 0)
		{
			Aquecimento.SemEnsaioDaMiragemDeTeste = true;
			GD.Print("[aquece] SEM O SHADER E SEM O ENSAIO DA MIRAGEM, por --semensaiodamiragem (o defeito injetado da --diagestouro --pecas)");
		}

		// `--semensaiodosraios` e o quarto da familia, e o dos RAIOS DA FORMA: o aquecimento roda inteiro, menos os dois
		// atos que desenham no lobby um raio de corpo e os feixes de chao -- o jogo de antes, em que a pipeline do
		// `RaioDaForma.gdshader` era montada no quadro em que cada um aparecia pela primeira vez. Liga o defeito de
		// bancada `Aquecimento.SemEnsaioDosRaiosDeTeste`, que a `--diagestouro --temas` desliga de volta no `finally` dela.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--semensaiodosraios") >= 0)
		{
			Aquecimento.SemEnsaioDosRaiosDeTeste = true;
			GD.Print("[aquece] SEM O ENSAIO DOS RAIOS DA FORMA, por --semensaiodosraios (o defeito injetado da --diagestouro --temas)");
		}

		// `--estrelacomluz` e o do LADO ESCURO do palco do ensaio: a estrela do embate volta a nascer la com a luz de ki
		// dela, que so existe quando o mundo esta escuro -- o jogo de antes, em que o ensaio que caia numa noite ou
		// numa tempestade deixava de montar as pipelines "de dia" dos atos seguintes. Liga o defeito de bancada
		// `Aquecimento.EstrelaComLuzDeTeste`, que a `--diagestouro --temas` desliga de volta no `finally` dela.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--estrelacomluz") >= 0)
		{
			Aquecimento.EstrelaComLuzDeTeste = true;
			GD.Print("[aquece] A ESTRELA DO ENSAIO COM LUZ PROPRIA, por --estrelacomluz (o defeito injetado da --diagestouro --temas)");
		}

		// `--semensaiodorelampago`, `--semensaiodachuva` e `--semensaiodocorpo` sao os tres dos PRIMEIROS DESENHOS que o
		// ensaio nao fazia: cada um tira do aquecimento so o ato dele -- o risco do raio, a chuva, o boneco debaixo de uma
		// luz -- e devolve o jogo de antes, em que a pipeline de cada um era montada no quadro do primeiro uso. Ligam os
		// defeitos de bancada `Aquecimento.SemEnsaioDoRelampagoDeTeste`, `SemEnsaioDaChuvaDeTeste` e
		// `SemEnsaioDoCorpoDeTeste`, que a `--diagestouro` desliga de volta no `finally` dela.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--semensaiodorelampago") >= 0)
		{
			Aquecimento.SemEnsaioDoRelampagoDeTeste = true;
			GD.Print("[aquece] SEM O ENSAIO DO RELAMPAGO, por --semensaiodorelampago (o defeito injetado da --diagestouro --temas)");
		}
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--semensaiodachuva") >= 0)
		{
			Aquecimento.SemEnsaioDaChuvaDeTeste = true;
			GD.Print("[aquece] SEM O ENSAIO DA CHUVA, por --semensaiodachuva (o defeito injetado da --diagestouro --temas --ceu)");
		}
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--semensaiodocorpo") >= 0)
		{
			Aquecimento.SemEnsaioDoCorpoDeTeste = true;
			GD.Print("[aquece] SEM O ENSAIO DO CORPO, por --semensaiodocorpo (o defeito injetado da --diagestouro)");
		}

		// `--semensaiodagota`, `--semensaiodanevoa`, `--semensaiodanebulosa`, `--semensaiodoembate` e `--semensaiodoplaneta`
		// sao os cinco dos PRIMEIROS USOS AVULSOS -- a gota do transe, a nevoa de altitude, a nebulosa do Ultra Instinto, a
		// tela do embate, e o planeta visto do espaco com o estouro dele: cada um tira do aquecimento so o ato dele (e, dos
		// que o jogo lia do disco na hora, o shader da fila de carga) e devolve o jogo de antes, em que o shader era
		// compilado e a pipeline montada no quadro do primeiro uso. Ligam os defeitos de bancada
		// `Aquecimento.SemEnsaioDaGotaDeTeste`, `SemEnsaioDaNevoaDeTeste`, `SemEnsaioDaNebulosaDeTeste`,
		// `SemEnsaioDoEmbateDeTeste` e `SemEnsaioDoPlanetaDeTeste`, que a `--diagestouro --avulsos` desliga de volta no
		// `finally` dela.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--semensaiodagota") >= 0)
		{
			Aquecimento.SemEnsaioDaGotaDeTeste = true;
			GD.Print("[aquece] SEM O SHADER E SEM O ENSAIO DA GOTA, por --semensaiodagota (o defeito injetado da --diagestouro --avulsos)");
		}
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--semensaiodanevoa") >= 0)
		{
			Aquecimento.SemEnsaioDaNevoaDeTeste = true;
			GD.Print("[aquece] SEM O SHADER E SEM O ENSAIO DA NEVOA DE ALTITUDE, por --semensaiodanevoa (o defeito injetado da --diagestouro --avulsos)");
		}
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--semensaiodanebulosa") >= 0)
		{
			Aquecimento.SemEnsaioDaNebulosaDeTeste = true;
			GD.Print("[aquece] SEM O ENSAIO DA NEBULOSA, por --semensaiodanebulosa (o defeito injetado da --diagestouro --avulsos)");
		}
		// (v0.3.0, adendo 13) `--semensaiodachamadivina`: o mesmo, pra chama das formas divinas (`Aquecimento.AtosDaChamaDivina`).
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--semensaiodachamadivina") >= 0)
		{
			Aquecimento.SemEnsaioDaChamaDivinaDeTeste = true;
			GD.Print("[aquece] SEM O ENSAIO DA CHAMA DIVINA, por --semensaiodachamadivina (o defeito injetado da --diagestouro --avulsos)");
		}
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--semensaiodoembate") >= 0)
		{
			Aquecimento.SemEnsaioDoEmbateDeTeste = true;
			GD.Print("[aquece] SEM O ENSAIO DA TELA DO EMBATE, por --semensaiodoembate (o defeito injetado da --diagestouro --avulsos)");
		}
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--semensaiodoplaneta") >= 0)
		{
			Aquecimento.SemEnsaioDoPlanetaDeTeste = true;
			GD.Print("[aquece] SEM OS SHADERS E SEM O ENSAIO DO PLANETA, por --semensaiodoplaneta (o defeito injetado da --diagestouro --avulsos)");
		}

		// `--semsegurarossons` e o dos SONS DE EFEITO, e nao e do aquecimento so: liga o defeito de bancada
		// `SonsPresos.SemSegurarDeTeste`, que a `--diagestouro --sons` desliga de volta no `finally` dela. Fica aqui
		// porque tem que valer ANTES de o aquecimento nascer -- ver `RoboDoPrimeiroEstouro.Sons.cs`.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--semsegurarossons") >= 0)
		{
			SonsPresos.SemSegurarDeTeste = true;
			GD.Print("[aquece] SEM SEGURAR OS SONS DE EFEITO, por --semsegurarossons (o defeito injetado da --diagestouro --sons)");
		}

		// `--semsegurarosscripts` e o dos SCRIPTS DE NODE: liga o defeito de bancada `Aquecimento.SemSegurarOsScriptsDeTeste`,
		// que a `--diagestouro --scripts` desliga de volta no `finally` dela -- o jogo de antes, em que o motor carregava de
		// novo o script de uma classe C# a cada nascimento sem outra instancia viva. Ver `RoboDoPrimeiroEstouro.Scripts.cs`.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--semsegurarosscripts") >= 0)
		{
			Aquecimento.SemSegurarOsScriptsDeTeste = true;
			GD.Print("[aquece] SEM SEGURAR OS SCRIPTS DE NODE, por --semsegurarosscripts (o defeito injetado da --diagestouro --scripts)");
		}

		if (Array.IndexOf(OS.GetCmdlineArgs(), "--semaquecimento") < 0)
			AddChild(_aquece = new Aquecimento { Name = "Aquecimento" });
		else GD.Print("[aquece] DESLIGADO por --semaquecimento (medindo o processo frio)");

		// MUSICA DESDE A PRIMEIRA TELA: no BYOND a criacao de personagem tinha trilha, e e
		// ela que volta toda vez que o menu de pause abre.
		AudioDirector.Instance?.Musica(Trilha.Menu(), AudioDirector.Camada.Menu, "tela de login montada");

		if (GameClient.Instance is { } cli)
		{
			cli.SlotsRecebidos += AoReceberSlots;
			cli.Joined += (_, _, _, _) => AoEntrarNoMundo();
			cli.Rejected += motivo =>
			{
				// ============================ A COBERTURA TEM QUE CAIR NA RECUSA ============================
				// Ela sobe no clique e so desce quando o mundo foi desenhado (ver `CobrirEntrada`). Se o
				// servidor RECUSA -- nome invalido, banimento, slot ocupado --, esse mundo nunca vem, e sem
				// esta linha o jogador ficaria olhando "carregando..." pra sempre com o motivo da recusa
				// escrito atras da cobertura, onde ninguem le.
				//
				// Continua sendo saida por FATO e nao por relogio: o fato aqui e a resposta do servidor
				// dizendo que nao vai haver entrada. (Pra queda de conexao no meio da espera nao ha evento
				// pra ouvir; o ESC continua alcancando o menu de pausa, que vive ACIMA desta camada.)
				// =========================================================================================
				_carga?.Soltar();
				_status.Text = $"recusado: {motivo}";
				// (2026-10-23) ...E A RECUSA DA CRIACAO REABRE A CRIACAO, com o motivo: o rotulo acima e o do login, escondido desde a lista
				// de vagas -- era a "tela cinza". Ver `Boot.RecusaDaCriacao.cs`.
				ReabrirACriacaoRecusada(motivo);
				// (2026-10-24) ...e a do "Jogar" fica escrita na selecao, que e a tela que sobra embaixo da cobertura.
				MostrarARecusaDoJogar(motivo);
			};

			// A QUEDA DE CONEXAO NAO TEM ASSINANTE AQUI: o `_Process` do `Boot` pergunta ao cliente, a cada
			// quadro, se ha uma queda pendente -- na tela de login, sob a tela de carregamento, na selecao ou
			// dentro do mundo. Ver `Boot.Queda.cs`.
		}

		// `--lobbyteste <s>`: o robo fica <s> segundos no lobby antes de discar -- o login de GENTE. O `--host`
		// cru entra em milissegundos e fecha o aquecimento no `Concluir`; quem digita conta e senha da a ele
		// os quadros do lobby, e sao dois caminhos diferentes do mesmo codigo (ver `Aquecimento`, o ensaio).
		// O temporizador e da arvore e de um tiro so: nao ha o que desassinar.
		if (double.TryParse(Arg(OS.GetCmdlineArgs(), "--lobbyteste"), System.Globalization.NumberStyles.Float,
							System.Globalization.CultureInfo.InvariantCulture, out double noLobby) && noLobby > 0)
			GetTree().CreateTimer(noLobby).Timeout += AutoConectar;
		else AutoConectar();

		// `--diagestouro`: O PRIMEIRO ESTOURO DE KI DO PROCESSO, cronometrado quadro a quadro. O primeiro
		// tiro que acertava travava a tela (0,33 s + 0,08 s): os shaders do efeito eram compilados na hora.
		// A bancada dispara bolas de producao num alvo e cobra que o quadro do primeiro estouro custe um
		// quadro normal. NASCE AQUI, NO LOBBY, e nao com o mundo: a rodada `--semensaio` liga o defeito
		// (`Aquecimento.SemEnsaioDeTeste`) antes de o aquecimento chegar a hora do ensaio, e os quadros do
		// lobby entram no relatorio -- e pra la que o custo foi. Precisa de `--host` e de JANELA (no
		// headless nao ha desenho, e a travada nao existe). Ver RoboDoPrimeiroEstouro.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagestouro") >= 0)
			AddChild(new RoboDoPrimeiroEstouro { Name = "RoboDoPrimeiroEstouro" });

		// ============================ `--diagopcoes`: A BANCADA QUE NASCE **DEPOIS** DO LOBBY ============================
		// Ela e a unica que entra aqui embaixo, e nao la em cima com as outras, e o motivo e o
		// pedido dela: as outras bancadas SUBSTITUEM a tela de login (`return` antes do
		// `MontarLogin`), e esta precisa medir a tela de login DE VERDADE -- os botoes que o `Boot`
		// acabou de pendurar, a `PauseMenu` que ele acabou de criar, a trilha que ele acabou de
		// pedir. Nascer no lugar do lobby seria testar um lobby que nao e o do jogador.
		// ==========================================================================================
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagopcoes") >= 0)
			AddChild(new RoboDeOpcoes { Name = "RoboDeOpcoes" });

		// --diagsaida --saidalobby <s>: o robo de saida NO LOBBY, sem entrar no jogo -- o cenario dos tres
		// travamentos do dono (X apertado durante o `[aquece]`). O mesmo robo do jogo, so que nasce aqui.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--saidalobby") >= 0 && GetNodeOrNull("RoboDeSaida") == null)
			AddChild(new RoboDeSaida { Name = "RoboDeSaida" });

		// --diagbotoes (2026-11-01, o pedido 215): O BOTAO NOVO NA TELA -- o paralelogramo azul em degrade, o amarelo do destaque e o cinza do
		// desligado, medidos no pixel numa amostra do tema (foto `botoes-1-amostra`). Ver RoboDosBotoes.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagbotoes") >= 0)
			AddChild(new RoboDosBotoes { Name = "RoboDosBotoes" });
		// --diagipecustos (2026-11-01, os pedidos 212 e 213): as FOTOS do mesmo IP recusado (a cura, a fusao e o revive no irmao de conexao) e
		// dos custos do Outro Mundo (o cartao da aba Admin e a mesa do Enma com o preco novo). Ver RoboDoIpEDosCustos.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagipecustos") >= 0)
			AddChild(new RoboDoIpEDosCustos { Name = "RoboDoIpEDosCustos" });
		// `--diagmarcavel`: O PIXEL ATRAS DO TEXTO DOS CONTROLES MARCAVEIS -- o defeito que o dono
		// relatou como *"todos os botoes de checkmark ... ao selecionar e por o mouse em cima, o
		// texto fica bugado"*. Vizinha da `--diagopcoes` e pela MESMA razao dela, que aqui e ainda
		// mais forte: a caixa da foto do dono ("usar o microfone") mora na `PauseMenu` que o `Boot`
		// acabou de pendurar. Uma bancada que montasse a propria tela concordaria consigo mesma.
		// Ver RoboDoMarcavel.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagmarcavel") >= 0)
			AddChild(new RoboDoMarcavel { Name = "RoboDoMarcavel" });

		// `--diaglingua`: A LINGUA DO JOGO (2026-10-22). Vizinha da `--diagopcoes` e pelo mesmo motivo: o seletor
		// "Idioma / Language" mora na `PauseMenu` que o `Boot` acabou de pendurar, e o robo o aperta pelo botao "Opções"
		// do lobby; depois o `--lobbyteste` disca e ele olha o mundo e o chat. Ver RoboDaLingua.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diaglingua") >= 0)
			AddChild(new RoboDaLingua { Name = "RoboDaLingua" });

		// `--diagcarga`: A ENTRADA NO MUNDO, CRONOMETRADA NA TELA. Vizinha da `--diagopcoes` e pelo
		// mesmo motivo dela: ela mede o lobby DE VERDADE -- o botao "Hospedar", o "Criar personagem"
		// do slot vazio, as oito paginas do assistente e o "Entrar no mundo" que zera o cronometro.
		// Nascer no lugar do lobby seria medir um lobby que nao e o do jogador. Ver RoboDeCarga.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagcarga") >= 0)
			AddChild(new RoboDeCarga { Name = "RoboDeCarga" });

		// A ABERTURA DO JOGO: o titulo cai na tela como no trailer, sobe pro alto e o menu aparece -- so numa partida
		// aberta por GENTE. Por ultimo, porque a decisao olha os robos que nasceram aqui em cima. Ver `Boot.Abertura.cs`.
		AbrirComOTitulo();
	}

	/// <summary>
	/// O X DA JANELA (e o Alt+F4) SAO O MESMO GESTO QUE "Sair do jogo".
	///
	/// Nao havia handler nenhum de fechar janela no projeto: os dois so matavam o processo, sem
	/// gravar o servidor local e sem avisar o servidor remoto. Aqui eles entram no MESMO caminho do
	/// botao -- ver `Saida.Encerrar`, que termina em `Quit()` de qualquer jeito.
	/// </summary>
	public override void _Notification(int what)
	{
		if (what == NotificationWMCloseRequest) Saida.Encerrar(GetTree(), "o X da janela");
	}

	// =====================================================================
	// TELA 1 -- LOGIN
	// =====================================================================
	/// <summary>
	/// ESTE PROCESSO E UMA SESSAO DE JOGADOR? Verdadeiro a partir do instante em que a tela de login
	/// e montada.
	///
	/// ============================ ELA EXISTE POR CAUSA DO X DA JANELA ============================
	/// O fechamento da janela passou a GRAVAR o servidor local antes de sair (ver `Saida.Encerrar`),
	/// e isso e certo pro jogo e **errado pras bancadas**: quase toda bancada deste projeto `return`
	/// antes desta funcao e mexe no mundo em memoria de proposito (corpos forjados, planetas mortos,
	/// cargos de mentira). Um X apertado no meio de uma delas gravaria esse estado por cima do mundo
	/// do dono.
	///
	/// A pergunta certa nao e "sou uma bancada?" -- isso seria adivinhar por prefixo de argumento --,
	/// e sim **"alguem chegou a jogar aqui?"**. Se a tela de login nunca apareceu, nao ha jogador, e
	/// nao ha nada de jogador pra salvar. A `--diagopcoes` e a unica bancada que nasce DEPOIS do
	/// login, e por isso ela atravessa o caminho de producao inteiro -- que e o que uma bancada de
	/// saida limpa tem que fazer.
	/// ==========================================================================================
	/// </summary>
	public static bool SessaoDeJogador { get; private set; }

	private void MontarLogin()
	{
		SessaoDeJogador = true;

		var camada = new CanvasLayer { Name = "LoginUI" };
		AddChild(camada);

		// FUNDO: sem ele a tela de login e texto solto sobre o cinza do motor, que e a cara
		// de projeto inacabado. Uma cor chapada da paleta ja muda tudo.
		var fundo = new ColorRect
		{
			Color = Tema.Fundo,
			AnchorRight = 1, AnchorBottom = 1,
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		camada.AddChild(fundo);
		MostrarAVersao(camada);   // o selo "v0.1.0" na quina de baixo (por baixo do formulario) -- ver Boot.Versao.cs

		// O TITULO DO JOGO FICA NO ALTO DA TELA, E O MENU SE CENTRA NO QUE SOBRA: o `AnchorTop` e a faixa do titulo.
		var centro = new CenterContainer
		{
			AnchorTop = TituloDoJogo.FaixaDoTopo,
			AnchorRight = 1, AnchorBottom = 1,
			GrowHorizontal = Control.GrowDirection.Both,
			GrowVertical = Control.GrowDirection.Both,
		};
		Tema.Aplicar(centro);
		camada.AddChild(centro);
		_painel = centro;

		// (o titulo some e volta COM o formulario -- quem esconde o `_painel` e a selecao chegando --: ver `TituloDoJogo`)
		TituloDoJogo tituloDoAlto = _tituloDoMenu = new TituloDoJogo();
		camada.AddChild(tituloDoAlto);
		centro.VisibilityChanged += () => tituloDoAlto.Visible = centro.Visible;

		var colunas = new HBoxContainer();
		colunas.AddThemeConstantOverride("separation", 20);
		centro.AddChild(colunas);

		// --- formulario ---
		// (o nome do jogo nao e mais escrito aqui dentro: e o logo do alto da tela)
		PanelContainer moldura = Tema.Painel1(20);
		colunas.AddChild(moldura);
		var caixa = new VBoxContainer { CustomMinimumSize = new Vector2(320, 0) };
		caixa.AddThemeConstantOverride("separation", 7);
		moldura.AddChild(caixa);

		caixa.AddChild(Tema.Rotulo("Servidor"));
		_host = new LineEdit { Text = "127.0.0.1" };
		caixa.AddChild(_host);

		caixa.AddChild(Tema.Rotulo("Conta"));
		_conta = new LineEdit { MaxLength = 24, PlaceholderText = "seu perfil neste servidor" };
		caixa.AddChild(_conta);

		caixa.AddChild(Tema.Rotulo("Senha"));
		_senha = new LineEdit { Secret = true, MaxLength = 64 };
		caixa.AddChild(_senha);

		// Lembrar a SENHA e escolha separada de lembrar servidor+conta, porque so ela e
		// segredo: o arquivo de perfis fica em texto na pasta de dados do jogo.
		_lembrar = new CheckBox { Text = "lembrar a senha nesta maquina" };
		caixa.AddChild(_lembrar);

		var entrar = new Button { Text = "Entrar" };
		entrar.Pressed += Entrar;
		caixa.AddChild(entrar);

		// HOSPEDAR: sobe o servidor DENTRO deste processo e entra nele. E o mesmo servidor do
		// modo dedicado -- quem hospeda joga normalmente e os amigos conectam no IP dele.
		var hospedar = new Button { Text = "Hospedar partida (servidor local)" };
		// (v0.3.0) ...e PERGUNTA, antes, como as racas funcionam neste servidor -- ver `Boot.ModoDeRacas.cs`.
		hospedar.Pressed += PerguntarOModoEHospedar;
		caixa.AddChild(hospedar);

		// OPCOES E SAIR, a primeira das tres telas do lobby a receber a dupla. Ver `BotoesDoLobby`
		// pra por que ela e uma peca compartilhada e nao um botao aqui.
		caixa.AddChild(BotoesDoLobby.Montar(this));

		_status = new Label { Text = "", HorizontalAlignment = HorizontalAlignment.Center };
		caixa.AddChild(_status);

		// --- perfis salvos ---
		PanelContainer molduraLado = Tema.Painel1(16);
		colunas.AddChild(molduraLado);
		var lado = new VBoxContainer { CustomMinimumSize = new Vector2(260, 0) };
		lado.AddThemeConstantOverride("separation", 6);
		molduraLado.AddChild(lado);
		lado.AddChild(Tema.Rotulo("Servidores em que voce ja jogou"));

		_listaPerfis = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		var rolagem = new ScrollContainer
		{
			CustomMinimumSize = new Vector2(260, 240),
			HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
		};
		rolagem.AddChild(_listaPerfis);
		lado.AddChild(rolagem);

		RedesenharPerfis();
	}

	private void RedesenharPerfis()
	{
		foreach (Node n in _listaPerfis.GetChildren()) n.QueueFree();

		List<Perfil> perfis = Profiles.Carregar();
		if (perfis.Count == 0)
		{
			_listaPerfis.AddChild(new Label { Text = "  (nenhum ainda)" });
			return;
		}

		foreach (Perfil p in perfis)
		{
			var linha = new HBoxContainer();
			var b = new Button
			{
				Text = p.Rotulo,
				SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
				TooltipText = p.Senha.Length > 0 ? "senha lembrada" : "vai pedir a senha",
			};
			Perfil alvo = p;
			b.Pressed += () =>
			{
				_host.Text = alvo.Servidor;
				_conta.Text = alvo.Conta;
				_senha.Text = alvo.Senha;
				_lembrar.ButtonPressed = alvo.Senha.Length > 0;

				// PERFIL DE SERVIDOR PROPRIO: sobe o servidor antes de conectar. Sem isto o
				// jogador clica no proprio servidor e nao ha ninguem escutando.
				if (alvo.Hospedado) { PerguntarOModoEHospedar(); return; }

				if (alvo.Senha.Length > 0) Entrar();          // um clique so, como no Zomboid
				else _status.Text = "digite a senha";
			};
			linha.AddChild(b);

			var x = new Button { Text = "x", TooltipText = "esquecer este perfil" };
			x.Pressed += () => { Profiles.Esquecer(alvo); RedesenharPerfis(); };
			linha.AddChild(x);

			_listaPerfis.AddChild(linha);
		}
	}

	private void Hospedar()
	{
		if (Jandirus.Server.GameServer.Instance is not { } srv)
		{
			_status.Text = "servidor indisponivel";
			return;
		}

		// QUEM HOSPEDA E ADMIN, E SO ELE (dono, 2026-10-11: "faca o adm ser so pra quem clicou em
		// hospedar"). O `SubirComAnfitriao` sorteia a prova desta hospedagem, e o `GameClient` deste
		// processo a leva no aperto de mao -- nenhum endereco da admin a ninguem. Ver
		// `GameServer.Anfitriao.cs`. (Quem usa o `servidor.bat` nomeia o admin com `--admin <conta>`.)
		if (!srv.Running && !srv.SubirComAnfitriao(PortaDaRede()))
		{
			_status.Text = $"nao consegui abrir a porta {PortaDaRede()}";
			return;
		}

		_host.Text = "127.0.0.1";   // hospedar = jogar no proprio servidor
		_status.Text = "servidor no ar";
		_hospedando = true;
		Entrar();
	}

	/// <summary>Marcado quando esta entrada e num servidor que EU subi.</summary>
	private bool _hospedando;

	private void Entrar()
	{
		string conta = _conta.Text.Trim();
		string senha = _senha.Text;
		if (conta.Length < 2) { _status.Text = "escolha um nome de conta"; return; }
		if (senha.Length < 3) { _status.Text = "escolha uma senha de pelo menos 3 caracteres"; return; }

		_status.Text = "conectando...";
		Profiles.Lembrar(_host.Text.Trim(), conta, _lembrar.ButtonPressed ? senha : null, _hospedando);
		RedesenharPerfis();
		_hospedando = false;

		GameClient.Instance?.Conectar(_host.Text.Trim(), PortaDaRede(), conta, senha);
	}

	/// <summary>
	/// A PORTA DE REDE DESTE PROCESSO -- `--rede &lt;n&gt;`, e a constante quando ele nao vem.
	///
	/// ============================ ELA VALIA SO PRA METADE DO PROGRAMA ============================
	/// O `--rede` ja existia, mas so dentro do `AutoConectar` -- ou seja, so pras bancadas que entram
	/// sozinhas. Quem apertava "Entrar" na tela discava a constante na marra, e a promessa escrita la
	/// embaixo ("um so numero pro servidor e pro cliente") nao valia pro caminho que o jogador usa.
	///
	/// Isso doia justamente onde nao da pra ver: duas bancadas na mesma maquina -- ou uma bancada ao
	/// lado do servidor de outra pessoa -- esbarravam uma na outra em silencio. A segunda nao dava
	/// erro nenhum; ela entrava calada no mundo da primeira, e media o mundo errado.
	/// ==============================================================================================
	/// </summary>
	private static int PortaDaRede()
	{
		string[] args = OS.GetCmdlineArgs();
		int i = Array.IndexOf(args, "--rede");
		return i >= 0 && i + 1 < args.Length && int.TryParse(args[i + 1], out int p) && p > 0
			 ? p : Jandirus.Net.Protocol.DefaultPort;
	}

	// =====================================================================
	// TELA 2 -- SELECAO DE PERSONAGEM
	// =====================================================================
	private void AoReceberSlots(List<Jandirus.Net.SlotInfo> slots)
	{
		// ============================ O AQUECIMENTO FECHA AQUI, E NAO PODE FECHAR DEPOIS ============================
		// Daqui pra frente TUDO que a tela mostra come dos arquivos que o `Aquecimento` esta puxando:
		// a lista de slots desenha um `CharacterVisual` por personagem (corpo, cabelo, roupa, o shader
		// `Personagem`), e o `AutoEscolher` logo abaixo vai direto pro mundo.
		//
		// Enquanto houver carga em thread NO AR, um `ResourceLoader.Load` do mesmo arquivo TRAVA a
		// thread principal -- medido, 240 s de log mudo. Ver `Aquecimento.Concluir`: ele espera o que
		// faltar (nada, no caso normal) e deixa o campo limpo pra todo mundo.
		// =============================================================================================================
		Aquecimento.Concluir();

		// A VOLTA DA REENCARNACAO (v0.3.0) vale pra UMA lista de slots: a primeira que chega depois da despedida.
		int? vagaDoRenascer = _criarNoSlot;
		_criarNoSlot = null;

		if (_auto) { _anuncioDaCriacao = ""; AutoEscolher(slots); return; }

		_painel.Visible = false;
		_slotsAtuais = slots;

		if (_selecao == null)
		{
			_selecao = new CharacterSelect { Name = "Selecao" };
			_selecao.Jogar += slot =>
			{
				// ============================ O LOGIN TEM A MESMA DOENCA DA CRIACAO ============================
				// O dono falou da criacao, mas medimos as duas: entrar com personagem que JA EXISTE custa
				// ~1,1 s, o mesmo tanto. A diferenca era so o que ficava congelado na tela -- a criacao se
				// esconde sozinha (`CreationScreen.Confirmar`) e deixava o fundo chapado; a selecao NAO se
				// esconde, e o jogador ficava olhando a propria lista de personagens travada, clicavel.
				//
				// A cobertura resolve os dois casos pelo mesmo caminho, e o `Levantar` ainda bloqueia o
				// clique repetido: a lista congelada aceitava outro "Jogar" em cima do primeiro.
				// ==============================================================================================
				CobrirEntrada(slot >= 0 && slot < _slotsAtuais.Count ? _slotsAtuais[slot].Nome : "");
				GameClient.Instance?.PedirSlot(slot);
			};
			_selecao.Criar += AbrirCriacao;
			_selecao.CriarComoFilho += AbrirCriacaoComoFilho;   // (2026-10-17) ver `CharacterSelect.PerguntarSeNasceDoBebe`
			_selecao.Sair += () =>
			{
				GameClient.Instance?.Desconectar();
				_selecao?.QueueFree();
				_selecao = null;
				_criacao?.QueueFree();
				_criacao = null;
				_painel.Visible = true;
				_status.Text = "";
			};
			AddChild(_selecao);
		}
		// (2026-10-17) O BEBE A CAMINHO veio junto com a lista: e o "Criar personagem" que pergunta por ele.
		_selecao.Bebe = GameClient.Instance?.BebeACaminho;
		_selecao.Mostrar(slots);
		// (2026-10-23) ...MAS NAO POR CIMA DA CRIACAO ABERTA: a lista que vem junto de uma recusa da criacao (o bebe que ja nasceu, o
		// erro do servidor) se atualiza por baixo dela. Ver `Boot.RecusaDaCriacao.cs`.
		_selecao.Visible = !CriacaoNaFrente();

		// O PERSONAGEM QUE REENCARNOU NAO PASSA PELA SELECAO: a criacao abre direto na vaga que ele deixou, com a frase do
		// Enma em cima -- o `Reincarnate()` do DM devolve o jogador ao painel de criacao (`Reincarnation.dm:43-49`).
		// (2026-10-17) Com um bebe a caminho, quem reencarna tambem ouve a pergunta -- e uma criacao como outra qualquer.
		if (vagaDoRenascer is int vaga && vaga >= 0 && vaga < slots.Count && !slots[vaga].Ocupado)
		{
			if (_selecao.Bebe is { } bebe) _selecao.PerguntarSeNasceDoBebe(vaga, bebe);
			else AbrirCriacao(vaga);
		}
		else _anuncioDaCriacao = "";

		// MONTA A CRIACAO AGORA, escondida. O jogador esta lendo a lista de slots -- e o
		// momento em que uns milissegundos nao custam nada. Ver CreationScreen.Reabrir().
		if (_criacao == null) CallDeferred(nameof(PrepararCriacao));
	}

	/// <summary>Monta a tela de criacao fora do caminho do clique.</summary>
	private void PrepararCriacao()
	{
		if (_criacao != null) return;
		_criacao = new CreationScreen { Name = "Criacao", Visible = false };
		_criacao.Pronto += (ficha, visual) =>
		{
			_status.Text = "criando personagem...";
			// O PEDIDO DO DONO, NA LINHA EXATA. A `CreationScreen.Confirmar` acabou de fazer
			// `Visible = false` e o que sobrava por baixo era o `ColorRect` de `Tema.Fundo` do
			// lobby -- a "tela azul do byond". A cobertura sobe no mesmo quadro do clique.
			CobrirEntrada(ficha.Name);
			GameClient.Instance?.CriarPersonagem(_slotAlvo, ficha, visual);
		};
		_criacao.Cancelado += () => { if (_selecao != null) _selecao.Visible = true; };
		AddChild(_criacao);
	}

	/// <summary>
	/// SOBE A COBERTURA no clique que manda o personagem pro mundo -- criacao ou login, os dois.
	///
	/// Uma porta so pros dois caminhos porque eles sao o MESMO caminho a partir do pacote: criar e
	/// entrar terminam no mesmo `JoinAccepted`, no mesmo `AoEntrarNoMundo` e no mesmo quadro caro.
	/// Cobrir so um deles seria consertar metade da mesma espera.
	///
	/// O NOME DO PERSONAGEM COMO TITULO, e nao o do planeta: neste instante ninguem sabe pra onde
	/// ele vai (a zona chega no `JoinAccepted`, que e o fim da espera), e escrever um destino
	/// adivinhado seria mentir na unica linha que o jogador tem pra ler. Na troca de mapa, onde o
	/// destino E sabido, a `Cobrir` continua escrevendo a zona.
	/// </summary>
	private void CobrirEntrada(string quem)
	{
		// ============================ `--semcobertura`: O DEFEITO DE ORIGEM, DE VOLTA ============================
		// Nao e uma opcao de jogo, e o interruptor de INJECAO da `--diagcarga` -- o mesmo arranjo do
		// `--semduro` na bancada da parede muda. Com ele, a entrada volta a ser exatamente o que o
		// dono descreveu, no MESMO binario: sem cobertura, o fundo chapado do lobby aparece sozinho.
		//
		// Ele existe porque uma bancada que so sabe ficar verde nao prova nada. Rodada com o defeito
		// na frente, ela TEM que ficar vermelha na conta "nenhum quadro de fundo chapado" -- senao
		// as contas da rodada boa sao decoracao.
		// ==========================================================================================
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--semcobertura") >= 0) return;

		_carga?.Levantar(quem.Trim().Length > 0 ? quem.Trim() : "entrando no mundo", "preparando o mundo...");
	}

	/// <summary>
	/// (2026-10-17) Slot vazio, NASCENDO DE UM BEBE: a mesma criacao, aberta no bebe -- a raca e as linhagens dos pais, zero anos. Ver
	/// `CreationScreen.ReabrirComoFilho`.
	/// </summary>
	private void AbrirCriacaoComoFilho(int slot, Jandirus.Core.Races.OfertaDeBebe bebe)
	{
		_slotAlvo = slot;
		if (_selecao != null) _selecao.Visible = false;
		PrepararCriacao();
		_criacao!.ReabrirComoFilho(bebe, _anuncioDaCriacao);
		_anuncioDaCriacao = "";
	}

	/// <summary>Slot vazio: a criacao roda JA CONECTADO, e sabe em qual slot vai cair.</summary>
	private void AbrirCriacao(int slot)
	{
		_slotAlvo = slot;
		if (_selecao != null) _selecao.Visible = false;

		// se o clique chegou antes do CallDeferred (conexao muito rapida), monta aqui mesmo
		PrepararCriacao();
		// (v0.3.0) A VAGA DO MODO DE RACAS ALEATORIAS chega com a raca sorteada (`SlotInfo.RacaSorteada`): a criacao abre com
		// ela, sem as etapas de mundo, raca e linhagem. Ver `GameServer.ModoDeRacas.cs`.
		Jandirus.Net.SlotInfo vaga = slot >= 0 && slot < _slotsAtuais.Count ? _slotsAtuais[slot] : default;
		// (2026-10-19) E A CLASSE DE FROST DEMON DA VAGA (`SlotInfo.ClasseDoFrost`): a etapa de formas abre com sete corpos pro Mutante.
		_criacao!.Reabrir(_anuncioDaCriacao, vaga.RacaSorteada ?? "", vaga.LinhagemSorteada ?? "", vaga.ClasseDoFrost ?? "");
		_anuncioDaCriacao = "";
	}

	// =====================================================================
	// TELA 3 -- MUNDO
	// =====================================================================
	/// <summary>
	/// O MUNDO CHEGOU -- e a tela de carregamento so sai depois que ele foi DESENHADO.
	///
	/// ============================ POR QUE HA UM ENVOLUCRO AQUI ============================
	/// O `MontarMundo` abaixo roda INTEIRO dentro do quadro em que o `JoinAccepted` chegou (ele e
	/// chamado de dentro do `GameClient._Process`), e o custo que o jogador enxerga nao esta nele --
	/// esta no DESENHO daquele quadro: montagem do cenario, compilacao de shader e as chapas do HUD.
	/// Medido: 480 ms num unico quadro. Por isso o `Soltar` espera o `frame_post_draw` em vez de
	/// devolver o controle aqui (ver `TelaDeCarregamento.Soltar`).
	///
	/// E o `finally` nao e enfeite: se a montagem estourar no meio, a cobertura TEM que cair. Uma
	/// excecao com a tela presa no ar deixaria o jogador olhando "carregando..." pra sempre, sem nem
	/// saber que algo quebrou -- e o `Joined` chega por callback de rede, onde ninguem ve o erro.
	/// ======================================================================================
	/// </summary>
	private void AoEntrarNoMundo()
	{
		// DE NOVO O FECHO, e nao e redundancia inutil: o `AoReceberSlots` cobre o caminho do lobby, e
		// esta linha cobre qualquer entrada que nao passe por ele (uma reconexao, um caminho novo).
		// No caso normal ela custa zero -- a fila ja esta vazia e o `Concluir` volta na hora.
		Aquecimento.Concluir();

		try { MontarMundo(); }
		finally { _carga?.Soltar(); }
	}

	private void MontarMundo()
	{
		_selecao?.QueueFree();
		_selecao = null;
		_criacao?.QueueFree();
		_criacao = null;
		if (_painel.GetParent() is { } pai) pai.QueueFree();   // some com a tela de login

		// O CHAT PRIMEIRO. As primeiras linhas de sistema saem durante o _Ready do World
		// ("bem-vindo", "voce chegou em X") -- montado depois, ele perderia justamente as
		// mensagens que explicam o que acabou de acontecer.
		AddChild(new Chat { Name = "Chat" });
		AddChild(new World { Name = "World" });
		AddChild(new Hud { Name = "Hud" });
		// O QUICK TIME EVENT DO EMBATE. Vive montado e invisivel: ele nasce de um pacote que chega
		// no meio de uma briga, e montar tela nessa hora e o jeito de perder o primeiro prazo.
		AddChild(new ClashQte { Name = "ClashQte" });
		// O anel do treino focado e a barra da respiracao. Nao cala atalho: o silencio e so do embate.
		AddChild(new TelaDoTreinoFocado { Name = "TreinoFocado" });
		AddChild(new MenuJogo { Name = "Menu" });
		// O CATALOGO DE CONSTRUCOES TAMBEM DO LADO DE CA. O servidor manda as OFERTAS (o que eu
		// posso comprar agora, com preco e motivo do nao), mas a mochila precisa de outra coisa: a
		// ficha de um item que eu JA TENHO -- nome, arte, descricao. Sem ela, uma maquina de
		// gravidade guardada seria um slot em branco.
		//
		// O arquivo ja viaja com o jogo, entao ler daqui nao expoe nada: ele e a lista do que
		// EXISTE, e nao a do que este personagem alcanca.
		const string cjObras = "res://Assets/Data/construcoes.json";
		if (Godot.FileAccess.FileExists(cjObras))
			Jandirus.Core.Items.CatalogoDeItens.Obras =
				Jandirus.Core.Tech.CatalogoDeObras.Parse(Godot.FileAccess.GetFileAsString(cjObras));

		// E O DE APARENCIA, PELO MESMO MOTIVO: a peca de roupa guardada na mochila e um item cuja ficha (nome e
		// arte) sai do `visual.json` -- ver `RoupaGuardada`. Sem ele a peca que eu tirei do corpo seria um slot
		// sem desenho. E o mesmo catalogo, ja lido uma vez, que veste os retratos (`VistosDeGente.Catalogo`).
		Jandirus.Core.Items.CatalogoDeItens.Visual ??= VistosDeGente.Catalogo;

		// A TECLA E: uma porta so pra tudo com que se pode mexer no mundo. Ver `MenuDeInteracao`.
		AddChild(new MenuDeInteracao { Name = "Interacao" });
		// A TECLA I: a mochila.
		AddChild(new TelaDeInventario { Name = "Inventario" });
		// A ARTE DA ARMADURA: abre sozinha depois de fabricar uma na aba Tech, ou pela acao da armadura crua na
		// mochila. Vive montada e invisivel. Ver `TelaDeArmadura`.
		AddChild(new TelaDeArmadura { Name = "Armadura" });
		// (2026-10-19) OS CORPOS DAS FORMAS DO FROST DEMON, re-escolhidos em jogo -- o `Icer_Form_Settings` do DM, aberto pelo verb da
		// aba Other. Vive montada e invisivel. Ver `TelaDeFormasDoFrost`.
		AddChild(new TelaDeFormasDoFrost { Name = "FormasDoFrost" });
		// (2026-12-18, o pedido 448) As seis paletas pertencem ao corpo do jogador que saiu do laboratorio.
		AddChild(new TelaDeCoresBio448 { Name = "CoresDoBio" });
		// (2026-12-20, o pedido 466) A criacao tem sua propria instancia, anterior a entrada no mundo.
		AddChild(new TelaDeCoresFrost466 { Name = "CoresDoFrost" });
		AddChild(new TelaDeCoresRoupa470 { Name = "CoresDasRoupas" });
		AddChild(new TelaDeCoresCorpo481 { Name = "CoresDoCorpo" });   // (2026-12-22, o pedido 481)
		// (2026-10-23) A TELA DO KAI KAI: os planetas conhecidos, aberta pela lista que o servidor manda ao verbo sem destino. Vive montada
		// e invisivel. Ver `TelaDoKaiKai`.
		AddChild(new TelaDoKaiKai { Name = "KaiKai" });
		// (2026-12-07, o pedido 312) A JANELA DE ESCOLHA DE UMA SKILL: o que o aperto nu da Telepathy (e das outras) mandava digitar no
		// chat, aberta pela escolha que o servidor manda. Vive montada e invisivel. Ver `TelaDeEscolha`.
		AddChild(new TelaDeEscolha { Name = "Escolha" });
		// (2026-10-27) A TELA DO ESTUDO: os minijogos da Research Station (o pedido 120), aberta pelo `S2C.Estudo`. Vive montada e
		// invisivel. Ver `TelaDoEstudo`.
		AddChild(new TelaDoEstudo { Name = "Estudo" });
		// A TECLA M: meditar normal ou mergulhar na propria mente. Ver `TelaDeMeditacao` -- ela vive
		// montada e invisivel, e e o `LocalPlayer` que a abre (a atividade e dele).
		AddChild(new TelaDeMeditacao { Name = "Meditacao" });
		AddChild(new TelaDeTreino { Name = "Treino" });
		// A SAIDA DA MEDITACAO PROFUNDA: a faixa do alto da tela, que so aparece dentro de uma mente.
		AddChild(new SaidaDaMente { Name = "SaidaDaMente" });
		// (2026-12-11, o pedido 373) O ANUNCIO DO ADMIN NO MEIO DA TELA: a frase vermelha, o video e o som do anuncio. Vive montado, com a
		// raiz apagada, e quem o acende e a fala do servidor no tom `Fala.AnuncioDoAdmin`. ANTES dos robos, la embaixo: no mesmo quadro ele
		// soma o tempo antes da vigia da `--diagadmin`. Ver `AnuncioNaTela` (no AvisoUrgenteNaTela.cs).
		AddChild(new AnuncioNaTela { Name = "AnuncioNaTela" });
		// A FAIXA DA MINERACAO: logo acima do chat, so enquanto o corpo minera (o verb "Minerar"). Ver `PainelDeMineracao`.
		AddChild(new PainelDeMineracao { Name = "Mineracao" });
		// (2026-10-18) A BARRA DO COMBUSTIVEL: o mesmo canto, ao leme de uma nave com tanque (ou observando uma). Ver `PainelDeCombustivel`.
		AddChild(new PainelDeCombustivel { Name = "Combustivel" });
		// A GRADE DA BANCADA e o fantasma de assentar construcao.
		AddChild(new TelaDeConstrucao { Name = "Construcao" });
		// A TECLA B: o modo de construir base (paredes, pisos e portas). Ver `ModoDeConstruir`.
		AddChild(new ModoDeConstruir { Name = "ModoDeConstruir" });
		// A MESA ONDE O JOGADOR DESENHA AS PROPRIAS TECNICAS. Sem tecla propria de proposito: ela
		// abre pelo verb "Inventar tecnicas de ki", na aba Learning -- que e onde o
		// `Create_Attack`/`Customize_Attack` do original moram (`set category = "Learning"`).
		AddChild(new TelaDeTecnicas { Name = "Tecnicas" });
		// A JANELA DE DESEJOS: abre sozinha quando o dragao sobe, pra quem o invocou. Vive montada e
		// invisivel, como o refugio logo abaixo -- ela nasce de um pacote. Ver `MenuDeDesejos`.
		AddChild(new MenuDeDesejos { Name = "Desejos" });
		// (2026-10-22) O MENU DA ESTATUA DO DRAGAO: o "Erguer" da aba World e o "Configurar o dragao" da janela de desejos o abrem. DEPOIS dela,
		// de proposito: o ESC chega nele primeiro (o `_Input` corre do ultimo filho pro primeiro). Ver `JanelaDaEstatua`.
		AddChild(new JanelaDaEstatua { Name = "Estatua" });
		// (a TELA DE CARREGAMENTO nao nasce mais aqui: ela existe desde o lobby -- ver o campo
		// `_carga`. Cria-la neste ponto era o que a impedia de cobrir a propria entrada no mundo,
		// e uma segunda instancia roubaria a `TelaDeCarregamento.Instancia` da que ja esta no ar.)
		// O REFUGIO: pra onde voce volta quando o seu planeta natal deixou de existir. Vive montada e
		// invisivel, como o QTE do embate e pelo mesmo motivo -- ela nasce de um pacote que chega no
		// pior momento possivel (voce acabou de morrer), e montar tela nessa hora e perder o prazo.
		AddChild(new TelaDeRefugio { Name = "Refugio" });
		// (2026-10-27, o pedido 124d) A CONFIRMACAO DO "MORRER" do menu P > Other -- montada e invisivel, como a do refugio. Ver `TelaDeMorrer`.
		AddChild(new TelaDeMorrer { Name = "Morrer" });
		// (v0.3.0) A ESCOLHA DO MULTIPLICADOR DO KAIO-KEN -- montada e invisivel pelo mesmo motivo: ela abre no meio da briga.
		AddChild(new TelaDeKaioken { Name = "Kaioken" });
		// (2026-10-27, o pedido 124c) A LISTA DA MENTE: quem enfrentar, com a foto de cada um -- montada e invisivel. Ver `TelaDaMente`.
		AddChild(new TelaDaMente { Name = "Mente" });

		// ============================ A TELA DE TECLAS E A DE PAUSA JA EXISTEM -- ELAS SO VAO PRO FIM DA FILA ============================
		// As duas nascem no `_Ready`, no lobby (ver o campo `_pause`). O que se faz aqui e devolver a
		// ORDEM DE ENTRADA que elas tinham quando eram criadas neste ponto: `_UnhandledInput` corre
		// a arvore de tras pra frente, entao quem esta no fim da lista ouve a tecla primeiro.
		//
		// **ISTO NAO E ENFEITE.** Sem os dois `MoveChild` o menu de pausa passaria a ouvir o ESC
		// DEPOIS do `MenuDeInteracao` (que tambem le em `_UnhandledInput`), invertendo quem fecha o
		// que -- e a bancada `--diagmudez` cobra justamente que o ESC abra a pausa. A regra da casa
		// e nao mexer no que nao foi pedido; a ordem de entrada e exatamente isso.
		if (_teclas is { } tt) MoveChild(tt, -1);
		// O DISPARO das teclas que o jogador ligou. Nao desenha nada: le a tecla e chama a MESMA
		// acao que o botao do menu chamaria. Ver `Atalhos`.
		AddChild(new Atalhos { Name = "Atalhos" });
		if (_pause is { } pm) MoveChild(pm, -1);

		// a musica do lugar assume; o tema de menu sai de cena
		AudioDirector.Instance?.PararCamada(AudioDirector.Camada.Menu, "entrei no mundo");

		// --treinar: comeca treinando. So serve pra teste headless (sem janela ninguem
		// aperta T) e pra medir o ritmo de ganho contra o banco de prova.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--treinar") >= 0)
			GameClient.Instance?.SendActivity(Jandirus.Net.Protocol.Activity.Treinando);

		// --socar: robo de teste que soca sem parar e narra o que o servidor devolve. E o
		// unico jeito de exercitar a CADEIA INTEIRA do combate sem janela: pacote de golpe ->
		// escolha de alvo -> resolucao -> transmissao -> relato. Dois processos com esta flag
		// no mesmo servidor brigam de verdade.
		// --diagmenu: bancada do menu -- abre, percorre as abas e mede quantas remontagens sobraram
		// depois do cache de paginas. Ver RoboDeMenu.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagmenu") >= 0)
			AddChild(new RoboDeMenu { Name = "RoboDeMenu" });
		// --diagmenuleve: (2026-10-19) o menu P aberto sem pesar no jogo -- o corpo que nao remonta as abas, os valores
		// vivos, a carta que so redesenha quando muda, a arte dos planetas na Nav e o quadro longo que o servidor nao
		// puxa. Hospedando, com janela. Ver RoboDoMenuLeve.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagmenuleve") >= 0)
			AddChild(new RoboDoMenuLeve { Name = "RoboDoMenuLeve" });
		// --diagbuscatech: (2026-10-21) A BUSCA DO CATALOGO DA ABA TECH -- pelo nome e pela descricao, sem acento, sem remontar a pagina, e o
		// foco que atravessa a remontagem. Hospedando, com janela. Ver RoboDaBuscaDeTech.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagbuscatech") >= 0)
			AddChild(new RoboDaBuscaDeTech { Name = "RoboDaBuscaDeTech" });

		// --diagmuda: A PAREDE INVISIVEL, FOTOGRAFADA. O censo fecha em zero e a `--socoteste` mede a
		// recusa em numero -- e as duas ficariam verdes num mundo em que nada disso chega a tela, que e
		// justamente onde mora a queixa do dono. Roda duas vezes (com e sem `--semduro`) pra montar o
		// ANTES e o DEPOIS no mesmo binario, sem apagar arquivo nenhum. Ver RoboDeParedeMuda.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagmuda") >= 0)
			AddChild(new RoboDeParedeMuda { Name = "RoboDeParedeMuda" });

		// --diagadmin: bancada de ADMIN. Confere que o bit chegou ao cliente, que a aba existe, que
		// os verbs respondem, que promover grava -- e, o principal, que APRENDER UMA SKILL nao apaga
		// o admin (o defeito que fazia o host nunca ver a aba). Ver RoboDeAdmin.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagadmin") >= 0)
			AddChild(new RoboDeAdmin { Name = "RoboDeAdmin" });

		// --diagqueda: A QUEDA DE CONEXAO. O servidor derruba o proprio robo pelo fio, e ele confere que
		// o jogo volta ao menu principal com o aviso -- e entra de novo. UM SO por processo: a reentrada
		// passa outra vez por aqui. Ver RoboDeQueda.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagqueda") >= 0 && !RoboDeQueda.Vivo)
			AddChild(new RoboDeQueda { Name = "RoboDeQueda" });

		// --diagtranse: A SAIDA DA MEDITACAO PROFUNDA pelo cliente -- a faixa do alto da tela, o botao e a
		// tecla de meditar acordando. Ver RoboDoTranse.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagtranse") >= 0)
			AddChild(new RoboDoTranse { Name = "RoboDoTranse" });

		// --diagminerar: O VERB "MINERAR" pelo cliente -- a atividade, a pose, a faixa acima do chat, a
		// ferramenta mudando a taxa, andar e agir derrubando, a reserva secando. Ver RoboDeMinerar.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagminerar") >= 0)
			AddChild(new RoboDeMinerar { Name = "RoboDeMinerar" });

		// --diagvigortreino: (2026-10-24) O VIGOR DO TREINO NA TELA -- o EXAUSTO e o SEM COMIDA no painel, a tecla T exausta recusada
		// dizendo quanto falta, o aviso do estomago vazio a cada tentativa e a % efetivo sem vigor, com foto. Ver RoboDoVigorDoTreino.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagvigortreino") >= 0)
			AddChild(new RoboDoVigorDoTreino { Name = "RoboDoVigorDoTreino" });

		// --diagatividade: TREINAR E MEDITAR CONFERIDOS PELO SERVIDOR, pela ponta do cliente -- decolar e andar
		// derrubam, pedir no ar e recusado, e o corpo local larga a pose. Ver RoboDeAtividade.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagatividade") >= 0)
			AddChild(new RoboDeAtividade { Name = "RoboDeAtividade" });
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagtreinofocado") >= 0)
			AddChild(new RoboDeTreinoFocado { Name = "RoboDeTreinoFocado" });

		// --diagvizinho: O QUE QUEM ESTA PERTO OUVE E SENTE -- o zumbido de quem reune Ki, o rasgo de quem
		// arranca e o chao tremendo acima de 120%, tudo de um corpo ALHEIO e pelo fio. Ver RoboDosVizinhos.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagvizinho") >= 0)
			AddChild(new RoboDosVizinhos { Name = "RoboDosVizinhos" });

		// --diaglimite: (2026-10-19) o SHATTERING THE LIMIT so no degrau SSJ4 (e LSSJ4), e o raio dele VERMELHO -- o mesmo Kamehameha em dez
		// formas, em foto, com os dois defeitos injetados (so com `--host`). Ver RoboDoLimite.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diaglimite") >= 0)
			AddChild(new RoboDoLimite { Name = "RoboDoLimite" });

		// --diagformasteclas: (2026-10-23) O C DO KI DIVINO E A TECLA QUE VAI DIRETO, na tela -- o botao das formas mortais/divinas na
		// aba Other (as duas posicoes), o C duplo indo pro Super Saiyajin com o ki divino desperto, a tecla do Blue saindo da base e a do
		// SSJ3 com 50% de maestria saindo da base, com foto de cada passo (so com `--host`, com janela). Ver RoboDasTeclasDeForma.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagformasteclas") >= 0)
			AddChild(new RoboDasTeclasDeForma { Name = "RoboDasTeclasDeForma" });

		// --diagferaescada: (2026-12-06, o pedido 301) O MACACO GIGANTE NAO SE TRANSFORMA, na tela -- o Lendario Primal que sobe pro Type C
		// dele pelo C duplo fora do macaco e, de macaco gigante, fica na base com a frase do motivo no chat, com foto de cada passo (so
		// com `--host`, com janela). Ver RoboDoMacacoQueNaoSobe.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagferaescada") >= 0)
			AddChild(new RoboDoMacacoQueNaoSobe { Name = "RoboDoMacacoQueNaoSobe" });

		// --diagraiva: A RAIVA POR AMIGO NA TELA E NO SOM -- a cinematica da furia extrema, o tema dela, o Ki do
		// dono saltando pro teto, e a transformacao cortando o tema (so com `--host`). Ver RoboDaRaiva.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagraiva") >= 0)
			AddChild(new RoboDaRaiva { Name = "RoboDaRaiva" });

		// --diagirritado: (2026-10-21) o HUD "IRRITADO" e a forma que ele estreia (so com `--host`, janela). Ver RoboDoIrritado.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagirritado") >= 0)
			AddChild(new RoboDoIrritado { Name = "RoboDoIrritado" });

		// --diaghakaibills: (2026-10-23) A ESFERA DO HAKAI EM JOGO -- o Bills soltando a Destroyer Sphere e a Fury com a arte da imagem do
		// dono, e o jogador com o titulo soltando a mesma, em foto, com os dois defeitos injetados (so com `--host`). Ver RoboDoHakaiDoBills.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diaghakaibills") >= 0)
			AddChild(new RoboDoHakaiDoBills { Name = "RoboDoHakaiDoBills" });

		// --diagtorneiocell: (2026-10-19) O TORNEIO DO CELL NA TELA -- o Cell esperando na arena, o x1 e o Kamehameha que explode a
		// Terra (so com `--host`). Ver RoboDoTorneioDoCell.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagtorneiocell") >= 0)
			AddChild(new RoboDoTorneioDoCell { Name = "RoboDoTorneioDoCell" });

		// --radiovivo: O RADIO DO SCOUTER PELO FIO -- os tres pacotes novos, o menu que troca a frequencia e as
		// teclas, contra um segundo corpo forjado no servidor (so com `--host`). Ver RoboDoRadioVivo.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--radiovivo") >= 0)
			AddChild(new RoboDoRadioVivo { Name = "RoboDoRadioVivo" });

		// --diagskills: a bancada da ABA DE SKILLS do menu P (Learning, a ficha, a aba Skills e a
		// busca). Precisa de JANELA: ela le a foto -- borda de card, icone apagado, cor do painel
		// da ficha contra a paleta -- e sem foto essas linhas sao PULADAS, nao verdes. Vizinha da
		// `--diagadmin` porque nasce do mesmo jeito: dentro do mundo, com o host como jogador, e
		// aperta os controles de producao achados pelo texto. Ver RoboDeSkills.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagskills") >= 0)
			AddChild(new RoboDeSkills { Name = "RoboDeSkills" });

		// --diagabas: as OUTRAS abas do menu P (Stats, Equip, Body, Forms, Ki, People, World, Cargos,
		// Other, Tech, Admin) -- a irma da `--diagskills` pro pedido "melhore o resto igual a Learning".
		// Abre cada aba pelo botao, fotografa, e cobra a lingua visual comum. Ver RoboDasAbas.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagabas") >= 0)
			AddChild(new RoboDasAbas { Name = "RoboDasAbas" });

		// --diagv020: A VERSAO 0.2.0 NA TELA (o pedido de 2026-10-12) -- o chat que destrava, a caixa do batismo, a
		// marca de alvo acima do piso, os avisos de guarda/atordoado/agarrao, o passo, a mira no rabo. Modo host,
		// sem janela. Anda junto da `--v020teste` do servidor. Ver RoboDaV020.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagv020") >= 0)
			AddChild(new RoboDaV020 { Name = "RoboDaV020" });

		// --diagv021: A VERSAO 0.2.1 NA TELA (o pedido de 2026-10-13) -- a roda do zoom, largar e pegar pela tecla E, o
		// pedido que vira cartao, os pesos nas duas moedas e o que se usa no boneco, a carteira do caido e a bancada de
		// criacao. Modo host, sem janela, em campo aberto. Anda junto da `--v021teste` do servidor. Ver RoboDaV021.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagv021") >= 0)
			AddChild(new RoboDaV021 { Name = "RoboDaV021" });

		// --diagv030: A VERSAO 0.3.0 NA TELA (o pedido de 2026-10-15) -- a raiva embaixo da vida, o rabo que cicatriza no
		// boneco, os avisos pintados no chat, e os pesos com a arte escolhida na mochila e no chao. Modo host, sem janela.
		// Anda junto da `--v030teste` do servidor. Ver RoboDaV030.
		// UM SO: a reencarnacao (familia L) derruba o mundo e o monta de novo, e esta linha roda outra vez -- ver `RoboDaV030.Vivo`.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagv030") >= 0 && !RoboDaV030.Vivo)
			AddChild(new RoboDaV030 { Name = "RoboDaV030" });

		// --diagkaiokenveto: (2026-10-21) A RECUSA DO KAIO-KEN NA TELA -- a escolha e o cartao da aba Forms dizem, antes do aperto, quando a
		// forma nao o sustenta (toda transformacao menos o Blue de classe baixa ou media com 50% de maestria divina), com a frase do
		// servidor. Hospedando, com janela. Ver RoboDaRecusaDoKaioken.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagkaiokenveto") >= 0)
			AddChild(new RoboDaRecusaDoKaioken { Name = "RoboDaRecusaDoKaioken" });

		// --diagkaiored: (2026-12-01, o pedido 279) O PERSONAGEM AVERMELHADO NO KAIO-KEN -- o servidor acende o Kaio-ken de verdade (na base,
		// no Blue e num corpo alheio) e o bit chega ao boneco: o rubro em cada camada do personagem, a foto do mundo, o rosto do painel e a
		// volta ao apagar; tira as fotos pro dono. Hospedando, com janela. Ver RoboDoKaiokenVermelho.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagkaiored") >= 0)
			AddChild(new RoboDoKaiokenVermelho { Name = "RoboDoKaiokenVermelho" });

		// --diagvelhice: (2026-12-02, o pedido 281) A VELHICE NA TELA -- o relogio da idade passa do auge da raca e o cabelo embranquece (o
		// meu, o do Saiyajin e o de um corpo alheio), a juventude o devolve; a ficha (a fase, a velhice, o fim da vida, a pilula do ganho) e o
		// cartao da idade na aba World; tira as fotos pro dono. Hospedando, com janela. Ver RoboDaVelhice.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagvelhice") >= 0)
			AddChild(new RoboDaVelhice { Name = "RoboDaVelhice" });

		// --diagjanelas: O ARRANJO DA TELA -- o menu P arrastado, redimensionado e destacado numa janela do sistema,
		// o chat e os dois paineis do topo em outros tamanhos, e o que mora em volta acompanhando. Modo host e com
		// JANELA (as fotos, e a janela do sistema de verdade). Ver RoboDeJanelas.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagjanelas") >= 0)
			AddChild(new RoboDeJanelas { Name = "RoboDeJanelas" });

		// --diagverbs: QUEM VE QUE VERB, na TELA -- o menu P (World, Other, Learning, Skills), a busca e o menu
		// da tecla E desenhados pra personagens diferentes, e o radar dourado pelo fio. Modo host, sem janela:
		// le a arvore de botoes. Anda junto da `--verbsteste` do servidor. Ver RoboDeVerbs.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagverbs") >= 0)
			AddChild(new RoboDeVerbs { Name = "RoboDeVerbs" });

		// --diaggodki: O KI DIVINO NA TELA -- o aviso ao pousar num mundo de atmosfera divina, a linha e o cartao da
		// aba World, o medidor andando, o despertar e o botao do desafio nascendo. Modo host, sem janela: le o chat e
		// a arvore do menu. Anda junto da `--godkiteste` do servidor. Ver RoboDoGodKi.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diaggodki") >= 0)
			AddChild(new RoboDoGodKi { Name = "RoboDoGodKi" });

		// --diagcorrente: (2026-10-19) A CORRENTE DE PODER DO DU -- quem da poder a um amigo, visto por quem esta em volta: os folegos, as
		// bolinhas em fluxo do doador ao amigo, o fim e os dois contra-exemplos. Modo host; com janela, as fotos. Ver RoboDaCorrenteDePoder.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagcorrente") >= 0)
			AddChild(new RoboDaCorrenteDePoder { Name = "RoboDaCorrenteDePoder" });

		// --diagpoder: POWER UP E POWER DOWN NA TELA -- a faixa "Poder em uso" da aba Ki (o deslizador, relaxar, esconder),
		// a linha do HUD em cada estado, e o botao da aba Skills que abre o controle. Modo host; com janela, fotografa.
		// Anda junto da `--poderteste` do servidor. Ver RoboDoPoder.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagpoder") >= 0)
			AddChild(new RoboDoPoder { Name = "RoboDoPoder" });

		// --diagascensao: (2026-10-23) A ASCENSAO NA ABA FORMS -- a linha "Ascensão" do cartao Agora pelo BP base de uma raca sem
		// transformacao (sem linha abaixo de 1 milhao, x2 na porta do SSJ1, x16 na do SSJ3). Modo host; com janela, fotografa. Anda junto
		// da `--ascensaoteste` do servidor. Ver RoboDaAscensao. (Aqui no meio da lista, e nao no fim.)
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagascensao") >= 0)
			AddChild(new RoboDaAscensao { Name = "RoboDaAscensao" });
		// --diagbioabsorve: (2026-10-31, o pedido 203) o Bio-Androide que passou do que absorveu nao perde poder -- o multiplicador da aba
		// Forms com o defeito de antes (0,55x), sem ele, e com a media que ainda ajuda. Ver RoboDoBioAbsorve.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagbioabsorve") >= 0)
			AddChild(new RoboDoBioAbsorve { Name = "RoboDoBioAbsorve" });
		// --diagbionome: (2026-10-31, o pedido 204) o nome do bio-androide se escreve ao gestar -- o E no mainframe, a caixa do nome e a
		// criatura que desperta com ele. Ver RoboDoNomeDoBio.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagbionome") >= 0)
			AddChild(new RoboDoNomeDoBio { Name = "RoboDoNomeDoBio" });

		// --diagsalas: AS SALAS DO TEMPO DE PLANETA NA TELA -- a porta na montanha, a pista da aba World, as regras
		// com a dilatacao, o interior, a expulsao e a recarga. Modo host; com janela, fotografa. Ver RoboDasSalas.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagsalas") >= 0)
			AddChild(new RoboDasSalas { Name = "RoboDasSalas" });

		// --diagconhecidos: A ABA PEOPLE REDESENHADA (2026-10-10: so convivio e declaracao), andada e
		// fotografada -- a lista chega pelo fio, o clique na regua declara no servidor, o portao recusa o
		// pacote forjado. Precisa do modo host (o elenco e plantado no servidor do mesmo processo) e de
		// JANELA pras fotos. Ver RoboDeConhecidos.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagconhecidos") >= 0)
			AddChild(new RoboDeConhecidos { Name = "RoboDeConhecidos" });

		// --diagalunos: A ABA ALUNOS / MESTRE (o discipulado na tela), andada e fotografada -- quem guia ve os alunos
		// e o progresso de cada um no que ensinou; quem e guiado ve o mestre e os colegas; nenhum numero de poder.
		// Precisa do modo host (o elenco e plantado no servidor do mesmo processo) e de JANELA pras fotos. Anda
		// junto da `--alunosteste` do servidor. Ver RoboDeAlunos.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagalunos") >= 0)
			AddChild(new RoboDeAlunos { Name = "RoboDeAlunos" });

		// --diagaliados (2026-10-21): a tecla E no habitante, o presente, o treino, o Recrutar e a aba Allies.
		// Modo host, com janela, no campo aberto. Ver RoboDosAliados.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagaliados") >= 0)
			AddChild(new RoboDosAliados { Name = "RoboDosAliados" });

		// --diagdegrau: O BOTAO DO VERB CONCEDIDO POR DEGRAU (e por CASA), num cliente que DISCA e sem
		// janela. Irma da `--diagskills` pelo mesmo motivo dos dois processos: so um cliente que disca mede
		// o que chega pelo FIO. Ver RoboDoDegrau -- e rode pelo `testar-o-degrau-no-cliente.bat`.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagdegrau") >= 0)
			AddChild(new RoboDoDegrau { Name = "RoboDoDegrau" });

		// --diagdesejos: A JANELA DE DESEJOS andada inteira -- o dragao sobe e ela abre sozinha, a lista, o
		// "pra quem?", o confirmar, fechar e reabrir, e o dragao indo embora. Modo host (o palco e montado no
		// servidor do mesmo processo) e com janela, pelas fotos das etapas. Ver RoboDeDesejos.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagdesejos") >= 0)
			AddChild(new RoboDeDesejos { Name = "RoboDeDesejos" });

		// --diagesferaslocais (2026-10-31, o pedido 195): as ESFERAS POR JOGADOR -- o cartao da aba Admin, ligar (a copia de cada um), o
		// `db_ver` dizendo que as sete sao suas, e desligar. Com janela e `--host`. Ver RoboDasEsferasPorJogador.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagesferaslocais") >= 0)
			AddChild(new RoboDasEsferasPorJogador { Name = "RoboDasEsferasPorJogador" });

		// --diagnav: bancada da CARTA ESTELAR. Um mapa desenhado nao devolve nada -- esta bancada
		// mede o que o `_Draw` pinta: quantos planetas o enquadramento cobre, se os gerados entram
		// ao aproximar, quanto custa a varredura, e se clicar e viajar fazem o que prometem.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagnav") >= 0)
			AddChild(new RoboDeNav { Name = "RoboDeNav" });

		// --diagmapa: O MAPA DA ABA WORLD E O DISCO DO DRAGON RADAR na tela -- o mundo desenhado num planeta feito
		// a mao e num gerado de 1000x1000, o marcador, as coordenadas, o custo de quadro, e as bolinhas amarelas
		// no canto inferior direito. Precisa do modo host e de janela. Ver RoboDoMapa.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagmapa") >= 0)
			AddChild(new RoboDoMapa { Name = "RoboDoMapa" });

		// --diagembarque: a bancada da TECLA E NAS NAVES. Irma da `--diagnav` e o oposto dela: aquela
		// mede o que SOBROU na aba (a carta), esta mede o que SAIU dela (os oito botoes de nave) e o
		// gesto que os substituiu -- chegar perto, apertar E, embarcar, achar a ponte, pilotar, voltar
		// e sair. Anda junto do `--embarqueteste` do servidor, que so entrega as fixtures. Ver
		// RoboDeEmbarque.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagembarque") >= 0)
			AddChild(new RoboDeEmbarque { Name = "RoboDeEmbarque" });

		// --diagconstruir: O MODO DE CONSTRUIR (a tecla B) andado inteiro -- barra, fantasma, clique, arrasto,
		// paleta, a pergunta da senha, a tecla E na porta, desmanchar, e a porta do mapa que cai. Precisa do
		// modo host (le o servidor do mesmo processo) e do `--campoteste`. Ver RoboDeConstruir.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagconstruir") >= 0)
			AddChild(new RoboDeConstruir { Name = "RoboDeConstruir" });

		// --diagrochas: AS ROCHAS NA TELA -- a de minerio que aparece, barra, acende o [E] e some na coleta, e a
		// rocha grande de um mundo sorteado, que barra na base e se ordena por ela. Precisa do modo host e do
		// `--campoteste`; com `--rochagrandeantiga` o desenho da rocha grande volta pro lugar de antes (o
		// contra-exemplo). Ver RoboDeRochas.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagrochas") >= 0)
			AddChild(new RoboDeRochas { Name = "RoboDeRochas" });

		// --fotovegeta: as pecas da cidade de Vegeta que saiam cortadas, lidas e fotografadas no jogo. Ver
		// RoboDeFotoDeVegeta.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--fotovegeta") >= 0)
			AddChild(new RoboDeFotoDeVegeta { Name = "RoboDeFotoDeVegeta" });

		// --diaganimais: OS ANIMAIS NA TELA -- um de cada especie desenhado com a folha dele, andando, a carcaca
		// tombada, a tecla E nela e o menu de revistar com a carne. Modo host + `--campoteste`. Ver RoboDeAnimais.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diaganimais") >= 0)
			AddChild(new RoboDeAnimais { Name = "RoboDeAnimais" });

		// --diagbills: O BILLS E O WHIS NA TELA -- o Bills de traje com o Whis ao lado na Terra, a fala do endereco, a
		// casa na carta estelar, os dois parados no planeta, a tecla E e o menu de cada um, o treino e a Fury. Modo
		// host, com janela (fotos). Anda junto da `--billsteste` do servidor. Ver RoboDeBills.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagbills") >= 0)
			AddChild(new RoboDeBills { Name = "RoboDeBills" });

		// --diagmira: A MIRA DO KI NA TELA -- o tiro sai no marcado, o meu boneco vira, o raio comum nao acompanha
		// e o teleguiado (comprado no botao da mesa) gira atras do alvo. Modo host + `--campoteste`. Ver
		// RoboDaMiraDeKi.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagmira") >= 0)
			AddChild(new RoboDaMiraDeKi { Name = "RoboDaMiraDeKi" });

		// --diagcargavoo: A CARGA E O RAIO DE QUEM VOA, em tres alturas (pairando, no meio da subida e no teto). A
		// bola da carga nascia no plano do chao -- o corpo so levanta os filhos quando a altura MUDA, e com um
		// ataque de ki na mao ela nao muda. Modo host + `--vooteste` + JANELA. Ver RoboDaCargaNoVoo.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagcargavoo") >= 0)
			AddChild(new RoboDaCargaNoVoo { Name = "RoboDaCargaNoVoo" });

		// --diagmajin: A ABSORCAO DO MAJIN NA TELA, dos dois lados -- com `--raca Human` o corpo local e
		// absorvido, luta com a imagem do Majin la dentro e sai; com `--raca Majin` ele absorve e expele pelos
		// botoes do menu. Modo host + JANELA. Ver RoboDaAbsorcaoMajin.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagmajin") >= 0)
			AddChild(new RoboDaAbsorcaoMajin { Name = "RoboDaAbsorcaoMajin" });

		// --diagsagamajin: A SAGA DO CORRUPTED MAJIN NA TELA (2026-10-16) -- as quatro cenas pelo gatilho de verdade, a metamorfose, o
		// corpo novo, a outra metade, a Forma Pura (o Kid Boo na cor do jogador), a vinheta e o tunel da loucura, os gritos, o sono, a
		// Sycophantic Rage e o relog de verdade. Modo host + JANELA + `--raca Majin`. Ver RoboDaSagaMajin.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagsagamajin") >= 0)
			AddChild(new RoboDaSagaMajin { Name = "RoboDaSagaMajin" });

		// --diagaguasagrada: A AGUA ULTRA DIVINA NA TELA, ATRAS DO BP (2026-10-16) -- um corpo sem scouter bebe no jarro do Mirante e a
		// bancada varre todo texto visivel atras do numero. Modo host + JANELA. Ver RoboDaAguaSagrada.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagaguasagrada") >= 0)
			AddChild(new RoboDaAguaSagrada { Name = "RoboDaAguaSagrada" });

		// --diagestudo: (2026-10-27) OS MINIJOGOS DE ESTUDO NA TELA -- a conta, o simbolo do elemento e a molecula montada na bancada, com o
		// bonus subindo e caindo. Modo host + JANELA. Ver RoboDoEstudo. (Aqui no meio, e nao no fim da lista: o fim e de todo mundo.)
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagestudo") >= 0)
			AddChild(new RoboDoEstudo { Name = "RoboDoEstudo" });
		// --diagmorrer (2026-10-27, o pedido 124d): o botao Morrer na tela -- a confirmacao aberta pelo verbo, o Cancelar que nao mata e o
		// Morrer que mata; fotos. Modo host + JANELA. Ver RoboDoMorrer.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagmorrer") >= 0)
			AddChild(new RoboDoMorrer { Name = "RoboDoMorrer" });

		// --diaginferno: O OUTRO MUNDO POVOADO E O VILAO DO INFERNO, NA TELA (2026-10-16) -- as almas de aureola no Outro Mundo e no
		// Inferno, e o vilao de saga que escapa e cai. Modo host + JANELA. Ver RoboDoInferno.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diaginferno") >= 0)
			AddChild(new RoboDoInferno { Name = "RoboDoInferno" });

		// --diaggravmeta: (2026-10-23) O PESO, A GRAVIDADE E O GANHO NA TELA -- o peso acima de 8x o limite do corpo nas abas Stats e Equip e
		// a recusa do treino no chat, a aclimatacao de no maximo +25% na aba Forms e o morto esmagado no Inferno. Modo host + JANELA. Ver
		// RoboDaGravMeta. (Aqui no meio, e nao no fim da lista: o fim e de todo mundo.)
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diaggravmeta") >= 0)
			AddChild(new RoboDaGravMeta { Name = "RoboDaGravMeta" });

		// --diagcabeca: (2026-10-27) A CABECA NA TELA -- a visao turva da cabeca ferida, o desmaio pela cabeca (a tela preta com o corpo por
		// cima), a gagueira de quem fala caido com o tronco ferido e o adendo do soco na cabeca de quem caiu pelo tronco. Modo host +
		// JANELA. Ver RoboDaCabeca. (Aqui no meio, e nao no fim da lista: o fim e de todo mundo.)
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagcabeca") >= 0)
			AddChild(new RoboDaCabeca { Name = "RoboDaCabeca" });

		// --diagmaquinas: O REGENERADOR E A MAQUINA DE GRAVIDADE NA TELA -- o tanque ligado pelo menu da tecla E
		// (a campanula, a vida subindo), a gravidade ajustada no teclado numerico, e a tinta do campo com a forma
		// da sala. Modo host + `--campoteste` + JANELA. Ver RoboDasMaquinas.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagmaquinas") >= 0)
			AddChild(new RoboDasMaquinas { Name = "RoboDasMaquinas" });

		// --diagcellpod: (2026-10-21) O MAINFRAME DO BIO E DO NEO TUFFLE NO CELL POD -- quatro mainframes, os laboratorios pelos verbos, o
		// desenho no node e na foto. Modo host + `--campoteste` + JANELA. Ver RoboDoCellPod.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagcellpod") >= 0)
			AddChild(new RoboDoCellPod { Name = "RoboDoCellPod" });

		// --diaggravtrava: O MENU DA CAMARA COM A TRAVA DE SEGURANCA, E O AVISO NO CHAT DEPOIS DO DESMAIO
		// (2026-10-21). Modo host + JANELA. Ver RoboDaTravaDeGravidade.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diaggravtrava") >= 0)
			AddChild(new RoboDaTravaDeGravidade { Name = "RoboDaTravaDeGravidade" });

		// --diagrastejo: (2026-10-23) QUEM CAI OU FICA PRESO PELA GRAVIDADE SE ARRASTA A 1/4 -- o preso de pe anda, o desmaiado sai do
		// campo deitado, sem correcao do servidor. Modo host (+ JANELA pras fotos). Ver RoboDoRastejo.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagrastejo") >= 0)
			AddChild(new RoboDoRastejo { Name = "RoboDoRastejo" });

		// --diagdrill: A DRILL NA TELA -- o menu da tecla E com o painel dela (nivel, taxa, estoque andando, a
		// reserva do planeta e o preco da proxima melhoria), coletar e melhorar com as duas moedas. Modo host +
		// `--campoteste` + JANELA. Ver RoboDaDrill.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagdrill") >= 0)
			AddChild(new RoboDaDrill { Name = "RoboDaDrill" });

		// --fotoplanetas: os lugares repintados dos OUTROS planetas pre-feitos (o penhasco da Terra, o mar de
		// Namek, a costa de Icer...), visitados e fotografados no jogo. Modo host. Ver RoboDeFotoDosPlanetas.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--fotoplanetas") >= 0)
			AddChild(new RoboDeFotoDosPlanetas { Name = "RoboDeFotoDosPlanetas" });

		// --fotoprocedural: UM MUNDO SORTEADO NA TELA -- a montanha (que ja foi pintada com a janela das casas: os
		// "blocos de madeira"), a macieira da chegada e a maca colhida pelo fio. `--montanhadejanela` tira a foto
		// do "antes". Modo host + JANELA. Ver RoboDeFotoDoProcedural.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--fotoprocedural") >= 0)
			AddChild(new RoboDeFotoDoProcedural { Name = "RoboDeFotoDoProcedural" });

		// --diagvento (2026-11-02, o pedido 226): O VENTO NAS COPAS -- num mundo sorteado, a copa da arvore balanca e o tronco nao, e
		// com a nevasca balanca mais que na brisa. Modo host + JANELA. Ver RoboDoVento.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagvento") >= 0)
			AddChild(new RoboDoVento { Name = "RoboDoVento" });

		// --diaglava (2026-11-30, o pedido 273): A LAVA COM LUZ PROPRIA E ANIMADA -- num Vulcanico sorteado e em Vegeta, a meia-noite, a lava
		// sai clara e o cinza em volta escuro, e ela anima. Modo host + JANELA. Ver RoboDaLava.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diaglava") >= 0)
			AddChild(new RoboDaLava { Name = "RoboDaLava" });

		// --diagciv (2026-11-02, o pedido 227): AS CIVILIZACOES DOS MUNDOS SORTEADOS -- a cidade na tela, o povo que anda e fala a lingua
		// dele. Modo host + JANELA. Ver RoboDaCivilizacao.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagciv") >= 0)
			AddChild(new RoboDaCivilizacao { Name = "RoboDaCivilizacao" });

		// --diaginvasao (2026-11-02, o pedido 227): OS VILOES SOLTOS ATRAS DO POVO -- o Kid entediado no Ceu, o Boo na cidade e a esfera rosa,
		// o Kamehameha do Cell no outro mundo. Modo host + JANELA. Ver RoboDaInvasao.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diaginvasao") >= 0)
			AddChild(new RoboDaInvasao { Name = "RoboDaInvasao" });

		// --diaginstalar: o CICLO fabricar -> mochila -> instalar, andado inteiro. Vizinha da
		// `--diagembarque` porque as duas medem um GESTO e nao um numero, e porque as duas passam
		// pelo mesmo `posicionar` do servidor. Pede o `--techteste` (nivel e dinheiro pra comprar).
		// Ver RoboDeInstalar -- e rode pelo `testar-instalar.bat`, que desvia a pasta de saves.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diaginstalar") >= 0)
		{
			var ri = new RoboDeInstalar { Name = "RoboDeInstalar" };
			// --instalaratraso <seg>: segura o comeco do roteiro pra o SEGUNDO CORPO
			// (`--olhoinstalar`, noutro processo) ter tempo de conectar e entrar na zona. Sem isso
			// ele perderia os primeiros marcos e a metade "os outros nao viram" ficaria verde por
			// ausencia. Ver `testar-instalar-dois.bat`.
			if (double.TryParse(Arg(OS.GetCmdlineArgs(), "--instalaratraso"),
								System.Globalization.NumberStyles.Float,
								System.Globalization.CultureInfo.InvariantCulture, out double segI))
				ri.Atraso = segI;
			AddChild(ri);
		}

		// --olhoinstalar: O SEGUNDO CORPO. Ele nao fabrica e nao clica -- ele OLHA, de outro
		// processo, com soquete e conta proprios. E a unica maneira de afirmar as duas metades que a
		// `--diaginstalar` so pode inferir de dentro: que ninguem mais ve a previa, e que depois do
		// clique todo mundo ve a obra. Ver RoboDeOlhoNoInstalar.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--olhoinstalar") >= 0)
			AddChild(new RoboDeOlhoNoInstalar { Name = "RoboDeOlhoNoInstalar" });

		// --fotoinstalar: A PREVIA FOTOGRAFADA. Precisa de JANELA (no headless o `GetImage` volta
		// vazio) e mede no PIXEL o que as outras medem em campo: que o fantasma e translucido de
		// verdade (a mistura com o chao de baixo, e nao um `Modulate` escrito) e que ele acompanha o
		// cursor. Ver RoboDeFotoDoInstalar.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--fotoinstalar") >= 0)
			AddChild(new RoboDeFotoDoInstalar { Name = "RoboDeFotoDoInstalar" });

		// --diaguniverso: a IRMA da `--diagnav`. Aquela mede a carta (o widget); esta mede o
		// UNIVERSO -- se as duas pontas enumeram o mesmo (assinatura pedida ao servidor PELO FIO),
		// se os sete pre-feitos continuam bit a bit onde estavam, se a faixa de 1 a 10 mundos e
		// verdade numa amostra grande, e se morrer no sol chega ate o cliente. Ver RoboDoUniverso.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diaguniverso") >= 0)
			AddChild(new RoboDoUniverso { Name = "RoboDoUniverso" });

		// --diagferida: bancada das FERIDAS. Confere a curva (roxo primeiro, sangue so no fim), que
		// as camadas certas recebem, e tira uma foto. Sobe junto do `--feridateste` do servidor,
		// que faz o corpo nascer com uma escada de estrago.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagferida") >= 0)
			AddChild(new RoboDeFerida { Name = "RoboDeFerida" });
		// --diagferidafrost (2026-10-19): a FERIDA E O MEMBRO DECEPADO NO CORPO DA FORMA -- o Frost Demon ferido, de frente e de costas, na
		// evolucao e no repouso, e a camada da forma que renasce com o corpo ja ferido, com o contra-exemplo da regra de antes (so o corpo
		// da base, escondido, recebia). Ver RoboDaFeridaDoFrost.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagferidafrost") >= 0)
			AddChild(new RoboDaFeridaDoFrost { Name = "RoboDaFeridaDoFrost" });

		// --diagchao: A AGONIA DE UM PLANETA VISTA DE DENTRO -- a irma da `--diagagonia`, que ve o
		// mesmo mundo morrer do espaco. Aquela roda num laboratorio sem rede (o efeito la e do
		// cliente); esta PRECISA de servidor, porque quatro dos cinco efeitos do chao chegam por
		// pacote (ceu, tremor, cratera, chao caindo) e um laboratorio provaria o desenho deixando o
		// encanamento sem medida. Ela tambem e a unica que responde quanto isso CUSTA em quadros por
		// segundo. Sobe junto do `--agoniaviva` do servidor. Ver RoboDoChaoQueMorre.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagchao") >= 0)
			AddChild(new RoboDoChaoQueMorre { Name = "RoboDoChaoQueMorre" });

		// --diagtintamundo: a irma da `--diagtinta` que roda DENTRO do jogo. A outra mede o cabelo e o
		// rabo numa cena de laboratorio; esta mede o boneco de verdade, com o ceu do planeta mandando na
		// luz, e e a unica que responde se o ambiente alcanca o personagem na arvore real.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagtintamundo") >= 0)
			AddChild(new RoboDeTintaNoMundo { Name = "RoboDeTintaNoMundo" });

		// --diagforma: bancada dos EFEITOS DE FORMA -- raiozinhos, contorno brilhoso e luz da aura.
		// Confere o que efeito visual esconde: shader que nao compilou, uniform que nao existe e
		// campo do catalogo que nunca chegou no node. Ver RoboDeForma.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagforma") >= 0)
			AddChild(new RoboDeForma { Name = "RoboDeForma" });

		// --diagchama: a FOTO da chama, que e a metade que a `--diagforma` nao alcanca. Aquela mede
		// o arquivo e o uniform (folha, quadro, RGB chapado, alfa identico ao do SSJ); esta segura a
		// tecla C no corpo de verdade e FOTOGRAFA -- a aura da base, a carga, o Ki acima de 100%, uma
		// forma que herda a base e o contra-exemplo de quem nao herda. Ela mede a foto contra um piso
		// de RUIDO tirado na hora, e nao no olho. Ver RoboDaChama.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagchama") >= 0)
			AddChild(new RoboDaChama { Name = "RoboDaChama" });

		// --diagsilencio: o SILENCIO DO ESPACO, ANDADO. A `--diagtrilha` liga e desliga o vacuo na
		// mao (responde "o corte funciona?"); esta faz o SERVIDOR mudar o corpo de zona -- planeta,
		// espaco, dentro da nave-capital, planeta de novo -- e pergunta ao `AudioServer` em cada
		// parada (responde "ao ENTRAR no espaco, o corte e pedido?"). Ver RoboDoSilencio.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagsilencio") >= 0)
			AddChild(new RoboDoSilencio { Name = "RoboDoSilencio" });

		// --diagcolada: bancada da COLADA DE FORMA, e ela so tira FOTO. As checagens de colada do
		// `--diagforma` (folha, tinta, pose, quadro) passaram verdes enquanto o dono via na tela um
		// brilho cinza em camera lenta -- entao esta monta uma TIRA de quadros consecutivos e deixa o
		// olho julgar cor e cadencia, que e o que numero nao responde. Ver RoboDeColada.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagcolada") >= 0)
			AddChild(new RoboDeColada { Name = "RoboDeColada" });

		// --diagolhada: a bancada que so OLHA -- cabelo e pupila, recortados na CABECA e ampliados.
		// Separada do `--diagcolada` porque aquela enquadra o corpo inteiro pra julgar CADENCIA de
		// animacao, e a 40 px de mundo o cabelo tem 10 px na foto: cabe julgar "tem brilho", nao cabe
		// julgar "este azul e marinho ou e ciano" -- que sao as tres reclamacoes de cor desta rodada.
		// Ver RoboDeOlhada.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagolhada") >= 0)
			AddChild(new RoboDeOlhada { Name = "RoboDeOlhada" });

		// --diagfera: a bancada da linha do Mistico, e ela so tira FOTO. Os cinco pedidos do dono desta
		// rodada (a chama do Mistico e a do Beast, o rabo branco, o olho vermelho e a faisca roxa) sao
		// todos "que cor esta na tela", e o `--diagforma` responde os cinco em NUMERO -- passando verde
		// enquanto a `FieryGod`, que nao se tinge, jogava fora a cor armada no node. O recorte aqui e o
		// CORPO com folga (a chama e maior que o boneco) e a tira tem oito quadros porque a faisca so
		// aparece em rajadas de 1,3 s a 2,7 s. Ver RoboDeFera.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagfera") >= 0)
			AddChild(new RoboDeFera { Name = "RoboDeFera" });

		// --diagmacaco: a foto de um NPC virando OOZARU -- antes, durante e depois. A bancada do
		// servidor (`--luaferateste`) prova que o gatilho DECIDE certo e nao olha a tela nenhuma vez;
		// esta responde a outra metade, que e a unica que o dono ve: o boneco alheio trocou de folha,
		// ficou maior e perdeu o cabelo? Ela nao escolhe o corpo -- quem diz qual e o `S2C.Oozaru`.
		// Sobe junto do `--macacovivo` do servidor. Ver RoboDeMacaco.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagmacaco") >= 0)
			AddChild(new RoboDeMacaco { Name = "RoboDeMacaco" });

		// --diagbio: A ESCADA DO BIO-ANDROIDE EM RETRATO -- um por degrau, lado a lado. A bancada do
		// servidor (`--bioteste`, 159 provas) mede a escada inteira e **passaria verde com os quatro
		// degraus desenhando o mesmo boneco**: o caminho do desenho e outro, e a arte dos quatro
		// passou meses importada sem um consumidor. Esta responde a metade que o dono ve.
		// Sobe junto do `--biovivo` do servidor. Ver RoboDeBioRetrato.
#if DEBUG
		// (2026-12-18, o pedido 448) O editor de cores exercitado no host.
		// (2026-12-20, o pedido 466) Criacao e menu P com o mesmo modelo em duas posicoes.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--cores466") >= 0)
			AddChild(new RoboDasCoresFrost466 { Name = "ProvaCores466" });
		// (2026-12-23, o pedido 481) A criacao, as cores no menu P e as lutas com os corpos novos, num host.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--telas481") >= 0)
			AddChild(new RoboDasTelas481 { Name = "ProvaTelas481", Papel = Arg(OS.GetCmdlineArgs(), "--duas481") ?? "" });
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--cores448") >= 0)
			AddChild(new RoboDasCoresBio448 { Name = "ProvaCores448" });
#endif
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagbio") >= 0)
			AddChild(new RoboDeBioRetrato { Name = "RoboDeBioRetrato" });

		// --diagolhar: OS TRES PEDIDOS VISUAIS do bio-androide -- os olhos da larva, o overlay que faz
		// o corpo brilhar na cinematica, e a morte que vira Super Saiyajin 2. O `--diagbio` fotografa
		// um degrau por vez e **nao alcanca nenhum dos tres**: os olhos sao 4 px (abaixo do piso de 3%
		// dele), a cinematica ele existe pra pular, e a morte precisa de dois corpos no mesmo quadro.
		// Aqui a medida e outra -- injeta-se o defeito e fotografa-se de novo tres quadros depois.
		// Sobe junto do `--bioolhar` do servidor. Ver RoboDeOlharDoBio.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagolhar") >= 0)
			AddChild(new RoboDeOlharDoBio { Name = "RoboDeOlharDoBio" });

		// --diagfilme: A CINEMATICA QUADRO A QUADRO. As tres bancadas de bio acima tiram UMA foto por
		// estado, e o defeito que o dono fotografou (*"ta MUDANDO O CORPO ANTES DA CINEMATICA ACABAR"*)
		// e uma afirmacao sobre ORDEM -- que nao cabe num quadro. Esta filma ~30 amostras por cena e
		// procura o INSTANTE da troca do desenho do corpo. Roda em DUAS racas (o bio, que troca pela
		// ficha na rede, e o Oozaru, que troca pelo catalogo no cliente) pra a regra nao ser um `if` de
		// bio, e a quarta cena roda com o defeito INJETADO, que ela exige ver reprovar.
		// Sobe junto do `--biofilme` do servidor. Ver RoboDeFilmeDoBio.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagfilme") >= 0)
			AddChild(new RoboDeFilmeDoBio { Name = "RoboDeFilmeDoBio" });

		// --diagvestido: a foto do POVO do planeta, vestido. A `--npcteste` ja tranca a regra (a
		// tabela do DM, o funil do jogador, a roupa como funcao pura da semente) -- esta responde a
		// outra metade, que e a unica que o dono ve: o vizinho aparece VESTIDO na tela, e da pra
		// dizer a raca dele pela roupa? A raca do jogador escolhe o planeta pelo berco. Ver
		// RoboDeVestido.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagvestido") >= 0)
			AddChild(new RoboDeVestido { Name = "RoboDeVestido" });

		// --diagcena: a bancada que RODA a cinematica inteira, no relogio da engine, e fotografa ao
		// longo dela. O `--diagforma` ja tranca o ROTEIRO (uma cratera, no beat que assume, sem poeira
		// antes) -- esta responde a outra metade, que e a unica que o dono ve: o buraco APARECEU na
		// tela no fim? caiu raio do comeco ao fim? ha pedra em toda foto? sobrou quadrado marrom?
		// Ver RoboDeCena.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagcena") >= 0)
			AddChild(new RoboDeCena { Name = "RoboDeCena" });

		// --diagbrilhoforma: (2026-10-19) o BRILHO BRANCO da transformacao instantanea e a AURA DE CARGA calada durante a cinematica de
		// forma (e de volta no fim), em foto, com os dois defeitos injetados. Ver RoboDoBrilhoDaForma.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagbrilhoforma") >= 0)
			AddChild(new RoboDoBrilhoDaForma { Name = "RoboDoBrilhoDaForma" });

		// --diagnebulosa: bancada da NUVEM DE GALAXIA do Ultra Instinto. Separada do `--diagforma` de
		// proposito: aquela mede catalogo e texto (e o `Posar` dela pinta o node direto, sem rede),
		// esta veste a forma PELA REDE e tira a foto. Ver RoboDeNebulosa.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagnebulosa") >= 0)
			AddChild(new RoboDeNebulosa { Name = "RoboDeNebulosa" });

		// --diagmostrador: a bancada que FOTOGRAFA a HUD. Os quatro pedidos desta rodada (a barra de
		// Ki acima de 100%, a barra de nutricao, a % de BP efetivo e o multiplicador total) sao todos
		// "o que aparece na tela que o dono olha o tempo todo", e o `--diagnebulosa` responde o
		// primeiro em NUMERO. Numero certo com desenho errado ja aconteceu quatro vezes nesta casa:
		// aqui cada afirmacao sai com a foto do quadro que a sustenta -- e a foto 2 pega HUD e menu P
		// no MESMO quadro, que e literalmente a queixa ("as duas telas discordam"). Ver RoboDeMostrador.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagmostrador") >= 0)
			AddChild(new RoboDeMostrador { Name = "RoboDeMostrador" });

		// --diagbarra (2026-12-01, o pedido 277): o PAINEL DE LUTA do canto, no jeito da foto do dono -- o rosto do personagem, a vida
		// verde-agua com o palha, o Ki de cinco gomos que a 100% pulsa e acima disso e coberto de roxo, o vigor e a nutricao. Mede na foto,
		// com o mundo atras (o HUD escondido) e o rosto (so ele escondido) como referencia, e transforma em SSJ1 no fim. Ver RoboDaBarra.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagbarra") >= 0)
			AddChild(new RoboDaBarra { Name = "RoboDaBarra" });

		// --diagdiagrama (2026-12-01, o pedido 278): o DIAGRAMA DE ATRIBUTOS do menu P (o cartao "Atributos" da aba Stats), no jeito da
		// foto do dono -- um eixo por atributo, a ponta laranja contra o maior deles, a plaqueta com o numero em cada ponta. Mede pela
		// porta e na foto, e monta diagramas soltos com perfis conhecidos (um zerado, um estreito). Ver RoboDoDiagrama.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagdiagrama") >= 0)
			AddChild(new RoboDoDiagrama { Name = "RoboDoDiagrama" });

		// --diagbancada: a BANCADA do mostrador. Onde a `--diagmostrador` FOTOGRAFA pra o olho julgar,
		// esta MEDE -- e mede as duas telas uma contra a outra, pelo TEXTO que cada uma desenhou
		// (`Barra.TextoDeTeste` e `MenuJogo.ValorDesenhado`), que e a unica leitura capaz de separar
		// "as duas telas concordam" de "as duas telas leem o mesmo campo". A ficha entra como terceira
		// opiniao, nunca como as duas.
		//
		// E ela prova que sabe reprovar: depois da rodada real, injeta 22 defeitos conhecidos nas
		// amostras -- o corte em 100% num widget `Barra` de VERDADE, a aba congelada, a % que enxerga a
		// forma, o multiplicador por produto ingenuo, o BP vazando sem scouter -- e exige que as regras
		// nomeadas fiquem vermelhas. Ver RoboDeBancada.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagbancada") >= 0)
			AddChild(new RoboDeBancada { Name = "RoboDeBancada" });

		// --diagpotara (2026-10-23): o PAR DE BRINCOS POTARA que o Kaioshin da -- a grade da Materialize sem os brincos de roupa, o par na
		// mochila com o "Dar" e o "Jogar", o par que fica, a fusao que o gasta. Com fotos. Ver RoboDaPotara.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagpotara") >= 0)
			AddChild(new RoboDaPotara { Name = "RoboDaPotara" });

		// --diagbalao: bancada do BALAO DE FALA sobre a cabeca. Confere o portao de canal (OOC nao
		// e voz de personagem), a busca do corpo pelo NOME que vem no pacote, a quebra de linha, a
		// substituicao com piso de leitura, e as duas coisas que so aparecem com o corpo no ar ou
		// em cena: a subida junto de quem voa e a fala de cinematica alheia. Ver RoboDeBalao.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagbalao") >= 0)
			AddChild(new RoboDeBalao { Name = "RoboDeBalao" });

		// --diagtorneio: o CONVITE DO TORNEIO na tela -- o painel do canto inferior direito, os dois
		// botoes e o prazo, com o torneio aberto de verdade pelo servidor deste processo. Ver RoboDeTorneio.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagtorneio") >= 0)
			AddChild(new RoboDeTorneio { Name = "RoboDeTorneio" });

		// --diagtrava (2026-10-17): a TECLA DE TRAVAR O ALVO no mais perto, apertada de verdade, conferida no cliente e no servidor
		// deste processo. Ver RoboDaTrava.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagtrava") >= 0)
			AddChild(new RoboDaTrava { Name = "RoboDaTrava" });

		// --diagcameratrava (2026-10-31, o pedido 194): a CAMERA DO LOCK-ON -- o meio dos dois, o zoom que afasta em degraus ate o piso do
		// jogador, e a caixa do menu de pausa que a desliga, com as fotos. Ver RoboDaCameraDoLockOn.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagcameratrava") >= 0)
			AddChild(new RoboDaCameraDoLockOn { Name = "RoboDaCameraDoLockOn" });

		// --diagchavesala (2026-10-31, os pedidos 196 e 197): a CHAVE DA SALA DO TEMPO -- o vilao da Terra que a deixa, a mochila, as Black
		// Star e o Super Shenlong que revelam salas, o desejo da chave e a porta que ela abre e quebra, com as fotos. Ver RoboDaChaveDaSala.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagchavesala") >= 0)
			AddChild(new RoboDaChaveDaSala { Name = "RoboDaChaveDaSala" });

		// --diagespacovoo (2026-10-20): NO ESPACO SO SE ANDA VOANDO, na tela -- o corpo local parado no vazio nem tenta o passo, o piloto
		// automatico espera, e voando (ou ao leme) ele anda. Ver RoboDoEspacoSoVoando.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagespacovoo") >= 0)
			AddChild(new RoboDoEspacoSoVoando { Name = "RoboDoEspacoSoVoando" });

		// --diagsomui (2026-10-17): o SOM DO ULTRA INSTINTO fora da estreia, pelo `World.AoMudarForma` e contado no espiao do audio.
		// Ver RoboDoSomDoInstinto.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagsomui") >= 0)
			AddChild(new RoboDoSomDoInstinto { Name = "RoboDoSomDoInstinto" });

		// --diagesfera (v0.4.0): a ESFERA VERDE DO DEMONIC SAIYAN na tela -- no meu corpo e no de quem esta ao lado, e apagando quando a
		// carga se desfaz. Ver RoboDaEsferaDemoniaca.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagesfera") >= 0)
			AddChild(new RoboDaEsferaDemoniaca { Name = "RoboDaEsferaDemoniaca" });

		// --diagovo (2026-10-17): o OVO NO CHAO -- o "Pôr um ovo" desenha o ovo do DM do lado do corpo, e um soco o quebra. Ver RoboDoOvo.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagovo") >= 0)
			AddChild(new RoboDoOvo { Name = "RoboDoOvo" });

		// --diagiaraciais (2026-10-17): a IA usando as ATIVAS DA RACA na tela -- a Ira do Freeza, o desabafo do Lendario e o Demonic do Lendario
		// Primal, pelo laco de producao e com foto de cada uma. Ver RoboDaIaRacial.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagiaraciais") >= 0)
			AddChild(new RoboDaIaRacial { Name = "RoboDaIaRacial" });

		// --diagexecucao (2026-10-17): a ABSORCAO DE EXECUCAO do bio-androide na tela -- a vitima secando nos 5 s e se desfazendo em po, com o
		// contra-exemplo da tela cega e foto de cada passo. Ver RoboDaExecucaoDoBio.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagexecucao") >= 0)
			AddChild(new RoboDaExecucaoDoBio { Name = "RoboDaExecucaoDoBio" });

		// --diaglarva (2026-10-17): a LARVA do bio-androide na tela -- vestida, voando, enterrada (com o contra-exemplo da tela cega) e
		// amadurecida de volta ao degrau, com foto de cada passo. Ver RoboDaLarva.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diaglarva") >= 0)
			AddChild(new RoboDaLarva { Name = "RoboDaLarva" });

		// --diagdnabio (2026-10-17): as SKILLS DO DNA do bio-androide no menu (a escolha pelo botao, com o contra-exemplo do sangue inteiro), a
		// ativa e a passiva escolhidas, a ESTOCADA e o NUCLEO, com foto de cada passo. Ver RoboDoDnaDoBio.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagdnabio") >= 0)
			AddChild(new RoboDoDnaDoBio { Name = "RoboDoDnaDoBio" });
		// --diagpedacos (2026-10-18): o MAJIN DESFEITO, os 30 s inteiros na tela -- os pedacos presos ao chao e o golpe que nao os leva, o arrasto
		// ate o encontro, a `regenerate` e o laco dos quatro ultimos quadros, com foto de cada passo e os dois defeitos injetados. Ver RoboDosPedacos.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagpedacos") >= 0)
			AddChild(new RoboDosPedacos { Name = "RoboDosPedacos" });
		// --diagsono (2026-10-18): o SLEEP DO MAJIN na tela -- a loja e a ficha, o botao, o corpo dormindo EM PE com o "z" (2026-10-19), os 5 s de
		// relogio de verdade, o sono interrompido e os contra-exemplos (a tela que ignora o sono, o corpo deitado da 0.4.1), com foto de cada passo.
		// Ver RoboDoSono.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagsono") >= 0)
			AddChild(new RoboDoSono { Name = "RoboDoSono" });
		// --diagcorposderaca (2026-10-18): os CORPOS DE RACA (uma fila de figurantes, cada um com o seu; a criacao do Saibaman) e os FROST DO
		// TORNEIO (oito vestidos pela porta dos NPCs), com os dois contra-exemplos e foto de cada passo. Ver RoboDosCorposDeRaca.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagcorposderaca") >= 0)
			AddChild(new RoboDosCorposDeRaca { Name = "RoboDosCorposDeRaca" });
		// --diagpesosfreeza (2026-10-18): os PESOS COM ESTADO (dois pesos, dois itens; a aba Equip; o largado com a cara dele) e o DEATH BEAM DO
		// FREEZA numa luta, com os dois contra-exemplos e foto de cada passo. Ver RoboDosPesosEDoFreeza.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagpesosfreeza") >= 0)
			AddChild(new RoboDosPesosEDoFreeza { Name = "RoboDosPesosEDoFreeza" });
		// --diagcapital (2026-10-18): a CAPITAL SHIP -- as maquinas dentro, a explosao que as solta, o leme parado, o rumo sozinho com o aviso de
		// chegada, Namek pela plataforma e o pod meditando; foto de cada passo. Ver RoboDaCapitalShip.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagcapital") >= 0)
			AddChild(new RoboDaCapitalShip { Name = "RoboDaCapitalShip" });
		// --diagsaiyajin (2026-11-01, o pedido 210): a SAGA SAIYAJIN na tela -- o Raditz que chega de pod aos 500 de BP na Terra, a luta, o aviso dos
		// 7 dias, as duas chegadas, o Vegeta que so observa o Nappa e a vitoria que solta Namek; foto de cada passo. Ver RoboDaSagaSaiyajin.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagsaiyajin") >= 0)
			AddChild(new RoboDaSagaSaiyajin { Name = "RoboDaSagaSaiyajin" });
		// --diagginyu (2026-11-05, o pedido 230): O CUI E AS FORCAS GINYU NA SAGA DO FREEZA na tela -- o marco de 20 mil na Terra, os 7 dias, o Cui
		// com o exercito, a queda dele que chama as Forcas Ginyu, as cinco pods lado a lado, um de cada vez, o Freeza que aparece depois com a tropa
		// ainda no planeta, e os seis lado a lado (as folhas, a armadura, o Jeice vermelho e o Recoome maior); foto de cada passo. Ver RoboDasForcasGinyu.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagginyu") >= 0)
			AddChild(new RoboDasForcasGinyu { Name = "RoboDasForcasGinyu" });
		// --diagtempo (2026-11-05, o pedido 230g): O TEMPO PARADO DO GULDO na tela -- o mundo puxado pro marrom e a UI nao, o meu boneco parado e o
		// Guldo andando, e o tempo que volta em 3 s; foto de cada passo. Ver RoboDoTempoParado.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagtempo") >= 0)
			AddChild(new RoboDoTempoParado { Name = "RoboDoTempoParado" });
		// --diagfusaorival (2026-11-01, o pedido 211): a FUSAO DE RIVAIS na tela -- os dois que se declararam rival amigo um do outro fundem
		// pela Potara e o chat diz que a rivalidade deixou a fusao 15% mais forte; foto. Ver RoboDaFusaoDeRivais.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagfusaorival") >= 0)
			AddChild(new RoboDaFusaoDeRivais { Name = "RoboDaFusaoDeRivais" });
		// --diagvidaligada (2026-11-01, o pedido 216): o jogador no trono do Deus da Destruicao, dois Kaioshins de jogador ao lado; um cai e o
		// cartao vermelho acende, o ultimo cai e o Deus cai junto -- foto de cada passo. Ver RoboDaVidaLigada.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagvidaligada") >= 0)
			AddChild(new RoboDaVidaLigada { Name = "RoboDaVidaLigada" });
		// --diagbuu (2026-11-01, o pedido 218): o Majin Boo pela cadeia -- o Fat Boo neutro, a divisao, o Super Boo que absorve, a imagem que
		// cai, o Kid Boo com a esfera rosa, a Terra condenada e o Kid no Ceu; foto de cada passo. Ver RoboDaSagaDoBuu.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagbuu") >= 0)
			AddChild(new RoboDaSagaDoBuu { Name = "RoboDaSagaDoBuu" });
		// (2026-12-18, o pedido 429) As folhas novas na cena do jogo.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagartes429") >= 0)
			AddChild(new RoboDasArtes429());

		// --diagbabidi (2026-11-13, o pedido 232): A NAVE DO BABIDI E O COMECO DA SAGA DO BOO na tela -- o marco de 1,5 bi com a nave que aparece no
		// aviso, os 7 dias, o Pui Pui e o Dabura saindo dela um de cada vez, o Fat Boo que desperta com o Babidi atras dele (que nada atinge e que o
		// segue), a divisao que mata o Babidi, os tres lado a lado (as folhas, sem cabelo e sem olhos de gente) e a nave que vai embora no fim do
		// elo; foto de cada passo. Ver RoboDaSagaDoBabidi.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagbabidi") >= 0)
			AddChild(new RoboDaSagaDoBabidi { Name = "RoboDaSagaDoBabidi" });
		// --diaggosma (2026-11-01, o pedido 219): a gosma do Majin -- larga, aparece, gruda, engole, voa pro Majin com a minha camera e me
		// entrega pro interior dele; quem se solta, a zona que a desfaz, o golpe que a desfaz e a do Super Boo; foto de cada passo. Ver RoboDaGosma.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diaggosma") >= 0)
			AddChild(new RoboDaGosma { Name = "RoboDaGosma" });
		// --diaglinguanpc (2026-11-01, o pedido 221): A LINGUA DO HABITANTE, na tela -- um habitante saiyajin e um terraqueo dizem a mesma
		// frase ao lado de um jogador humano: a do saiyajin chega embaralhada e sem a etiqueta, a do terraqueo inteira; a foto. Ver
		// RoboDaLinguaDoHabitante.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diaglinguanpc") >= 0)
			AddChild(new RoboDaLinguaDoHabitante { Name = "RoboDaLinguaDoHabitante" });
		// --diagpodtanque (2026-10-31, os pedidos 207-209): o shift ao leme, o outro slot que nao herda a nave e o tanque maior; foto de
		// cada passo. UM SO: a volta com o outro personagem passa outra vez por aqui -- ver `RoboDoLemeETanque.Vivo`.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagpodtanque") >= 0 && !RoboDoLemeETanque.Vivo)
			AddChild(new RoboDoLemeETanque { Name = "RoboDoLemeETanque" });
		// --diagesferae (2026-10-18): a ESFERA DO DRAGAO pela tecla E -- a dica de pegar, o contra-exemplo e o E de verdade. Ver RoboDaEsferaNaTeclaE.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagesferae") >= 0)
			AddChild(new RoboDaEsferaNaTeclaE { Name = "RoboDaEsferaNaTeclaE" });
		// --diagkaikai (2026-10-23): a TELA DO KAI KAI -- aberta pelo botao do verbo, o clique, a saida e a chegada com o clarao (o proprio
		// corpo e o de quem esta perto) e o mundo gerado do livro; fotos e contra-exemplos. Ver RoboDoKaiKai.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagkaikai") >= 0)
			AddChild(new RoboDoKaiKai { Name = "RoboDoKaiKai" });
		// --diagtelepatia (2026-12-07, o pedido 312): a JANELA DE ESCOLHA -- as mentes da Telepathy, a caixa da mensagem, o ESC, os graus do
		// Expand_Body, as frases do Magic_Words, o Observe, a idade do Restore_Youth e a janela direta; fotos e contra-exemplos. Ver
		// RoboDaTelepatia.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagtelepatia") >= 0)
			AddChild(new RoboDaTelepatia { Name = "RoboDaTelepatia" });
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagestrelanegra") >= 0)
			AddChild(new RoboDaEstrelaNegra { Name = "RoboDaEstrelaNegra" });
		// --diagestatua (2026-10-22): o menu de criacao do set de esferas, com fotos e o contra-exemplo da forca dividida. Ver RoboDaEstatua.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagestatua") >= 0)
			AddChild(new RoboDaEstatua { Name = "RoboDaEstatua" });
		// --diagsentidos (2026-10-18): o SCOUTER com teto e sem ki divino, e os CINCO NIVEIS do Sense -- fotos e contra-exemplos. Ver RoboDosSentidos.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagsentidos") >= 0)
			AddChild(new RoboDosSentidos { Name = "RoboDosSentidos" });

		// --diagpatrulha (2026-10-31, o pedido 198): a PATRULHA GALACTICA -- o procurado, a nave que pousa, a prisao, o campo de forca, a
		// denuncia, a entrega, o Bills e o Jornal Galactico. Com janela e `--host`. Ver RoboDaPatrulha.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagpatrulha") >= 0)
			AddChild(new RoboDaPatrulha { Name = "RoboDaPatrulha" });

		// --diagsoltos (2026-10-31, o pedido 198g): os VILOES DE SAGA SOLTOS -- o Freeza que invade com o exercito, o Cell que caca o mais
		// forte, a revanche e o jornal. Com janela e `--host`. Ver RoboDosViloesSoltos.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagsoltos") >= 0)
			AddChild(new RoboDosViloesSoltos { Name = "RoboDosViloesSoltos" });

		// --diagcargopg (2026-10-31, o pedido 198i): o CARGO DA PATRULHA -- o requisito, o scouter, a missao, o botao da carta e o foragido.
		// Com janela e `--host`. Ver RoboDoCargoDaPatrulha.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagcargopg") >= 0)
			AddChild(new RoboDoCargoDaPatrulha { Name = "RoboDoCargoDaPatrulha" });
		// --diagrankpg (2026-12-05, o pedido 290): a PATRULHA NA ABA CARGOS -- o cartao, a lista de membros, os botoes Entrar/Sair sem prova de
		// Espirito, o ingles e as fotos. Com janela e `--host`. Ver RoboDaPatrulhaNaAba.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagrankpg") >= 0)
			AddChild(new RoboDaPatrulhaNaAba { Name = "RoboDaPatrulhaNaAba" });
		// --diagitmaestria (2026-10-23): a MAESTRIA do Instant Transmission -- o cartao da aba Sense, a viagem de 3 s, os 0,2 s no meio da luta. Ver RoboDaMaestriaDaTransmissao.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagitmaestria") >= 0)
			AddChild(new RoboDaMaestriaDaTransmissao { Name = "RoboDaMaestriaDaTransmissao" });
		// --diagsenserastro (2026-10-19): a BUSCA e o RASTRO do Sense -- o filtro sem acento, o nome que segue, o selo e a seta do HUD, a pessoa e nao
		// a linha, o rastro que se perde e volta; fotos e contra-exemplos. Ver RoboDoRastro.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagsenserastro") >= 0)
			AddChild(new RoboDoRastro { Name = "RoboDoRastro" });
		// --diagteleporte (2026-10-21): o Instant Transmission pela aba Sense -- o botao, a testa, o piscar, quem medita e o agarrado.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagteleporte") >= 0)
			AddChild(new RoboDaTransmissao { Name = "RoboDaTransmissao" });
		// --diagprovacargo (2026-10-19): a PROVA DO ESPIRITO DO CARGO na tela -- o cartao com a frase da prova, o espirito que se ergue (de
		// aureola, meio transparente), a luta, a vitoria e a derrota com a vergonha; fotos. Ver RoboDaProvaDoCargo.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagprovacargo") >= 0)
			AddChild(new RoboDaProvaDoCargo { Name = "RoboDaProvaDoCargo" });
		// --diagtropa (2026-10-18): o "CHEGAR AGORA" do admin e a TROPA DO FREEZA em Namek -- a armadura, o povo atacado, a esfera pega e a que
		// cai do derrotado, com o contra-exemplo do hostil comum. Ver RoboDaTropa.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagtropa") >= 0)
			AddChild(new RoboDaTropa { Name = "RoboDaTropa" });
		// --diagbebe (2026-10-18): o FILHO QUE NASCE BEBE -- a `Baby Boy` e a `Baby Girl` sem nada por cima, o contra-exemplo do boneco que
		// veste tudo, e o crescer quando a hora acaba. Ver RoboDoBebe.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagbebe") >= 0)
			AddChild(new RoboDoBebe { Name = "RoboDoBebe" });
		// --diagpatriarca (2026-10-19): o GRANDE PATRIARCA DE NAMEK na tela -- a folha dele perto do berco, a dica "[E] Guru", o menu e o
		// despertar no chat. Ver RoboDoPatriarca.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagpatriarca") >= 0)
			AddChild(new RoboDoPatriarca { Name = "RoboDoPatriarca" });
		// --diagservicos (2026-10-19): os SERVICOS DO OUTRO MUNDO na tela -- os tres doadores no lugar deles, o menu E com a lista, o cartao da
		// aba World (que remonta sozinho) e a entrega no Sr. Kaioh; fotos e contra-exemplo. Ver RoboDosServicos.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagservicos") >= 0)
			AddChild(new RoboDosServicos { Name = "RoboDosServicos" });
		// --diagtuffle (2026-10-18): o NEO TUFFLE -- o laboratorio no menu do mainframe, a posse vista pelo dono do corpo (o cabelo
		// branco-acinzentado, a camera que vai junto) e a expulsao quando o corpo cai. Ver RoboDoTuffle.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagtuffle") >= 0)
			AddChild(new RoboDoTuffle { Name = "RoboDoTuffle" });
		// --diaggolpe (2026-10-19): o GOLPE NA TELA E O DO SERVIDOR -- o rotulo "GOLPE LETAL"/"nao-letal" e a tecla seguem a ficha quando o
		// servidor troca o golpe sozinho (o fim do treino, do torneio, da meditacao profunda), com o contra-exemplo do palpite. Ver RoboDoGolpe.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diaggolpe") >= 0)
			AddChild(new RoboDoGolpe { Name = "RoboDoGolpe" });
		// --diagcorpofrost (2026-10-19): o CORPO DA FORMA DO FROST DEMON no lugar do da base -- a 1a e a 2a Evolucao pelo C, sem o corpo de
		// baixo aparecendo em volta, e o contra-exemplo do print do dono. Ver RoboDoCorpoDoFrost.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagcorpofrost") >= 0)
			AddChild(new RoboDoCorpoDoFrost { Name = "RoboDoCorpoDoFrost" });
		// --diagpupilagrade3 (2026-10-19): a pupila BRANCA sem iris do Super Saiyajin Grade 3 na tela, contra o verde do Grade 2, e o
		// contra-exemplo do verde de antes. Ver RoboDaPupilaDoGrade3.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagpupilagrade3") >= 0)
			AddChild(new RoboDaPupilaDoGrade3 { Name = "RoboDaPupilaDoGrade3" });
		// --diagsupermajin (2026-10-23): o SUPER MAJIN do Majin que nao e Corrupted na tela -- o corpo de sempre, a aura rosa, as faiscas do
		// Electric_Majin e a aba Forms com a barra parada no teto do poder (30%, 60%, 100%). Hospedando, com janela. Ver RoboDoSuperMajin.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagsupermajin") >= 0)
			AddChild(new RoboDoSuperMajin { Name = "RoboDoSuperMajin" });

		// --diagpreludio: o FUNDO DA ESTREIA DO SSJ2 na tela de quem vira (dono, 2026-10-24) -- o jogo some atras do corpo, a linha vermelha se
		// abre em fogo, ate 4 s e com a musica do SSJ2 desde o comeco, e depois a cena de sempre. Ver `RoboDoPreludioDoSsj2`.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagpreludio") >= 0)
			AddChild(new RoboDoPreludioDoSsj2 { Name = "RoboDoPreludioDoSsj2" });

		// --diagestreiadivina: as ESTREIAS DIVINAS na tela (dono, 2026-10-25) -- a coluna de luz e a sombra no branco do UI -Sign-, a
		// galaxia que comprime no Perfected e o fogo roxo do Ultra Ego, com fotos. Ver `RoboDaEstreiaDivina`.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagestreiadivina") >= 0)
			AddChild(new RoboDaEstreiaDivina { Name = "RoboDaEstreiaDivina" });

		// --diagcutscene: a CUTSCENE DA PRIMEIRA TRANSFORMACAO (dono, 2026-11-16, o pedido 236) -- as duas faixas pretas e a camera em cortes
		// de zoom inteiro na tela de quem vira, e a esfera de cores invertidas das estreias lendarias, que todos veem; com fotos e regua de
		// pixel. Ver `RoboDaCutscene`.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagcutscene") >= 0)
			AddChild(new RoboDaCutscene { Name = "RoboDaCutscene" });

		// --diagsombra: a SOMBRA VISTA NA TELA -- o portao com muro (a foto do dono de 2026-09-07) e a
		// camera do espectador do torneio, com foto e medida (furos, dobra do leque, lutadores a vista).
		// `--sombralugar Zona,cx,cy` escolhe o portao. Ver RoboDaSombra.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagsombra") >= 0)
		{
			var rs = new RoboDaSombra { Name = "RoboDaSombra" };
			if (Arg(OS.GetCmdlineArgs(), "--sombralugar") is { } lugar) rs.Lugar = lugar;
			AddChild(rs);
		}

		// --diagteto: o CLIMA NAO ENTRA EM CASA -- a neve e a massa medidas no pixel, de dentro e de
		// fora do Banco da Terra, contra o que o SERVIDOR diz que esta sob teto (a area `Inside` do
		// DM). Roda com `--host` e janela. Ver RoboDoTeto.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagteto") >= 0)
			AddChild(new RoboDoTeto { Name = "RoboDoTeto" });

		// --diagtecla: bancada das TECLAS CONFIGURAVEIS. Ela mede uma afirmacao ("a tecla faz
		// exatamente o que o botao faz") comparando os BYTES que chegaram no servidor pelos dois
		// gestos, e um contra-exemplo (o C, o ALT e o E continuam funcionando depois de o registro
		// unificar as teclas). Ver RoboDeTecla -- e leia o aviso sobre o `config.json` no cabecalho
		// dela antes de rodar: e o arquivo desta MAQUINA que ela mexe, e devolve no fim.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagtecla") >= 0)
			AddChild(new RoboDeTecla { Name = "RoboDeTecla" });
		// --diagcparado (2026-12-05, o pedido 288): o C apertado ANDANDO para o corpo no lugar exato, sem o recuo da correcao do servidor
		// -- o passo andado sai antes da carga. Modo host. Ver RoboDoCParado.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagcparado") >= 0)
			AddChild(new RoboDoCParado { Name = "RoboDoCParado" });

		// --diagmudez: a bancada da MUDEZ DOS ATALHOS -- o pedido do dono de que nenhuma tecla de
		// jogador dispare durante um embate. Ela aperta as DEZESSETE, uma linha cada, dentro dos DOIS
		// embates e fora deles (o contra-exemplo), e confere que a letra do quick time event e o
		// movimento continuam vivos. Sobe junto do `--mudezteste` do servidor, que e quem poe os
		// embates de verdade de pe. Ver RoboDeMudez.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagmudez") >= 0)
			AddChild(new RoboDeMudez { Name = "RoboDeMudez" });
		// --diagmentelista (2026-10-27, o pedido 124c): a LISTA DA MENTE na tela -- as categorias com as fotos, a escolha, a vitoria que
		// devolve a lista. Modo host + JANELA. Ver RoboDaMenteLista.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagmentelista") >= 0)
			AddChild(new RoboDaMenteLista { Name = "RoboDaMenteLista" });
		// --diagaprendiz (2026-10-19): o APRENDIZ DE KAIOSHIN na tela -- o cartao do convite, a arvore na aba Learning, a lista do
		// Dismiss Apprentice e o fim do vinculo; fotos. Ver RoboDoAprendiz.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagaprendiz") >= 0)
			AddChild(new RoboDoAprendiz { Name = "RoboDoAprendiz" });
		// --diagritualkai (2026-10-23): o RITUAL MISTICO DO VELHO KAIOHSHIN na tela -- o botao do Kaioshin, o cartao do convite, os dois
		// parados com o progresso, a forma Potential Unleashed na aba Forms; em portugues e em ingles, com fotos. Ver RoboDoRitualDoKaioshin.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagritualkai") >= 0)
			AddChild(new RoboDoRitualDoKaioshin { Name = "RoboDoRitualDoKaioshin" });

		// --porta: bancada AO VIVO das portas. Anda contra a porta mais proxima e narra o que
		// mede -- fechada bloqueia e cega, abriu ao encostar, atravessou, fechou sozinha. Sobe
		// junto do `--portateste` no servidor, que faz nascer colado numa.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--porta") >= 0)
			AddChild(new RoboDePorta { Name = "RoboDePorta" });

		// --diagclash: bancada do ZANZO CLASH. Ela MEDE, mas nao briga -- o embate so comeca com
		// dois lutadores se acertando ao mesmo tempo, entao ela vem acompanhada do robo de soco
		// (aqui e do outro lado). Ver RoboDeEmbate pro comando das duas pontas.
		// --diagpoeira: bancada da POEIRA. Vem com `--quebrarteste N` no servidor, e com N MAIOR que
		// o teto de efeitos vivos -- e o unico jeito de provar que o teto dispara.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagpoeira") >= 0)
			AddChild(new RoboDePoeira { Name = "RoboDePoeira" });

		// --diagdecalque: bancada dos DECALQUES DE CHAO. Vem com `--quebrarteste N` no servidor, que
		// derruba cenario -- e e a queda que pinta a terra revirada em volta.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagdecalque") >= 0)
			AddChild(new RoboDeDecalque { Name = "RoboDeDecalque" });

		// --diagtrilhabicho (2026-12-05, o pedido 287): o RASTRO DO CORPO REMOTO ARREMESSADO nasce debaixo do corpo DESENHADO, e nao a
		// frente dele -- bicho, NPC, os rumos, o pouso, as guardas e o prazo, com fotos. Precisa de `--host` e janela. Ver
		// RoboDaTrilhaDoBicho.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagtrilhabicho") >= 0)
			AddChild(new RoboDaTrilhaDoBicho { Name = "RoboDaTrilhaDoBicho" });

		// --diagcenario: bancada do ESTRAGO QUE CHEGA DE UMA VEZ. Vem com `--cenarioteste --quebrarteste N`
		// no servidor: N celulas caem AO VIVO no nascimento (com poeira), o servidor leva o corpo a Namek
		// e o traz de volta, e o robo mede a volta -- retrato unico, sem poeira, terra revirada sem
		// duplicar, e a reaplicacao por pedaco. Ver RoboDeCenario.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagcenario") >= 0)
			AddChild(new RoboDeCenario { Name = "RoboDeCenario" });

		// --diaglenha: a ARVORE QUE CAI A SOCO E REBROTA, do lado do cliente -- o soco de verdade, o tile da que
		// volta (e a foto da copa, com janela), a colisao nas duas pontas, a ida e volta de planeta e a que nasce
		// noutro chao. Precisa do modo host e do `--campoteste`. Ver RoboDeLenha.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diaglenha") >= 0)
			AddChild(new RoboDeLenha { Name = "RoboDeLenha" });

		// --diagmobilia: bancada do MOVEL SOBRE A CADEIRA. Vem com `--mobiliateste` no servidor (o corpo
		// nasce abaixo do banco do castelo de Vegeta) e, com janela, tira a foto. Ver RoboDeMobilia.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagmobilia") >= 0)
			AddChild(new RoboDeMobilia { Name = "RoboDeMobilia" });

		// --diagmembroperdido: a bancada que FOTOGRAFA a amputacao em combate. A `--diagdecalque`
		// acima prova a maquina (a folha carrega, as dez pecas acham o recorte); esta prova o
		// PIXEL, e por isso ela precisa de JANELA, de golpe LETAL e de duas vitimas de verdade --
		// ela nao chama efeito nenhum, ela espera o `HitEvent` de uma briga. Anda junto de um
		// `--socar` no MESMO processo (ele bate; ela so escolhe alvo e mira). Ver
		// RoboDeMembroPerdido e `testar-membro-perdido.bat`.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagmembroperdido") >= 0)
		{
			// `--membrofase N`: comeca na fase N (0 = bracos, 1 = pernas). Ver
			// RoboDeMembroPerdido.FaseInicial -- existe porque as duas vitimas podem nascer longe
			// uma da outra, e a fase B sozinha ainda responde o roteiro do dono.
			_ = int.TryParse(Arg(OS.GetCmdlineArgs(), "--membrofase"), out int faseM);
			AddChild(new RoboDeMembroPerdido { Name = "RoboDeMembroPerdido", FaseInicial = faseM });
		}

		// --diagrastro: a bancada que FOTOGRAFA os quatro sentidos do rastro da agua. Vem com
		// `--aguanoar` e `--vooteste` no servidor (o corpo nasce no ar sobre o meio do lago). A
		// `--diagdecalque` ja le o RECORTE que a onda recebeu; so a foto responde se o recorte
		// certo esta desenhado certo -- que e a queixa que o dono mandou EM FOTO. Ver
		// RoboDeRastroDaAgua e `testar-rastro.bat`.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagrastro") >= 0)
			AddChild(new RoboDeRastroDaAgua { Name = "RoboDeRastroDaAgua" });

		// --diagraio: as TRES FOTOS dos tres pedidos desta rodada -- o NPC que nao anda na
		// cinematica (com o rastro de posicao ao lado, nos tres momentos), o raio cruzando a margem
		// de um lago (sulco no seco, onda no molhado) e o corpo LEVADO pelo feixe em tres quadros.
		// Vem com `--aguateste` no servidor (o corpo nasce na beira do lago, no seco e virado pra
		// agua) e PRECISA de janela: no headless o `GetImage` volta vazio. As bancadas sem foto
		// (`--projetilteste` 8/9/10, `--iateste` 7b/7c/7d, `--diagdecalque`) ja medem estes mesmos
		// tres pedidos em numero e em byte; esta responde so a metade que o dono ve. Ver
		// RoboDeFotoDoRaio.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagraio") >= 0)
			AddChild(new RoboDeFotoDoRaio { Name = "RoboDeFotoDoRaio" });

		// --diagmesa: A MESA DE ATAQUES DE KI vista na tela (dono, 2026-09-15) -- a grade de artes em
		// miniatura recortada pelo tipo, a previa viva do tiro e a cor do ki indo ao servidor e voltando
		// pelo `PeerLook`. Precisa de `--host` (a cor guardada e lida do servidor no mesmo processo) e de
		// JANELA (as fotos). Ver RoboDaMesaDeKi.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagmesa") >= 0)
			AddChild(new RoboDaMesaDeKi { Name = "RoboDaMesaDeKi" });

		// --diagembateki: AS FOTOS DA COLISAO DE KI -- os dois feixes se empurrando (o feixe de quem
		// acerta ESTICA, o do outro ENCOLHE) e a explosao do empate de 15 s, com os dois corpos sendo
		// jogados pra tras. Irma da `--embatekiteste` (87 afirmacoes, sem janela) e a metade que aquela
		// nao pode ter: entre o `Feixe.Pos` do servidor e o feixe desenhado ha o snapshot, o
		// `ProjetilDesenhado` e a interpolacao, e a bancada de numero ficaria verde com os dois feixes
		// desenhados do mesmo tamanho. Precisa de `--host` (quem tem projetil e disputa e o servidor) e
		// de JANELA (no headless o `GetImage` volta vazio). Ver RoboDeFotoDoEmbateDeKi e
		// `testar-colisao-de-ki.bat`.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagembateki") >= 0)
			AddChild(new RoboDeFotoDoEmbateDeKi { Name = "RoboDeFotoDoEmbateDeKi" });

		// --diagboca: DE ONDE O FEIXE SAI E EM QUE CAMADA ELE E DESENHADO, fotografado. E a resposta
		// da queixa que o dono mandou EM FOTO ("os beams tao saindo DE CIMA do personagem, deveriam
		// sair DA FRENTE dele, NA FRENTE DO SPRITE deles"), e ela mede as DUAS leituras da frase: o
		// ponto de nascimento e a ordem de desenho. A familia 1-bis da `--projetilteste` ja mede a
		// primeira em numero -- e le o `Pos` do SERVIDOR, entao nao ve camada, nao ve altura e nao ve
		// a cauda do raio canalizado, que sao as tres coisas que aparecem so na tela. O par de fotos
		// e tirado com a ARVORE PAUSADA (a tela com o tiro, e a mesma tela com o node do tiro
		// escondido), entao a mascara e exatamente o que aquele tiro pintou -- e nao o boneco trocando
		// de pose. Precisa de `--host`, de JANELA e de `--horateste 0.5` (de dia a `LuzDeKi` nao
		// acende, e luz entraria na mascara como tinta). Ver RoboDeBocaDeCano e `testar-boca.bat`.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagboca") >= 0)
			AddChild(new RoboDeBocaDeCano { Name = "RoboDeBocaDeCano" });

		// --diagpose: A POSE DO CORPO COM O RAIO NA MAO, fotografada. Irma da `--diagraio` acima e a
		// outra metade dela: aquela fotografa o que o TIRO faz (rastro, agua, quem ele leva) e o
		// corpo dela nem entra no canal -- ela dispara pelo `Disparar` direto. Esta fotografa o
		// ATIRADOR: os quadros de um tiro de verdade, a pose durando o canal inteiro, as tres saidas,
		// a direcao, e o corpo de um NPC. A familia 4b da `--projetilteste` ja mede tudo isso em
		// NUMERO e **passaria verde com a folha desenhando o mesmo boneco nas duas poses** -- entre a
		// `Pose.Canalizando` e o pixel ha o fio, o `World`, o `LocalPlayer` e a escada do `Escolher`.
		// Precisa de `--host` (quem tem canal e o servidor) e de JANELA (no headless o `GetImage`
		// volta vazio). Ver RoboDeFotoDaPose e `testar-pose-do-raio.bat`.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagpose") >= 0)
			AddChild(new RoboDeFotoDaPose { Name = "RoboDeFotoDaPose" });

		// --diagcorpos: OS TRES PEDIDOS DO DONO, FOTOGRAFADOS -- dois corpos colidindo, alguem
		// sendo CARREGADO no ar, e o cadaver no chao antes e depois do enterro. A irma dela e a
		// `--doiscorposteste` (servidor, headless, 236 provas com oito defeitos injetados), e esta
		// e a metade que aquela nao pode ter: entre a caixa dos pes do servidor e o pixel ha o
		// snapshot, o `World`, a interpolacao do corpo remoto e o Y-sort -- e aquela ficaria verde
		// com o corpo desenhado atravessando o outro na tela. Precisa de `--host` (quem tem colisao
		// e o servidor) e de JANELA (no headless o `GetImage` volta vazio). Ver RoboDeColisao e
		// `ver-dois-corpos.bat`.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagcorpos") >= 0)
			AddChild(new RoboDeColisao { Name = "RoboDeColisao" });

		// --diagfotofusao: A FUSAO, FOTOGRAFADA -- a UNICA `FusionLight` no meio dos dois corpos (e a
		// janela LIMPA entre dois estouros dela), o corpo completamente branco no climax, a METAMORO e a
		// POTARA lado a lado (roupa e cabelo diferem) e o SSJ4 de cabelo vermelho. A irma dela e a
		// `--fusaoduplateste` (servidor, headless, 157 provas com defeitos injetados), e esta e a metade
		// que aquela nao pode ter: aquela ficaria
		// verde com a fusao desenhada careca e de calcao -- entre o `LookDeFusao` do servidor e o pixel
		// ha o `PeerLook`, o `_fusaoDaZona` do `World`, a pilha de camadas do `CharacterVisual`, o
		// `CabelosDeForma` e o shader do corpo. Precisa de `--host` (quem funde e o servidor) e de
		// JANELA (no headless o `GetImage` volta vazio). Ver RoboDeFotoDeFusao,
		// `GameServer.FotoDaFusao.cs` e `ver-a-fusao.bat`.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagfotofusao") >= 0)
			AddChild(new RoboDeFotoDeFusao { Name = "RoboDeFotoDeFusao" });

		// --diagborrao: O BORRAO DO DASH, FOTOGRAFADO -- os dois relatos do dono sobre o dash do NPC
		// ("npcs quando usam DASH n ficam com o EFEITO DE BLUR igual os jogadores" e "o RANGE DO
		// TELEPORTE DO DASH ta mt grande"), medidos em PIXEL. A irma dela e a `--borraoteste`
		// (servidor, headless, 41 provas com sete defeitos injetados), e esta e a metade que aquela
		// nao pode ter: tudo o que aquela ve e estado de servidor, e ela ficaria verde com o borrao
		// nunca desenhado na tela -- entre o `S2C.Zanzo` e o pixel ha o fio, o `World.AoPiscar`, a
		// escolha da origem no `LocalPlayer` e o `RastroDeCorrida` esperando a posicao de CHEGADA.
		// Fotografa o NPC e o jogador arrancando NO MESMO QUADRO, com um terceiro corpo parado na
		// faixa de baixo como contra-exemplo dentro da mesma foto. Precisa de `--host` (quem manda o
		// NPC arrancar e o servidor) e de JANELA (no headless o `GetImage` volta vazio). Ver
		// RoboDeBorrao e `ver-o-borrao.bat`.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagborrao") >= 0)
			AddChild(new RoboDeBorrao { Name = "RoboDeBorrao" });

		// --diagmiragem: A MIRAGEM POR ONDE PASSO -- o relato do dono "ele n fica criando miragem por onde passo, ele fica
		// criando miragem no ultimo local q usei o zanzoken/after image". O corpo LOCAL usava a marca do ultimo soco ou
		// piscada pra TODO salto anunciado, inclusive as miragens da Zanzoken Afterimage. Mede a miragem do proprio corpo
		// contra a origem que o servidor mandou, com uma rodada do defeito injetado. Precisa de `--host` e da Afterimage
		// (`--skillteste /datum/skill/ki/Afterimage`); NAO precisa de janela. Ver RoboDaMiragemPorOndePasso.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagmiragem") >= 0)
			AddChild(new RoboDaMiragemPorOndePasso { Name = "RoboDaMiragemPorOndePasso" });

		// --diagvariedade: a VARIEDADE dos ataques de ki, fotografada com o tiro SAINDO DA MAO. A
		// `--diagartedeki` (la em cima, sem rede) monta os `ProjetilDesenhado` com a mao e ja prova a
		// tabela, as folhas e o pixel; esta atravessa o caminho inteiro que aquela pula -- o verb, o
		// gate da skill, o `Canalizar`/`Disparar`, o `ushort` do anuncio de nascimento e o
		// `AoNascerTiro` -- disparando uma tecnica por folha do catalogo pelo MESMO `UsarHabilidade`
		// do jogador, e comparando os recortes todos contra todos. Precisa de `--host` (quem tem
		// projetil e o servidor) e de JANELA (no headless o `GetImage` volta vazio). Ver
		// RoboDeVariedadeDeKi.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagvariedade") >= 0)
			AddChild(new RoboDeVariedadeDeKi { Name = "RoboDeVariedadeDeKi" });

		// --diagvoo: bancada do VOO. Vem com `--vooteste` no servidor, que da a skill de voo (sem
		// ela nao ha o que medir) e tira o freeflight do admin (sem isso o custo mediria zero).
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagvoo") >= 0)
			AddChild(new RoboDeVoo { Name = "RoboDeVoo" });

		// --diagrolagem: a ROLAGEM DO CENARIO -- o relato *"andando pros lados o personagem fica
		// borrado/tremendo, pra cima e pra baixo fica liso"*. Anda nos quatro rumos e mede, quadro a
		// quadro, de quanto em quanto o cenario PODE se mover (o erro de quantizacao entre `_pos` e o
		// no desenhado, em pixel de tela), fechando na FOTO: correlaciona quadros consecutivos e cobra
		// que o pixel tenha andado o que a transformacao de canvas prometeu.
		//
		// Precisa de `--host` (sem mundo nao ha cenario pra rolar) e de JANELA -- no headless a fase da
		// foto se declara nao-medida em vez de passar de graca. Ver RoboDeRolagem.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagrolagem") >= 0)
			AddChild(new RoboDeRolagem { Name = "RoboDeRolagem" });

		// --diagagua: bancada da AGUA, a que OLHA. Anda contra o lago a pe, nada por cima dele, voa
		// por cima do MESMO ponto e fotografa os tres -- mais o soco na agua e o vizinho da outra
		// margem. Vem com `--aguateste` no servidor (que poe o corpo na beira e o vizinho do outro
		// lado) e precisa de JANELA: headless nao renderiza e as fotos saem vazias.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagagua") >= 0)
			AddChild(new RoboDeAgua { Name = "RoboDeAgua" });

		// --diagetapa (2026-10-21): a lista de formas do chefe na aba Learning, e o corpo nascido
		// nessa forma dentro da mente. Precisa de janela pra foto e de --host (o palco planta as lembrancas).
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagetapa") >= 0)
			AddChild(new RoboDaEtapa { Name = "RoboDaEtapa" });

		// --fotodamente: a FOTO da dimensao mental (o relato A do dono). Medita, mergulha e salva o
		// pixel -- com a cor media e a fracao de branco medidas no relatorio, pra a prova nao depender
		// de alguem abrir a pasta. Precisa de JANELA (headless nao renderiza).
		//
		// RODE DUAS VEZES: a segunda com `--menteantiga` nas DUAS pontas, que devolve o jogo ao estado
		// em que o dono o encontrou (o z24 do BYOND). Uma foto de um quarto branco nao prova que ele
		// mudou; o par prova. Ver RoboDaMente.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--fotodamente") >= 0)
			AddChild(new RoboDaMente { Name = "RoboDaMente" });

		// --diagmergulho: O MERGULHO INTEIRO, PELO GESTO DO JOGADOR -- os quatro pedidos desta rodada
		// (a telinha da tecla M, a gota na ida, a gota na volta por vitoria mas NAO no soco, e a mente
		// sem borda por pedaco) num caminho so. Ela e o meio que faltava entre as quatro bancadas que
		// ja existiam: a `--presoteste` mede a planta sem ninguem meditando, a `--menteviva` atravessa
		// a onda de proposito, a `--diaggota` chama o shader na mao sem rede e a `--fotodamente` para
		// na foto. Precisa de `--host` (as familias perguntam a AUTORIDADE) e de JANELA (as de pixel
		// dizem que nao mediram no headless, em vez de passar de graca).
		//
		// `--mergulhofamilia N`: roda UMA familia so. Existe pras duas injecoes que sao de FONTE (a
		// coleira e a folga de descarte do pintor) -- com ela, uma rodada de defeito custa meio minuto
		// em vez de quatro. Ver RoboDoMergulho e `ver-o-mergulho.bat`.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagmergulho") >= 0)
		{
			_ = int.TryParse(Arg(OS.GetCmdlineArgs(), "--mergulhofamilia"), out int familiaDoMergulho);
			AddChild(new RoboDoMergulho { Name = "RoboDoMergulho", SoAFamilia = familiaDoMergulho });
		}

		// --diagcachezona: O CACHE DE ZONAS NAO ACUMULA PLANETA. Entra e sai da MESMA zona gerada varias
		// vezes -- a mente pelos dois pacotes da telinha, e um mundo sorteado pousando e decolando -- e
		// conta, a cada volta, quantos nodes de zona sao filhos do `World` e quantos deles ninguem mais
		// guarda (`World.CensoDeZonasDeTeste`). Fecha com o defeito de antes injetado de volta
		// (`World.ZonaRepetidaSemSoltarDeTeste`): um planeta orfao a mais por volta. Precisa de `--host`
		// (quem poe o corpo na orbita de um mundo sorteado e a autoridade) e NAO precisa de janela: o que
		// ela conta e node e memoria, nao pixel. Ver RoboDoCacheDeZona.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagcachezona") >= 0)
			AddChild(new RoboDoCacheDeZona { Name = "RoboDoCacheDeZona" });

		// --diagreflexo: A FICHA DO CORPO ERGUIDO. O reflexo da mente e a copia do Splitform nascem pelo
		// pacote do jogador e a bancada cobra a aparencia deles do fio ate o pixel -- com o segundo
		// escritor do `PeerLook` (o defeito de 2026-10-08) injetado de volta como contra-exemplo. Precisa
		// de `--host` (quem diz qual corpo foi erguido e a autoridade) e de JANELA pro olho do pixel.
		// Ver RoboDoReflexo.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagreflexo") >= 0)
			AddChild(new RoboDoReflexo { Name = "RoboDoReflexo" });

		// --diagvolta: bancada da VOLTA DO PLANETA. Anda ate a beirada e confere que sai pela outra.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagvolta") >= 0)
			AddChild(new RoboDeVolta { Name = "RoboDeVolta" });

		// --diagtrilha: bancada da TRILHA. Roda os roteiros do dono no jogo -- olhar o tema do lugar,
		// bater, deixar a tag cair, transformar, transformar DENTRO da briga, deixar a tag cair com o
		// ESC aberto -- e escreve o diario de trocas de faixa. E a unica que exercita o FIM NATURAL de
		// uma faixa (o `Finished` do Godot), que e o caminho de onde a queixa da musica de menu em
		// laco nasceu. Rode-a DUAS vezes, com `--raca Saiyan` e com `--raca Demon`: a primeira nasce num
		// lugar com a musica dos planetas (o rodizio, 2026-10-16) e a segunda no Inferno, que tem tema
		// proprio -- e e o par das duas que prova de quem e a camada de baixo. `--lugaremlaco` e o controle
		// do rodizio. Ver RoboDeTrilha.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagtrilha") >= 0)
			AddChild(new RoboDeTrilha { Name = "RoboDeTrilha" });

		// --diagfimdecombate (2026-12-12, o pedido 367): QUEM MATOU SAI DO COMBATE, no cliente. Um MODO da RoboDeTrilha (o mesmo diario de
		// trocas de faixa): soca um alvo de bancada ate a tag subir, mata-o e confere que o espelho da tag cai na hora e que a musica de
		// luta para pelo pacote do servidor (`S2C.FimDoCombate`), e nao pelo relogio. Precisa de `--host` (o palco e o servidor deste
		// processo, `GameServer.TrilhaPalco.cs`). `--fimdecombatesurdo` e a contraprova: o cliente ignora o pacote, e a bancada reprova.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagfimdecombate") >= 0)
			AddChild(new RoboDeTrilha { Name = "RoboDeTrilha", ModoFimDoCombate = true });

		// --diagceu: bancada do CEU E DA LUA. Confere que a hora vem do servidor, que cada planeta
		// corre o proprio dia e que a fase da lua vira no ANOITECER (e nao no meio da noite). Anda
		// junto do `--luateste` no servidor -- sem ele a lua cheia so volta a cada tres horas.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagceu") >= 0)
			AddChild(new RoboDeLua { Name = "RoboDeLua" });

		// --diagsubzonas: o ceu do Lookout igual ao da Terra, a caverna sem a chuva, o Lookout na destruicao
		// da Terra e a decolagem pro espaco. Ver RoboDeSubZonas.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagsubzonas") >= 0)
			AddChild(new RoboDeSubZonas { Name = "RoboDeSubZonas" });

		// --diagclima: bancada do CLIMA. Confere que cada planeta sorteia da lista DELE (a do DM),
		// que as duas pontas chegam ao mesmo ceu sem trocar byte, que o custo das particulas e
		// fixo e que a nuvem apaga a lua. Anda junto do `--climateste <tipo>` no servidor.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagclima") >= 0)
			AddChild(new RoboDeClima { Name = "RoboDeClima" });

		// --fluidez <a|b>: a FLUIDEZ DO CORPO REMOTO com DOIS PROCESSOS e corpo de verdade. `a` anda,
		// corre e voa em pernas retas segurando as acoes reais; `b` grava, quadro a quadro, o passo
		// da posicao desenhada do `RemotePlayer` de `a` e aplica os criterios do laboratorio
		// (`--diagfluidez`). `--fluidezalvo <nome>` diz ao B quem olhar. Ver RoboDeFluidez.
		if (Arg(OS.GetCmdlineArgs(), "--fluidez") is { } papelFluidez)
		{
			var rf = new RoboDeFluidez
			{
				Name = "RoboDeFluidez",
				Papel = papelFluidez,
				Alvo = Arg(OS.GetCmdlineArgs(), "--fluidezalvo") ?? "",
				Rotulo = Arg(OS.GetCmdlineArgs(), "--fluidezrotulo") ?? papelFluidez,
				Saida = Arg(OS.GetCmdlineArgs(), "--fluidezsaida") ?? "",
			};
			if (double.TryParse(Arg(OS.GetCmdlineArgs(), "--fluidezduracao"),
								System.Globalization.NumberStyles.Float,
								System.Globalization.CultureInfo.InvariantCulture, out double segFl))
				rf.Duracao = segFl;
			AddChild(rf);
		}

		// --trailer <cena>: o DIRETOR DO TRAILER. Nao e bancada -- nao confere nada: arruma o palco
		// (lugar aberto, hora, clima, figurino, quem contracena, camera) e deixa o jogo rodar enquanto
		// a captura de video grava de fora. Precisa de `--host` (as janelas de palco sao do servidor
		// deste processo). Ver RoboDoTrailer e `GameServer.Trailer.cs`.
		if (Arg(OS.GetCmdlineArgs(), "--trailer") is { } cenaDoTrailer)
			AddChild(new RoboDoTrailer
			{
				Name = "RoboDoTrailer",
				Cena = cenaDoTrailer,
				Arg = Arg(OS.GetCmdlineArgs(), "--trailerarg") ?? "",
			});

		// --dois <a|b>: bancada de DOIS PROCESSOS. `a` se transforma, `b` olha o corpo alheio e
		// fotografa. Os tres defeitos de corpo REMOTO (forma que nao chega a quem entrou depois,
		// contorno aceso sem Ki, aura solta) nao aparecem com um cliente so -- as bancadas de um
		// processo forjam fantasmas e chamam os handlers na mao, o que prova a funcao e nao a
		// corrida entre o canal confiavel e o snapshot. Ver RoboDeDoisCorpos.
		if (Arg(OS.GetCmdlineArgs(), "--dois") is { } papel)
		{
			var rd = new RoboDeDoisCorpos
			{
				Name = "RoboDeDoisCorpos",
				Papel = papel,
				Forma = Arg(OS.GetCmdlineArgs(), "--doisforma") ?? "",
				Rotulo = Arg(OS.GetCmdlineArgs(), "--doisrotulo") ?? papel,
				Conta = Arg(OS.GetCmdlineArgs(), "--conta") ?? "",
			};
			if (double.TryParse(Arg(OS.GetCmdlineArgs(), "--doisatraso"),
								System.Globalization.NumberStyles.Float,
								System.Globalization.CultureInfo.InvariantCulture, out double segD))
				rd.Atraso = segD;
			if (double.TryParse(Arg(OS.GetCmdlineArgs(), "--doisvoar"),
								System.Globalization.NumberStyles.Float,
								System.Globalization.CultureInfo.InvariantCulture, out double segV))
				rd.Voar = segV;
			if (double.TryParse(Arg(OS.GetCmdlineArgs(), "--doiscarga"),
								System.Globalization.NumberStyles.Float,
								System.Globalization.CultureInfo.InvariantCulture, out double segC))
				rd.Carga = segC;
			// `--doissoltar`: o segundo em que o A larga o C. E a VOLTA da regra do contorno -- sem
			// soltar, a bancada mede o interruptor acendendo e nunca desligando com a forma no corpo.
			if (double.TryParse(Arg(OS.GetCmdlineArgs(), "--doissoltar"),
								System.Globalization.NumberStyles.Float,
								System.Globalization.CultureInfo.InvariantCulture, out double segS))
				rd.Soltar = segS;
			// `--doisficha`: o segundo em que a FICHA volta a passar por cima da forma. No A e a hora do
			// `admin_ir` (que faz o servidor reemitir o `PeerLook`); no B e a expectativa de que ele
			// chegue num corpo que ja existe. Vai nos DOIS processos -- ver `RoboDeDoisCorpos.Ficha`.
			if (double.TryParse(Arg(OS.GetCmdlineArgs(), "--doisficha"),
								System.Globalization.NumberStyles.Float,
								System.Globalization.CultureInfo.InvariantCulture, out double segF))
				rd.Ficha = segF;
			if (int.TryParse(Arg(OS.GetCmdlineArgs(), "--doisfim"), out int nFim)) rd.Fim = nFim;
			AddChild(rd);
		}

		// --vida <a|b>: bancada do SIGILO DA VIDA ALHEIA, tambem de DOIS PROCESSOS. O `a` apanha, se
		// cura no meio da rodada e mede a PROPRIA vida (o contra-exemplo); o `b` olha aquele mesmo
		// corpo e prova que o NUMERO nao chegou nele -- so o GRAU de ferida. Nao cabe num processo
		// so pela mesma razao do `--dois`: a pergunta e sobre o que UM cliente sabe do corpo do
		// OUTRO, e com um processo os dois lados sao a mesma memoria.
		//
		// EXIGE `--feridateste` no servidor: a amputacao do nascimento e o caso pronto da familia do
		// membro arrancado (decepar de verdade depende de golpe letal em membro ja zerado, e bancada
		// que so as vezes arranca um braco nao mede nada nas outras vezes). Ver RoboDeSigiloDeVida.
		if (Arg(OS.GetCmdlineArgs(), "--vida") is { } papelDaVida)
		{
			var rv = new RoboDeSigiloDeVida
			{
				Name = "RoboDeSigiloDeVida",
				Papel = papelDaVida,
				// O NOME DO OUTRO, e nao "o primeiro do snapshot": o berco tem NPC (ver
				// `World.IdPeloNome`). Vai nos DOIS processos, com o nome trocado.
				Alvo = Arg(OS.GetCmdlineArgs(), "--vidaalvo") ?? "",
				Conta = Arg(OS.GetCmdlineArgs(), "--conta") ?? "",
			};
			if (double.TryParse(Arg(OS.GetCmdlineArgs(), "--vidafim"),
								System.Globalization.NumberStyles.Float,
								System.Globalization.CultureInfo.InvariantCulture, out double segVida))
				rv.Fim = segVida;
			AddChild(rv);
		}

		// --vista <a|b>: a VISTA POR ALTURA, com DUAS TELAS. O pedido do dono -- *"pessoas mt abaixo
		// da sua altura N CONSEGUIRIAM TE VER, mas pessoas em ALTURAS MAIORES q vc CONSEGUEM TE
		// VER"* -- e uma regra ASSIMETRICA, e assimetria so se prova comparando duas telas no mesmo
		// instante: numa o corpo esta, na outra nao. Num processo so os dois lados sao a mesma
		// memoria, e o `--diagvoo` (que ja cobre a regra pura) ficaria verde mesmo se o `World`
		// nunca chamasse `Voo.Enxerga` -- que foi exatamente o que aconteceu por meses.
		//
		// A tabela de expectativa dela e escrita A MAO e NAO chama `Voo.Enxerga`: comparar a tela
		// com a funcao que se julga fica verde com as duas erradas igual. Ver RoboDeVista e
		// `testar-vista.bat`.
		//
		// EXIGE `--vooteste` (a skill) e `--bpteste` (o tanque de Ki que segura o corpo no ar
		// durante a rodada inteira) no servidor.
		if (Arg(OS.GetCmdlineArgs(), "--vista") is { } papelDaVista)
		{
			var rvi = new RoboDeVista
			{
				Name = "RoboDeVista",
				Papel = papelDaVista,
				// O NOME DO OUTRO, e nao "o primeiro do snapshot" -- o berco tem NPC. Mesma
				// armadilha do `--vida` e do `--morte`.
				Alvo = Arg(OS.GetCmdlineArgs(), "--vistaalvo") ?? "",
			};
			if (double.TryParse(Arg(OS.GetCmdlineArgs(), "--vistafim"),
								System.Globalization.NumberStyles.Float,
								System.Globalization.CultureInfo.InvariantCulture, out double segVista))
				rvi.Fim = segVista;
			AddChild(rvi);
		}

		// --morte <a|b>: a MORTE VISTA DE FORA, tambem de DOIS PROCESSOS. O `a` morre (de soco letal
		// alheio, nao de bandeira) e conta pra que zona a morte o levou; o `b` hospeda, MATA no
		// combate e FOTOGRAFA a cabeca do morto, do lado da cabeca de um vivo.
		//
		// Nao cabe num processo so, e pela razao mais simples que existe: a auréola e um sinal pros
		// OUTROS. As duas bancadas que ela ja tinha nao a olham -- a `--alemteste` e headless (mede
		// o byte, nunca desenha) e o bloco do `--diagforma` chama `MostrarAureola` na mao num boneco
		// local, que prova a funcao e nao o percurso. Ver RoboDeMorteVista e `ver-a-morte.bat`.
		//
		// EXIGE `--vooteste` no servidor: a pergunta "a auréola acompanha um morto VOANDO?" depende
		// de o morto poder decolar, e o voo e skill.
		if (Arg(OS.GetCmdlineArgs(), "--morte") is { } papelDaMorte)
		{
			var rm = new RoboDeMorteVista
			{
				Name = "RoboDeMorteVista",
				Papel = papelDaMorte,
				// O NOME DO OUTRO, e nao "o primeiro do snapshot" -- mesma armadilha do `--vida`.
				Alvo = Arg(OS.GetCmdlineArgs(), "--mortealvo") ?? "",
				Conta = Arg(OS.GetCmdlineArgs(), "--conta") ?? "",
			};
			if (double.TryParse(Arg(OS.GetCmdlineArgs(), "--mortefim"),
								System.Globalization.NumberStyles.Float,
								System.Globalization.CultureInfo.InvariantCulture, out double segMorte))
				rm.Fim = segMorte;
			AddChild(rm);
		}

		// --velorio: a bancada de DOIS CORPOS da morte, do Outro Mundo e da auréola -- num processo
		// so, porque o `--host` e servidor e cliente ao mesmo tempo e o corpo de controle e um corpo
		// forjado no servidor que nasce ao lado do meu.
		//
		// Ela e a que JULGA (as outras tres medem): cada familia dela tem escrito no comentario qual
		// defeito a poe vermelha, e o par "morto tem / vivo NAO tem" e cobrado no mesmo quadro --
		// senao `TemAureola => true` passaria verde. Ver `RoboDoVelorio` e `testar-velorio.bat`.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--velorio") >= 0)
			AddChild(new RoboDoVelorio { Name = "RoboDoVelorio" });

		// --diagreviver (2026-10-23): a VOLTA PAGA NA TELA -- o menu da mesa do Enma com os 200 mil, a volta pelo botao, o chat sem o
		// corpo fragil e o multiplicador inteiro na aba Forms; fotos e o contra-exemplo da regra de antes. Ver RoboDoReviver.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagreviver") >= 0)
			AddChild(new RoboDoReviver { Name = "RoboDoReviver" });

		// --diagsaida: a bancada do FECHAR O JOGO pelo lobby -- *"fechar o jogo no menu/lobby o jogo
		// crasha ao inves de fechar"* (o dono, 2026-09-04). O juiz e de FORA (o codigo de saida do
		// processo, lido pelo `rodar-saida.ps1`), porque o que quebra vem depois do ultimo log.
		// Ver `Client/RoboDeSaida.cs`.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagsaida") >= 0)
			AddChild(new RoboDeSaida { Name = "RoboDeSaida" });

		// --vozviva <a|b|c|d>: a bancada da VOZ com clientes de VERDADE, em processos separados.
		//
		// Ela existe porque as outras duas dizem, cada uma no proprio cabecalho, que nao medem o fio: a
		// `--diagvoz` mede o codec sem rede nenhuma, e a `--vozteste` mede o corte com corpos forjados
		// -- que nao tem `Peer`, ou seja nunca executam a linha de ENTREGA que o sistema inteiro existe
		// pra vigiar. Aqui o `a` injeta uma onda conhecida no lugar da captura e o `b`, noutro processo
		// e com outra memoria, mede o que saiu do decodificador DELE. Sobe com `--vozviva` no servidor.
		// Ver `Client/RoboDeVozViva.cs` e `testar-voz.bat`.
		if (Arg(OS.GetCmdlineArgs(), "--vozviva") is { } papelDaVoz)
			AddChild(new RoboDeVozViva { Name = "RoboDeVozViva", Papel = papelDaVoz });

		// --vozdupla <a|b>: a bancada da voz que JULGA, com DOIS corpos.
		//
		// A `--vozviva` mede e imprime tabelas; esta da veredito por familia e, pra cada familia, poe o
		// DEFEITO na frente da checagem e exige que a linha fique vermelha (inclusive o principal: o
		// servidor mandando pra zona inteira). O `a` fala apertando a tecla DE VERDADE -- evento de
		// teclado injetado no motor, porque duas das familias sao sobre a tecla e `Input.ActionPress`
		// pularia exatamente a ligacao tecla->acao. O `b` ouve, conta BYTES e julga; e ele o anfitriao,
		// porque quem cala tem que ser admin. Ver `Client/RoboDeVozDupla.cs` e `testar-voz-dupla.bat`.
		if (Arg(OS.GetCmdlineArgs(), "--vozdupla") is { } papelDaDupla)
			AddChild(new RoboDeVozDupla { Name = "RoboDeVozDupla", Papel = papelDaDupla });

		// --destrocos <a|b>: o RESCALDO de um mundo morto visto por DOIS clientes de verdade.
		//
		// O dono escreveu *"ele vai sumir do espaco pra todos os jogadores (server sync)"*, e "pra
		// todos" e uma afirmacao sobre PROCESSOS. A `--diagagonia` mede o efeito inteiro no pixel, mas
		// num processo so: la "duas telas" sao dois nodes na mesma memoria, com a mesma lista de mortos
		// que a propria bancada escreveu. Aqui a lista VIAJA, e cada cliente obedece sozinho -- que e
		// onde mora o unico defeito que o dono nomeou (o planeta sumir pra um e ficar pro outro).
		//
		// Os dois papeis fazem a MESMA coisa: olham a arvore de cena deles e escrevem no `user://`.
		// Quem compara e da veredito e o SERVIDOR (`--destrocosvivos`), porque o juiz de uma bancada
		// de sincronia nao pode morar dentro de um dos dois lados. Ver `testar-destrocos.bat`.
		if (Arg(OS.GetCmdlineArgs(), "--destrocos") is { } papelDoDestroco)
			AddChild(new RoboDeDestrocos { Name = "RoboDeDestrocos", Papel = papelDoDestroco });

		// --diagdesvio: bancada do DESVIO (o pedido do dono -- "falta o SOM do dodge e o EFEITO DE
		// DESVIO"). Precisa de DOIS corpos e de DESNIVEL DE PODER: entre iguais a pontaria acerta
		// 100% das vezes e nao ha esquiva nenhuma pra ver. Sobe com `--host --esquivateste N` deste
		// lado e um `--socar` do outro. Ver RoboDeDesvio e `testar-desvio.bat`.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagdesvio") >= 0)
			AddChild(new RoboDeDesvio { Name = "RoboDeDesvio" });

		// --diagcorpo: a IRMA da `--diagdesvio`, e o oposto dela. Aquela poe dois lutadores brigando e
		// FOTOGRAFA o que a tela mostra (a prova de cor e dela); esta DIRIGE o efeito e mede a maquina
		// -- o corpo some, o corpo VOLTA, dez trocas sobrepostas, e as quatro formas de interromper
		// uma no meio (nocaute, transformacao, troca de zona, remocao a forca). Sao coisas que uma
		// briga de verdade nao sabe encomendar. Sozinha, sem adversario, e roda `--headless`.
		// Ver RoboDoCorpoQueVolta e `testar-corpo.bat`.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagcorpo") >= 0)
			AddChild(new RoboDoCorpoQueVolta { Name = "RoboDoCorpoQueVolta" });

		if (Array.IndexOf(OS.GetCmdlineArgs(), "--diagclash") >= 0)
		{
			AddChild(new RoboDeEmbate { Name = "RoboDeEmbate" });
			if (Array.IndexOf(OS.GetCmdlineArgs(), "--socar") < 0)
				AddChild(new RoboDeSoco { Name = "RoboDeSoco" });
		}

		if (Array.IndexOf(OS.GetCmdlineArgs(), "--socar") >= 0)
		{
			var robo = new RoboDeSoco();
			// `--mente N`: o robo medita e entra na propria mente depois de N segundos. E o unico
			// jeito de exercitar a IA do clone sem uma segunda pessoa no servidor.
			int im = Array.IndexOf(OS.GetCmdlineArgs(), "--mente");
			if (im >= 0 && im + 1 < OS.GetCmdlineArgs().Length
				&& double.TryParse(OS.GetCmdlineArgs()[im + 1], System.Globalization.NumberStyles.Float,
								   System.Globalization.CultureInfo.InvariantCulture, out double seg))
				robo.EntrarNaMenteEm = seg;
			// `--tech`: o robo percorre a cadeia inteira de tecnologia (construir, aparafusar,
			// estudar, instalar o laboratorio, virar androide). Vem junto do `--techteste` do
			// servidor, que da o nivel e o dinheiro.
			// `--socaralvo <nome>`: soca ESTE e mais ninguem. Num berco povoado a marcacao
			// automatica ("o primeiro do snapshot") pega um NPC. Ver RoboDeSoco.AlvoPreferido.
			robo.AlvoPreferido = Arg(OS.GetCmdlineArgs(), "--socaralvo") ?? "";
				// `--socarpesado`: SHIFT+ESPACO em vez de so ESPACO. Sem ele o robo so manda golpe
				// leve, cujo arranque busca 80 px -- ou seja, a INVESTIDA LONGA (a do relato do dono,
				// a que a IA usa) nunca era exercitada por ele. Ver RoboDeSoco.Pesado.
				robo.Pesado = Array.IndexOf(OS.GetCmdlineArgs(), "--socarpesado") >= 0;
			// `--socarperto <px>`: a que distancia o robo para de andar. Ver RoboDeSoco.PararA --
			// no padrao (40) os dois corpos se empilham, e a foto de qualquer bancada visual sai
			// com um sprite dentro do outro.
			if (float.TryParse(Arg(OS.GetCmdlineArgs(), "--socarperto"),
							   System.Globalization.NumberStyles.Float,
							   System.Globalization.CultureInfo.InvariantCulture, out float px) && px > 0)
				robo.PararA = px;
			// `--socarvoando <seg>`: o socador sobe pro andar 1 depois de N segundos. A regra de
			// alcance por altura e ASSIMETRICA (quem paira alcanca o chao, o chao nao alcanca de
			// volta), entao uma bancada que queira ver qualquer coisa acontecer NO AR precisa dos
			// dois corpos no mesmo andar. Ver RoboDeSoco.VoarEm -- exige `--vooteste` no servidor.
			if (double.TryParse(Arg(OS.GetCmdlineArgs(), "--socarvoando"),
							   System.Globalization.NumberStyles.Float,
							   System.Globalization.CultureInfo.InvariantCulture, out double segV) && segV > 0)
				robo.VoarEm = segV;
			robo.TestarTech = Array.IndexOf(OS.GetCmdlineArgs(), "--tech") >= 0;
			robo.Bio = Array.IndexOf(OS.GetCmdlineArgs(), "--bio") >= 0;
			int ie = Array.IndexOf(OS.GetCmdlineArgs(), "--espaco");
			if (ie >= 0 && ie + 1 < OS.GetCmdlineArgs().Length
				&& double.TryParse(OS.GetCmdlineArgs()[ie + 1], System.Globalization.NumberStyles.Float,
								   System.Globalization.CultureInfo.InvariantCulture, out double segE))
				robo.DecolarEm = segE;
			AddChild(robo);
		}
	}

	/// <summary>Saiu do servidor: derruba o mundo e reconstroi a tela de login do zero.</summary>
	private void VoltarAoLogin()
	{
		// AS DUAS TELAS DE MAQUINA NAO SAO DO MUNDO E NAO MORREM COM ELE. Elas nasceram antes do
		// login (`_Ready`) e continuam valendo depois dele -- derruba-las aqui deixaria o lobby de
		// volta sem opcoes e sem tela de teclas, que e exatamente o defeito que esta tarefa
		// conserta, so que reintroduzido pela porta dos fundos.
		//
		// A TELA DE CARREGAMENTO E O AQUECIMENTO ENTRAM NA MESMA LISTA, e pelo mesmo motivo: os dois
		// tambem nascem no `_Ready` e o `MontarLogin` daqui NAO os recria. A `_carga` precisa estar
		// de pe pra cobrir a proxima entrada -- que e justamente a que o jogador vai pedir agora --,
		// e derruba-la deixaria o campo apontando pra um node morto.
		//
		// (O `_aquece` nao perde o que ja carregou de qualquer jeito: as referencias que mantem o
		// tileset e os shaders quentes moram numa lista ESTATICA, pela mesma razao do
		// `World._tilesetVivo`. Ele fica aqui pra nao deixar campo pendurado em node liberado.)
		foreach (Node n in GetChildren())
		{
			if (n == _pause || n == _teclas || n == _carga || n == _aquece) continue;
			n.QueueFree();
		}
		_selecao = null;
		// (v0.3.0) E A CRIACAO TAMBEM: o laco de cima a solta, e o campo ficava apontando pro node solto. Com ele "vivo" a
		// proxima recusa no login virava QUEDA (`AoCairAConexao` le `_criacao != null` como "alem do login" -- a `--diagversao`
		// com janela reprovou as secoes 9 e 10 assim), e o "Criar personagem" da volta chamava o `Reabrir` num node liberado
		// (`PrepararCriacao` via o campo cheio e nao montava outra).
		_criacao = null;
		_slotsAtuais = [];
		MontarLogin();
		AudioDirector.Instance?.Ambiente(null);
		// ZERA A MAQUINA ANTES DE PEDIR O TEMA. O `QueueFree` acima derruba o mundo e qualquer
		// cinematica no ar, mas o PEDIDO de musica dela nao morre junto (ele so morre quando a faixa
		// acaba) -- e um pedido de `Transformacao` de pe ganha do `Menu`, deixando a tela de login
		// muda. Ver `AudioDirector.Silenciar`.
		AudioDirector.Instance?.Silenciar("sai do mundo (volta ao login)");
		AudioDirector.Instance?.Musica(Trilha.Menu(), AudioDirector.Camada.Menu, "tela de login de volta");
	}

	// =====================================================================
	// LINHA DE COMANDO (teste headless e clientes-robo)
	// =====================================================================
	/// <summary>
	/// `--connect &lt;host&gt;` (ou `--host`) entra sozinho: faz login e, se nao houver personagem,
	/// cria um padrao no primeiro slot. Sem isto nao da pra testar sem janela.
	/// </summary>
	private void AutoConectar()
	{
		string[] args = OS.GetCmdlineArgs();

		bool hospedando = Array.IndexOf(args, "--host") >= 0;

		// ============================ `--rede <n>`: A PORTA, PRAS DUAS PONTAS DE UMA VEZ ============================
		// A porta era a constante `Protocol.DefaultPort` nos dois lados, e por isso UMA bancada por
		// maquina: enquanto um `--host` estivesse no ar, nenhuma outra subia -- e as bancadas nao saem
		// sozinhas. (O `--port` que ja existia so serve pro servidor DEDICADO, `--server`; o cliente
		// continuava discando 7777, entao ele nunca fechava um par.) O nome nao e `--porta`: aquele ja
		// e a bancada das PORTAS de construcao, e reusa-lo trocaria uma bancada pela outra em silencio.
		//
		// UM SO NUMERO PRO SERVIDOR E PRO CLIENTE de proposito: quem hospeda disca em si mesmo, e dois
		// campos separados so poderiam divergir.
		// ==========================================================================================
		int porta = PortaDaRede();   // o mesmo numero do "Entrar" da tela -- ver `PortaDaRede`

		// `--host` sobe o servidor COMO ANFITRIAO (o mesmo gesto do botao "Hospedar partida") e conecta em
		// 127.0.0.1 logo abaixo: e a prova desta hospedagem, levada pelo cliente deste processo, que faz o
		// servidor reconhece-lo como admin. Ver `GameServer.Anfitriao.cs`.
		if (hospedando && Jandirus.Server.GameServer.Instance is { } srvAuto) srvAuto.SubirComAnfitriao(porta);

		int i = Array.IndexOf(args, "--connect");
		string alvo = i >= 0 && i + 1 < args.Length ? args[i + 1] : (hospedando ? "127.0.0.1" : "");
		if (alvo.Length == 0) return;

		_autoNome = Arg(args, "--nome") ?? "Guerreiro";
		_autoRaca = Arg(args, "--raca") ?? "Human";
		_auto = true;

		GameClient.Instance?.Conectar(alvo, porta,
			Arg(args, "--conta") ?? _autoNome, Arg(args, "--senha") ?? "teste");
	}

	private static string? Arg(string[] args, string chave)
	{
		int i = Array.IndexOf(args, chave);
		return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
	}

	/// <summary>
	/// (2026-10-31, o pedido 208) O SLOT DA PROXIMA ENTRADA AUTOMATICA, pro robo que sai do jogo e volta com OUTRO personagem da conta
	/// (`--diagpodtanque`): com ele, o caminho automatico entra NESTE slot -- e cria nele, com este nome, se estiver vazio -- em vez do
	/// primeiro ocupado. Nulo em jogo, sempre.
	/// </summary>
	internal static (int Slot, string Nome)? SlotDoAutoDeTeste;

	/// <summary>No modo automatico ninguem clica: joga o primeiro slot, ou cria no primeiro vazio.</summary>
	private void AutoEscolher(List<Jandirus.Net.SlotInfo> slots)
	{
		int vaga = 0;
		string nome = _autoNome;
		if (SlotDoAutoDeTeste is { } pedido && pedido.Slot >= 0 && pedido.Slot < slots.Count)
		{
			if (slots[pedido.Slot].Ocupado) { GameClient.Instance?.PedirSlot(pedido.Slot); return; }
			(vaga, nome) = pedido;
		}
		else
			for (int i = 0; i < slots.Count; i++)
				if (slots[i].Ocupado) { GameClient.Instance?.PedirSlot(i); return; }

		var ficha = new CharacterDraft
		{
			Name = nome, Race = _autoRaca,
			Planet = Array.Find(CharacterDraft.Planetas,
				pl => Array.IndexOf(CharacterDraft.RacasDoPlaneta(pl), _autoRaca) >= 0) ?? "Earth",
			Gender = "Male",

			// A HISTORIA E OBRIGATORIA, tambem pro robo. Ela nasceu com minimo de 10 caracteres
			// (regra do original) e o caminho automatico nao escrevia nenhuma -- o servidor passou a
			// recusar TODA bancada com "escreva a historia do personagem". Uma linha honesta aqui
			// vale mais que uma excecao no validador: a bancada tem que atravessar o mesmo portao
			// que o jogador, senao ela deixa de testar o portao.
			Backstory = "Personagem de bancada, criado por linha de comando para testes.",

			// `--bercoperto`: o caminho automatico marca "nascer perto de casa".
			//
			// A OPCAO SO EXISTE NA TELA DE CRIACAO, e o caminho automatico nao passa por ela -- ou
			// seja, sem esta linha o pedido de vizinho (metade do que o dono pediu) nao teria como
			// ser exercitado com um corpo de verdade: a bancada `--diagberco` prova a REGRA, esta
			// flag prova o POUSO (orbita, geracao do mundo fora do tique, colisao, chegada).
			PertoDeCasa = Array.IndexOf(OS.GetCmdlineArgs(), "--bercoperto") >= 0,
		};

		// A IDADE RESPEITA O AUGE DA RACA. Dezoito serve pra quase todas, mas nao pro Saibaman, que
		// vive dez anos -- e uma bancada de Saibaman seria recusada por idade.
		ficha.Age = Math.Min(18, ficha.IdadeMaxima);

		string[] linhagens = CharacterDraft.EscolhasDeClasse(_autoRaca);
		if (linhagens.Length > 0) ficha.ChosenClass = linhagens[0];

		// ============================ O CABELO DA BANCADA E O DO GOKU ============================
		// Pedido do dono, e ele tem razao: a aparencia padrao e `Bald`, e um teste de transformacao
		// num personagem CARECA nao prova que o cabelo troca de cor -- nao ha cabelo pra trocar.
		// Com o do Goku, a passagem pra dourado (e o piscar da cinematica do SSJ1) fica visivel na
		// foto, que e o unico juiz de efeito visual.
		// ====================================================================================
		var visual = new Jandirus.Core.Appearance.Appearance { Cabelo = "Goku" };

		GameClient.Instance?.CriarPersonagem(vaga, ficha, visual);
	}

	// ============================ AS TECLAS SAIRAM DAQUI ============================
	// `RegistrarTeclas()` morava neste arquivo e escrevia as vinte acoes direto no `InputMap`. Ela
	// virou a tabela do `Client/Teclas.cs` inteira -- inclusive as sete teclas de interface, que
	// nunca passaram pelo `InputMap` e por isso eram invisiveis a qualquer pergunta de conflito.
	//
	// O motivo esta no cabecalho do `Teclas`: com tecla configuravel, "a tecla P esta livre?" tem
	// que ser UMA pergunta numa tabela so, senao o jogo responde que sim e entrega o menu junto do
	// golpe. A chamada mudou de lugar la em cima (depois do `Settings.Carregar`, porque agora ela
	// precisa saber o que o jogador religou).
	// ==============================================================================

#if DEBUG
	// (2026-12-20, o pedido 471) --coresnpc471. Usa a fabrica do servidor sem abrir uma partida ou tocar nos saves.
	private async System.Threading.Tasks.Task ConferirCores471()
	{
		int ok = 0, erros = 0;
		void Prova(bool passa, string nome)
		{
			if (passa) ok++;
			else { erros++; GD.PrintErr($"[coresnpc471] FALHA {nome}"); }
		}

		var tela = new SubViewport { World2D = new World2D(), Disable3D = true, Size = new Vector2I(960, 576) };
		AddChild(tela);
		tela.CanvasItemDefaultTextureFilter = Viewport.DefaultCanvasItemTextureFilter.Nearest;
		tela.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
		tela.RenderTargetClearMode = SubViewport.ClearMode.Always;
		try
		{
			var cat = Core.Appearance.VisualCatalog.Parse(Godot.FileAccess.GetFileAsString("res://Assets/Data/visual.json"));
			var moldes = Core.Npc.CatalogoDeMoldes.Parse(Godot.FileAccess.GetFileAsString("res://Assets/Data/npcs.json"));
			Core.Appearance.Appearance Visual(Core.Npc.MoldeDeNpc m, string raca, ulong s) =>
				Server.GameServer.Instance!.VisualDeTeste471(cat, m, raca, "Male", s);
			foreach (var m in moldes.Todos.Where(m => m.EhChefe))
			{
				var roupa = Visual(m, m.Racas.FirstOrDefault() ?? "Human", 18).Roupa;
				Prova(roupa.Select(p => p.Caminho).SequenceEqual(m.Roupa.Select(cat.Peca))
					&& roupa.All(p => p.Cor == null && string.IsNullOrEmpty(p.Cores470)), "N471.1 chefe " + m.Id);
			}
			foreach (string id in new[] { "cidadao", "vilao_avulso" })
			{
				var m = moldes.Get(id)!;
				bool familia = true, mesmas = true, repetiu = true;
				var paletas = new HashSet<string>();
				foreach (string raca in new[] { "Saiyan", "Human", "Yardrat", "Namekian", "Frost Demon" })
				for (ulong s = 1; s <= 32; s++)
				{
					var roupa = Visual(m, raca, s).Roupa;
					var baseDaRaca = Core.Npc.RoupaDeNpc.Vestir(cat, raca, "Male", s);
					mesmas &= roupa.Select(p => p.Caminho).SequenceEqual(baseDaRaca.Select(p => p.Caminho));
					repetiu &= roupa.SequenceEqual(Visual(m, raca, s).Roupa);
					foreach (var p in roupa)
					{
						int n = Core.Appearance.PaletaRoupa470.Canais(p.Caminho);
						familia &= n > 0 && p.Valida470() && (n == 1 && p.Cor != null || Enumerable.Range(0, n).All(i => p.Cor470(i) != null));
						if (raca == "Yardrat") paletas.Add(p.Cores470);
					}
				}
				Prova(mesmas && repetiu, "N471.2 pecas e semente " + id);
				Prova(familia && paletas.Count > 1, "N471.3 familias e variedade " + id);
			}

			string[] ids = ["raditz", "nappa", "vegeta_saiyajin", "androide_17", "recoome"];
			string[] racas = ["Human", "Saiyan", "Yardrat", "Human", "Saiyan"];
			string[] grupos = ["Chefes de saga", "Cidadãos", "Vilões"];
			for (int l = 0; l < 3; l++)
			{
				int y = l * 192;
				tela.AddChild(new ColorRect { Position = new Vector2(0, y), Size = new Vector2(960, 192), Color = new Color(l == 1 ? "243950" : "182c40") });
				var titulo = new Label { Text = grupos[l], Position = new Vector2(22, y + 10) };
				titulo.AddThemeFontSizeOverride("font_size", 20);
				titulo.AddThemeColorOverride("font_color", new Color("ffbc58"));
				tela.AddChild(titulo);
				for (int i = 0; i < 5; i++)
				{
					var m = moldes.Get(l == 0 ? ids[i] : l == 1 ? "cidadao" : "vilao_avulso")!;
					string raca = l == 0 ? m.Racas[0] : racas[i];
					var v = new CharacterVisual { Position = new Vector2(96 + 192 * i, y + 106), Scale = Vector2.One * 4, ProcessMode = ProcessModeEnum.Disabled };
					tela.AddChild(v);
					v.Vestir(cat, Visual(m, raca, (ulong)(i + 12 * l + 1)), raca, "Male");
					v.SetMotion(Core.World.Facing.South, false);
				}
			}
			for (int i = 0; i < 4; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
			using var foto = tela.GetTexture().GetImage();
			Prova(foto.SavePng("user://coresnpc471-paletas.png") == Error.Ok, "N471.4 foto");
		}
		catch (Exception e) { Prova(false, e.ToString()); }
		finally { tela.QueueFree(); }
		GD.Print($"[coresnpc471] ===== {ok} OK, {erros} FALHA(S) =====");
	}
#endif
}
