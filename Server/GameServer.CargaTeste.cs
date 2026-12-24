using System.Diagnostics;
using Godot;
using Jandirus.Core;
using Jandirus.Core.Races;
using Jandirus.Core.Social;
using Jandirus.Core.World;
using Jandirus.Net;
using LiteNetLib;
using LiteNetLib.Utils;

namespace Jandirus.Server;

/// <summary>
/// ============================ A BANCADA DE CARGA (`--cargateste`) -- o pedido 243 do dono, 2026-11-23 ============================
/// *"otimize ao maximo o server do jogo, pq as vezes tem uns problemas de lag quando tem umas 20 a 30 pessoas jogando (n e lag
/// constante, e so as vezes, mas e bom tirar)"*.
///
/// O QUE ELA E: o servidor DEDICADO de producao (`--headless --server --port N --max-fps 60`), com o mundo povoado, e trinta
/// clientes de verdade entrando pela porta -- um `NetManager` cada, o fio de producao (versao, login, criar personagem, entrar) --
/// espalhados pelos cinco bercos (Terra, Vegeta, Namek, Ceu, Inferno; com `--cargajuntos`, todos na Terra) e ANDANDO: cada um
/// manda o `C2S.InputState` a 30 Hz com o passo que o `MoveRules.Advance` da, que e o que o cliente do jogo faz. O servidor roda
/// no laco de producao (`_Process`), e a bancada so anda DEPOIS dele, uma vez por quadro (<see cref="QuadroDaCarga"/>): o que ela
/// gasta nao entra no tique medido nem na `parada de fora` da regua.
///
/// O QUE ELA MEDE, com a regua do proprio servidor (`GameServer.Perf.cs`, o caderno de bancada) e com o que os clientes veem (o
/// maior buraco entre dois retratos, as correcoes de movimento):
///   1. o PESO: o custo do tique com trinta jogadores, bloco a bloco, e o fio;
///   2. a GRAVACAO periodica: todos no mesmo tique (o jogo de antes, pelo defeito injetado) contra a fila de um por tique;
///   3. o LOGIN: a conta da senha na thread do jogo (o de antes) contra fora dela, e os casos do meio do login, com a fila de
///      senhas segura pela bancada;
///   4. a RECICLAGEM de uma vaga com centenas de contas no disco: a pasta inteira lida (o de antes) contra so as que citam;
///   5. a REGUA: o tique lento, a rede lenta e a parada de fora saem no log, com o culpado, e o teto de linhas por minuto vale;
///   6. a RAJADA: todos saindo e entrando de uma vez (so numeros).
/// Cada conserto tem a medida do ANTES em toda corrida, alternada com a do depois: a chave de defeito religa o jogo de antes e a
/// mesma regua tem de reprovar.
///
/// O QUE ELA NAO E: uma VPS. Os clientes moram no mesmo processo (umas setenta threads de rede a mais, e o lixo deles no mesmo
/// coletor), o fio e o da propria maquina (sem atraso nem perda) e ninguem luta -- so andam. O buraco entre retratos que ela da e
/// o PISO do que o jogador ve. `--carganucleos N` prende o processo em N nucleos, pra uma ideia da maquina pequena.
///
/// COMO RODAR (pelo `bancadas.sh` do agente, que desvia a pasta de dados; as contas `bancada_carga_*` da pasta sao APAGADAS no
/// comeco e no fim):
///     Godot --headless --path . --server --port 13270 --max-fps 60 --cargateste
/// Opcoes: `--cargajogadores N` (30), `--cargacontas M` (300 contas a mais no disco, pra reciclagem), `--cargajuntos`,
/// `--carganucleos N`.
/// ==============================================================================================================================
/// </summary>
public sealed partial class GameServer
{
	private const string PrefixoDaCarga = "bancada_carga_";

	/// <summary>Os cinco bercos, e uma raca de cada um que a criacao aceita sem escolha a mais (o Saiyajin e o Namekuseijin levam a linhagem).</summary>
	private static readonly string[] RacasDaCarga = ["Human", "Saiyan", "Namekian", "Kai", "Demon"];

	// ------------------------------------------------------------------------------------------------------------ o cliente
	/// <summary>
	/// UM CLIENTE DE CARGA: um `NetManager` de eventos SEM FILA (`UnsyncedEvents`: o pacote e atendido na thread da rede, na hora
	/// em que chega -- e a hora da chegada de cada retrato que a bancada quer), que fala o fio de producao e anda.
	/// O que a thread da rede escreve aqui e so palavra inteira, referencia ou conta sob a tranca.
	/// </summary>
	private sealed class ClienteDeCarga
	{
		public readonly NetManager Rede;
		private readonly EventBasedNetListener _ouvinte = new();
		private readonly object _tranca = new();
		private NetPeer? _par;

		public readonly string Conta, Nome, Raca;

		public volatile bool Conectado, VersaoChegou, NoMundo;
		public volatile string? Recusa, Caiu;
		public volatile List<SlotInfo>? Slots;
		public int RespostasDeLogin;   // quantas listas de vagas ou recusas chegaram nesta conexao
		public int PortaLocal => Rede.LocalPort;

		// as medidas (sob a tranca): a chegada do ultimo retrato, o maior buraco entre dois, quantos, e as correcoes
		private long _ultimoRetrato, _maiorBuraco;
		private int _retratos, _correcoes;
		private Vec2 _corrigida;
		private bool _haCorrecao;

		// o corpo que anda (so a thread do jogo)
		public ServerPlayer? Corpo;
		public Vec2 Pos;
		private float _sentido = 1f;
		private double _viraEm, _proximoInput;
		private uint _seq;

		public ClienteDeCarga(string conta, string nome, string raca)
		{
			(Conta, Nome, Raca) = (conta, nome, raca);
			// (o passo sai com `TriggerUpdate`, como no cliente do jogo: a thread de logica so precisa acordar de 15 em 15 ms)
			Rede = new NetManager(_ouvinte) { AutoRecycle = true, UpdateTime = 15, ChannelsCount = Protocol.TotalDeCanais, UnsyncedEvents = true };
			_ouvinte.PeerConnectedEvent += _ => Conectado = true;
			_ouvinte.PeerDisconnectedEvent += (_, info) => { Conectado = false; NoMundo = false; Caiu = info.Reason.ToString(); };
			_ouvinte.NetworkReceiveEvent += (_, r, _, _) => AoReceber(r);
			Rede.Start();
		}

		private void AoReceber(NetPacketReader r)
		{
			if (r.AvailableBytes < 1) return;
			switch ((Protocol.S2C)r.GetByte())
			{
				case Protocol.S2C.Versao: VersaoChegou = true; break;
				case Protocol.S2C.JoinRejected:
					Recusa = r.GetString(120);
					Interlocked.Increment(ref RespostasDeLogin);
					break;
				case Protocol.S2C.JoinAccepted: NoMundo = true; break;
				case Protocol.S2C.SlotList:
				{
					int n = r.GetByte();
					var slots = new List<SlotInfo>(n);
					for (int i = 0; i < n; i++) slots.Add(SlotInfo.Read(r));
					Slots = slots;
					Interlocked.Increment(ref RespostasDeLogin);
					break;
				}
				case Protocol.S2C.Snapshot:
				{
					long agora = Stopwatch.GetTimestamp();
					lock (_tranca)
					{
						if (_ultimoRetrato != 0 && agora - _ultimoRetrato > _maiorBuraco) _maiorBuraco = agora - _ultimoRetrato;
						_ultimoRetrato = agora;
						_retratos++;
					}
					break;
				}
				case Protocol.S2C.Correction:
				{
					r.GetUInt();
					Vec2 pos = r.GetVec();
					lock (_tranca) { _correcoes++; _corrigida = pos; _haCorrecao = true; }
					break;
				}
			}
		}

		/// <summary>O maior buraco entre dois retratos (ms), quantos retratos e quantas correcoes desde a ultima leitura -- e zera.</summary>
		public (double BuracoMs, int Retratos, int Correcoes) LerEZerar()
		{
			lock (_tranca)
			{
				var lido = (_maiorBuraco * 1000.0 / Stopwatch.Frequency, _retratos, _correcoes);
				(_maiorBuraco, _retratos, _correcoes, _ultimoRetrato) = (0, 0, 0, 0);
				return lido;
			}
		}

		public void Discar(int porta, IdentidadeDeBuild versao)
		{
			Conectado = VersaoChegou = NoMundo = false;
			Caiu = Recusa = null;
			Slots = null;
			RespostasDeLogin = 0;
			Corpo = null;
			_par = Rede.Connect("127.0.0.1", porta, FioDaVersao.PedidoDeConexao(versao));
		}

		private void Mandar(NetDataWriter w)
		{
			_par?.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
			Rede.TriggerUpdate();
		}

		public void Login(string senha = "teste")
		{
			Recusa = null;
			Slots = null;
			NetDataWriter w = Protocol.Begin(Protocol.C2S.Login);
			w.Put(Conta);
			w.Put(senha);
			Mandar(w);
		}

		public void CriarPersonagem()
		{
			Recusa = null;
			var ficha = new CharacterDraft
			{
				Name = Nome, Race = Raca,
				Planet = Array.Find(CharacterDraft.Planetas, p => Array.IndexOf(CharacterDraft.RacasDoPlaneta(p), Raca) >= 0) ?? "Earth",
				Gender = "Male",
				Backstory = "Personagem de bancada, criado por um cliente da bancada de carga do servidor.",
			};
			ficha.Age = Math.Min(18, ficha.IdadeMaxima);
			string[] linhagens = CharacterDraft.EscolhasDeClasse(Raca);
			if (linhagens.Length > 0) ficha.ChosenClass = linhagens[0];

			NetDataWriter w = Protocol.Begin(Protocol.C2S.CreateChar);
			w.Put((byte)0);
			w.PutDraft(ficha);
			w.PutAppearance(new Jandirus.Core.Appearance.Appearance { Cabelo = "Goku" });
			Mandar(w);
		}

		public void EscolherSlot()
		{
			Recusa = null;
			NetDataWriter w = Protocol.Begin(Protocol.C2S.PickSlot);
			w.Put((byte)0);
			Mandar(w);
		}

		public void ApagarPersonagem()
		{
			Recusa = null;
			Slots = null;
			NetDataWriter w = Protocol.Begin(Protocol.C2S.DeleteChar);
			w.Put((byte)0);
			w.Put(Nome);
			Mandar(w);
		}

		public void Sair() => _par?.Disconnect();
		public void Fechar() => Rede.Stop();

		/// <summary>
		/// O PASSO DESTE CLIENTE, a 30 Hz: vai e volta no eixo X, dois segundos pra cada lado, pelo `MoveRules.Advance` com o mapa e
		/// o modo do corpo (a previsao do cliente do jogo). A correcao do servidor vale: o corpo esta onde ele disse.
		/// </summary>
		public void Andar(GameServer srv, double agoraS)
		{
			if (Corpo is not { } corpo || !NoMundo || agoraS < _proximoInput) return;
			_proximoInput = Math.Max(_proximoInput + Protocol.TickSeconds, agoraS - 0.1);

			lock (_tranca)
			{
				if (_haCorrecao) { Pos = _corrigida; _haCorrecao = false; }
			}
			if (agoraS >= _viraEm) { _sentido = -_sentido; _viraEm = agoraS + 2.0; }

			Vec2 novo = MoveRules.Advance(Pos, new Vec2(_sentido, 0f), Protocol.TickSeconds, corpo.SpeedStat,
										  srv.MapaDaZonaOuCatalogo(corpo.Zone), out bool barrou, correndo: false,
										  Voo.ModoNaAltura(corpo.Altitude, ModoDeTravessiaDe(corpo)));
			if (barrou) { _sentido = -_sentido; _viraEm = agoraS + 2.0; }
			bool andou = !novo.Equals(Pos);
			Pos = novo;

			NetDataWriter w = Protocol.Begin(Protocol.C2S.InputState);
			w.Put(++_seq);
			w.Put(unchecked((uint)(agoraS * 1000.0)));
			w.PutVec(Pos);
			w.Put((byte)((byte)(_sentido > 0 ? Facing.East : Facing.West) | (andou ? Protocol.InputAndando : 0)));
			_par?.Send(w, Protocol.ChannelState, DeliveryMethod.Sequenced);
			Rede.TriggerUpdate();
		}
	}

