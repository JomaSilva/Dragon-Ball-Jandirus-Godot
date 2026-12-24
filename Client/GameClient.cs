using Godot;
using Jandirus.Core.Combat;
using Jandirus.Core.Races;
using Jandirus.Core.World;
using Jandirus.Net;
using LiteNetLib;
using LiteNetLib.Utils;

namespace Jandirus.Client;

/// <summary>
/// CLIENTE DE REDE. Autoload: mantem a conexao viva entre trocas de cena.
/// Nao desenha nada e nao decide nada de jogo: recebe, traduz e emite eventos C#
/// pra cena consumir.
/// </summary>
public partial class GameClient : Node
{
	public static GameClient? Instance { get; private set; }

	public bool Connected => _peer is { ConnectionState: ConnectionState.Connected };
	public int LocalId { get; private set; }
	public ZoneKey Zone { get; private set; }

	/// <summary>
	/// (2026-10-18) O NEO TUFFLE QUE POSSUI O MEU CORPO (o id dele), ou 0: eu so assisto, seguindo o corpo dele -- ver `Protocol.S2C.Possuido`
	/// e `LocalPlayer.SeguirOPossessor`.
	/// </summary>
	public int PossuidoPor { get; private set; }

	/// <summary>
	/// A ZONA DESTA TELA, ESCRITA A MAO. So a bancada -- ver `--diagforma`.
	///
	/// ============================ ISTO NAO E FORJAR A REGRA, E FORJAR O LUGAR ============================
	/// A cinematica pergunta `Espaco.EhPlaneta(GameClient.Instance.Zone)` uma vez, no `_Ready`, e a
	/// resposta decide se quem esta longe sente o eco do tremor ou NADA (ver `Transformacao._noPlaneta`).
	/// O degrau do "nada" e o do ESPACO -- e a bancada roda sempre na Terra, entao ele nunca era medido.
	/// Ficou anotado como buraco conhecido por uma fase inteira.
	///
	/// Escrever a zona aqui poe a bancada no OUTRO estado legitimo do jogo ("estou no espaco", que e o
	/// que todo mundo que decola fica): o que roda depois e o codigo de producao inteiro, sem desvio.
	/// O que NAO se pode fazer -- e por isso a distincao vale a nota -- e forjar a RESPOSTA: repetir o
	/// `EhPlaneta` dentro do teste mediria o teste.
	///
	/// A escrita e sincrona e o valor volta no mesmo quadro; nada mais le a zona no meio disso.
	/// ================================================================================================
	/// </summary>
	internal ZoneKey ZonaDeTeste { get => Zone; set => Zone = value; }
	// guardados porque o World nasce DEPOIS do Joined: sem isto ele perde o evento e o
	// jogador local nunca e criado (so os remotos, que chegam por snapshot)
	public Vec2 LocalSpawn { get; private set; }
	public string LocalName { get; private set; } = "";
	// (2026-12-19, o pedido 453) A mesma variante do disparo, para a miniatura no menu P.
	public Jandirus.Core.Combat.ArteDeKi ArteDoKamehameha { get; private set; } = Jandirus.Core.Combat.ArteDeKi.Kamehameha1;
	/// <summary>(2026-10-31) O nome deste personagem mudou no meio da sessao (o bio-androide recem-nascido) -- ver `Protocol.S2C.MeuNome`.</summary>
	public event Action? MeuNomeMudou;
	public int Ping => _peer?.Ping ?? 0;

	/// <summary>A aparencia que o servidor ACEITOU (pode ter sido ajustada).</summary>
	public Jandirus.Core.Appearance.Appearance Visual { get; private set; } = new();

	/// <summary>A ficha que o SERVIDOR calculou. O cliente so exibe -- nunca deriva daqui.</summary>
	public SheetState Sheet { get; private set; }
	public event Action<SheetState>? SheetUpdated;

	public event Action<int, ZoneKey, Vec2, string>? Joined;      // id, zona, spawn, nome
	public event Action<List<EntityState>>? SnapshotReceived;
	// (2026-12-19, o pedido 451) O corpo local precisa do numero do passo e da permissao para refazer os seguintes.
	internal event Action<uint, Vec2, bool>? PosicaoCorrigida451;
	public event Action<Vec2>? Corrected;                          // servidor recusou meu passo
	public event Action<int>? PeerLeft;

	/// <summary>O convite do torneio chegou (`S2C.Torneio`, aviso 1): tipo (1 Terra, 2 Outro Mundo), prazo em s, titulo.</summary>
	public event Action<byte, int, string>? ConviteDeTorneio;
	/// <summary>O convite fechou (aviso 2): respondido, vencido no servidor, ou torneio cancelado.</summary>
	public event Action? ConviteDeTorneioFechou;
	/// <summary>O CHAVEAMENTO (`S2C.Chave`): o retrato do torneio, a cada fase; aviso 2 = acabou.</summary>
	public event Action<ChaveNaTela>? ChaveDeTorneio;
	public event Action<ZoneKey, Vec2>? ZoneChanged;
	public event Action<string>? Rejected;

	/// <summary>
	/// A CONEXAO CAIU -- queda do servidor ou estouro do prazo de silencio, os dois.
	///
	/// ============================ POR QUE ELE PRECISOU EXISTIR ============================
	/// A queda ja era conhecida aqui dentro (o `PeerDisconnectedEvent` abaixo), mas morria num
	/// `GD.Print`: ninguem de fora ficava sabendo. Isso bastava enquanto nada da interface dependia
	/// da resposta do servidor pra sair do lugar.
	///
	/// A cobertura da entrada no mundo depende: ela sobe no clique e so cai quando o mundo foi
	/// DESENHADO (ver `TelaDeCarregamento.Soltar` -- saida por FATO, nunca por relogio). Com o
	/// servidor morto no meio dessa espera o mundo nunca vem, e sem este evento o jogador ficava
	/// olhando "carregando..." **pra sempre**. Um jogador preso numa tela de carregamento e pior
	/// que os 1-2 s de tela vazia que a cobertura veio consertar.
	///
	/// Ele continua sendo um FATO e nao um relogio: quem decide que a conexao acabou e o
	/// LiteNetLib, que dispara tanto na queda anunciada quanto no fim do prazo de silencio.
	/// ======================================================================================
	/// </summary>
	public event Action<string>? Caiu;

	/// <summary>
	/// A QUEDA QUE NINGUEM TRATOU AINDA: o motivo, ou nulo.
	///
	/// ============================ ESTADO, E NAO SO EVENTO ============================
	/// O dono (2026-10-10): *"caso tenha desconexao com o servidor o jogo te joga de volta pro menu
	/// principal com a mensagem de desconectado do server"*. Quem faz isso e o `Boot` (`Boot.Queda.cs`), e
	/// ele pergunta AQUI a cada quadro em vez de so ouvir o <see cref="Caiu"/>: um cliente fora do login e
	/// sem conexao esta SEMPRE errado, e um evento perdido -- um assinante que estourou antes, uma tela
	/// que ainda nao tinha nascido -- deixaria o mundo congelado na tela pra sempre, que era exatamente o
	/// defeito. Quem trata chama <see cref="TratarQueda"/>.
	///
	/// SAIR NAO E CAIR: o <see cref="Desconectar"/> (o botao do menu de pausa, o "Sair" da selecao) nao
	/// acende isto.
	/// ==================================================================================
	/// </summary>
	public string? QuedaPendente { get; private set; }

	/// <summary>A queda foi tratada: o `Boot` ja levou o jogador de volta e mostrou o aviso.</summary>
	public void TratarQueda() => QuedaPendente = null;

	/// <summary>
	/// (v0.3.0) O SERVIDOR ME DESPEDIU DE PROPOSITO e disse por que (`FioDaDespedida`) -- estado, como a queda, ate o `Boot`
	/// tratar. Hoje a unica despedida e a REENCARNACAO: o personagem acabou, e o jogador volta pra criacao.
	/// </summary>
	public FioDaDespedida.Despedida? DespedidaPendente { get; private set; }

	/// <summary>A despedida foi tratada: o `Boot` ja derrubou o mundo e discou de novo.</summary>
	public void TomarDespedida() => DespedidaPendente = null;

	/// <summary>
	/// DEFEITO INJETADO (bancada `--diagv030`): a despedida de proposito vira queda comum -- o jogo de antes, em que
	/// reencarnar jogaria o jogador no menu principal com "DESCONECTADO DO SERVIDOR".
	/// </summary>
	public static bool DespedidaViraQuedaDeTeste;

	/// <summary>
	/// DISCA DE NOVO no mesmo servidor, com a mesma conta -- a volta da reencarnacao (`Boot.AoSerDespedido`). Sem conexao
	/// anterior nao ha o que repetir.
	/// </summary>
	public void Reconectar()
	{
		if (_host.Length == 0) return;
		Conectar(_host, _porta, _conta, _senha);
	}

	/// <summary>O <see cref="Desconectar"/> foi chamado: a despedida que vem a seguir e a que EU pedi.</summary>
	private bool _saiuPorVontade;

	/// <summary>
	/// O MOTIVO DA QUEDA, na lingua do jogador. O `DisconnectReason` do LiteNetLib e um enum em ingles
	/// ("RemoteConnectionClose"), e era ele cru que ia pra tela.
	/// </summary>
	public static string MotivoDaQueda(DisconnectReason motivo) => motivo switch
	{
		DisconnectReason.Timeout => "o servidor parou de responder",
		DisconnectReason.RemoteConnectionClose => "o servidor encerrou a conexão",
		DisconnectReason.ConnectionFailed or DisconnectReason.HostUnreachable
			or DisconnectReason.NetworkUnreachable or DisconnectReason.UnknownHost => "não foi possível alcançar o servidor",
		DisconnectReason.ConnectionRejected => "o servidor recusou a conexão",
		_ => motivo.ToString(),
	};

	/// <summary>Os tres slots da conta -- e a tela de selecao.</summary>
	public event Action<List<SlotInfo>>? SlotsRecebidos;

	/// <summary>
	/// (2026-10-17) O BEBE A CAMINHO que veio no fim do ultimo `S2C.SlotList` -- a criacao o oferece --, ou nulo. Lido ANTES do
	/// `SlotsRecebidos`: e de la que o lobby monta a selecao. Ver `CharacterSelect.PerguntarSeNasceDoBebe`.
	/// </summary>
	public OfertaDeBebe? BebeACaminho { get; private set; }
	/// <summary>Um golpe foi resolvido pelo servidor. Vale pra som, piscada e musica de luta.</summary>
	public event Action<Protocol.HitEvent>? Golpe;

	/// <summary>(2026-12-12, o pedido 367) O servidor tirou a minha tag de combate: eu matei quem brigava comigo (`S2C.FimDoCombate`).</summary>
	public event Action? FimDoCombate;

	/// <summary>Um corpo fez um gesto (`S2C.Gesto`): quem, e qual (`Protocol.GestoDoCorpo`). Som e desenho.</summary>
	public event Action<int, byte>? GestoDoCorpo;

	/// <summary>
	/// O servidor virou o MEU corpo (`S2C.Olhar`): pra que lado. Hoje quem vira e o ataque de ki com alguem
	/// marcado -- ver `GameServer.CravarOlhar` e `LocalPlayer.ReceberOlhar`.
	/// </summary>
	public event Action<Jandirus.Core.World.Facing>? OlharCravado;

	/// <summary>O estado de cada membro do MEU corpo. So chega quando muda.</summary>
	public event Action<List<Protocol.ParteState>>? CorpoAtualizado;

	/// <summary>O ultimo corpo recebido -- pra quem nasce depois do pacote (o HUD).</summary>
	public List<Protocol.ParteState> Corpo { get; private set; } = [];

	/// <summary>
	/// (2026-10-27) O MINIJOGO DE ESTUDO (o pedido 120) -- o `S2C.Estudo`: o aberto (tipo diferente de zero) ou o fechamento com o
	/// resultado, e os bonus valendo. Quem desenha e a `TelaDoEstudo`.
	/// </summary>
	public (Jandirus.Core.Tech.TipoDeMinijogo Tipo, int Indice, string Expressao, byte Forma, byte Segundos, byte Resultado, byte Bonus) Estudo
	{ get; private set; }
	public event Action? EstudoMudou;

	/// <summary>
	/// A FICHA LENTA: atributos e o que o personagem sabe fazer. Chega quando muda, nao por
	/// tick -- e o que decide quais abas o menu (tecla P) mostra.
	/// </summary>
	public Protocol.AtributosState Atributos { get; private set; }
	public event Action<Protocol.AtributosState>? AtributosRecebidos;
	/// <summary>
	/// A aparencia de alguem da zona: id, nome, raca, genero, ficha visual -- e **de que TIPO de fusao
	/// este corpo e** (o ultimo campo; nulo = nao e fusao).
	///
	/// O dado anda junto da aparencia e nao dentro dela porque `Appearance` e o objeto que vai pro DISCO;
	/// ver `GameServer.TrocarAparencias`, que o escreve, e `ServerPlayer.LookDeFusao`. Quem o consome e
	/// uma regra so: no SSJ4, **a fusao da DANCA** usa a folha do Gogeta pintada de vermelho -- a Potara
	/// usa a mesma folha na cor normal. Ver `Fusao.TintaDoCabeloDaFusao`.
	///
	/// **ERA UM `bool`** ("este corpo e uma fusao") ate o dono corrigir a regra do cabelo. Com Danca e
	/// Potara divergindo o bit deixou de responder a pergunta, e o tipo passou a viajar no lugar dele.
	/// </summary>
	public event Action<int, string, string, string, Jandirus.Core.Appearance.Appearance,
					   Jandirus.Core.Social.TipoDeFusao?>? PeerLooked;

	/// <summary>
	/// DEFEITO INJETADO (bancada `--diagbalao`, "O NOME COMPRIDO NO FIO"): o nome do `PeerLook` e o autor do chat voltam a
	/// ser lidos com os tetos de antes (24 e 32), e o nome derivado comprido chega VAZIO. Ver `Protocol.MaxNomeNoFio`.
	/// Falso em jogo, sempre.
	/// </summary>
	public static bool NomeComTetoVelhoDeTeste;

	private readonly NetManager _net;
	private readonly EventBasedNetListener _listener = new();
	private NetPeer? _peer;
	private string _conta = "", _senha = "";

	/// <summary>(v0.3.0) ...e ONDE: a despedida que pede recomeco disca de novo no mesmo servidor (`Reconectar`).</summary>
	private string _host = "";
	private int _porta;
	private readonly List<EntityState> _scratch = [];

	/// <summary>
	/// Os ataques de ki do ultimo snapshot. Lista REUSADA, como a dos corpos: o snapshot chega 30
	/// vezes por segundo e alocar uma lista por pacote e lixo por lixo.
	/// </summary>
	private readonly List<ProjetilState> _scratchTiros = [];

	/// <summary>
	/// O `servidorMs` do ULTIMO snapshot lido, ja desembrulhado pra 64 bits. Quem le e o
	/// `World.AoReceberSnapshot`, no mesmo despacho, pra dar a cada corpo remoto a hora da amostra
	/// (`servidorMs - IdadeMs`). Fica num campo, e nao no evento, porque `SnapshotReceived` tem uma
	/// duzia de assinantes (robos de bancada) que nao querem saber de hora nenhuma.
	/// </summary>
	public long ServidorMsDoSnapshot { get; private set; }

	/// <summary>
	/// ============================ PACOTE MAL LIDO: O TRATADOR LANCOU, OU LEU ALEM DO FIM ============================
	/// Quantas vezes, nesta sessao, o tratador deste pacote nao chegou inteiro ao fim dele: lancou no
	/// meio, ou leu o que o servidor NAO escreveu. (A excecao conta venha de onde vier -- um assinante
	/// com node liberado tambem derruba o tratador --, porque pra quem pergunta "este pacote foi
	/// tratado?" a resposta e a mesma.)
	///
	/// AS DUAS FORMAS SAO O MESMO DEFEITO, E SO UMA FAZ BARULHO. Quando o leitor quer um campo que o
	/// escritor nao mandou, o `NetDataReader` do LiteNetLib nao confere o fim do pacote: `GetByte()` e
	/// `_data[_position]`, e o que ha depois do fim depende do BUFFER -- que e do pool da biblioteca, e
	/// nao do pacote. Buffer do tamanho exato: `IndexOutOfRangeException`, e o resto do tratador nao
	/// roda. Buffer maior (reciclado de um pacote mais longo): o byte que sobrou de OUTRO pacote, lido
	/// como se fosse deste, calado.
	///
	/// Medido em 2026-10-08 com o `PeerLook` do reflexo da mente, que tinha um segundo escritor sem o
	/// byte do tipo de fusao: na MESMA rodada, um mergulho estourou (e o reflexo ficou sem ficha) e o
	/// outro nao. Contar so a excecao deixaria a bancada verde nos dias de sorte e o jogador com um corpo
	/// sem aparencia nos de azar -- `AvailableBytes` NEGATIVO depois do tratador e o juizo que nao
	/// depende do pool.
	///
	/// LER DE MENOS NAO ENTRA NA CONTA: ha tratador que sai cedo de proposito (o mundo ainda nao montou,
	/// o pacote e de outra zona) e deixa bytes por ler. Ler ALEM do fim nunca e de proposito.
	/// ==================================================================================================================
	/// </summary>
	public int PacotesMalLidos(Protocol.S2C op) => _malLidos.TryGetValue((byte)op, out int n) ? n : 0;

	private readonly Dictionary<byte, int> _malLidos = [];

	/// <summary>Os tipos de pacote cuja leitura alem do fim ja foi avisada -- ver <see cref="AnotarLeituraAlemDoFim"/>.</summary>
	private readonly HashSet<byte> _avisouAlemDoFim = [];

	/// <summary>
	/// O tratador leu alem do fim sem lancar. UM AVISO POR TIPO DE PACOTE, e nao um por pacote: o mesmo
	/// desencontro num pacote de 30 Hz afogaria o console, e a segunda linha nao diria nada que a primeira
	/// nao disse. A conta inteira continua no <see cref="PacotesMalLidos"/>.
	///
	/// O CONJUNTO E PROPRIO, e nao "o contador ja tem esta chave": a excecao soma no mesmo contador, e um
	/// pacote que estourasse antes de ler alem do fim nunca ganharia a linha que explica o que houve.
	/// </summary>
	private void AnotarLeituraAlemDoFim(byte op, int bytes)
	{
		_malLidos[op] = PacotesMalLidos((Protocol.S2C)op) + 1;
		if (_avisouAlemDoFim.Add(op))
			GD.PushWarning($"[client] o tratador do pacote {op} ({(Protocol.S2C)op}) leu {bytes} byte(s) ALEM do fim do pacote: "
						 + "o leitor quer um campo que o escritor nao mandou, e o que ele leu e sobra do buffer. "
						 + "(avisado uma vez por tipo de pacote)");
	}

	public GameClient()
	{
		_net = new NetManager(_listener)
		{
			AutoRecycle = true,
			// CINCO, pelo mesmo motivo do servidor (ver la): o `Send` enfileira e a thread de logica
			// acorda a cada `UpdateTime`. O input ainda acorda a thread na hora (`SendState`).
			UpdateTime = 5,
			// TRES, e o servidor abre os mesmos tres -- ver `Protocol.ChannelVoz`.
			ChannelsCount = Protocol.TotalDeCanais,
		};
	}

	public override void _Ready()
	{
		Instance = this;
		// O LOGIN NAO SAI MAIS AQUI: ele espera o servidor dizer a versao dele -- ver `GameClient.Versao.cs`.
		_listener.PeerConnectedEvent += _ => EsperarAVersaoDoServidor();
		_listener.NetworkReceiveEvent += (peer, reader, ch, method) =>
		{
			// O OPCODE E LIDO ANTES: depois da excecao o leitor ja andou e o numero se perdeu.
			byte op = reader.AvailableBytes > 0 ? reader.PeekByte() : (byte)255;
			try
			{
				Handle(reader);
				// O IRMAO CALADO DA EXCECAO LOGO ABAIXO -- ver `PacotesMalLidos`.
				if (reader.AvailableBytes < 0) AnotarLeituraAlemDoFim(op, -reader.AvailableBytes);
			}
			catch (Exception ex)
			{
				_malLidos[op] = PacotesMalLidos((Protocol.S2C)op) + 1;
				// ============================ A EXCECAO SAI INTEIRA, E COM O OPCODE ============================
				// "pacote invalido: {Message}" escondeu por um dia um defeito que nao era de pacote nenhum:
				// um World morto ainda assinado no `DecalqueCaiu` estourava `ObjectDisposedException` a cada
				// decalque, e a linha dizia so "Cannot access a disposed object" -- sem opcode, sem pilha,
				// sem o nome do assinante. O texto apontava pra rede; o culpado era uma assinatura orfa.
				// Agora o aviso diz QUAL pacote, QUE excecao e ONDE -- e, se for um node liberado, poda o
				// orfao na hora pra que os assinantes vivos voltem a ser chamados no pacote seguinte.
				// ================================================================================================
				GD.PushWarning($"[client] o tratador do pacote {op} ({(Protocol.S2C)op}) lancou {ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}");
				if (ex is ObjectDisposedException) PodarOuvintesOrfaos();
			}
		};
		_listener.PeerDisconnectedEvent += (peer, info) =>
		{
			GD.Print($"[client] desconectado: {info.Reason}");

			// A DESPEDIDA DE UM PAR VELHO NAO E SOBRE O PAR DE AGORA: quem saiu e discou de novo antes de
			// ela ser lida ja tem outra conexao de pe, e ela nao pode ser apagada (nem virar queda).
			if (_peer != null && !ReferenceEquals(peer, _peer)) return;
			EsquecerScouter();
			_peer = null;

			// SAIR NAO E CAIR: o `Desconectar` daqui (ou o proprio LiteNetLib dizendo que a chamada foi
			// local) nao acende queda nenhuma -- quem saiu por vontade ja esta onde queria estar.
			bool porVontade = _saiuPorVontade || info.Reason == DisconnectReason.DisconnectPeerCalled;
			_saiuPorVontade = false;
			if (porVontade) return;

			// A RECUSA POR VERSAO traz a do servidor na carga, e o motivo dela diz a direcao -- ver `MotivoDeVersao`.
			string? versao = MotivoDeVersao(info);

			// (v0.3.0) A DESPEDIDA DE PROPOSITO: o servidor me tirou por uma regra do jogo e disse qual (a reencarnacao) -- nao
			// e queda, e o `Boot` leva o jogador pra onde a regra manda. Ver `FioDaDespedida`.
			if (versao == null && !DespedidaViraQuedaDeTeste && info.Reason == DisconnectReason.RemoteConnectionClose
				&& FioDaDespedida.Ler(info.AdditionalData) is { } adeus)
			{
				GD.Print($"[client] o servidor me despediu: {adeus.Motivo} (vaga {adeus.Slot + 1})");
				DespedidaPendente = adeus;
				return;
			}
			string motivo = versao ?? MotivoDaQueda(info.Reason);
			QuedaPendente = motivo;         // o ESTADO: fica de pe ate o `Boot` tratar
			Caiu?.Invoke(motivo);           // o evento: pra quem so quer saber da hora
		};
		_net.Start();
	}

	public override void _Process(double delta)
	{
		// O RELOGIO DE QUADRO DO CLIENTE ANDA AQUI, e ANTES do `PollEvents`: este no e o primeiro
		// autoload, entao e o primeiro `_Process` de todo quadro -- o carimbo de chegada de cada
		// snapshot (`RelogioDoServidor.AoChegarSnapshot`) e o carimbo do input que o corpo local manda
		// mais tarde no mesmo quadro leem o mesmo valor. Ele vivia nos `_Process` dos corpos, e ficava
		// PARADO enquanto o mundo carregava: os primeiros snapshots chegavam com hora local zero, o
		// estimador do relogio do servidor nascia 1,2 s errado e levava um minuto pra corrigir, com
		// todo corpo remoto andando aos trancos nesse meio tempo (medido na bancada de dois processos).
		RelogioDoServidor.AvancarQuadro(delta);
		_net.PollEvents();
		VigiarOPrazoDaVersao();   // conectado e o servidor nao disse a versao dele? ver `GameClient.Versao.cs`

		// ============================ O RELOGIO DO MUNDO ANDA AQUI ============================
		// O comentario de <see cref="TempoDoMundo"/> ja PROMETIA isto ("entre um pacote e outro isto
		// anda sozinho"), e nao era verdade: quem andava era uma COPIA dentro do `Iluminacao`, e o
		// campo daqui ficava parado entre duas sincronias -- ou seja **pulava de 15 em 15 segundos**
		// pra todo mundo que lesse este campo em vez daquela copia (o menu, a carta, a lua).
		//
		// Passou a doer de verdade com a agonia de planeta: a rampa dos cinco minutos e funcao do
		// relogio, e um relogio que salta 15 s faz a crosta de magma engrossar aos degraus em vez de
		// crescer. Ver `IntensidadeDaAgonia`.
		//
		// SO DEPOIS DO PRIMEIRO PACOTE (`TempoChegou`): somar delta a partir de zero seria inventar
		// uma hora, que e exatamente o que a guarda do `Iluminacao` existe pra impedir.
		// ===================================================================================
		if (TempoChegou) TempoDoMundo += delta;
	}

	public override void _ExitTree()
	{
		_net.Stop();
		Instance = null;
	}

	/// <summary>
	/// Conecta e faz LOGIN NA CONTA. O personagem vem depois: quem sabe quais slots existem
	/// e o servidor, entao a tela de selecao (e a de criacao) so fazem sentido apos isto.
	/// </summary>
	public void Conectar(string host, int port, string conta, string senha)
	{
		_conta = conta;
		_host = host;
		_porta = port;
		DespedidaPendente = null;
		_senha = senha;
		// CONEXAO NOVA, HISTORIA NOVA: a queda da anterior ja foi (ou nao vai mais ser) contada.
		QuedaPendente = null;
		_saiuPorVontade = false;
		ModoDeRacas = null;   // (v0.3.0) o modo das racas e do servidor -- o de outro nao vale aqui
		_peer = Discar(host, port);   // a senha de entrada E a minha versao -- ver `GameClient.Versao.cs`
		GD.Print($"[client] conectando em {host}:{port} como conta \"{conta}\"");
	}

