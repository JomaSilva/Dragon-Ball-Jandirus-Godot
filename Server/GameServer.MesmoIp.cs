namespace Jandirus.Server;

/// <summary>
/// ============================ DO MESMO IP NADA RENDE (dono, 2026-10-27, o pedido 110) ============================
/// O pedido dos jogadores: *"alt farming (BATTLE POWER WISE) shouldnt be allowed, make them give 0 bp to each other if in the same ip"*. E a
/// resposta do dono, mais larga: *"personagens com mesmo ip n conseguiriam fazer nada entre eles, nem gerar raiva, nem dar bp, nem dar
/// unlocked, nem zenkai absolutamente nada pra balancear"*.
///
/// UMA PERGUNTA, NOS FUNIS: dois corpos de PESSOA conectados do mesmo endereco. Ela entra onde um personagem rende alguma coisa a outro:
///   * a LUTA (`FatorDaLuta`, os dois lados de todo golpe -- soco, ki e tecnica): zero;
///   * a DERROTA (`AoPerderALuta`): nem Zenkai, nem o luto de quem viu, nem o do aliado, nem convivio, nem sucessao -- a fusao que se desfaz
///     na queda continua, que e do corpo;
///   * o LUTO DE QUEM ASSISTE (`LutoNaVizinhanca`): ninguem se enfurece por um corpo da propria conexao, caido ou algoz;
///   * LIBERAR O POTENCIAL de outro (`LiberarOPotencial`, o ritual do Kaioshin -- o dono tirou ate as coisas de profissao);
///   * a LICAO (skill e tecnica inventada), o MESTRE e o despertar assistido, e o SAQUE de quem esta caido.
/// (2026-11-01, o pedido 212) E NADA SE USA UM NO OUTRO -- o dono: *"N permita personagens de mesmo ip usarem revive , potential unlock
/// ou qualquer coisa no outro"*. Ver <see cref="UsoNoMesmoIp"/>.
/// O endereco e o do pacote (`NetPeer.Address`); NPC e corpo sem conexao nao tem, e nunca e "do mesmo IP". A bancada da um endereco de
/// mentira aos corpos forjados (<see cref="IpDeTeste"/>).
/// ====================================================================================================================
/// </summary>
public sealed partial class GameServer
{
	// (2026-12-16, o pedido 413) O servidor compara o endereco da conexao, sem a porta. IPv4 mapeado e IPv4 nativo sao o mesmo IP.
	private const string MotivoIp413 = "Já há um personagem em jogo neste IP. Desconecte o outro personagem e tente novamente.";

	private static bool MesmoEndereco413(System.Net.IPAddress a, System.Net.IPAddress b) =>
		(a.IsIPv4MappedToIPv6 ? a.MapToIPv4() : a).Equals(b.IsIPv4MappedToIPv6 ? b.MapToIPv4() : b);

	private bool RecusarSegundoCorpo413(LiteNetLib.NetPeer peer)
	{
#if DEBUG
		// (2026-12-16, o pedido 413) Os clientes locais de outras provas rodam no mesmo processo do servidor de teste.
		if (!_provaDeEntrada413 && ProcessoDeBancada.Value && System.Net.IPAddress.IsLoopback(peer.Address)) return false;
#endif
		// (2026-12-16, o pedido 413) O mesmo laco recebe a escolha e conclui a entrada. O Drop ja remove a conexao, inclusive na queda.
		foreach (var ativo in _byPeer.Keys)
		{
			if (ativo == peer || !MesmoEndereco413(peer.Address, ativo.Address)) continue;
			Recusar(peer, MotivoIp413);
			return true;
		}
		return false;
	}

#if DEBUG
	private bool _provaDeEntrada413;