	// ------------------------------------------------------------------------------------------------------------ o estado
	private bool _cargaLigada;
	private int _cgPorta, _cgJogadores = 30, _cgContas = 300, _cgOk, _cgFalhou, _cgNoMundo;
	private bool _cgJuntos, _cgAcabou, _cgSemDescontoNesteQuadro;
	private readonly Stopwatch _cgRelogio = new();
	private readonly List<ClienteDeCarga> _cgClientes = [];
	private readonly List<ClienteDeCarga> _cgAvulsos = [];   // a visita e os outros clientes dos controles: fecham no fim
	private IEnumerator<bool>? _cgRoteiro;
	private ClienteDeCarga? _cgVisita;

	/// <summary>O teto da corrida inteira: passou disto, a bancada fecha com uma falha em vez de ficar de pe.</summary>
	private const double TetoDaCargaS = 900;

	private double CgAgora => _cgRelogio.Elapsed.TotalSeconds;

	private static void NotaCg(string t) => GD.Print($"[carga]   --     {t}");

	private void ConferirCg(bool passou, string oque)
	{
		if (passou) { _cgOk++; GD.Print($"[carga]   ok     {oque}"); return; }
		_cgFalhou++;
		GD.Print($"[carga]   FALHA  {oque}");
	}

	private static int CgOpcao(string[] args, string nome, int padrao)
	{
		int i = Array.IndexOf(args, nome);
		return i >= 0 && i + 1 < args.Length && int.TryParse(args[i + 1], out int v) && v > 0 ? v : padrao;
	}

	private int CgApagarAsContasDaCarga()
	{
		int apagadas = 0;
		if (_store != null && Directory.Exists(_store.Pasta))
			foreach (string f in Directory.GetFiles(_store.Pasta, PrefixoDaCarga + "*"))
			{
				File.Delete(f);
				apagadas++;
			}
		return apagadas;
	}

	// ------------------------------------------------------------------------------------------------------------ a porta
	/// <summary>Chamada do `VersaoAoSubir`, com a porta aberta: liga a bancada, o caderno da regua e os cronometros da loja.</summary>
	private void AbrirABancadaDeCarga(int porta)
	{
		if (_cargaLigada) return;
		string[] args = OS.GetCmdlineArgs();
		_cargaLigada = true;
		_cgPorta = porta;
		_cgJogadores = Math.Max(2, CgOpcao(args, "--cargajogadores", 30));
		_cgContas = CgOpcao(args, "--cargacontas", 300);
		_cgJuntos = Array.IndexOf(args, "--cargajuntos") >= 0;
		int nucleos = CgOpcao(args, "--carganucleos", 0);
		if (nucleos > 0 && (OperatingSystem.IsWindows() || OperatingSystem.IsLinux()))
			Process.GetCurrentProcess().ProcessorAffinity = (IntPtr)((1L << Math.Min(nucleos, 62)) - 1);

		// AS CONTAS DA BANCADA SAEM DA PASTA (a corrida comeca sempre do mesmo ponto: conta nova, personagem novo), e o modo das
		// racas e o padrao: no aleatorio (o `servidor.json` de uma corrida anterior) o servidor trocaria a raca de cada ficha.
		int apagadas = CgApagarAsContasDaCarga();
		ModoDeRacas = ModoDeRacas.Padrao;

		PerfCadernoDeTeste = [];
		AccountStore.CronometroDeTeste = true;
		AccountStore.ThreadVigiadaDeTeste = System.Environment.CurrentManagedThreadId;

		for (int i = 0; i < _cgJogadores; i++)
			_cgClientes.Add(new ClienteDeCarga($"{PrefixoDaCarga}{i + 1:00}", $"Carga{i + 1:00}", _cgJuntos ? "Human" : RacasDaCarga[i % RacasDaCarga.Length]));

		_cgRelogio.Start();
		_cgRoteiro = RoteiroDaCarga();
		GD.Print($"\n[carga] ===== A BANCADA DE CARGA: {_cgJogadores} jogadores pela porta {porta}{(_cgJuntos ? ", todos na Terra" : ", nos cinco bercos")}, "
			   + $"{_cgContas} contas a mais no disco{(nucleos > 0 ? $", o processo preso em {nucleos} nucleo(s)" : "")} ({apagadas} arquivo(s) de corrida anterior apagado(s)) =====");
	}

	/// <summary>
	/// UM QUADRO DA BANCADA, chamado do `_Process` DEPOIS da rede e dos tiques do quadro (fora do que a regua mede): os clientes
	/// andam e o roteiro da um passo. O tempo dela e descontado da `parada de fora` da regua.
	/// </summary>
	private void QuadroDaCarga()
	{
		if (!_cargaLigada || _cgAcabou || _cgRoteiro == null) return;
		long comecoDoQuadro = Stopwatch.GetTimestamp();
		try { PassoDaCarga(_cgRoteiro); }
		finally
		{
			if (!_cgSemDescontoNesteQuadro) PerfDescontarABancada(comecoDoQuadro);
			_cgSemDescontoNesteQuadro = false;
		}
	}

	private void PassoDaCarga(IEnumerator<bool> roteiro)
	{
		bool segue;
		try
		{
			double agora = CgAgora;
			if (agora >= _cgConfereOsCorposEm) CgConferirOsCorpos(agora);
			foreach (ClienteDeCarga c in _cgClientes) c.Andar(this, agora);
			_cgVisita?.Andar(this, agora);
			segue = roteiro.MoveNext();
			if (segue && agora > TetoDaCargaS)
			{
				ConferirCg(false, $"a bancada acabou dentro do teto de {TetoDaCargaS:0} s");
				segue = false;
			}
		}
		catch (Exception e)
		{
			ConferirCg(false, $"o roteiro da bancada rodou ate o fim (estourou: {e.GetType().Name}: {e.Message})");
			GD.Print(e.ToString());
			segue = false;
		}
		if (segue) return;

		_cgAcabou = true;
		GD.Print(_cgFalhou == 0 ? $"[carga] ===== TUDO OK ({_cgOk} regua(s)) =====" : $"[carga] ===== {_cgFalhou} FALHA(S) ===== ({_cgOk} ok)");
		foreach (ClienteDeCarga c in _cgClientes.Concat(_cgAvulsos)) c.Fechar();
		// O SERVIDOR (se ainda roda) le a saida de cada um -- e a saida GRAVA a conta -- antes de a pasta ser limpa e o processo fechar.
		GetTree().CreateTimer(1.5).Timeout += () =>
		{
			CgApagarAsContasDaCarga();
			GetTree().Quit(_cgFalhou == 0 ? 0 : 1);
		};
	}

	private double _cgConfereOsCorposEm;

	/// <summary>
	/// O CORPO DE CADA CLIENTE, conferido de segundo em segundo: o mundo pode trocar o corpo de um jogador (a morte, a posse), e o
	/// cliente de carga anda com o que o servidor tem pra conexao dele.
	/// </summary>
	private void CgConferirOsCorpos(double agora)
	{
		_cgConfereOsCorposEm = agora + 1.0;
		var porConta = new Dictionary<string, ServerPlayer>(StringComparer.OrdinalIgnoreCase);
		foreach (ServerPlayer pl in _byPeer.Values) porConta[pl.Conta] = pl;
		foreach (ClienteDeCarga c in _cgClientes)
		{
			if (!c.NoMundo || !porConta.TryGetValue(c.Conta, out ServerPlayer? corpo) || ReferenceEquals(corpo, c.Corpo)) continue;
			c.Corpo = corpo;
			c.Pos = corpo.Pos;
		}
	}

	// ------------------------------------------------------------------------------------------------------------ as contas
	/// <summary>O resumo do caderno da regua entre dois tiques (o primeiro de fora, o ultimo de dentro).</summary>
	private readonly record struct ResumoDeTiques(int N, double Mediana, double P99, double Pior, int TiqueDoPior, string BlocoDoPior,
												  double PiorGravacao, int MaisContasNumTique, int ContasGravadas, double PausaDoColetor,
												  double[] MediaDoBloco);

	private ResumoDeTiques CgResumo(int depoisDe, int ate)
	{
		var custos = new List<float>();
		var media = new double[BlocosDoTique];
		double pior = 0, pausa = 0, piorGravacao = 0;
		int tiqueDoPior = 0, maisContas = 0, contas = 0;
		string blocoDoPior = "";
		foreach (TiqueMedido t in PerfCadernoDeTeste!)
		{
			if (t.Tique <= depoisDe || t.Tique > ate) continue;
			custos.Add(t.Ms);
			pausa += t.PausaDoColetorMs;
			contas += t.ContasGravadas;
			if (t.ContasGravadas > maisContas) maisContas = t.ContasGravadas;
			if (t.Blocos[(int)BlocoDoTique.Gravacao] > piorGravacao) piorGravacao = t.Blocos[(int)BlocoDoTique.Gravacao];
			for (int b = 0; b < BlocosDoTique; b++) media[b] += t.Blocos[b];
			if (t.Ms <= pior) continue;
			pior = t.Ms;
			tiqueDoPior = t.Tique;
			int maior = 0;
			for (int b = 1; b < BlocosDoTique; b++) if (t.Blocos[b] > t.Blocos[maior]) maior = b;
			blocoDoPior = $"{NomeDoBloco[maior]} {t.Blocos[maior]:0.0}";
		}
		custos.Sort();
		int n = custos.Count;
		for (int b = 0; b < BlocosDoTique; b++) media[b] = n > 0 ? media[b] / n : 0;
		return new ResumoDeTiques(n, n > 0 ? custos[n / 2] : 0, n > 0 ? custos[Math.Min(n - 1, n * 99 / 100)] : 0, pior, tiqueDoPior, blocoDoPior,
								  piorGravacao, maisContas, contas, pausa, media);
	}

	/// <summary>O que os clientes viram desde a ultima leitura: o maior buraco entre retratos (ms) e as correcoes de movimento, de todos.</summary>
	private (double BuracoMs, int Correcoes, int Retratos) CgLerOsClientes()
	{
		double buraco = 0;
		int correcoes = 0, retratos = 0;
		foreach (ClienteDeCarga c in _cgClientes)
		{
			(double b, int r, int k) = c.LerEZerar();
			if (!c.NoMundo) continue;
			if (b > buraco) buraco = b;
			correcoes += k;
			retratos += r;
		}
		return (buraco, correcoes, retratos);
	}

	private static string CgBlocos(double[] media)
	{
		var partes = new List<string>();
		foreach (int b in Enumerable.Range(0, BlocosDoTique).OrderByDescending(b => media[b]))
			if (media[b] >= 0.005) partes.Add($"{NomeDoBloco[b]} {media[b]:0.000}");
		return string.Join(", ", partes);
	}

	private static string CgFaixa(List<double> v)
	{
		if (v.Count == 0) return "sem medida";
		var o = v.OrderBy(x => x).ToList();
		return $"mediana {o[o.Count / 2]:0.00} ms, pior {o[^1]:0.0} ({o.Count} medida(s))";
	}

	/// <summary>
	/// O LIXO DA PROPRIA BANCADA (contas lidas do disco, textos, pacotes dos clientes) sai ANTES de um trecho medido: sem isto a
	/// coleta dele cairia dentro do tique que a bancada mede.
	/// </summary>
	private static void CgColetar()
	{
		GC.Collect();
		GC.WaitForPendingFinalizers();
		GC.Collect();
	}

	private IEnumerable<bool> CgEsperar(Func<bool> ate, double tetoS)
	{
		double limite = CgAgora + tetoS;
		while (!ate() && CgAgora < limite) yield return true;
	}

	/// <summary>
	/// A JANELA NATURAL da gravacao periodica (de 3600 em 3600 tiques) nao pode cair dentro de um trecho que conta gravacoes: espera
	/// ate ela estar a mais de <paramref name="folga"/> tiques, pra frente, e a fila dela ter esvaziado.
	/// </summary>
	private IEnumerable<bool> CgLongeDaJanelaNatural(int folga)
	{
		while (TicksPorSave - _tickCount % TicksPorSave <= folga) yield return true;
		foreach (bool _ in CgEsperar(() => NaFilaDaGravacaoDeTeste == 0, 10)) yield return true;
	}