	/// <summary>"Quero jogar com o personagem do slot N."</summary>
	public void PedirSlot(int slot)
	{
		if (!Connected) return;
		var w = Protocol.Begin(Protocol.C2S.PickSlot);
		w.Put((byte)slot);
		_peer!.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
	}

	/// <summary>"O slot N esta vazio: cria este personagem nele."</summary>
	public void CriarPersonagem(int slot, CharacterDraft ficha, Jandirus.Core.Appearance.Appearance visual)
	{
		if (!Connected) return;
		var w = Protocol.Begin(Protocol.C2S.CreateChar);
		w.Put((byte)slot);
		w.PutDraft(ficha);
		w.PutAppearance(visual);
		_peer!.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
	}

	public void Desconectar()
	{
		// A DESPEDIDA QUE VEM A SEGUIR E A QUE EU PEDI -- ver `QuedaPendente`.
		PorBusca452(null);
		_saiuPorVontade = _peer != null;
		EsquecerScouter();
		_peer?.Disconnect();
		_peer = null;
	}

	/// <summary>Manda a posicao que EU calculei. O servidor confere e corrige se nao couber.</summary>
	/// <summary>
	/// A SEQUENCIA DO INPUT. Sobe a cada pacote e nunca volta.
	///
	/// Ela existe por um motivo so: deixar o servidor saber se um pacote foi montado ANTES ou
	/// DEPOIS de ele ter teleportado o personagem. Sem esse carimbo os dois estados sao
	/// indistinguiveis -- e o servidor tratava "posicao velha porque o pacote e velho" como
	/// "posicao velha porque o cliente esta errado", e puxava o jogador pra tras.
	/// </summary>
	private uint _seq;

	/// <summary>A ultima sequencia que o servidor confirmou ter processado (vem na correcao).</summary>
	public uint SeqConfirmada { get; private set; }

	/// <summary>Quantos estados sairam pelo canal CONFIAVEL (a descarga da tecla C, o pedido 288). SO PRA BANCADA: a `--diagcparado` cobra
	/// um por aperto de C -- e o que acusa quem tirar a descarga do canal ordenado da carga.</summary>
	public int EstadosConfiaveisDeTeste { get; private set; }

	/// <summary>Os pedidos de altura que o ULTIMO estado confiavel levou (2026-12-06, a revisao do pedido 288). SO PRA BANCADA: a
	/// `--diagcparado` cobra que a descarga do C repita o subir e o descer de quem os segurava.</summary>
	public (bool Subir, bool Descer) AlturaDoUltimoConfiavelDeTeste { get; private set; }

	// (2026-12-19, o pedido 451) Cada envio, inclusive a descarga confiavel do C, marca o fim de um trecho no cliente.
	public uint SendState(Vec2 pos, Facing facing, bool moving, bool correndo = false,
						  bool subir = false, bool descer = false, bool confiavel = false)
	{
		if (!Connected) return 0;
		var w = Protocol.Begin(Protocol.C2S.InputState);
		w.Put(++_seq);
		// A HORA EM QUE `pos` VALE, no MEU relogio DE QUADRO -- o mesmo em que o `LocalPlayer` integrou
		// `pos` (ver `RelogioDoServidor.AvancarQuadro`). O servidor a traduz pro dele e a devolve a
		// todo mundo como idade no snapshot -- ver `Protocol.InputCorrendo` (o layout) e `EntityState.IdadeMs`.
		w.Put(unchecked((uint)Math.Round(RelogioDoServidor.AgoraLocalMs())));
		w.PutVec(pos);
		w.Put((byte)(((byte)facing & 0x03)
					 | (correndo ? Protocol.InputCorrendo : 0)
					 | (moving ? Protocol.InputAndando : 0)
					 | (subir ? Protocol.InputSubir : 0)
					 | (descer ? Protocol.InputDescer : 0)));
		// `confiavel` (2026-12-05, o pedido 288): a DESCARGA da tecla C. O pedido de carga vai no canal
		// confiavel e chegava ANTES do ultimo passo andado (que so sairia no proximo envio sequenciado, ate
		// 33 ms depois); o servidor ja carregando recusava esse passo e corrigia o corpo pra tras. No MESMO
		// canal confiavel e ordenado da carga, o passo chega primeiro. Um sequenciado mais velho que chegue
		// depois (rede fora de ordem) e recusado pela carga e a correcao dele leva o mesmo `pl.Pos`.
		if (confiavel)
		{
			EstadosConfiaveisDeTeste++;
			AlturaDoUltimoConfiavelDeTeste = (subir, descer);
			_peer!.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
		}
		else _peer!.Send(w, Protocol.ChannelState, DeliveryMethod.Sequenced);
		// SAI AGORA: o `Send` so enfileira, e a thread de logica dormia ate 15 ms antes de por o
		// input no fio -- numa grade que nao divide os 33,3 ms do envio. Ver o `UpdateTime`.
		_net.TriggerUpdate();
		return _seq;
	}

	/// <summary>
	/// APAGA O PERSONAGEM DE UM SLOT. O <paramref name="nome"/> e o que o jogador DIGITOU -- quem
	/// confere se ele bate com o do save e o servidor (ver `GameServer.DeleteChar`).
	/// </summary>
	public void SendDeleteChar(int slot, string nome)
	{
		if (!Connected) return;
		var w = Protocol.Begin(Protocol.C2S.DeleteChar);
		w.Put((byte)slot);
		w.Put(nome);
		_peer!.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
	}

	/// <summary>Declara o que estou fazendo. O servidor e quem decide o que isso vale em BP.</summary>
	public void SendActivity(Protocol.Activity a)
	{
		if (!Connected) return;
		Atividade = a;
		var w = Protocol.Begin(Protocol.C2S.Activity);
		w.Put((byte)a);
		_peer!.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
		ActivityChanged?.Invoke(a);
	}

	public Protocol.Activity Atividade { get; private set; }
	public event Action<Protocol.Activity>? ActivityChanged;

	/// <summary>
	/// O SERVIDOR DESLIGOU A MINHA ATIVIDADE SOZINHO (a fera assumiu o corpo, ou o corpo acabou de virar
	/// fera -- ver `LocalPlayer.LargarAAtividade`): o estado daqui acompanha e quem escuta (o HUD) fica
	/// sabendo. SEM PACOTE: nao ha o que pedir, e com o corpo possuido o servidor nem o leria.
	/// </summary>
	public void AtividadeCaiu()
	{
		if (Atividade == Protocol.Activity.Parado) return;
		Atividade = Protocol.Activity.Parado;
		ActivityChanged?.Invoke(Atividade);
	}

	/// <summary>
	/// GOLPEAR. So um PEDIDO: quem escolhe o alvo, rola a pontaria e calcula o dano e o
	/// servidor -- este cliente nem sabe o BP de quem esta na frente. A animacao roda na hora
	/// pra o controle nao ter atraso, mas ela nao promete acerto nenhum.
	/// </summary>
	public void SendAction(Protocol.Golpe golpe = Protocol.Golpe.Leve, int desenho = 0)
	{
		if (!Connected) return;
		var w = Protocol.Begin(Protocol.C2S.Action);
		w.Put((byte)((int)golpe | (desenho << 4)));   // (2026-12-22, o pedido 481) com o golpe que eu desenhei -- ver `Protocol.ProximoGolpe`
		_peer!.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
	}

	/// <summary>Guarda erguida ou baixada.</summary>
	public void SendGuard(bool erguida)
	{
		if (!Connected) return;
		var w = Protocol.Begin(Protocol.C2S.Guard);
		w.Put(erguida);
		_peer!.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
	}

	/// <summary>Zona do corpo que estou mirando (indice em <see cref="Protocol.Zonas"/>).</summary>
	public void SendAim(byte zona)
	{
		if (!Connected || zona == ZonaMirada) return;   // clicar duas vezes na mesma regiao nao e evento
		ZonaMirada = zona;
		var w = Protocol.Begin(Protocol.C2S.Aim);
		w.Put(zona);
		_peer!.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
		MiraMudou?.Invoke(zona);
	}

	/// <summary>
	/// O `murderToggle`: lutar pra valer (arranca membro e mata) ou nao.
	///
	/// (2026-10-19) SO PEDE: quem diz o que vale e a ficha que volta (<see cref="SeguirOLetalDaFicha"/>). Este metodo escrevia o
	/// <see cref="Letal"/> aqui mesmo, e o HUD e a tecla liam esse palpite -- e o SERVIDOR troca o golpe por conta propria: o fim do
	/// treino com o Whis e do torneio devolvem o de antes, a saida da meditacao profunda tambem (`MindMeditate.dm:375-376`), e a
	/// posse do Neo Tuffle troca o corpo de luta inteiro. Quem tinha apertado a tecla no meio ficava com a tela dizendo
	/// "nao-letal" e o servidor matando -- o dono: *"modo nao letal ainda ta matando as vezes"* --, e a tecla seguinte alternava a
	/// partir do palpite errado.
	/// </summary>
	public void SendLethal(bool letal)
	{
		if (!Connected) return;
		if (RoboDoGolpe.LetalPeloPalpiteDeTeste) { Letal = letal; LetalidadeMudou?.Invoke(letal); }
		var w = Protocol.Begin(Protocol.C2S.Lethal);
		w.Put(letal);
		_peer!.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
	}

	/// <summary>
	/// O GOLPE QUE VALE E O DA FICHA (`SheetState.Letal`, o bit que o servidor escreve do `Combate.Letal`): chamado a cada ficha
	/// que chega -- a do login e as do tique -- e so avisa a tela quando muda. Ver <see cref="SendLethal"/>. (O botao de defeito das duas
	/// linhas, `RoboDoGolpe.LetalPeloPalpiteDeTeste`, mora no robo que as mede.)
	/// </summary>
	private void SeguirOLetalDaFicha()
	{
		if (RoboDoGolpe.LetalPeloPalpiteDeTeste || Sheet.Letal == Letal) return;
		Letal = Sheet.Letal;
		LetalidadeMudou?.Invoke(Letal);
	}

	/// <summary>
	/// Falar. Quem ouve e decidido no SERVIDOR (ver GameServer.Chat.cs) -- daqui sai o canal e
	/// o texto, e nada mais.
	/// </summary>
	public void SendChat(Protocol.Fala canal, string texto)
	{
		if (!Connected || texto.Length == 0) return;
		var w = Protocol.Begin(Protocol.C2S.Chat);
		w.Put((byte)canal);
		w.Put(texto.Length > Protocol.MaxFala ? texto[..Protocol.MaxFala] : texto);
		_peer!.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
	}

	/// <summary>Alguem falou e eu estou no alcance: canal, quem falou, o que foi dito.</summary>
	public event Action<Protocol.Fala, string, string>? Falou;

	/// <summary>
	/// (2026-11-30, o pedido 269) SO PRA BANCADA (`--diagcutscene`): quantos ouvintes o <see cref="Falou"/> tem agora. A cutscene da primeira
	/// transformacao se inscreve nele enquanto segura o chat fora da tela (`Transformacao.Cutscene.cs`), e a regua cobra que a cena que
	/// acaba se desinscreva.
	/// </summary>
	internal int OuvintesDaFalaDeTeste => Falou?.GetInvocationList().Length ?? 0;

	/// <summary>
	/// (2026-11-30, o pedido 269) SO PRA BANCADA (`--diagcutscene`): uma linha de chat entregue aos ouvintes do <see cref="Falou"/> como se
	/// tivesse chegado do servidor, JA na lingua desta tela. E por onde a frase do gesto ignorado chega a uma cutscene montada sem
	/// servidor, e chega de novo a uma em que o servidor ja avisou (ele avisa uma vez por cena dele).
	/// </summary>
	internal void FalaDeTeste(Protocol.Fala canal, string autor, string texto) => Falou?.Invoke(canal, autor, texto);

	/// <summary>
	/// A MESMA FALA, e mais o id do corpo de onde ela saiu (0 = nenhum: recado do servidor, OOC). Um evento a parte
	/// porque so o balao precisa do id (`World.AoFalar`) -- o chat e as dezenas de bancadas que ouvem o `Falou`
	/// continuam com o trio de sempre.
	/// </summary>
	public event Action<Protocol.Fala, string, string, int>? FalouPelaBoca;

	/// <summary>
	/// CHEGOU UM QUADRO DE VOZ: (id de quem fala, sequencia, distancia 0-255, ha parede, buffer, tamanho).
	///
	/// ============================ O BUFFER E REUSADO: CONSUMA AGORA ============================
	/// O ultimo par e o buffer INTERNO deste cliente e quantos bytes valem nele. Guardar a referencia
	/// pra usar no quadro seguinte le a voz de outra pessoa. E assim de proposito: sao 50 quadros por
	/// segundo por falante, e alocar um array por quadro seria lixo por lixo -- a mesma disciplina que
	/// o `_scratch` do snapshot ja segue, pelo mesmo motivo.
	/// ======================================================================================
	/// </summary>
	public event Action<int, ushort, byte, bool, byte[], int>? VozRecebida;

	/// <summary>O quadro de voz que acabou de chegar. Ver o aviso em <see cref="VozRecebida"/>.</summary>
	private readonly byte[] _vozEntrando = new byte[Jandirus.Core.Social.VozLocal.MaxBytesDePacote];

	/// <summary>Onde comeca e quanto mede, no <see cref="_vozEntrando"/>, a copia do quadro anterior do pacote que esta sendo entregue.</summary>
	private int _inicioDaCopia, _tamDaCopia;

	/// <summary>
	/// (pedido 235e) A COPIA DO QUADRO ANTERIOR que veio no pacote de voz (de perto ou de radio) que esta sendo
	/// entregue AGORA -- vazia quando o pacote nao trouxe. VALE SO DENTRO DO TRATADOR de <see cref="VozRecebida"/> e do
	/// `VozDeRadioRecebida`: e um pedaco do mesmo buffer reusado. Quem a usa e a fila de jitter de quem ouve, pra por
	/// o quadro anterior na vaga dele quando o pacote dele se perdeu (`FilaDeJitter.GuardarACopia`).
	/// </summary>
	public ReadOnlySpan<byte> CopiaDoQuadroAnterior => _tamDaCopia > 0 ? _vozEntrando.AsSpan(_inicioDaCopia, _tamDaCopia) : default;

	/// <summary>Anota onde ficou a copia: `cauda` e o que o <see cref="FioDoRadio.LerACopia"/> devolveu pro quadro de `tam` bytes.</summary>
	private void GuardarACopiaQueVeio(int tam, int cauda)
	{
		_inicioDaCopia = tam + 1;
		_tamDaCopia = cauda > 1 ? cauda - 1 : 0;
	}

	/// <summary>
	/// MANDA UM QUADRO DE VOZ. **Nao ha destinatario** -- quem ouve e decisao do servidor. Ver
	/// <see cref="Protocol.C2S.Voz"/>.
	/// </summary>
	public void MandarVoz(ushort seq, byte[] dados, int tam, byte[]? anterior = null, int tamAnterior = 0)
	{
		if (!Connected || tam <= 0 || tam > Jandirus.Core.Social.VozLocal.MaxBytesDeQuadro) return;

		var w = Protocol.Begin(Protocol.C2S.Voz);
		// (pedido 235e) O MESMO FORMATO DO RADIO, pelo mesmo escritor: sequencia, quadro, e a copia do quadro anterior.
		FioDoRadio.EscreverQuadroDeQuemFala(w, seq, dados, tam, anterior, tamAnterior);
		// NAO CONFIAVEL. Quadro perdido se joga fora: retransmitir chega depois do proximo e trava a
		// fila atras dele. Ver `Protocol.ChannelVoz`.
		_peer!.Send(w, Protocol.ChannelVoz, DeliveryMethod.Unreliable);
	}

	/// <summary>
	/// O servidor plantou um decalque no chao da zona. Ver `Client/Decalques.cs`.
	///
	/// O ultimo parametro so tem valor no <see cref="Protocol.Decal.Membro"/> (qual peca do corpo
	/// caiu); nos outros sete ele chega <c>Nenhuma</c> e e ignorado.
	/// </summary>
	public event Action<Protocol.Decal, Vec2, Facing, PecaDeCorpo>? DecalqueCaiu;

	/// <summary>Uma peca de corpo no chao, como o retrato da zona a descreve. Ver <see cref="PecasDaZona"/>.</summary>
	public readonly record struct PecaNoChaoInfo(PecaDeCorpo Peca, Vec2 Onde, int RestanteMs);

	/// <summary>
	/// O RETRATO DAS PECAS DE CORPO NO CHAO -- de QUE zona ele e, e o que ha nela. Chega no login e
	/// a cada troca de zona (`S2C.Pecas`), e fica GUARDADO pelo mesmo motivo do
	/// <see cref="CenarioCaido"/>: no login ele chega antes de o `World` existir, e na troca de zona
	/// ele pode chegar antes de o `World` ter terminado de carregar o mapa novo (a troca e diferida
	/// por uma tela de carregamento). Quem planta e o `World.Decalques`, quando a zona dele bater com
	/// a do retrato.
	///
	/// A ZONA VAI JUNTO e nao e enfeite: sem ela o `World` nao teria como saber se o retrato guardado
	/// e do chao que ele acabou de montar ou do chao de onde o jogador saiu.
	/// </summary>
	public (ulong Zona, List<PecaNoChaoInfo> Pecas) PecasDaZona { get; private set; } = (0, []);

	/// <summary>Chegou um retrato novo de pecas (ver <see cref="PecasDaZona"/>).</summary>
	public event Action? PecasChegaram;

	/// <summary>(2026-10-26) Uma marca de destruicao no chao (cratera ou trilha), como o retrato da zona a descreve. Ver <see cref="MarcasDaZona"/>.</summary>
	public readonly record struct MarcaNoChaoInfo(Protocol.Decal Tipo, Vec2 Onde, Facing Dir, int RestanteMs);

	/// <summary>
	/// (2026-10-26) O RETRATO DAS MARCAS DE DESTRUICAO NO CHAO (`S2C.Marcas`) -- as crateras e as trilhas que ficam um dia do jogo. O
	/// irmao do <see cref="PecasDaZona"/>, guardado pelo mesmo motivo: no login ele chega antes de o `World` existir, e na troca de zona
	/// antes de o mapa novo montar. Quem planta e o `World.Decalques`, quando a zona dele bater com a do retrato.
	/// </summary>
	public (ulong Zona, List<MarcaNoChaoInfo> Marcas) MarcasDaZona { get; private set; } = (0, []);

	/// <summary>Chegou um retrato novo de marcas (ver <see cref="MarcasDaZona"/>).</summary>
	public event Action? MarcasChegaram;

	/// <summary>
	/// O QUE EU APRENDI e quantos marcos tenho. Chega quando muda, como o corpo e os atributos.
	/// </summary>
	public HashSet<string> SkillsAprendidas { get; } = new(StringComparer.OrdinalIgnoreCase);
	public int MarcosTotais { get; private set; }
	public int MarcosLivres { get; private set; }

	/// <summary>
	/// O ESTADO DAS MINHAS ARVORES, como o servidor calculou: as que o progresso abriu, o tier de
	/// vitrine de cada uma (e o proximo degrau), as skills acesas e apagadas. Chega na cauda do
	/// `S2C.Skills` (ver `Protocol.PorEstadoDeSkills` pro porque de ser o resultado e nao os
	/// contadores). Quem consome poe isto num `SkillBook` com `CarregarEstado` e pergunta ao
	/// `Avaliar` -- a mesma funcao que o servidor usa pra decidir.
	/// </summary>
	public List<string> SkillsDestravadas { get; private set; } = [];
	public List<Jandirus.Core.Skills.EstadoDeArvore> SkillsArvores { get; private set; } = [];

	/// <summary>
	/// OS VERBS QUE EU POSSO ACIONAR HOJE, ditos pelo servidor -- a mesma lista que o `SabeTecnica` de la
	/// aceita. E daqui que nasce o botao de um verb concedido por NIVEL ou por CASA (o cliente nao tem o
	/// nivel das skills). Ver `Protocol.PorEstadoDeSkills` e `Habilidades.DasSkills`.
	/// </summary>
	public List<string> VerbosAtivos { get; private set; } = [];

	/// <summary>
	/// AS MINHAS SKILLS QUE NAO DEVOLVEM MARCO SE EU AS ESQUECER, ditas pelo servidor: as que eu nao comprei (a
	/// herdada, a dada, a ensinada, a do cargo, a da fusao). So o botao de esquecer da ficha le isto -- pra nao
	/// prometer um reembolso que o servidor nao paga. Ver `Protocol.PorEstadoDeSkills`.
	/// </summary>
	public List<string> SkillsSemReembolso { get; private set; } = [];

	/// <summary>
	/// ESTE PERSONAGEM FOI DESIGNADO VILAO por um admin (`mob/var/isVillain` do DM).
	///
	/// Chega junto das skills, e serve **so pro desenho do menu**: quem decide se a compra sai e o
	/// servidor. Ver `GameServer.MandarSkills`.
	/// </summary>
	public bool SouVilao { get; private set; }

	/// <summary>
	/// OS PLANETAS MORTOS, replicados por `S2C.Mortos`.
	///
	/// O cliente PRECISA da lista porque ele enumera planetas sozinho: a carta estelar chama
	/// `Espaco.PreFeitos()` e `Sistemas.Do` direto e desenha o que esta a anos-luz daqui. Sem isto
	/// ela poria um botao "Viajar" em cima de um mundo que virou po.
	/// </summary>
	public readonly Jandirus.Core.World.RegistroDeMortos Mortos = new();

	/// <summary>
	/// QUANDO A AGONIA DE CADA PLANETA VENCE, em tempo de MUNDO. Chave = <see cref="Jandirus.Core.World.ChaveDePlaneta.Texto"/>.
	///
	/// Existe so no cliente e nao persiste: e a traducao de "segundos que faltam" (o que o servidor
	/// guarda e manda) pra "que horas isso acaba" (o que o desenho precisa). Ver o handler de
	/// <see cref="Protocol.S2C.Mortos"/>.
	/// </summary>
	private readonly Dictionary<string, double> _agoniaAte = [];

	/// <summary>
	/// ============================ A LISTA DE MORTOS CHEGOU -- E O QUE ISSO VIRA AQUI DENTRO ============================
	/// Separado do `case` do pacote por um motivo so: e o unico jeito de uma bancada exercitar a
	/// CONVERSAO de verdade (segundos que faltam -> prazo absoluto -> intensidade) em vez de escrever
	/// o resultado dela na mao. O `case` le os bytes e chama isto; a bancada monta a lista e chama
	/// isto. Um caminho, dois chamadores -- e nenhum atalho que pule o que se quer medir.
	///
	/// SUBSTITUI, NAO ACRESCENTA: o pacote e a lista INTEIRA (ver `S2C.Mortos`), e e exatamente isso
	/// que faz um planeta RESTAURADO por admin voltar a aparecer na carta sem precisar de um segundo
	/// pacote dizendo "esqueca aquele".
	///
	/// ============================ E O PRAZO DE QUEM JA MORREU NAO E APAGADO ============================
	/// O pacote do COMMIT chega com `faltam = 0` -- e e nesse instante que a explosao tem que ser
	/// desenhada. Limpar o dicionario inteiro e refaze-lo apagaria o prazo do unico planeta que
	/// precisa dele, e o mundo sumiria entre dois quadros em vez de estourar (que e literalmente o
	/// defeito que este trabalho veio consertar).
	///
	/// Entao so sai daqui a chave que **desapareceu da lista** -- ou seja, planeta RESSUSCITADO. Quem
	/// continua morto continua com o prazo vencido, e o `PlanetaDesenhado` usa esse numero NEGATIVO
	/// pra saber que esta no meio do proprio estouro.
	/// ==============================================================================================
	///
	/// ============================ "FALTAM" VIRA "ATE QUANDO", AQUI E SO AQUI ============================
	/// O servidor guarda e manda SEGUNDOS QUE RESTAM (ver `EstadoDaMorte.Faltam`: o relogio do mundo
	/// anda com o servidor desligado, e um prazo absoluto no disco faria uma noite fora consumir o
	/// pavio). O CLIENTE precisa do contrario: um prazo absoluto, pra desenhar a rampa como funcao
	/// pura do relogio, sem um pacote por quadro e sem um segundo contador andando por conta propria.
	/// Mesmo desenho do `ClimaForcado.Ate`, que ja faz isto do lado de la.
	/// ================================================================================================
	/// </summary>
	internal void AplicarMortos(List<Jandirus.Core.World.EstadoDaMorte> lista)
	{
		var vistos = new HashSet<string>(lista.Count);

		foreach (Jandirus.Core.World.EstadoDaMorte e in lista)
		{
			vistos.Add(e.Chave);

			// ============================ E O PRAZO **NEGATIVO** DE UM MUNDO JA MORTO TAMBEM ENTRA ============================
			// Antes o crivo era so `Faltam > 0`, e isso deixava um buraco que so aparecia com os
			// destrocos: quem estava online quando o planeta morreu ficava com o prazo vencido aqui
			// dentro e contava negativo direitinho, mas **quem chegava na orbita 30 s depois nao tinha
			// entrada nenhuma** -- o `SegundosAteOEstouro` devolvia nulo e ele nao via rescaldo nenhum.
			// Duas telas discordando no mesmo lugar e exatamente o que o *"server sync"* do dono proibe.
			//
			// O conserto nao inventou campo: o servidor passou a deixar o `Faltam` de um destruido
			// **continuar descendo** ate o fim da janela dos destrocos (ver `GameServer.TickDaDestruicao`),
			// e este lado passou a aceitar o numero negativo que ja vinha no pacote. Zero byte novo.
			//
			// O CRIVO E A FASE, e nao o sinal: pra quem ainda esta MORRENDO, `Faltam` e o que resta do
			// ESTAGIO (nao do estouro), e um valor negativo ali seria save corrompido -- nao um prazo.
			// =============================================================================================================
			if (e.Faltam > 0 || Jandirus.Core.World.MortePlanetaria.EstaMorto(e.Fase))
				_agoniaAte[e.Chave] = TempoDoMundo + e.Faltam;
		}

		foreach (string k in _agoniaAte.Keys.ToList())
			if (!vistos.Contains(k)) _agoniaAte.Remove(k);

		Mortos.Substituir(lista);
		MortosMudaram?.Invoke();
	}

