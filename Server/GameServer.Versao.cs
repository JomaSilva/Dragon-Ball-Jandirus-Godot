using Godot;
using Jandirus.Core;
using Jandirus.Net;
using LiteNetLib;
using LiteNetLib.Utils;

namespace Jandirus.Server;

/// <summary>
/// A PORTA DE ENTRADA DO SERVIDOR: a senha de sempre E A VERSAO.
///
/// O dono (2026-10-11): *"ao entrar em um server o server checa a versao do cliente / cliente checa a versao do
/// server, e se n bater o jogo manda pro menu avisando q o cliente ta em alguma versao na frente ou atras do
/// server"*.
///
/// ============================ O QUE HAVIA ============================
/// `req.AcceptIfKey(Protocol.ConnectionKey)`: uma senha fixa e mais nada. O protocolo dizia, de proposito, "SEM
/// BUMP DE VERSAO ... cliente e servidor sobem juntos" -- e isso deixou de ser verdade no dia em que passou a
/// haver servidor dedicado e jogador com build de outro dia. O cliente desencontrado ENTRAVA, e quebrava depois:
/// pacote lido torto, corpo sem ficha, botao que o servidor nao conhece.
///
/// ============================ O QUE HA AGORA ============================
/// A checagem acontece NO PEDIDO DE CONEXAO, antes de existir par, login ou pacote de jogo:
///
///   * senha errada (ou pedido ilegivel)        -> recusa seca, como sempre foi;
///   * senha certa e NADA depois (cliente antigo) -> recusa, com a versao DESTE servidor na carga (ele nao sabe
///     ler, e mostra o aviso generico dele) e uma linha clara no log daqui;
///   * versao menor, maior, ou outro protocolo  -> recusa COM A VERSAO DESTE SERVIDOR NA CARGA: e com ela que o
///     cliente escreve "o seu jogo esta ATRASADO/ADIANTADO" no menu;
///   * tudo igual                                -> aceita, e o PRIMEIRO pacote do par e a versao daqui
///     (`S2C.Versao`): o cliente confere por conta propria antes de mandar o login.
///
/// O juizo e uma funcao pura (`FioDaVersao.JulgarPedido`); aqui mora so o efeito. QUEM HOSPEDA PASSA DIRETO sem
/// excecao nenhuma no codigo: o cliente e o servidor do mesmo processo leem a mesma `FioDaVersao.DoProcesso`.
/// Por que isto nao e (nem pretende ser) seguranca esta no cabecalho do `FioDaVersao`.
/// =========================================================================
/// </summary>
public partial class GameServer
{
	/// <summary>
	/// SO PRA BANCADA: a identidade que ESTE servidor apresenta (nulo = a do processo). E o jeito de por o
	/// servidor "na frente" ou "atras" do cliente quando os dois moram no mesmo processo (`--diagversao`,
	/// `--diagqueda`, `--versaoteste`).
	/// </summary>
	internal IdentidadeDeBuild? VersaoDeTeste;

	/// <summary>O que este servidor diz de si: versao + impressao digital do protocolo.</summary>
	internal IdentidadeDeBuild MinhaVersao => VersaoDeTeste ?? FioDaVersao.DoProcesso;

	/// <summary>
	/// DEFEITO INJETADO (bancadas `--versaoteste` e `--diagversao`; flag `--servidorantigo`): a porta de ANTES de
	/// 2026-10-11 -- so a senha, e a versao nao viaja em lugar nenhum. E o "servidor antigo" que o cliente novo
	/// tem de perceber sozinho. Lido pela propria porta, em <see cref="AoPedirConexao"/>.
	/// </summary>
	internal bool PortaAntigaDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (bancadas `--versaoteste` e `--diagversao`; flag `--servidoraceitatudo`): o servidor nao
	/// compara a versao -- aceita quem tiver a senha e ainda assim diz a dele. E o servidor que so o CLIENTE
	/// consegue barrar. Lido pela propria porta, em <see cref="AoPedirConexao"/>.
	/// </summary>
	internal bool AceitaQualquerVersaoDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (bancadas `--versaoteste` e `--diagversao`): a recusa por versao leva ESTES bytes no
	/// lugar da versao do servidor -- vazio (o cliente fica sabendo que foi recusado e nao sabe dizer se esta
	/// atrasado ou adiantado), um bloco truncado, ou lixo. Lido pela propria porta, em <see cref="AoPedirConexao"/>.
	/// </summary>
	internal byte[]? CargaDaRecusaDeTeste;

	/// <summary>O ULTIMO pedido de conexao julgado: o juizo, o que o cliente disse de si e a linha que foi (ou iria) pro log.</summary>
	internal (FioDaVersao.JuizoDoPedido Juizo, IdentidadeDeBuild Cliente, string Linha)? UltimoPedidoDeConexao { get; private set; }

	/// <summary>Quantos pedidos de conexao este servidor recusou POR VERSAO desde que subiu (antigo, atrasado, adiantado, outro build, ilegivel).</summary>
	internal int RecusasPorVersao { get; private set; }

	/// <summary>Quantas linhas de recusa foram de fato escritas no log (as repetidas dentro do silencio nao contam).</summary>
	internal int RecusasNoLog { get; private set; }

	/// <summary>
	/// De quanto em quanto tempo a MESMA recusa (mesmo endereco, mesmo motivo) volta a sair no log. A recusa em
	/// si nao espera nada; o que se poupa e o console de quem fica batendo na porta -- um cliente desatualizado
	/// que tenta de novo a cada segundo, ou alguem varrendo portas.
	/// </summary>
	private const long SilencioDaRecusaRepetidaMs = 10_000;