	private int _cgJanelasPedidas;

	/// <summary>O botao de bancada: a janela de gravacao abre no proximo tique. Contado, pra regua da janela natural.</summary>
	private void CgPedirAJanela()
	{
		_cgJanelasPedidas++;
		GravacaoPeriodicaJaDeTeste = true;
	}

	private IEnumerable<bool> CgEsperarTiques(int tiques)
	{
		int ate = _tickCount + tiques;
		while (_tickCount < ate) yield return true;
	}

	private ServerPlayer? CgCorpoDe(string conta) =>
		Jogadores.FirstOrDefault(p => string.Equals(p.Conta, conta, StringComparison.OrdinalIgnoreCase));

	/// <summary>Este corpo seria gravado pelo `Persistir`? (as tres recusas dele que dependem do que o MUNDO fez com o corpo)</summary>
	private bool CgGravavel(ServerPlayer? pl) =>
		pl != null && !EstaFundido(pl.Id) && !pl.PersonagemConsumido && !(pl.CorpoDaPosse != null && HospedeiroPermanenteDe(pl) == null);

	/// <summary>Do aperto de mao a lista de vagas (ou a recusa): sai se estava conectado, disca, espera a versao e manda o login.</summary>
	private IEnumerable<bool> CgLogar(ClienteDeCarga c, string senha = "teste")
	{
		// (quem ainda esta conectado sai, e o SERVIDOR tem de ter lido a saida: senao a conta "ja esta conectada")
		if (c.Conectado) c.Sair();
		foreach (bool _ in CgEsperar(() => !c.Conectado && ContaViva(c.Conta) == null && CgCorpoDe(c.Conta) == null, 6)) yield return true;
		c.Discar(_cgPorta, MinhaVersao);
		foreach (bool _ in CgEsperar(() => c.VersaoChegou || c.Caiu != null, 5)) yield return true;
		PerfPiorRedeDeTeste = default;
		c.Login(senha);
		foreach (bool _ in CgEsperar(() => c.Slots != null || c.Recusa != null, 8)) yield return true;
	}

	/// <summary>Da lista de vagas ao corpo no mundo: cria o personagem da vaga 1 (ou escolhe o que ja existe) e espera o aceite.</summary>
	private IEnumerable<bool> CgEntrar(ClienteDeCarga c)
	{
		if (c.Slots is not { Count: > 0 } slots) yield break;
		PerfPiorRedeDeTeste = default;
		if (slots[0].Ocupado) c.EscolherSlot(); else c.CriarPersonagem();
		foreach (bool _ in CgEsperar(() => c.NoMundo || c.Recusa != null, 10)) yield return true;
		if (!c.NoMundo) yield break;
		foreach (bool _ in CgEsperar(() => CgCorpoDe(c.Conta) != null, 2)) yield return true;
		c.Corpo = CgCorpoDe(c.Conta);
		if (c.Corpo != null) c.Pos = c.Corpo.Pos;
	}

	private ClienteDeCarga CgAvulso(string conta, string nome)
	{
		var c = new ClienteDeCarga(conta, nome, "Human");
		_cgAvulsos.Add(c);
		return c;
	}

	// ------------------------------------------------------------------------------------------------------------ o roteiro
	private IEnumerator<bool> RoteiroDaCarga()
	{
		AccountStore loja = _store!;

		// ======================================================== 0. o mundo nasce
		foreach (bool _ in CgEsperar(() => CgAgora >= 20 && _filaDoPovoamento.Count == 0, 120)) yield return true;
		NotaCg($"o mundo nasceu em {CgAgora:0} s: {_players.Count} corpo(s), a fila do povoamento com {_filaDoPovoamento.Count}");
		CgColetar();
		int tiqueVazio0 = _tickCount;
		foreach (bool _ in CgEsperarTiques(150)) yield return true;
		ResumoDeTiques vazio = CgResumo(tiqueVazio0, tiqueVazio0 + 150);
		NotaCg($"o tique SEM jogador nenhum ({vazio.N} tiques): mediana {vazio.Mediana:0.00} ms, p99 {vazio.P99:0.0}, pior {vazio.Pior:0.0} | por bloco (media, ms): {CgBlocos(vazio.MediaDoBloco)}");

		foreach (bool _ in AEntrada()) yield return true;
		if (_cgNoMundo == 0) yield break;
		ConferirRecepcao451();
		foreach (bool _ in OPeso()) yield return true;
		foreach (bool _ in AGravacao(loja)) yield return true;

		_cgVisita = CgAvulso(PrefixoDaCarga + "visita", "CargaVisita");
		foreach (bool _ in OLoginComTodosJogando(_cgVisita, loja)) yield return true;
		foreach (bool _ in ControlesDoLogin(_cgVisita, loja)) yield return true;
		foreach (bool _ in AReciclagemComAPastaCheia(_cgVisita, loja)) yield return true;
		foreach (bool _ in ARegua()) yield return true;
		foreach (bool _ in ARajada()) yield return true;

		ConferirCg(PerfMinutosDeTeste >= 1, $"(regua) com gente no mundo o servidor diz o resumo do minuto ({PerfMinutosDeTeste} linha(s) `[perf ...] minuto`)");
		int lentosNoCaderno = PerfCadernoDeTeste!.Count(t => t.Ms >= 1000.0 / 30.0);
		ConferirCg(lentosNoCaderno == PerfTiquesLentosDeTeste && lentosNoCaderno > 0,
				   $"(regua) o tique LENTO e o que passa de um trinta avos de segundo: {lentosNoCaderno} no caderno da corrida, {PerfTiquesLentosDeTeste} contados pela regua");
		foreach (bool _ in CgEsperar(() => _tickCount > TicksPorSave + 60, 130)) yield return true;
		int naturais = JanelasAbertasDeTeste - _cgJanelasPedidas, esperadas = _tickCount / TicksPorSave;
		ConferirCg(naturais == esperadas && esperadas >= 1,
				   $"(fila) a janela de dois minutos abre sozinha, uma a cada {TicksPorSave} tiques: {naturais} janela(s) sem o botao da bancada em {_tickCount} tiques");
		NotaCg($"a corrida ate aqui: {CgAgora:0} s, {_tickCount} tiques, {PerfLinhasDeTeste} linha(s) `[perf` de evento ditas");

		// ======================================================== por ultimo: a limpeza (derruba todo mundo) e a parada (o servidor para)
		foreach (bool _ in ALimpezaComLoginEmCurso(_cgVisita)) yield return true;
		foreach (bool _ in AParadaComLoginEmCurso(_cgVisita)) yield return true;
	}

	// ------------------------------------------------------------------------------------------------------------ 1. a entrada
	/// <summary>
	/// OS JOGADORES ENTRAM, UM DE CADA VEZ, de conta e personagem novos. Os de numero impar (o primeiro, o terceiro...) com a conta
	/// da senha na thread do jogo (o defeito injetado: o de antes), os outros fora dela: o antes e o depois alternados.
	/// </summary>
	private IEnumerable<bool> AEntrada()
	{
		var loginAntes = new List<double>();
		var loginDepois = new List<double>();
		var entradas = new List<double>();
		int senhas0 = AccountStore.SenhasNaThreadVigiadaDeTeste, comDefeito = 0;
		for (int i = 0; i < _cgClientes.Count; i++)
		{
			ClienteDeCarga c = _cgClientes[i];
			bool antes = i % 2 == 0;
			if (antes) comDefeito++;
			SenhaNaThreadDoJogoDeTeste = antes;
			foreach (bool _ in CgLogar(c)) yield return true;
			(antes ? loginAntes : loginDepois).Add(PerfPiorRedeDeTeste.Ms);
			SenhaNaThreadDoJogoDeTeste = false;
			foreach (bool _ in CgEntrar(c)) yield return true;
			if (c.NoMundo) entradas.Add(PerfPiorRedeDeTeste.Ms);
		}
		int senhasNaThread = AccountStore.SenhasNaThreadVigiadaDeTeste - senhas0;
		_cgNoMundo = _cgClientes.Count(c => c.NoMundo && c.Corpo != null);
		ConferirCg(_cgNoMundo == _cgClientes.Count,
				   $"os {_cgClientes.Count} jogadores entraram no mundo pela porta, de conta e personagem novos ({_cgNoMundo}; "
				 + $"recusas: {string.Join(" | ", _cgClientes.Where(c => c.Recusa != null).Select(c => $"{c.Conta}: {c.Recusa}").DefaultIfEmpty("nenhuma"))})");
		if (_cgNoMundo == 0) yield break;
		NotaCg($"em {_cgClientes.Select(c => c.Corpo?.Zone.Hash ?? 0UL).Distinct().Count()} zona(s); {_players.Count} corpo(s) no servidor");
		NotaCg($"a leitura da rede que atende um LOGIN de conta nova: com a senha na thread do jogo (o de antes) {CgFaixa(loginAntes)}; fora dela {CgFaixa(loginDepois)}");
		NotaCg($"a leitura da rede que atende CRIAR o personagem e ENTRAR no mundo: {CgFaixa(entradas)}");
		ConferirCg(senhasNaThread == comDefeito,
				   $"(login) das {_cgClientes.Count} contas novas, so as {comDefeito} que entraram com o defeito fizeram a conta da senha na thread do jogo ({senhasNaThread})");
	}

	// ------------------------------------------------------------------------------------------------------------ 2. o peso
	// (2026-12-19, o pedido 451) Antes da medicao, segurar o quadro e deixar seis comandos reais chegarem pela rede.
	// Usar o primeiro cliente da bancada. Nenhum relogio do remetente participa do teste.
	private void ConferirRecepcao451()
	{
		ClienteDeCarga c = _cgClientes.First(j => j.NoMundo && j.Corpo != null);
		ServerPlayer corpo = c.Corpo!;
		for (int i = 0; i < 6; i++)
		{
			Thread.Sleep(36);
			c.Andar(this, CgAgora);
		}
		Thread.Sleep(48);
		int n = 0;
		long inicio = 0, fim = 0;
		lock (_trancaDeEntregas)
		{
			foreach (Entrega e in _entradas)
			{
				if (e.Par != corpo.Peer || e.Leitor == null || e.Leitor.PeekByte() != (byte)Protocol.C2S.InputState) continue;
				if (n++ == 0) inicio = e.Recebido;
				fim = e.Recebido;
			}
		}
		long dif = (long)Stopwatch.GetElapsedTime(inicio, fim).TotalMilliseconds;
		long espera = (long)Stopwatch.GetElapsedTime(fim).TotalMilliseconds;
		LerARede();
		long idade = NowMs() - corpo.LastInputMs;
		ConferirCg(n >= 5 && dif >= 100 && espera >= 15 && idade >= espera - 3,
			$"S451.REDE. {n} passos reais no mesmo quadro, {dif} ms entre chegadas, ultimo na fila {espera} ms, idade validada {idade} ms");
	}

