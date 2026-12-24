using Godot;
using Jandirus.Core.Forms;
using Jandirus.Core.Verbos;
using Jandirus.Core.World;
using Jandirus.Net;
using LiteNetLib;
using LiteNetLib.Utils;

namespace Jandirus.Server;

/// <summary>
/// ADMINISTRACAO: quem pode, e o que pode.
///
/// ============================ AS DUAS PORTAS DE ENTRADA ============================
/// 1. O ANFITRIAO. Quem clicou em "Hospedar partida" entra administrador -- e SO ele. O dono
///    (2026-10-11): "faca o adm ser so pra quem clicou em hospedar". Quem o reconhece e uma prova
///    sorteada a cada hospedagem e entregue por dentro do processo, e nao o endereco da conexao
///    (era: "mesmo IP = mesma maquina = host", e atras de um tunel todo jogador chega como
///    127.0.0.1). Ver `GameServer.Anfitriao.cs`. Num servidor dedicado nao ha anfitriao: o primeiro
///    admin vem do `--admin <conta>` de quem liga o servidor.
///
/// 2. A CONTA MARCADA. Um admin pode promover OUTRA pessoa, e a marca fica no arquivo da conta
///    dela (<see cref="AccountSave.Admin"/>), do lado do hash da senha. E o modelo do original,
///    que amarrava admin ao `ckey` e nao ao mob (`Admin_Check.dm`).
/// ===================================================================================
///
/// ============================ O DEFEITO QUE ISTO CONSERTA ============================
/// O bit ja era aceso no login... e apagado doze linhas depois. `AplicarPoderes` refaz
/// `pl.Poderes` do zero a partir das skills, e o login chamava-o DEPOIS de marcar o host. O host
/// entrava admin e deixava de ser admin no mesmo instante -- a aba nunca aparecia, e nenhum log
/// acusava nada, porque as duas linhas estavam certas separadamente.
///
/// E o mesmo tombo que este projeto ja levou varias vezes: escrever a regra e LIGAR a regra sao
/// dois trabalhos. Aqui a marca mora em <see cref="ServerPlayer.PoderesConcedidos"/>, que o
/// recalculo nao varre.
/// =====================================================================================
///
/// PERMISSAO E CONFERIDA AQUI, e nao no cliente. O menu esconde a aba de quem nao e admin porque
/// mostrar seria confuso -- mas esconder botao nunca foi permissao.
/// </summary>
public sealed partial class GameServer
{
	private static bool EhAdmin(ServerPlayer pl) => (pl.Poderes & Protocol.Poder.Admin) != 0;

	// =====================================================================
	// O RASTRO
	// =====================================================================
	/// <summary>
	/// O QUE UM ADMIN FEZ, gravado em disco (`admin.log`, ao lado das contas).
	///
	/// ============================ POR QUE UM ARQUIVO E NAO SO O CONSOLE ============================
	/// Banir, matar e expulsar sao coisas que alguem vai contestar depois -- e o console do servidor
	/// some quando a janela fecha. O original tinha um sistema de logs inteiro (`Modules/Admin/logs.dm`,
	/// com o verb "All Logs"); aqui nao ha esse sistema, e o mais barato que resolve o problema real e
	/// uma linha por acao num arquivo de texto.
	///
	/// Sem isto, os verbs mais pesados desta aba nao deixam rastro NENHUM -- e um poder sem rastro e
	/// um poder em que ninguem confia, inclusive quem o tem.
	/// ==============================================================================================
	/// </summary>
	private void Registrar(ServerPlayer adm, string oque)
	{
		string linha = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {adm.Name} ({adm.Conta})  {oque}";
		GD.Print("[admin] " + linha);
		if (_store == null) return;
		try
		{
			Directory.CreateDirectory(_store.Pasta);
			// `System.Environment` escrito por extenso: `Godot.Environment` (o node de pos-processamento)
			// esta no escopo e o nome cru fica ambiguo.
			File.AppendAllText(Path.Combine(_store.Pasta, "admin.log"), linha + System.Environment.NewLine);
		}
		catch (Exception e)
		{
			// LOG QUE FALHA NAO PODE DERRUBAR A ACAO. Disco cheio, arquivo aberto noutro programa:
			// nada disso pode impedir um admin de banir alguem.
			GD.PushWarning($"[server] nao consegui gravar o admin.log: {e.Message}");
		}
	}

	/// <summary>
	/// Decide os poderes CONCEDIDOS de quem esta entrando. Chamado no login, antes do
	/// <c>AplicarPoderes</c> -- que agora soma este campo em vez de apaga-lo.
	/// </summary>
	private void ConcederPoderes(ServerPlayer pl, NetPeer peer, AccountSave acc)
	{
		// O ADMIN AUTOMATICO E SO DA CONEXAO DE QUEM HOSPEDA -- a que provou, no aperto de mao, ser a do cliente
		// do mesmo processo. Nenhum endereco da admin a ninguem. Ver `EhHost` (GameServer.Anfitriao.cs).
		if (EhHost(peer))
		{
			pl.PoderesConcedidos |= Protocol.Poder.Admin;
			GD.Print($"[server] {pl.Name} e quem hospeda esta partida: entra como ADMIN");
		}
		else if (acc.Admin)
		{
			pl.PoderesConcedidos |= Protocol.Poder.Admin;
			GD.Print($"[server] {pl.Name} entra como ADMIN (conta '{acc.Conta}' promovida)");
		}

		// O MUTE TAMBEM VEM DO DISCO. Sem esta linha, sair e voltar desfazia a punicao.
		CarregarMute(pl, acc);
	}

	// =====================================================================
	// MUTE -- o `Mutes` do original (Admin.dm:459-472)
	// =====================================================================
	/// <summary>
	/// Contas caladas AGORA ONLINE -- o cache. A verdade mora em <see cref="AccountSave.Calada"/>,
	/// no disco.
	///
	/// Por CONTA e nao por personagem: trocar de slot nao pode desfazer a punicao, que era o buraco
	/// obvio do "mute no mob". O original ja fazia por `ckey` pela mesma razao.
	///
	/// O CONJUNTO SOZINHO NAO BASTAVA: ele morria com o processo, e no fluxo "Hospedar" o processo
	/// morre toda vez que o dono fecha o jogo. Bastava esperar o servidor reiniciar pra voltar a
	/// falar -- sem log, sem aviso, sem nada.
	/// </summary>
	private readonly HashSet<string> _calados = new(StringComparer.OrdinalIgnoreCase);

	public bool EstaCalado(ServerPlayer pl) => pl.Conta.Length > 0 && _calados.Contains(pl.Conta);

	/// <summary>Chamado no login: traz a marca do disco pro cache desta sessao.</summary>
	private void CarregarMute(ServerPlayer pl, AccountSave acc)
	{
		if (acc.Calada) _calados.Add(acc.Conta);
		else _calados.Remove(acc.Conta);
	}

	// =====================================================================
	// AS COPIAS VIVAS DE UMA CONTA
	// =====================================================================
	/// <summary>
	/// APLICA UMA MUDANCA EM TODA COPIA VIVA de uma conta -- e sao DUAS colecoes, nao uma.
	///
	/// ============================ O DEFEITO QUE ISTO MATA ============================
	/// Uma `AccountSave` viva pode estar em dois lugares: em `_logados` (passou pela senha, esta
	/// escolhendo personagem) ou em `_contas` (ja entrou no mundo). O objeto MIGRA de um pro outro
	/// dentro do `Entrar`.
	///
	/// Promover/banir carrega uma copia NOVA do disco, grava, e sincronizava so `_contas`. Quem
	/// estivesse na tela de selecao ficava com a copia velha -- e o `Persistir` seguinte regravava
	/// o arquivo A PARTIR DELA, desfazendo em silencio o que o admin acabara de fazer. A promocao
	/// sumia do disco; o banimento tambem.
	///
	/// Um metodo so pras duas colecoes porque toda marca futura na conta cai na mesma armadilha.
	/// =================================================================================
	/// </summary>
	private void EmTodaCopiaViva(string conta, Action<AccountSave> aplicar)
	{
		foreach (AccountSave viva in _contas.Values.Concat(_logados.Values))
			if (string.Equals(viva.Conta, conta, StringComparison.OrdinalIgnoreCase)) aplicar(viva);
	}

	/// <summary>Os peers presos na tela de selecao com esta conta -- eles nao tem `ServerPlayer`.</summary>
	private List<NetPeer> PeersNaSelecao(string conta) =>
		[.. _logados.Where(kv => string.Equals(kv.Value.Conta, conta, StringComparison.OrdinalIgnoreCase))
				   .Select(kv => kv.Key)];

	// =====================================================================
	// O PAINEL DE CONTAS -- e o que o dono pediu: "permita o adm dar administrador
	// a um dos perfis criados no server"
	// =====================================================================
	/// <summary>
	/// A LISTA DE CONTAS DO SERVIDOR, pro painel de admin.
	///
	/// Inclui QUEM ESTA OFFLINE, que e o caso normal: o dono do servidor promove um amigo que
	/// jogou ontem. Uma lista so dos online transformaria "promover" em "estar os dois na tela ao
	/// mesmo tempo".
	///
	/// A SENHA NAO VIAJA -- nem o sal, nem o hash. So sai o que o painel desenha: nome da conta,
	/// os personagens dela, e as duas marcas (admin, banida).
	/// </summary>
	/// <summary>
	/// QUEM ESTA ONLINE, com id e zona -- a lista de que o painel de admin se veste quando um verb de alvo
	/// e apertado sem alvo. So jogadores (`Jogadores`): NPC nao e alvo de verb de admin.
	/// </summary>
	private void MandarOnline(ServerPlayer pl)
	{
		if (!EhAdmin(pl)) return;
		List<ServerPlayer> gente = Jogadores.ToList();

		var w = Protocol.Begin(Protocol.S2C.Online);
		w.Put((ushort)Math.Min(gente.Count, ushort.MaxValue));
		foreach (ServerPlayer o in gente.Take(ushort.MaxValue))
		{
			w.Put(o.Id);
			w.Put(o.Name);
			w.Put(o.Zone.Name ?? "");
		}
		pl.Peer?.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
	}