	/// <summary>
	/// ============================ A AGONIA DESTE PLANETA, DE 0 A 1 ============================
	/// A MESMA fracao que o servidor usa pra apertar o ceu, encurtar o tremor e derrubar mais chao --
	/// <see cref="Jandirus.Core.World.MortePlanetaria.Intensidade"/>, no Core, chamada pelos dois
	/// lados. Uma segunda conta aqui seria uma segunda rampa: a crosta de magma no espaco divergiria
	/// do chao tremendo no primeiro ajuste, e nada apontaria pra isso.
	///
	/// Devolve 0 pra planeta vivo ou ja destruido -- ausencia e a resposta, como no registro.
	/// =====================================================================================
	/// </summary>
	public double IntensidadeDaAgonia(Jandirus.Core.World.ChaveDePlaneta chave)
	{
		if (Mortos.De(chave) is not { } e) return 0;
		return Jandirus.Core.World.MortePlanetaria.Intensidade(
			e.Fase, e.Estagio, SegundosAteOEstouro(chave) ?? e.Faltam);
	}

	/// <summary>
	/// Quantos segundos faltam pra este planeta estourar (nulo = nao esta em contagem).
	///
	/// **Pode ficar NEGATIVO por um instante**, e isso e de proposito: e a janela entre o relogio
	/// local cruzar o prazo e o `S2C.Mortos` do commit chegar. E nela que a explosao e desenhada --
	/// ver `Client/CeuDoEspaco.PlanetaDesenhado`. Cortar em zero apagaria o unico momento do efeito.
	/// </summary>
	public double? SegundosAteOEstouro(Jandirus.Core.World.ChaveDePlaneta chave) =>
		_agoniaAte.TryGetValue(chave.Texto, out double ate) ? ate - TempoDoMundo : null;

	/// <summary>A lista de mortos mudou -- a carta estelar se redesenha.</summary>
	public event Action? MortosMudaram;

	/// <summary>
	/// OS NOMES DADOS AOS PLANETAS (o batismo), replicados por `S2C.NomesDePlanetas`. O planeta continua se
	/// chamando o que sempre se chamou POR DENTRO (o nome faz parte da identidade da zona); isto e o que se
	/// MOSTRA -- ver `Core/World/NomesDePlanetas.cs`.
	/// </summary>
	public readonly Jandirus.Core.World.RegistroDeNomes NomesDosPlanetas = new();

	/// <summary>O MEU direito de batizar o chao em que estou (o cabecalho pessoal do pacote).</summary>
	public Jandirus.Core.World.Batismo.Direito DireitoDeBatismo { get; private set; }

	/// <summary>Quem pisou primeiro no mundo em que estou ("" fora de mundo gerado, ou sem descobridor).</summary>
	public string DescobridorDaqui { get; private set; } = "";

	/// <summary>A lista de nomes (ou o meu direito sobre este chao) mudou.</summary>
	/// <summary>
	/// O SERVIDOR RESPONDEU O QUE DA PRA LEVAR de quem esta nocauteado ao meu alcance: (id do caido, nome dele,
	/// a lista, e o zeni e os recursos que ele carrega). Chega depois do verbo `saquear` sem argumento, e de novo
	/// depois de cada coisa levada. O id ZERO manda fechar: nao ha mais caido ao alcance.
	/// </summary>
	public event Action<int, string, List<Jandirus.Core.Items.Pilha>, double, double>? SaqueAberto;

	public event Action? NomesDosPlanetasMudaram;

	/// <summary>O nome que se MOSTRA pra um corpo da carta estelar: o batizado, ou o dele.</summary>
	public string NomeDoPlaneta(Jandirus.Core.World.PlanetaNoEspaco p) =>
		NomesDosPlanetas.NomeVisto(Jandirus.Core.World.ChaveDePlaneta.De(p).Texto, p.Nome);

	/// <summary>O mesmo pra uma zona. Zona que nao e planeta (espaco, alem, nave) fica com o nome dela.</summary>
	public string NomeDaZona(ZoneKey z) =>
		Jandirus.Core.World.ChaveDePlaneta.Da(z) is { } chave ? NomesDosPlanetas.NomeVisto(chave.Texto, z.Name) : z.Name;

	/// <summary>Como se chama o lugar em que estou, pra quem le.</summary>
	public string NomeDoLugar => NomeDaZona(Zone);
	public event Action? SkillsMudaram;

	/// <summary>Os efeitos ligados em mim agora ("invisivel", "escudo"). So pra HUD.</summary>
	public HashSet<string> EfeitosAtivos { get; } = new(StringComparer.Ordinal);

	/// <summary>Caiu um efeito: id e por quantos ms (0 = saiu, negativo = enquanto durar).</summary>
	public event Action<string, long>? EfeitoCaiu;

	/// <summary>
	/// Uma construcao de pe. `Nome`/`Arte`/`Estado`/`Pixel` vem DO SERVIDOR e nao do catalogo local: o
	/// catalogo do cliente so tem o que ELE pode comprar, e a bancada de outra pessoa tem que
	/// aparecer do mesmo jeito.
	///
	/// O `Nome` ENTROU DEPOIS, e pelo mesmo argumento da arte -- ele so faltava. O catalogo do cliente
	/// vem do `Ofertas`, que **esconde mobilia de mapa** (custo negativo): banco, macieira, porta da
	/// Sala do Tempo e as duas pecas da ponte nunca chegavam nele, e o menu da tecla E caia no ultimo
	/// recurso (`tipo.Replace('_', ' ')`) -- o jogador lia "Ship Control" e "Time Chamber Door", em
	/// ingles, no meio de um jogo em portugues.
	/// </summary>
	/// <param name="Feitas">
	/// As melhorias de uma vez so que ESTA maquina ja tem (os bits de `Interacoes.MelhoriaUnicaFeita` /
	/// `MelhoriaNoTeto`): o menu da tecla E tira da lista o que nao da mais pra comprar nela.
	/// </param>
	public readonly record struct ObraInfo(int Id, string Tipo, string Nome, Vector2 Pos, bool Aparafusada,
										   int Lab, string Dono,
										   string Arte, string Estado, Vector2 Pixel, bool Densa, byte Feitas = 0, bool Liberada = false);

	/// <summary>
	/// Uma linha do catalogo de tecnologia, com o motivo do nao (0 = pode) e a ARTE.
	///
	/// A arte vem do servidor porque o cliente nao le `construcoes.json` -- ele so conhece o que
	/// pode comprar, e conhece pelo pacote. Ver `MandarCatalogoDeObras`.
	/// </summary>
	public readonly record struct OfertaDeObra(string Id, string Nome, double Custo, double Tech,
											   int Recusa, string Arte, string Estado);

	/// <summary>Um estilo de luta que eu sei, com a maestria e o teto dela.</summary>
	public readonly record struct EstiloInfo(string Id, string Nome, double Maestria, double Teto);

	public List<EstiloInfo> Estilos { get; private set; } = [];
	public string EstiloAtual { get; private set; } = "";
	public event Action? EstilosMudaram;

	/// <summary>
	/// UM CHEFE QUE EU JA VI, e portanto posso reenfrentar dentro da propria mente.
	///
	/// O NOME VEM DO SERVIDOR porque o cliente nao le o `npcs.json` -- mesmo argumento (e mesma
	/// frase) da <see cref="OfertaDeObra"/> logo acima. Ver `Protocol.S2C.MenteChefes`.
	/// </summary>
	public readonly record struct ChefeVisto(string Molde, string Nome);

	public List<ChefeVisto> ChefesVistos { get; private set; } = [];
	public event Action? ChefesVistosMudaram;

	/// <summary>
	/// (2026-10-27, o pedido 124c) Uma linha da LISTA DA MENTE: a categoria (`Core.Npc.MenteOponentes.Tipo`), o id do pedido, o nome e a
	/// foto quando o servidor a manda (os habitantes e os chefes; o jogador e o reflexo saem da memoria deste cliente). Ver `TelaDaMente`.
	/// </summary>
	public readonly record struct OponenteDaMente(byte Tipo, string Id, string Nome, string Raca, string Genero,
												  Jandirus.Core.Appearance.Appearance? Foto);

	public List<OponenteDaMente> OponentesDaMente { get; private set; } = [];

	/// <summary>A lista chegou: verdadeiro = a tela abre agora; falso = fecha (a luta comecou).</summary>
	public event Action<bool>? OponentesDaMenteMudaram;

	/// <summary>
	/// ALGUEM QUE ESTA DENTRO DE MIM (so um Majin recebe isto). O NUMERO e o que o botao de expelir manda
	/// de volta; DEVORADO e o NPC que virou so poder emprestado. Ver `Protocol.S2C.AbsorvidosDoMajin`.
	/// </summary>
	public readonly record struct AbsorvidoDoMajin(int Numero, string Nome, bool Devorado);

	/// <summary>
	/// UM CAMPO DE GRAVIDADE LIGADO NA MINHA ZONA: o tile da maquina, o alcance dela e os tiles que o campo
	/// alcancou escorrendo sem atravessar parede. Ver `Protocol.S2C.CamposDeGravidade`. So desenho -- quem
	/// decide quem pesa e o servidor.
	/// </summary>
	public sealed record CampoDeGravidadeVisto(Vector2I Maquina, int Alcance, Vector2I[] Tiles);

	public List<CampoDeGravidadeVisto> CamposDeGravidade { get; private set; } = [];

	/// <summary>
	/// Sobe a cada lista que chega. Quem pinta os campos (`CamposDeGravidadeNaTela`) compara este numero em
	/// vez de assinar um evento: e um node so, que vive o tempo todo, e assim nao ha assinatura pra vazar.
	/// </summary>
	public int VersaoDosCampos { get; private set; }

	public List<AbsorvidoDoMajin> AbsorvidosDoMajin { get; private set; } = [];
	public event Action? AbsorvidosDoMajinMudaram;

	/// <summary>
	/// AS TECNICAS DE KI QUE EU INVENTEI, e o rascunho aberto na mesa (nulo = nenhum).
	///
	/// ============================ O CLIENTE NAO CALCULA PONTO NENHUM ============================
	/// Estes objetos sao o modelo do `Core`, mas a tela NUNCA chama `Aplicar` neles: ela manda o
	/// verbo `ca_comprar` e desenha o que voltou. E de proposito, e e a regra 4 da casa -- a tabela
	/// de precos tem dezoito linhas e tres guardas que o proprio DM escreveu diferente entre si;
	/// duas copias dela divergiriam no primeiro ajuste.
	///
	/// Que o modelo VIAJE nao e o mesmo que o cliente DECIDIR: ele viaja porque a tela precisa
	/// mostrar `Gasto`, e mostrar um `Gasto` calculado do lado errado e como um jogo passa a
	/// discordar de si mesmo.
	/// ========================================================================================
	/// </summary>
	public List<Jandirus.Core.Skills.TecnicaCustomizada> Customizadas { get; private set; } = [];
	public Jandirus.Core.Skills.TecnicaCustomizada? Mesa { get; private set; }
	public event Action? CustomizadasMudaram;

	/// <summary>(2026-10-27) A LINGUA DO MEU SAY (o pedido 118) -- o `S2C.Linguas`. Ver `Core/Races/Linguas.cs`.</summary>
	public string LinguaDaFala { get; private set; } = Jandirus.Core.Races.Linguas.Galactica;

	/// <summary>(2026-10-27) As linguas que o meu corpo conhece: as que ele fala inteiras e as que esta aprendendo (maestria 0..1, e se foi ensinado).</summary>
	public List<(string Id, float Maestria, bool Ensinada)> LinguasConhecidas { get; private set; } = [];
	public event Action? LinguasMudaram;

	/// <summary>
	/// (2026-10-27) O DRENO DE KI DO CORPO AGORA (`Fighter.BaseDrain`), no fim do pacote da mesa: a tela diz quanto Ki o tiro gasta (o pedido
	/// 116). Zero = um servidor velho, que nao o manda.
	/// </summary>
	public float DrenoDeKiDaMesa { get; private set; }

	/// <summary>(2026-10-27) Os segundos de carga de UM segundo da mesa, com as pericias de agora (`Projetil.SegundosDeCarga`). Zero = servidor velho.</summary>
	public float CargaDaMesa { get; private set; }

	/// <summary>Assume (ou solta, com "-") uma postura de luta.</summary>
	public void SendEstilo(string id)
	{
		if (!Connected) return;
		var w = Protocol.Begin(Protocol.C2S.Estilo);
		w.Put(id);
		_peer?.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
	}

	/// <summary>O que eu carrego. Chega inteiro quando muda -- ver `S2C.Inventario`.</summary>
	public Jandirus.Core.Items.Inventario Mochila { get; private set; } = new();
	public event Action? MochilaMudou;

	/// <summary>
	/// AS PECAS QUE EU VISTO AGORA, na ordem em que estao no corpo -- a fileira "vestindo" da mochila. Chegam
	/// no MESMO pacote da mochila (ver `Protocol.PutInventario`, que conta por que nao saem do `PeerLook`), e
	/// por isso o <see cref="MochilaMudou"/> avisa das duas.
	/// </summary>
	public List<Jandirus.Core.Appearance.PecaDeRoupa> Vestindo { get; } = [];

	/// <summary>
	/// UMA COISA DE ESFERA NO CHAO DESTA ZONA: a estatua, uma das sete, ou o dragao de pe.
	///
	/// A FOLHA E UM SIMBOLO ("comum", "namek", "estatua", "shenron", "porunga") e nao um `res://` --
	/// ver `Protocol.S2C.Esferas`, que explica por que aqui e diferente da <see cref="ObraInfo"/>.
	/// Quem traduz e o `EsferaDesenhada.FolhaDe`.
	/// </summary>
	public readonly record struct EsferaInfo(int Id, Protocol.CoisaDeEsfera Tipo, int Numero,
											 Vector2 Pos, bool Inerte, string Folha);

	public List<EsferaInfo> Esferas { get; private set; } = [];
	public event Action? EsferasMudaram;

	/// <summary>
	/// UMA COISA LARGADA NO CHAO DESTA ZONA -- um item, um monte de zeni ou uma bolsa de recursos (`S2C.Chao`; a
	/// regra esta em `Core/Items/Chao.cs`). `Pos` e o centro da celula em que ela esta.
	/// </summary>
	/// (2026-10-15) `Arte`: a folha que a tela desenha no lugar da do item -- os pesos largados com a arte do dono deles.
	public readonly record struct LargadoInfo(int Id, Jandirus.Core.Items.TipoDeLargado Tipo, string Item,
											  double Quantidade, Vector2 Pos, string Arte = "");

	/// <summary>O chao da zona em que eu estou: a lista inteira, trocada a cada `S2C.Chao`.</summary>
	public List<LargadoInfo> Largados { get; private set; } = [];
	public event Action? ChaoMudou;

	/// <summary>Uma Super Esfera ao meu alcance, no espaco. Dono vazio = livre.</summary>
	public readonly record struct SuperInfo(int Numero, Vector2 Pos, string Dono, bool Minha);

	public List<SuperInfo> Supers { get; private set; } = [];

	/// <summary>(2026-10-29, o pedido 173) Uma Super Esfera que o SUPER RADAR marca no mapa do espaco: onde ela esta e se ja tem dono.</summary>
	public readonly record struct SuperNoMapa(int Numero, Vector2 Pos, bool TemDono);

	/// <summary>As sete no mapa do espaco -- so com o Super Radar na mochila (o fim do `S2C.SuperEsferas`). Vazia sem ele. Ver `MapaEstelar`.</summary>
	public List<SuperNoMapa> SupersNoMapa { get; private set; } = [];

	/// <summary>Quantas das sete Super Esferas sao minhas. E o placar da aba Nav.</summary>
	public int MinhasSupers { get; private set; }

	/// <summary>A frase do radar dourado, ja resolvida pelo servidor. Vazia = sem sinal.</summary>
	public string SinalDourado { get; private set; } = "";
	public event Action? SupersMudaram;

	/// <summary>
	/// OS FATOS DESTE PERSONAGEM QUE SO O SERVIDOR SABE (`S2C.Fatos`): tem coletores, ha um convite na mesa,
	/// guia um aluno, domina este planeta... So servem pra decidir que verbs APARECEM -- ver `PosseDoCliente`.
	/// </summary>
	public Jandirus.Core.Verbos.Fatos Fatos { get; private set; }
	public event Action? FatosMudaram;

	/// <summary>
	/// UM PEDIDO QUE ESPERA A MINHA RESPOSTA (`S2C.Pedidos`): de que tipo (o fato dele -- e por ele que se acham os
	/// verbs de responder, `PedidosPendentes.Respostas`), o que dizer, e quantos segundos faltavam quando o pacote
	/// chegou (0 = sem prazo).
	/// </summary>
	public readonly record struct PedidoInfo(Jandirus.Core.Verbos.Fatos Fato, string Texto, int Segundos);

	/// <summary>Os pedidos pendentes de agora: a lista inteira, trocada a cada `S2C.Pedidos`. Quem desenha e o `PainelDePedidos`.</summary>
	public List<PedidoInfo> Pedidos { get; private set; } = [];
	public event Action? PedidosMudaram;

	/// <summary>(2026-10-31, o pedido 198) Uma noticia do Jornal Galactico: o tipo (o selo e a ordem -- `GameServer.TipoDeNoticia`) e o texto.</summary>
	public readonly record struct NoticiaInfo(byte Tipo, string Texto);

	/// <summary>(2026-10-31, o pedido 198) Uma edicao do Jornal Galactico: o dia, a data e as noticias.</summary>
	public sealed record EdicaoInfo(long Dia, string Data, List<NoticiaInfo> Noticias);

	/// <summary>A ultima edicao do Jornal Galactico (`S2C.Jornal`) -- nula antes da primeira. Quem desenha e o `JornalGalactico`.</summary>
	public EdicaoInfo? Jornal { get; private set; }

	/// <summary>Chegou uma edicao: verdadeiro = a edicao nova (o aviso no canto); falso = a pedida pelo `jornal_ler` (a janela abre).</summary>
	public event Action<bool>? JornalChegou;

	private void LerJornal(NetDataReader reader)
	{
		bool aviso = reader.GetBool();
		long dia = reader.GetLong();
		string data = reader.GetString();
		int n = reader.GetByte();
		var noticias = new List<NoticiaInfo>(n);
		for (int i = 0; i < n; i++) noticias.Add(new NoticiaInfo(reader.GetByte(), reader.GetString()));
		Jornal = new EdicaoInfo(dia, data, noticias);
		JornalChegou?.Invoke(aviso);
	}

	/// <summary>Um dominio meu que ainda esta de pe -- uma das saidas do refugio (a opcao B1).</summary>
	public readonly record struct RefugioDominio(string Chave, string Nome, bool Escolhido, float Minutos);

	/// <summary>Um mundo vivo perto de onde era casa -- a outra saida (a opcao B2).</summary>
	public readonly record struct RefugioVizinho(string Nome, float Minutos, float Gravidade, bool Serve);

	/// <summary>
	/// O PLANETA NATAL DESTE PERSONAGEM FOI DESTRUIDO? Enquanto for falso, nada do refugio existe --
	/// e a tela e o botao do menu somem. Ver <see cref="Protocol.S2C.Refugio"/>.
	/// </summary>
	public bool RefugioPrecisa { get; private set; }

	/// <summary>O nome que o jogador le do planeta que acabou ("Terra", e nao "Earth").</summary>
	public string RefugioNatal { get; private set; } = "";

	public List<RefugioDominio> RefugioDominios { get; private set; } = [];
	public List<RefugioVizinho> RefugioVizinhos { get; private set; } = [];

	/// <summary>Perto de casa so sobrou mundo pesado demais -- ver `MotivoDoRefugio.MundoPesado`.</summary>
	public bool RefugioReserva { get; private set; }

	/// <summary>(v0.3.0) A TERRA serve de refugio agora (viva e com mapa) -- a saida B3, o ponto de encontro.</summary>
	public bool RefugioTerra { get; private set; }

	/// <summary>(v0.3.0) A Terra e a saida ESCOLHIDA (o `ServerPlayer.RefugioNaTerra`, e so com ela servindo).</summary>
	public bool RefugioTerraEscolhida { get; private set; }

	/// <summary>(v0.3.0) A quantos minutos de voo a Terra fica de onde era casa.</summary>
	public float RefugioMinutosAteATerra { get; private set; }

	public event Action? RefugioMudou;

	/// <summary>
	/// O SERVIDOR PEDIU PRA TELA APARECER AGORA. Evento separado do <see cref="RefugioMudou"/> de
	/// proposito: a atualizacao redesenha quem ja esta olhando, e este ABRE -- juntar os dois faria
	/// cada resposta de escolha reabrir a tela que o jogador acabou de fechar.
	/// </summary>
	public event Action? RefugioPediuAbrir;

	public List<ObraInfo> Obras { get; private set; } = [];
	public List<OfertaDeObra> Catalogo { get; private set; } = [];
	public double TechNivel { get; private set; }
	public double Zeni { get; private set; }
	public double TechXp { get; private set; }
	public double TechXpAlvo { get; private set; } = 100;
	public event Action? ObrasMudaram;
	public event Action? TechMudou;

	/// <summary>
	/// PORTAS: `completo` (esta e a lista inteira da zona) + as celulas que mudaram.
	///
	/// (2026-12-15, o pedido 393) O retrato da chegada pode vir antes do mundo no login ou durante a tela de viagem.
	/// Guardar as abertas da zona atual para montar as portas do bairro no estado que o servidor ja enviou.
	/// </summary>
	public event Action<bool, List<(int X, int Y, bool Aberta)>>? PortasMudaram;
	internal readonly HashSet<(int X, int Y)> PortasAbertasNoMapa = [];

	/// <summary>
	/// AS FERIDAS DE CADA CORPO DA ZONA, guardadas por id.
	///
	/// GUARDADAS, e nao so emitidas: o pacote chega quando o servidor quer, e o boneco de quem ele
	/// descreve pode nem existir ainda -- quem CRIA o `RemotePlayer` e o snapshot. E a mesma dupla
	/// do `PeerLook`, que ja resolveu isto: guarda sempre, aplica se o boneco existir, e o
	/// nascimento do boneco consulta o que estava guardado.
	/// </summary>
	public readonly Dictionary<int, Jandirus.Core.Combat.MascaraDeFeridas> Feridas = [];

	/// <summary>Chegou (ou mudou) a mascara de alguem: id.</summary>
	public event Action<int>? FeridasMudaram;

	/// <summary>
	/// QUEM ESTA MORTO na minha zona -- o id de cada corpo com AUREOLA.
	///
	/// GUARDADO pelo mesmo motivo das <see cref="Feridas"/> e do `PeerLook`: o pacote e reliable e
	/// chega quando o servidor quer, e o boneco que ele descreve pode nem existir ainda (quem CRIA o
	/// `RemotePlayer` e o snapshot, por outro canal). Sem guardar, um morto que entra na minha tela
	/// nasceria sem aureola e so a ganharia se morresse de novo -- o que nao acontece.
	///
	/// UM CONJUNTO E NAO UM `Dictionary&lt;int,bool&gt;`: "nao esta aqui" ja quer dizer vivo, e um
	/// mapa de bools teria dois jeitos de dizer a mesma coisa (ausente e `false`).
	/// </summary>
	public readonly HashSet<int> ComAureola = [];

	/// <summary>
	/// (v0.3.2) QUEM ESTA DE PASSAGEM entre os vivos -- o morto que chegou pela Transmissao Instantanea e volta em 5 s. Vem no mesmo
	/// pacote da aureola (`S2C.Aureola`), e o desenho e o corpo meio transparente.
	/// </summary>
	public readonly HashSet<int> DePassagem = [];

	/// <summary>Alguem morreu ou voltou a vida: id.</summary>
	public event Action<int>? AureolaMudou;

	/// <summary>(v0.3.2) As escolhas que o servidor mandou pra uma pergunta do menu da tecla E (`S2C.Escolhas`): o verbo, a lista e QUANDO chegou.</summary>
	public sealed record ListaDeEscolhas(string Verbo, List<string> Itens, ulong ChegouEm);

	/// <summary>(v0.3.2) A ultima lista de escolhas que chegou. Ver <see cref="ListaDeEscolhas"/>.</summary>
	public ListaDeEscolhas? Escolhas { get; private set; }

	/// <summary>(v0.3.2) Chegou uma lista de escolhas: o verbo dela.</summary>
	public event Action<string>? EscolhasChegaram;

	/// <summary>Uma celula do cenario caiu (knockback contra parede): virou chao.</summary>
	public event Action<int, int>? CenarioCaiu;

	/// <summary>
	/// UM ADMIN REFEZ O CENARIO DESTA ZONA: esqueca todo o estrago.
	///
	/// Evento separado do <see cref="CenarioCaiu"/> porque a acao e de outra natureza. Uma celula
	/// que cai e uma alteracao pontual, e o cliente sabe fazer (apaga as camadas, escreve terra
	/// batida). Desfazer, nao: ele nao guardou o que havia ali antes. A unica volta possivel e
	/// recarregar a zona do disco -- e e isso que o `World` faz ao ouvir isto.
	/// </summary>
	public event Action<ulong>? CenarioRefeito;