	private IEnumerable<bool> OPeso()
	{
		foreach (bool _ in CgEsperarTiques(90)) yield return true;
		CgColetar();
		CgLerOsClientes();
		int tique0 = _tickCount;
		long enviados0 = _net.Statistics.BytesSent;
		double t0 = CgAgora;
		foreach (bool _ in CgEsperarTiques(600)) yield return true;
		ResumoDeTiques peso = CgResumo(tique0, tique0 + 600);
		(double buraco, int correcoes, int retratos) = CgLerOsClientes();
		long enviados = _net.Statistics.BytesSent - enviados0;
		double mbPorS = enviados / 1048576.0 / (CgAgora - t0);
		NotaCg($"o tique com {_cgNoMundo} jogadores andando ({peso.N} tiques, {CgAgora - t0:0.0} s): mediana {peso.Mediana:0.00} ms, p99 {peso.P99:0.0}, "
			 + $"pior {peso.Pior:0.0} (o tique {peso.TiqueDoPior}: {peso.BlocoDoPior}) | o coletor parou {peso.PausaDoColetor:0.0} ms ao todo, dentro dos tiques");
		NotaCg($"...por bloco (media por tique, ms): {CgBlocos(peso.MediaDoBloco)}");
		NotaCg($"...o fio: {mbPorS:0.00} MB/s enviados ({mbPorS * 1024 / _cgNoMundo:0.0} KB/s por jogador) | os clientes: {retratos} retrato(s), "
			 + $"o maior buraco entre dois {buraco:0} ms, {correcoes} correcao(oes) de movimento");
		ConferirCg(peso.N == 600, $"(regua) a regua do tique mediu os 600 tiques do trecho, um por um ({peso.N})");
		string semTempo = string.Join(", ", Enumerable.Range(0, BlocosDoTique).Where(b => peso.MediaDoBloco[b] <= 0).Select(b => NomeDoBloco[b]));
		ConferirCg(semTempo.Length == 0, $"(regua) cada um dos treze blocos do tique tem tempo no trecho (sem tempo: {(semTempo.Length > 0 ? semTempo : "nenhum")})");
		ConferirCg(enviados > 0, $"(regua) os bytes do fio sao contados: {enviados / 1048576.0:0.0} MB enviados no trecho");
	}

	// ------------------------------------------------------------------------------------------------------------ 3. a gravacao
	private sealed class ContaDeJanelas
	{
		public int Janelas, NoMundo, Gravaveis, Anotados, PelaFila, TodosNumTique, MaisContasNumTique, NoDisco, Correcoes, Contas;
		public double PiorTique, PiorGravacao, PiorBuraco;
		public string BlocoDoPior = "";
		public long PassosSer, PassosDisco, Bytes;
	}

	/// <summary>
	/// UMA JANELA DA GRAVACAO PERIODICA, aberta pelo botao de bancada NUM TIQUE DE 1 Hz -- que e tambem o de 5 Hz, como o da janela
	/// de producao (3600 e multiplo de 30): o tique mais carregado do servidor.
	/// </summary>
	private IEnumerable<bool> CgUmaJanela(bool todosDeUmaVez, ContaDeJanelas conta, AccountStore loja)
	{
		foreach (bool _ in CgLongeDaJanelaNatural(300)) yield return true;
		GravacaoDeTodosNoMesmoTiqueDeTeste = todosDeUmaVez;
		CgColetar();
		foreach (bool _ in CgEsperarTiques(20)) yield return true;
		foreach (bool _ in CgEsperar(() => (_tickCount + 1) % TicksPorSegundo == 0, 3)) yield return true;

		CgLerOsClientes();
		long abertaEm = NowMs();
		int tique0 = _tickCount, pelaFila0 = GravadosPelaFilaDeTeste;
		List<string> gravaveis = [.. _cgClientes.Where(c => c.NoMundo && CgGravavel(c.Corpo)).Select(c => c.Conta)];
		(long ser0, long disco0, long bytes0) = (AccountStore.PassosSerializandoDeTeste, AccountStore.PassosNoDiscoDeTeste, AccountStore.BytesGravadosDeTeste);
		conta.NoMundo += _byPeer.Count;
		AnotadosNaJanelaDeTeste = 0;
		CgPedirAJanela();
		foreach (bool _ in CgEsperar(() => !GravacaoPeriodicaJaDeTeste, 5)) yield return true;
		conta.Anotados += AnotadosNaJanelaDeTeste;
		foreach (bool _ in CgEsperar(() => NaFilaDaGravacaoDeTeste == 0 && _tickCount >= tique0 + 6, 8)) yield return true;
		CgAFilaTemDeTerEsvaziado();
		foreach (bool _ in CgEsperarTiques(3)) yield return true;

		ResumoDeTiques r = CgResumo(tique0, _tickCount);
		(double buraco, int k, int _) = CgLerOsClientes();
		conta.Janelas++;
		conta.Gravaveis += gravaveis.Count;
		conta.PelaFila += GravadosPelaFilaDeTeste - pelaFila0;
		if (r.MaisContasNumTique >= gravaveis.Count) conta.TodosNumTique++;
		conta.MaisContasNumTique = Math.Max(conta.MaisContasNumTique, r.MaisContasNumTique);
		if (r.Pior > conta.PiorTique) { conta.PiorTique = r.Pior; conta.BlocoDoPior = r.BlocoDoPior; }
		conta.PiorGravacao = Math.Max(conta.PiorGravacao, r.PiorGravacao);
		conta.PiorBuraco = Math.Max(conta.PiorBuraco, buraco);
		conta.Correcoes += k;
		conta.Contas += r.ContasGravadas;
		conta.PassosSer += AccountStore.PassosSerializandoDeTeste - ser0;
		conta.PassosDisco += AccountStore.PassosNoDiscoDeTeste - disco0;
		conta.Bytes += AccountStore.BytesGravadosDeTeste - bytes0;
		conta.NoDisco += gravaveis.Count(nome => loja.Carregar(nome) is { } acc && acc.VistoEm >= abertaEm);
	}

	/// <summary>
	/// A FILA QUE NAO ESVAZIA no prazo e uma falha -- e a bancada a esvazia a mao, pra o resto da corrida nao ficar esperando por
	/// ela em cada passo (uma fila presa nao pode custar o placar inteiro).
	/// </summary>
	private void CgAFilaTemDeTerEsvaziado()
	{
		if (NaFilaDaGravacaoDeTeste == 0) return;
		ConferirCg(false, $"(fila) a fila da gravacao periodica esvazia no prazo ({NaFilaDaGravacaoDeTeste} ainda esperando no fim do prazo: esvaziada pela bancada)");
		_aGravar.Clear();
	}

	private static string CgNotaDaJanela(string nome, ContaDeJanelas c)
	{
		double porConta = c.Contas > 0 ? 1000.0 / Stopwatch.Frequency / c.Contas : 0;
		return $"a gravacao periodica, {nome}, {c.Janelas} janela(s): o pior tique {c.PiorTique:0.0} ms ({c.BlocoDoPior}); o pior bloco de gravacao {c.PiorGravacao:0.00} ms; "
			 + $"{c.MaisContasNumTique} conta(s) no tique que mais gravou; o maior buraco entre retratos {c.PiorBuraco:0} ms; {c.Correcoes} correcao(oes) | por conta: "
			 + $"{c.PassosSer * porConta:0.00} ms escrevendo o JSON, {c.PassosDisco * porConta:0.00} ms no disco, {(c.Contas > 0 ? c.Bytes / 1024.0 / c.Contas : 0):0.0} KB";
	}

	private IEnumerable<bool> AGravacao(AccountStore loja)
	{
		const int JanelasPorModo = 3;
		var todos = new ContaDeJanelas();
		var fila = new ContaDeJanelas();
		(int dois0, int no5Hz0) = (DoisDaFilaNoMesmoTiqueDeTeste, DaFilaNoTiqueDe5HzDeTeste);
		for (int j = 0; j < JanelasPorModo * 2; j++)
			foreach (bool _ in CgUmaJanela(todosDeUmaVez: j % 2 == 0, j % 2 == 0 ? todos : fila, loja)) yield return true;
		GravacaoDeTodosNoMesmoTiqueDeTeste = false;

		NotaCg(CgNotaDaJanela("TODOS NO MESMO TIQUE (o defeito injetado: o jogo de antes)", todos));
		NotaCg(CgNotaDaJanela("A FILA de um por tique", fila));
		ConferirCg(todos.TodosNumTique == todos.Janelas,
				   $"(defeito injetado: a janela grava todos no mesmo tique) a regua de uma conta por tique REPROVA: nas {todos.Janelas} janelas o tique que mais gravou levou todos ({todos.MaisContasNumTique} contas)");
		ConferirCg(todos.NoDisco == todos.Gravaveis,
				   $"(defeito injetado) ...e cada janela poe no disco quem podia ser gravado ({todos.NoDisco} de {todos.Gravaveis} gravacoes lidas do disco)");
		ConferirCg(fila.Anotados == fila.NoMundo && fila.PelaFila == fila.Anotados,
				   $"(fila) cada janela anota os jogadores do mundo, e so eles, e a fila grava todos os anotados ({fila.NoMundo} no mundo, {fila.Anotados} anotados e {fila.PelaFila} gravados em {fila.Janelas} janelas)");
		ConferirCg(DoisDaFilaNoMesmoTiqueDeTeste == dois0 && fila.MaisContasNumTique <= 2,
				   $"(fila) a fila grava UM jogador por tique ({DoisDaFilaNoMesmoTiqueDeTeste - dois0} vez(es) dois no mesmo tique; o tique que mais gravou contas, com a gravacao por evento do jogo: {fila.MaisContasNumTique})");
		ConferirCg(DaFilaNoTiqueDe5HzDeTeste == no5Hz0, $"(fila) ...e nunca no tique de 5 Hz, o das fichas ({DaFilaNoTiqueDe5HzDeTeste - no5Hz0})");
		ConferirCg(fila.NoDisco == fila.Gravaveis,
				   $"(fila) em cada janela quem podia ser gravado vai pro disco ({fila.NoDisco} de {fila.Gravaveis} gravacoes lidas do disco)");
		ConferirCg(fila.PiorGravacao < todos.PiorGravacao / 4,
				   $"(fila) o bloco de gravacao do tique mais caro da fila custa menos de UM QUARTO do de todos no mesmo tique ({fila.PiorGravacao:0.00} ms contra {todos.PiorGravacao:0.00})");

		// ...a janela que abre com a fila ainda cheia nao anota ninguem de novo
		{
			foreach (bool _ in CgLongeDaJanelaNatural(300)) yield return true;
			int pelaFila0 = GravadosPelaFilaDeTeste, noMundo = _byPeer.Count;
			CgPedirAJanela();
			foreach (bool _ in CgEsperar(() => !GravacaoPeriodicaJaDeTeste, 5)) yield return true;
			foreach (bool _ in CgEsperarTiques(2)) yield return true;
			int naFila = NaFilaDaGravacaoDeTeste;
			AnotadosNaJanelaDeTeste = -1;
			CgPedirAJanela();
			foreach (bool _ in CgEsperar(() => !GravacaoPeriodicaJaDeTeste, 5)) yield return true;
			int anotadosNaSegunda = AnotadosNaJanelaDeTeste;
			foreach (bool _ in CgEsperar(() => NaFilaDaGravacaoDeTeste == 0, 8)) yield return true;
			CgAFilaTemDeTerEsvaziado();
			ConferirCg(naFila > 0 && anotadosNaSegunda == -1 && GravadosPelaFilaDeTeste - pelaFila0 == noMundo,
					   $"(fila) a janela que abre com a fila ainda cheia ({naFila} esperando) nao anota ninguem de novo: a fila grava cada jogador uma vez "
					 + $"({GravadosPelaFilaDeTeste - pelaFila0} gravados pra {noMundo} no mundo)");
		}

		// ...o DISCO QUE FALHA (a loja estoura em toda gravacao): a fila segue, um por tique, e nenhum tique quebra
		{
			foreach (bool _ in CgLongeDaJanelaNatural(300)) yield return true;
			foreach (bool _ in CgEsperarTiques(12)) yield return true;
			long quadros0 = _quadrosInteiros;
			int tique0 = _tickCount, pelaFila0 = GravadosPelaFilaDeTeste, gravadas0 = AccountStore.ContasGravadas, noMundo = _byPeer.Count;
			AccountStore.GravarEstouraDeTeste = true;
			CgPedirAJanela();
			foreach (bool _ in CgEsperar(() => !GravacaoPeriodicaJaDeTeste, 5)) yield return true;
			foreach (bool _ in CgEsperar(() => NaFilaDaGravacaoDeTeste == 0 && _tickCount >= tique0 + 6, 8)) yield return true;
			AccountStore.GravarEstouraDeTeste = false;
			CgAFilaTemDeTerEsvaziado();
			foreach (bool _ in CgEsperarTiques(3)) yield return true;
			ConferirCg(GravadosPelaFilaDeTeste - pelaFila0 == noMundo && AccountStore.ContasGravadas == gravadas0
					   && _quadrosInteiros - quadros0 == _tickCount - tique0,
					   $"(fila) o disco que falha na gravacao nao derruba o tique: a fila passa pelos {noMundo} jogadores ({GravadosPelaFilaDeTeste - pelaFila0}), "
					 + $"nada e gravado ({AccountStore.ContasGravadas - gravadas0}) e todo tique chega ao fim ({_quadrosInteiros - quadros0} de {_tickCount - tique0})");
		}

		// ...quem sai do jogo esperando a vez: a fila segue, e ele so e gravado pela saida. Sai o ULTIMO da fila.
		{
			foreach (bool _ in CgLongeDaJanelaNatural(300)) yield return true;
			foreach (bool _ in CgEsperarTiques(12)) yield return true;
			int pelaFila0 = GravadosPelaFilaDeTeste, noMundo = _byPeer.Count;
			long quadros0 = _quadrosInteiros;
			int tique0 = _tickCount;
			AnotadosNaJanelaDeTeste = 0;
			CgPedirAJanela();
			foreach (bool _ in CgEsperar(() => !GravacaoPeriodicaJaDeTeste, 5)) yield return true;
			int anotados = AnotadosNaJanelaDeTeste, idDoUltimo = UltimoDaFilaDeTeste;
			ClienteDeCarga? ultimo = _cgClientes.FirstOrDefault(c => c.Corpo?.Id == idDoUltimo);
			ultimo?.Sair();
			foreach (bool _ in CgEsperar(() => NaFilaDaGravacaoDeTeste == 0 && (ultimo == null || CgCorpoDe(ultimo.Conta) == null) && _tickCount >= tique0 + 6, 8)) yield return true;
			CgAFilaTemDeTerEsvaziado();
			foreach (bool _ in CgEsperarTiques(3)) yield return true;
			int pelaFila = GravadosPelaFilaDeTeste - pelaFila0;
			ConferirCg(ultimo != null && anotados == noMundo && CgCorpoDe(ultimo.Conta) == null && pelaFila == noMundo - 1
					   && _quadrosInteiros - quadros0 == _tickCount - tique0,
					   $"(fila) quem sai do jogo esperando a vez so e gravado pela saida, e a fila segue ate o fim sem tique quebrado "
					 + $"({anotados} anotados, {pelaFila} gravados pela fila; {_quadrosInteiros - quadros0} tiques inteiros de {_tickCount - tique0})");
			if (ultimo != null)
			{
				foreach (bool _ in CgLogar(ultimo)) yield return true;
				foreach (bool _ in CgEntrar(ultimo)) yield return true;
				ConferirCg(ultimo.NoMundo && ultimo.Corpo != null, "...e ele volta ao jogo com o personagem gravado (escolhe a vaga 1)");
			}
		}
	}