	/// <summary>Teto do caderno de recusas ja anotadas: passou disto, ele e esvaziado (nao cresce com quem varre a rede).</summary>
	private const int TetoDoCadernoDeRecusas = 256;

	/// <summary>
	/// Quantas linhas de recusa cabem no log por MINUTO, venham de quem vierem. O silencio por endereco nao segura
	/// uma enxurrada de enderecos diferentes (o pedido de conexao e um pacote UDP solto, e o remetente dele se
	/// forja); este teto segura. O que passar e contado e sai numa linha de resumo quando o minuto vira.
	/// </summary>
	internal const int TetoDeLinhasDeRecusaPorMinuto = 30;

	private readonly Dictionary<string, long> _recusasNoLog = [];

	/// <summary>O comeco do minuto corrente do teto de linhas, quantas linhas ja sairam nele e quantas recusas ele calou.</summary>
	private long _minutoDasRecusas;
	private int _linhasNoMinuto, _caladasNoMinuto;

	/// <summary>
	/// O PEDIDO DE CONEXAO. Roda dentro do `PollEvents`, antes de existir `NetPeer`: quem e recusado aqui nunca
	/// vira par, nunca dispara `PeerConnected` e nunca manda um pacote de jogo.
	/// </summary>
	private void AoPedirConexao(ConnectionRequest req)
	{
		if (PortaAntigaDeTeste)
		{
			req.AcceptIfKey(Protocol.ConnectionKey);
			return;
		}

		string de = req.RemoteEndPoint.Address.ToString();
		IdentidadeDeBuild minha = MinhaVersao;
		FioDaVersao.JuizoDoPedido juizo = FioDaVersao.JulgarPedido(req.Data, minha, out IdentidadeDeBuild dele);
		string linha = LinhaDoJuizo(juizo, de, dele, minha);
		UltimoPedidoDeConexao = (juizo, dele, linha);

		if (juizo == FioDaVersao.JuizoDoPedido.SenhaErrada)
		{
			req.Reject();
			AnotarRecusa(de, juizo, linha);
			return;
		}

		if (juizo != FioDaVersao.JuizoDoPedido.Aceito && !AceitaQualquerVersaoDeTeste)
		{
			// A RECUSA LEVA A VERSAO DAQUI. Sem ela o cliente so saberia que foi recusado; com ela ele compara
			// com a propria e escreve a DIRECAO no menu ("o seu jogo esta ATRASADO -- atualize o jogo").
			if (CargaDaRecusaDeTeste is { } forjada) req.Reject(forjada);
			else
			{
				var carga = new NetDataWriter();
				FioDaVersao.EscreverBloco(carga, minha);
				req.Reject(carga);
			}
			RecusasPorVersao++;
			AnotarRecusa(de, juizo, linha);
			return;
		}

		// ACEITO -- e a versao daqui e o PRIMEIRO pacote que este par recebe, escrito no mesmo tratador do aceite:
		// o `Accept` ja devolve o par conectado, entao nada do jogo consegue passar na frente no canal confiavel.
		// E a metade "o cliente checa a versao do servidor": ele so manda o login depois de conferir isto.
		//
		// A PROVA DE ANFITRIAO, se veio, esta no que sobrou do pedido (lida ANTES do aceite, que e quem ainda tem o
		// pedido na mao): e ela -- e nao o endereco -- que carimba esta conexao como a de quem hospeda. Ver
		// `GameServer.Anfitriao.cs`.
		byte[]? prova = FioDaVersao.LerProvaDeAnfitriao(req.Data);
		if (req.Accept() is not { } par) return;
		CarimbarSeForOAnfitriao(par, prova);
		NetDataWriter w = Protocol.Begin(Protocol.S2C.Versao);
		FioDaVersao.EscreverBloco(w, minha);
		par.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
	}

	/// <summary>
	/// A LINHA DO LOG de um juizo, escrita pra o dono do servidor: diz QUEM tem de atualizar. As versoes saem do
	/// NUMERO que o cliente mandou (`Versao.TextoDe`), nunca de um texto dele.
	/// </summary>
	internal static string LinhaDoJuizo(FioDaVersao.JuizoDoPedido juizo, string de, IdentidadeDeBuild cliente, IdentidadeDeBuild servidor) => juizo switch
	{
		FioDaVersao.JuizoDoPedido.Aceito =>
			$"[server] versao: {de} entrou na {cliente.Texto}, a mesma daqui",
		FioDaVersao.JuizoDoPedido.SenhaErrada =>
			$"[server] versao: RECUSEI {de} -- nao e um cliente deste jogo (senha de entrada errada, ou pedido ilegivel)",
		FioDaVersao.JuizoDoPedido.SemVersao =>
			$"[server] versao: RECUSEI {de} -- cliente SEM VERSAO (um build antigo, de antes da checagem). Este servidor esta na {servidor.Texto}: o jogador precisa atualizar o jogo",
		FioDaVersao.JuizoDoPedido.VersaoIlegivel =>
			$"[server] versao: RECUSEI {de} -- a senha de entrada veio certa, mas a versao veio ilegivel (pedido truncado ou adulterado). Este servidor esta na {servidor.Texto}",
		FioDaVersao.JuizoDoPedido.ClienteAtrasado =>
			$"[server] versao: RECUSEI {de} -- cliente na {cliente.Texto}, ATRAS deste servidor ({servidor.Texto}): o jogador precisa atualizar o jogo",
		FioDaVersao.JuizoDoPedido.ClienteAdiantado =>
			$"[server] versao: RECUSEI {de} -- cliente na {cliente.Texto}, NA FRENTE deste servidor ({servidor.Texto}): e este servidor que precisa ser atualizado",
		FioDaVersao.JuizoDoPedido.OutroBuild =>
			$"[server] versao: RECUSEI {de} -- cliente na MESMA versao ({cliente.Texto}) mas com outro protocolo (o dele {cliente.DigitalCurta}, o daqui {servidor.DigitalCurta}): "
			+ "sao builds diferentes -- alguem distribuiu um build sem subir a versao em Core/Versao.cs",
		_ => $"[server] versao: RECUSEI {de}",
	};