	/// <summary>
	/// TUDO QUE JA CAIU nesta zona, guardado.
	///
	/// ============================ POR QUE PRECISA SER GUARDADO ============================
	/// O servidor manda a lista do estrago (`MandarCenario`) no MESMO instante em que aceita o
	/// jogador -- e nessa hora o `World` ainda nao existe, entao ninguem esta ouvindo o evento. O
	/// resultado e um mapa DIFERENTE em cada tela: quem estava presente viu a parede cair, quem
	/// chegou depois continua vendo a parede de pe. E como a parede tambem e colisao, os dois
	/// passam a discordar sobre onde da pra andar -- que e o desync de posicao que o dono
	/// fotografou.
	///
	/// E EXATAMENTE O MESMO DEFEITO que as construcoes tinham (`DesenharObras` so rodava no
	/// evento). A cura e a mesma: guardar aqui e reaplicar quando a zona carrega.
	/// =====================================================================================
	/// </summary>
	public readonly List<(int X, int Y)> CenarioCaido = [];

	/// <summary>
	/// DE QUE ZONA E A LISTA <see cref="CenarioCaido"/>. Vem no retrato (`S2C.Cenario`, modo retrato)
	/// e zera na troca de zona: entre o `ZoneChanged` e o retrato da zona nova ela e 0, "de zona
	/// nenhuma", e o `World` nao aplica nada -- nem no chao velho, que ainda esta montado, nem no
	/// novo, que ainda nao esta.
	/// </summary>
	public ulong CenarioDaZona { get; private set; }

	// (2026-12-18, o pedido 429) Faz parte do retrato de cenario. Nunca reaproveitar a arena de outro mundo.
	internal int ClareiraDoCell429 { get; private set; }

	/// <summary>O retrato do estrago de uma zona chegou (ver <see cref="CenarioDaZona"/>).</summary>
	public event Action? CenarioChegou;

	/// <summary>Quantos retratos de cenario ja chegaram nesta sessao -- so pras bancadas.</summary>
	public int RetratosDeCenarioDeTeste { get; private set; }

	/// <summary>
	/// Zera o estrago guardado -- e os blocos erguidos, que sao da zona pelo mesmo motivo. Devolve `true`
	/// pra caber no `when` do `switch`.
	/// </summary>
	private bool LimparCenario()
	{
		CenarioCaido.Clear();
		CenarioDaZona = 0;
		ClareiraDoCell429 = 0;
		PortasAbertasNoMapa.Clear();
		Blocos.Clear();
		BlocosDaZona = 0;
		return true;
	}

	// =====================================================================
	// OS BLOCOS ERGUIDOS (parede, piso, porta) -- ver `GameServer.Blocos.cs`
	// =====================================================================
	/// <summary>Um bloco erguido, como este cliente o conhece: qual e, e as marcas DESTE jogador.</summary>
	public readonly record struct BlocoInfo(ushort Numero, byte Marcas)
	{
		public bool Meu => (Marcas & Protocol.BlocoMeu) != 0;
		public bool Trancado => (Marcas & Protocol.BlocoTrancado) != 0;
		public bool Aberto => (Marcas & Protocol.BlocoAberto) != 0;
		public bool SeiASenha => (Marcas & Protocol.BlocoSeiASenha) != 0;
	}

	/// <summary>
	/// OS BLOCOS DA ZONA, por celula. Guardados aqui e nao so desenhados, pelo motivo escrito no
	/// <see cref="CenarioCaido"/>: quem aplica e o `World`, e so quando o chao DESTA zona esta montado.
	/// </summary>
	public readonly Dictionary<(int X, int Y), BlocoInfo> Blocos = [];

	/// <summary>De que zona e a lista <see cref="Blocos"/>. Zero entre o `ZoneChanged` e o retrato da zona nova.</summary>
	public ulong BlocosDaZona { get; private set; }

	/// <summary>O retrato dos blocos de uma zona chegou.</summary>
	public event Action? BlocosChegaram;

	/// <summary>Um bloco subiu, trocou, ou (com `ePorta`) uma porta abriu, fechou ou trocou de senha.</summary>
	public event Action<int, int, bool>? BlocoMudou;

	/// <summary>Um bloco saiu: desmanchado pelo dono, ou (com `derrubado`) derrubado na porrada.</summary>
	public event Action<int, int, bool>? BlocoSaiu;

	/// <summary>
	/// ERGUER OU DESMANCHAR UM BLOCO. So a celula viaja: quem decide se sobe e o servidor. O formato casa
	/// byte a byte com o leitor de `C2S.Bloco` em `GameServer.cs`.
	/// </summary>
	public void SendBloco(byte acao, int cx, int cy, int numero, string senha = "")
	{
		if (!Connected) return;
		var w = Protocol.Begin(Protocol.C2S.Bloco);
		w.Put(acao);
		w.Put((ushort)cx);
		w.Put((ushort)cy);
		w.Put((ushort)numero);
		w.Put(senha);
		_peer?.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
	}

	/// <summary>O canal unico de tecnologia. Ver `GameServer.Tech.cs`.</summary>
	/// <summary>
	/// O CANAL DOS VERBS: comando + argumento. Mesmo formato do <see cref="SendTech"/>, e pelo
	/// mesmo motivo -- sao dezenas de acoes soltas, e um opcode por acao encheria o protocolo.
	/// Quem autoriza (admin, por exemplo) e o SERVIDOR.
	/// </summary>
	/// <summary>
	/// O ESPIAO DE VERBOS -- nulo em jogo. SO PRA BANCADA (`--diagembarque`).
	///
	/// ============================ POR QUE UMA VARREDURA PRECISA DELE ============================
	/// A pergunta *"nao ha um segundo caminho pra a mesma acao"* nao se responde lendo rotulo de
	/// botao: o rotulo pode dizer "Ir" e o `Pressed` mandar `nave_lancar`. Quem sabe o que um botao
	/// FAZ e este metodo, porque ele e o funil unico -- e a unica varredura honesta e apertar tudo e
	/// ver o que sai por aqui.
	///
	/// E ele DEVOLVE se deixa passar (`false` = engole) porque apertar tudo pra ver o que sai nao
	/// pode ser o mesmo que MANDAR tudo: uma varredura que mande de verdade dispara viagem
	/// interestelar, invasao de planeta e o que mais estiver na aba. Com o espiao engolindo, a
	/// bancada exercita a LIGACAO do botao sem exercitar o comando.
	/// ========================================================================================
	/// </summary>
	public static Func<string, string, bool>? EspiaoDeVerbos;

	// (2026-12-18, o pedido 448) Uma confirmacao para as seis formas. A previa fica no cliente.
	internal void SendCoresBio448(Jandirus.Core.Appearance.Appearance paleta) =>
		SendVerbo("bio_cores", Protocol.PaletaBio448(paleta));

	// (2026-12-20, o pedido 466) Salvar a paleta nao reaplica os corpos nem volta a forma inicial.
	internal void SendCoresFrost466(Jandirus.Core.Appearance.Appearance paleta) =>
		SendVerbo("frost_cores", Protocol.PaletaFrost466(paleta));

	// (2026-12-20, o pedido 470) Uma peca vestida de cada vez. O servidor confere a peca original.
	internal void SendRoupa470(int slot, Jandirus.Core.Appearance.PecaDeRoupa antes, Jandirus.Core.Appearance.PecaDeRoupa depois)
	{
		string pedido = Protocol.Roupa470(slot, antes, depois);
		if (pedido.Length > 0) SendVerbo("roupa_cores", pedido);
	}

	public void SendVerbo(string cmd, string arg = "")
	{
		// ANTES do `Connected`: o que esta sob varredura e o que a TELA tentou mandar, e um botao
		// religado a um verbo velho continua sendo um segundo caminho mesmo com o fio caido.
		if (EspiaoDeVerbos is { } espiao && !espiao(cmd, arg)) return;
		if (!Connected) return;
		var w = Protocol.Begin(Protocol.C2S.Verbo);
		w.Put(cmd);
		w.Put(arg);
		_peer?.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
	}

	/// <summary>
	/// O ESPIAO DO CANAL DE TECNOLOGIA -- nulo em jogo. SO PRA BANCADA (`--diaginstalar`).
	///
	/// ============================ POR QUE A REGRA 3 PRECISA DELE ============================
	/// *"a previa e LOCAL: nenhum outro jogador ve"*. A leitura barata disso e "a lista de obras nao
	/// mudou enquanto o fantasma andava" -- e ela e **fraca**, porque um pacote que sai e o servidor
	/// recusa tambem nao muda lista nenhuma. Ficaria verde num cliente que tagarela.
	///
	/// A pergunta forte e a outra ponta: **nenhum byte saiu**. Este e o funil unico do canal onde
	/// "posicionar" e "construir" viajam (ver <see cref="SendTech"/>), entao o que nao passa por aqui
	/// nao chegou ao servidor por ele.
	///
	/// Ele DEVOLVE se deixa passar, como o <see cref="EspiaoDeVerbos"/>: `false` engole. E o que
	/// permite a uma bancada exercitar a LIGACAO de um botao sem disparar a acao.
	/// =====================================================================================
	/// </summary>
	public static Func<string, string, bool>? EspiaoDeTech;

	public void SendTech(string cmd, string arg = "")
	{
		// ANTES do `Connected`, pelo mesmo motivo do canal de verbos: o que esta sob varredura e o
		// que a TELA tentou mandar.
		if (EspiaoDeTech is { } olho && !olho(cmd, arg)) return;
		if (!Connected) return;
		var w = Protocol.Begin(Protocol.C2S.Tech);
		w.Put(cmd);
		w.Put(arg);
		_peer?.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
	}

	/// <summary>"Quero comprar esta skill." Quem valida e o servidor -- daqui so sai o pedido.</summary>
	public void SendAprender(string path)
	{
		if (!Connected) return;
		var w = Protocol.Begin(Protocol.C2S.Aprender);
		w.Put(path);
		_peer!.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
	}

	/// <summary>
	/// Usa uma habilidade ativa, por id. Um canal so pra todas (ver GameServer.Raciais.cs):
	/// tecnica nova nao precisa de pacote novo.
	/// (2026-12-07, o pedido 312) O corpo vai pelo `FioDaHabilidade`: ate 256 letras, cortado aqui -- o pedido de uma janela de escolha
	/// com o texto do jogador colado no fim (`Telepathy:#7:<mensagem>`). O servidor lia 48, e acima disso chegava VAZIO.
	/// </summary>
	public void SendHabilidade(string id)
	{
		if (!Connected) return;
		var w = Protocol.Begin(Protocol.C2S.Habilidade);
		FioDaHabilidade.Escrever(w, id);
		_peer!.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
	}

	/// <summary>Um planeta no mapa do universo, do jeito que o cliente precisa desenha-lo.</summary>
	public readonly record struct PlanetaInfo(string Nome, Vector2 Pos, float Raio, ulong Seed, bool Premade);

	/// <summary>
	/// ONDE ESTA A NAVE EM QUE EU ESTOU, na coordenada da galaxia -- o "Observar" da ponte.
	///
	/// Nulo quase sempre: ela so existe entre pedir Observar e sair do interior. Enquanto existe, a
	/// carta estelar mostra a NAVE no lugar de mim (ver `MapaEstelar.MinhaPosicaoNaGalaxia`) -- que e
	/// o que responde "onde eu estou" pra quem esta numa sala sem janela.
	/// </summary>
	public readonly record struct NaveNoMapa(Vector2 Pos, string Zona, float CascoPct);
	public NaveNoMapa? NaveVista { get; private set; }

	/// <summary>
	/// O TIPO DA NAVE QUE ESTA EMBAIXO DE MIM ("" = nenhuma) -- ver <see cref="Protocol.S2C.Veiculo"/>.
	///
	/// E o que faz a tecla E alcancar o proprio veiculo: a nave pilotada NAO esta na lista de
	/// construcoes da zona (ela deixou de estar no chao), entao sem este campo o piloto nao teria
	/// alvo nenhum pra apertar -- nem pra descer. Ver `MenuDeInteracao.Abrir`.
	///
	/// QUEM O ESCREVE E SO O SERVIDOR, nos dois sentidos: ele manda o tipo ao embarcar e manda vazio
	/// ao desembarcar. O cliente nao deduz nada daqui -- deduzir "sai da nave quando muda de zona"
	/// quebraria justamente o caso em que a nave leva voce pra outra zona (o lancamento).
	/// </summary>
	public string VeiculoMontado { get; private set; } = "";

	/// <summary>O nome da nave montada, pra o menu escrever. Vazio quando nao ha nenhuma.</summary>
	public string NomeDoVeiculo { get; private set; } = "";

	/// <summary>
	/// O CADAVER QUE ESTA AO ALCANCE DA MINHA MAO (0 = nenhum) -- ver <see cref="Protocol.S2C.Cadaver"/>.
	///
	/// Ele e o irmao exato do <see cref="VeiculoMontado"/> e existe pelo mesmo buraco: a tecla E procura
	/// alvo na lista de CONSTRUCOES da zona, e um cadaver nao e uma construcao -- ele e um corpo, e
	/// corpo viaja pelo snapshot, que nao diz qual deles esta morto.
	///
	/// QUEM O ESCREVE E SO O SERVIDOR, nos dois sentidos: ele manda o id ao aproximar e manda ZERO ao
	/// afastar. O cliente nao deduz nada daqui -- deduzir pela distancia exigiria que ele soubesse quais
	/// corpos sao cadaveres, que e justamente o que ele nao sabe.
	/// </summary>
	public int CadaverPerto { get; private set; }

	/// <summary>O nome do cadaver ao alcance ("corpo de Fulano"), pra o menu escrever no titulo.</summary>
	public string NomeDoCadaver { get; private set; } = "";

	/// <summary>Os planetas da minha vizinhanca no espaco. Chega quando a CHUNK muda.</summary>
	public List<PlanetaInfo> Planetas { get; private set; } = [];
	public ulong SeedDoUniverso { get; private set; }
	public event Action? VizinhancaMudou;

	/// <summary>
	/// Um cargo do mundo: chave, quem ocupa ("" = vago), o que falta PRA MIM, o que o cargo E
	/// (<paramref name="Desc"/>) e o que ele DA (<paramref name="Da"/>).
	///
	/// OS DOIS ULTIMOS SAO NOVOS, e a ausencia deles era um sistema inteiro invisivel: o painel
	/// listava trinta cargos e **nao dizia o que nenhum deles entrega**. Ver `OQueOCargoEntrega`, no
	/// servidor -- a lista sai da tabela que a dadiva executa, com o que ainda e botao mudo marcado.
	/// </summary>
	/// <param name="Dono">Os donos, separados por virgula -- o cargo de varias vagas (o Kaioshin) tem ate cinco (2026-10-16).</param>
	/// <param name="Vagas">Quantas almas carregam o cargo ao mesmo tempo (1 pra quase todos).</param>
	/// <param name="Livres">Quantas vagas estao livres agora: e o que decide o "Reivindicar".</param>
	public readonly record struct CargoInfo(string Chave, string Dono, string Falta, string Desc, string Da, int Vagas = 1, int Livres = 0)
	{
		/// <summary>Este nome e um dos donos? A lista vem separada por virgula.</summary>
		public bool TemDono(string nome) =>
			nome.Length > 0 && Dono.Split(", ").Contains(nome, StringComparer.Ordinal);
	}

	public List<CargoInfo> Cargos { get; private set; } = [];
	public event Action? CargosMudaram;

	/// <summary>
	/// UMA PESSOA QUE EU CONHECO, do jeito que a aba People precisa dela: o nome e a raca como eu a vi por
	/// ultimo e as DUAS medidas que sobraram (2026-10-10) -- o <c>Familiaridade</c>, que e o CONVIVIO
	/// que o jogo conta, e a <c>Relacao</c>, que e o que EU declarei que ela e pra mim
	/// (`Core.Social.Relacao`). A afinidade automatica, o odio e o "rival" sairam do fio com o sistema.
	///
	/// A CLASSE NAO VEM (ela nunca aparece: `GameServer.Sigilo.cs`, regra 2), e os DETALHES (idade, cargo,
	/// historia) chegam a parte, pessoa a pessoa -- ver `GameClient.Gente.cs`.
	/// </summary>
	public readonly record struct ConhecidoInfo(string Assinatura, string Nome, string Raca,
											   int Familiaridade, byte Relacao);

	public List<ConhecidoInfo> Conhecidos { get; private set; } = [];

	/// <summary>Só bancada: uma lista de conhecidos plantada, pelo mesmo evento que o fio dispara.</summary>
	public void ConhecidosDeTeste(List<ConhecidoInfo> lista)
	{
		Conhecidos = lista;
		ConhecidosMudaram?.Invoke();
	}

	public event Action? ConhecidosMudaram;

	/// <summary>
	/// (2026-12-20, o pedido 476) O Sense traz a razao mesmo com o aparelho ligado. O BP de terceiros so vai para o visor.
	/// </summary>
	public List<Protocol.PresencaState> Sentidos { get; private set; } = [];
	private uint _geracaoScouter;
	internal bool VisorScouter { get; private set; }
	internal IReadOnlyList<Protocol.LeituraScouter> LeiturasScouter { get; private set; } = [];

	private void EsquecerScouter()
	{
		VisorScouter = false;
		LeiturasScouter = [];
	}

	internal void AlternarScouter()
	{
		if (!Connected || !Atributos.Tem(Protocol.Poder.Scouter)) return;
		VisorScouter = !VisorScouter;
		LeiturasScouter = [];
		var w = Protocol.Begin(Protocol.C2S.VisorScouter);
		w.Put(VisorScouter);
		w.Put(++_geracaoScouter);
		_peer!.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
	}

	/// <summary>Nivel de alcance atual do Sense.</summary>
	public int NivelDoSense { get; private set; }

	/// <summary>(2026-10-21) O NIVEL DO MEU INSTANT TRANSMISSION. 0 = nao tenho a skill; a aba nao desenha o botao.</summary>
	public int NivelDaTransmissao { get; private set; }

	/// <summary>(2026-10-23) A MAESTRIA DO MEU INSTANT TRANSMISSION e o que ela rende -- o cartao da aba Sense. Ver `Net/FioDaTransmissao.cs`.</summary>
	public TransmissaoState Transmissao { get; private set; }

	public event Action? SentidosMudaram;

	/// <summary>Chave vazia = so me manda a lista; com chave = reivindico aquele cargo.</summary>
	public void SendCargo(string chave = "")
	{
		if (!Connected) return;
		var w = Protocol.Begin(Protocol.C2S.Cargo);
		w.Put(chave);
		_peer!.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
	}

	/// <summary>
	/// Uma conta do servidor, como o painel de admin a desenha. Sem senha: o servidor nunca manda
	/// sal nem hash (ver <see cref="Protocol.S2C.Contas"/>).
	/// </summary>
	/// <param name="ClasseRara">(2026-10-16) O proximo personagem da conta nasce com a classe mais rara (o verb `admin_classe_rara`).</param>
	public readonly record struct ContaInfo(string Conta, bool Admin, bool Banida, bool Online, string Personagens, bool ClasseRara = false);

	public List<ContaInfo> Contas { get; private set; } = [];
	public event Action? ContasMudaram;

	/// <summary>
	/// (2026-11-24, o pedido 246) Um ARQUIVO DE CONTA do servidor que existe e nao abre como conta, como o painel de admin o desenha: o
	/// nome do arquivo sem o `.json` (o nome da conta esta dentro dele, e nao da pra ler) e se o dono esta no mundo.
	/// </summary>
	public readonly record struct ContaIlegivelInfo(string Arquivo, bool Online);

	/// <summary>Os arquivos de conta que nao abrem, como o ultimo `S2C.Contas` os trouxe. Vazia com o servidor de antes, que nao os manda.</summary>
	public List<ContaIlegivelInfo> ContasIlegiveis { get; private set; } = [];

	/// <summary>
	/// Só bancada (`--diagadmin`): as duas listas do painel de contas plantadas, pelo mesmo evento que o fio dispara -- pra desenhar o
	/// servidor que so tem arquivo de conta que nao abre sem estragar a conta de ninguem.
	/// </summary>
	public void ContasDeTeste(List<ContaInfo> contas, List<ContaIlegivelInfo> ilegiveis)
	{
		Contas = contas;
		ContasIlegiveis = ilegiveis;
		ContasMudaram?.Invoke();
	}

	/// <summary>
	/// (v0.3.0) O MODO DAS RACAS DO SERVIDOR, como o ultimo `S2C.ModoDeRacas` disse. Nulo = ainda nao perguntado -- so admin o
	/// recebe, pro cartao da aba Admin. Ver `GameServer.ModoDeRacas.cs`.
	/// </summary>
	public Jandirus.Core.Races.ModoDeRacas? ModoDeRacas { get; private set; }
	public event Action? ModoDeRacasMudou;

	/// <summary>(2026-11-01, o pedido 213) Os custos do Outro Mundo chegaram do servidor (`S2C.CustosDoAlem`): o cartao da aba Admin redesenha.</summary>
	public event Action? CustosDoAlemMudou;

	/// <summary>Um jogador online, como o painel de escolha de alvo o lista (ver <see cref="Protocol.S2C.Online"/>).</summary>
	public readonly record struct OnlineInfo(int Id, string Nome, string Onde);

	public List<OnlineInfo> Online { get; private set; } = [];
	public event Action? OnlineMudou;

	/// <summary>Só bancada: uma lista de online plantada, pelo mesmo evento que o fio dispara.</summary>
	public void OnlineDeTeste(List<OnlineInfo> lista) { Online = lista; OnlineMudou?.Invoke(); }

	/// <summary>
	/// A PREVIA DA LIMPEZA TOTAL: o inventario do que vai sumir + o codigo que a confirma.
	///
	/// ============================ ELA VIVE AQUI E NAO NO MENU ============================
	/// O codigo tem PRAZO (um minuto), e o menu se remonta varias vezes por segundo. Guardado num
	/// campo da tela, ele morreria na primeira remontagem -- o painel pediria a previa de novo
	/// sozinho, em laco, e o servidor sortearia um codigo novo a cada volta.
	///
	/// Codigo VAZIO quer dizer "nao ha previa" (nunca pedida, consumida, ou vencida) e e o que
	/// fecha o painel de perigo. Ver `Protocol.S2C.Limpeza`.
	/// ==================================================================================
	/// </summary>
	public readonly record struct PreviaDeLimpeza(string Codigo, int Segundos, List<string> Linhas);

	public PreviaDeLimpeza Limpeza { get; private set; } = new("", 0, []);
	public event Action? LimpezaMudou;

	/// <summary>
	/// FECHA O PAINEL DE PERIGO DESTE CLIENTE. So local: o codigo do servidor continua valendo ate
	/// vencer sozinho (um minuto), e nao ha verb de "cancelar" -- um caminho a mais pra manter com o
	/// unico efeito de encurtar um prazo que ja e curto. Quem desistiu so nao quer mais ver a tela.
	/// </summary>
	public void EsquecerLimpeza()
	{
		Limpeza = new PreviaDeLimpeza("", 0, []);
		LimpezaMudou?.Invoke();
	}

	/// <summary>
	/// Alguem mudou de forma: quem, de que forma, pra qual, QUANTA cena isso merece e se ele DOMINOU
	/// a forma que esta assumindo.
	///
	/// O quarto parametro era um `bool primeira` e virou <see cref="Jandirus.Core.Forms.DegrauDeCena"/>:
	/// sao TRES estados agora (estreia / encurtada / instantanea), e quem decide e o servidor -- ele e
	/// quem tem a maestria no instante da troca. Ver `Cinematicas.Degrau`.
	///
	/// O QUINTO E OUTRA FAIXA DA MESMA BARRA (100% em vez de 50%) e viaja pelo mesmo motivo: a
	/// maestria dos OUTROS nunca chega aqui -- `AtributosState.Maestrias` e a ficha de quem esta na
	/// frente da tela. Sem ele, o cabelo de Grade 4 dos outros jogadores seria indeduzivel.
	/// </summary>
	public event Action<int, int, int, Jandirus.Core.Forms.DegrauDeCena, bool>? FormaMudou;

	/// <summary>(2026-10-19) As marcas do Frost Demon Mutante do ultimo `S2C.Forma` de cada corpo -- ver <see cref="FrostInstavel"/>.</summary>
	private readonly Dictionary<int, byte> _marcasDoFrost = [];

	/// <summary>
	/// (2026-10-19) A FORMA EM QUE ESTE CORPO ACABOU DE ENTRAR NAO SE SEGURA -- o Mutante subindo pro descontrole: a cena e a vermelha
	/// (`Cinematicas.NoDegrau`). Vem do ultimo `S2C.Forma` dele, lido antes do <see cref="FormaMudou"/>.
	/// </summary>
	public bool FrostInstavel(int quem) =>
		_marcasDoFrost.TryGetValue(quem, out byte m) && (m & Protocol.MarcaInstavel) != 0;

	/// <summary>(2026-10-19) O KI DESTE CORPO ESTA DESCONTROLADO -- a aura vermelha colada (`fd_menacing_red`). Idem.</summary>
	public bool FrostDescontrolado(int quem) =>
		_marcasDoFrost.TryGetValue(quem, out byte m) && (m & Protocol.MarcaDescontrolado) != 0;

	/// <summary>
	/// (2026-10-19) O DESCONTROLE DESTE CORPO MUDOU AGORA (e nao "ja estava assim quando eu cheguei") -- e o que toca o `chargeaura`.
	/// Ver `Protocol.MarcaViradaDoDescontrole`.
	/// </summary>
	public bool FrostDescontroleVirou(int quem) =>
		_marcasDoFrost.TryGetValue(quem, out byte m) && (m & Protocol.MarcaViradaDoDescontrole) != 0;