	// (2026-12-16, o pedido 413) Clientes reais no mesmo IP, contas e portas diferentes. A escolha do vencedor fica a cargo do servidor.
	private void RodarPortaIp413(int porta)
	{
		int bons = 0, ruins = 0;
		void Conferir(bool ok, string nome)
		{
			if (ok) { bons++; Godot.GD.Print($"[portaip] OK {nome}"); }
			else { ruins++; Godot.GD.PrintErr($"[portaip] FALHA {nome}"); }
		}
		var a = new ClienteCruDeTeste();
		var b = new ClienteCruDeTeste();
		var mesa = new MesaDeClientesCrus(this, porta, a, b);
		string sufixo = new(Enumerable.Range(0, 7).Select(_ => (char)('a' + Random.Shared.Next(26))).ToArray());
		string primeira = "bancada_ipa_" + sufixo, segunda = "bancada_ipb_" + sufixo;
		bool Selecionar(ClienteCruDeTeste c, string conta) => mesa.Entra(c) && mesa.Loga(c, conta, 8000) && c.Slots != null;
		static bool Resolvido(ClienteCruDeTeste c) => c.NoMundo || c.Recusa != null;
		int Quantos() => (mesa.CorpoDe(primeira) == null ? 0 : 1) + (mesa.CorpoDe(segunda) == null ? 0 : 1);
		_provaDeEntrada413 = true;
		try
		{
			var local = System.Net.IPAddress.Loopback;
			var seis = System.Net.IPAddress.Parse("2001:db8::1");
			Conferir(MesmoEndereco413(local, local.MapToIPv6()) && MesmoEndereco413(local.MapToIPv6(), local), "IP1. IPv4 mapeado nao duplica a vaga");
			Conferir(MesmoEndereco413(seis, System.Net.IPAddress.Parse("2001:0db8:0:0:0:0:0:1"))
				&& !MesmoEndereco413(seis, System.Net.IPAddress.Parse("2001:db8::2"))
				&& !MesmoEndereco413(local, System.Net.IPAddress.Parse("127.0.0.2")), "IP2. IPs diferentes continuam livres");
			bool pronto = Selecionar(a, primeira) && Selecionar(b, segunda) && a.PortaLocal != b.PortaLocal
				&& mesa.ParDe(a) is { } um && mesa.ParDe(b) is { } dois && um.Address.Equals(dois.Address);
			Conferir(pronto && Quantos() == 0, "IP3. selecao simultanea nao ocupa a vaga");
			if (!pronto) throw new InvalidOperationException("selecao");
			a.CriarPersonagem(0, FichaDeClienteCru("Um" + sufixo));
			bool entrou = mesa.Bombeia(() => Resolvido(a), 8000) && a.NoMundo && Quantos() == 1;
			Conferir(entrou, "IP4. o primeiro entra sozinho");
			if (!entrou) throw new InvalidOperationException("primeiro");
			var original = mesa.CorpoDe(primeira);
			b.CriarPersonagem(0, FichaDeClienteCru("Dois" + sufixo));
			bool respondeu = mesa.Bombeia(() => Resolvido(b), 8000);
			Conferir(respondeu && b.Recusa == MotivoIp413 && !b.NoMundo && mesa.NoDisco(segunda) == null && Quantos() == 1
				&& original == mesa.CorpoDe(primeira), "IP5. criacao barrada sem gravar nem expulsar o primeiro");
			bool saiu = mesa.SaiDoJogo(a, primeira);
			if (!b.NoMundo) b.CriarPersonagem(0, FichaDeClienteCru("Dois" + sufixo));
			Conferir(saiu && mesa.Bombeia(() => b.NoMundo, 8000) && Quantos() == 1, "IP6. sair libera a criacao no mesmo cliente");
			if (!Selecionar(a, primeira)) throw new InvalidOperationException("volta");
			original = mesa.CorpoDe(segunda);
			a.EscolherSlot(0);
			respondeu = mesa.Bombeia(() => Resolvido(a), 8000);
			Conferir(respondeu && a.Recusa == MotivoIp413 && !a.NoMundo && Quantos() == 1 && original == mesa.CorpoDe(segunda),
				"IP7. personagem salvo tambem precisa de IP livre");
			saiu = mesa.SaiDoJogo(b, segunda);
			if (!a.NoMundo) a.EscolherSlot(0);
			Conferir(saiu && mesa.Bombeia(() => a.NoMundo, 8000) && Quantos() == 1, "IP8. a vaga volta sem recomecar a sessao");
			if (!mesa.SaiDoJogo(a, primeira) || !Selecionar(a, primeira) || !Selecionar(b, segunda)) throw new InvalidOperationException("dupla");
			a.EscolherSlot(0);
			b.EscolherSlot(0);
			respondeu = mesa.Bombeia(() => Resolvido(a) && Resolvido(b), 8000);
			Conferir(respondeu && (a.NoMundo ^ b.NoMundo) && (a.NoMundo ? b : a).Recusa == MotivoIp413 && Quantos() == 1,
				"IP9. duas escolhas juntas deixam so um personagem conectado");
		}
		catch (Exception ex) { Conferir(false, "execucao   " + ex); }
		finally { mesa.Fecha(); _provaDeEntrada413 = false; }
		Godot.GD.Print($"[portaip] ================ {bons} OK, {ruins} FALHA(S) ================");
	}
#endif

	/// <summary>SO PRA BANCADA: o endereco de um corpo forjado (que nao tem conexao). Vazio em jogo.</summary>
	internal readonly Dictionary<int, string> IpDeTeste = [];

	/// <summary>O endereco de onde este corpo joga, ou nulo (NPC, corpo sem conexao).</summary>
	private string? IpDe(ServerPlayer p) => p.Peer?.Address?.ToString() ?? IpDeTeste.GetValueOrDefault(p.Id);

