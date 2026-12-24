using System.Diagnostics;
using System.Text;
using Godot;
using Jandirus.Net;

namespace Jandirus.Server;

/// <summary>
/// ============================ A REGUA DO TIQUE -- o pedido 243 do dono, 2026-11-23 ============================
/// *"otimize ao maximo o server do jogo, pq as vezes tem uns problemas de lag quando tem umas 20 a 30 pessoas jogando (n e lag
/// constante, e so as vezes, mas e bom tirar)"*.
///
/// O QUE FALTAVA: o servidor nao dizia QUANDO parou nem EM QUE. O tique tem ~70 subsistemas e a thread e uma so: uma gravacao, um
/// login ou uma coleta de lixo que demore segura o mundo de todos, e no log nao ficava nada. Este arquivo e o cronometro que o
/// servidor de producao carrega sempre:
///   * O TIQUE, em treze blocos (<see cref="BlocoDoTique"/>): um tique que custa mais do que o tempo que ele cobre (33,3 ms) sai
///     numa linha `[perf HH:mm:ss] tique lento`, com os blocos do mais caro pro mais barato e o que o coletor de lixo fez dentro dele;
///   * A LEITURA DA REDE (a fila de entregas, onde rodam o login, a criacao de personagem, a saida de quem cai e todo comando): a
///     leitura que passa de 33,3 ms sai em `rede lenta`, com o evento mais caro dela pelo nome;
///   * O QUADRO: o processo que fica 100 ms ou mais sem rodar o servidor, fora do tique e da rede (a maquina, o disco, o coletor),
///     sai em `parada de fora`;
///   * O MINUTO: com gente no mundo, uma linha `minuto` com a mediana, o p99 e o pior tique, a media e o pior de cada bloco, o
///     coletor e os bytes do fio.
/// As linhas de evento tem teto por minuto (<see cref="PerfLinhasPorMinuto"/>): um servidor afogado nao afoga o log.
///
/// O CUSTO: catorze leituras do relogio de alta resolucao e quatro do coletor por tique, e duas leituras do relogio por pacote.
/// Medido em 2026-11-23 na bancada `--cargateste`: 0,41 microssegundo por tique (abrir, as treze marcas e fechar; vinte mil voltas
/// com o servidor parado, nas quatro corridas).
///
/// COMO LER NA VPS: `grep "\[perf" godot.log`. Ver tambem a bancada de carga (`GameServer.CargaTeste.cs`), que mede com estas mesmas
/// contas -- o caderno dela e o <see cref="PerfCadernoDeTeste"/>.
/// ==============================================================================================================================
/// </summary>
public sealed partial class GameServer
{
	/// <summary>
	/// OS TREZE BLOCOS DO TIQUE, na ordem em que rodam (ver o `Tick()`, que marca o fim de cada um com <see cref="PerfMarcar"/>):
	/// as grades e o tempo parado; o combate e o poder em uso; os relogios do corpo (ate o Bills); o povoamento; os corpos sem dono
	/// (a IA); o mundo (portas, passagens, torneio, sala, selo, arremesso, agarrao); o ki (canais, projeteis, embates de ki); os
	/// lugares (voz, mundos gerados, arvores, gravidade, recursos, espaco, naves, posses); as fichas (o bloco de 5 Hz e os fatos);
	/// os embates (as letras, a fusao); o segundo (o bloco de 1 Hz); a gravacao periodica; o snapshot.
	/// </summary>
	private enum BlocoDoTique { Grades, Combate, Relogios, Povoamento, Corpos, Mundo, Ki, Lugares, Fichas, Embates, Segundo, Gravacao, Snapshot }

	private const int BlocosDoTique = 13;

	private static readonly string[] NomeDoBloco =
		["grades", "combate", "relogios", "povoamento", "corpos sem dono", "mundo", "ki", "lugares", "fichas", "embates", "segundo", "gravacao", "snapshot"];

	/// <summary>O tique LENTO: o que custa mais do que o tempo que cobre. O seguinte ja nasce atrasado, e o jogador ve o buraco.</summary>
	private const double PerfTiqueLentoMs = Protocol.TickMs;

	/// <summary>A leitura da rede LENTA, pela mesma conta: um tique inteiro esperando um pacote ser atendido.</summary>
	private const double PerfRedeLentaMs = Protocol.TickMs;

	/// <summary>A PARADA DE FORA: tres tiques sem o processo rodar o servidor, e nem o tique nem a rede do quadro anterior explicam.</summary>
	private const double PerfParadaDeForaMs = 100;