	/// <summary>
	/// ALGUEM VIROU (OU DEIXOU DE SER) OOZARU: quem, qual macaco, se foi a PRIMEIRA vez, e QUANTA
	/// cena isso merece.
	///
	/// Irmao do <see cref="FormaMudou"/> e NAO um caso dele -- ver `Protocol.S2C.Oozaru`: quem
	/// entrasse pelo canal de forma cairia no fallback por ordem do `Cinematicas.Para`, que nunca
	/// devolve null, e o macaco gigante assistiria a cinematica de Super Saiyajin.
	///
	/// O tipo e o do Core (`FormaOozaru`) e nao um `byte` cru: quem escuta desenha de acordo com
	/// regular ou dourado, e um byte solto obrigaria cada ouvinte a lembrar o que 1 e 2 querem
	/// dizer. A traducao acontece uma vez, na leitura do pacote.
	///
	/// O QUARTO PARAMETRO NAO E REDUNDANTE COM O TERCEIRO: a cena do macaco toca toda vez (ela E a
	/// transformacao, nao a comemoracao da estreia), entao `primeira` nunca serviu pra decidir cena --
	/// ele so carimba o `** Nome **` no chat. Quem decide cena e o degrau, e ele so vale `Nenhuma`
	/// quando o pacote e ESTADO e nao acontecimento: eu cheguei numa zona onde a fera ja existia.
	/// </summary>
	public event Action<int, Jandirus.Core.Forms.FormaOozaru, bool, Jandirus.Core.Forms.DegrauDeCena>? OozaruMudou;

	/// <summary>
	/// A FURIA DE ALGUEM IRROMPEU -- o `AngerCinematic()` do DM (`Murder.dm:136`).
	///
	/// UM `int` E SO: quem. Nao ha grau, prazo nem duracao porque nao ha o que o cliente faca com
	/// eles -- ver `Protocol.S2C.Furia`. Quem decide SE isto sai (grau extremo, erupcao e nao
	/// prolongamento, a raiva nao vai virar transformacao, e a recarga de 60 s) e o servidor, e o
	/// pacote chegar ja e a decisao.
	///
	/// ============================ NAO E O <see cref="FormaMudou"/> COM OUTRO NOME ============================
	/// A cena da furia nao muda forma nenhuma -- ela roda por cima do corpo do jeito que ele esta, e o
	/// personagem termina exatamente como comecou. Empurra-la pelo canal de forma exigiria mandar uma
	/// forma falsa e o cliente teria que aprender a nao vesti-la, que e a familia de defeito que ja
	/// tirou o Oozaru daquele canal.
	/// ==================================================================================================
	/// </summary>
	public event Action<int>? FuriaIrrompeu;

	// (2026-12-16, o pedido 403) Inicio ou cancelamento. Nao veste uma forma temporaria nem anuncia a escolha antes da hora.
	public event Action<int, bool>? CenaDoDemonMudou;

	/// <summary>
	/// UMA CENA DO BIO-ANDROIDE COMECOU EM ALGUEM -- quem, e qual (ver
	/// <see cref="Jandirus.Core.Forms.Cinematicas.CenaBio"/>).
	///
	/// IRMAO DO <see cref="FuriaIrrompeu"/> e pelo mesmo argumento: sao ACONTECIMENTOS de zona, sem
	/// estado a sincronizar, e por isso nao viajam pelo canal de forma nem pelo de efeito. Duas das
	/// tres nao mudam forma nenhuma -- elas sobem um `bio_stage`, que ja chegou como troca de
	/// APARENCIA um instante antes.
	/// </summary>
	public event Action<int, Jandirus.Core.Forms.Cinematicas.CenaBio>? CenaDoBioComecou;

	/// <summary>(v0.3.0) A chegada de um chefe de saga -- ver `Protocol.S2C.ChegadaDoChefe` e `CenaDaChegada`.</summary>
	public readonly record struct ChegadaDeChefe(int Id, string Nome, string Planeta, string Frase, string Raca, string Genero, Jandirus.Core.Appearance.Appearance Visual);

	/// <summary>(v0.3.0) UM CHEFE DE SAGA CHEGOU -- pra todo jogador do mundo. Ver `Protocol.S2C.ChegadaDoChefe`.</summary>
	public event Action<ChegadaDeChefe>? ChefeChegou;

	/// <summary>(v0.3.0) A CENA DE UM DEGRAU DE CHEFE COMECOU -- irmao do <see cref="CenaDoBioComecou"/>. Ver `Protocol.S2C.CenaDoChefe`.</summary>
	public event Action<int, Jandirus.Core.Forms.Cinematicas.CenaDeChefe>? CenaDoChefeComecou;

	/// <summary>(2026-10-16) UM DEGRAU DA SAGA DO CORRUPTED MAJIN COMECOU -- irmao do <see cref="CenaDoChefeComecou"/>. Ver `Protocol.S2C.CenaDoMajin`.</summary>
	public event Action<int, Jandirus.Core.Forms.Cinematicas.CenaMajin>? CenaDoMajinComecou;

	/// <summary>
	/// (2026-10-16) A SANIDADE DO MEU CORRUPTED MAJIN MUDOU: de 0 a 100 (`LoucuraNaTela.SemBarra` = este corpo nao tem a barra), e
	/// se a cabeca ja se foi. So o dono do corpo recebe. Ver `Protocol.S2C.Loucura` e o `LoucuraNaTela`.
	/// </summary>
	public event Action<byte, bool>? LoucuraMudou;

	/// <summary>
	/// A CINEMATICA DA FUSAO COMECOU -- e ela e a UNICA deste jogo com **dois** corpos: quem convidou
	/// (onde a fusao vai nascer) e quem aceitou.
	///
	/// Irmao do <see cref="CenaDoBioComecou"/> e pelo mesmo argumento escrito la: e ACONTECIMENTO de
	/// zona, sem estado a sincronizar. Ver `Protocol.S2C.CenaDeFusao` sobre por que ele nao cabe no
	/// canal de forma.
	/// </summary>
	public event Action<int, int>? CenaDeFusaoComecou;

	/// <summary>
	/// EM QUE MACACO **EU** ESTOU. Espelho local do ultimo <see cref="Protocol.S2C.Oozaru"/> que veio
	/// com o meu id -- o servidor continua sendo a autoridade, isto aqui e leitura pra a tela.
	///
	/// ============================ POR QUE UM CAMPO, E NAO UMA DERIVACAO ============================
	/// A regra do projeto e derivar antes de criar campo, e eu procurei de onde derivar: o
	/// `AtributosState` carrega `FormaAtual` e as maestrias, mas NAO o Oozaru -- e nao carrega de
	/// proposito, porque o Oozaru e estado PARALELO a escada (ver o cabecalho de `Core.Forms.Oozaru`)
	/// e a ficha lenta chega de tres em tres segundos, tarde demais pra um botao que some no instante
	/// em que a fera nasce. O `S2C.Oozaru` e a unica fonte, e ela e um EVENTO: quem chega depois nao
	/// pode perguntar. Guardar o ultimo valor e o minimo pra o botao da lua e o "Voltar ao normal"
	/// existirem sem cada um manter a sua propria copia (que foi como duas verdades nasceram antes).
	/// ============================================================================================
	/// </summary>
	public Jandirus.Core.Forms.FormaOozaru MeuOozaru { get; private set; }

	/// <summary>
	/// QUE HORAS SAO NO UNIVERSO, em segundos. Quem manda e o servidor (`S2C.Ceu`), e entre um
	/// pacote e outro isto anda sozinho no `_Process` do <see cref="Iluminacao"/> -- nao pra
	/// inventar a hora, mas pra a luz nao andar aos saltos a cada correcao de quinze segundos.
	///
	/// Vale ZERO ate o primeiro pacote chegar, e quem le trata isso: desenhar o mundo na hora
	/// errada por um quadro e pior do que esperar um.
	/// </summary>
	public double TempoDoMundo { get; private set; }
	public bool TempoChegou { get; private set; }

	/// <summary>
	/// (2026-10-17) O DIA DA TERRA EM QUE ESTE MUNDO NASCEU -- a origem do calendario, que chega junto com a hora (`S2C.Ceu`). A data de
	/// hoje e a conta do Core (`Calendario`) com o dia da Terra de agora: ver `MenuJogo.HojeNoCalendario`.
	/// </summary>
	public long OrigemDoCalendario { get; private set; }
	public event Action<double>? HoraDoMundo;

	/// <summary>
	/// O CLIMA FORCADO da minha zona -- o unico pedaco do ceu que vem do servidor.
	///
	/// O clima NATURAL nao chega por pacote nenhum: ele e funcao pura da ficha do planeta mais o
	/// <see cref="TempoDoMundo"/>, que ja esta sincronizado. Ver `S2C.Clima`.
	/// </summary>
	public Jandirus.Core.World.ClimaForcado ClimaForcado { get; private set; }
	public event Action? ClimaMudou;

	/// <summary>
	/// CAIU UM RAIO em (x, y) do mundo, com esta semente de desenho.
	///
	/// Vem do servidor, e nao do sorteio de cada cliente, pra que a mesma descarga aconteca no
	/// mesmo lugar e com a mesma forma pra todo mundo da zona. Ver `S2C.Raio`.
	/// </summary>
	public event Action<Vec2, float>? RaioCaiu;

	/// <summary>
	/// Sobe (ou desce) a escada de transformacao. O cliente NAO escolhe a forma -- pede a
	/// direcao e o servidor decide qual degrau cabe, como a tecla C do original.
	/// </summary>
	public void SendTransformar(bool subir)
	{
		if (!Connected) return;
		var w = Protocol.Begin(Protocol.C2S.Transformar);
		w.Put(subir);
		_peer!.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
	}

	/// <summary>
	/// Segurei ou soltei o C: reunir energia.
	///
	/// SO NA BORDA -- o cliente manda quando o estado MUDA, nunca por quadro. Carregar dura
	/// segundos e um pacote a 60 Hz durante um power-up de dez segundos seriam 600 pacotes pra
	/// dizer duas coisas. Quem conta o tempo e o tick do servidor, que ja roda de qualquer jeito.
	///
	/// CONFIAVEL E ORDENADO porque perder o "soltei" deixaria o personagem carregando pra sempre
	/// -- um estado que so o proximo aperto de tecla desfaria.
	/// </summary>
	/// <summary>
	/// "Quero piscar pra este ponto." So um PEDIDO: o servidor confere skill, Ki, alcance,
	/// recarga e parede -- se o cliente decidisse, a tecnica seria teleporte livre.
	/// </summary>
	public void SendZanzoken(Vec2 destino)
	{
		if (!Connected) return;
		var w = Protocol.Begin(Protocol.C2S.Zanzoken);
		w.PutVec(destino);
		_peer!.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
	}

	/// <summary>
	/// UM CORPO SALTOU: o id, DE ONDE ele saiu, e se ele deixa MIRAGEM.
	///
	/// O terceiro campo separa as duas camadas do mesmo gesto: o BORRAO do deslocamento (que todo
	/// corpo que salta ganha) e a miragem da Afterimage (que so quem tem a skill deixa). Ver
	/// `Protocol.S2C.Zanzo` e `World.AoPiscar`.
	/// </summary>
	///
	/// (v0.3.0) O QUARTO CAMPO: a miragem e a LONGA, a da Zanzoken Afterimage (`Zanzoken.DuracaoDaTecnica`) -- no mesmo byte do
	/// `vulto` (0 nenhum, 1 miragem, 2 a longa).
	public event Action<int, Vec2, bool, bool>? Piscou;

	// =====================================================================
	// OS ATAQUES DE KI
	// =====================================================================
	/// <summary>
	/// ONDE ESTAO OS TIROS AGORA -- a lista inteira, a cada snapshot. Nao e delta: sao poucos e a
	/// posicao deles e o unico dado que muda, entao a lista cheia e mais barata que sincronizar
	/// diferencas (e nao tem como dessincronizar em silencio).
	/// </summary>
	public event Action<IReadOnlyList<ProjetilState>>? TirosNoAr;

	/// <summary>
	/// UM TIRO NASCEU. Vem no canal confiavel porque e o instante em que ha efeito pra tocar -- e
	/// porque e a unica hora em que o DONO (de quem sai a cor) e a ARTE sao ditos. Ver
	/// <see cref="NascimentoDeProjetil"/>.
	/// </summary>
	public event Action<NascimentoDeProjetil>? TiroNasceu;

	/// <summary>UM TIRO ACABOU: id, o motivo (`Core.Combat.FimDeProjetil`) e onde.</summary>
	public event Action<int, byte, Vec2>? TiroMorreu;

	/// <summary>
	/// UM RAIO FOI CORTADO: o feixe de ca (id, a cabeca NOVA) e o de la (id, ou zero, e a cauda com que
	/// nasceu). Ver `Protocol.ProjetilSub.Cortou`.
	/// </summary>
	public event Action<int, Vec2, int, Vec2>? TiroCortado;

	// =====================================================================
	// O ZANZO CLASH
	// =====================================================================
	/// <summary>
	/// ESTOU NUM EMBATE? Enquanto for `true` o corpo nao anda: quem manda nele e o servidor.
	///
	/// A METADE DO CLIENTE E OBRIGATORIA. O servidor ja recusa o passo e devolve correcao, mas se
	/// so ele soubesse, o corpo tremeria -- trinta pedidos de passo por segundo, trinta correcoes
	/// de volta. E o mesmo par de travas da tecla C (ver <see cref="LocalPlayer"/>).
	///
	/// NAO E BIT DE FICHA de proposito: o byte de estado do <see cref="SheetState"/> esta CHEIO
	/// (os dois ultimos bits sao a direcao da queda). O `Comecou`/`Acabou` chega por canal
	/// confiavel e ordenado, que da a mesma garantia.
	///
	/// ============================ UM PRAZO, E NAO UM BIT ============================
	/// Ele era `{ get; private set; }` -- ligado no `Comecou`, desligado no `Acabou`. Virou um PRAZO
	/// porque agora ele **cala os atalhos do jogador** (ver `Foco.AtalhosMudos`), e um bit que alguem
	/// tem que lembrar de apagar e exatamente como este projeto ja perdeu tres vezes esta semana (a
	/// aureola presa no cadaver, o relogio da morte que nao rearmava, o pedido de musica eterno).
	/// Aqui o preco seria o pior de todos: um `Acabou` que nao chegasse -- morte, nocaute, troca de
	/// zona, logout do outro, um pacote perdido numa desconexao -- deixaria o teclado MUDO pra sempre.
	///
	/// O `Comecou` ja diz quanto o embate dura (e no de ki, o teto de 15 s), entao o fim tem hora
	/// marcada: o silencio morre sozinho mesmo que ninguem o mate. O `Acabou` continua chegando e
	/// continua mandando -- ele so deixou de ser a UNICA forma de sair daqui.
	/// ===============================================================================
	/// </summary>
	public bool EmClash => _clashAte > 0 && Time.GetTicksMsec() < _clashAte;

	/// <summary>Ate quando o embate pode durar, no relogio local. 0 = nao ha embate.</summary>
	private ulong _clashAte;

	/// <summary>
	/// (2026-10-18) O SILENCIO DO QUICK TIME EVENT, que vai uma FOLGA ALEM do fim. O dono: *"QTE contra seu clone na sua mente ao meditar
	/// profundamente, caso o botao q o jogo pede seja M vc acaba saindo da meditaçao, dnv vou pedir pra q quando tenha QTE o jogo apenas veja o
	/// input pro QTE e nada mais, pra n abrir menus e n fazer isso q ta acontecendo"*.
	///
	/// O QUE VAZAVA: o silencio dos atalhos (`Foco.AtalhosMudos`) era o proprio <see cref="EmClash"/>, e ele cai no `Acabou`. A ultima letra do
	/// embate e apertada no fim dele -- o tempo de reacao de quem le a letra, mais a ida e a volta do pacote --, e chegava ao jogo DEPOIS do
	/// `Acabou`: o M tirava da mente (`SaidaDaMente`), o I abria a mochila, o P o menu. Todo leitor de atalho ja perguntava pelo portao; o
	/// portao e que abria cedo demais.
	///
	/// SAO DOIS PRAZOS DE PROPOSITO: este cala os ATALHOS ate <see cref="FolgaDepoisDoQte"/> depois do fim; o `EmClash` -- a trava do corpo, que
	/// zera o vetor do andar -- continua caindo no `Acabou`, porque andar logo depois do embate e o que o jogador quer. No `Comecou` os dois
	/// nascem iguais, e sem `Acabou` (o embate que o servidor esqueceu) os dois morrem juntos no prazo.
	/// </summary>
	public bool QteMudo => _qteMudoAte > 0 && Time.GetTicksMsec() < _qteMudoAte;

	/// <summary>Ate quando os atalhos ficam mudos pelo embate, no relogio local. Ver <see cref="QteMudo"/>.</summary>
	private ulong _qteMudoAte;

	/// <summary>(2026-10-18) A folga do silencio depois do fim do embate, em ms: o tempo de quem ainda responde a ultima letra.</summary>
	public const ulong FolgaDepoisDoQte = 1_200;

	/// <summary>
	/// (2026-10-18) DEFEITO INJETADO (`--diagmudez`, familia F9): o silencio volta a cair junto com o `Acabou` -- o jogo de antes. Lido pela
	/// propria linha do `Acabou`. Falso em jogo, sempre.
	/// </summary>
	internal static bool SemFolgaDoQteDeTeste;

	/// <summary>
	/// O EIXO DO RAIO QUE EU SEGURO COM AS MAOS (unitario) -- so existe pro lado das maos de uma disputa de guarda, e
	/// so enquanto ela esta de pe (`Protocol.ClashSub.SaidaDeLado`). E a licenca de SAIR DE LADO (dono, 2026-10-12):
	/// com ele o `LocalPlayer` da o passo atravessado ao raio, pela mesma pergunta com que o servidor fecha a disputa
	/// (`KiContraCorpo.PassoAtravessado`).
	///
	/// DERIVADO DO <see cref="EmClash"/>, pelo motivo dele: se o `Acabou` nao chegar, a licenca morre com o prazo.
	/// </summary>
	public Vec2? EixoDoRaioNasMaos => EmClash ? _eixoDoRaioNasMaos : null;

	/// <summary>O que o servidor disse por ultimo. Apagado em todo `Comecou` e em todo `Acabou`.</summary>
	private Vec2? _eixoDoRaioNasMaos;

	/// <summary>
	/// A FOLGA DO PRAZO. O `ms` do `Comecou` e o relogio do SERVIDOR; daqui ate la ha a ida do
	/// pacote, o tique de 30 Hz que fecha o embate e a volta do `Acabou`. Dois segundos cobrem isso
	/// com sobra sem deixar o silencio arrastar depois da cena.
	/// </summary>
	private const ulong FolgaDoEmbate = 2_000;

	/// <summary>
	/// Comecou: QUE embate (ver <see cref="Protocol.TipoDeEmbate"/>), eu, o outro, quantos ms dura,
	/// e QUANTO VALE cada acerto de cada um.
	///
	/// A vantagem de poder viaja porque o jogador precisa dela pra ler a propria situacao: num
	/// encontro desigual o mais fraco pode acertar todas as letras e ainda perder, e descobrir isso
	/// so no fim seria o quick time event mentindo sobre o que estava sendo disputado.
	///
	/// O TIPO viaja pelo mesmo motivo, e e a unica coisa que separa o ZanzoClash da colisao de ki
	/// nesta ponta: a mecanica e identica (letra, prazo, cabo de guerra) e o que muda e o que a tela
	/// escreve. Ver o cabecalho de `Protocol.TipoDeEmbate`.
	/// </summary>
	public event Action<Protocol.TipoDeEmbate, int, int, int, float, float>? ClashComecou;

	/// <summary>Aperte ESTA letra, dentro deste prazo (ms).</summary>
	public event Action<char, int>? ClashTeclaPedida;

	/// <summary>O placar, do meu ponto de vista: meus pontos, os dele.</summary>
	public event Action<float, float>? ClashPlacar;

	/// <summary>
	/// O poder de alguem mudou no meio da disputa de ki: quanto vale agora cada empurrao meu, e cada
	/// um dele. Ver <see cref="Protocol.ClashSub.Poder"/>.
	/// </summary>
	public event Action<float, float>? ClashPoder;

	/// <summary>Os dois se cruzaram AQUI. E o unico sinal visivel do embate.</summary>
	/// <summary>O estouro de um embate: onde (no chao) e a que ALTURA ele e desenhado.</summary>
	public event Action<Vec2, float>? ClashBaque;

	/// <summary>Acabou: quem venceu, quem perdeu. Os DOIS zerados = empate (so a colisao de ki).</summary>
	public event Action<int, int>? ClashAcabou;

	/// <summary>
	/// <summary>
	/// A LETRA QUE EU APERTEI ERA A CERTA (true) OU NAO (false).
	///
	/// Vem do servidor porque so ele julga -- e ele julga tambem o PRAZO, que daqui nao se ve.
	/// Ver <see cref="Protocol.ClashSub.Julgou"/>.
	/// </summary>
	public event Action<bool>? ClashJulgou;

	/// <summary>
	/// UM VISLUMBRE: apareci (true) ou sumi de novo (false), e PRA ONDE eu estou virado.
	///
	/// So o corpo LOCAL precisa disto -- os outros aparecem sozinhos, pelo bit `Oculto` do snapshot.
	///
	/// A DIRECAO VEM JUNTO porque o corpo local desenha o olhar que o TECLADO manda, e num embate
	/// quem manda e o servidor: sem ela, eu socava pro lado que estava segurando e o adversario
	/// socava pro lado certo. Ver `GameServer.MandarVislumbre`.
	/// </summary>
	public event Action<bool, Facing>? ClashVislumbre;

	/// <summary>
	/// A tecla CRUA que o jogador apertou. Quem julga se ela e a pedida e o SERVIDOR -- daqui sai
	/// so o que foi digitado, senao um cliente mexido acertaria todas.
	/// </summary>
	public void SendClashTecla(char c)
	{
		if (!Connected) return;
		var w = Protocol.Begin(Protocol.C2S.ClashTecla);
		w.Put((byte)c);
		_peer!.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
	}

	public void SendCarregar(bool ligado)
	{
		if (!Connected) return;
		var w = Protocol.Begin(Protocol.C2S.Carregar);
		w.Put(ligado);
		_peer!.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
	}

	/// <summary>Em quem estou mirando (0 = ninguem). Marcado com duplo clique.</summary>
	public int AlvoId { get; private set; }
	public event Action<int>? AlvoMudou;

	// ============================ (2026-10-24) AS MINHAS COPIAS DO SPLIT FORM ============================
	/// <summary>
	/// As copias do Split Form que estao de pe e sao MINHAS (`S2C.MinhasCopias`, a lista inteira a cada mudanca). E o que o clique no
	/// mundo pergunta pra abrir o menu de ordens de uma copia (`World.CliqueNaCopia`): o snapshot diz onde os corpos estao, e nao de quem
	/// sao -- e o nome nao serve (`[nome] Copy` e de qualquer um que se chame igual).
	/// </summary>
	public IReadOnlySet<int> MinhasCopias => _minhasCopias;

	private readonly HashSet<int> _minhasCopias = [];

	/// <summary>`S2C.MinhasCopias`: `int n` + n x `int id` -- substitui a lista de antes.</summary>
	private void LerMinhasCopias(NetDataReader reader)
	{
		_minhasCopias.Clear();
		int n = reader.GetInt();
		for (int i = 0; i < n && i < 256; i++) _minhasCopias.Add(reader.GetInt());
	}

	/// <summary>
	/// Marca (ou solta, com 0) o alvo. O servidor confere se aquele id existe e esta na mesma
	/// zona -- daqui so sai a intencao.
	/// </summary>
	public void SendAlvo(int id)
	{
		if (!Connected || id == AlvoId) return;
		AlvoId = id;
		var w = Protocol.Begin(Protocol.C2S.Alvo);
		w.Put(id);
		_peer!.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
		AlvoMudou?.Invoke(id);
	}

	public byte ZonaMirada { get; private set; }
	public bool Letal { get; private set; }
	public event Action<byte>? MiraMudou;
	public event Action<bool>? LetalidadeMudou;

	/// <summary>
	/// ENTREGA UM PACOTE MONTADO PELA BANCADA AO MESMO TRATADOR DOS PACOTES DE VERDADE. O que se quer
	/// provar com ele e o trecho ENTRE o tratador e a tela (o `?.Invoke` do evento e quem esta
	/// assinado nele) -- chamar o assinante na mao provaria que o assinante funciona, e o defeito das
	/// assinaturas orfas nunca esteve nele. So o fio e sintetico.
	/// </summary>
	internal void EntregarDeTeste(NetDataWriter pacote) => Handle(new NetDataReader(pacote.CopyData()));

	// =====================================================================
	// OS ASSINANTES ORFAOS
	// =====================================================================
	/// <summary>
	/// OS DELEGATES DOS MEUS EVENTOS CUJO ALVO E UM NODE JA LIBERADO -- um por linha, "evento <- Tipo.Metodo".
	///
	/// O `GameClient` e autoload e sobrevive ao logout; as telas e o mundo morrem no `Boot.VoltarAoLogin`.
	/// Toda assinatura que uma tela deixou de cancelar no `_ExitTree` vira um alvo morto aqui, e o sintoma
	/// e o mesmo desde 2026-08-05 (ver a nota de assinaturas vazadas): o proximo pacote acorda o node
	/// liberado, estoura `ObjectDisposedException`, e o delegate multicast PARA ali -- os assinantes VIVOS
	/// depois dele nunca sao chamados. Foi assim que o dono perdeu a trilha do arremesso (2026-09-04): o
	/// World novo estava assinado DEPOIS do morto no `DecalqueCaiu`.
	///
	/// POR REFLEXAO sobre os campos de evento, e nao por uma lista escrita a mao: sao dezenas de eventos e
	/// uma lista seria mais uma coisa a envelhecer. A bancada `--diagdecalque` chama isto depois de voltar
	/// ao lobby e exige ZERO -- e a prova de que todo `_ExitTree` cancelou tudo o que assinou.
	/// </summary>
	public List<string> OuvintesOrfaos()
	{
		var orfaos = new List<string>();
		foreach ((System.Reflection.FieldInfo campo, Delegate d) in CamposDeEvento())
			foreach (Delegate x in d.GetInvocationList())
				if (x.Target is GodotObject alvo && !GodotObject.IsInstanceValid(alvo))
					orfaos.Add($"{campo.Name} <- {x.Method.DeclaringType?.Name}.{x.Method.Name}");
		return orfaos;
	}

