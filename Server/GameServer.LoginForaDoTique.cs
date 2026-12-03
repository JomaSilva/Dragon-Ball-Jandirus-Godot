using Godot;
using LiteNetLib;

namespace Jandirus.Server;

/// <summary>
/// ============================ A CONTA DA SENHA FORA DA THREAD DO JOGO -- o pedido 243 do dono, 2026-11-23 ============================
/// *"as vezes tem uns problemas de lag quando tem umas 20 a 30 pessoas jogando (n e lag constante, e so as vezes)"*.
///
/// O QUE ERA: a senha e guardada como sal + hash de PBKDF2-SHA256 com 100 mil rodadas (`AccountStore`), e o `Login` fazia essa conta
/// dentro da leitura da rede -- na thread do jogo, a mesma do tique. Cada login (e cada senha errada, e cada conta nova) segurava o
/// mundo de todos pelo tempo da conta: medido em 2026-11-23 na `--cargateste` (cinco corridas), 15 a 16 ms por login nesta maquina
/// (65 no primeiro do processo); fora da thread do jogo, a leitura da rede que atende o login de uma conta que existe custa 0,9 a
/// 1,0 ms. (A conta NOVA ainda grava o arquivo dela na thread do jogo: 6 ms, e o que o disco demorar.)
///
/// A REGRA: o `Login` confere o que sempre conferiu, le a conta do disco e PEDE a conta da senha
/// (<see cref="PedirAContaDaSenha"/>): ela roda numa thread do pool, uma por vez (uma fila: mil pedidos nao ocupam mais que um
/// nucleo), e so recebe a senha, o sal e o hash -- nenhum objeto do servidor. Quando fica pronta, a leitura da rede seguinte
/// (<see cref="ConcluirOsLoginsProntos"/>, chamado do `LerARede`) fecha o login na thread do jogo, pelo `FecharOLogin`.
///
/// O QUE O `FecharOLogin` REFAZ, porque o servidor andou enquanto a conta rodava (um quadro, mais o tempo dela): a conta ja
/// conectada, e a LEITURA da conta -- o objeto que fica vivo e o do disco daquele instante, e a conta feita so vale pro sal e o
/// hash com que foi feita. Mudou no meio (a senha trocada no terminal, a conta criada por outra conexao, o arquivo que sumiu):
/// "login interrompido -- tente de novo". A limpeza total derruba quem esta no meio do login (`DerrubarTodoMundoParaALimpeza`).
/// (2026-11-23, o pedido 244: o arquivo que fica ILEGIVEL no meio tem a recusa dele, e nada e gravado -- `GameServer.PortaDoLogin.cs`.)
///
/// O QUE ESTA REGRA NAO FAZ: a fila de senhas nao tem teto -- cem conexoes mandando login fazem o centesimo esperar cem contas
/// (antes o MUNDO parava as cem); e numa maquina de um nucleo so a conta divide o nucleo com o jogo: o tique fica mais lento
/// enquanto ela roda, em vez de parar.
///
/// O QUE NAO MUDA: as recusas e as frases; a conta antiga sem senha, que entra sem conta nenhuma; a ordem senha -> banimento; o
/// que o jogador ve (a resposta chega ate um quadro depois). Quem cai no meio some da lista (<see cref="Drop"/>) e a conta dele,
/// quando acaba, nao e de ninguem. Um par so tem um login em curso: o segundo pedido dele e ignorado, como o de quem ja logou.
/// ====================================================================================================================================
/// </summary>
public sealed partial class GameServer
{
	/// <summary>
	/// DEFEITO INJETADO (bancada `--cargateste`): a conta da senha roda na thread do jogo, dentro do `Login` -- o jogo de antes do
	/// pedido 243. Lido pelo <see cref="PedirAContaDaSenha"/>. Falso em jogo, sempre.
	/// </summary>
	internal static bool SenhaNaThreadDoJogoDeTeste;

	/// <summary>
	/// A CONTA DA SENHA, FEITA: se a conta nao existia quando o login chegou (<paramref name="Nova"/>: o sal e o hash sao os que ela
	/// vai ganhar) ou, existindo, se a senha confere com o sal e o hash que ela tinha.
	/// </summary>
	private readonly record struct ContaDaSenha(bool Nova, bool Confere, string Sal, string Hash);

	/// <summary>Um login esperando a conta da senha. A <paramref name="Ordem"/> e a do pedido: e nela que os prontos fecham.</summary>
	private sealed record LoginEmCurso(string Conta, Task<ContaDaSenha> Tarefa, long Ordem);

	/// <summary>Quem mandou o login e espera a conta da senha. A chave e o par: um login em curso por conexao.</summary>
	private readonly Dictionary<NetPeer, LoginEmCurso> _loginsEmCurso = [];
	private readonly List<(long Ordem, NetPeer Peer)> _loginsProntos = [];
	private long _loginsPedidos;