	/// <summary>Quantas linhas de evento (`tique lento`, `rede lenta`, `parada de fora`) saem por minuto; as outras so sao contadas.</summary>
	private const int PerfLinhasPorMinuto = 10;

	private const int TiquesPorMinuto = TicksPorSegundo * 60;

	/// <summary>
	/// O tique em que o minuto fecha: no MEIO do minuto e fora do tique de 1 Hz e do de 5 Hz (931 nao e multiplo de 6), pra a conta
	/// do resumo nao cair em cima do tique mais carregado -- o da gravacao periodica e multiplo de 1800.
	/// </summary>
	private const int TiqueDoResumo = 931;

	/// <summary>Os eventos da leitura da rede que nao sao pacote: a saida de um jogador (o `Drop`) e o fim de um login (`FecharOLogin`).</summary>
	private const int PerfSaida = -1, PerfFimDeLogin = -2;

	private static readonly double MsPorPasso = 1000.0 / Stopwatch.Frequency;

	/// <summary>Este processo e so servidor (`--server`)? No `--host` o cliente roda no mesmo quadro, e a `parada de fora` nao e dita.</summary>
	private static readonly bool PerfSoServidor = Array.IndexOf(OS.GetCmdlineArgs(), "--server") >= 0;

	// ---------------------------------------------------------------------------------------------------------------- o tique
	private long _perfComeco, _perfMarca;
	private readonly long[] _perfBloco = new long[BlocosDoTique];
	private int _perfGen0, _perfGen1, _perfGen2;
	private TimeSpan _perfPausa;

	// ---------------------------------------------------------------------------------------------------------------- o minuto
	private readonly float[] _perfTiques = new float[TiquesPorMinuto];
	private int _perfN;
	private readonly long[] _perfSoma = new long[BlocosDoTique];
	private readonly long[] _perfPiorDoBloco = new long[BlocosDoTique];
	private int _perfLentos, _perfLinhas, _perfCaladas, _perfPiorRajada, _perfPacotes;
	private double _perfPiorRede;
	private int _perfGen0DoMinuto, _perfGen1DoMinuto, _perfGen2DoMinuto;
	private TimeSpan _perfPausaDoMinuto;
	private long _perfEnviados, _perfRecebidos;
	private bool _perfMinutoAberto;

	// ---------------------------------------------------------------------------------------------------------------- a rede e o quadro
	private long _perfRedeComeco, _perfPiorEvento;
	private int _perfPacotesDaLeitura, _perfTipoDoPiorEvento;
	private double _perfRedeDoQuadro, _perfTiquesDoQuadro, _perfTrabalhoDoQuadroAnterior;
	private long _perfQuadros;
	private TimeSpan _perfPausaNoQuadroAnterior;

	/// <summary>
	/// UM TIQUE MEDIDO, pro caderno de bancada: o numero do tique, o custo inteiro e o de cada bloco (ms), quantas contas a loja
	/// gravou dentro dele e o que o coletor parou.
	/// </summary>
	internal readonly record struct TiqueMedido(int Tique, float Ms, float[] Blocos, int ContasGravadas, float PausaDoColetorMs);

	/// <summary>
	/// O CADERNO DE BANCADA: nulo em jogo, sempre. A bancada de carga o liga e le -- cada tique que fecha deixa uma linha aqui.
	/// </summary>
	internal List<TiqueMedido>? PerfCadernoDeTeste;

	/// <summary>
	/// Quantas linhas `[perf` de EVENTO este servidor ja disse (as tres familias) e quantas de MINUTO -- pra bancada conferir a
	/// regua. Com o caderno de bancada ligado, as de evento ficam guardadas em <see cref="PerfLinhasGuardadasDeTeste"/> -- e a de
	/// tique lento que o teto do minuto calou tambem, com `(calada)` na frente.
	/// </summary>
	internal int PerfLinhasDeTeste { get; private set; }
	internal int PerfMinutosDeTeste { get; private set; }
	/// <summary>Quantos tiques este servidor ja contou como LENTOS (com linha ou calados pelo teto do minuto) -- pra bancada conferir o limiar.</summary>
	internal int PerfTiquesLentosDeTeste { get; private set; }
	internal readonly List<string> PerfLinhasGuardadasDeTeste = [];

	/// <summary>A pior leitura da rede desde a ultima vez que a bancada zerou (ms), e o evento mais caro dela pelo nome.</summary>
	internal (double Ms, string Evento) PerfPiorRedeDeTeste;

	// (2026-12-19, o pedido 451) Contadores de movimento mesmo quando o aviso individual e suprimido.
	private int _velocidade451, _mapa451, _atrasados451;
	private long _piorEspera451;