	// ------------------------------------------------------------------------------------------------------------ 4. o login
	/// <summary>
	/// O LOGIN COM TODO MUNDO JOGANDO: a visita loga com a senha certa e com a errada, alternando a conta da senha na thread do jogo
	/// (o defeito injetado) e fora dela. Na primeira volta a conta dela nasce (conta nova).
	/// </summary>
	private IEnumerable<bool> OLoginComTodosJogando(ClienteDeCarga visita, AccountStore loja)
	{
		var certaAntes = new List<double>();
		var erradaAntes = new List<double>();
		var certaDepois = new List<double>();
		var erradaDepois = new List<double>();
		int naThreadComDefeito = 0, naThreadSemDefeito = 0, entrou = 0, recusou = 0;
		const int Voltas = 4;
		for (int v = 0; v < Voltas; v++)
		{
			bool naThread = v % 2 == 0;
			SenhaNaThreadDoJogoDeTeste = naThread;
			int senhas0 = AccountStore.SenhasNaThreadVigiadaDeTeste;
			foreach (bool _ in CgLogar(visita)) yield return true;
			(naThread ? certaAntes : certaDepois).Add(PerfPiorRedeDeTeste.Ms);
			if (visita.Slots != null) entrou++;
			foreach (bool _ in CgLogar(visita, "senha-errada")) yield return true;
			(naThread ? erradaAntes : erradaDepois).Add(PerfPiorRedeDeTeste.Ms);
			if (visita.Slots == null && visita.Recusa == "senha incorreta") recusou++;
			if (naThread) naThreadComDefeito += AccountStore.SenhasNaThreadVigiadaDeTeste - senhas0;
			else naThreadSemDefeito += AccountStore.SenhasNaThreadVigiadaDeTeste - senhas0;
		}
		SenhaNaThreadDoJogoDeTeste = false;
		visita.Sair();
		foreach (bool _ in CgEsperar(() => !visita.Conectado && ContaViva(visita.Conta) == null, 5)) yield return true;

		NotaCg($"com {_cgNoMundo} jogando, a leitura da rede de um login com a senha CERTA: na thread do jogo (o de antes) {CgFaixa(certaAntes)}; fora dela {CgFaixa(certaDepois)}");
		NotaCg($"...e com a senha ERRADA: na thread do jogo {CgFaixa(erradaAntes)}; fora dela {CgFaixa(erradaDepois)}");
		ConferirCg(entrou == Voltas && recusou == Voltas,
				   $"(login) nos dois jeitos a senha certa recebe a lista de vagas e a errada e recusada com \"senha incorreta\" ({entrou} e {recusou} de {Voltas})");
		ConferirCg(naThreadComDefeito == Voltas,
				   $"(defeito injetado: a senha na thread do jogo) a regua de nenhuma conta de senha na thread do jogo REPROVA: {naThreadComDefeito} conta(s) nela");
		ConferirCg(naThreadSemDefeito == 0,
				   $"(login) nenhuma conta de senha roda na thread do jogo: nem a da senha certa, nem a da errada ({naThreadSemDefeito})");
		ConferirCg(loja.Carregar(visita.Conta) is { Sal.Length: > 0, Hash.Length: > 0 } nascida && AccountStore.Confere(nascida, "teste")
				   && !AccountStore.Confere(nascida, "senha-errada"),
				   "(login) a conta nova nasce no disco com sal e hash, e so a senha dela confere");
	}