	/// <summary>Quantos assinantes VIVOS o evento <paramref name="evento"/> tem. Pra bancada contar "um, e o certo".</summary>
	public int OuvintesVivos(string evento)
	{
		foreach ((System.Reflection.FieldInfo campo, Delegate d) in CamposDeEvento())
			if (campo.Name == evento)
				return d.GetInvocationList().Count(x => x.Target is not GodotObject alvo || GodotObject.IsInstanceValid(alvo));
		return 0;
	}

	/// <summary>
	/// TIRA os assinantes orfaos de todos os eventos, avisando um por um. E a rede de seguranca, nao o
	/// conserto: o conserto e o `-=` no `_ExitTree` de quem assinou (metodo nomeado, nunca lambda). Roda
	/// quando um tratador estoura `ObjectDisposedException` -- o instante em que o orfao se denuncia --
	/// pra que os assinantes vivos voltem a ser chamados no pacote seguinte em vez de ficarem mudos ate
	/// o fim do processo. O aviso diz quem esqueceu o `-=`, que e o que se conserta.
	/// </summary>
	private void PodarOuvintesOrfaos()
	{
		foreach ((System.Reflection.FieldInfo campo, Delegate d) in CamposDeEvento())
		{
			Delegate? podado = d;
			foreach (Delegate x in d.GetInvocationList())
				if (x.Target is GodotObject alvo && !GodotObject.IsInstanceValid(alvo))
				{
					podado = Delegate.Remove(podado, x);
					GD.PushWarning($"[client] assinante ORFAO podado de {campo.Name}: {x.Method.DeclaringType?.Name}.{x.Method.Name} -- falta um `-=` no _ExitTree dele");
				}
			if (!ReferenceEquals(podado, d)) campo.SetValue(this, podado);
		}
	}

	/// <summary>Os campos de evento (`event Action...`) desta classe com pelo menos um assinante.</summary>
	private IEnumerable<(System.Reflection.FieldInfo, Delegate)> CamposDeEvento()
	{
		foreach (System.Reflection.FieldInfo campo in typeof(GameClient).GetFields(
					 System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public))
			if (typeof(MulticastDelegate).IsAssignableFrom(campo.FieldType) && campo.GetValue(this) is Delegate d)
				yield return (campo, d);
	}