	/// <summary>
	/// NO PROCESSO DE BANCADA A REGRA SO VALE QUANDO A BANCADA DELA PEDE (a `--mesmoipteste`): as outras ligam DOIS CLIENTES CRUS pelo
	/// loopback (a `--ganhoteste` mede a troca de golpes entre eles) -- e os dois vem do 127.0.0.1, que e o mesmo IP. E o mesmo molde da
	/// Sala fechada (`SalaFechadaNaBancadaDeTeste`). Em jogo, sempre valendo.
	/// </summary>
	internal static bool MesmoIpNaBancadaDeTeste;

	/// <summary>Estes dois corpos sao personagens jogados da MESMA conexao (o mesmo IP)? Um corpo consigo mesmo nao conta.</summary>
	internal bool MesmoIp(ServerPlayer? a, ServerPlayer? b) =>
		(!ProcessoDeBancada.Value || MesmoIpNaBancadaDeTeste)
		&& a != null && b != null && a != b && EhPessoa(a) && EhPessoa(b) && IpDe(a) is { } ia && ia == IpDe(b);

	/// <summary>O que ouve quem tenta render alguma coisa a um personagem da propria conexao.</summary>
	internal const string FraseDoMesmoIp =
		"vocês jogam da mesma conexão (o mesmo IP): entre personagens da mesma conexão nada rende -- nem treino, nem raiva, nem Zenkai, nem lição.";

	/// <summary>
	/// (2026-11-01, o pedido 212) ESTE CORPO E DA MESMA CONEXAO DE QUEM USA ALGUMA COISA NELE? A pergunta UNICA das portas em que um personagem
	/// usa algo EM outro: a tecnica que acha o alvo sozinha (`AlvoDeTecnica`: o revive de cargo, as absorcoes...) o pula; a cura, a oferta
	/// do potencial, a juventude, o corpo que fica, a chave da Sala, o Anciao, o herdeiro, a telepatia, o observar, o alvo do Instant
	/// Transmission, os brincos, a fusao e os desejos pra outro o recusam com a frase (<see cref="RecusaPeloMesmoIp"/>); as caronas, o agarrado
	/// que viaja, o convite da Genkidama e o aprendiz do Kaioshin o deixam de fora. O que ja era do pedido 110 (a luta, a derrota, o luto, o
	/// ritual do potencial, a licao, o mestre, o saque) continua no <see cref="MesmoIp"/>.
	/// </summary>
	internal bool UsoNoMesmoIp(ServerPlayer quem, ServerPlayer? alvo) => MesmoIp(quem, alvo);

	/// <summary>
	/// (2026-11-01, o pedido 212) A RECUSA NA PORTA: verdadeiro (e quem usou ouve a frase) quando o alvo e da mesma conexao -- quem chama so
	/// sai, antes de mexer em qualquer coisa.
	/// </summary>
	internal bool RecusaPeloMesmoIp(ServerPlayer quem, ServerPlayer? alvo)
	{
		if (!UsoNoMesmoIp(quem, alvo)) return false;
		Avisar(quem, FraseDoUsoNoMesmoIp);
		return true;
	}

	/// <summary>(2026-11-01, o pedido 212) O que ouve quem tenta usar alguma coisa num personagem da propria conexao.</summary>
	internal const string FraseDoUsoNoMesmoIp =
		"vocês jogam da mesma conexão (o mesmo IP): um personagem não usa nada no outro da mesma conexão.";

	/// <summary>(2026-11-01, o pedido 212) O motivo curto, pra lista que ja diz "não dá: ..." (o aprendiz do Kaioshin).</summary>
	internal const string MotivoDoMesmoIp = "vocês jogam da mesma conexão (o mesmo IP)";

	/// <summary>
	/// (2026-11-01, o pedido 212) Quando cada corpo ouviu a frase pela tecnica que acha o alvo sozinha (relogio do servidor): o revive procura
	/// DUAS vezes (o morto, e depois quem esta ao lado), e a frase sai uma.
	/// </summary>
	private readonly Dictionary<int, long> _ultimaFraseDoUsoNoMesmoIp = [];

	/// <summary>A frase do <see cref="FraseDoUsoNoMesmoIp"/>, no maximo uma vez a cada dois segundos por corpo.</summary>
	private void AvisarDoUsoNoMesmoIpUmaVez(ServerPlayer quem)
	{
		long agora = NowMs();
		if (_ultimaFraseDoUsoNoMesmoIp.TryGetValue(quem.Id, out long antes) && agora - antes < 2_000) return;
		_ultimaFraseDoUsoNoMesmoIp[quem.Id] = agora;
		Avisar(quem, FraseDoUsoNoMesmoIp);
	}
}