	/// <summary>
	/// OS CASOS DO MEIO DO LOGIN, com a conta da senha SEGURA pela bancada (uma tarefa posta na frente da fila de senhas, que so
	/// acaba quando a bancada solta): o que acontece com o servidor entre o pedido e a conta pronta fica na mao dela.
	/// </summary>
	private IEnumerable<bool> ControlesDoLogin(ClienteDeCarga visita, AccountStore loja)
	{
		ClienteDeCarga outro = CgAvulso(visita.Conta, "CargaVisita");
		ClienteDeCarga tardia = CgAvulso(PrefixoDaCarga + "tardia", "CargaTardia");
		ClienteDeCarga gemeaA = CgAvulso(PrefixoDaCarga + "gemea", "CargaGemea");
		ClienteDeCarga gemeaB = CgAvulso(PrefixoDaCarga + "gemea", "CargaGemea");
		var trava = new ManualResetEventSlim(false);

		IEnumerable<bool> Pedir(ClienteDeCarga c, string senha = "teste")
		{
			if (c.Conectado)
			{
				c.Sair();
				foreach (bool _ in CgEsperar(() => !c.Conectado, 4)) yield return true;
				foreach (bool _ in CgEsperarTiques(6)) yield return true;
			}
			c.Discar(_cgPorta, MinhaVersao);
			foreach (bool _ in CgEsperar(() => c.VersaoChegou || c.Caiu != null, 5)) yield return true;
			int antes = LoginsEmCursoDeTeste;
			c.Login(senha);
			foreach (bool _ in CgEsperar(() => LoginsEmCursoDeTeste > antes, 5)) yield return true;
		}
		void Segurar()
		{
			trava.Reset();
			_filaDeSenhas = _filaDeSenhas.ContinueWith(_ => trava.Wait(), TaskScheduler.Default);
		}
		IEnumerable<bool> Soltar()
		{
			trava.Set();
			foreach (bool _ in CgEsperar(() => LoginsEmCursoDeTeste == 0, 10)) yield return true;
			foreach (bool _ in CgEsperarTiques(6)) yield return true;
		}

		// (a) quem cai no meio: a conta acaba e nao e de ninguem
		Segurar();
		foreach (bool _ in Pedir(visita)) yield return true;
		bool pedido = LoginsEmCursoDeTeste == 1;
		visita.Sair();
		foreach (bool _ in CgEsperar(() => LoginsEmCursoDeTeste == 0, 5)) yield return true;
		bool saiuDaLista = LoginsEmCursoDeTeste == 0;
		foreach (bool _ in Soltar()) yield return true;
		ConferirCg(pedido && saiuDaLista && ContaViva(visita.Conta) == null && visita.Slots == null,
				   $"(login) quem cai esperando a conta da senha sai da lista, e a conta dele nao loga ninguem (pedido {pedido}, fora da lista {saiuDaLista})");

		// (b) a fila segura segura o login; e o segundo pedido da mesma conexao e ignorado: uma conta de senha so, uma resposta so
		Segurar();
		long pedidas0 = SenhasPedidasDeTeste;
		foreach (bool _ in Pedir(visita)) yield return true;
		visita.Login();
		foreach (bool _ in CgEsperarTiques(15)) yield return true;
		long pedidas = SenhasPedidasDeTeste - pedidas0;
		bool esperando = LoginsEmCursoDeTeste == 1 && visita.Slots == null && visita.Recusa == null;
		foreach (bool _ in Soltar()) yield return true;
		ConferirCg(esperando, $"(login) com a fila de senhas segura o login espera: meio segundo depois do pedido a resposta ainda nao saiu (esperando: {esperando})");
		ConferirCg(pedidas == 1 && visita.Slots != null && visita.RespostasDeLogin == 1,
				   $"(login) o segundo pedido de login da mesma conexao, com a conta da senha em curso, e ignorado: uma conta de senha so ({pedidas}) e uma resposta so ({visita.RespostasDeLogin})");

		// (c) duas conexoes na mesma conta, as duas com a senha certa e a conta em curso: uma entra, a outra e recusada
		visita.Sair();
		foreach (bool _ in CgEsperar(() => !visita.Conectado && ContaViva(visita.Conta) == null, 5)) yield return true;
		Segurar();
		foreach (bool _ in Pedir(visita)) yield return true;
		foreach (bool _ in Pedir(outro)) yield return true;
		bool osDois = LoginsEmCursoDeTeste == 2;
		foreach (bool _ in Soltar()) yield return true;
		ConferirCg(osDois && visita.Slots != null && outro.Slots == null && outro.Recusa == "essa conta ja esta conectada",
				   $"(login) duas conexoes na mesma conta com a conta da senha em curso: a primeira entra e a segunda e recusada (\"{outro.Recusa ?? "sem recusa"}\")");
		outro.Sair();
		visita.Sair();
		foreach (bool _ in CgEsperar(() => !visita.Conectado && !outro.Conectado && ContaViva(visita.Conta) == null, 5)) yield return true;

		// (c2) as duas PRONTAS NO MESMO QUADRO fecham na ordem do pedido, e nao na ordem em que a tabela dos logins em curso as
		// entrega. A tabela entrega primeiro a casa de numero menor e reusa as casas soltas da ultima solta pra tras: em cada volta a
		// tardia e a sobra pedem e caem (duas casas ocupadas e soltas), numa ordem em cada volta, e so entao a visita e a outra pedem
		// -- numa das duas voltas a que pediu por ULTIMO fica na casa que a tabela entrega PRIMEIRO. (Medido no ciclo `ta1`: com uma
		// volta so, numa arrumacao so, o fecho fora de ordem passava.) Solta a fila e para a thread do jogo ate as contas de senha
		// acabarem: as duas estao prontas na leitura seguinte.
		ClienteDeCarga sobra = CgAvulso(PrefixoDaCarga + "sobra", "CargaSobra");
		int naOrdem = 0;
		string ouvidas = "";
		for (int volta = 0; volta < 2; volta++)
		{
			Segurar();
			foreach (bool _ in Pedir(tardia, "senha-da-tardia")) yield return true;
			foreach (bool _ in Pedir(sobra, "senha-da-sobra")) yield return true;
			(volta == 0 ? tardia : sobra).Sair();
			foreach (bool _ in CgEsperar(() => LoginsEmCursoDeTeste == 1, 5)) yield return true;
			(volta == 0 ? sobra : tardia).Sair();
			foreach (bool _ in CgEsperar(() => LoginsEmCursoDeTeste == 0, 5)) yield return true;
			foreach (bool _ in Pedir(visita)) yield return true;
			foreach (bool _ in Pedir(outro)) yield return true;
			bool asDuas = LoginsEmCursoDeTeste == 2;
			trava.Set();
			Thread.Sleep(600);
			foreach (bool _ in CgEsperar(() => LoginsEmCursoDeTeste == 0, 10)) yield return true;
			foreach (bool _ in CgEsperarTiques(6)) yield return true;
			if (asDuas && visita.Slots != null && outro.Slots == null && outro.Recusa == "essa conta ja esta conectada") naOrdem++;
			ouvidas += $" [volta {volta + 1}: a que pediu primeiro {(visita.Slots != null ? "entrou" : "NAO entrou")}; a outra ouviu \"{outro.Recusa ?? "sem recusa"}\"]";
			outro.Sair();
			visita.Sair();
			foreach (bool _ in CgEsperar(() => !visita.Conectado && !outro.Conectado && ContaViva(visita.Conta) == null, 5)) yield return true;
		}
		ConferirCg(naOrdem == 2, $"(login) duas conexoes prontas no mesmo quadro fecham na ORDEM DO PEDIDO, nas duas arrumacoes da tabela:{ouvidas}");
		// (a conta da tardia: se a conta de senha dela -- orfa -- a tivesse criado, o controle (e2) abaixo nao valeria)
		bool tardiaNaoNasceu = loja.Carregar(tardia.Conta) == null;

		// (d) a conta muda no meio (a senha trocada, como o terminal do servidor troca): o login e interrompido
		Segurar();
		foreach (bool _ in Pedir(visita)) yield return true;
		AccountSave trocada = loja.Carregar(visita.Conta)!;
		(string salVelho, string hashVelho) = (trocada.Sal, trocada.Hash);
		(trocada.Sal, trocada.Hash) = AccountStore.Cadastrar("outra-senha");
		loja.Gravar(trocada);
		foreach (bool _ in Soltar()) yield return true;
		ConferirCg(visita.Slots == null && visita.Recusa == "login interrompido -- tente de novo" && ContaViva(visita.Conta) == null,
				   $"(login) a conta que troca de senha com o login em curso recusa a conta feita com a senha antiga (\"{visita.Recusa ?? "sem recusa"}\")");
		(trocada.Sal, trocada.Hash) = (salVelho, hashVelho);
		loja.Gravar(trocada);

		// (e) duas conexoes criando a MESMA conta nova: a primeira cria e entra, a segunda ouve que a conta esta conectada
		Segurar();
		foreach (bool _ in Pedir(gemeaA, "senha-da-a")) yield return true;
		foreach (bool _ in Pedir(gemeaB, "senha-da-b")) yield return true;
		foreach (bool _ in Soltar()) yield return true;
		AccountSave? gemea = loja.Carregar(gemeaA.Conta);
		ConferirCg(gemeaA.Slots != null && gemeaB.Slots == null && gemeaB.Recusa == "essa conta ja esta conectada" && gemea != null
				   && AccountStore.Confere(gemea, "senha-da-a") && !AccountStore.Confere(gemea, "senha-da-b"),
				   $"(login) duas conexoes criando a MESMA conta nova: a primeira cria e entra, a segunda e recusada (\"{gemeaB.Recusa ?? "sem recusa"}\") e a senha gravada e a da primeira");
		gemeaA.Sair();
		gemeaB.Sair();

		// (e2) ...e a conta nova que APARECE NO DISCO no meio, de quem ja foi embora: a conta feita pra uma conta nova nao grava por cima
		Segurar();
		foreach (bool _ in Pedir(tardia, "senha-da-tardia")) yield return true;
		(string salDaOutra, string hashDaOutra) = AccountStore.Cadastrar("senha-de-quem-chegou-antes");
		loja.Gravar(new AccountSave { Conta = tardia.Conta, Sal = salDaOutra, Hash = hashDaOutra, CriadaEm = NowMs() });
		foreach (bool _ in Soltar()) yield return true;
		ConferirCg(tardiaNaoNasceu && tardia.Slots == null && tardia.Recusa == "login interrompido -- tente de novo"
				   && loja.Carregar(tardia.Conta) is { } aDeAntes && aDeAntes.Hash == hashDaOutra && ContaViva(tardia.Conta) == null,
				   $"(login) a conta nova que nasce no disco com o login em curso nao e regravada pela conta feita depois (\"{tardia.Recusa ?? "sem recusa"}\"; a conta da tardia nao existia antes: {tardiaNaoNasceu})");
		tardia.Sair();

		// (h) a conta que SOME do disco no meio: o login e interrompido, e ela nao renasce com a senha antiga
		string caminhoDaVisita = Path.Combine(loja.Pasta, AccountStore.NomeDeArquivo(visita.Conta) + ".json");
		byte[] guardada = File.ReadAllBytes(caminhoDaVisita);
		Segurar();
		foreach (bool _ in Pedir(visita)) yield return true;
		File.Delete(caminhoDaVisita);
		foreach (bool _ in Soltar()) yield return true;
		ConferirCg(visita.Slots == null && visita.Recusa == "login interrompido -- tente de novo" && !File.Exists(caminhoDaVisita) && ContaViva(visita.Conta) == null,
				   $"(login) a conta que some do disco com o login em curso nao renasce da conta feita (\"{visita.Recusa ?? "sem recusa"}\"; o arquivo existe: {File.Exists(caminhoDaVisita)})");
		File.WriteAllBytes(caminhoDaVisita, guardada);

		// (i) a conta da senha que QUEBRA (uma tarefa quebrada, posta a mao na lista): o par ouve "login interrompido"
		visita.Sair();
		foreach (bool _ in CgEsperar(() => !visita.Conectado, 4)) yield return true;
		foreach (bool _ in CgEsperarTiques(6)) yield return true;
		visita.Discar(_cgPorta, MinhaVersao);
		foreach (bool _ in CgEsperar(() => visita.VersaoChegou || visita.Caiu != null, 5)) yield return true;
		NetPeer? parDaVisita = _net.ConnectedPeerList.FirstOrDefault(p => p.Port == visita.PortaLocal);
		if (parDaVisita != null)
			_loginsEmCurso[parDaVisita] = new LoginEmCurso(visita.Conta, Task.FromException<ContaDaSenha>(new InvalidOperationException("quebra de bancada")), ++_loginsPedidos);
		foreach (bool _ in CgEsperar(() => visita.Recusa != null, 3)) yield return true;
		ConferirCg(parDaVisita != null && visita.Recusa == "login interrompido -- tente de novo" && LoginsEmCursoDeTeste == 0 && ContaViva(visita.Conta) == null,
				   $"(login) a conta de senha que quebra responde ao par e sai da lista (\"{visita.Recusa ?? "sem recusa"}\")");

		// (j) o FIM DO LOGIN QUE ESTOURA (o disco falha ao gravar a conta nova): o par ouve a recusa, e a conta nao nasce
		ClienteDeCarga quebrada = CgAvulso(PrefixoDaCarga + "quebrada", "CargaQuebrada");
		foreach (bool _ in CgLongeDaJanelaNatural(120)) yield return true;
		AccountStore.GravarEstouraDeTeste = true;
		foreach (bool _ in CgLogar(quebrada)) yield return true;
		AccountStore.GravarEstouraDeTeste = false;
		ConferirCg(quebrada.Slots == null && quebrada.Recusa == "login interrompido -- tente de novo" && loja.Carregar(quebrada.Conta) == null
				   && ContaViva(quebrada.Conta) == null && LoginsEmCursoDeTeste == 0,
				   $"(login) o fim do login que estoura responde ao par, e a conta nova nao nasce (\"{quebrada.Recusa ?? "sem recusa"}\")");
		quebrada.Sair();

		// (g) a conta banida: recusada DEPOIS da senha, com a frase do banimento
		AccountSave banida = loja.Carregar(visita.Conta)!;
		banida.Banida = true;
		loja.Gravar(banida);
		foreach (bool _ in CgLogar(visita)) yield return true;
		string? recusaDaBanida = visita.Recusa;
		foreach (bool _ in CgLogar(visita, "senha-errada")) yield return true;
		ConferirCg(recusaDaBanida == "esta conta esta banida deste servidor" && visita.Recusa == "senha incorreta",
				   $"(login) a conta banida e recusada depois da senha (\"{recusaDaBanida ?? "sem recusa"}\"), e com a senha errada so ouve \"{visita.Recusa ?? "sem recusa"}\"");
		banida.Banida = false;
		loja.Gravar(banida);
		visita.Sair();
		foreach (bool _ in CgEsperar(() => !visita.Conectado, 5)) yield return true;

		ConferirCg(SenhasJuntasDeTeste == 1, $"(login) a fila roda UMA conta de senha por vez (o maximo de contas rodando juntas na corrida: {SenhasJuntasDeTeste})");
		trava.Set();
	}