	/// <summary>
	/// Poe a recusa no log: uma vez por endereco+motivo a cada <see cref="SilencioDaRecusaRepetidaMs"/>, e no maximo
	/// <see cref="TetoDeLinhasDeRecusaPorMinuto"/> linhas por minuto ao todo. A RECUSA EM SI NAO DEPENDE DISTO -- o
	/// que se cala e so a linha.
	/// </summary>
	private void AnotarRecusa(string de, FioDaVersao.JuizoDoPedido juizo, string linha)
	{
		long agora = System.Environment.TickCount64;
		if (agora - _minutoDasRecusas >= 60_000)
		{
			if (_caladasNoMinuto > 0)
				GD.Print($"[server] versao: +{_caladasNoMinuto} recusa(s) de conexao sem linha no ultimo minuto (repetidas, ou alem do teto de {TetoDeLinhasDeRecusaPorMinuto} linhas por minuto)");
			_minutoDasRecusas = agora;
			_linhasNoMinuto = _caladasNoMinuto = 0;
		}

		string chave = de + "|" + (byte)juizo;
		if ((_recusasNoLog.TryGetValue(chave, out long antes) && agora - antes < SilencioDaRecusaRepetidaMs)
			|| _linhasNoMinuto >= TetoDeLinhasDeRecusaPorMinuto)
		{
			_caladasNoMinuto++;
			return;
		}
		if (_recusasNoLog.Count >= TetoDoCadernoDeRecusas) _recusasNoLog.Clear();
		_recusasNoLog[chave] = agora;
		_linhasNoMinuto++;
		RecusasNoLog++;
		GD.Print(linha);
	}