	private static string PerfHora() => DateTime.Now.ToString("HH:mm:ss");

	private int _perfGravadasNoComeco;

	/// <summary>A PRIMEIRA linha do tique.</summary>
	private void PerfAbrirOTique()
	{
		_perfComeco = _perfMarca = Stopwatch.GetTimestamp();
		Array.Clear(_perfBloco);
		(_perfGen0, _perfGen1, _perfGen2) = (GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2));
		_perfPausa = GC.GetTotalPauseDuration();
		if (!_perfMinutoAberto)
		{
			// o primeiro minuto conta o coletor e o fio desde o primeiro tique, e nao desde que o processo subiu
			_perfMinutoAberto = true;
			(_perfGen0DoMinuto, _perfGen1DoMinuto, _perfGen2DoMinuto, _perfPausaDoMinuto) = (_perfGen0, _perfGen1, _perfGen2, _perfPausa);
			(_perfEnviados, _perfRecebidos) = (_net.Statistics.BytesSent, _net.Statistics.BytesReceived);
		}
		_perfGravadasNoComeco = AccountStore.ContasGravadas;
	}

	/// <summary>O bloco acabou: o tempo desde a marca anterior e dele.</summary>
	private void PerfMarcar(BlocoDoTique bloco)
	{
		long agora = Stopwatch.GetTimestamp();
		_perfBloco[(int)bloco] += agora - _perfMarca;
		_perfMarca = agora;
	}

	/// <summary>A ULTIMA linha do tique: guarda o custo no minuto, diz o tique lento e, no tique do resumo, o minuto.</summary>
	private void PerfFecharOTique()
	{
		double ms = (Stopwatch.GetTimestamp() - _perfComeco) * MsPorPasso;
		_perfTiquesDoQuadro += ms;
		if (_perfN < _perfTiques.Length) _perfTiques[_perfN++] = (float)ms;
		for (int b = 0; b < BlocosDoTique; b++)
		{
			_perfSoma[b] += _perfBloco[b];
			if (_perfBloco[b] > _perfPiorDoBloco[b]) _perfPiorDoBloco[b] = _perfBloco[b];
		}

		double pausa = (GC.GetTotalPauseDuration() - _perfPausa).TotalMilliseconds;
		if (PerfCadernoDeTeste is { } caderno)
		{
			float[] blocos = new float[BlocosDoTique];
			for (int b = 0; b < BlocosDoTique; b++) blocos[b] = (float)(_perfBloco[b] * MsPorPasso);
			caderno.Add(new TiqueMedido(_tickCount, (float)ms, blocos, AccountStore.ContasGravadas - _perfGravadasNoComeco, (float)pausa));
		}

		if (ms >= PerfTiqueLentoMs)
		{
			_perfLentos++;
			PerfTiquesLentosDeTeste++;
			// (com o caderno de bancada ligado a linha e montada mesmo quando o teto do minuto a cala: fica guardada, marcada)
			bool cabe = PerfCabeMaisUmaLinha();
			if (cabe || PerfCadernoDeTeste != null)
			{
				var sb = new StringBuilder(256);
				sb.Append($"[perf {PerfHora()}] tique lento: {ms:0.0} ms (o tique {_tickCount}; {_byPeer.Count} jogador(es), {_players.Count} corpo(s))");
				PerfEscreverOsBlocos(sb, _perfBloco, pisoMs: 0.5);
				PerfEscreverOColetor(sb, GC.CollectionCount(0) - _perfGen0, GC.CollectionCount(1) - _perfGen1, GC.CollectionCount(2) - _perfGen2, pausa);
				if (cabe) PerfDizer(sb.ToString());
				else PerfLinhasGuardadasDeTeste.Add("(calada) " + sb);
			}
		}

		if (_tickCount % TiquesPorMinuto == TiqueDoResumo) PerfFecharOMinuto();
	}

	private bool PerfCabeMaisUmaLinha()
	{
		if (_perfLinhas < PerfLinhasPorMinuto) { _perfLinhas++; return true; }
		_perfCaladas++;
		return false;
	}

	private void PerfDizer(string linha)
	{
		PerfLinhasDeTeste++;
		if (PerfCadernoDeTeste != null) PerfLinhasGuardadasDeTeste.Add(linha);
		GD.Print(linha);
	}

	/// <summary>Os blocos de um tique (ou a soma de um minuto), do mais caro pro mais barato, so os que passam do piso.</summary>
	private static void PerfEscreverOsBlocos(StringBuilder sb, long[] blocos, double pisoMs)
	{
		Span<int> ordem = stackalloc int[BlocosDoTique];
		for (int b = 0; b < BlocosDoTique; b++) ordem[b] = b;
		for (int i = 1; i < BlocosDoTique; i++)
			for (int k = i; k > 0 && blocos[ordem[k]] > blocos[ordem[k - 1]]; k--) (ordem[k], ordem[k - 1]) = (ordem[k - 1], ordem[k]);
		foreach (int b in ordem)
		{
			double ms = blocos[b] * MsPorPasso;
			if (ms < pisoMs) break;
			sb.Append($" | {NomeDoBloco[b]} {ms:0.0}");
		}
	}

	private static void PerfEscreverOColetor(StringBuilder sb, int gen0, int gen1, int gen2, double pausaMs)
	{
		if (gen0 + gen1 + gen2 == 0 && pausaMs < 0.05) return;
		sb.Append($" | coletor: gen0 +{gen0}, gen1 +{gen1}, gen2 +{gen2}, parou {pausaMs:0.0} ms");
	}

	/// <summary>
	/// O RESUMO DO MINUTO. So sai com gente no mundo ou quando o minuto teve evento: o servidor vazio nao enche o log.
	/// </summary>
	private void PerfFecharOMinuto()
	{
		long enviados = _net.Statistics.BytesSent, recebidos = _net.Statistics.BytesReceived;
		(int g0, int g1, int g2) = (GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2));
		TimeSpan pausa = GC.GetTotalPauseDuration();

		if (_perfN > 0 && (_byPeer.Count > 0 || _perfLentos > 0 || _perfLinhas > 0 || _perfCaladas > 0))
		{
			Array.Sort(_perfTiques, 0, _perfN);
			var zonas = new HashSet<ulong>();
			foreach (ServerPlayer pl in _byPeer.Values) zonas.Add(pl.Zone.Hash);

			var sb = new StringBuilder(512);
			sb.Append($"[perf {PerfHora()}] minuto: {_byPeer.Count} jogador(es) em {zonas.Count} zona(s), {_players.Count} corpo(s)");
			sb.Append($" | tique: mediana {_perfTiques[_perfN / 2]:0.00} ms, p99 {_perfTiques[Math.Min(_perfN - 1, _perfN * 99 / 100)]:0.0}, pior {_perfTiques[_perfN - 1]:0.0}");
			sb.Append($" | {_perfLentos} lento(s)");
			if (_perfCaladas > 0) sb.Append($", {_perfCaladas} evento(s) sem linha");
			sb.Append(" | por bloco, media/pior:");
			for (int b = 0; b < BlocosDoTique; b++)
				sb.Append($" {NomeDoBloco[b]} {_perfSoma[b] * MsPorPasso / _perfN:0.00}/{_perfPiorDoBloco[b] * MsPorPasso:0.0}{(b + 1 < BlocosDoTique ? "," : "")}");
			sb.Append($" | rede: {_perfPacotes} pacote(s), pior leitura {_perfPiorRede:0.0} ms | rajada: ate {_perfPiorRajada} tique(s) num quadro");
			sb.Append($" | movimento: fila ate {_piorEspera451} ms, {_velocidade451} por velocidade, {_mapa451} pelo mapa, {_atrasados451} obsoleto(s)");
			sb.Append($" | coletor: gen0 +{g0 - _perfGen0DoMinuto}, gen1 +{g1 - _perfGen1DoMinuto}, gen2 +{g2 - _perfGen2DoMinuto}, parou {(pausa - _perfPausaDoMinuto).TotalMilliseconds:0.0} ms");
			sb.Append($" | fio: {(enviados - _perfEnviados) / 1048576.0:0.00} MB enviados, {(recebidos - _perfRecebidos) / 1048576.0:0.00} recebidos");
			PerfMinutosDeTeste++;
			GD.Print(sb.ToString());
		}

		_perfN = 0;
		Array.Clear(_perfSoma);
		Array.Clear(_perfPiorDoBloco);
		_perfLentos = _perfLinhas = _perfCaladas = _perfPiorRajada = _perfPacotes = 0;
		_velocidade451 = _mapa451 = _atrasados451 = 0;
		_piorEspera451 = 0;
		_perfPiorRede = 0;
		(_perfGen0DoMinuto, _perfGen1DoMinuto, _perfGen2DoMinuto, _perfPausaDoMinuto) = (g0, g1, g2, pausa);
		(_perfEnviados, _perfRecebidos) = (enviados, recebidos);
	}

	// ---------------------------------------------------------------------------------------------------------------- a rede
	/// <summary>
	/// LE A REDE: a fila de entregas de producao, cronometrado. E a UNICA chamada dele no servidor -- as bancadas que bombeiam a rede a
	/// mao passam por aqui tambem, pra medirem (e andarem) o que o jogo anda.
	/// </summary>
	private void LerARede()
	{
		_perfRedeComeco = Stopwatch.GetTimestamp();
		_perfPacotesDaLeitura = 0;
		_perfPiorEvento = 0;
		_perfTipoDoPiorEvento = 0;

		LerEntregas();
		ConcluirOsLoginsProntos();   // a conta da senha roda fora daqui: o login fecha quando ela fica pronta -- `GameServer.LoginForaDoTique.cs`

		double ms = (Stopwatch.GetTimestamp() - _perfRedeComeco) * MsPorPasso;
		_perfRedeDoQuadro += ms;
		_perfPacotes += _perfPacotesDaLeitura;
		if (ms > _perfPiorRede) _perfPiorRede = ms;
		if (ms > PerfPiorRedeDeTeste.Ms) PerfPiorRedeDeTeste = (ms, PerfNomeDoEvento(_perfTipoDoPiorEvento));
		if (ms >= PerfRedeLentaMs && PerfCabeMaisUmaLinha())
			PerfDizer($"[perf {PerfHora()}] rede lenta: {ms:0.0} ms lendo {_perfPacotesDaLeitura} evento(s) ({_byPeer.Count} jogador(es))"
					+ (_perfPacotesDaLeitura == 0 ? " | nenhum pacote nem saida: pedido de conexao"
						: $" | o mais caro: {PerfNomeDoEvento(_perfTipoDoPiorEvento)}, {_perfPiorEvento * MsPorPasso:0.0} ms"));
	}

	/// <summary>Um evento da leitura acabou (um pacote, pelo primeiro byte dele; a saida; o fim de um login): fica o mais caro.</summary>
	private void PerfEvento(long comeco, int tipo)
	{
		long custo = Stopwatch.GetTimestamp() - comeco;
		_perfPacotesDaLeitura++;
		if (custo <= _perfPiorEvento) return;
		_perfPiorEvento = custo;
		_perfTipoDoPiorEvento = tipo;
	}

	private static string PerfNomeDoEvento(int tipo) => tipo switch
	{
		PerfSaida => "a saida de um jogador",
		PerfFimDeLogin => "o fim de um login",
		_ => $"o pacote {(Protocol.C2S)(byte)tipo}",
	};

	// ---------------------------------------------------------------------------------------------------------------- o quadro
	/// <summary>
	/// O QUADRO DO SERVIDOR ACABOU (a rede lida e os tiques da fila rodados). <paramref name="delta"/> e o tempo desde o quadro
	/// anterior: o que o trabalho do quadro anterior nao explica foi o processo parado FORA do servidor.
	/// </summary>
	private void PerfFecharOQuadro(double delta, int tiques)
	{
		if (tiques > _perfPiorRajada) _perfPiorRajada = tiques;

		TimeSpan pausa = GC.GetTotalPauseDuration();
		double fora = delta * 1000.0 - _perfTrabalhoDoQuadroAnterior;
		// (o primeiro quadro de uma subida nao tem quadro anterior: o `delta` dele e o da carga do mundo, e nao uma parada)
		// (...e so no servidor DEDICADO: no `--host` o quadro e do cliente tambem, e a carga de uma tela nao e parada do servidor)
		if (_perfQuadros++ > 0 && PerfSoServidor && fora >= PerfParadaDeForaMs && PerfCabeMaisUmaLinha())
			PerfDizer($"[perf {PerfHora()}] parada de fora: {fora:0} ms sem rodar o servidor, fora do tique e da rede ({tiques} tique(s) na fila; "
					+ $"{_byPeer.Count} jogador(es)) | o coletor parou {(pausa - _perfPausaNoQuadroAnterior).TotalMilliseconds:0.0} ms nesse tempo");

		_perfTrabalhoDoQuadroAnterior = _perfRedeDoQuadro + _perfTiquesDoQuadro;
		_perfPausaNoQuadroAnterior = pausa;
		_perfRedeDoQuadro = _perfTiquesDoQuadro = 0;
	}

	/// <summary>O que a bancada de carga gastou depois do quadro do servidor (ms): entra no trabalho do quadro, pra nao virar `parada de fora`.</summary>
	private void PerfDescontarABancada(long comeco) => _perfTrabalhoDoQuadroAnterior += (Stopwatch.GetTimestamp() - comeco) * MsPorPasso;
}