	// ------------------------------------------------------------------------------------------------------------ 5. a reciclagem
	/// <summary>
	/// A VAGA RECICLADA COM A PASTA CHEIA: centenas de contas a mais no disco (copias de uma conta de jogador com as tres vagas
	/// ocupadas), duas delas citando a assinatura da vaga 1 da visita e uma trazendo os dez digitos dela num texto, SEM aspas; a
	/// visita cria um personagem (a reciclagem roda) e depois o apaga (roda de novo) -- alternando a pasta inteira lida (o de antes)
	/// e o crivo.
	/// </summary>
	private IEnumerable<bool> AReciclagemComAPastaCheia(ClienteDeCarga visita, AccountStore loja)
	{
		string molde = _cgClientes[0].Conta;
		string sig = ServerPlayer.AssinaturaDe(visita.Conta, 0);
		string citaA = PrefixoDaCarga + "fantasma_cita_a", citaB = PrefixoDaCarga + "fantasma_cita_b";
		string semCitar = PrefixoDaCarga + "fantasma_000", quase = PrefixoDaCarga + "fantasma_quase";
		string Caminho(string conta) => Path.Combine(loja.Pasta, AccountStore.NomeDeArquivo(conta) + ".json");

		AccountSave Fantasma(string conta)
		{
			AccountSave f = loja.Carregar(molde)!;
			f.Conta = conta;
			f.Slots[1] = loja.Carregar(molde)!.Slots[0];
			f.Slots[2] = loja.Carregar(molde)!.Slots[0];
			return f;
		}
		void Citar(string conta)
		{
			AccountSave f = loja.Carregar(conta) ?? Fantasma(conta);
			(f.Slots[0]!.Social ??= new Convivio()).Conhecidos[sig] = new Conhecido { Assinatura = sig, Nome = "CargaVisita", Familiaridade = 3 };
			loja.Gravar(f);
		}
		bool Cita(string conta) => loja.Carregar(conta)?.Slots[0]?.Social?.Conhecidos.ContainsKey(sig) == true;
		// quantas contas da bancada citam a assinatura AGORA, no disco (a de quem a conheceu no jogo tambem cita)
		byte[] entreAspas = System.Text.Encoding.UTF8.GetBytes($"\"{sig}\"");
		int QueCitamNoDisco() => Directory.GetFiles(loja.Pasta, PrefixoDaCarga + "*.json").Count(f => File.ReadAllBytes(f).AsSpan().IndexOf(entreAspas) >= 0);

		// OS FANTASMAS: um gravado pela loja, e os outros copias do TEXTO dele com o nome trocado (sem lixo de desserializar)
		loja.Gravar(Fantasma(semCitar));
		string texto = File.ReadAllText(Caminho(semCitar));
		for (int i = 1; i < _cgContas; i++)
		{
			string nome = $"{PrefixoDaCarga}fantasma_{i:000}";
			File.WriteAllText(Caminho(nome), texto.Replace($"\"{semCitar}\"", $"\"{nome}\""));
			if (i % 16 == 15) yield return true;
		}
		// ...e o que traz os dez digitos da assinatura num texto, sem aspas em volta: o crivo (que procura COM aspas) nao o le
		AccountSave oQuase = Fantasma(quase);
		oQuase.Slots[0]!.Historia = $"Personagem de bancada que viu o numero {sig} escrito numa parede e nunca soube de quem era.";
		loja.Gravar(oQuase);
		int naPasta = loja.Quantas();
		NotaCg($"a pasta de contas: {naPasta} arquivo(s) de conta ({_cgContas + 1} postos pela bancada, {new FileInfo(Caminho(semCitar)).Length / 1024.0:0.0} KB cada, com as tres vagas ocupadas)");

		var criarAntes = new List<double>();
		var apagarAntes = new List<double>();
		var criarDepois = new List<double>();
		var apagarDepois = new List<double>();
		int voltasCertas = 0, lidasDemais = 0, lidasCertas = 0;
		string detalhe = "";
		const int Voltas = 4;
		for (int v = 0; v < Voltas; v++)
		{
			bool pastaInteira = v % 2 == 0;
			ConvivioLeAPastaInteiraDeTeste = pastaInteira;
			foreach (bool _ in CgLongeDaJanelaNatural(900)) yield return true;

			// --- criar o personagem da visita: a vaga ganha um dono, quem conhecia o antigo esquece
			Citar(citaA);
			Citar(citaB);
			byte[] antesSemCitar = File.ReadAllBytes(Caminho(semCitar));
			DateTime escritaSemCitar = File.GetLastWriteTimeUtc(Caminho(semCitar));
			foreach (bool _ in CgLogar(visita)) yield return true;
			int citamCriando = QueCitamNoDisco();
			CgColetar();
			int lidas0 = AccountStore.ContasLidasEmVarredura;
			foreach (bool _ in CgEntrar(visita)) yield return true;
			(pastaInteira ? criarAntes : criarDepois).Add(PerfPiorRedeDeTeste.Ms);
			int lidasCriando = AccountStore.ContasLidasEmVarredura - lidas0;
			bool criou = visita.NoMundo, esqueceuCriando = !Cita(citaA) && !Cita(citaB);

			// --- sair e apagar o personagem: a vaga perde o dono, roda de novo
			visita.Sair();
			foreach (bool _ in CgEsperar(() => !visita.Conectado && CgCorpoDe(visita.Conta) == null, 5)) yield return true;
			Citar(citaA);
			Citar(citaB);
			foreach (bool _ in CgLogar(visita)) yield return true;
			int citamApagando = QueCitamNoDisco();
			CgColetar();
			lidas0 = AccountStore.ContasLidasEmVarredura;
			PerfPiorRedeDeTeste = default;
			visita.ApagarPersonagem();
			foreach (bool _ in CgEsperar(() => visita.Slots != null || visita.Recusa != null, 10)) yield return true;
			(pastaInteira ? apagarAntes : apagarDepois).Add(PerfPiorRedeDeTeste.Ms);
			int lidasApagando = AccountStore.ContasLidasEmVarredura - lidas0;
			bool apagou = visita.Slots is { Count: > 0 } vagas && !vagas[0].Ocupado, esqueceuApagando = !Cita(citaA) && !Cita(citaB);
			visita.Sair();
			foreach (bool _ in CgEsperar(() => !visita.Conectado, 5)) yield return true;

			bool intacta = File.ReadAllBytes(Caminho(semCitar)).AsSpan().SequenceEqual(antesSemCitar) && File.GetLastWriteTimeUtc(Caminho(semCitar)) == escritaSemCitar;
			if (criou && apagou && esqueceuCriando && esqueceuApagando && intacta) voltasCertas++;
			detalhe += $" [{(pastaInteira ? "pasta inteira" : "crivo")}: {lidasCriando} lidas ao criar (citavam {citamCriando}), {lidasApagando} ao apagar (citavam {citamApagando})]";
			if (pastaInteira) { if (lidasCriando >= _cgContas && lidasApagando >= _cgContas) lidasDemais++; }
			else if (lidasCriando == citamCriando && lidasApagando == citamApagando && citamCriando >= 2 && citamApagando >= 2) lidasCertas++;
		}
		ConvivioLeAPastaInteiraDeTeste = false;

		NotaCg($"com {naPasta} contas no disco e {_cgNoMundo} jogando, a leitura da rede que CRIA um personagem: lendo a pasta inteira (o de antes) {CgFaixa(criarAntes)}; com o crivo {CgFaixa(criarDepois)}");
		NotaCg($"...e a que o APAGA: lendo a pasta inteira {CgFaixa(apagarAntes)}; com o crivo {CgFaixa(apagarDepois)} |{detalhe}");
		ConferirCg(voltasCertas == Voltas,
				   $"(reciclagem) nos dois jeitos, criar e apagar o personagem tira a assinatura das duas contas que a citavam, e a conta que nao citava fica byte a byte como estava, sem ser regravada ({voltasCertas} de {Voltas} voltas)");
		ConferirCg(lidasDemais == Voltas / 2,
				   $"(defeito injetado: a reciclagem le a pasta inteira) a regua de so ler as contas que citam REPROVA: a pasta inteira desserializada nas {lidasDemais} voltas com o defeito");
		ConferirCg(lidasCertas == Voltas / 2,
				   $"(reciclagem) a reciclagem so desserializa as contas que citam a assinatura ENTRE ASPAS -- nem a que traz os mesmos digitos num texto ({lidasCertas} de {Voltas / 2} voltas com o crivo)");
	}

	// ------------------------------------------------------------------------------------------------------------ 6. a regua
	/// <summary>
	/// A REGUA DIZ O QUE PAROU, no comeco de um minuto novo dela (o teto de linhas e por minuto): a rede lenta (o fim de um login de
	/// conta nova com o disco LENTO simulado), a parada de fora (a bancada dorme 150 ms fora do quadro do servidor), o tique lento
	/// (a janela de todos no mesmo tique com o disco lento: a gravacao e o primeiro bloco da linha) e o teto de dez linhas por
	/// minuto (doze tiques lentos seguidos). E a mesma janela pela fila, com o mesmo disco lento, nao pesa.
	/// </summary>
	private IEnumerable<bool> ARegua()
	{
		// (o minuto da regua comeca no tique 932 de cada 1800: os dois comecos ficam a mais de 800 tiques da janela natural de gravacao)
		foreach (bool _ in CgEsperar(() => (_tickCount - TiqueDoResumo + TiquesPorMinuto) % TiquesPorMinuto is > 0 and < 60, 70)) yield return true;
		int guardadas0 = PerfLinhasGuardadasDeTeste.Count, lentos0 = PerfTiquesLentosDeTeste;

		// --- a rede lenta: o fim do login de uma conta nova, com cada conta gravada custando 60 ms a mais
		ClienteDeCarga lenta = CgAvulso(PrefixoDaCarga + "lenta", "CargaLenta");
		AccountStore.CustoAMaisPorContaDeTeste = 60;
		foreach (bool _ in CgLogar(lenta)) yield return true;
		lenta.Sair();
		// ...a saida de um jogador (que grava a conta) e a volta dele (o pacote que escolhe a vaga grava na entrada), com o mesmo custo
		ClienteDeCarga vaiEVolta = _cgClientes[0];
		foreach (bool _ in CgLogar(vaiEVolta)) yield return true;
		foreach (bool _ in CgEntrar(vaiEVolta)) yield return true;
		AccountStore.CustoAMaisPorContaDeTeste = 0;
		string RedeLentaDe(string dono) =>
			PerfLinhasGuardadasDeTeste.Skip(guardadas0).FirstOrDefault(l => l.Contains("rede lenta:") && l.Contains("o mais caro: " + dono)) ?? "";
		string doLogin = RedeLentaDe("o fim de um login"), daSaida = RedeLentaDe("a saida de um jogador"), doPacote = RedeLentaDe("o pacote PickSlot");
		ConferirCg(lenta.Slots != null && doLogin.Length > 0,
				   $"(regua) a leitura da rede que passa de um trinta avos de segundo sai numa linha `[perf`, com o evento mais caro pelo nome -- o fim de um login: {(doLogin.Length > 0 ? doLogin : "(nenhuma linha)")}");
		ConferirCg(vaiEVolta.NoMundo && daSaida.Length > 0 && doPacote.Length > 0,
				   $"(regua) ...a saida de um jogador e o pacote que o poe de volta no mundo: {(daSaida.Length > 0 ? daSaida : "(nenhuma linha da saida)")} // {(doPacote.Length > 0 ? doPacote : "(nenhuma linha do pacote)")}");

		// --- a parada de fora: a bancada dorme fora do quadro do servidor, e neste quadro o tempo dela nao e descontado
		foreach (bool _ in CgEsperarTiques(6)) yield return true;
		_cgSemDescontoNesteQuadro = true;
		Thread.Sleep(150);
		yield return true;
		foreach (bool _ in CgEsperarTiques(3)) yield return true;
		string parada = PerfLinhasGuardadasDeTeste.Skip(guardadas0).FirstOrDefault(l => l.Contains("parada de fora:")) ?? "";
		ConferirCg(parada.Length > 0, $"(regua) o processo que fica 150 ms sem rodar o servidor sai numa linha `[perf`: {(parada.Length > 0 ? parada : "(nenhuma linha)")}");

		// --- o tique lento: doze janelas de todos no mesmo tique com o disco lento (4 ms a mais por conta)
		static bool GravacaoNaFrente(string linha)
		{
			int primeiroBloco = linha.IndexOf(" | ", StringComparison.Ordinal);
			return linha.Contains("tique lento:") && primeiroBloco >= 0 && linha.AsSpan(primeiroBloco + 3).StartsWith("gravacao ");
		}
		AccountStore.CustoAMaisPorContaDeTeste = 4;
		GravacaoDeTodosNoMesmoTiqueDeTeste = true;
		CgLerOsClientes();
		int tique0 = _tickCount;
		const int JanelasLentas = 12;
		for (int j = 0; j < JanelasLentas; j++)
		{
			CgPedirAJanela();
			foreach (bool _ in CgEsperar(() => !GravacaoPeriodicaJaDeTeste, 5)) yield return true;
			foreach (bool _ in CgEsperarTiques(4)) yield return true;
		}
		GravacaoDeTodosNoMesmoTiqueDeTeste = false;
		ResumoDeTiques todos = CgResumo(tique0, _tickCount);
		(double buracoTodos, int correcoesTodos, int _) = CgLerOsClientes();
		string primeiraLenta = PerfLinhasGuardadasDeTeste.Skip(guardadas0).FirstOrDefault(GravacaoNaFrente) ?? "";
		int lentos = PerfTiquesLentosDeTeste - lentos0, ditas = _perfLinhas;
		NotaCg($"com o disco LENTO simulado (4 ms a mais por conta), todos no mesmo tique (o defeito injetado), {JanelasLentas} janelas: o pior tique {todos.Pior:0.0} ms "
			 + $"({todos.BlocoDoPior}); o maior buraco entre retratos {buracoTodos:0} ms; {correcoesTodos} correcao(oes) de movimento");
		ConferirCg(todos.Pior >= 1000.0 / 30.0 && primeiraLenta.Length > 0,
				   $"(regua) o tique que passa de um trinta avos de segundo sai numa linha `[perf`, com a gravacao como o primeiro bloco: {(primeiraLenta.Length > 0 ? primeiraLenta : "(nenhuma linha)")}");
		ConferirCg(lentos >= JanelasLentas && ditas == PerfLinhasPorMinuto && _perfCaladas > 0,
				   $"(regua) no mesmo minuto saem no maximo {PerfLinhasPorMinuto} linhas de evento, e as outras so sao contadas: {lentos} tique(s) lento(s) neste trecho, "
				 + $"{ditas} linha(s) ditas no minuto e {_perfCaladas} evento(s) calado(s)");

		// --- a mesma janela pela fila, com o mesmo disco lento: a gravacao nao pesa
		foreach (bool _ in CgEsperarTiques(30)) yield return true;
		CgLerOsClientes();
		int guardadas1 = PerfLinhasGuardadasDeTeste.Count;
		tique0 = _tickCount;
		CgPedirAJanela();
		foreach (bool _ in CgEsperar(() => !GravacaoPeriodicaJaDeTeste, 5)) yield return true;
		foreach (bool _ in CgEsperar(() => NaFilaDaGravacaoDeTeste == 0 && _tickCount >= tique0 + 6, 10)) yield return true;
		CgAFilaTemDeTerEsvaziado();
		foreach (bool _ in CgEsperarTiques(6)) yield return true;
		AccountStore.CustoAMaisPorContaDeTeste = 0;
		ResumoDeTiques fila = CgResumo(tique0, _tickCount);
		(double buracoFila, int correcoesFila, int _) = CgLerOsClientes();
		bool gravacaoLenta = PerfLinhasGuardadasDeTeste.Skip(guardadas1).Any(GravacaoNaFrente);
		NotaCg($"...e a fila de um por tique, com o mesmo disco lento: o pior tique {fila.Pior:0.0} ms ({fila.BlocoDoPior}); o pior bloco de gravacao {fila.PiorGravacao:0.0} ms; "
			 + $"o maior buraco entre retratos {buracoFila:0} ms; {correcoesFila} correcao(oes) de movimento");
		ConferirCg(!gravacaoLenta && fila.PiorGravacao < 1000.0 / 30.0 / 2,
				   $"(fila) com o mesmo disco lento a fila nao faz tique lento: o bloco de gravacao mais caro custa {fila.PiorGravacao:0.0} ms, e nenhuma linha de tique lento traz a gravacao na frente");
	}