	/// <summary>
	/// O SERVIDOR ACABOU DE ABRIR A PORTA: diz a versao no log, confere a copia do `project.godot`, le as flags de
	/// bancada desta porta e roda as bancadas que precisam da porta ABERTA (elas batem nela de verdade): a
	/// `--versaoteste`, a `--paradateste`, a `--saidaembateteste` e a `--adminlocalteste`.
	///
	/// ISTO RODA A CADA SUBIDA, e nao so na primeira -- quem hospeda, sai e hospeda de novo passa por aqui outra
	/// vez. As tres ultimas FAZEM subidas de dentro delas (e parte do que elas medem), e por isso cada uma tem o
	/// seu trinco de reentrada; a `--versaoteste` nao roda enquanto a `--paradateste` esta no meio do ciclo.
	/// </summary>
	private void VersaoAoSubir(int porta)
	{
		string[] args = OS.GetCmdlineArgs();
		IdentidadeDeBuild v = MinhaVersao;
		GD.Print($"[server] versao {v.Texto} | protocolo {v.DigitalCurta} | so entra cliente desta mesma versao"
			   + (FioDaVersao.Forjada ? "   (FORJADA pela linha de comando -- bancada)" : ""));

		if (VersaoDoProjeto(Versao.Texto) is var (doProjeto, bate) && !bate)
			GD.PushWarning($"[server] a versao do project.godot (config/version = \"{doProjeto}\") NAO BATE com a do Core/Versao.cs (\"{Versao.Texto}\"): "
						 + "o .exe exportado sairia carimbado com a versao errada. Troque as duas juntas.");

		if (Array.IndexOf(args, "--servidorantigo") >= 0)
		{
			PortaAntigaDeTeste = true;
			GD.Print("[server] BANCADA (--servidorantigo): a porta de ANTES da checagem de versao -- so a senha, e este servidor nao diz a versao a ninguem");
		}
		if (Array.IndexOf(args, "--servidoraceitatudo") >= 0)
		{
			AceitaQualquerVersaoDeTeste = true;
			GD.Print("[server] BANCADA (--servidoraceitatudo): este servidor NAO compara a versao de quem entra (quem tem de barrar e o cliente)");
		}

		// `--admin <conta>`: quem LIGA o servidor marca uma conta como administradora. A cada subida, e antes das
		// bancadas desta porta. Ver `GameServer.Anfitriao.cs`.
		PromoverAContaDaLinhaDeComando(args);

		if (Array.IndexOf(args, "--versaoteste") >= 0 && !_paradaRodando) RodarBancadaDaVersao(porta);
		// `--paradateste`: o servidor que para e sobe de novo no mesmo processo. Ver `GameServer.ParadaTeste.cs`
		// (o trinco de reentrada e dela: esta linha e alcancada de novo a cada subida que ela faz).
		if (Array.IndexOf(args, "--paradateste") >= 0) RodarBancadaDaParada(porta);
		// `--saidaembateteste`: sair do jogo no meio de um ZanzoClash. Ver `GameServer.SaidaDoEmbateTeste.cs`.
		if (Array.IndexOf(args, "--saidaembateteste") >= 0) RodarBancadaDaSaidaDoEmbate(porta);
		// `--passorapidoteste`: (2026-10-19) o passo recusado pela velocidade (o quadro longo) nao atravessa mais o muro, e em campo aberto
		// continua andando o orcamento. Mapa feito na bancada. Ver `GameServer.PassoRapidoTeste.cs`.
		if (Array.IndexOf(args, "--passorapidoteste") >= 0) RodarBancadaDoPassoRapido();
		// `--adminlocalteste`: o admin de quem HOSPEDA (a prova do anfitriao) e o `--admin`. Ver `GameServer.AdminLocalTeste.cs`.
		if (Array.IndexOf(args, "--adminlocalteste") >= 0) RodarBancadaDoAdminLocal(porta);
#if DEBUG
		if (Array.IndexOf(args, "--portaipteste") >= 0) RodarPortaIp413(porta);
#endif
		// `--penavivoteste`: (2026-10-19) quem volta a vida com a pena do Inferno correndo fica livre, e a proxima morte o leva a cumprir o
		// resto -- cada porta de revive (a tecnica, as esferas, o Enma, o admin) e o save de antes do conserto. O jogador entra pela porta.
		// Ver `GameServer.PenaDoVivoTeste.cs`.
		if (Array.IndexOf(args, "--penavivoteste") >= 0) RodarBancadaDaPenaDoVivo(porta);
		// `--kaikaiteste`: (2026-10-23) o Kai Kai com a tela dos planetas conhecidos -- a lista (os doze, o livro de batismo, o destruido
		// fora), o salto na hora com o clarao do Instant Transmission nas duas pontas e o mundo gerado que ainda nao nasceu. Corpos
		// forjados, sem jogador. Ver `GameServer.KaiKaiTeste.cs`.
		if (Array.IndexOf(args, "--kaikaiteste") >= 0) RodarBancadaDoKaiKai();
		// `--escolhatecnicateste`: (2026-12-07, o pedido 312) a janela de escolha das skills que mandavam digitar -- o fio de 256 letras,
		// a Telepathy por `#id`, cada janela e a varredura de que nenhum primeiro aperto manda digitar. Corpos forjados, sem jogador. Ver
		// `GameServer.EscolhaDeTecnicaTeste.cs`.
		if (Array.IndexOf(args, "--escolhatecnicateste") >= 0) RodarBancadaDaEscolhaDeTecnica();
		// `--ganhoteste`: de onde o poder da luta vem -- o soco no ar, o objeto, a troca entre jogadores e o ki que so
		// rende encostando. Os jogadores entram pela porta. Ver `GameServer.GanhoTeste.cs`.
		if (Array.IndexOf(args, "--ganhoteste") >= 0) RodarBancadaDeGanho(porta);
		// `--vigortreinoteste`: (2026-10-24) o BP que "congelava" no treino -- o vigor do treino proporcional ao peso, o T exausto recusado no
		// pedido com quanto falta, o estomago vazio avisado a cada tentativa, o vigor no fundo que pesa no poder (`StaminaDrain.dm:40`) e a
		// janela do tiro de ki que fecha em 45 s e nao vai pro save. O jogador entra pela porta. Ver `GameServer.VigorTreinoTeste.cs`.
		if (Array.IndexOf(args, "--vigortreinoteste") >= 0) RodarBancadaDoVigorDoTreino(porta);
		// `--treinofocadoteste`: o treino focado e a meditacao focada (anel de WASD, respiracao, bonus ate 2x, o AFK intacto).
		// Roda no boot, sem jogador. Ver `GameServer.TreinoFocadoTeste.cs`.
		if (Array.IndexOf(args, "--treinofocadoteste") >= 0) RodarBancadaDoTreinoFocado();
		// `--torneiocellteste`: (2026-10-19) o torneio do Cell -- o sangue dele, a forma Perfeita que marca o torneio, a arena no dia, o x1 so de
		// jogador (o golpe de quem se mete desfeito), a regra da arena que o Cell derruba e os sete Cell Jr (clones dele) na plateia, a morte na
		// luta e a volta Super Perfeita, e o Kamehameha da fila vazia. Os jogadores entram pela porta. Ver `GameServer.TorneioDoCellTeste.cs`.
		// (Aqui no meio, entre duas linhas velhas, e nao no fim: o fim e onde todo agente acrescenta a sua, e a fusao dava conflito.)
		if (Array.IndexOf(args, "--torneiocellteste") >= 0) RodarBancadaDoTorneioDoCell(porta);
		// `--cargateste`: (2026-11-23, o pedido 243) A BANCADA DE CARGA -- o servidor dedicado com o mundo povoado e trinta clientes de verdade
		// andando: o custo do tique bloco a bloco, a gravacao periodica em fila, a conta da senha fora da thread do jogo e a reciclagem de uma
		// vaga com a pasta de contas cheia. Aqui ela so se LIGA; quem a anda e o `_Process`, um passo por quadro. Ver
		// `GameServer.CargaTeste.cs`. (Aqui no meio, entre duas linhas velhas, e nao no fim.)
		if (Array.IndexOf(args, "--cargateste") >= 0) AbrirABancadaDeCarga(porta);
		// `--niveisteste`: (adendo 18) as skills que nao subiam de nivel -- a Ki Effusion, o Spirit Gun e o Fist, a Rapid
		// Movement, a lamina/espada/escudo de Ki, o Full Power e o gigante. O jogador entra pela porta. Ver `GameServer.NiveisQueNaoSubiamTeste.cs`.
		if (Array.IndexOf(args, "--niveisteste") >= 0) RodarBancadaDosNiveis(porta);
		// `--ascensaoteste`: (2026-10-23) a Ascensao das racas sem transformacao -- quem ascende (a regra do catalogo contra a lista do
		// dono), a rampa pelos degraus do Saiyajin, os jogadores e o NPC, a forma absoluta que toma o lugar, os marcos e o fio. Os jogadores
		// entram pela porta. Ver `GameServer.AscensaoTeste.cs`. (Aqui no meio, entre duas linhas velhas, e nao no fim.)
		if (Array.IndexOf(args, "--ascensaoteste") >= 0) RodarBancadaDaAscensao(porta);
		// `--espacovooteste`: (2026-10-20) no espaco so se anda voando -- a pe o corpo fica parado (o jogador e a IA), voando anda; ao leme a
		// nave anda; o colo e o golpe ainda levam; quem rompe a atmosfera voando chega voando. O jogador entra pela porta. Ver
		// `GameServer.EspacoSoVoandoTeste.cs`.
		if (Array.IndexOf(args, "--espacovooteste") >= 0) RodarBancadaDoEspacoSoVoando(porta);
		// `--subzonasteste`: (2026-10-21) as sub-zonas sao o planeta delas -- o Lookout e as cavernas com a hora, a lua, o clima e o fim do mundo
		// do planeta (o castelo do Rei Vegeta, o de Vegeta), a subida pro espaco pelo Lookout, a caverna e a Sala do Tempo que recusam, e a lista
		// de chefes de saga no mundo. Os jogadores entram pela porta. Ver `GameServer.SubZonasTeste.cs`.
		if (Array.IndexOf(args, "--subzonasteste") >= 0) RodarBancadaDasSubZonas(porta);
		// `--patriarcateste`: (2026-10-19) o Grande Patriarca de Namek -- o molde e o plano, o nascimento perto do berco, a folha dele, a
		// vida diaria que nao sai do lugar, o menu E e a conversa que desperta o potencial. O jogador entra pela porta. Ver
		// `GameServer.PatriarcaTeste.cs`.
		if (Array.IndexOf(args, "--patriarcateste") >= 0) RodarBancadaDoPatriarca(porta);
		// `--potarateste`: (2026-10-23) o par de brincos Potara que o Kaioshin da -- o par que chega com o cargo, o "Dar ao alvo marcado", quem
		// recebe que fica com ele, o um par por dia do cargo, a fusao que o gasta, o um par uma fusao e a roupa potara fora do guarda-roupa. Os
		// jogadores entram pela porta. Ver `GameServer.ParDePotaraTeste.cs`. (Aqui no meio, entre duas linhas velhas, e nao no fim.)
		if (Array.IndexOf(args, "--potarateste") >= 0) RodarBancadaDoParDePotara(porta);
		// `--servicosteste`: (2026-10-19) os servicos do Outro Mundo -- os doadores, so os mortos, a entrega e a rede, a recarga, o lugar do
		// treino e da meditacao, o nocaute, o prazo e o revive, o cartao e o save. O jogador entra pela porta. Ver `GameServer.ServicosTeste.cs`.
		if (Array.IndexOf(args, "--servicosteste") >= 0) RodarBancadaDosServicos(porta);
		// (2026-12-14, o pedido 377) Do pedido ao fim da quest, o pacote que acende e apaga o painel.
		if (Array.IndexOf(args, "--queststeste") >= 0) RodarBancadaDasQuests(porta);
		// `--filhosteste`: (adendo 42) os filhos -- o amor correspondido, o pedido e o "sim", a fila dos bebes e o parto pela criacao. Os
		// pais e o filho entram pela porta. Ver `GameServer.FilhosTeste.cs`.
		if (Array.IndexOf(args, "--filhosteste") >= 0) RodarBancadaDosFilhos(porta);
		// `--telacinzateste`: (2026-10-23) a tela cinza da criacao, do lado do servidor -- o sorteio velho "Icer" da conta que vira Frost
		// Demon e nasce, e a excecao na criacao que responde com uma recusa (e nao responde a quem ja entrou). Os jogadores entram pela
		// porta. Ver `GameServer.TelaCinzaTeste.cs`.
		if (Array.IndexOf(args, "--telacinzateste") >= 0) RodarBancadaDaTelaCinza(porta);
		// `--loginteste`: (2026-11-23, o pedido 244) a porta do login -- duas grafias que abrem o mesmo arquivo de conta nao entram ao mesmo
		// tempo, e a conta de arquivo ilegivel e recusada sem ser gravada por cima. Os jogadores entram pela porta. Ver
		// `GameServer.LoginTeste.cs`. (Aqui no meio, entre duas linhas velhas, e nao no fim.)
		if (Array.IndexOf(args, "--loginteste") >= 0) RodarBancadaDoLogin(porta);
		// `--comandosteste`: (2026-11-26, o pedido 257) os comandos de admin do chat -- a tabela (todo comando de admin do servidor tem
		// linha), a leitura da linha e o completar, e o aviso que so os OUTROS admins leem. Os jogadores entram pela porta. Ver
		// `GameServer.ComandosTeste.cs`. (Aqui no meio, entre duas linhas velhas, e nao no fim.)
		if (Array.IndexOf(args, "--comandosteste") >= 0) RodarBancadaDosComandos(porta);
		// `--ferramentasteste`: (2026-11-26, o pedido 257) as ferramentas de teste do admin -- ler e escrever a ficha, o zeni, os itens, os
		// lugares, o modo deus, os NPCs, a hora do ceu e os mortos, cada uma com as recusas dela, o que o ALVO le e o aviso da outra
		// admin. Os jogadores entram pela porta. Ver `GameServer.FerramentasTeste.cs`. (Aqui no meio, entre duas linhas velhas.)
		if (Array.IndexOf(args, "--ferramentasteste") >= 0) RodarBancadaDasFerramentas(porta);
		// `--esferamochilateste`: (2026-10-19) as Esferas do Dragao na mochila -- o slot com o sprite do chao, largar uma, a caverna e o
		// Lookout que sao do planeta, as portas que recusam quem carrega e a invocacao que as tira da mochila. O jogador entra pela porta.
		// Ver `GameServer.EsferasNaMochilaTeste.cs`.
		if (Array.IndexOf(args, "--esferamochilateste") >= 0) RodarBancadaDasEsferasNaMochila(porta);
		// `--tuffleteste`: (2026-10-18) o Neo Tuffle -- o laboratorio do Tsufurujin, a conversao, a posse de um jogador nocauteado e a expulsao
		// quando o corpo cai. Os jogadores entram pela porta. Ver `GameServer.TuffleTeste.cs`.
		if (Array.IndexOf(args, "--tuffleteste") >= 0) RodarBancadaDoTuffle(porta);
		// `--babiditeste`: (2026-11-13, o pedido 232) A SAGA MAJIN MELHORADA -- a nave do Babidi no aviso dos 7 dias (obra de cenario que nao quebra
		// nem se leva), o Pui Pui e o Dabura saindo dela um de cada vez, o Boo que desperta ali pela queda do Dabura, o Babidi atras do Fat Boo
		// (nada o atinge) e a morte dele na divisao, o reinicio e o save de antes do pedido. O jogador entra pela porta. Ver
		// `GameServer.SagaDoBabidiTeste.cs`. (Aqui no meio, e nao no fim: o fim e de todo mundo.)
		if (Array.IndexOf(args, "--babiditeste") >= 0) RodarBancadaDaSagaDoBabidi(porta);
		// `--aprendizteste`: (2026-10-19) o APRENDIZ DE KAIOSHIN -- o convite pelo cartao, a arvore que abre, o kit que a reconciliacao nao
		// apaga, os tres por Kaioshin, a queda com o mestre fora do trono e a formatura, a devolucao dos Marcos, o dispensar e o admin.
		// Os jogadores entram pela porta. Ver `GameServer.AprendizTeste.cs`.
		if (Array.IndexOf(args, "--aprendizteste") >= 0) RodarBancadaDoAprendiz(porta);
		// `--recicladoteste`: (2026-10-19) quem sai da vaga (apagado, reencarnado) sai da aba People de todo mundo, e a varredura do boot. Os
		// jogadores entram pela porta, numa pasta de saves temporaria. Ver `GameServer.RecicladoTeste.cs`.
		if (Array.IndexOf(args, "--recicladoteste") >= 0) RodarBancadaDoReciclado(porta);
		// `--juizteste`: (2026-10-19) o King Yemma vai e volta do Outro Mundo -- a ida, o revive la dentro, a volta exata, o carimbo, as
		// portas. Corpos forjados. Ver `GameServer.JuizTeste.cs`.
		if (Array.IndexOf(args, "--juizteste") >= 0) RodarBancadaDoJuiz();
		// `--ritualkaiteste`: (2026-10-23) o Ritual Mistico do Velho Kaiohshin e o Potential Unleashed -- o nome, o kit sem o Mistico, a
		// migracao, a oferta no cartao, a trava dos dois, o fim, o dia e o que quebra o ritual. Corpos forjados. Ver
		// `GameServer.RitualDoKaioshinTeste.cs`.
		if (Array.IndexOf(args, "--ritualkaiteste") >= 0) RodarBancadaDoRitualDoKaioshin();
		// `--cargolivreteste`: (2026-10-19) os cargos sem admin -- os onze que o dono abriu (os sete do espaco e os Anciaos de Namek), a
		// reivindicacao de producao, o trono de Vegeta condenado, as frases do trono vago que cabem no fio e o trono de quem sumiu ha 7
		// dias. Corpos forjados. Ver `GameServer.CargoLivreTeste.cs`.
		if (Array.IndexOf(args, "--cargolivreteste") >= 0) RodarBancadaDosCargosSemAdmin();
		// `--provacargoteste`: (2026-10-19) a PROVA DO ESPIRITO DO CARGO -- o Reivindicar que ergue o espirito, a caca, o cravo, a vitoria,
		// o intruso, a vergonha, a fuga, a trava, o morto do Outro Mundo, a campanha do Presidente e a saida no meio. O jogador entra pela
		// porta. Ver `GameServer.ProvaCargoTeste.cs`.
		if (Array.IndexOf(args, "--provacargoteste") >= 0) RodarBancadaDaProvaDoCargo(porta);
		// `--calendarioteste`: (2026-10-17) o calendario e a idade que anda com ele -- a data, o dia e o mes que viram, os meses de quem esta
		// no jogo e de quem volta, a velhice, a Sala do Tempo por cima. O jogador entra pela porta. Ver `GameServer.CalendarioTeste.cs`.
		if (Array.IndexOf(args, "--calendarioteste") >= 0) RodarBancadaDoCalendario(porta);
		// `--idadeteste`: (2026-12-02, o pedido 281) o RELOGIO DA IDADE -- 1 ano a cada 6 h de relogio de verdade desde a criacao, tambem fora do
		// jogo; o calendario que nao envelhece mais ninguem; quem nao envelhece; a Sala do Tempo por cima; a juventude e os outros escritores
		// da idade. O jogador entra pela porta. Ver `GameServer.IdadeTeste.cs`.
		if (Array.IndexOf(args, "--idadeteste") >= 0) RodarBancadaDaIdade(porta);
		// `--velhiceteste`: (2026-12-02, o pedido 281) O QUE A IDADE FAZ -- o cabelo branco no pacote, os ganhos e o Ki depois do auge, o peso
		// do lifespan no poder, o sorteio de hora em hora, a morte sem volta no Enma, o morto sem os debuffs, as copias. O jogador entra pela
		// porta. Ver `GameServer.VelhiceTeste.cs`.
		if (Array.IndexOf(args, "--velhiceteste") >= 0) RodarBancadaDaVelhice(porta);
		// `--idadecopiasteste`: (2026-12-02, o pedido 281) A IDADE NOS CORPOS QUE NASCEM DE OUTRO -- o reflexo da Mente, o clone, a copia do
		// Split Form, a simulacao, o guardiao do Majin, o companheiro, o espirito do cargo e o NPC sorteado: a idade que cada um leva e o
		// peso do lifespan contado uma vez so. O jogador entra pela porta. Ver `GameServer.IdadeDasCopiasTeste.cs`.
		if (Array.IndexOf(args, "--idadecopiasteste") >= 0) RodarBancadaDasCopiasDaIdade(porta);
		// `--tamanhoteste`: (2026-12-23, o pedido 482) O TAMANHO DO CORPO -- a idade de adulto de cada raca, o pequeno da crianca, o grande da forma
		// inchada, a volta, as copias, o save de antes. Um jogador entra pela porta. Ver `GameServer.TamanhoTeste.cs`.
		if (Array.IndexOf(args, "--tamanhoteste") >= 0) RodarBancadaDoTamanho(porta);
		// `--corpoeposseteste`: (2026-12-24, o pedido 483) O CORPO QUE SE LARGA, SE TROCA E SE GRAVA -- o Ki Shield e o save, a fusao que acaba com quem
		// controla em transe ou no leme, a posse do Neo Tuffle na mente, na fusao Namekuseijin, invisivel, no karma e na volta do disco. Dois jogadores
		// entram pela porta. Ver `GameServer.CorpoEPosseTeste.cs`.
		if (Array.IndexOf(args, "--corpoeposseteste") >= 0) RodarBancadaDoCorpoEPosse(porta);
		// `--nomevistoteste`: (2026-12-24, o pedido 484) A ESPIA -- todo verbo e toda tecnica com um dos dois num corpo tomado, fundido ou disfarcado, e um
		// cliente de verdade procurando o nome dele em cada pacote. Ver `GameServer.NomeVistoTeste.cs`.
		if (Array.IndexOf(args, "--nomevistoteste") >= 0) RodarBancadaDoNomeVisto(porta);
		// `--formasteclasteste`: (2026-10-23) o C duplo de quem tem ki divino (o botao das formas mortais/divinas, gravado) e a tecla de forma
		// que vai direto (a divina ja usada; a com 50% de maestria nela). O jogador entra pela porta. Ver `GameServer.FormasTeclasTeste.cs`.
		if (Array.IndexOf(args, "--formasteclasteste") >= 0) RodarBancadaDasTeclasDeForma(porta);
		// `--feraescadateste`: (2026-12-06, o pedido 301) a fera e a escada -- de macaco gigante o C duplo, a tecla de forma, o pedido do cerebro,
		// o `DirectSSJ` e o degrau de roteiro nao poem a forma por cima da fera; a Forma Gigante e a ficha de quem sai do jogo de macaco nao
		// ficam com numero da fera. O jogador entra pela porta. Ver `GameServer.FeraEscadaTeste.cs`.
		if (Array.IndexOf(args, "--feraescadateste") >= 0) RodarBancadaDaFeraEDaEscada(porta);
		// `--traducaoteste`: (2026-12-06, o pedido 303) O INGLES DAS FRASES DO SERVIDOR -- o dono: *"Tem varios textos q mesmo botando o jogo
		// em ingles ainda fica em portugues"*. Cada frase consertada acha a sua linha no dicionario do disco (o portugues tirado da fonte de
		// producao), e as frases montadas saem inteiras. Corpos forjados, sem porta. Ver `GameServer.TraducaoTeste.cs`.
		if (Array.IndexOf(args, "--traducaoteste") >= 0) RodarBancadaDaTraducao();
		// `--sonoteste`: (2026-10-18) o Sleep do Majin -- o catalogo (a skill no lugar da `Regenerate`, so na arvore dele), a troca no login, os 5 s
		// inteiros e cada coisa que acorda, com a recarga de 1 min. O jogador entra pela porta. Ver `GameServer.SonoTeste.cs`.
		if (Array.IndexOf(args, "--sonoteste") >= 0) RodarBancadaDoSono(porta);
		// `--supermajinteste`: (2026-10-23) o Super Majin do Majin que nao e Corrupted -- a linha, a trava da maestria pelo BP base (6x, 10x,
		// 16x), a lentidao, o "nada desce" e o NPC. Corpos forjados. Ver `GameServer.SuperMajinTeste.cs`.
		if (Array.IndexOf(args, "--supermajinteste") >= 0) RodarBancadaDoSuperMajin();
		// `--chefesteste`: (2026-10-18) os chefes e os dois nerfs -- o cuspe acido e o Spirit Gun, o Death Beam do Freeza numa luta, a forma do
		// chefe no disco e o reinicio, o Cell que volta do alem, o vilao do Inferno, o marco batido e a auditoria do boot. O jogador entra pela
		// porta. Ver `GameServer.ChefesTeste.cs`.
		if (Array.IndexOf(args, "--chefesteste") >= 0) RodarBancadaDosChefes(porta);
		// `--saiyajinteste`: (2026-11-01, o pedido 210) a SAGA SAIYAJIN -- a ordem do anime, o marco de quem esta na Terra, a space pod com a
		// cratera, a queda do Raditz que avisa os 7 dias, Nappa e Vegeta em pods separadas, o Vegeta que so observa e Namek que espera. O
		// jogador entra pela porta. Ver `GameServer.SagaSaiyajinTeste.cs`.
		if (Array.IndexOf(args, "--saiyajinteste") >= 0) RodarBancadaDaSagaSaiyajin(porta);
		// `--ginyuteste`: (2026-11-05, o pedido 230) O CUI E AS FORCAS GINYU NA SAGA DO FREEZA -- o marco de 20 mil contado na Terra, os 7 dias,
		// o Cui com o exercito, a queda dele que chama as Forcas Ginyu, as cinco pods lado a lado, um de cada vez, as folhas e a armadura, o Jeice
		// vermelho, o Recoome maior, o Burter veloz, o Freeza que aparece depois e a tropa em todas as etapas. O jogador entra pela porta. Ver
		// `GameServer.SagaGinyuTeste.cs`.
		if (Array.IndexOf(args, "--ginyuteste") >= 0) RodarBancadaDasForcasGinyu(porta);
		// `--tempoteste`: (2026-11-05, o pedido 230g) O TEMPO PARADO DO GULDO -- o planeta parado por 3 s, so ele anda, nada mais (o jogador, o
		// NPC, o tiro), o outro planeta segue, e 10 s sem folego. O jogador entra pela porta. Ver `GameServer.TempoParadoTeste.cs`.
		if (Array.IndexOf(args, "--tempoteste") >= 0) RodarBancadaDoTempoParado(porta);
		// `--buuteste`: (2026-11-01, o pedido 218) o MAJIN BOO -- o gordo neutro, a divisao, o Super Boo que nocauteia e absorve com uma imagem
		// so, o Kid com a esfera rosa e a fuga pro Ceu, e a morte que nao e o fim. O jogador entra pela porta. Ver `GameServer.SagaDoBuuTeste.cs`.
		if (Array.IndexOf(args, "--buuteste") >= 0) RodarBancadaDoBoo(porta);
		// `--gosmateste`: (2026-11-01, o pedido 219) a GOSMA DO MAJIN -- larga e recolhe, o preco, a caca, o grude e quem se solta, o engolido
		// que voa pro Majin e a absorcao ao encostar, a zona que a desfaz, o golpe que a desfaz, e o Super Boo. Ver `GameServer.GosmaTeste.cs`.
		if (Array.IndexOf(args, "--gosmateste") >= 0) RodarBancadaDaGosma(porta);
		// `--campeaoteste`: (2026-10-26) o CAMPEAO DO MUNDO ANTERIOR -- a limpeza que o guarda, os 50% que o acordam na Terra, o reinicio, a
		// derrota com o premio e a vez unica, a limpeza seguinte e o verbo do admin. Numa pasta de saves temporaria; os jogadores entram pela
		// porta. Ver `GameServer.CampeaoDoWipeTeste.cs`.
		if (Array.IndexOf(args, "--campeaoteste") >= 0) RodarBancadaDoCampeao(porta);
		// `--pesosteste`: (2026-10-18) os pesos com estado no id (dois pesos, dois itens; o que cai e o que se pega e o mesmo peso; a migracao do
		// save de antes) e a maestria de gravidade que o peso travava. O jogador entra pela porta. Ver `GameServer.PesosTeste.cs`.
		if (Array.IndexOf(args, "--pesosteste") >= 0) RodarBancadaDosPesos(porta);
		// `--gravmetateste`: (2026-10-23) o morto que sente o peso e a gravidade, a aclimatacao com teto de +25% e o peso acima de 8x o limite do
		// corpo que nao treina. O jogador entra pela porta. Ver `GameServer.GravMetaTeste.cs`. (Aqui no meio, e nao no fim: o fim e de todo mundo.)
		if (Array.IndexOf(args, "--gravmetateste") >= 0) RodarBancadaGravMeta(porta);
		// `--lemeteste`: (2026-10-19) o casco isola quem pilota -- a gravidade, a lua, o ar, os golpes de fora, e nenhum poder ao leme. O
		// jogador entra pela porta. Ver `GameServer.LemeTeste.cs`.
		if (Array.IndexOf(args, "--lemeteste") >= 0) RodarBancadaDoLeme(porta);
	}

	/// <summary>
	/// A copia da versao que o EXPORT usa (`application/config/version`, no `project.godot`), e se ela bate com
	/// <paramref name="doCore"/> -- a do `Core/Versao.cs`. As duas pontas sao Godot, entao a pergunta se faz em
	/// runtime: no servidor ao subir, e na bancada (que tambem pergunta por uma versao que o projeto NAO tem).
	/// </summary>
	internal static (string DoProjeto, bool Bate) VersaoDoProjeto(string doCore)
	{
		string doProjeto = ProjectSettings.GetSetting("application/config/version", "").AsString();
		return (doProjeto, doProjeto == doCore);
	}
}