	/// <summary>A ultima conta da senha pedida: a seguinte so comeca quando ela acaba.</summary>
	private Task _filaDeSenhas = Task.CompletedTask;

	/// <summary>Quantos logins esperam a conta da senha, e quantas contas de senha ja foram pedidas a fila -- pra bancada.</summary>
	internal int LoginsEmCursoDeTeste => _loginsEmCurso.Count;
	internal long SenhasPedidasDeTeste => _loginsPedidos;

	/// <summary>
	/// O `Login` chegou ate a senha: pede a conta dela fora da thread do jogo. <paramref name="acc"/> e a conta lida agora (nula =
	/// nao existe: a conta nasce com esta senha); dela so saem o sal e o hash, como texto.
	/// </summary>
	private void PedirAContaDaSenha(NetPeer peer, string conta, string senha, AccountSave? acc)
	{
		bool nova = acc == null;
		string sal = acc?.Sal ?? "", hash = acc?.Hash ?? "";

		// CONTA ANTIGA, SEM SENHA: nao ha conta a fazer (`AccountStore.Confere` a deixa entrar), e o login fecha aqui mesmo.
		if (!nova && sal.Length == 0)
		{
			FecharOLogin(peer, conta, new ContaDaSenha(Nova: false, Confere: true, sal, hash));
			return;
		}

		Func<ContaDaSenha> fazer = nova
			? () =>
			{
				(string s, string h) = AccountStore.Cadastrar(senha);
				return new ContaDaSenha(Nova: true, Confere: true, s, h);
			}
			: () => new ContaDaSenha(Nova: false, AccountStore.Confere(sal, hash, senha), sal, hash);

		if (SenhaNaThreadDoJogoDeTeste)
		{
			FecharOLogin(peer, conta, fazer());
			return;
		}

		Task<ContaDaSenha> tarefa = _filaDeSenhas.ContinueWith(_ => UmaPorVez(fazer), TaskScheduler.Default);
		_filaDeSenhas = tarefa;
		_loginsEmCurso[peer] = new LoginEmCurso(conta, tarefa, ++_loginsPedidos);
	}

	/// <summary>
	/// A REGUA DA BANCADA SOBRE A FILA DE SENHAS: quantas contas de senha rodam agora e o maximo que ja rodaram JUNTAS neste
	/// processo. A fila roda uma por vez: o maximo tem de ser 1.
	/// </summary>
	private static int _senhasRodando;
	internal static int SenhasJuntasDeTeste;

	private static ContaDaSenha UmaPorVez(Func<ContaDaSenha> fazer)
	{
		int juntas = Interlocked.Increment(ref _senhasRodando);
		int visto;
		while (juntas > (visto = Volatile.Read(ref SenhasJuntasDeTeste))
			   && Interlocked.CompareExchange(ref SenhasJuntasDeTeste, juntas, visto) != visto) { }
		try { return fazer(); }
		finally { Interlocked.Decrement(ref _senhasRodando); }
	}

	/// <summary>
	/// AS CONTAS DE SENHA QUE FICARAM PRONTAS fecham o login de quem as pediu, na thread do jogo e na ordem em que foram pedidas.
	/// Chamado do `LerARede`, logo depois dos pacotes. O estouro de um login fica nele (o aviso e o do pacote invalido, que e o que
	/// ele dava quando rodava dentro do pacote) e o par ouve a recusa.
	/// </summary>
	private void ConcluirOsLoginsProntos()
	{
		if (_loginsEmCurso.Count == 0) return;

		// NA ORDEM DO PEDIDO, e nao na do dicionario (que reusa as casas de quem saiu): de duas conexoes na mesma conta com a
		// conta da senha pronta no mesmo quadro, entra a que pediu primeiro.
		_loginsProntos.Clear();
		foreach ((NetPeer peer, LoginEmCurso login) in _loginsEmCurso)
			if (login.Tarefa.IsCompleted) _loginsProntos.Add((login.Ordem, peer));
		_loginsProntos.Sort(static (a, b) => a.Ordem.CompareTo(b.Ordem));

		foreach ((long _, NetPeer peer) in _loginsProntos)
		{
			if (!_loginsEmCurso.Remove(peer, out LoginEmCurso? login)) continue;
			long comeco = System.Diagnostics.Stopwatch.GetTimestamp();
			try
			{
				if (login.Tarefa.IsCompletedSuccessfully) FecharOLogin(peer, login.Conta, login.Tarefa.Result);
				else
				{
					GD.PushWarning($"[server] a conta da senha de '{login.Conta}' quebrou: {login.Tarefa.Exception?.GetBaseException().Message}");
					Recusar(peer, "login interrompido -- tente de novo");
				}
			}
			catch (Exception ex)
			{
				GD.PushWarning($"[server] pacote invalido de {peer.Address}: {ex.Message}");
				Recusar(peer, "login interrompido -- tente de novo");   // o par nao fica em "conectando..." pra sempre
			}
			PerfEvento(comeco, PerfFimDeLogin);
		}
	}
}