	// ------------------------------------------------------------------------------------------------------------ 7. a rajada
	/// <summary>
	/// A RAJADA (so numeros): todos os jogadores saem de uma vez e voltam de uma vez -- o servidor que acabou de reiniciar. A saida
	/// grava cada conta na leitura da rede em que cai; a volta enfileira todas as contas de senha e todas as entradas no mundo.
	/// </summary>
	private IEnumerable<bool> ARajada()
	{
		foreach (bool _ in CgLongeDaJanelaNatural(900)) yield return true;
		CgColetar();
		foreach (bool _ in CgEsperarTiques(30)) yield return true;

		int tique0 = _tickCount;
		PerfPiorRedeDeTeste = default;
		foreach (ClienteDeCarga c in _cgClientes) c.Sair();
		foreach (bool _ in CgEsperar(() => _cgClientes.All(c => !c.Conectado && CgCorpoDe(c.Conta) == null && ContaViva(c.Conta) == null), 10)) yield return true;
		(double saidaMs, string? saidaEvento) = PerfPiorRedeDeTeste;
		ResumoDeTiques naSaida = CgResumo(tique0, _tickCount);
		NotaCg($"a RAJADA, {_cgNoMundo} saindo de uma vez: a pior leitura da rede {saidaMs:0.0} ms ({saidaEvento}); o pior tique {naSaida.Pior:0.0} ms ({naSaida.BlocoDoPior})");

		foreach (ClienteDeCarga c in _cgClientes) c.Discar(_cgPorta, MinhaVersao);
		foreach (bool _ in CgEsperar(() => _cgClientes.All(c => c.VersaoChegou || c.Caiu != null), 8)) yield return true;
		foreach (bool _ in CgEsperarTiques(15)) yield return true;
		tique0 = _tickCount;
		PerfPiorRedeDeTeste = default;
		double t0 = CgAgora, comAsVagas = 0;
		foreach (ClienteDeCarga c in _cgClientes) c.Login();
		var pediuPraEntrar = new HashSet<ClienteDeCarga>();
		double limite = CgAgora + 30;
		while (CgAgora < limite && !_cgClientes.All(c => c.NoMundo || c.Recusa != null))
		{
			foreach (ClienteDeCarga c in _cgClientes)
				if (c.Slots is { Count: > 0 } && pediuPraEntrar.Add(c)) c.EscolherSlot();
			if (comAsVagas == 0 && _cgClientes.All(c => c.Slots != null || c.Recusa != null)) comAsVagas = CgAgora - t0;
			yield return true;
		}
		double todosNoMundo = CgAgora - t0;
		foreach (bool _ in CgEsperarTiques(6)) yield return true;
		foreach (ClienteDeCarga c in _cgClientes)
		{
			c.Corpo = CgCorpoDe(c.Conta);
			if (c.Corpo != null) c.Pos = c.Corpo.Pos;
		}
		(double voltaMs, string? voltaEvento) = PerfPiorRedeDeTeste;
		ResumoDeTiques naVolta = CgResumo(tique0, _tickCount);
		int voltaram = _cgClientes.Count(c => c.NoMundo && c.Corpo != null);
		NotaCg($"...e {_cgNoMundo} voltando de uma vez: o ultimo recebeu a lista de vagas {comAsVagas:0.00} s depois do pedido e o ultimo entrou no mundo aos {todosNoMundo:0.00} s; "
			 + $"a pior leitura da rede {voltaMs:0.0} ms ({voltaEvento}); o pior tique {naVolta.Pior:0.0} ms ({naVolta.BlocoDoPior})");
		ConferirCg(voltaram == _cgNoMundo, $"(rajada) os {_cgNoMundo} jogadores que sairam de uma vez voltam ao mundo com o personagem gravado ({voltaram})");
	}

	// ------------------------------------------------------------------------------------------------------------ a limpeza e a parada
	/// <summary>
	/// A LIMPEZA TOTAL DERRUBA QUEM ESTA NO MEIO DO LOGIN, e esvazia a fila da gravacao periodica. A bancada chama so o passo da
	/// limpeza que derruba todo mundo (`DerrubarTodoMundoParaALimpeza`, o de producao), com a conta da senha da visita segura e uma
	/// janela de gravacao aberta: os jogadores de carga caem com ele.
	/// </summary>
	private IEnumerable<bool> ALimpezaComLoginEmCurso(ClienteDeCarga visita)
	{
		var trava = new ManualResetEventSlim(false);
		if (visita.Conectado) visita.Sair();
		foreach (bool _ in CgEsperar(() => !visita.Conectado && ContaViva(visita.Conta) == null, 6)) yield return true;
		foreach (bool _ in CgLongeDaJanelaNatural(300)) yield return true;
		_filaDeSenhas = _filaDeSenhas.ContinueWith(_ => trava.Wait(), TaskScheduler.Default);
		visita.Discar(_cgPorta, MinhaVersao);
		foreach (bool _ in CgEsperar(() => visita.VersaoChegou || visita.Caiu != null, 5)) yield return true;
		visita.Login();
		foreach (bool _ in CgEsperar(() => LoginsEmCursoDeTeste == 1, 5)) yield return true;
		foreach (bool _ in CgEsperar(() => (_tickCount + 1) % TicksPorFicha == 0, 2)) yield return true;
		CgPedirAJanela();
		foreach (bool _ in CgEsperar(() => !GravacaoPeriodicaJaDeTeste, 5)) yield return true;
		(int noMeio, int naFila) = (LoginsEmCursoDeTeste, NaFilaDaGravacaoDeTeste);

		// (2026-11-26, o pedido 258) o que cada derrubado le: a escuta guarda as frases que este passo manda aos jogadores
		List<string>? escutaDeAntesDaLimpeza = EscutaDeAvisos;
		List<string> ditoAosDerrubados = [];
		EscutaDeAvisos = ditoAosDerrubados;
		int derrubados;
		try { derrubados = DerrubarTodoMundoParaALimpeza(null); }
		finally { EscutaDeAvisos = escutaDeAntesDaLimpeza; }
		(int noMeioDepois, int naFilaDepois) = (LoginsEmCursoDeTeste, NaFilaDaGravacaoDeTeste);
		trava.Set();
		foreach (bool _ in CgEsperar(() => !visita.Conectado, 6)) yield return true;
		foreach (bool _ in CgEsperarTiques(12)) yield return true;
		ConferirCg(noMeio == 1 && naFila > 0 && noMeioDepois == 0 && naFilaDepois == 0 && !visita.Conectado && visita.Slots == null
				   && ContaViva(visita.Conta) == null,
				   $"(limpeza) a limpeza total derruba quem esta no meio do login e esvazia a fila da gravacao ({derrubados} derrubado(s); no meio do login "
				 + $"{noMeio} -> {noMeioDepois}; na fila da gravacao {naFila} -> {naFilaDepois}; a visita conectada: {visita.Conectado}, com a lista de vagas: {visita.Slots != null})");
		// (2026-11-26, o pedido 258) o dono, perguntado se as frases antigas que contam ao jogador que um admin agiu perdem essa mencao:
		// *"Sim, tirar"*. Com `null` no lugar de quem limpou, a frase de quem nao pediu a limpeza e dita a todo jogador do mundo. A regua e
		// o que o servidor DIZ: como na expulsao, a frase sai na frente da queda e pode nao chegar na conexao.
		ConferirCg(ditoAosDerrubados.Count > 0 && ditoAosDerrubados.TrueForAll(t => t == "o servidor foi limpo. Tudo recomeca do zero."),
				   "(limpeza) A LIMPEZA TOTAL NAO DIZ A QUEM DERRUBA QUE FOI UM ADMIN: o servidor diz a cada jogador do mundo \"o servidor foi limpo. Tudo recomeca do zero.\" "
				 + $"({ditoAosDerrubados.Count} frase(s) dita(s): {string.Join(" | ", ditoAosDerrubados.Distinct())})");
	}

	/// <summary>
	/// A PARADA ESQUECE quem estava no meio do login e a fila da gravacao (`EsquecerASessaoQueAcabou`). O ULTIMO passo da corrida:
	/// depois do `Stop()` o servidor nao roda mais, e o roteiro acaba no mesmo passo.
	/// </summary>
	private IEnumerable<bool> AParadaComLoginEmCurso(ClienteDeCarga visita)
	{
		var trava = new ManualResetEventSlim(false);
		_filaDeSenhas = _filaDeSenhas.ContinueWith(_ => trava.Wait(), TaskScheduler.Default);
		visita.Discar(_cgPorta, MinhaVersao);
		foreach (bool _ in CgEsperar(() => visita.VersaoChegou || visita.Caiu != null, 5)) yield return true;
		visita.Login();
		foreach (bool _ in CgEsperar(() => LoginsEmCursoDeTeste == 1, 5)) yield return true;
		// (o mundo ja foi derrubado pela limpeza: a fila da gravacao ganha gente posta a mao)
		_aGravar.Enqueue(1);
		_aGravar.Enqueue(2);
		(int noMeio, int naFila) = (LoginsEmCursoDeTeste, NaFilaDaGravacaoDeTeste);

		Stop();
		trava.Set();
		ConferirCg(noMeio == 1 && naFila == 2 && LoginsEmCursoDeTeste == 0 && NaFilaDaGravacaoDeTeste == 0,
				   $"(parada) o servidor que para esquece quem estava no meio do login e a fila da gravacao (no meio do login {noMeio} -> {LoginsEmCursoDeTeste}; "
				 + $"na fila da gravacao {naFila} -> {NaFilaDaGravacaoDeTeste})");

		// (so numero) O CUSTO DA PROPRIA REGUA, com o servidor ja parado: vinte mil tiques vazios -- abrir, as treze marcas e fechar --
		// medidos por fora. (Fora do tique do resumo: ali o fecho diria o minuto vinte mil vezes.)
		if (_tickCount % TiquesPorMinuto != TiqueDoResumo)
		{
			PerfCadernoDeTeste = null;
			const int Voltas = 20000;
			long comeco = Stopwatch.GetTimestamp();
			for (int i = 0; i < Voltas; i++)
			{
				PerfAbrirOTique();
				for (int b = 0; b < BlocosDoTique; b++) PerfMarcar((BlocoDoTique)b);
				PerfFecharOTique();
			}
			NotaCg($"a regua do tique custa {(Stopwatch.GetTimestamp() - comeco) * MsPorPasso * 1000.0 / Voltas:0.00} microssegundo(s) por tique "
				 + $"(abrir, as treze marcas e fechar; {Voltas} voltas com o servidor parado)");
		}
	}
}