	private void MandarContas(ServerPlayer pl)
	{
		if (!EhAdmin(pl)) return;
		pl.Peer?.Send(PacoteDeContas(), Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
	}

	/// <summary>
	/// O PACOTE DA LISTA DE CONTAS (`S2C.Contas`), separado do envio pra bancada ler o que vai pro fio (`--loginteste`).
	///
	/// (2026-11-24, o pedido 246) OS ARQUIVOS DE CONTA QUE NAO ABREM VAO NO FIM, e so quando ha algum: quantos, e de cada um o nome do
	/// arquivo (sem o `.json`) e se o dono esta no mundo. Antes a lista so os deixava de fora, e o painel mostrava um servidor sem a
	/// conta. DEPOIS da lista, e nao no meio dela, porque o cliente de antes le as contas na forma de sempre e para: o que sobra ele nao
	/// le. O MOTIVO NAO VIAJA -- ele traz a pasta de saves da maquina, e fica no log do servidor (`ContasDaLista`).
	/// </summary>
	internal NetDataWriter PacoteDeContas()
	{
		List<AccountSave> contas = ContasDaLista("o painel de admin listou as contas", out List<IlegivelNaLista> ilegiveis);

		var w = Protocol.Begin(Protocol.S2C.Contas);
		w.Put((ushort)Math.Min(contas.Count, ushort.MaxValue));
		foreach (AccountSave a in contas.Take(ushort.MaxValue))
		{
			bool online = _players.Values.Any(
				p => string.Equals(p.Conta, a.Conta, StringComparison.OrdinalIgnoreCase));
			w.Put(a.Conta);
			w.Put(a.Admin);
			w.Put(a.Banida);
			w.Put(online);
			// CORTADO NO TAMANHO DO PACOTE. Tres personagens de nome longo passam de 160 bytes, e o
			// leitor (`GetString(160)`) devolve VAZIO -- nao truncado, VAZIO -- pra string maior que
			// o limite. Cortar aqui e a diferenca entre "Goku (Saiyan), Gohan (S..." e uma linha em
			// branco onde deviam estar os personagens da conta.
			string personagens = string.Join(", ", a.Slots.Where(s => s != null).Select(s => $"{s!.Nome} ({s.Raca})"));
			w.Put(personagens.Length <= 156 ? personagens : personagens[..156] + "...");
			w.Put(a.ProximaClasseRara);   // (2026-10-16) a garantia de classe rara pendente -- o painel a mostra e alterna
		}
		if (ilegiveis.Count > 0)
		{
			w.Put((ushort)Math.Min(ilegiveis.Count, ushort.MaxValue));
			foreach (IlegivelNaLista i in ilegiveis.Take(ushort.MaxValue))
			{
				// CORTADO NO TAMANHO DO PACOTE, como os personagens acima: o leitor (`GetString(48)`) devolve VAZIO pro nome maior que o
				// limite, e o arquivo de conta posto a mao na pasta pode ter um nome comprido (o que nasce de um login nao passa de 24
				// letras: e o teto com que o servidor le o nome no pacote do login). O corte nao parte letra nenhuma no meio: o nome
				// de arquivo de conta so tem letra, digito e '_', cada um inteiro numa posicao (`AccountStore.AlgumaContaAbre`).
				w.Put(i.Arquivo.Length <= 48 ? i.Arquivo : i.Arquivo[..45] + "...");
				w.Put(i.NoMundo);
			}
		}
		return w;
	}

	/// <summary>
	/// Acha a conta que o admin digitou, ou explica por que nao deu.
	///
	/// RECUSA EMPATE. Nome de personagem nao e unico -- a criacao so confere contra quem esta
	/// online --, entao "promova o Goku" pode casar com duas contas. Escolher a primeira em ordem
	/// alfabetica seria dar admin a quem chegou primeiro no alfabeto; e, de proposito, seria um
	/// roubo barato: bastaria criar uma conta com um personagem homonimo e esperar.
	/// </summary>
	private AccountSave? AcharConta(ServerPlayer adm, string quem) => AcharConta(quem, texto => Avisar(adm, texto));

	/// <summary>O MESMO, pra quem responde fora do jogo: o terminal do servidor dedicado diz no console (`GameServer.Terminal.cs`).</summary>
	private AccountSave? AcharConta(string quem, Action<string> avisar) => AcharConta(quem, avisar, out _);

	/// <summary>
	/// O MESMO, dizendo a quem chama se a recusa ja disse O QUE HA COM O ARQUIVO da conta: ele existe e nao abre (2026-11-24, o pedido
	/// 245), ou nao esta na pasta e a conta esta numa COPIA la (2026-11-25, o pedido 252). Nos dois casos quem chama nao emenda "a
	/// conta nasce no primeiro login" (o `admin` do terminal): o login da conta ilegivel e recusado, e o da conta de arquivo
	/// renomeado criaria uma conta nova e vazia com esse nome.
	///
	/// (2026-11-25, o pedido 252) O dono: *"Sim, avisar"*. A CONTA QUE ESTA NUMA COPIA E DITA, numa fala a mais por arquivo, depois da
	/// recusa (`AccountStore.CopiasSemAConta`). Medido na `--loginteste` (familia L8) com o defeito religado: com o arquivo da conta
	/// renomeado, o `admin` do terminal respondia "nao achei conta nem personagem" e "a conta nasce no primeiro login: peca pra pessoa
	/// entrar uma vez no servidor" -- o caminho pra nascer uma conta vazia com o nome da que esta guardada no arquivo ao lado. E o
	/// nome que e de um personagem de outra conta E TAMBEM casa com uma copia nao cai mais na outra conta: nada e feito, e a fala diz
	/// as duas coisas (ver o `AccountStore.Achar`). O comando continua sem mexer em arquivo nenhum -- quem renomeia de volta e o dono
	/// do servidor.
	/// </summary>
	private AccountSave? AcharConta(string quem, Action<string> avisar, out bool arquivoJaDito)
	{
		AccountSave? a = _store!.Achar(quem, out List<string> empate, out string? naoAbre, out List<AccountStore.CopiaSemAConta> copias);
		arquivoJaDito = naoAbre != null || copias.Count > 0;
		if (a != null) return a;
		if (naoAbre != null)
			DizerQueAContaNaoAbre(quem, naoAbre, avisar);
		else if (copias.Count > 0 && empate.Count > 0)
			avisar($"'{quem}' e o nome de personagem de {empate.Count} conta(s) ({string.Join(", ", empate)}), e a pasta de saves tem uma copia que"
				   + " tambem traz esse nome -- nada foi feito: use o nome da CONTA do personagem.");
		else if (empate.Count > 1)
			avisar($"'{quem}' e o nome de personagem de {empate.Count} contas ({string.Join(", ", empate)})"
				   + " -- use o nome da CONTA.");
		else
			avisar($"nao achei conta nem personagem chamado '{quem}'.");
		foreach (AccountStore.CopiaSemAConta c in copias) avisar(FraseDaCopia(c));
		return null;
	}

	/// <summary>
	/// (2026-11-25, o pedido 252) AS FRASES DAS COPIAS QUE TRAZEM ESTA CONTA, pras portas que nao passam pelo `AcharConta`: o `--admin`
	/// da linha de comando (`GameServer.Anfitriao.cs`) e o `calar` do painel num jogador que esta na tela (<see cref="AdminCalar"/>).
	/// As duas so procuram pelo nome da conta. Vazio quando nao ha copia assim.
	/// </summary>
	private List<string> FrasesDaCopiaSemAConta(string quem, bool porPersonagem) =>
		[.. (_store?.CopiasSemAConta(quem, porPersonagem) ?? []).Select(FraseDaCopia)];

	/// <summary>
	/// A frase de uma copia, com o fim que cabe AGORA: o da conta com alguem NO MUNDO, ou o da conta livre. Quem esta so na tela de
	/// selecao nao conta: a saida de la nao grava nada, e o arquivo nao volta.
	/// </summary>
	private string FraseDaCopia(AccountStore.CopiaSemAConta c) =>
		FraseDaCopiaSemAConta(c, ArquivoDeContaEmUso(AccountStore.NomeDeArquivo(c.Conta), soNoMundo: true));

	/// <summary>
	/// A FRASE DE UMA COPIA. Os tres nomes vem do DISCO (o do arquivo, e o da conta e o do personagem escritos dentro dele): perdem o
	/// caractere de controle e sao CORTADOS em 48 letras -- a frase vai tambem pro chat de quem apertou o painel, e acima de
	/// `Protocol.MaxFala` o cliente a recebe VAZIA.
	///
	/// O FIM DELA E O QUE FAZER, e muda com alguem NO MUNDO com a conta (entrou antes de o arquivo sair da pasta): o login dela e
	/// recusado enquanto ele estiver la -- nao nasce conta nova --, e a proxima gravacao (a periodica, ou a saida dele) recria o
	/// arquivo, a partir da copia viva.
	/// </summary>
	private static string FraseDaCopiaSemAConta(AccountStore.CopiaSemAConta c, bool noMundo)
	{
		static string Curto(string nome) => SemControle(nome.Length <= 48 ? nome : nome[..45] + "...");
		string oDela = Curto(AccountStore.NomeDeArquivo(c.Conta)) + ".json";
		return $"NA PASTA DE SAVES HA UMA COPIA: o arquivo {Curto(c.Arquivo)}.json traz dentro a conta '{Curto(c.Conta)}'"
			   + (c.Personagem.Length > 0 ? $", que tem um personagem chamado '{Curto(c.Personagem)}'" : "")
			   + $", e o arquivo dessa conta ({oDela}) NAO esta na pasta. "
			   + (noMundo ? $"A conta esta EM USO agora: a proxima gravacao dela recria o {oDela}."
						  : $"Renomeado pra {oDela} ele volta a ser a conta; ate la, entrar com o nome dela cria uma conta NOVA, vazia.");
	}

	/// <summary>
	/// (2026-11-24, o pedido 245) O QUE UM COMANDO DE ADMIN RESPONDE A CONTA CUJO ARQUIVO EXISTE E NAO ABRE -- no lugar do "nao achei
	/// conta" de antes, que mandava procurar o que nao esta perdido. A quem digitou vai o arquivo; o motivo vai so pro log do servidor,
	/// pela mesma linha do login: a mensagem de erro de leitura traz o caminho inteiro da pasta de saves na maquina (medido em
	/// 2026-11-24, com o arquivo aberto por outro programa), e quem aperta o painel pode nao ser o dono dela. Nada e gravado: quem
	/// conserta e o dono do servidor.
	/// </summary>
	/// <param name="desfecho">O fim da linha do log: o que nao foi feito, e o que acontece com o arquivo.</param>
	private void DizerQueAContaNaoAbre(string conta, string porque, Action<string> avisar,
									   string desfecho = "Nada foi mudado e o arquivo ficou como esta.")
	{
		AnotarAContaIlegivel("um comando de admin procurou uma conta", conta, porque, desfecho);
		avisar($"o arquivo da conta '{conta}' ({AccountStore.NomeDeArquivo(conta)}.json) existe e nao abre como conta -- nada foi mudado."
			   + " O motivo e o que fazer estao no log do servidor.");
	}

	/// <summary>Esta conta esta online com poder de admin AGORA? (inclui o host, que nao tem marca no disco)</summary>
	private bool EstaOnlineComoAdmin(string conta) =>
		_players.Values.Any(p => string.Equals(p.Conta, conta, StringComparison.OrdinalIgnoreCase) && EhAdmin(p));

	/// <summary>
	/// PROMOVE OU REBAIXA UMA CONTA. E o `Admin()`/`AdminDemote()` do original, com uma diferenca:
	/// la havia cinco niveis, aqui ha um. Cinco niveis existiam pra separar quem podia banir de
	/// quem podia mexer em balanceamento -- e os verbs de balanceamento nao foram portados.
	///
	/// O EFEITO E IMEDIATO PRA QUEM ESTA ONLINE: o bit entra em `PoderesConcedidos` e o proximo
	/// pacote de atributos leva a aba pro menu dela. Sem isso, promover exigiria "agora desloga e
	/// loga de novo", que e a marca de um sistema que nao ligou as pontas.
	/// </summary>
	private void AdminPromover(ServerPlayer adm, string quem, bool virar)
	{
		if (_store == null) { Avisar(adm, "este servidor nao guarda contas em disco."); return; }

		AccountSave? a = AcharConta(adm, quem);
		if (a == null) return;

		// NINGUEM SE REBAIXA SOZINHO se for o unico. Um servidor sem admin nenhum e um servidor em
		// que ninguem mais promove ninguem -- so mexendo no JSON com o jogo fechado.
		if (!virar && string.Equals(a.Conta, adm.Conta, StringComparison.OrdinalIgnoreCase)
			&& (_store.Todas().Count(c => c.Admin) <= 1))
		{
			Avisar(adm, "voce e o unico administrador com conta marcada -- promova alguem antes.");
			return;
		}

		MarcarAdmin(a, virar);

		Registrar(adm, $"{(virar ? "promoveu" : "rebaixou")} a conta '{a.Conta}'");
		Avisar(adm, $"conta '{a.Conta}' {(virar ? "agora e administradora" : "nao e mais administradora")}.");
		MandarContas(adm);
	}

	/// <summary>
	/// A MARCA DE ADMIN, GRAVADA E LIGADA: o disco, as copias vivas da conta e o bit de quem esta online com ela.
	///
	/// E o funil das duas portas que promovem com o servidor no ar: o painel de contas (<see cref="AdminPromover"/>)
	/// e o terminal do servidor dedicado (`GameServer.Terminal.cs`). As tres metades so valem juntas, e as duas
	/// ultimas ja faltaram sozinhas neste arquivo (os dois blocos abaixo) -- uma segunda copia delas no terminal
	/// seria a primeira a envelhecer.
	/// </summary>
	/// <returns>Quantos personagens online receberam (ou perderam) o bit na hora.</returns>
	private int MarcarAdmin(AccountSave a, bool virar)
	{
		a.Admin = virar;
		_store!.Gravar(a);

		// A conta em memoria do jogador e OUTRA instancia (carregada no login dele). Ver
		// `EmTodaCopiaViva`: sem atualizar as DUAS colecoes, o proximo save dele regravaria o
		// arquivo com a marca velha e desfaria isto sozinho.
		EmTodaCopiaViva(a.Conta, v => v.Admin = virar);

		// ============================ O BIT NAO ESPERA O PROXIMO TIQUE ============================
		// `AplicarPoderes` zera a assinatura pra o pacote de atributos sair "no proximo tique", e
		// era so isso que ligava a promocao a aba do menu do outro lado. O dono reportou o furo:
		// promover alguem online nao dava a aba a ele nem fechando e reabrindo o menu -- so depois
		// de relogar, que e o caminho do disco.
		//
		// Zerar assinatura e uma DICA ("da pra mandar"); mandar e outra coisa. Aqui o pacote sai na
		// hora, no mesmo lugar onde a decisao foi tomada, e a promocao deixa de depender de outro
		// laco lembrar dela.
		//
		// O CONTADOR EXISTE porque o modo de falhar deste laco e silencioso: se nenhum
		// `ServerPlayer` casar com a conta, a promocao grava em disco e some da sessao sem uma
		// linha sequer. Dizer "0 online" e a diferenca entre um bug visivel e um bug invisivel.
		int online = 0;
		foreach (ServerPlayer p in _players.Values.Where(
			p => string.Equals(p.Conta, a.Conta, StringComparison.OrdinalIgnoreCase)))
		{
			if (virar) p.PoderesConcedidos |= Protocol.Poder.Admin;
			else if (!EhHost(p.Peer)) p.PoderesConcedidos &= ~Protocol.Poder.Admin;   // o host nunca perde
			AplicarPoderes(p);
			MandarAtributos(p);
			Avisar(p, virar ? "voce recebeu poderes de administrador." : "seus poderes de administrador foram retirados.");
			online++;
		}

		GD.Print($"[server] conta '{a.Conta}' {(virar ? "promovida" : "rebaixada")}"
				 + $" -- {online} personagem(ns) online receberam o bit na hora");
		return online;
	}

	/// <summary>
	/// (2026-10-16) A CLASSE MAIS RARA NO PROXIMO PERSONAGEM DA CONTA -- o dono: *"adicione um verb pra adm q faz com q eu possa escolher
	/// uma conta ja feita no server, e o proximo personagem criado por essa conta vai garantidamente ser da classe mais rara dessa raça,
	/// no modo aleatorio a raça vem aleatoria mas sempre da classe mais rara, e no modo q escolhe a raça a classe tb vem a mais rara"*.
	///
	/// ALTERNA: o mesmo botao concede e cancela. Gravada na conta e na copia viva de quem esta logado (a de `MarcarAdmin`), e gasta no
	/// nascimento (`ClasseGarantida`). Conceder ou cancelar REFAZ os sorteios pendentes das vagas vazias: no modo aleatorio, com a
	/// garantia, a raca so sai entre as que TEM classe rara (`PrepararVagas`) -- e quem esta na tela de vagas recebe a lista nova.
	/// </summary>
	private void AdminClasseRara(ServerPlayer adm, string quem)
	{
		if (_store == null) { Avisar(adm, "este servidor nao guarda contas em disco."); return; }
		AccountSave? a = AcharConta(adm, quem);
		if (a == null) return;

		bool conceder = !a.ProximaClasseRara;
		MarcarClasseRara(a, conceder);
		Registrar(adm, $"{(conceder ? "concedeu" : "cancelou")} a classe mais rara no proximo personagem da conta '{a.Conta}'");
		Avisar(adm, conceder
			? $"conta '{a.Conta}': o PROXIMO personagem dela nasce com a classe mais rara da raça"
			  + (ModoDeRacas == Jandirus.Core.Races.ModoDeRacas.Aleatorio ? " (e a raça sorteada sai só entre as que têm classe rara)." : ".")
			: $"conta '{a.Conta}': a garantia de classe rara foi cancelada.");
		MandarContas(adm);
	}

	/// <summary>A GARANTIA GRAVADA E LIGADA: o disco, as copias vivas da conta, e os sorteios das vagas vazias refeitos.</summary>
	private void MarcarClasseRara(AccountSave a, bool sim)
	{
		void Aplicar(AccountSave c)
		{
			c.ProximaClasseRara = sim;
			for (int i = 0; i < AccountStore.Slots; i++)
				if (c.Slots[i] == null) c.Sorteios[i] = null;
		}
		Aplicar(a);
		_store!.Gravar(a);
		EmTodaCopiaViva(a.Conta, Aplicar);
		foreach ((LiteNetLib.NetPeer peer, AccountSave v) in _logados.ToList())
			if (string.Equals(v.Conta, a.Conta, StringComparison.OrdinalIgnoreCase)) MandarSlots(peer, v);
		GD.Print($"[server] conta '{a.Conta}': classe mais rara no proximo personagem = {sim}");
	}

	/// <summary>
	/// BANE OU PERDOA UMA CONTA (`Punishments.dm`). Banir DERRUBA quem esta jogando -- deixar o
	/// banido terminando a luta seria banir amanha.
	/// </summary>
	private void AdminBanir(ServerPlayer adm, string quem, bool banir)
	{
		if (_store == null) { Avisar(adm, "este servidor nao guarda contas em disco."); return; }

		AccountSave? a = AcharConta(adm, quem);
		if (a == null) return;

		// NAO SE BANE ADMINISTRADOR -- e a pergunta e pelo PODER, nao pela marca no arquivo.
		//
		// A guarda antiga olhava so `a.Admin`, e o host nao tem essa marca: o admin dele vem de
		// ele hospedar. Ou seja, um amigo recem-promovido podia banir o DONO do servidor, que era
		// derrubado na hora e barrado no `Login` seguinte -- antes de qualquer linha de
		// "o host nunca perde" ter chance de rodar.
		if (banir && (a.Admin || EstaOnlineComoAdmin(a.Conta)))
		{
			Avisar(adm, "rebaixe antes de banir um administrador.");
			return;
		}
		if (banir && string.Equals(a.Conta, adm.Conta, StringComparison.OrdinalIgnoreCase))
		{
			Avisar(adm, "banir a si mesmo nao e um poder, e um acidente.");
			return;
		}

		MarcarBanimento(a, banir, $"banida por {adm.Name}");

		Registrar(adm, $"{(banir ? "baniu" : "perdoou")} a conta '{a.Conta}'");
		Avisar(adm, $"conta '{a.Conta}' {(banir ? "banida" : "perdoada")}.");
		MandarContas(adm);
	}

	/// <summary>
	/// A MARCA DE BANIMENTO, GRAVADA E CUMPRIDA: o disco, as copias vivas, e quem esta usando a conta cai na hora.
	/// O funil do painel (<see cref="AdminBanir"/>) e do terminal do servidor dedicado. As recusas (administrador,
	/// a si mesmo) ficam em quem chama: cada porta explica a sua do seu jeito.
	/// </summary>
	private void MarcarBanimento(AccountSave a, bool banir, string motivo)
	{
		a.Banida = banir;
		a.MotivoDoBanimento = banir ? motivo : "";
		_store!.Gravar(a);
		EmTodaCopiaViva(a.Conta, v => { v.Banida = banir; v.MotivoDoBanimento = a.MotivoDoBanimento; });

		if (banir)
		{
			foreach (ServerPlayer p in _players.Values
				.Where(p => string.Equals(p.Conta, a.Conta, StringComparison.OrdinalIgnoreCase)).ToList())
			{
				Avisar(p, "voce foi banido deste servidor.");
				p.Peer?.Disconnect();
			}
			// E QUEM ESTA NA TELA DE SELECAO. Essa gente nao tem `ServerPlayer`, entao o laco acima
			// nao a alcanca -- e sem isto ela clicava num slot e entrava no mundo banida.
			foreach (NetPeer preso in PeersNaSelecao(a.Conta)) preso.Disconnect();
		}
	}

	// =====================================================================
	// OS VERBS
	// =====================================================================
	/// <summary>
	/// O `switch` dos comandos de admin. Chamado pelo canal unico de verbs, DEPOIS de conferir
	/// <see cref="EhAdmin"/> -- ver `GameServer.Verbos.cs`.
	/// </summary>
	private bool VerboDeAdmin(ServerPlayer pl, string cmd, string arg)
	{
		// O RASTRO SAI DAQUI, do funil, e nao de dentro de cada verb.
		//
		// A primeira versao chamava `Registrar` em oito lugares escolhidos a dedo -- e ficaram de
		// fora justamente os que ninguem lembra de logar e alguem vai contestar depois: calar, dar
		// cem marcos, dominar a forma de alguem, derrubar a zona inteira. Uma linha aqui cobre
		// todos, inclusive os que ainda nao existem.
		//
		// Os `Registrar` de dentro de alguns verbs CONTINUAM: eles acrescentam o que so se sabe
		// depois de resolver (o nome de quem foi banido, quantas celulas voltaram).
		// LISTAR NAO E AGIR: as duas listas (contas, online) ficam fora do registro, senao cada abertura
		// do painel viraria uma linha no `admin.log`.
		// (v0.3.0) ...e PERGUNTAR o modo das racas tambem nao: so muda-lo (com argumento) vai pro registro.
		// (2026-11-01, o pedido 213) ...nem perguntar os custos do Outro Mundo.
		// (2026-12-06, o pedido 300) ...nem perguntar os ganhos ate a derrota do Vegeta (o cartao da aba pergunta sozinho).
		bool listar = cmd == "admin_contas" || cmd == "admin_online" || (cmd == "admin_modo_racas" && arg.Trim().Length == 0)
			|| (cmd == VerboDosCustosDoAlem && arg.Trim().Length == 0)
			|| (cmd == VerboDoGanhoDaSaga && arg.Trim().Length == 0)
			|| (cmd == VerboDoBpInicial && arg.Trim().Length == 0)   // (2026-12-08, o pedido 323)
			|| (cmd == VerboDoProximoMundo && arg.Trim().Length == 0);   // (2026-12-11, o pedido 369) ...nem perguntar o proximo mundo
		if (!listar) Registrar(pl, arg.Length > 0 ? $"{cmd} [{arg}]" : cmd);

		switch (cmd)
		{
			// ---------------------------------------------------------- sobre o alvo marcado
			case "admin_curar": AdminCurar(pl, arg); break;
			case "admin_ir": AdminIr(pl, arg); break;
			case "admin_trazer": AdminTrazer(pl, arg); break;
			case "admin_kb": AdminNocautear(pl, arg); break;
			case "admin_matar": AdminMatar(pl, arg); break;
			case "admin_reviver": AdminReviver(pl, arg); break;
			case "admin_ficha": AdminFicha(pl, arg); break;
			case "admin_spawn_alvo": AdminMandarProSpawn(pl, arg); break;
			// O ANTIGO `Goto Spawn` DO JOGADOR, agora so daqui -- ver `AdminIrProSpawn`.
			case "admin_spawn": AdminIrProSpawn(pl); break;
			case "admin_expulsar": AdminExpulsar(pl, arg); break;
			case "admin_calar": AdminCalar(pl, arg); break;
			case "admin_marco": AdminMarcos(pl, arg, todos: false); break;
			case "admin_dominar": AdminDominarForma(pl, arg); break;
			// FERRAMENTAS DE TESTE: forcam o que o jogo cobra caro. Ver `AdminForcarForma`.
			case "admin_forma": AdminForcarForma(pl, arg); break;
			case "admin_liberar_ki": AdminLiberarKi(pl, arg); break;
			case "admin_godki": AdminDespertarOGodKi(pl, arg); break;   // o "Force God Ki" do DM -- ver `GameServer.GodKi.cs`
			case "admin_bills": AdminBills(pl, arg); break;             // a historia do Bills sem esperar um mes -- ver `GameServer.Bills.cs`
			case "admin_skill_dar": AdminSkill(pl, arg, dar: true); break;
			case "admin_skill_tirar": AdminSkill(pl, arg, dar: false); break;
			case "admin_cargo_dar": AdminOutorgarCargo(pl, arg); break;
			case "admin_cargo_tirar": AdminDestituirCargo(pl, arg); break;
			// (2026-11-26, o pedido 257) o `/takerankfrom` do chat: so o cargo de QUEM FOI DITO -- ver `AdminDestituirCargo`
			case "admin_cargo_tirar_de": AdminDestituirCargo(pl, arg, soDoAlvo: true); break;
			case "admin_pm": AdminPm(pl, arg); break;

			// A VALVULA DA SALA DO TEMPO. Ela nao esta aqui por conveniencia de admin: ela E a
			// decisao sobre o risco da regra 13.6c -- um jogador preso sem Guardiao online e um
			// jogador que nao pode jogar, e a saida escolhida foi "o admin solta, e a porta avisa
			// antes de alguem entrar". Ver o cabecalho de `GameServer.SalaDoTempo.cs`.
			case "admin_sala_soltar": AdminSoltarDaSala(pl, arg); break;

			// ---------------------------------------------------------- sobre o mundo
			case "admin_curar_todos": AdminCurarTodos(pl); break;
			case "admin_kb_todos": AdminNocautearTodos(pl); break;
			case "admin_trazer_todos": AdminTrazerTodos(pl); break;
			case "admin_marco_todos": AdminMarcos(pl, arg, todos: true); break;
			case "admin_descalar": AdminDescalarTodos(pl); break;
			case "admin_consertar_cenario": AdminConsertarCenario(pl); break;
			case "admin_salvar": AdminSalvarTudo(pl); break;
			case "admin_anunciar": AdminAnunciar(pl, arg); break;
			// (v0.3.0) as racas dos personagens novos: padrao ou aleatorias -- ver `GameServer.ModoDeRacas.cs`.
			case "admin_modo_racas": AdminModoDeRacas(pl, arg); break;
			// (2026-10-31, o pedido 195) as Esferas do Dragao por jogador, ou um set de cada no servidor -- ver `GameServer.EsferasPorJogador.cs`.
			case VerboDasEsferasPorJogador: AdminEsferasPorJogador(pl, arg); break;
			// (2026-11-01, o pedido 213) os custos do Outro Mundo -- ver `GameServer.CustosDoAlem.cs`.
			case VerboDosCustosDoAlem: AdminCustosDoAlem(pl, arg); break;
			// (2026-12-06, o pedido 300) a porcentagem dos ganhos ate a derrota do Vegeta -- ver `GameServer.GanhoDaSaga.cs`.
			case VerboDoGanhoDaSaga: AdminGanhoDaSaga(pl, arg); break;
			// (2026-12-08, o pedido 323) o BP inicial de raca e classe -- ver `GameServer.BpInicial.cs`.
			case VerboDoBpInicial: AdminBpInicial(pl, arg); break;
			// (2026-12-09, os pedidos 337 e 338) a prisao da Patrulha Galactica: soltar e mudar a pena -- ver `GameServer.PatrulhaGalactica.cs`.
			case "admin_soltar_preso": AdminPenaDoPreso(pl, arg, soltar: true); break;
			case "admin_pena_do_preso": AdminPenaDoPreso(pl, arg, soltar: false); break;

			// ---------------------------------------------------------- ceu (ver GameServer.Clima.cs)
			case "admin_clima": AdminClima(pl, arg); break;
			case "admin_clima_natural": AdminClimaNatural(pl); break;
			case "admin_lua_cheia": AdminLuaCheia(pl); break;
			case "admin_meio_dia": AdminMeioDia(pl); break;
			case "admin_clima_ficha": AdminClimaFicha(pl); break;

			// ---------------------------------------------------------- morte de planeta (GameServer.Destruicao.cs)
			case "admin_vilao": AdminVilao(pl, arg); break;
			// (2026-10-16) chama um vilao de saga no Inferno AGORA -- ver `GameServer.ViloesDoInferno.cs`
			case "admin_inferno": AdminVilaoDoInferno(pl); break;
			// (2026-10-26) o campeao do mundo anterior desperta na Terra AGORA -- ver `GameServer.CampeaoDoWipe.cs`
			case "admin_campeao": AdminCampeaoDoWipe(pl); break;
			// (2026-10-18) as sagas: a lista pro painel e o reset de uma -- ver `GameServer.SagaAdmin.cs`
			case "admin_sagas": AdminSagas(pl); break;
			case "admin_saga_resetar": AdminResetarSaga(pl, arg); break;
			// (2026-10-18) e o "chegar agora": os dias de aviso pulados, os chefes no mundo ja
			case "admin_saga_agora": AdminSagaAgora(pl, arg); break;
			// (2026-10-20) e o "pular": a saga fecha vencida, com os chefes dela mortos
			case "admin_saga_pular": AdminPularSaga(pl, arg); break;
			case "admin_morte_lenta": AdminMorteLenta(pl); break;
			case "admin_destruir_planeta": AdminDestruirPlaneta(pl); break;
			case "admin_abortar_morte": AdminAbortarMorte(pl); break;
			case "admin_restaurar_planeta": AdminRestaurarPlaneta(pl, arg); break;

			// ---------------------------------------------------------- informacao
			case "admin_quem": VerboQuem(pl, admin: true); break;
			case "admin_fichas": AdminFichaDeTodos(pl); break;
			case "admin_racas": AdminRacas(pl); break;
			case "admin_ips": AdminIps(pl); break;
			case "admin_galaxia": AdminGalaxia(pl); break;
			// "me poe dentro da estrela mais proxima" -- ver GameServer.Universo.cs.
			case "admin_estrela": AdminIrParaAEstrela(pl); break;
			// "me poe em orbita do mundo de atmosfera divina mais proximo" -- ver GameServer.GodKi.cs.
			case "admin_mundo_divino": AdminIrParaOMundoDivino(pl); break;
			// "me poe em orbita do mundo com Sala do Tempo mais proximo" (ou lista, no chao) -- ver GameServer.SalasDePlaneta.cs.
			case "admin_sala_do_tempo": AdminIrParaASalaDoTempo(pl, arg); break;

			// ---------------------------------------------------------- sobre mim
			case "admin_invisivel": AdminInvisivel(pl); break;

			// ---------------------------------------------------------- contas
			case "admin_contas": MandarContas(pl); break;
			case "admin_online": MandarOnline(pl); break;
			case "admin_promover": AdminPromover(pl, arg, virar: true); break;
			case "admin_rebaixar": AdminPromover(pl, arg, virar: false); break;
			case "admin_banir": AdminBanir(pl, arg, banir: true); break;
			case "admin_perdoar": AdminBanir(pl, arg, banir: false); break;
			case "admin_classe_rara": AdminClasseRara(pl, arg); break;   // (2026-10-16) o proximo personagem nasce com a mais rara

			// ---------------------------------------------------------- a limpeza total (dois passos)
			// SAO DOIS VERBS E NAO UM, e essa e a confirmacao inteira: o primeiro so MOSTRA (a lista
			// do que vai sumir, com contagem) e sorteia um codigo que vale por um minuto; o segundo
			// exige esse codigo DIGITADO. Um clique nao apaga o servidor, e um comando decorado de
			// ontem tambem nao. Ver `GameServer.Limpeza.cs`.
			//
			// Os dois passam pelo `Registrar` do topo deste metodo, entao o `admin.log` -- que
			// SOBREVIVE a limpeza -- guarda quem pediu, quem confirmou e quando.
			// ---------------------------------------------------------- as ferramentas de teste (2026-11-26, o pedido 257)
			// O dono: "faca todas as opcoes de debug q sao bons ao qual adms tenham pra testar tudo do jogo e editar oq quiser". Ver
			// `GameServer.AdminFerramentas.cs`.
			case "admin_ver": AdminVerCampo(pl, arg); break;
			case "admin_por": AdminPorCampo(pl, arg); break;
			case "admin_bp": AdminBp(pl, arg); break;
			case "admin_topbp": AdminTopBp(pl, arg); break;
			case "admin_zeni": AdminZeni(pl, arg); break;
			case "admin_item_dar": AdminDarItem(pl, arg); break;
			case "admin_item_tirar": AdminTirarItem(pl, arg); break;
			case "admin_planeta": AdminPlaneta(pl, arg); break;
			case "admin_tile": AdminTile(pl, arg); break;
			case "admin_deus": AdminDeus(pl, arg); break;
			case "admin_npc": AdminNpc(pl, arg); break;
			case "admin_npc_apagar": AdminApagarNpc(pl, arg); break;
			case "admin_npcs_apagar": AdminApagarNpcs(pl); break;
			case "admin_hora": AdminHora(pl, arg); break;
			case "admin_reviver_todos": AdminReviverTodos(pl); break;

			case "admin_limpar": AdminPrepararLimpeza(pl); break;
			case "admin_limpar_ja": AdminLimparServidor(pl, arg); break;
			case VerboDoProximoMundo: AdminProximoMundo(pl, arg); break;   // (2026-12-11, o pedido 369) ver `GameServer.Limpeza.cs`

			default: return false;
		}
		// (2026-11-26, o pedido 257) ...E O AVISO DOS OUTROS ADMINS, depois de o comando rodar. Fora dele o que so LISTA (acima), a
		// lista das sagas, que o cartao da aba pede sozinho depois de cada gesto, e os tres comandos que JA avisam os outros admins do
		// jeito deles (a copia da mensagem particular, a mudanca do modo de racas e a dos custos): com o aviso, cada um chegava em dobro.
		// (2026-12-06, o pedido 300) ...e a dos ganhos ate a derrota do Vegeta, que avisa os admins do jeito dela.
		// (2026-12-08, o pedido 323) ...e a do BP inicial de raca e classe, tambem.
		if (!listar && cmd is not ("admin_sagas" or "admin_pm" or "admin_modo_racas" or VerboDosCustosDoAlem or VerboDoGanhoDaSaga
								   or VerboDoBpInicial))
			AvisarOsOutrosAdmins(pl, cmd, arg);
		return true;
	}

	/// <summary>
	/// ============================ SO OS OUTROS ADMINS LEEM QUE UM ADMIN USOU UM COMANDO (2026-11-26, o pedido 257) ============================
	/// O dono: *"somente outros adms podem ver o aviso no chat q algum adm usou algum comando de adm, os jogadores n sabem e n devem
	/// saber"*. Uma linha de sistema por comando, pra cada OUTRO admin que esta jogando: quem usou, e o comando como se digita
	/// (`ComandosDeAdmin.Mostrar`: "/tp Maria", e nao "admin_ir [12]"). Sai do funil, e por isso vale pros dois caminhos -- o botao da
	/// aba Admin e o comando do chat mandam o mesmo `C2S.Verbo` -- e pros comandos que ainda nao existem.
	///
	/// QUEM RECEBE e perguntado NA HORA DE MANDAR, depois de o comando rodar: quem acabou de ser rebaixado por ele ja nao le, e quem
	/// acabou de ser promovido ja le. So JOGADOR (`Jogadores`): corpo sem dono nao le chat, e o boneco de quem esta ao leme repassaria
	/// a linha ao dono dele.
	///
	/// O TEXTO PASSA PELO `Limpar`: o argumento e do admin que digitou, e com uma quebra de linha dentro ele desenharia, no chat dos
	/// outros, um aviso falso em nome de quem quisesse.
	/// ===========================================================================================================================================
	/// </summary>
	private void AvisarOsOutrosAdmins(ServerPlayer adm, string cmd, string arg)
	{
		string comando = Limpar(ComandosDeAdmin.Mostrar(cmd, arg, id => id == 0 ? adm.Name : _players.GetValueOrDefault(id)?.Name));
		foreach (ServerPlayer o in Jogadores.ToList())
			if (o != adm && EhAdmin(o)) Avisar(o, $"[admin] {adm.Name} usou {comando}");
	}

	/// <summary>
	/// (pedido 257) O RASTRO de um comando de admin que mora FORA do funil (os `trn_*` de admin, o `sdb_reset`): o `admin.log` e o
	/// aviso dos outros admins. Quem chama e o `Verbo` (`GameServer.Verbos.cs`), pra quem a tabela disser.
	/// </summary>
	private void RastroDeAdmin(ServerPlayer adm, string cmd, string arg)
	{
		Registrar(adm, arg.Length > 0 ? $"{cmd} [{arg}]" : cmd);
		AvisarOsOutrosAdmins(adm, cmd, arg);
	}

	/// <summary>
	/// Acha alguem pelo ID que o cliente mandou -- e o ALVO MARCADO dele.
	///
	/// Id e nao nome: nome se repete e nome se digita errado, e o jogador ja marca gente com duplo
	/// clique pra tudo o mais. Nulo/0 = "eu mesmo", que e o que os verbs que curam querem.
	/// </summary>
	/// <summary>
	/// O ALVO DE UM VERB DE ADMIN: o id que a mira manda (duplo clique em alguem), ou o NOME do
	/// personagem, escrito. O nome entrou porque a mira so alcanca quem esta NA MESMA ZONA -- e
	/// `admin_trazer` existe justamente pra buscar quem esta noutro planeta (o DM escolhe o alvo numa
	/// lista de todos os jogadores, `input(...) in world`). Sem nome, o verb so trazia quem ja estava
	/// ao lado. Nome exato, sem distinguir maiusculas; empate entre dois iguais fica com o primeiro.
	/// </summary>
	private ServerPlayer? PorNome(string idTexto)
	{
		if (int.TryParse(idTexto, out int id)) return id != 0 && _players.TryGetValue(id, out ServerPlayer? p) ? p : null;
		string nome = idTexto.Trim();
		if (nome.Length == 0) return null;
		foreach (ServerPlayer q in _players.Values)
			if (string.Equals(q.Name, nome, StringComparison.OrdinalIgnoreCase)) return q;
		return null;
	}

	/// <summary>
	/// (2026-11-26, o pedido 257) O ALVO OPCIONAL DE UM VERB DE ADMIN: vazio ou 0 e QUEM USA (o botao sem ninguem marcado, o comando do
	/// chat sem nome). Senao e quem o <see cref="PorNome"/> achar -- e NULO, ja dito ao admin, se nao achar ninguem.
	///
	/// ANTES O QUE NAO SE ACHAVA CAIA EM QUEM USA (`PorNome(alvo) ?? adm`, em dez verbs). O id de quem acabou de sair do jogo -- a lista
	/// de quem esta online que o chat completa e de quando a linha abriu -- ligava o bit de vilao do PROPRIO admin, ou dava a ele os
	/// marcos de outro.
	/// </summary>
	private ServerPlayer? AlvoOuQuemUsa(ServerPlayer adm, string texto)
	{
		string alvo = texto.Trim();
		if (alvo.Length == 0 || alvo == "0") return adm;
		ServerPlayer? p = PorNome(alvo);
		if (p == null) Avisar(adm, $"nao ha ninguem no mundo com o id ou o nome '{alvo}' (quem era pode ter saido).");
		return p;
	}

	private void AdminCurar(ServerPlayer adm, string alvo)
	{
		if (AlvoOuQuemUsa(adm, alvo) is not { } p) return;   // sem alvo marcado, cura quem pediu
		Restaurar(p);
		Avisar(adm, $"{p.Name} curado.");
		if (p != adm) Avisar(p, "voce se sente inteiro de novo.");
	}

	/// <summary>
	/// Corpo inteiro, Ki cheio, de pe. E o `World_Heal` do original aplicado a um so.
	///
	/// Passa pelo `Curar` (ou pelo `Reviver`, so quando <paramref name="reviver"/>) do estado de combate
	/// em vez de escrever `HP = 100` na mao: e ele que devolve os MEMBROS (inclusive um decepado) e
	/// recalcula a media que vira a vida. Mexer so na ficha deixaria o boneco de pe com o braco quebrado.
	///
	/// CURAR NAO REVIVE: o `World_Heal` do DM nunca escreve `dead = 0` (ver `CombatState.Curar`). Este
	/// metodo revivia porque chamava o `Reviver` -- o dono viu "Heal" e "Heal Everyone" ressuscitando.
	/// Quem quer reviver e o verb de reviver, e ele passa `reviver: true`.
	/// </summary>
	private void Restaurar(ServerPlayer p, bool reviver = false)
	{
		// A CARENCIA VEM JUNTO, como em toda ressurreicao do jogo (`Renascer`, e a tecnica de
		// reviver). Sem ela, curar alguem caido ao lado de quem o derrubou e devolve-lo pro mesmo
		// golpe no tique seguinte -- o laco de morte que a carencia existe pra cortar.
		if (reviver) p.Combate.Reviver(1, SegundosDeCarencia);
		else p.Combate.Curar(SegundosDeCarencia);

		// O RABO VOLTOU: o ritmo de treino tem que voltar junto.
		//
		// `Reviver` chama `Corpo.Restaurar()`, que descepa TUDO -- rabo incluso. Mas quem escreve
		// `tailgain` (1,25 sem rabo, 0,5 com) e o `AjustarGanhoDoRabo`, e ele nao roda sozinho. Sem
		// esta linha, um Saiyajin que perdesse o rabo e pedisse "Heal" a um admin ficava com o rabo
		// de volta E com o bonus de quem nao tem: 2,5x de ganho, pra sempre. O `Renascer` chama os
		// dois lado a lado justamente por isso.
		AjustarGanhoDoRabo(p);

		// CURAR NAO TIRA. Irmao do `Nutricao.cs:134` e do `if (primeira)` do `GameServer.Formas.cs`:
		// `Ki = MaxKi` seco e um PRESENTE que vira CORTE, e este verb tambem cura quem esta de pe --
		// um jogador com o Ki comprimido a 140% pela tecla C pedia "Heal" e voltava pra 100%. O
		// original nunca corta a sobrecarga por decreto (`Power Control.dm:113-134`: ela vaza).
		p.Ficha.Ki = Math.Max(p.Ficha.MaxKi, p.Ficha.Ki);
		// O RELOGIO DA MORTE E DE QUEM ESTA MORTO: curar um cadaver nao o apressa nem o segura.
		if (!p.Ficha.dead) p.RelogioDaMorte = 0;
		MandarFicha(p);
		MandarCorpo(p);
	}

	private void AdminIr(ServerPlayer adm, string alvo)
	{
		ServerPlayer? p = PorNome(alvo);
		if (p == null) { Avisar(adm, "marque alguem antes (duplo clique nele)."); return; }
		MoveToZone(adm.Id, p.Zone, p.Pos);
		Avisar(adm, $"voce vai ate {p.Name}.");
	}

	private void AdminTrazer(ServerPlayer adm, string alvo)
	{
		ServerPlayer? p = PorNome(alvo);
		if (p == null) { Avisar(adm, "marque alguem antes (duplo clique nele)."); return; }
		if (MortoNaoFicaDePeEm(p, adm.Zone))
		{
			Avisar(adm, $"{p.Name} está morto: fora do Outro Mundo a alma não fica -- reviva-o antes, ou vá até ele.");
			return;
		}
		MoveToZone(p.Id, adm.Zone, adm.Pos);
		Avisar(adm, $"voce traz {p.Name}.");
		Avisar(p, "uma forca invisivel te puxa.");
	}

	private void AdminNocautear(ServerPlayer adm, string alvo)
	{
		ServerPlayer? p = PorNome(alvo);
		if (p == null) { Avisar(adm, "marque alguem antes (duplo clique nele)."); return; }
		Nocautear(p);
		Avisar(adm, $"{p.Name} cai no chao.");
	}

	/// <summary>
	/// PARA de pe, pelo MESMO caminho de um nocaute de soco.
	///
	/// ============================ NAO E `Ficha.KO = true` ============================
	/// A versao anterior deste verb escrevia o campo na mao. Duas coisas quebravam com isso:
	///   * `NocauteRestante` ficava em zero, e e ele que faz o corpo LEVANTAR. Sem prazo, o
	///     nocaute virava permanente -- so um Heal tirava a pessoa do chao.
	///   * a guarda e o contra-ataque continuavam armados num corpo desmaiado.
	/// `CombatState.Nocautear` cuida dos tres, e e o que o `MeleeResolver` chama quando um soco
	/// derruba alguem. Um verb de admin que derruba diferente de um soco e um segundo caminho
	/// pra manter em sincronia.
	/// =================================================================================
	/// </summary>
	private void Nocautear(ServerPlayer p)
	{
		// `porVital: false` -- ESTE nocaute nao veio de um nucleo que cedeu, entao quem o desfaz e o
		// relogio e nao a cura. Com `true`, o corpo de quem esta inteiro levantaria no tique seguinte
		// (`CombatState.Tick` pergunta ao CORPO), e o verb nao faria nada visivel.
		p.Combate.Nocautear(Jandirus.Core.Combat.MeleeResolver.TetoDoNocaute, porVital: false);
		MandarFicha(p);
	}

	private void AdminMatar(ServerPlayer adm, string alvo)
	{
		ServerPlayer? p = PorNome(alvo);
		if (p == null) { Avisar(adm, "marque alguem antes (duplo clique nele)."); return; }
		// `Morrer()` E O CAMINHO DE QUALQUER MORTE, e faz o que um `dead = true` na mao nao faz:
		// zera KO, guarda, nocaute restante e as duas marcas de combate. Sem ele o ressuscitado
		// voltava com a tag de luta ainda correndo (90s) -- e o tick so regenera fora de combate,
		// entao ele ficava mais de um minuto parado com meia vida sem se recuperar. De quebra, aos
		// 12s o nocaute "vencia" e o console anunciava que um morto tinha levantado.
		// `ignorarSeguro: true` -- o verb de admin passa por cima da Aura of Destruction. Uma
		// ferramenta que uma mecanica de jogador bloqueia deixa de ser ferramenta.
		p.Combate.Morrer(ignorarSeguro: true);   // o prazo e a viagem saem do gancho `AoMorrer`
		MandarFicha(p);
		Avisar(adm, $"{p.Name} morreu.");
		Avisar(p, "uma mao invisivel apaga a sua luz.");
		Registrar(adm, $"matou {p.Name} ({p.Conta})");
	}

	private void AdminReviver(ServerPlayer adm, string alvo)
	{
		if (AlvoOuQuemUsa(adm, alvo) is not { } p) return;
		Restaurar(p, reviver: true);
		Avisar(adm, $"{p.Name} esta de pe.");
		if (p != adm) Avisar(p, "voce volta a si.");
	}

	private void AdminMandarProSpawn(ServerPlayer adm, string alvo)
	{
		ServerPlayer? p = PorNome(alvo);
		if (p == null) { Avisar(adm, "marque alguem antes (duplo clique nele)."); return; }
		// PRO BERCO DELE, e nao pra Terra: o `Send_Spawn` do original (`Admin.dm:30`) chama o mesmo
		// `Locate()` do nascimento. Um admin que quer devolver alguem "pro comeco" quer o comeco
		// DAQUELA pessoa -- mandar todo mundo pra Terra seria uma mudanca de planeta disfarcada.
		MandarProBerco(p);
		Avisar(adm, $"{p.Name} foi mandado pro ponto de partida.");
		Avisar(p, "o mundo te devolve ao comeco.");
	}

	/// <summary>
	/// O ADMIN VOLTA AO PROPRIO BERCO -- o `Goto_Spawn` do original (`SpawnPoints.dm:37`).
	///
	/// ============================ ELE ERA DO JOGADOR, E O DONO TIROU ============================
	/// Ate aqui isto era `case "spawn"` no despacho comum (`GameServer.Verbos.cs`) e qualquer um
	/// apertava. O dono mandou tirar: *"tire o verb gotospawn, deixe ele so pra adm"*. O motivo
	/// concreto e a Sala do Tempo -- a prisao da regra 13.6c so vale se **nenhum** caminho de
	/// jogador atravessar a tranca, e este atravessava sem perguntar nada.
	///
	/// O IRMAO DELE (`admin_spawn_alvo`) MANDA O ALVO; este manda o proprio admin. Sao dois verbos
	/// e nao um com fallback de propósito: `admin_spawn_alvo` com o alvo desmarcado teleportaria o
	/// admin em vez de reclamar, e um botao que faz outra coisa quando erra e pior que um que falha.
	/// =========================================================================================
	///
	/// PRO BERCO, e nao pra Terra: o funil (`MandarProBerco`) e o mesmo `Locate()` do nascimento,
	/// entao um admin que nasceu noutro planeta volta pro planeta dele.
	/// </summary>
	private void AdminIrProSpawn(ServerPlayer adm)
	{
		MandarProBerco(adm);
		Avisar(adm, "voce volta ao ponto de partida.");
	}

	/// <summary>
	/// O alvo e uma PESSOA, e nao um corpo sem dono?
	///
	/// Duplo clique marca qualquer coisa que apareca na tela, e o clone da mente, o boneco do corpo
	/// largado e os NPCs aparecem. Expulsar ou calar um deles nao faz nada -- e o verb
	/// diria que fez. Pior no caso do mute: a conta de um clone e "", e calar "" enfia uma entrada
	/// fantasma no conjunto que o "Unmute All" depois contaria como se fosse gente.
	/// </summary>
	private bool EhPessoa(ServerPlayer adm, ServerPlayer p)
	{
		if (EhJogador(p)) return true;
		Avisar(adm, $"{p.Name} nao e um jogador -- e um corpo sem dono.");
		return false;
	}

	private void AdminExpulsar(ServerPlayer adm, string alvo)
	{
		ServerPlayer? p = PorNome(alvo);
		if (p == null) { Avisar(adm, "marque alguem antes (duplo clique nele)."); return; }
		if (p == adm) { Avisar(adm, "expulsar a si mesmo nao e um poder."); return; }
		if (!EhPessoa(adm, p)) return;
		Registrar(adm, $"expulsou {p.Name} ({p.Conta})");
		Avisar(adm, $"{p.Name} foi desconectado.");
		ExpulsarGravando(p);
	}

	/// <summary>DERRUBA quem esta jogando, e GRAVA ANTES. O funil do painel e do terminal do servidor dedicado.</summary>
	private void ExpulsarGravando(ServerPlayer p)
	{
		// (2026-11-26, o pedido 258) SEM DIZER QUEM DERRUBOU. O dono, perguntado se as frases antigas que contam ao jogador que um admin
		// agiu perdem essa mencao: *"Sim, tirar"* (a regra de fundo e a do 257: *"os jogadores n sabem e n devem saber"*). Era "voce foi
		// desconectado por um administrador.", pelas duas portas deste funil -- o painel e o terminal do servidor. (Medido em 2026-11-26, a
		// `--comandosteste`, duas rodadas: a frase sai na frente da queda e so chegou na conexao do expulso numa delas; quando nao
		// chega, o que ele ve e o "o servidor encerrou a conexao" do cliente.)
		Avisar(p, "voce foi desconectado.");
		// GRAVA ANTES DE DERRUBAR. O `Drop` do evento de desconexao tambem persiste, mas depender
		// dele e depender de o evento chegar -- e expulsar alguem nunca pode custar o progresso
		// dele. Salvar duas vezes nao machuca; salvar zero, sim.
		Persistir(p);
		p.Peer?.Disconnect();
	}

	/// <summary>
	/// CALA OU DESCALA. Alterna, e a marca vai pro DISCO -- ver <see cref="AccountSave.Calada"/>.
	///
	/// Aceita o alvo marcado (o id, pra quem esta na tela) OU um nome digitado, que e o unico jeito
	/// de descalar quem ja saiu. Sem o segundo caminho, calar alguem que desconectasse em seguida
	/// era uma punicao sem botao de desfazer.
	/// </summary>
	private void AdminCalar(ServerPlayer adm, string alvo)
	{
		ServerPlayer? p = PorNome(alvo);
		AccountSave? conta;

		if (p != null)
		{
			if (!EhPessoa(adm, p)) return;
			// (2026-11-24, o pedido 245) o arquivo que estragou com o jogador DENTRO e dito como o que e: "nao achei a conta" de quem
			// esta na tela nao explicava nada. A saida ou a proxima gravacao do personagem regrava o arquivo, a partir da copia viva
			// (medido em 2026-11-24, a L3n da `--loginteste`), e a linha do log diz isso ao dono no lugar do "ficou como esta".
			conta = null;
			if (_store?.AbrirSeForNomeDeConta(p.Conta, out conta, out string naoAbre) == AccountStore.Leitura.Ilegivel)
			{
				DizerQueAContaNaoAbre(p.Conta, naoAbre, texto => Avisar(adm, texto),
									  "Nada foi mudado. O dono da conta esta no jogo: a saida dele, ou a proxima gravacao do personagem, "
									  + "regrava o arquivo inteiro a partir da copia viva.");
				return;
			}
		}
		else
		{
			conta = AcharConta(adm, alvo);
			if (conta == null) return;   // o `AcharConta` ja explicou o motivo
		}
		if (conta == null)
		{
			Avisar(adm, "nao achei a conta desse jogador.");
			// (2026-11-25, o pedido 252) ...e se o arquivo dela saiu da pasta com ele dentro e ficou so uma copia, isso e dito. So se
			// chega aqui com o jogador na tela: sem ele, o `AcharConta` de cima ja explicou e saiu.
			foreach (string frase in FrasesDaCopiaSemAConta(p!.Conta, porPersonagem: false)) Avisar(adm, frase);
			return;
		}

		bool calar = !conta.Calada;
		MarcarMudez(conta, calar);

		string nome = p?.Name ?? conta.Conta;
		Avisar(adm, calar ? $"{nome} foi calado." : $"{nome} pode falar de novo.");
		// (2026-11-26, o pedido 258) o calado nao le que foi um admin: era "um administrador te calou.". O terminal do servidor tem a
		// copia dele desta frase (`TerminalCalar`), e ela mudou junto.
		if (p != null) Avisar(p, calar ? "voce foi calado." : "voce voltou a poder falar.");
	}

	/// <summary>
	/// A MARCA DE MUDEZ: o disco, as copias vivas e o cache de quem esta calado AGORA (<see cref="_calados"/>, que e
	/// o que o chat consulta). O funil do painel, que alterna, e do terminal do servidor dedicado, que diz qual.
	/// </summary>
	private void MarcarMudez(AccountSave conta, bool calar)
	{
		conta.Calada = calar;
		_store?.Gravar(conta);
		EmTodaCopiaViva(conta.Conta, v => v.Calada = calar);
		if (calar) _calados.Add(conta.Conta); else _calados.Remove(conta.Conta);
	}

	private void AdminDescalarTodos(ServerPlayer adm)
	{
		int n = 0;
		foreach (AccountSave a in _store?.Todas() ?? [])
		{
			if (!a.Calada) continue;
			a.Calada = false;
			_store!.Gravar(a);
			EmTodaCopiaViva(a.Conta, v => v.Calada = false);
			n++;
		}
		_calados.Clear();
		Avisar(adm, n == 0 ? "nao havia ninguem calado." : $"{n} conta(s) voltaram a poder falar.");
	}

	/// <summary>
	/// MARCOS DE SKILL -- o `Reward`/`Global_Points` do original ("Global - Give all Milestones").
	/// O argumento e quantos; sem numero, um.
	/// </summary>
	private void AdminMarcos(ServerPlayer adm, string arg, bool todos)
	{
		if (!int.TryParse(arg.Split('|').Last(), out int quantos) || quantos <= 0) quantos = 1;
		quantos = Math.Min(quantos, 100);   // teto de dedo escorregado, nao de balanceamento

		if (todos)
		{
			int n = 0;
			foreach (ServerPlayer p in Jogadores.ToList())
			{
				p.Livro.Conceder(quantos);
				MandarSkills(p, forcar: true);
				Avisar(p, $"voce recebeu {quantos} marco(s) de habilidade.");
				n++;
			}
			Avisar(adm, $"{quantos} marco(s) pra cada um dos {n}.");
			return;
		}

		if (AlvoOuQuemUsa(adm, arg.Split('|').First()) is not { } alvo) return;
		alvo.Livro.Conceder(quantos);
		MandarSkills(alvo, forcar: true);
		Avisar(adm, $"{alvo.Name} recebeu {quantos} marco(s).");
		if (alvo != adm) Avisar(alvo, $"voce recebeu {quantos} marco(s) de habilidade.");
	}

	/// <summary>
	/// DOMINA A FORMA EM QUE O ALVO ESTA -- o `Edit_Masteries` do original.
	///
	/// So a forma ATUAL, de proposito: maestria e a coisa mais cara do jogo (tres horas dentro da
	/// forma, gastando Ki) e "dominar tudo" apagaria a progressao inteira de alguem num clique.
	/// Na base nao ha o que dominar.
	/// </summary>
	private void AdminDominarForma(ServerPlayer adm, string alvo)
	{
		if (AlvoOuQuemUsa(adm, alvo) is not { } p) return;
		if (p.Forma.NaBase) { Avisar(adm, $"{p.Name} esta na forma base -- nao ha maestria a dar."); return; }

		p.Forma.Maestria.Por(p.Forma.Atual, 100);
		// O MULTIPLICADOR DEPENDE DA MAESTRIA (a forma so vale cheio a 100%). Escrever a maestria
		// sem reaplicar deixaria o BP no valor da maestria VELHA ate a proxima transformacao -- o
		// admin veria "100%" na aba e nada teria mudado de fato.
		AplicarForma(p);

		// ============================ O NOME SE LE DEPOIS DO `Por`, E ESSE E O PONTO ============================
		// Ele era lido ANTES (`string f = ...` la em cima), e neste verb especificamente isso e mentira:
		// este e o unico lugar do jogo onde a maestria pula pra 100 num instante, e e exatamente a
		// travessia dos 100% que renomeia o Super Saiyajin pra "Grade 4" (`Catalogo.NomeDe`). Lido
		// antes, o verb que ACABOU de dominar a forma a anunciaria pelo nome de quem nao a domina --
		// e o proximo texto que o jogador visse (a aba Formas, o cabelo `SSjFP`) ja diria outra coisa.
		// ====================================================================================================
		string f = Catalogo.NomeDe(p.Forma.Def, p.Forma.Maestria);
		Avisar(adm, $"{p.Name} agora domina {f}.");
		if (p != adm) Avisar(p, $"a forma {f} nao tem mais segredos pra voce.");
	}

	// =====================================================================
	// FORCAR UMA FORMA -- a ferramenta de teste que o dono pediu
	// =====================================================================
	/// <summary>
	/// A LISTA DE IDS, por linha. E o `admin_forma` sem argumento.
	///
	/// Por LINHA e nao numa fila so porque a lista tem mais de trinta entradas e a pergunta que o
	/// admin faz e sempre "quais sao os degraus da escada X". O mesmo desenho do `admin_clima`, que
	/// responde "aqui podem cair: ..." quando nao se diz qual.
	/// </summary>
	private void ListarFormas(ServerPlayer adm)
	{
		Avisar(adm, $"-- formas (use o id) -- volta ao normal: {Catalogo.IdBase}");
		foreach (IGrouping<LinhaDeForma, FormaDef> g in Catalogo.Todas
			.Where(d => d.Id != Catalogo.IdBase)
			.GroupBy(d => d.Linha))
			Avisar(adm, $"  {g.Key}: " + string.Join(", ", g.OrderBy(d => d.Ordem).Select(d => d.Id)));
	}

	/// <summary>
	/// Acha a forma pelo id ou pelo nome.
	///
	/// SEM CAIXA nos dois, e nao pelo <see cref="Catalogo.Def"/>: o indice dele e Ordinal, e o admin
	/// digita "SSJ1" olhando pra um id escrito "ssj1". Pelo nome porque e o que a aba Formas mostra
	/// ("Super Saiyajin"), e ninguem decora id de catalogo.
	/// </summary>
	private static FormaDef? AcharForma(string texto) =>
		Array.Find(Catalogo.Todas, d => string.Equals(d.Id, texto, StringComparison.OrdinalIgnoreCase))
		?? Array.Find(Catalogo.Todas, d => string.Equals(d.Nome, texto, StringComparison.OrdinalIgnoreCase));

	/// <summary>
	/// FORCA UMA FORMA, IGNORANDO TODOS OS REQUISITOS -- BP, maestria, linhagem, classe, degrau
	/// anterior, raca e Ki.
	///
	/// ============================ POR QUE ELA NAO RESPEITA AS PORTAS ============================
	/// Porque as formas que interessa testar SAO as trancadas. Uma ferramenta que passasse pelo
	/// <see cref="EstadoDeForma.Avaliar"/> so alcancaria o que o personagem ja alcanca sozinho, e o
	/// pedido do dono foi literalmente o contrario: "forçar me transformar em qualquer transformaçao
	/// do jogo pra eu testar". Chegar ao SSJ4 pelo caminho legitimo custa Oozaru Dourado dominado
	/// (100% de maestria = horas dentro da fera); ao Blue, ki divino a 33%.
	///
	/// ============================ MAS ELA PASSA PELOS MESMOS FUNIS ============================
	/// `Entrar` -> `AplicarForma` -> `AnunciarForma` na escada, e <see cref="VirarFera"/> no macaco.
	/// Escrever `pl.Forma.Atual` na mao aqui daria um jogo que nao existe: sem `AplicarForma` o
	/// `ssjBuff` e o teto de Ki nao mudam (o admin veria o nome da forma e o mesmo BP), e sem
	/// `AnunciarForma` a zona inteira -- inclusive a tela do proprio dono -- continuaria desenhando o
	/// corpo base. Esse ultimo defeito ja aconteceu de verdade neste arquivo (ver o bloco "A ZONA NAO
	/// SABIA DISTO" no `DesfazerOozaru`), e o custo dele e o admin concluir que a forma esta quebrada
	/// quando o que esta quebrado e a ferramenta.
	///
	/// ============================ A CINEMATICA ROLA, PELA REGRA NORMAL ============================
	/// `primeira` e o retorno do `Entrar` e vai cru pro `AnunciarForma`, que deriva o degrau pelo
	/// <see cref="Cinematicas.Degrau"/> como qualquer transformacao: cena CHEIA na estreia, cena
	/// encurtada ate 50% de maestria, instantanea depois.
	///
	/// Nao ha `semCena: true` aqui, e a escolha e deliberada. A cinematica e justamente uma das
	/// coisas que o dono quer ver ao testar, e ela e a MAIS dificil de alcancar em jogo: so toca uma
	/// vez por personagem e so atras da porta da forma. Uma ferramenta de teste que a suprimisse
	/// tornaria intestavel exatamente o que ela existe pra mostrar. A unica `semCena: true` do jogo
	/// continua sendo a queda do Oozaru Dourado pro SSJ4, que nao e um gesto do jogador -- esta e.
	///
	/// Como o `Entrar` marca a estreia, forcar a mesma forma duas vezes da cena cheia na primeira e a
	/// regra normal na segunda -- que e o comportamento desejado: da pra testar as duas.
	/// =========================================================================================
	///
	/// O ARGUMENTO E "alvoId|forma" OU so "forma" (sobre mim), como o `admin_skill_dar`.
	/// </summary>
	private void AdminForcarForma(ServerPlayer adm, string arg)
	{
		string[] partes = arg.Split('|', 2);
		if ((partes.Length > 1 ? AlvoOuQuemUsa(adm, partes[0]) : adm) is not { } p) return;
		string texto = (partes.Length > 1 ? partes[1] : partes[0]).Trim();

		if (texto.Length == 0) { ListarFormas(adm); return; }

		FormaDef? d = AcharForma(texto);
		if (d == null)
		{
			Avisar(adm, $"nao existe forma '{texto}' -- mande `admin_forma` sem argumento pra ver a lista.");
			return;
		}

		// ============================ O NOME E O DO ALVO, E NAO O DA ENTRADA ============================
		// Cinco frases deste metodo nomeiam a forma, e todas falam sobre `p` -- que pode ser OUTRO
		// jogador. Entao o livro que decide se o Super Saiyajin dele se chama "Grade 4" e o DELE
		// (`p.Forma.Maestria`), nunca o do admin. Ver `Catalogo.NomeDe`.
		//
		// (Este e o lado servidor da mesma decisao anotada no painel de formas do cliente, que mostra
		// `d.Nome` cru justamente porque LA a maestria do alvo nao existe.)
		// ============================================================================================
		string nome = Catalogo.NomeDe(d, p.Forma.Maestria);

		// ---------------------------------------------------------- 1. A BASE DESFAZ AS DUAS COISAS
		// `base` tem que estar na lista, e ela e a unica entrada que precisa mexer nos DOIS estados:
		// a escada (`EstadoDeForma.Atual`) e a fera (`ServerPlayer.Oozaru`), que sao paralelos. Sem a
		// primeira metade, forcar `base` num macaco nao faria nada visivel e o admin ficaria preso
		// nele ate o prazo vencer.
		if (d.Id == Catalogo.IdBase)
		{
			// `Reverter` E O FUNIL DA DESCIDA (GameServer.Formas.cs) -- ele ja recebe o motivo, ja
			// chama `AplicarForma` e ja anuncia pra zona. Uma copia local destas quatro linhas foi
			// escrita aqui e apagada: e a segunda copia que envelhece no dia em que a descida ganhar
			// mais um passo.
			bool mexeu = false;
			if (p.Oozaru != FormaOozaru.Nao) { DesfazerOozaru(p, "uma mao invisivel desfaz a fera."); mexeu = true; }
			if (!p.Forma.NaBase) { Reverter(p, "uma mao invisivel te devolve a forma base."); mexeu = true; }
			Avisar(adm, mexeu ? $"{p.Name} voltou a forma base." : $"{p.Name} ja estava na forma base.");
			return;
		}

		// ---------------------------------------------------------- 2. A FERA NAO ESTA NA ESCADA
		// O Oozaru e o Dourado moram no catalogo (pra terem nome, corpo e cor) mas o estado deles e
		// paralelo -- `Catalogo.NaoSeSobePraEla` existe justamente pra o C nunca os oferecer. Entrar
		// neles e o `VirarFera`, e nao o `Entrar`.
		if (d.Linha == LinhaDeForma.Oozaru)
		{
			FormaOozaru fera = d.Id == Oozaru.IdDourado ? FormaOozaru.Dourado : FormaOozaru.Regular;
			if (p.Oozaru == fera) { Avisar(adm, $"{p.Name} ja e {nome}."); return; }
			if (p.Oozaru != FormaOozaru.Nao) DesfazerOozaru(p, "a fera se desfaz pra dar lugar a outra.");

			VirarFera(p, fera);

			// O RABO DERRUBA A FERA NO TIQUE SEGUINTE (`TickDoOozaru`, passo 1: `if(!container.Tail)
			// DeBuff()`). Forcar sem rabo "funciona" por uma fracao de segundo e some -- e o admin
			// leria isso como a forca nao ter pegado. Avisar e mais barato que recusar: recusar
			// tiraria da ferramenta justamente o corpo sem rabo, que tambem e um caso a olhar.
			if (!TemRaboInteiro(p))
				Avisar(adm, "AVISO: sem rabo inteiro a fera cai no proximo tique -- cure o alvo antes.");

			// o rastro sai do funil do `VerboDeAdmin` (uma linha por comando) -- nao ha nada aqui que
			// so se saiba depois de resolver, e o `VirarFera` ja imprime o macaco no console
			Avisar(adm, $"{p.Name} agora e {nome}.");
			return;
		}

		// ---------------------------------------------------------- 3. A ESCADA
		if (p.Forma.Atual == d.Id) { Avisar(adm, $"{p.Name} ja esta em {nome}."); return; }

		// A FERA SAI PRIMEIRO, e nao e cortesia: `AplicarOozaru` escreve o multiplicador do macaco no
		// MESMO `ssjBuff` que a escada usa (o Dourado vale 18x ali). Forcar uma forma por cima
		// deixaria o corpo com sprite de macaco e poder de SSJ, ou o contrario -- e a `DesfazerOozaru`
		// e quem devolve as somas de physoff/speed/tecnica e as redeas, se a fera tiver assumido.
		if (p.Oozaru != FormaOozaru.Nao) DesfazerOozaru(p, "a fera se desfaz pra dar lugar a outra forma.");

		string anterior = p.Forma.Atual;
		bool primeira = p.Forma.Entrar(d.Id);

		// KI CHEIO SEMPRE, e nao so na estreia como no caminho normal (`Transformar`).
		//
		// O QUE SE GANHOU: a forma forcada dura o bastante pra ser olhada. `AplicarForma` preserva a
		// RAZAO de Ki na troca, entao um admin com 20% de tanque que forca SSJ3 entra com 20% de um
		// tanque maior e o `TickDaForma` o derruba em segundos -- "nao funcionou", diria ele.
		// O QUE SE PERDEU: forcar deixa de ser neutro em relacao ao Ki. E aceitavel num verb que ja
		// ignora BP, maestria e linhagem; e o `admin_curar` faz o mesmo com o corpo.
		//
		// ============================ E ELE ENCHE ANTES DO `AplicarForma`, NAO DEPOIS ============================
		// Encher depois enchia o tanque e deixava a CONTA DE PODER com a razao velha: o `kiratio` e
		// fator do `expressedBP` (`Fighter.Power.cs:50`) e quem o le e o `PowerLevel` que roda dentro
		// do `AplicarForma`. Era o segundo defeito do relato do dono -- o MESMO x6 imprimindo 560 e
		// depois 545, dois segundos e ~0,6 s de dreno de SSJ1 de diferenca.
		//
		// Encher ANTES resolve sem uma segunda conta: `AplicarForma` preserva a RAZAO, e a razao aqui
		// e 1. Cheio contra o teto velho vira cheio contra o teto novo, e o poder impresso e o de um
		// corpo com o tanque cheio -- que e o corpo que o admin acabou de criar.
		//
		// ============================ E `Max` E NAO ATRIBUICAO SECA ============================
		// A atribuicao seca fazia forcar uma forma DESFAZER a tecla C: um admin a 140% caia pra 100%.
		// Mesmo defeito do caminho do jogador (`GameServer.Formas.cs`, `if (primeira)`), do
		// `Nutricao.cs:134` e da absorcao Majin -- presente escrito como escrita absoluta vira corte.
		// O que este verb promete e "o tanque nao fica vazio", nao "o tanque fica exatamente em 100%".
		//
		// A BANCADA SEGUE VALENDO: `GameServer.AdminTeste.cs:235` planta 20% de tanque antes de cada
		// `admin_forma` justamente pra que "cheio no fim" so possa ter vindo daqui, e a 20% o `Max`
		// devolve o `MaxKi` igualzinho. O que muda e so o caso do admin JA sobrecarregado, e ai o
		// `kiratio` propagado e o do corpo que existe de verdade -- que e mais honesto que pina-lo.
		// ==================================================================================================
		p.Ficha.Ki = Math.Max(p.Ficha.MaxKi, p.Ficha.Ki);
		AplicarForma(p);

		AnunciarForma(p, anterior, d.Id, primeira);

		// CAIDO NAO SUSTENTA FORMA: o passo 2 do `TickDaForma` reverte quem esta KO ou morto. Mesmo
		// caso do rabo -- avisar em vez de recusar.
		if (p.Ficha.KO || p.Ficha.dead)
			Avisar(adm, "AVISO: o alvo esta caido e o tique vai desfazer a forma -- cure-o antes.");

		// ============================ O QUE ESTES DOIS NUMEROS SAO, E O QUE NAO SAO ============================
		// `BP` e o BP BASE (o que o treino sobe, o que vai no save) e `expressedBP` e o PODER (o que o
		// scouter le e o dano usa). `BP x mult` NUNCA vai bater com o segundo, e isso nao e defeito: no
		// meio passam idade, estado do corpo, gravidade, raiva e os buffs que somam na base -- ver a
		// taxonomia no topo do `Fighter.Power.cs`. Trocar o print por `BP * mult` seria trocar um
		// numero verdadeiro por um numero bonito.
		//
		// O QUE SE MOVE ENTRE DOIS COMANDOS IGUAIS, e e comportamento e nao bug: o `kiratio`
		// (`Ki/MaxKi`, um dos fatores do `statusBuff`). A forma nao masterizada DRENA Ki, e a razao
		// atravessa a volta pra base -- entao forcar SSJ1, esperar, voltar e forcar de novo daria dois
		// poderes diferentes. Aqui o `Math.Max(MaxKi, Ki)` acima o leva pra 1 sempre que o admin
		// chega com o tanque abaixo do cheio -- ou seja em todo caso normal e em toda a bancada. Ele
		// so continua se movendo pra quem chega SOBRECARREGADO pela tecla C, e ai a razao impressa e
		// a do corpo de verdade. No caminho normal do jogador (`Transformar`) ele se move mesmo, e deve.
		//
		// E A OUTRA SURPRESA LEGITIMA, pra nao ser reportada como bug uma segunda vez: forcar um RAMO
		// (os grades do SSJ1) nao levanta o piso dos vizinhos. O piso por ramo existe
		// (`Formas.cs:3485`), mas so vale pra forma com `PisoSobreAnterior > 0` -- o SSJ2, nao o SSJ1
		// -- e o portao dele e a MAESTRIA do tronco, nao a lista de `Liberadas`. Forcar nao move
		// maestria nenhuma, entao o multiplicador do SSJ1 e o mesmo antes e depois de forcar o Grade 2.
		// ==================================================================================================
		double mult = MultiplicadorDaForma(p);   // com o fator do cargo -- ver `MultiplicadorDaForma`
		GD.Print($"[server] {adm.Name} FORCOU {p.Name}: {anterior} -> {d.Id} "
				 + $"(x{mult:0.##}, BP {p.Ficha.BP:N0} -> {p.Ficha.expressedBP:N0})"
				 + (primeira ? "  <- ESTREIA (cena cheia)" : ""));

		Avisar(adm, $"{p.Name} agora esta em {nome} (x{mult:0.##})"
				  + (primeira ? " -- ESTREIA, a cinematica toca." : "."));
		if (p != adm) Avisar(p, $"uma vontade alheia te empurra pra {nome}.");
	}

	/// <summary>
	/// LIBERA O KI do alvo -- as duas pecas que a tecla C exige.
	///
	/// A concessao em si mora em <see cref="LiberarOKi"/> (GameServer.Skills.cs), que e a MESMA
	/// funcao que a flag de bancada `--kiteste` usa no nascimento. Aqui so ha o que e de runtime: a
	/// ordem em que as pontas se religam depois de o livro mudar.
	///
	/// ============================ A ORDEM DAS QUATRO CHAMADAS ============================
	/// `Niveis.Aplicar` escreve o `canPower` (o degrau 5) e o `AplicarEfeitos` escreve o
	/// `MeditateGivesKiRegen` (a skill). Sao canais DIFERENTES -- um vem do `niveis.json`, o outro do
	/// `skills.json` -- e o `AplicarEfeitos` termina em `Statify`, que e quem recalcula o teto de Ki
	/// com o `kicapacity` novo. Chamar so um dos dois da meio Ki liberado, que e o modo de falhar
	/// silencioso deste sistema (ver o comentario do `LiberarOKi`).
	///
	/// `MandarSkills(forcar: true)` fecha o circuito com o cliente: o degrau 5 concede os verbs
	/// `Power_Control` e `Conceal_Power` (o segundo e hoje o relaxar), e o menu so desenha a barra e o botao de relaxar
	/// quando a lista chega.
	/// ==================================================================================
	///
	/// CONFIRMA COM OS NUMEROS, e nao com "pronto". "Nao deu erro" nunca provou que os dois canais
	/// pegaram -- e estes dois ja se romperam neste projeto. Ver <see cref="ConferirKiLiberado"/>.
	/// </summary>
	private void AdminLiberarKi(ServerPlayer adm, string alvo)
	{
		if (AlvoOuQuemUsa(adm, alvo) is not { } p) return;
		// livro de corpo sem dono nao vai pra disco nenhum -- mesma guarda do `admin_skill_dar`
		if (!EhPessoa(adm, p)) return;

		LiberarOKi(p);
		p.Niveis.Aplicar(p.Ficha);
		AplicarPoderes(p);
		AplicarEfeitos(p);        // termina em `Statify`: o teto de Ki ja sai com o `kicapacity` novo
		MandarSkills(p, forcar: true);
		MandarFicha(p);

		bool ok = ConferirKiLiberado(p, "admin_liberar_ki");

		Avisar(adm, ok
			? $"{p.Name}: Ki liberado -- canPower={p.Ficha.canPower:0}, "
			  + $"MeditateGivesKiRegen={p.Ficha.MeditateGivesKiRegen:0}, "
			  + $"powerupcap={p.Ficha.powerupcap:0.00} (o C passa de 100%)."
			: $"{p.Name}: a concessao NAO pegou (canPower={p.Ficha.canPower:0}, "
			  + $"MeditateGivesKiRegen={p.Ficha.MeditateGivesKiRegen:0}) -- veja o console do servidor.");

		if (p != adm && ok) Avisar(p, "voce sente o proprio Ki se soltar: segure C pra carregar.");
	}

	/// <summary>
	/// DA OU TIRA UMA SKILL do alvo marcado -- o `Give (Skill)` e o `Take_Skill` do original.
	///
	/// ============================ O `Esquecer` ERA ORFAO ============================
	/// `SkillBook.Esquecer` existe desde que o sistema de skills nasceu e NUNCA foi chamado por
	/// ninguem. Ou seja: um presente errado (ou uma skill dada por engano) nao tinha como ser
	/// desfeito -- so editando o JSON da conta com o servidor fechado. Este verb e a porta que
	/// faltava, e e o mesmo caso do `canPower` e da API do sigilo: regra escrita, regra nao ligada.
	/// ================================================================================
	///
	/// O ARGUMENTO E "alvoId|texto", e o texto casa por TYPEPATH ou por NOME. Typepath ninguem
	/// decora; nome e o que aparece na aba de skills.
	/// </summary>
	private void AdminSkill(ServerPlayer adm, string arg, bool dar)
	{
		string[] partes = arg.Split('|', 2);
		if (AlvoOuQuemUsa(adm, partes[0]) is not { } p) return;
		if (!EhPessoa(adm, p)) return;   // livro de skill de clone nao vai pra disco nenhum
		string busca = (partes.Length > 1 ? partes[1] : "").Trim();
		if (busca.Length == 0) { Avisar(adm, "escreva o nome (ou o typepath) da skill."); return; }

		Jandirus.Core.Skills.Skill? s = _skills?.Get(busca)
			?? _skills?.Todas.FirstOrDefault(k => string.Equals(k.Nome, busca, StringComparison.OrdinalIgnoreCase));
		if (s == null) { Avisar(adm, $"nao achei skill chamada '{busca}'."); return; }

		if (dar)
		{
			if (p.Livro.Sabe(s.Path)) { Avisar(adm, $"{p.Name} ja sabe {s.Nome}."); return; }
			p.Livro.Dar(s.Path);
			Avisar(p, $"voce recebeu: {s.Nome}.");
		}
		else
		{
			if (!p.Livro.Sabe(s.Path)) { Avisar(adm, $"{p.Name} nao sabe {s.Nome}."); return; }
			p.Livro.Esquecer(s.Path);
			Avisar(p, $"voce esqueceu: {s.Nome}.");
		}

		// A MESMA TRINCA DE SEMPRE depois de mexer no livro (ver `GameServer.Skills.cs:119-124`):
		// a lista vai pro cliente, os bits de poder se refazem, e os efeitos da skill entram ou saem.
		MandarSkills(p, forcar: true);
		AplicarPoderes(p);
		AplicarEfeitos(p);
		Registrar(adm, $"{(dar ? "deu" : "tirou")} '{s.Nome}' {(dar ? "a" : "de")} {p.Name}");
		Avisar(adm, $"{s.Nome} {(dar ? "dada a" : "tirada de")} {p.Name}.");
	}

	/// <summary>
	/// OUTORGA UM CARGO ao alvo marcado, pulando os requisitos -- o `Give (Rank)` do original.
	///
	/// Hoje cargo so se consegue REIVINDICANDO, e a reivindicacao confere requisito. Sem esta
	/// porta, um cargo que ficou preso (o dono sumiu, o requisito mudou) nao tem conserto dentro
	/// do jogo. O trono continua UNICO: outorgar tira de quem estava.
	/// </summary>
	private void AdminOutorgarCargo(ServerPlayer adm, string arg)
	{
		string[] partes = arg.Split('|', 2);
		ServerPlayer? p = PorNome(partes[0]);
		string chave = (partes.Length > 1 ? partes[1] : "").Trim();
		if (p == null) { Avisar(adm, "marque alguem antes (duplo clique nele)."); return; }
		// CORPO SEM DONO NAO OCUPA TRONO. O clone da mente tem `Conta` vazia -- outorgar a ele
		// destronava o dono legitimo e gravava o trono no nome de ninguem.
		if (!EhPessoa(adm, p)) return;
		if (chave.Length == 0) { Avisar(adm, "escreva a chave do cargo (veja em Ranks)."); return; }
		// (2026-10-19) "Kaioshin Apprentice" do Give Rank do DM (`Rewards.dm:302`): nao e trono -- e o vinculo com o Kaioshin.
		if (Jandirus.Core.Ranks.AprendizDeKaioshin.EAChaveDoAdmin(chave)) { AdminDarAprendiz(adm, p); return; }

		Jandirus.Core.Ranks.RankDef? r = Jandirus.Core.Ranks.Cargos.Get(chave)
			?? Array.Find(Jandirus.Core.Ranks.Cargos.Todos,
				x => string.Equals(x.Nome, chave, StringComparison.OrdinalIgnoreCase));
		if (r == null) { Avisar(adm, $"nao existe cargo '{chave}'."); return; }

		Outorgar(r, p);
		Registrar(adm, $"outorgou o cargo '{r.Nome}' a {p.Name} ({p.Conta})");
		Avisar(adm, $"{p.Name} agora ocupa {r.Nome}.");
		// (2026-11-26, o pedido 258) quem recebe o cargo nao le que foi um admin: era "por decisao de um administrador, voce assume: X.".
		Avisar(p, $"voce assume: {r.Nome}.");
	}

	/// <summary>
	/// ESVAZIA UM TRONO -- a outra metade, que faltava inteira.
	///
	/// Dar cargo tinha tres caminhos (reivindicar, outorgar, e agora as portas novas) e TIRAR nao
	/// tinha nenhum ao alcance de uma pessoa: so a covardia e a negligencia do Deus da Destruicao
	/// destituem sozinhas. Sem isto, um cargo dado por engano -- ou o dono que virou problema --
	/// so sairia do trono passando o cargo pra outra pessoa, que e conserto que estraga outra coisa.
	///
	/// **A CHAVE, E NAO O ALVO**: destitui-se um TRONO, e o dono dele costuma estar offline (e o
	/// motivo mais comum de precisar disto). Marcar alguem exigiria que a pessoa estivesse em jogo.
	/// Ver `Destronar` -- ele avisa o mundo, tira o kit e limpa o relogio do titulo em disputa.
	/// </summary>
	private void AdminDestituirCargo(ServerPlayer adm, string arg, bool soDoAlvo = false)
	{
		// O PAINEL MANDA "alvoId|texto" (e o formato da linha inteira de botoes com campo), e este
		// verb nao usa alvo nenhum: fica com o que veio depois da barra. Aceitar as duas formas deixa
		// o comando utilizavel tambem por quem o digitar direto.
		string[] partes = arg.Split('|');
		string chave = partes[^1].Trim();
		if (chave.Length == 0) { Avisar(adm, "escreva a chave do cargo (veja em Ranks)."); return; }
		// (2026-10-19) "Kaioshin Apprentice (revogar)" (`Rewards.dm:305`): aqui o ALVO conta -- e dele que o aprendizado sai.
		if (Jandirus.Core.Ranks.AprendizDeKaioshin.EAChaveDoAdmin(chave))
		{
			AdminTirarAprendiz(adm, partes.Length > 1 && int.TryParse(partes[0], out int idDoMarcado) ? _players.GetValueOrDefault(idDoMarcado) : null);
			return;
		}

		Jandirus.Core.Ranks.RankDef? r = Jandirus.Core.Ranks.Cargos.Get(chave)
			?? Array.Find(Jandirus.Core.Ranks.Cargos.Todos,
				x => string.Equals(x.Nome, chave, StringComparison.OrdinalIgnoreCase));
		if (r == null) { Avisar(adm, $"nao existe cargo '{chave}'."); return; }

		// (2026-10-16) NUM CARGO DE VARIAS VAGAS (o Kaioshin), o ALVO do painel diz QUAL dono sai; sem alvo -- ou com um alvo que nao o
		// carrega --, sai o da primeira vaga. Ver `Destronar`.
		string quem = partes.Length > 1 && int.TryParse(partes[0], out int alvoId) && _players.TryGetValue(alvoId, out ServerPlayer? alvo)
			? alvo.Conta : "";
		// (2026-11-26, o pedido 257) O `/takerankfrom` DO CHAT promete "tira o cargo DESTE jogador": quem foi dito e nao carrega o cargo
		// fica como esta, e ninguem mais sai no lugar dele. (Pelo painel o alvo marcado e so uma dica, e sem ela sai o da primeira vaga.)
		if (soDoAlvo && !VagasDe(r).Any(v => quem.Length > 0 && _tronos.TryGetValue(v, out string? dono) && string.Equals(dono, quem, StringComparison.OrdinalIgnoreCase)))
		{
			Avisar(adm, quem.Length == 0 ? "esse jogador nao esta mais no mundo: ninguem perdeu o cargo." : $"esse jogador nao ocupa {r.Nome}: ninguem perdeu o cargo.");
			return;
		}
		// (2026-11-26, o pedido 258) O MOTIVO FICA SO NO CONSOLE DO SERVIDOR: o ex-dono e o servidor inteiro liam "(decisao de um
		// administrador (Fulano))", com o nome de quem usou o comando. Quem tirou continua no `admin.log` (o `Registrar` de baixo).
		if (!Destronar(r.Chave, $"decisao de um administrador ({adm.Name})", quem, motivoSoNoConsole: true))
		{
			Avisar(adm, $"{r.Nome} ja estava vago.");
			return;
		}
		Registrar(adm, $"destituiu o cargo '{r.Nome}'");
		Avisar(adm, r.Vagas > 1 ? $"uma vaga de {r.Nome} esta livre." : $"{r.Nome} esta vago.");
	}

	/// <summary>
	/// Mensagem particular do admin pro alvo -- o `cmd_admin_pm` do original.
	///
	/// (2026-11-26, o pedido 259) O ALVO NAO LE QUEM MANDOU NEM QUE FOI UM ADMIN: chega "[aviso] texto", a forma do aviso geral
	/// (<see cref="AdminAnunciar"/>), cujo molde no dicionario do ingles leva o texto cru. O limite e o do aviso geral: o texto que
	/// TERMINA como uma frase do jogo e traduzido pelo molde dela ("[aviso] Joca foi calado." sai "[notice] Joca has been muted.").
	/// O dono, perguntado se a mensagem perde o "[admin]" e o nome de quem mandou: *"Sim, tirar"*. Era "[admin] Fulano: texto" (medido
	/// em 2026-11-26, a `--comandosteste`: o jogador comum leu "[admin] CmdAna: oi, Joca").
	///
	/// A COPIA VAI PROS OUTROS ADMINS, como no original: PM de staff que ninguem mais ve e como o
	/// admin esconde do admin.
	/// </summary>
	private void AdminPm(ServerPlayer adm, string arg)
	{
		string[] partes = arg.Split('|', 2);
		ServerPlayer? p = PorNome(partes[0]);
		string texto = (partes.Length > 1 ? partes[1] : "").Trim();
		if (p == null) { Avisar(adm, "marque alguem antes (duplo clique nele)."); return; }
		if (!EhPessoa(adm, p)) return;   // clone nao le mensagem
		if (texto.Length == 0) { Avisar(adm, "escreva a mensagem antes."); return; }

		Avisar(p, $"[aviso] {texto}");
		Avisar(adm, $"[pra {p.Name}] {texto}");
		foreach (ServerPlayer o in Jogadores.ToList())
			if (o != adm && o != p && EhAdmin(o)) Avisar(o, $"[admin] {adm.Name} -> {p.Name}: {texto}");
	}

	private void AdminCurarTodos(ServerPlayer adm)
	{
		int n = 0;
		foreach (ServerPlayer p in Jogadores.ToList()) { Restaurar(p); n++; }
		Avisar(adm, $"{n} corpo(s) restaurados.");
		Anunciar("uma luz quente passa pelo mundo e fecha todas as feridas.");
	}

	/// <summary>O `KO_All_in_View`: so quem esta na MINHA zona, e nunca eu.</summary>
	private void AdminNocautearTodos(ServerPlayer adm)
	{
		int n = 0;
		foreach (ServerPlayer p in ZoneList(adm.Zone.Hash).ToList())
		{
			if (p == adm || p.Ficha.dead) continue;
			Nocautear(p);
			n++;
		}
		Avisar(adm, n == 0 ? "nao ha mais ninguem de pe por aqui." : $"{n} caiu(ram).");
	}

	private void AdminTrazerTodos(ServerPlayer adm)
	{
		int n = 0, mortos = 0;
		foreach (ServerPlayer p in Jogadores.ToList())
		{
			if (p == adm) continue;
			if (MortoNaoFicaDePeEm(p, adm.Zone)) { mortos++; continue; }
			MoveToZone(p.Id, adm.Zone, adm.Pos);
			Avisar(p, "uma forca invisivel te puxa.");
			n++;
		}
		Avisar(adm, mortos == 0 ? $"{n} jogador(es) trazidos." : $"{n} jogador(es) trazidos; {mortos} morto(s) ficaram no Outro Mundo.");
	}

	/// <summary>
	/// (2026-10-23) O TRAZER NAO LEVA O MORTO PRA ONDE A ALMA NAO FICA DE PE. O dono escolheu a regra do DM pra alma fora do Outro
	/// Mundo -- ela volta pra mesa do Enma (`PuxarAAlmaPerdida`) --, entao trazer um morto pra junto dos vivos so o faria piscar la e
	/// voltar; antes ele ficava deitado pra sempre. A pergunta e a do `MortoDePe`, feita no DESTINO: o Outro Mundo e a mente aceitam
	/// o morto, e o passe e a passagem vao com ele. Lido pela linha do conserto nos dois verbs.
	/// </summary>
	private bool MortoNaoFicaDePeEm(ServerPlayer p, ZoneKey destino) =>
		!TrazerLevaMortoDeTeste && p.Ficha.dead && !Alem.MortoDePe(true, destino.Name) && !p.EmVisita && !p.EmPassagem;

	/// <summary>
	/// DEFEITO INJETADO (`--alemteste` 9e): o Trazer e o Trazer todos voltam a levar o morto pra junto dos vivos -- o jogo de antes de
	/// 2026-10-23. Lido pelo <see cref="MortoNaoFicaDePeEm"/>. Falso em jogo, sempre.
	/// </summary>
	internal bool TrazerLevaMortoDeTeste;

	/// <summary>
	/// DESFAZ A DESTRUICAO da minha zona -- o `Restaurar_Planeta` do original.
	///
	/// O buraco no chao e guardado num conjunto por zona (`_cenarioCaido`) e mandado ao cliente
	/// como uma lista de celulas caidas; nao ha "descaida" no protocolo, entao o conserto e
	/// esvaziar o conjunto e mandar todo mundo da zona recarregar o mapa. Recarregar e caro, mas
	/// isto e um verb de admin: acontece uma vez, quando alguem quis o cenario de volta.
	///
	/// A COLISAO VOLTA SOZINHA porque a queda nunca escreveu no dado do disco: `Abrir` poe a
	/// celula numa camada por cima, e `Fechar` tira dela (ver `ZoneCollision._abertas`). Foi essa
	/// separacao, feita pras portas, que deixou este verb ser oito linhas em vez de um recarregador
	/// de mapa.
	/// </summary>
	private void AdminConsertarCenario(ServerPlayer adm)
	{
		if (!_cenarioCaido.TryGetValue(ChaveDeEstado(adm.Zone), out HashSet<(int X, int Y)>? caidas) || caidas.Count == 0)
		{
			Avisar(adm, "esta zona nao tem cenario quebrado.");
			return;
		}

		int n = caidas.Count;
		// OS DOIS MAPAS DO SERVIDOR, como na queda (`AbrirACelulaCaida`): o que barra o corpo e o que
		// barra a vista. O do cliente e ele mesmo que refecha, ao receber a limpeza. E pelo funil de
		// qualquer zona -- o catalogo so conhece mapa de arquivo, e o estrago de um mundo sorteado
		// ficava aberto depois do "refeito".
		ZoneCollision? mapa = MapaDaZonaOuCatalogo(adm.Zone), vista = MapaDaVista(adm.Zone);
		foreach ((int x, int y) in caidas)
		{
			mapa?.Fechar(x, y);
			vista?.Fechar(x, y);
		}
		caidas.Clear();

		// A MOBILIA DO MAPA QUE CAIU VOLTA JUNTO. A celula dela estava nesta lista (`ACelulaDaObraCaiu`) e acabou de
		// ser refechada -- sem a obra de volta, ficaria uma parede sem desenho ate o proximo boot.
		int repostas = _catalogo?.Get(adm.Zone) is { } entrada ? PorMobiliaDoMapa(entrada, soAQueFalta: true).Postas : 0;
		if (repostas > 0) MandarObras(adm.Zone);

		// (2026-12-15, o pedido 393) Casas restauradas tambem respeitam bases de jogador erguidas nas ruinas.
		PreservarBaseNosBairros(_bases.GetValueOrDefault(adm.Zone.Hash) ?? new BaseDaZona { Zona = adm.Zone });
		MandarLimpezaDeCenario(adm.Zone);

		// AS PORTAS TEM QUE SER REENVIADAS. O cliente NAO guarda o estado delas -- "o estado de
		// porta e do MAPA", diz o comentario do `PortasMudaram` -- e refazer o cenario joga a cena
		// fora e instancia outra do disco, onde toda porta nasce fechada. Sem esta volta, uma porta
		// que estava aberta apareceria fechada pra quem estava na zona, e so voltaria ao normal
		// quando alguem encostasse nela. E a mesma razao pela qual `MoveToZone` ja manda a lista.
		foreach (ServerPlayer p in ZoneList(adm.Zone.Hash))
		{
			// (2026-12-15, o pedido 393) O retrato das portas fecha tudo primeiro. Reabrir os lotes de bases antigas depois dele.
			MandarPortas(p);
			if (caidas.Count > 0) MandarCenario(p);
			Avisar(p, "o chao se refaz sob os seus pes.");
		}
		Avisar(adm, $"{n} celula(s) de cenario restauradas."
					+ (repostas > 0 ? $" {repostas} peca(s) da mobilia do mapa voltaram ao lugar." : ""));
	}

	private void AdminSalvarTudo(ServerPlayer adm)
	{
		int n = GravarTudoAgora();
		Avisar(adm, $"{n} personagem(ns), o mundo e os cargos foram gravados.");
		Registrar(adm, "forcou o save de tudo");
	}

	/// <summary>O "Save All": cada jogador no mundo, o mundo, as bases e os cargos. O verb do painel e o `salvar` do terminal.</summary>
	/// <returns>Quantos personagens foram gravados.</returns>
	private int GravarTudoAgora()
	{
		int n = 0;
		foreach (ServerPlayer p in Jogadores.ToList()) { Persistir(p); n++; }
		GravarMundo();
		GravarLivroDoMundo412();
		GravarBasesSeMudou();
		SalvarCargos();
		SalvarSagas();   // (2026-10-18) e as sagas -- ver `GameServer.Sagas.cs`
		return n;
	}

	/// <summary>
	/// O `Announce` do original: uma linha do servidor pra TODO MUNDO, sem canal de personagem.
	/// Vai no canal de sistema de proposito -- e o mundo falando, nao um jogador.
	/// (2026-12-11, o pedido 373) ...E NUM TOM SO DELE, o `Fala.AnuncioDoAdmin` (<see cref="AnunciarDoAdmin"/>): a linha vermelha e grande
	/// no chat, na aba Sistema, e a tela do meio de quem joga -- a frase, o video e o som do anuncio (`AnuncioNaTela`).
	/// </summary>
	private void AdminAnunciar(ServerPlayer adm, string texto)
	{
		texto = texto.Trim();
		if (texto.Length == 0) { Avisar(adm, "escreva o aviso antes."); return; }
		AnunciarDoAdmin($"[aviso] {texto}");   // (2026-12-11, o pedido 373) o tom do anuncio: a linha vermelha e a tela do meio
		Registrar(adm, $"anunciou: {texto}");
	}

	private void Anunciar(string texto)
	{
		foreach (ServerPlayer p in Jogadores.ToList()) Avisar(p, texto);
	}

	/// <summary>
	/// (2026-12-11, o pedido 373) O ANUNCIO DO ADMIN PRA TODO MUNDO, no tom `Fala.AnuncioDoAdmin` -- o dono: *"faca com q announcement de adm
	/// apareca no meio da tela dos jogadores e nao so no chat"*. Falam nele so o <see cref="AdminAnunciar"/> (o `/announce` e o cartao "Aviso
	/// ao servidor") e o `anunciar` do terminal (`TerminalAnunciar`); os outros recados pra todo mundo (a cura geral, o cargo, o torneio, o
	/// desligar) ficam no `Anunciar`, no Sistema. O tom e novo no protocolo: a digital muda, e o DBJ.exe sobe junto com o servidor.
	/// </summary>
	private void AnunciarDoAdmin(string linha)
	{
		foreach (ServerPlayer p in Jogadores.ToList()) Avisar(p, linha, Protocol.Fala.AnuncioDoAdmin);
	}

	// =====================================================================
	// INFORMACAO -- os verbs que existem pra ENXERGAR
	// =====================================================================
	/// <summary>
	/// A FICHA COMPLETA DO ALVO, sem sigilo. E o `Assess` do original, e e o verb de admin que
	/// mais importa: sem ele o administrador enxerga "???" no BP como qualquer um, e nao tem como
	/// julgar uma denuncia de trapaca.
	///
	/// Este e o UNICO lugar do servidor que imprime o BP alheio sem passar pelo scouter. Ver
	/// `GameServer.Sigilo.cs` -- a regra continua valendo pro resto do jogo.
	/// </summary>
	private void AdminFicha(ServerPlayer adm, string alvo)
	{
		if (AlvoOuQuemUsa(adm, alvo) is not { } p) return;

		Avisar(adm, $"-- {p.Name} --");
		Avisar(adm, $"  conta '{p.Conta}' slot {p.Slot + 1} · {p.Race}/{p.Ficha.Class} · {p.Genero} · {Jandirus.Core.Races.Envelhecimento.Anos(p.Idade)}"
				  + (p.Linhagem.Length > 0 ? $" · {p.Linhagem}" : ""));
		Avisar(adm, $"  BP {p.Ficha.BP:N0} (expresso {p.Ficha.expressedBP:N0})");
		Avisar(adm, $"  vida {p.Ficha.HP:0}% · Ki {p.Ficha.Ki:N0}/{p.Ficha.MaxKi:N0}"
				  + (p.Ficha.dead ? " · MORTO" : p.Ficha.KO ? " · NOCAUTEADO" : ""));
		// OS NOMES PELO FUNIL, e a lista de maestrias e o lugar onde isso mais se ve: uma linha que
		// diz "Super Saiyajin 100%" ao lado de uma aba que chama a mesma forma de "Grade 4" e a
		// ferramenta do admin discordando do jogo. Ver `Catalogo.NomeDe(FormaDef, Maestrias)`.
		Avisar(adm, $"  forma {(p.Forma.Def is { } fd ? Catalogo.NomeDe(fd, p.Forma.Maestria) : p.Forma.Atual)}"
				  + (p.Forma.Maestria.Todas.Any()
					 ? " · maestrias " + string.Join(", ", p.Forma.Maestria.Todas
						 .Where(m => m.V > 0)
						 .Select(m => $"{(Catalogo.Def(m.Id) is { } md ? Catalogo.NomeDe(md, p.Forma.Maestria) : m.Id)} {m.V:0}%"))
					 : ""));
		// O KI DIVINO: o requisito PESSOAL (que o jogador nunca ve em numero), o medidor e a maestria -- ver `GameServer.GodKi.cs`.
		Avisar(adm, LinhaDoKiDivinoPraAdmin(p));
		// O GANHO DE PODER: o multiplicador dos marcos e as etiquetas ja pagas -- ver `GameServer.MarcosDeForma.cs`.
		Avisar(adm, LinhaDoGanhoPraAdmin(p));
		Avisar(adm, $"  skills {p.Livro.Aprendidas.Count} · marcos {p.Livro.MarcosLivres}/{p.Livro.MarcosTotais}");
		Avisar(adm, $"  tech {p.Ficha.techskill:0.#} · zeni {p.Ficha.Zeni:N0}");
		Avisar(adm, $"  em {p.Zone.Name} ({p.Pos.X / ZoneCollision.TileSize:0},{p.Pos.Y / ZoneCollision.TileSize:0})"
				  + (EstaOculto(p.Id) ? " · INVISIVEL" : "")
				  + (EstaCalado(p) ? " · CALADO" : ""));

		var partido = p.Combate.Corpo.Partes.Where(m => m.Decepado || m.Vida < m.VidaMax).ToList();
		if (partido.Count > 0)
			Avisar(adm, "  corpo: " + string.Join(", ", partido.Select(
				m => $"{m.Nome} {(m.Decepado ? "DECEPADO" : $"{m.Vida / m.VidaMax * 100:0}%")}")));
	}

	/// <summary>O `AssessAll` + `BP_Lists`: quem esta no mundo, do mais forte pro mais fraco.</summary>
	private void AdminFichaDeTodos(ServerPlayer adm)
	{
		Avisar(adm, $"-- {Jogadores.Count()} no mundo, por poder --");
		foreach (ServerPlayer p in Jogadores.OrderByDescending(p => p.Ficha.expressedBP))
			Avisar(adm, LinhaDaListaDoAdmin(p.Ficha.expressedBP, p.Name, p.Race, p.Zone.Name, p.Ficha.dead, p.Ficha.KO));
	}

	/// <summary>
	/// (2026-12-06, o pedido 303) UMA LINHA DA LISTA DO ADMIN, do mais forte pro mais fraco -- a irma da linha do Who (`LinhaDoQuem`). O
	/// "em" de antes nao tinha palavra de 3 letras pro tradutor achar o molde (`Tradutor.PesoMinimo`), e a linha saia em portugues pra
	/// quem joga em ingles; o "esta em" e a ancora, a mesma do Who. A bancada `--traducaoteste` le.
	/// </summary>
	internal static string LinhaDaListaDoAdmin(double bp, string nome, string raca, string zona, bool morto, bool nocaute) =>
		$"  {bp,16:N0}  {nome} ({raca}) está em {zona}" + (morto ? " [morto]" : nocaute ? " [KO]" : "");

	/// <summary>O `Races()`: quantos de cada raca estao jogando agora.</summary>
	private void AdminRacas(ServerPlayer adm)
	{
		if (!Jogadores.Any()) { Avisar(adm, "nao ha ninguem no mundo."); return; }
		Avisar(adm, "-- racas no mundo --");
		foreach (IGrouping<string, ServerPlayer> g in Jogadores
			.GroupBy(p => p.Race).OrderByDescending(g => g.Count()))
			Avisar(adm, $"  {g.Key}: {g.Count()}");
	}

	/// <summary>
	/// O `AllIPs()`: de onde cada um esta conectado. E o verb com que se descobre que duas contas
	/// que trocam itens entre si sao a mesma pessoa.
	/// </summary>
	private void AdminIps(ServerPlayer adm)
	{
		Avisar(adm, "-- enderecos --");
		foreach (ServerPlayer p in Jogadores.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase))
			Avisar(adm, $"  {p.Name} ({p.Conta}): {p.Peer?.Address.ToString() ?? "?"}"
					  + (EhHost(p.Peer) ? "  [host]" : ""));
	}