	private void Handle(NetDataReader reader)
	{
		var id = (Protocol.S2C)reader.GetByte();
		switch (id)
		{
			case Protocol.S2C.JoinAccepted:
			{
				EsquecerScouter();
				LocalId = reader.GetInt();
				PorBusca452(null);
				// (2026-10-18) QUEM ENTRA, ENTRA NO PROPRIO CORPO: a posse e de sessao, e um servidor que caiu no meio dela nao mandou o fim.
				PossuidoPor = 0;
				Zone = reader.GetZone();
				Vec2 spawn = reader.GetVec();
				string nome = reader.GetString();
				LocalSpawn = spawn;
				LocalName = nome;
				// NINGUEM CONTINUA MACACO DESLOGADO -- `ServerPlayer.Oozaru` e estado VIVO e nasce
				// `Nao` a cada entrada (`GameServer.cs:77`). Sem zerar aqui, trocar de personagem
				// dentro da mesma sessao herdaria a fera do anterior e o botao da lua ficaria escondido
				// pra um corpo que nunca se transformou.
				MeuOozaru = Jandirus.Core.Forms.FormaOozaru.Nao;
				// NINGUEM CONTINUA COM GENTE DENTRO DESLOGADO, pelo mesmo motivo: o servidor desfaz a absorcao
				// do Majin antes do save, e o outro personagem da conta herdaria os botoes de expelir deste.
				AbsorvidosDoMajin = [];
				// NINGUEM CONTINUA COM O DISCO DO RADAR ACESO DESLOGADO: sem o aparelho o servidor nao manda nada,
				// nem "desligado", e o personagem seguinte herdaria o disco (e os sinais) deste.
				EsquecerORadar();
				// NINGUEM CONTINUA SABENDO A HISTORIA DOS CONHECIDOS DO OUTRO PERSONAGEM: o que o servidor contou era a
				// memoria de quem saiu, e cada personagem tem a propria ficha de cada pessoa. Ver `GameClient.Gente.cs`.
				EsquecerDetalhes();
				EsquecerMestreEAlunos();   // ...nem com o discipulado dele (o mestre, os alunos). Ver `GameClient.Alunos.cs`.
				_minhasCopias.Clear();     // ...nem com as copias do Split Form dele: elas morrem com o dono, e o id pode ser de outro agora
				// (2026-10-31, o pedido 208) ...NEM AO LEME DA NAVE DELE: o servidor so manda o veiculo, a barra do tanque e o olho de fora
				// quando eles mudam, e quem sai do jogo pilotando nao desembarca pelo fio -- o personagem seguinte herdava a nave: o menu de
				// dentro dela na tecla E, a barra, a pose sentada e a "nave pousada" que nao deixa o corpo andar. O dono: *"vc sair do jogo
				// pilotando uma pod ou nave e entrando em outro slot, o jogo acha q vc ta em uma pod mesmo n estando no outro slot"*.
				EsquecerANave();
				TerminarRobos420();
				Ofertas412 = null;
				Aparencia412 = null;
				EsquecerAsQuests();   // (2026-12-14, o pedido 377) Outro personagem pode entrar no mesmo cliente.
				Sheet = SheetState.Read(reader);
				// O GOLPE DO PERSONAGEM QUE ENTROU E O DELE: o corpo nasce nao-letal no servidor, e o palpite do personagem anterior
				// (o mesmo cliente, outro slot) nao segue. Ver `SeguirOLetalDaFicha`.
				SeguirOLetalDaFicha();
				Visual = reader.GetAppearance();   // o servidor devolve a versao SANEADA
				// A seed do universo vem JUNTO: a carta estelar precisa dela em terra firme, e nao
				// so depois de decolar. Ver `MapaEstelar`.
				SeedDoUniverso = reader.GetULong();
				// SEM CLASSE E SEM BP. Isto e o console DO JOGADOR (o .log dele), nao o do servidor:
				// imprimir a classe aqui e contar no arquivo o que a regra esconde na tela.
				GD.Print($"[client] entrei como id {LocalId} em {Zone.Name} @ ({spawn.X:0}, {spawn.Y:0})");
				Joined?.Invoke(LocalId, Zone, spawn, nome);
				SheetUpdated?.Invoke(Sheet);
				break;
			}
			case Protocol.S2C.JoinRejected:
			{
				string motivo = reader.GetString(120);
				GD.Print($"[client] RECUSADO: {motivo}");
				Rejected?.Invoke(motivo);
				break;
			}
			// A VERSAO DO SERVIDOR: o primeiro pacote de toda conexao aceita. Ver `GameClient.Versao.cs`.
			case Protocol.S2C.Versao: AoChegarAVersaoDoServidor(reader); break;

			case Protocol.S2C.SlotList:
			{
				int n = reader.GetByte();
				var slots = new List<SlotInfo>(n);
				for (int i = 0; i < n; i++) slots.Add(SlotInfo.Read(reader));
				BebeACaminho = reader.GetOfertaDeBebe();
				GD.Print($"[client] conta aceita | {slots.Count(x => x.Ocupado)} de {n} slots ocupados"
						   + (BebeACaminho is { } bebe
							  ? bebe.DeOvo ? $" | um ovo a caminho: de {bebe.Mae}" : $" | um bebe a caminho: filho de {bebe.Pai} e {bebe.Mae}"
							  : ""));
				SlotsRecebidos?.Invoke(slots);
				break;
			}

			case Protocol.S2C.CoresLab467:
			{
				int lab = reader.GetInt();
				bool salvo = reader.GetBool();
				string tons = reader.GetString(Protocol.MaxArgDeVerbo);
				if (salvo) TelaDeCoresBio448.Instancia?.ConfirmarLaboratorio467(lab, tons);
				else if (Obras.Any(o => o.Id == lab && o.Lab == 2 && o.Aparafusada))
					TelaDeCoresBio448.Instancia?.AbrirLaboratorio467(lab, Protocol.LerPaletaBio448(tons) ?? new());
				break;
			}

			case Protocol.S2C.MeuNome:
				// (2026-10-31) O NOME NOVO DESTE PERSONAGEM (o bio-androide recem-nascido) -- ver `Protocol.S2C.MeuNome`. O aviso redesenha o
				// painel do canto na hora: a ficha so chega quando muda, e um corpo parado podia ficar com o nome velho.
				LocalName = reader.GetString(Protocol.MaxNomeNoFio);
				MeuNomeMudou?.Invoke();
				break;

			case Protocol.S2C.PeerLook:
			{
				int quem = reader.GetInt();
				// O NOME COM O TETO DO NOME NO FIO, e nao o 24 da criacao: o derivado ("corpo de X", "Bio-Androide de X") passa
				// dele e chegava VAZIO -- ver `Protocol.MaxNomeNoFio`.
				string nome = reader.GetString(NomeComTetoVelhoDeTeste ? 24 : Protocol.MaxNomeNoFio);
				string raca = reader.GetString(24);
				string genero = reader.GetString(8);
				// A ORDEM DE LEITURA E A DE ESCRITA, e o tipo da fusao e o ULTIMO -- ver
				// `GameServer.TrocarAparencias`. Ler antes da aparencia embaralharia o pacote inteiro.
				Jandirus.Core.Appearance.Appearance ap = reader.GetAppearance();
				// ZERO NAO E UM TIPO, e virar nulo AQUI e o que impede o resto do cliente de carregar um
				// `TipoDeFusao` invalido: os valores sao os `FType` do DM (1, 2, 3) e nao ha o 0.
				byte tipoFus = reader.GetByte();
				ap.Tamanho = (Tamanho)(tipoFus >> Protocol.BitDoTamanhoNoLook & 3);   // (2026-12-23, o pedido 482) o tamanho escolhido na criacao
				tipoFus &= 3;
				// AS MARCAS DO CORPO, o ultimo byte (2026-10-13): o bit 0 e o potencial desperto na pele. Vai na
				// PROPRIA ficha visual -- ver `Appearance.PotencialNaPele` pro porque de ela nao viajar no `GetAppearance`.
				// O BIT 1 E O SCOUTER NO ROSTO, e depois do byte vem a folha dos pesos que o corpo veste (vazia = nenhum)
				// -- ver `Items.EquipamentoNoCorpo`.
				byte marcas = reader.GetByte();
				ap.PotencialNaPele = (marcas & 1) != 0;
				ap.ScouterNoRosto = (marcas & 2) != 0;
				// (v0.2.1) os bits 2 e 3: as luvas e as botas de dreno vestidas.
				ap.LuvasDeDreno = (marcas & 4) != 0;
				ap.BotasDeDreno = (marcas & 8) != 0;
				ap.NoBarco = (marcas & 16) != 0;   // o bit 4: o barco embaixo de quem veleja
				ap.CapaceteDoRelogio = (marcas & 32) != 0;   // o bit 5: o capacete do "Henshin!"
				ap.Gigante = (marcas & 64) != 0;   // (2026-10-15) o bit 6: a Forma Gigante -- o corpo dobra
				ap.SemSangue = (marcas & 128) != 0;   // (v0.3.0) o bit 7: o corpo que nao sangra (o Majin, o bio com sangue Majin)
				ap.PesosNoCorpo = reader.GetString(120);
				// (2026-10-18) O SEGUNDO BYTE DE MARCAS, depois da folha dos pesos: o bit 0 e o BEBE -- o recem-nascido anda na folha do
				// bebe, sem nada por cima (`Appearance.Bebe`).
				byte marcas2 = reader.GetByte();
				ap.Bebe = (marcas2 & 1) != 0;
				ap.Freeza480 = (marcas2 & 64) != 0;
				ap.Jovem480 = !ap.Bebe && (marcas2 & 32) != 0;   // (2026-12-22, o pedido 481) antes da idade de adulto da raca
				ap.CabeloDoTuffle = (marcas2 & 2) != 0;   // o bit 1: o corpo que o Neo Tuffle veste, de cabelo branco-acinzentado
				ap.CorpoDoTuffle = (marcas2 & 4) != 0;   // (2026-10-20) o bit 2: o Neo Tuffle no proprio corpo, na folha do Baby e careca
				ap.Corpulento = (marcas2 & 8) != 0;   // (2026-11-05, o pedido 230i) o bit 3: o corpo 20% maior do molde (o Recoome)
				ap.CabeloDeVelho = (marcas2 & 16) != 0;   // (2026-12-02, o pedido 281) o bit 4: passou do auge da raca, cabelo branco
				PeerLooked?.Invoke(quem, nome, raca, genero, ap,
					tipoFus == 0 ? null : (Jandirus.Core.Social.TipoDeFusao)tipoFus);
				break;
			}

			case Protocol.S2C.Stats:
			{
				double antes = Sheet.BP;
				Sheet = SheetState.Read(reader);
				// so registra saltos de 10%: o pacote chega varias vezes por segundo e um log
				// por pacote afogaria o console
				if (antes > 0 && Sheet.BP >= antes * 1.1)
				{
					GD.Print($"[client] BP {antes:0} -> {Sheet.BP:0}");
					// O SALTO SE SENTE, NAO SE LE. O numero cru aqui furava o sigilo inteiro por um
					// caminho que ninguem olhava -- o chat. O DM ja da o molde: o que o corpo percebe e
					// a PROPORCAO do salto, nunca o valor.
					Chat.Sistema(antes > 0 && Sheet.BP / antes >= 1.5
						? "algo se rompe por dentro: seu poder deu um salto que voce nao esperava."
						: "voce se sente mais forte do que ontem.");
				}
				SeguirOLetalDaFicha();   // o golpe que o servidor aplica, e nao o que a tecla pediu por ultimo
				SheetUpdated?.Invoke(Sheet);
				break;
			}

			case Protocol.S2C.Snapshot:
			{
				// O CABECALHO: a hora do servidor. Alimenta o relogio alinhado (o maximo em janela de
				// servidor - local, ver `RelogioDoServidor`) ANTES de qualquer corpo ser lido, e fica
				// no campo pra o `World` carimbar as amostras deste mesmo pacote.
				ServidorMsDoSnapshot = RemotePlayer.Relogio.AoChegarSnapshot(reader.GetUInt());

				int n = reader.GetUShort();
				_scratch.Clear();
				for (int i = 0; i < n; i++) _scratch.Add(EntityState.Read(reader));

				// O SEGUNDO BLOCO -- os ataques de ki no ar. Ele SEMPRE vem, mesmo vazio (ver
				// `GameServer.EscreverProjeteis`): um bloco opcional sem marcador desalinharia o
				// resto do pacote em silencio.
				int t = reader.GetUShort();
				_scratchTiros.Clear();
				for (int i = 0; i < t; i++) _scratchTiros.Add(ProjetilState.Read(reader));

				SnapshotReceived?.Invoke(_scratch);
				TirosNoAr?.Invoke(_scratchTiros);
				break;
			}
			case Protocol.S2C.Hit:
				Golpe?.Invoke(Protocol.HitEvent.Read(reader));
				break;

			case Protocol.S2C.Gesto:
			{
				int quem = reader.GetInt();
				GestoDoCorpo?.Invoke(quem, reader.GetByte());
				break;
			}

			case Protocol.S2C.Olhar:
				OlharCravado?.Invoke((Jandirus.Core.World.Facing)reader.GetByte());
				break;

			case Protocol.S2C.Chat:
			{
				var canal = (Protocol.Fala)reader.GetByte();
				// O AUTOR E UM NOME DE CORPO, e le com o mesmo teto do `PeerLook` -- ver `Protocol.MaxNomeNoFio`.
				string autor = reader.GetString(NomeComTetoVelhoDeTeste ? 32 : Protocol.MaxNomeNoFio);
				string texto = reader.GetString(Protocol.MaxFala);
				// O CORPO DE ONDE A FALA SAIU -- ver `GameServer.Mandar`, parametro `boca`.
				int boca = reader.GetInt();
				// (2026-10-22) A MARCA, o ultimo campo: a frase e do SERVIDOR (o grito, o emote, a fala do NPC) e o autor e
				// NPC do mundo? E o que decide o que se traduz pra quem joga em ingles -- o digitado por gente passa cru.
				// Traduzido AQUI, antes dos dois eventos: o chat e o balao mostram a mesma frase. Ver `Idioma.DoServidor`.
				// O SERVIDOR DE ANTES NAO MANDA A MARCA, e a digital do protocolo nao enxerga campo escrito a mao dentro do
				// pacote (`Core/Versao.cs`): sem este cuidado o cliente novo estouraria na primeira fala de um servidor velho.
				// Sem marca, o recado se traduz e a fala fica como veio.
				byte marca = reader.AvailableBytes > 0 ? reader.GetByte() : (byte)0;
				// (2026-12-16, o pedido 403) Som so na abertura, antes da traducao. Relogar com a habilidade nao o repete.
				if (canal == Protocol.Fala.Sistema && autor.Length == 0 && texto == Jandirus.Core.Races.EvolucaoDemonio.AvisoDeLiberacao)
					AudioDirector.Instance?.Efeito(Trilha.PowerUp);
				texto = Idioma.DoServidor(canal, texto, (marca & Protocol.MarcaDeFalaAutomatica) != 0);
				autor = Idioma.AutorDoServidor(autor, (marca & Protocol.MarcaDeAutorNpc) != 0);
				Falou?.Invoke(canal, autor, texto);
				FalouPelaBoca?.Invoke(canal, autor, texto, boca);
				break;
			}

			// UM QUADRO DE VOZ. Ele so chega porque o servidor JA decidiu que eu posso ouvir -- nao ha
			// nada a filtrar aqui, e nao pode haver: um filtro no cliente seria a admissao de que o
			// pacote chega em quem nao devia. Ver `GameServer.Voz.cs`.
			case Protocol.S2C.Voz:
			{
				int quem = reader.GetInt();
				ushort seq = reader.GetUShort();
				byte dist = reader.GetByte();
				bool parede = reader.GetByte() != 0;
				byte tam = reader.GetByte();
				// TAMANHO MENTIROSO E DESCARTE, antes de ler: o `GetBytes` estouraria e a excecao
				// viraria uma linha de log por quadro -- 50 por segundo por falante.
				if (tam == 0 || tam > Jandirus.Core.Social.VozLocal.MaxBytesDeQuadro
					|| reader.AvailableBytes < tam) break;
				reader.GetBytes(_vozEntrando, tam);
				GuardarACopiaQueVeio(tam, FioDoRadio.LerACopia(reader, _vozEntrando, tam));
				// (o `finally`: se um tratador estourar, a copia nao pode ficar valendo pro pacote seguinte)
				try { VozRecebida?.Invoke(quem, seq, dist, parede, _vozEntrando, tam); }
				finally { _tamDaCopia = 0; }
				break;
			}

			// O RADIO DO SCOUTER: a voz que chega pela frequencia, e a frequencia do meu aparelho. Ver `GameClient.Radio.cs`.
			case Protocol.S2C.VozDeRadio: LerVozDeRadio(reader); break;
			case Protocol.S2C.Radio: LerRadio(reader); break;

			// UM EFEITO CAIU (ou saiu de cima) DE MIM. Um canal so pra todas as tecnicas: id do
			// efeito + por quantos ms (0 = acabou, negativo = enquanto durar). Ver
			// `GameServer.Tecnicas.cs`; a alternativa era um pacote por tecnica, e sao 47.
			case Protocol.S2C.Zanzo:
			{
				int quem = reader.GetInt();
				Vec2 de = reader.GetVec();
				// A ORDEM DE LEITURA E A DE ESCRITA: id, origem, e SO ENTAO o bool. Ler o bool
				// dentro do `Invoke` junto com o `GetVec` deixaria a ordem dos argumentos decidir
				// a ordem dos bytes -- que e o tipo de dependencia que so aparece quando alguem
				// reordena os parametros do evento.
				// (v0.3.0) o byte e o ESTILO: 0 sem miragem, 1 a miragem, 2 a miragem longa da tecnica -- ver `GameServer.AnunciarZanzo`.
				byte estilo = reader.GetByte();
				// (2026-12-16, o pedido 406) Com aparencia atrasada, a mesma piscada ainda deixa o vulto normal.
				if (estilo == 3)
				{
					Vec2 destinoDosCubos = reader.GetVec();
					if (World.Instancia?.SaltoEmCubos(quem, de, destinoDosCubos) == true) break;
				}
				Piscou?.Invoke(quem, de, estilo != 0, estilo == 2);
				break;
			}

			// UM ATAQUE DE KI NASCEU OU MORREU. So os dois instantes -- a posicao vem no snapshot.
			case Protocol.S2C.Projetil:
			{
				var sub = (Protocol.ProjetilSub)reader.GetByte();
				int tiro = reader.GetInt();
				if (sub == Protocol.ProjetilSub.Nasceu)
				{
					int dono = reader.GetInt();
					byte tipo = reader.GetByte();
					ushort arte = reader.GetUShort();
					float escala = Protocol.DeEscalaDeProjetil(reader.GetByte());
					// A ORDEM E A DO `AnunciarProjetil`: escala, altura, posicao.
					float altura = Jandirus.Core.World.Voo.DeByte(reader.GetByte());
					var onde = reader.GetVec();
					// AS FLAGS VEM NO FIM: bit 0 = nasceu invisivel (a lamina de ar do Kiai); bit 1 (v0.3.1) = nasceu NA MAO (a
					// Genkidama se formando -- ver `NascimentoDeProjetil.NaMao`).
					byte flagsDoTiro = reader.GetByte();
					bool invisivel = (flagsDoTiro & 1) != 0;
					bool naMao = (flagsDoTiro & 2) != 0;
					// (2026-10-19) bit 2 = o raio do Shattering the Limit, pintado de vermelho -- ver `NascimentoDeProjetil.DoLimite`.
					bool doLimite = (flagsDoTiro & 4) != 0;
					// ...E DEPOIS DELAS, O SOM (`Core.Combat.SomDeKi`): com que arquivo o tiro sai.
					byte som = reader.GetByte();
					TiroNasceu?.Invoke(new NascimentoDeProjetil(
						tiro, dono, tipo, arte, escala, altura, onde, invisivel, som, naMao, doLimite));
				}
				else if (sub == Protocol.ProjetilSub.Cortou)
				{
					Vec2 cabeca = reader.GetVec();
					int deLa = reader.GetInt();
					TiroCortado?.Invoke(tiro, cabeca, deLa, reader.GetVec());
				}
				else
				{
					byte fim = reader.GetByte();
					TiroMorreu?.Invoke(tiro, fim, reader.GetVec());
				}
				break;
			}

			// OS EMBATES (ZanzoClash e colisao de ki), os momentos num opcode so. Ver `Protocol.ClashSub`.
			case Protocol.S2C.Clash:
			{
				switch ((Protocol.ClashSub)reader.GetByte())
				{
					case Protocol.ClashSub.Comecou:
					{
						var tipo = (Protocol.TipoDeEmbate)reader.GetByte();
						int a = reader.GetInt(), b = reader.GetInt(), ms = reader.GetInt();
						float meu = reader.GetFloat(), dele = reader.GetFloat();
						// SO CHEGA A QUEM ESTA NO EMBATE: e um pacote pessoal, e o `a` sou eu.
						// O PRAZO NASCE AQUI. Ver `EmClash` -- e ele que garante que o silencio dos
						// atalhos acaba mesmo que o `Acabou` nunca chegue.
						_clashAte = Time.GetTicksMsec() + (ulong)Math.Max(ms, 0) + FolgaDoEmbate;
						// ...E O SILENCIO DOS ATALHOS NASCE COM ELE, no mesmo prazo -- ver `QteMudo`.
						_qteMudoAte = _clashAte;
						// EMBATE NOVO, LICENCA NENHUMA: o eixo da saida de lado, se houver, chega no pacote seguinte.
						_eixoDoRaioNasMaos = null;
						ClashComecou?.Invoke(tipo, a, b, ms, meu, dele);
						break;
					}
					// SEGURO UM RAIO COM AS MAOS, E POSSO SAIR DE LADO. Ver `EixoDoRaioNasMaos`.
					case Protocol.ClashSub.SaidaDeLado:
						_eixoDoRaioNasMaos = reader.GetVec();
						break;
					case Protocol.ClashSub.Tecla:
					{
						char c = (char)reader.GetByte();
						ClashTeclaPedida?.Invoke(c, reader.GetInt());
						break;
					}
					case Protocol.ClashSub.Placar:
						ClashPlacar?.Invoke(reader.GetFloat(), reader.GetFloat());
						break;
					case Protocol.ClashSub.Poder:
						ClashPoder?.Invoke(reader.GetFloat(), reader.GetFloat());
						break;
					case Protocol.ClashSub.Baque:
						ClashBaque?.Invoke(reader.GetVec(), Voo.DeByte(reader.GetByte()));
						break;
					case Protocol.ClashSub.Vislumbre:
					{
						bool aparece = reader.GetBool();
						ClashVislumbre?.Invoke(aparece, (Facing)reader.GetByte());
						break;
					}

					case Protocol.ClashSub.Julgou:
						ClashJulgou?.Invoke(reader.GetBool());
						break;

					case Protocol.ClashSub.Acabou:
					{
						int venc = reader.GetInt(), perd = reader.GetInt();
						// O EMBATE ACABOU ANTES DA HORA: o prazo cai agora. E o pacote e PESSOAL
						// (`Terminar` e `Anunciar` mandam so aos dois), senao o fim do embate alheio na
						// mesma zona destravaria o teclado de quem ainda esta preso no seu.
						_clashAte = 0;
						// (2026-10-18) ...E O SILENCIO DOS ATALHOS GANHA A FOLGA: a letra atrasada do fim nao vaza pro jogo -- ver `QteMudo`.
						_qteMudoAte = SemFolgaDoQteDeTeste ? 0 : Time.GetTicksMsec() + FolgaDepoisDoQte;
						_eixoDoRaioNasMaos = null;
						ClashAcabou?.Invoke(venc, perd);
						break;
					}
				}
				break;
			}

			case Protocol.S2C.Foco: LerFoco(reader); break;
			case Protocol.S2C.TreinoFocado: LerTreinoFocado(reader); break;
			case Protocol.S2C.Respiracao: LerRespiracao(reader); break;

			case Protocol.S2C.Efeito:
			{
				// (2026-12-17, o pedido 421) A succao leva a fase e dois ids de ate 11 caracteres. E um pulso, sem estado permanente.
				string efeito = reader.GetString(48);
				long ms = reader.GetLong();
				if (!efeito.StartsWith("yakon421:", StringComparison.Ordinal))
				{
					if (ms == 0) EfeitosAtivos.Remove(efeito); else EfeitosAtivos.Add(efeito);
				}
				EfeitoCaiu?.Invoke(efeito, ms);
				break;
			}

			// AS CONSTRUCOES da minha zona. Chega no login, ao trocar de zona e quando alguem
			// ergue ou derruba alguma -- nunca por tick: predio nao se move.
			// OS ESTILOS: qual esta ativo, quais eu aprendi e a maestria de cada um. So quando muda.
			case Protocol.S2C.Estilos:
			{
				EstiloAtual = reader.GetString(32);
				int n = reader.GetByte();
				var l = new List<EstiloInfo>(n);
				for (int i = 0; i < n; i++)
					l.Add(new EstiloInfo(reader.GetString(32), reader.GetString(32),
						reader.GetDouble(), reader.GetDouble()));
				Estilos = l;
				EstilosMudaram?.Invoke();
				break;
			}

			// (2026-10-27, o pedido 124c) A LISTA DE QUEM ENFRENTAR NA MENTE -- ver `S2C.MenteOponentes`.
			case Protocol.S2C.MenteOponentes:
			{
				bool abrir = reader.GetBool();
				int n = reader.GetUShort();
				var l = new List<OponenteDaMente>(n);
				for (int i = 0; i < n; i++)
				{
					byte tipo = reader.GetByte();
					string pedido = reader.GetString(96), nome = reader.GetString(96), raca = reader.GetString(32), genero = reader.GetString(16);
					byte fotoETamanho = reader.GetByte();
					int temFoto = fotoETamanho & 3;
					Jandirus.Core.Appearance.Appearance? foto = temFoto > 0 ? reader.GetAppearance() : null;
					if (foto != null)
						(foto.Jovem480, foto.Freeza480, foto.Tamanho, foto.CabeloDeVelho) =
							(temFoto == 2, temFoto == 3, (Tamanho)(fotoETamanho >> Protocol.BitDoTamanhoNoLook & 3), (fotoETamanho & 16) != 0);
					l.Add(new OponenteDaMente(tipo, pedido, nome, raca, genero, foto));
				}
				if (abrir) OponentesDaMente = l;
				OponentesDaMenteMudaram?.Invoke(abrir);
				break;
			}

			// OS CHEFES QUE EU JA VI. Lista inteira, como os estilos -- ver `S2C.MenteChefes`.
			case Protocol.S2C.MenteChefes:
			{
				int n = reader.GetByte();
				var l = new List<ChefeVisto>(n);
				for (int i = 0; i < n; i++)
					l.Add(new ChefeVisto(reader.GetString(64), reader.GetString(64)));
				ChefesVistos = l;
				ChefesVistosMudaram?.Invoke();
				break;
			}

			// QUEM ESTA DENTRO DE MIM. Lista inteira, como os chefes vistos -- ver `S2C.AbsorvidosDoMajin`.
			case Protocol.S2C.AbsorvidosDoMajin:
			{
				int n = reader.GetByte();
				var l = new List<AbsorvidoDoMajin>(n);
				for (int i = 0; i < n; i++)
					l.Add(new AbsorvidoDoMajin(reader.GetInt(), reader.GetString(64), reader.GetBool()));
				AbsorvidosDoMajin = l;
				AbsorvidosDoMajinMudaram?.Invoke();
				break;
			}

			// (2026-10-27) AS LINGUAS DO MEU CORPO -- a do say e a maestria de cada uma (o pedido 118). Ver `S2C.Linguas`.
			case Protocol.S2C.Linguas:
			{
				LinguaDaFala = reader.GetString(64);
				int n = reader.GetByte();
				var l = new List<(string, float, bool)>(n);
				for (int i = 0; i < n; i++) l.Add((reader.GetString(64), reader.GetFloat(), reader.GetBool()));
				LinguasConhecidas = l;
				LinguasMudaram?.Invoke();
				break;
			}

			case Protocol.S2C.Customizadas:
			{
				int n = reader.GetByte();
				var l = new List<Jandirus.Core.Skills.TecnicaCustomizada>(n);
				for (int i = 0; i < n; i++) l.Add(Jandirus.Net.CustomWire.Ler(reader));
				Customizadas = l;
				// A MESA VEM NO MESMO PACOTE, e o `bool` na frente e o que separa "nao ha rascunho"
				// de "o rascunho e o primeiro da lista". Ver `S2C.Customizadas`.
				Mesa = reader.GetBool() ? Jandirus.Net.CustomWire.Ler(reader) : null;
				// (2026-10-27) o dreno de Ki e a carga de agora, no fim -- um servidor velho nao os manda (o pedido 116)
				DrenoDeKiDaMesa = reader.AvailableBytes >= 4 ? reader.GetFloat() : 0;
				CargaDaMesa = reader.AvailableBytes >= 4 ? reader.GetFloat() : 0;
				CustomizadasMudaram?.Invoke();
				break;
			}

			// OS CAMPOS DE GRAVIDADE DA ZONA. Lista inteira, vazia quando nenhuma maquina esta ligada -- e e por
			// chegar a cada entrada em zona que os da zona anterior nao ficam na tela.
			case Protocol.S2C.CamposDeGravidade:
			{
				int n = reader.GetByte();
				var l = new List<CampoDeGravidadeVisto>(n);
				for (int i = 0; i < n; i++)
				{
					var maquina = new Vector2I(reader.GetShort(), reader.GetShort());
					int alcance = reader.GetByte();
					var tiles = new Vector2I[reader.GetUShort()];
					for (int k = 0; k < tiles.Length; k++)
						tiles[k] = maquina + new Vector2I(reader.GetSByte(), reader.GetSByte());
					l.Add(new CampoDeGravidadeVisto(maquina, alcance, tiles));
				}
				CamposDeGravidade = l;
				VersaoDosCampos++;
				break;
			}

			case Protocol.S2C.Construcoes:
			{
				int n = reader.GetUShort();
				var l = new List<ObraInfo>(n);
				for (int i = 0; i < n; i++)
					l.Add(new ObraInfo(reader.GetInt(), reader.GetString(48), reader.GetString(64),
						new Vector2(reader.GetFloat(), reader.GetFloat()),
						reader.GetBool(), reader.GetByte(), reader.GetString(Protocol.MaxNomeNoFio),
						reader.GetString(160), reader.GetString(48),
						new Vector2(reader.GetFloat(), reader.GetFloat()), reader.GetBool(), reader.GetByte(), reader.GetBool()));
				// (2026-10-25) o dono le ate o teto de nome do fio (o "Bio-Androide de ..." passa de 32 letras e chegava VAZIO), e o ultimo
				// campo e o "liberada" -- o botao "Liberar"/"Trancar" da aba Tech (`MenuJogo.LinhaDeObra`)
				Obras = l;
				ObrasMudaram?.Invoke();
				break;
			}

			case Protocol.S2C.Esferas:
			{
				int n = reader.GetUShort();
				var l = new List<EsferaInfo>(n);
				for (int i = 0; i < n; i++)
					l.Add(new EsferaInfo(reader.GetInt(), (Protocol.CoisaDeEsfera)reader.GetByte(),
						reader.GetByte(), new Vector2(reader.GetFloat(), reader.GetFloat()),
						reader.GetBool(), reader.GetString(16)));
				Esferas = l;
				EsferasMudaram?.Invoke();
				break;
			}

			// O QUE ESTA LARGADO NO CHAO DA ZONA -- a lista inteira, sempre. Quem desenha e o `World.DesenharOChao`,
			// e quem oferece pegar e o menu da tecla E. Ver `Protocol.S2C.Chao`.
			case Protocol.S2C.Chao:
			{
				int n = reader.GetUShort();
				var l = new List<LargadoInfo>(n);
				for (int i = 0; i < n; i++)
					l.Add(new LargadoInfo(reader.GetInt(), (Jandirus.Core.Items.TipoDeLargado)reader.GetByte(),
						// (2026-12-20, o pedido 470) Mesmo teto do `GetInventario`: o livro e a roupa guardada carregam os dados NO ID.
						reader.GetString(Protocol.MaxIdDaPilha470), reader.GetDouble(), new Vector2(reader.GetFloat(), reader.GetFloat()), reader.GetString(160)));
				Largados = l;
				ChaoMudou?.Invoke();
				break;
			}

			// O MENU DO DRAGAO: a janela de desejos. Quem le o pacote mora em `GameClient.Desejos.cs`.
			case Protocol.S2C.MenuDoDragao:
				LerOMenuDoDragao(reader);
				break;

			case Protocol.S2C.SuperEsferas:
			{
				int n = reader.GetByte();
				var l = new List<SuperInfo>(n);
				for (int i = 0; i < n; i++)
					l.Add(new SuperInfo(reader.GetByte(),
						new Vector2(reader.GetFloat(), reader.GetFloat()),
						reader.GetString(24), reader.GetBool()));
				Supers = l;
				MinhasSupers = reader.GetByte();
				SinalDourado = reader.GetString(120);
				// (2026-10-29, o pedido 173) O SUPER RADAR: as sete no mapa, no fim do pacote -- o servidor velho nao as manda
				var noMapa = new List<SuperNoMapa>();
				if (reader.AvailableBytes > 0)
				{
					int m = reader.GetByte();
					for (int i = 0; i < m; i++)
						noMapa.Add(new SuperNoMapa(reader.GetByte(), new Vector2(reader.GetFloat(), reader.GetFloat()), reader.GetBool()));
				}
				SupersNoMapa = noMapa;
				SupersMudaram?.Invoke();
				break;
			}

			case Protocol.S2C.Fatos:
				Fatos = (Jandirus.Core.Verbos.Fatos)reader.GetULong();
				FatosMudaram?.Invoke();
				break;

			// OS PEDIDOS QUE ESPERAM A MINHA RESPOSTA -- a lista inteira. Ver `Protocol.S2C.Pedidos`.
			case Protocol.S2C.Pedidos:
			{
				int n = reader.GetByte();
				var l = new List<PedidoInfo>(n);
				for (int i = 0; i < n; i++)
					l.Add(new PedidoInfo((Jandirus.Core.Verbos.Fatos)reader.GetULong(), reader.GetString(240), reader.GetUShort()));
				Pedidos = l;
				PedidosMudaram?.Invoke();
				break;
			}

			// O KI DIVINO: o meu retrato (medidor do despertar e maestria) e o despertar de alguem por perto.
			// Quem le os dois e `GameClient.GodKi.cs`.
			case Protocol.S2C.GodKi: LerGodKi(reader); break;
			case Protocol.S2C.GodKiDespertou: LerGodKiDespertou(reader); break;
			case Protocol.S2C.DandoPoder: LerDandoPoder(reader); break;   // (2026-10-19) um folego da corrente de poder do DU -- ver `GameClient.CorrenteDePoder.cs`
			case Protocol.S2C.PoderEmUso: LerPoderEmUso(reader); break;   // quanto do proprio poder o meu corpo usa, e se o esconde -- ver `GameClient.PoderEmUso.cs`

			// O BILLS E O WHIS: onde eles moram (so depois de revelado) e qual dos dois a minha tecla E alcanca.
			// Quem le os dois e `GameClient.Bills.cs`.
			case Protocol.S2C.CasaDeBills: LerCasaDeBills(reader); break;
			case Protocol.S2C.DivinoPerto: LerDivinoPerto(reader); break;

			// (2026-10-24) AS MINHAS COPIAS DO SPLIT FORM DE PE: o clique nelas abre o menu de ordens. Ver `MinhasCopias`.
			case Protocol.S2C.MinhasCopias: LerMinhasCopias(reader); break;

			// O DISCO DO DRAGON RADAR -- so chega pra quem tem o aparelho. Ver `GameClient.Radar.cs`.
			case Protocol.S2C.RadarDeEsferas: LerRadarDeEsferas(reader); break;
			// (2026-10-19) O CARTAO DOS SERVICOS DO OUTRO MUNDO -- ver `GameClient.ServicoDoAlem.cs`.
			case Protocol.S2C.ServicoDoAlem: LerServicoDoAlem(reader); break;
			case Protocol.S2C.Quests: LerQuests(reader); break;
			case Protocol.S2C.Mundo412: ReceberMundo412(Quadro412.Ler(reader)); break;
			case Protocol.S2C.Vestes412: Aparencia412 = Vestes412.Ler(reader); break;

			// O REFUGIO: o planeta natal acabou, e estas sao as saidas (dominio, vizinhanca e, desde a v0.3.0, a Terra). Ver `S2C.Refugio`.
			case Protocol.S2C.Refugio:
			{
				RefugioPrecisa = reader.GetBool();
				bool abrir = reader.GetBool();
				RefugioNatal = reader.GetString(32);

				int nd = reader.GetByte();
				var dominios = new List<RefugioDominio>(nd);
				for (int i = 0; i < nd; i++)
					dominios.Add(new RefugioDominio(reader.GetString(48), reader.GetString(32),
													reader.GetBool(), reader.GetFloat()));
				RefugioDominios = dominios;

				int nv = reader.GetByte();
				var vizinhos = new List<RefugioVizinho>(nv);
				for (int i = 0; i < nv; i++)
					vizinhos.Add(new RefugioVizinho(reader.GetString(32), reader.GetFloat(),
													reader.GetFloat(), reader.GetBool()));
				RefugioVizinhos = vizinhos;

				RefugioReserva = reader.GetBool();

				// (v0.3.0) A TERRA, no fim do pacote. Ver `S2C.Refugio`.
				RefugioTerra = reader.GetBool();
				RefugioTerraEscolhida = reader.GetBool();
				RefugioMinutosAteATerra = reader.GetFloat();

				RefugioMudou?.Invoke();
				if (abrir) RefugioPediuAbrir?.Invoke();
				break;
			}

			// AS PORTAS mudaram de estado -- ou, com `completo`, esta e a lista inteira da zona.
			// Nao vai por evento agregado como as obras: o `World` e o unico interessado e ele
			// precisa saber SE foi a lista completa (pra fechar tudo antes de aplicar).
			// UMA CELULA DO CENARIO CAIU. O corpo arremessado derrubou a parede.
			// Com `limpar`, e o contrario: um admin refez tudo (ver `MandarLimpezaDeCenario`).
			case Protocol.S2C.Cenario:
			{
				byte modo = reader.GetByte();
				if (modo == Protocol.CenarioLimpar)
				{
					// O EVENTO SAI COM A LISTA AINDA CHEIA, de proposito: quem ouve precisa saber
					// QUAIS celulas refechar na colisao antes de a lista sumir. E leva a ZONA, porque
					// esta mensagem vai pra todo mundo -- inclusive pra quem esta noutro planeta com
					// a cena suja guardada no cache.
					ulong zonaLimpa = reader.GetULong();
					CenarioRefeito?.Invoke(zonaLimpa);
					if (zonaLimpa == Zone.Hash) CenarioCaido.Clear();
					break;
				}
				if (modo == Protocol.CenarioRetrato)
				{
					// O RETRATO SUBSTITUI A LISTA: e o estrago inteiro da zona, de uma vez, com a
					// zona de que ele e. Quem aplica e o `World` -- sem poeira, e so quando o chao
					// DESSA zona estiver montado (ver `World.ReaplicarEstrago`).
					ulong zonaDoRetrato = reader.GetULong();
					int n = reader.GetInt();
					CenarioCaido.Clear();
					if (CenarioCaido.Capacity < n) CenarioCaido.Capacity = n;
					for (int i = 0; i < n; i++) CenarioCaido.Add((reader.GetUShort(), reader.GetUShort()));
					CenarioDaZona = zonaDoRetrato;
					ClareiraDoCell429 = zonaDoRetrato == Jandirus.Core.World.ArenaCell429.Terra.Hash && reader.AvailableBytes >= 4 ? reader.GetInt() : 0;
					RetratosDeCenarioDeTeste++;
					CenarioChegou?.Invoke();
					break;
				}
				// UMA CELULA CAIU AGORA: essa e queda ao vivo, com poeira.
				int dcx = reader.GetUShort(), dcy = reader.GetUShort();
				CenarioCaido.Add((dcx, dcy));
				CenarioCaiu?.Invoke(dcx, dcy);
				break;
			}

			// AS ARVORES QUE REBROTARAM (a que caiu vem no pacote de cima). Ver `GameClient.Lenha.cs`.
			case Protocol.S2C.Lenha: LerLenha(reader); break;

			case Protocol.S2C.Porta:
			{
				(bool completo, List<(int X, int Y, bool Aberta)> portas) = reader.GetPortas();
				// (2026-12-15, o pedido 393) A lista completa substitui a anterior. As mudancas seguintes chegam em ordem.
				if (completo) PortasAbertasNoMapa.Clear();
				foreach (var (x, y, aberta) in portas)
					if (aberta) PortasAbertasNoMapa.Add((x, y));
					else PortasAbertasNoMapa.Remove((x, y));
				PortasMudaram?.Invoke(completo, portas);
				break;
			}

			// O SALDO DE QUEM CONSTROI BASE: os dois bolsos e a moeda em uso (ver `GameClient.SaldoDeObra.cs`).
			case Protocol.S2C.SaldoDeObra: LerSaldoDeObra(reader); break;

			// OS BLOCOS ERGUIDOS, em quatro modos (ver `Protocol.BlocosRetrato`).
			case Protocol.S2C.Blocos:
			{
				byte modo = reader.GetByte();
				if (modo == Protocol.BlocosRetrato)
				{
					ulong zonaDosBlocos = reader.GetULong();
					int n = reader.GetInt();
					Blocos.Clear();
					for (int i = 0; i < n; i++)
					{
						int x = reader.GetUShort(), y = reader.GetUShort();
						Blocos[(x, y)] = new BlocoInfo(reader.GetUShort(), reader.GetByte());
					}
					BlocosDaZona = zonaDosBlocos;
					BlocosChegaram?.Invoke();
					break;
				}

				int bx = reader.GetUShort(), by = reader.GetUShort();
				if (modo == Protocol.BlocosTirado)
				{
					bool derrubado = reader.GetBool();
					Blocos.Remove((bx, by));
					BlocoSaiu?.Invoke(bx, by, derrubado);
					break;
				}

				Blocos[(bx, by)] = new BlocoInfo(reader.GetUShort(), reader.GetByte());
				BlocoMudou?.Invoke(bx, by, modo == Protocol.BlocosPorta);
				break;
			}

			// AS ROCHAS DE MINERIO, em tres modos (ver `Protocol.RochasRetrato` e `GameClient.Rochas.cs`).
			case Protocol.S2C.Rochas:
				LerRochas(reader);
				break;

			case Protocol.S2C.Tech:
			{
				TechNivel = reader.GetDouble();
				Zeni = reader.GetDouble();
				TechXp = reader.GetDouble();
				TechXpAlvo = reader.GetDouble();
				int n = reader.GetUShort();
				var l = new List<OfertaDeObra>(n);
				for (int i = 0; i < n; i++)
					l.Add(new OfertaDeObra(reader.GetString(48), reader.GetString(48),
						reader.GetDouble(), reader.GetDouble(), reader.GetByte(),
						reader.GetString(160), reader.GetString(48)));
				Catalogo = l;
				TechMudou?.Invoke();
				break;
			}

			// A CARTEIRA (zeni + recursos) E A MINERACAO: quem le os dois e `GameClient.Economia.cs`.
			case Protocol.S2C.Carteira: LerCarteira(reader); break;
			case Protocol.S2C.Mineracao: LerMineracao(reader); break;

			case Protocol.S2C.Ceu:
			{
				TempoDoMundo = reader.GetDouble();
				OrigemDoCalendario = reader.GetLong();
				TempoChegou = true;
				HoraDoMundo?.Invoke(TempoDoMundo);
				break;
			}

			// UM DECALQUE NO CHAO, vindo do servidor. Hoje so o rastro de arremesso vem por aqui --
			// os outros o cliente decide sozinho. Ver `Client/Decalques.cs`.
			case Protocol.S2C.Decalque:
			{
				var tipo = (Protocol.Decal)reader.GetByte();
				Vec2 onde = reader.GetVec();
				var dir = (Facing)reader.GetByte();
				// O BYTE SO EXISTE PRO MEMBRO ARRANCADO -- mesma condicao do escritor
				// (`GameServer.MandarDecalque`). Ler incondicionalmente estouraria o buffer nos
				// outros sete tipos.
				PecaDeCorpo peca = tipo == Protocol.Decal.Membro
					? (PecaDeCorpo)reader.GetByte() : PecaDeCorpo.Nenhuma;
				DecalqueCaiu?.Invoke(tipo, onde, dir, peca);
				break;
			}

			// O RETRATO DAS PECAS NO CHAO DE UMA ZONA -- o mesmo escritor do servidor, lido na mesma
			// ordem (`GameServer.PacoteDePecas`). Ver `PecasDaZona`.
			case Protocol.S2C.Pecas:
			{
				ulong zona = reader.GetULong();
				int n = reader.GetByte();
				var l = new List<PecaNoChaoInfo>(n);
				for (int i = 0; i < n; i++)
					l.Add(new PecaNoChaoInfo((PecaDeCorpo)reader.GetByte(), reader.GetVec(), reader.GetInt()));
				PecasDaZona = (zona, l);
				PecasChegaram?.Invoke();
				break;
			}

			// (2026-10-26) O RETRATO DAS MARCAS DE DESTRUICAO de uma zona -- o mesmo escritor do servidor (`GameServer.PacoteDeMarcas`),
			// lido na mesma ordem. Ver `MarcasDaZona`.
			case Protocol.S2C.Marcas:
			{
				ulong zona = reader.GetULong();
				int n = reader.GetUShort();
				var l = new List<MarcaNoChaoInfo>(n);
				for (int i = 0; i < n; i++)
					l.Add(new MarcaNoChaoInfo((Protocol.Decal)reader.GetByte(), reader.GetVec(), (Facing)reader.GetByte(), reader.GetInt()));
				MarcasDaZona = (zona, l);
				MarcasChegaram?.Invoke();
				break;
			}

			case Protocol.S2C.Clima:
			{
				ClimaForcado = new Jandirus.Core.World.ClimaForcado
				{
					Tipo = (Jandirus.Core.World.TipoDeClima)reader.GetByte(),
					Ate = reader.GetDouble(),
					Duracao = reader.GetDouble(),
					Forca = reader.GetFloat(),
				};
				ClimaMudou?.Invoke();
				break;
			}

			case Protocol.S2C.Raio:
			{
				Vec2 onde = reader.GetVec();
				RaioCaiu?.Invoke(onde, reader.GetFloat());
				break;
			}

			case Protocol.S2C.Vizinhanca:
			{
				SeedDoUniverso = reader.GetULong();
				reader.GetInt(); reader.GetInt();          // a chunk: o cliente deriva da posicao
				int n = reader.GetByte();
				var l = new List<PlanetaInfo>(n);
				for (int i = 0; i < n; i++)
					l.Add(new PlanetaInfo(reader.GetString(48),
						new Vector2(reader.GetFloat(), reader.GetFloat()),
						reader.GetFloat(), reader.GetULong(), reader.GetBool()));
				Planetas = l;
				VizinhancaMudou?.Invoke();
				break;
			}

			case Protocol.S2C.Torneio:
			{
				byte aviso = reader.GetByte();
				byte tipo = reader.GetByte();
				int segundos = reader.GetInt();
				string titulo = reader.GetString(160);
				if (aviso == 1) ConviteDeTorneio?.Invoke(tipo, segundos, titulo);
				else ConviteDeTorneioFechou?.Invoke();
				break;
			}
			case Protocol.S2C.Chave:
				ChaveDeTorneio?.Invoke(ChaveNaTela.Ler(reader));
				break;
			case Protocol.S2C.Cargos:
			{
				int n = reader.GetByte();
				var lista = new List<CargoInfo>(n);
				for (int i = 0; i < n; i++)
					// (2026-10-16) o dono com limite 200 (ate cinco nomes, no cargo de varias vagas) e, no fim, as vagas e as livres
					lista.Add(new CargoInfo(reader.GetString(32), reader.GetString(200), reader.GetString(160),
											reader.GetString(200), reader.GetString(400), reader.GetByte(), reader.GetByte()));
				Cargos = lista;
				PatrulhaNaAba = LerAPatrulhaDaAba(reader);   // (2026-12-05, o pedido 290) o rabo da Patrulha Galactica: `GameClient.Patrulha.cs`
				CargosMudaram?.Invoke();
				break;
			}

			case Protocol.S2C.Conhecidos:
			{
				int n = reader.GetUShort();
				var lista = new List<ConhecidoInfo>(n);
				for (int i = 0; i < n; i++)
					lista.Add(new ConhecidoInfo(
						reader.GetString(96), reader.GetString(64), reader.GetString(32),
						reader.GetUShort(), reader.GetByte()));
				Conhecidos = lista;
				PodarDetalhes();   // os detalhes de quem saiu da lista (ou do convivio) saem junto: ver GameClient.Gente.cs
				ConhecidosMudaram?.Invoke();
				break;
			}

			case Protocol.S2C.DetalhesDeConhecido: LerDetalhesDeConhecido(reader); break;

			// O PAINEL DA ABA ALUNOS/MESTRE -- so chega pra quem tem o vinculo. Ver `GameClient.Alunos.cs`.
			case Protocol.S2C.MestreEAlunos: LerMestreEAlunos(reader); break;
			case Protocol.S2C.Aliados: LerAliados(reader); break;   // (2026-10-21) a aba Allies: os aliados e as amizades -- ver `GameClient.Aliados.cs`

			case Protocol.S2C.VisorScouter:
			{
				var (geracao, zona, leituras) = reader.GetVisorScouter();
				if (VisorScouter && geracao == _geracaoScouter && zona == Zone.Hash && Atributos.Tem(Protocol.Poder.Scouter))
					LeiturasScouter = leituras;
				break;
			}

			case Protocol.S2C.Sentidos:
			{
				// A LISTA INTEIRA, como os conhecidos: o servidor so a manda quando ela muda, e ela SUBSTITUI
				// a anterior -- quem saiu do alcance simplesmente nao esta mais nela.
				(bool scan, byte nivel, List<Protocol.PresencaState> lista) = reader.GetSentidos();
				if (scan) break;
				NivelDoSense = nivel;
				Sentidos = lista;
				SentidosMudaram?.Invoke();
				break;
			}

			case Protocol.S2C.TransmissaoPiscar:
				World.Instancia?.PiscarDaTransmissao(reader.GetInt(), reader.GetFloat(), reader.GetFloat());
				break;

			case Protocol.S2C.NivelDaTransmissao:
				Transmissao = FioDaTransmissao.Ler(reader);   // (2026-10-23) o nivel e a maestria; servidor de antes manda so o nivel
				NivelDaTransmissao = Transmissao.Nivel;
				SentidosMudaram?.Invoke();
				break;

			case Protocol.S2C.Feridas:
			{
				int quem = reader.GetInt();
				Feridas[quem] = reader.GetFeridas();
				FeridasMudaram?.Invoke(quem);
				break;
			}

			// (v0.3.2) A RESPOSTA DE UMA PERGUNTA DO MENU DA TECLA E: um botao por escolha (`MenuDeInteracao`, `Forma.Lista`).
			case Protocol.S2C.Escolhas:
			{
				string verbo = reader.GetString(64);
				int n = reader.GetByte();
				var itens = new List<string>(n);
				for (int i = 0; i < n; i++) itens.Add(reader.GetString(Protocol.MaxArgDeVerbo));
				Escolhas = new ListaDeEscolhas(verbo, itens, Time.GetTicksMsec());
				EscolhasChegaram?.Invoke(verbo);
				break;
			}

			case Protocol.S2C.Aureola:
			{
				int quem = reader.GetInt();
				if (reader.GetBool()) ComAureola.Add(quem);
				else ComAureola.Remove(quem);
				// (v0.3.2) o morto de passagem pela Transmissao -- meio transparente (`CharacterVisual.MostrarDePassagem`)
				if (reader.GetBool()) DePassagem.Add(quem);
				else DePassagem.Remove(quem);
				AureolaMudou?.Invoke(quem);
				break;
			}

			case Protocol.S2C.Online:
			{
				int n = reader.GetUShort();
				var lista = new List<OnlineInfo>(n);
				for (int i = 0; i < n; i++) lista.Add(new OnlineInfo(reader.GetInt(), reader.GetString(64), reader.GetString(64)));
				Online = lista;
				OnlineMudou?.Invoke();
				break;
			}

			case Protocol.S2C.Contas:
			{
				int n = reader.GetUShort();
				var lista = new List<ContaInfo>(n);
				for (int i = 0; i < n; i++)
					lista.Add(new ContaInfo(reader.GetString(48), reader.GetBool(), reader.GetBool(),
											reader.GetBool(), reader.GetString(160), reader.GetBool()));
				// (2026-11-24, o pedido 246) OS ARQUIVOS DE CONTA QUE NAO ABREM vem DEPOIS da lista, e so quando ha algum: o servidor
				// de antes (e o de agora, sem nenhum) fecha o pacote aqui.
				var ilegiveis = new List<ContaIlegivelInfo>();
				if (reader.AvailableBytes > 0)
				{
					int m = reader.GetUShort();
					for (int i = 0; i < m; i++) ilegiveis.Add(new ContaIlegivelInfo(reader.GetString(48), reader.GetBool()));
				}
				Contas = lista;
				ContasIlegiveis = ilegiveis;
				ContasMudaram?.Invoke();
				break;
			}

			// (v0.3.0) O MODO DAS RACAS DO SERVIDOR, pro cartao da aba Admin -- ver `GameServer.ModoDeRacas.cs`.
			case Protocol.S2C.ModoDeRacas:
				ModoDeRacas = (Jandirus.Core.Races.ModoDeRacas)reader.GetByte();
				ModoDeRacasMudou?.Invoke();
				break;

			// (2026-11-01, o pedido 213) OS CUSTOS DO OUTRO MUNDO deste servidor -- os botoes da mesa do Enma os escrevem. No host os dois lados
			// leem o mesmo estado, e o pacote traz os numeros que o servidor ja pos la.
			case Protocol.S2C.CustosDoAlem:
				Jandirus.Core.World.CustosDoAlem.Por(reader.GetDouble(), reader.GetDouble(), reader.GetDouble(), reader.GetInt());
				CustosDoAlemMudou?.Invoke();
				break;

			case Protocol.S2C.Limpeza:
			{
				string codigo = reader.GetString(16);
				int segundos = reader.GetUShort();
				int n = reader.GetByte();
				var linhas = new List<string>(n);
				// O TETO DE 200 E O MESMO DO LADO DE LA (as linhas sao contagens curtas). Ler sem
				// teto seria confiar num numero que veio do fio -- e este pacote so chega pra admin,
				// mas "so chega pra admin" nunca foi uma garantia de tamanho.
				for (int i = 0; i < n; i++) linhas.Add(reader.GetString(200));
				Limpeza = new PreviaDeLimpeza(codigo, segundos, linhas);
				LimpezaMudou?.Invoke();
				break;
			}

			case Protocol.S2C.Forma:
			{
				int quem = reader.GetInt();
				int de = reader.GetUShort();
				int para = reader.GetUShort();
				// O BYTE VIRA `DegrauDeCena` AQUI e so aqui -- a mesma escolha do `S2C.Oozaru` logo
				// abaixo, e pelo mesmo motivo: um byte solto obrigaria cada ouvinte a lembrar o que 0,
				// 1 e 2 querem dizer. Valor desconhecido cai em `Nenhuma`, que e o certo pra um pacote
				// de estado: melhor uma transformacao sem cena do que um corpo preso por uma cena que
				// este binario nao sabe tocar.
				byte db = reader.GetByte();
				var degrau = Enum.IsDefined(typeof(Jandirus.Core.Forms.DegrauDeCena), db)
					? (Jandirus.Core.Forms.DegrauDeCena)db
					: Jandirus.Core.Forms.DegrauDeCena.Nenhuma;
				// O BIT DO DOMINIO vem depois do degrau. Ele NAO entrou no byte de cima justamente
				// por causa do `Enum.IsDefined` tres linhas acima: um bit alto ali derrubaria o
				// pacote inteiro pra `Nenhuma`. Ver `GameServer.PacoteDeForma`.
				bool dominada = reader.GetBool();
				// (2026-10-19) AS MARCAS DO FROST DEMON MUTANTE (`Protocol.MarcaInstavel`/`MarcaDescontrolado`), GUARDADAS ANTES DE
				// AVISAR -- o idioma do `MeuOozaru` logo abaixo: quem escuta o evento (`World.AoMudarForma`) as consulta no mesmo
				// quadro. Num campo e nao no evento porque o evento tem cinco ouvintes (tres robos) que nao precisam delas.
				_marcasDoFrost[quem] = reader.AvailableBytes > 0 ? reader.GetByte() : (byte)0;
				FormaMudou?.Invoke(quem, de, para, degrau, dominada);
				break;
			}

			case Protocol.S2C.Oozaru:
			{
				int quem = reader.GetInt();
				// O BYTE VIRA `FormaOozaru` AQUI e so aqui. Um valor que o enum nao conheca cai em
				// `Nao` -- e o certo pra um pacote de estado: melhor um corpo que voltou ao normal
				// do que um macaco meio desenhado.
				byte b = reader.GetByte();
				var forma = Enum.IsDefined(typeof(Jandirus.Core.Forms.FormaOozaru), b)
					? (Jandirus.Core.Forms.FormaOozaru)b
					: Jandirus.Core.Forms.FormaOozaru.Nao;
				// GUARDA ANTES DE AVISAR: quem escuta o evento pode consultar o estado no mesmo
				// quadro, e um ouvinte que lesse `MeuOozaru` velho desenharia o quadro anterior.
				if (quem == LocalId) MeuOozaru = forma;
				bool estreou = reader.GetBool();
				// O DEGRAU TAMBEM AQUI, e pelo mesmo motivo do `S2C.Forma` logo acima. Ele existe pra
				// um caso so e ele e o que evita o remedio virar doenca: quando eu ENTRO numa zona onde
				// alguem ja e macaco, o servidor manda `Nenhuma` e a fera aparece pronta -- sem eu
				// assistir, preso, a uma transformacao que aconteceu antes de eu chegar.
				byte gb = reader.GetByte();
				var grau = Enum.IsDefined(typeof(Jandirus.Core.Forms.DegrauDeCena), gb)
					? (Jandirus.Core.Forms.DegrauDeCena)gb
					: Jandirus.Core.Forms.DegrauDeCena.Nenhuma;
				OozaruMudou?.Invoke(quem, forma, estreou, grau);
				break;
			}

			// A FURIA IRROMPEU EM ALGUEM. Um id e mais nada -- ver `Protocol.S2C.Furia` sobre por que o
			// pacote e vazio e por que ele nao e o `S2C.Efeito`.
			case Protocol.S2C.Furia:
				FuriaIrrompeu?.Invoke(reader.GetInt());
				break;

			case Protocol.S2C.CenaDoDemon:
				CenaDoDemonMudou?.Invoke(reader.GetInt(), reader.GetBool());
				break;

			// UMA CENA DO BIO-ANDROIDE COMECOU. Quem, e qual -- ver `Protocol.S2C.CenaDoBio`.
			//
			// O BYTE VIRA O ENUM AQUI E SEM CRIVO: o `Cinematicas.DoBio` ja trata o valor que ele nao
			// conhece devolvendo nulo (silencio), que e a resposta certa pra um servidor mais novo que
			// este cliente. Recusar aqui daria o mesmo resultado com um `if` a mais.
			case Protocol.S2C.CenaDoBio:
			{
				int quemNoBio = reader.GetInt();
				CenaDoBioComecou?.Invoke(
					quemNoBio, (Jandirus.Core.Forms.Cinematicas.CenaBio)reader.GetByte());
				break;
			}

			// (v0.3.0) UM CHEFE DE SAGA CHEGOU -- ver `Protocol.S2C.ChegadaDoChefe`. A ordem de leitura e a de escrita.
			case Protocol.S2C.ChegadaDoChefe:
			{
				int idDoChefe = reader.GetInt();
				string nomeDoChefe = reader.GetString(64), planetaDoChefe = reader.GetString(64), fraseDoChefe = reader.GetString(512);
				string racaDoChefe = reader.GetString(24), generoDoChefe = reader.GetString(8);
				Jandirus.Core.Appearance.Appearance visualDoChefe = reader.GetAppearance();
				// (2026-11-01, o adendo 210l) o byte das marcas do retrato, depois da aparencia: o bit 1 e o scouter no rosto (fora do
				// `PutAppearance`, como no `S2C.PeerLook`). Servidor mais velho que nao o manda = sem scouter, e nada lido alem do fim.
				byte marcasDoChefe = reader.AvailableBytes > 0 ? reader.GetByte() : (byte)0;
				visualDoChefe.ScouterNoRosto = (marcasDoChefe & 2) != 0;
				visualDoChefe.Freeza480 = (marcasDoChefe & 64) != 0;   // (2026-12-23, o pedido 481) a folha nova do Freeza de saga
				visualDoChefe.Jovem480 = (marcasDoChefe & 32) != 0;   // (o pedido 482) e a idade e o tamanho do campeao do wipe
				visualDoChefe.Tamanho = (Tamanho)(marcasDoChefe >> Protocol.BitDoTamanhoNoLook & 3);
				visualDoChefe.CabeloDeVelho = (marcasDoChefe & 16) != 0;
				ChefeChegou?.Invoke(new ChegadaDeChefe(idDoChefe, nomeDoChefe, planetaDoChefe, fraseDoChefe, racaDoChefe, generoDoChefe, visualDoChefe));
				break;
			}

			// (v0.3.0) A CENA DE UM DEGRAU DE CHEFE -- ver `Protocol.S2C.CenaDoChefe`.
			case Protocol.S2C.CenaDoChefe:
			{
				int quemNoChefe = reader.GetInt();
				CenaDoChefeComecou?.Invoke(quemNoChefe, (Jandirus.Core.Forms.Cinematicas.CenaDeChefe)reader.GetByte());
				break;
			}

			// (2026-10-16) UM DEGRAU DA SAGA DO CORRUPTED MAJIN -- ver `Protocol.S2C.CenaDoMajin`. O byte vira o enum sem crivo, como o do
			// bio: o `Cinematicas.DoMajin` devolve nulo pro valor que este lado nao conhece.
			case Protocol.S2C.CenaDoMajin:
			{
				int quemNoMajin = reader.GetInt();
				CenaDoMajinComecou?.Invoke(quemNoMajin, (Jandirus.Core.Forms.Cinematicas.CenaMajin)reader.GetByte());
				break;
			}

			// (2026-10-16) A SANIDADE DO MEU MAJIN -- ver `Protocol.S2C.Loucura`. As duas leituras antes de qualquer decisao.
			case Protocol.S2C.Loucura:
			{
				byte sanidade = reader.GetByte();
				bool insano = reader.GetBool();
				LoucuraMudou?.Invoke(sanidade, insano);
				break;
			}

			// A CINEMATICA DA FUSAO COMECOU. Dois ids, na ordem do dono do jogo: quem convidou e quem
			// aceitou -- ver `Protocol.S2C.CenaDeFusao`.
			//
			// AS DUAS LEITURAS SAO INCONDICIONAIS e vem antes de qualquer decisao: o `reader` e
			// sequencial, e sair no meio deixaria quatro bytes no buffer pro proximo pacote ler como
			// se fossem dele. E a mesma razao pela qual o caso do bio le os dois campos antes de
			// perguntar qualquer coisa.
			case Protocol.S2C.CenaDeFusao:
			{
				int donoDaFusao = reader.GetInt();
				int passageiroDaFusao = reader.GetInt();
				CenaDeFusaoComecou?.Invoke(donoDaFusao, passageiroDaFusao);
				break;
			}

			case Protocol.S2C.Skills:
			{
				MarcosTotais = reader.GetInt();
				MarcosLivres = reader.GetInt();
				// O bit de VILAO -- ver `GameServer.MandarSkills`. Ele decide se o menu desenha o
				// Planet Destroy como comprável ou como "so um vilao aprende isso".
				SouVilao = reader.GetBool();
				int quantas = reader.GetUShort();
				SkillsAprendidas.Clear();
				for (int i = 0; i < quantas; i++) SkillsAprendidas.Add(reader.GetString(96));
				// A CAUDA: o estado das arvores. Lida pelo mesmo leitor que a bancada do servidor usa
				// pra desmontar o pacote -- uma leitura so, pra que "o cliente le" e "o servidor
				// escreveu" nunca sejam duas versoes do mesmo layout.
				(SkillsDestravadas, SkillsArvores, VerbosAtivos, SkillsSemReembolso) = Protocol.LerEstadoDeSkills(reader, out var kame453);
				ArteDoKamehameha = kame453;
				SkillsMudaram?.Invoke();
				break;
			}

			case Protocol.S2C.Mortos:
			{
				int n = reader.GetByte();
				var lista = new List<Jandirus.Core.World.EstadoDaMorte>(n);
				for (int i = 0; i < n; i++)
					lista.Add(new Jandirus.Core.World.EstadoDaMorte
					{
						Chave = reader.GetString(64),
						Nome = reader.GetString(64),
						Fase = (Jandirus.Core.World.FaseDaMorte)reader.GetByte(),
						Estagio = reader.GetByte(),
						Faltam = reader.GetDouble(),
					});

				AplicarMortos(lista);
				break;
			}

			// (2026-10-21) OS PLANETAS COM CHEFE DE SAGA NO MUNDO -- a trilha de perigo. Ver `GameClient.SubZonas.cs`.
			case Protocol.S2C.ChefesNosPlanetas: LerChefesNosPlanetas(reader); break;

			// OS NOMES DADOS AOS PLANETAS. A lista e a INTEIRA (substitui), e o cabecalho e so meu -- ver
			// `Protocol.S2C.NomesDePlanetas`.
			case Protocol.S2C.NomesDePlanetas:
			{
				DireitoDeBatismo = (Jandirus.Core.World.Batismo.Direito)reader.GetByte();
				DescobridorDaqui = reader.GetString(48);
				int n = reader.GetUShort();
				var lista = new List<Jandirus.Core.World.NomeDePlaneta>(n);
				for (int i = 0; i < n; i++)
					lista.Add(new Jandirus.Core.World.NomeDePlaneta
					{
						Chave = reader.GetString(64),
						Nome = reader.GetString(48),
						PorQuem = reader.GetString(48),
					});

				NomesDosPlanetas.Substituir(lista);
				NomesDosPlanetasMudaram?.Invoke();
				break;
			}

			// (2026-10-23) A TELA DO KAI KAI: a lista que o servidor mandou a quem apertou o verbo sem destino -- ver `TelaDoKaiKai`.
			// (2026-12-07, o pedido 312) O fio traz o verbo na frente: a mesma tela serve o Kai Kai, o Devil Bringer, o Rasgo, o Atalho e o juiz.
			case Protocol.S2C.DestinosDoKaiKai:
			{
				var destinos = FioDoKaiKai.Ler(reader, out string verbo);
				TelaDoKaiKai.Instancia?.Abrir(verbo, destinos);
				break;
			}

			// (2026-12-07, o pedido 312) A JANELA DE ESCOLHA DE UMA SKILL: o que o aperto nu mandava digitar no chat -- ver `TelaDeEscolha`.
			// Le ANTES de abrir, como o 180: sem a janela (antes do mundo) o corpo do pacote nao fica no reader.
			case Protocol.S2C.EscolhaDaTecnica:
			{
				var escolhaDaTecnica = FioDaEscolha.Ler(reader);
				TelaDeEscolha.Instancia?.Abrir(escolhaDaTecnica);
				break;
			}

			// O QUE DA PRA LEVAR DE QUEM ESTA CAIDO AQUI -- a resposta do verbo `saquear`. Quem a desenha e a tela
			// da mochila, aberta na mochila DELE (`TelaDeInventario.AbrirSaque`). Ver `Protocol.S2C.Saque`.
			case Protocol.S2C.Saque:
			{
				int caido = reader.GetInt();
				string nomeDoCaido = reader.GetString(64);
				int n = reader.GetByte();
				var leva = new List<Jandirus.Core.Items.Pilha>(n);
				for (int i = 0; i < n; i++)
				{
					// (2026-12-20, o pedido 470) Mesmo teto do `GetInventario`: o livro e a roupa guardada carregam os dados NO ID.
					string idDoItem = reader.GetString(Protocol.MaxIdDaPilha470);
					int quantos = reader.GetUShort();
					if (idDoItem.Length > 0 && quantos > 0) leva.Add(new Jandirus.Core.Items.Pilha(idDoItem, quantos));
				}
				// A CARTEIRA DELE, no fim: o que da pra roubar de cada saldo.
				double zeniDoCaido = reader.GetDouble(), recursosDoCaido = reader.GetDouble();
				SaqueAberto?.Invoke(caido, nomeDoCaido, leva, zeniDoCaido, recursosDoCaido);
				break;
			}

			// COMO ESTA A DRILL AO MEU ALCANCE -- quem a desenha e o painel do menu da tecla E
			// (`EstadoDaDrillNoMenu`). Ver `GameClient.Drill.cs` e `Protocol.S2C.Drill`.
			case Protocol.S2C.Drill:
				AoReceberADrill(reader);
				break;

			case Protocol.S2C.Atributos:
				Atributos = Protocol.AtributosState.Read(reader);
				if (!Atributos.Tem(Protocol.Poder.Scouter)) EsquecerScouter();
				AtributosRecebidos?.Invoke(Atributos);
				break;

			// (2026-10-27) o minijogo de estudo -- ver `Estudo`
			case Protocol.S2C.Estudo:
				Estudo = ((Jandirus.Core.Tech.TipoDeMinijogo)reader.GetByte(), reader.GetInt(), reader.GetString(64), reader.GetByte(),
						  reader.GetByte(), reader.GetByte(), reader.GetByte());
				EstudoMudou?.Invoke();
				break;

			case Protocol.S2C.Corpo:
				Corpo = reader.GetCorpo();
				CorpoAtualizado?.Invoke(Corpo);
				break;

			case Protocol.S2C.Inventario:
				Mochila = reader.GetInventario(Vestindo);
				MochilaMudou?.Invoke();
				break;

			// A CORRECAO VEM CARIMBADA com a sequencia que o servidor considerou. Guardar o
			// carimbo permite ao cliente ignorar correcao mais velha que a ultima que ele ja
			// aplicou -- caso o canal entregue fora de ordem.
			case Protocol.S2C.Correction:
			{
				uint seq = reader.GetUInt();
				Vec2 pos = reader.GetVec();
				// (2026-12-19, o pedido 451) Sem a marca continua sendo uma ordem absoluta, inclusive em servidores antigos.
				bool repetir451 = reader.AvailableBytes > 0 && reader.GetByte() == 1;
				if (seq < SeqConfirmada || (repetir451 && seq == SeqConfirmada)) break;
				SeqConfirmada = seq;
				PosicaoCorrigida451?.Invoke(seq, pos, repetir451);
				Corrected?.Invoke(pos);
				break;
			}

			case Protocol.S2C.PeerLeft:

				// (2026-12-20, o pedido 476) Saida confirmada no mesmo canal das leituras. Descontar ja, sem esperar outro tique.
				int saiu476 = reader.GetInt();
				if (VisorScouter && LeiturasScouter is List<Protocol.LeituraScouter> ativos476)
					ativos476.RemoveAll(leitura => leitura.Corpo == saiu476);
				PeerLeft?.Invoke(saiu476);
				break;

			// TROCOU DE PLANETA: o estrago do anterior nao vale aqui. O servidor manda a lista da
			// zona nova logo em seguida (`MandarCenario`).
			// ONDE ESTA A MINHA NAVE -- ver `Protocol.S2C.Nave` e `NaveVista`.
			case Protocol.S2C.Nave:
				NaveVista = new NaveNoMapa(new Vector2(reader.GetFloat(), reader.GetFloat()),
										   reader.GetString(48), reader.GetFloat());
				break;

			// QUAL NAVE ESTA EMBAIXO DE MIM -- o alvo da tecla E enquanto se pilota. Vazio = nenhuma.
			case Protocol.S2C.Veiculo:
				VeiculoMontado = reader.GetString(48);
				NomeDoVeiculo = reader.GetString(64);
				break;

			// (2026-10-18) O TANQUE DA NAVE QUE EU VEJO, e a nave que eu observo de fora -- ver `GameClient.Naves.cs`.
			case Protocol.S2C.Combustivel: LerCombustivel(reader); break;
			case Protocol.S2C.Observando: LerObservacao(reader); break;

			// (2026-10-18) O MEU CORPO FOI POSSUIDO PELO NEO TUFFLE (0 = acabou) -- ver `GameServer.NeoTuffle.cs`.
			case Protocol.S2C.Possuido: PossuidoPor = reader.GetInt(); break;

			// (2026-10-31, o pedido 198) O JORNAL GALACTICO -- a edicao do dia (o aviso no canto) ou a pedida (a janela). Ver `JornalGalactico`.
			case Protocol.S2C.Jornal: LerJornal(reader); break;
			// (2026-12-12, o pedido 367) O SERVIDOR TIROU A MINHA TAG DE COMBATE (eu matei quem brigava comigo) -- ver `World.FimDoCombateDoServidor`.
			case Protocol.S2C.FimDoCombate: FimDoCombate?.Invoke(); break;
			// (2026-10-31, o pedido 198i) A MISSAO DA PATRULHA de quem e da Patrulha -- ver `GameClient.Patrulha.cs`.
			case Protocol.S2C.BuscaDaPatrulha: PorBusca452(LerBusca452(reader, SeedDoUniverso)); break;
			case Protocol.S2C.MissaoDaPatrulha: LerMissaoDaPatrulha(reader); break;

			// QUAL CORPO ESTA AOS MEUS PES -- o alvo da tecla E pra enterrar. Zero = nenhum.
			case Protocol.S2C.Cadaver:
				CadaverPerto = reader.GetInt();
				NomeDoCadaver = reader.GetString(64);
				break;

			case Protocol.S2C.ZoneChanged when LimparCenario():
			{
				LeiturasScouter = [];
				Zone = reader.GetZone();
				Vec2 spawn = reader.GetVec();

				// SAIU DA NAVE, A MARCACAO MORRE. Quem apaga e o cliente e nao o servidor, e ele
				// apaga AQUI porque este e o instante exato em que ele deixa de estar a bordo --
				// ver o comentario do opcode. Sem isto, a carta continuaria centrada num casco que
				// ficou pra tras (e, pior, num que pode ter explodido).
				if (!Jandirus.Core.Tech.NaveGrande.EhInterior(Zone, out _)) NaveVista = null;

				ZoneChanged?.Invoke(Zone, spawn);
				break;
			}
		}
	}
}