	/// <summary>
	/// O `Galaxy_Status` do original, com o que ESTE port tem: a seed do universo, onde cada um
	/// esta e quais planetas existem por perto de mim.
	/// </summary>
	private void AdminGalaxia(ServerPlayer adm)
	{
		Avisar(adm, $"-- galaxia (seed {SeedDoUniverso}) --");
		Avisar(adm, $"  zonas com gente: {Jogadores.Select(p => p.Zone.Name).Distinct().Count()}");
		Avisar(adm, $"  construcoes de pe: {_noChao.Count}");

		if (!Espaco.EhEspaco(adm.Zone))
		{
			Avisar(adm, "  (entre no espaco pra ver os planetas por perto)");
			return;
		}
		ChunkId c = ChunkId.De(adm.Pos);
		Avisar(adm, $"  voce esta na chunk {c}");
		foreach (PlanetaNoEspaco pn in Espaco.PorPerto(SeedDoUniverso, c))
			Avisar(adm, $"  {pn.Nome}{(pn.Premade ? " (pre-feito)" : "")} raio {pn.Raio:0} seed {pn.Seed}");
	}

	/// <summary>
	/// O `Invisible()` do original. Usa a MESMA invisibilidade da tecnica -- o conjunto
	/// `_invisiveis` que o snapshot ja consulta --, entao nao ha um segundo caminho de "sumir"
	/// pra manter em sincronia.
	/// </summary>
	private void AdminInvisivel(ServerPlayer adm)
	{
		if (_invisiveis.Remove(adm.Id))
		{
			adm.Ficha.isconcealed = false;
			MandarEfeito(adm, "invisivel", 0);
			Avisar(adm, "voce volta a ser visto.");
			return;
		}

		// AS TRES COISAS, e nao so o conjunto.
		//
		// A tecnica de invisibilidade faz tres: entra em `_invisiveis`, escreve `isconcealed` e
		// manda o efeito pro cliente. Este verb fazia so a primeira -- e o resultado era pior que
		// incompleto: o tick das tecnicas varre `_invisiveis` e COBRA Ki de quem esta la, entao o
		// admin sangrava energia sem ter usado tecnica nenhuma e era chutado do conjunto assim que
		// o Ki baixava. A invisibilidade de admin caia sozinha, com uma mensagem de tecnica.
		//
		// (O dreno continua: e o mesmo conjunto e a mesma regra. Um poder de admin sem custo pediria
		// um conjunto proprio que o tick nao varresse -- e isso e outra mecanica, nao este verb.)
		_invisiveis.Add(adm.Id);
		adm.Ficha.isconcealed = true;
		MandarEfeito(adm, "invisivel", -1);
		Avisar(adm, "ninguem mais te ve. (a invisibilidade consome Ki, como a tecnica)");
	}
}
