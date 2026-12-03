using Concentus;
using Godot;
using Jandirus.Core.Social;

namespace Jandirus.Client;

/// <summary>
/// ============================ `--diagvoz`, AS FAMILIAS DO PICOTE ============================
/// O dono: *"o audio do voice chat ta ruim, fica picotando e nao ta fluido"*. As cinco secoes do
/// `RoboDeVoz.cs` medem codec, parede, rampa, tecla e o desligado -- nenhuma delas mede o que ha
/// entre o pacote e o alto-falante, que e onde o picote morava. Estas tres medem:
///
///  6. O FIO COM JITTER -- pacotes Opus DE VERDADE (codificados pelo codificador de producao) chegando
///     com jitter, rajada, buraco, perda, um par fora de ordem, uma duplicata e um atrasado, na
///     `FilaDeJitter` de producao, com um gerador SIMULADO que consome como o do Godot. Mede zeros
///     inseridos, quadros tocados, ordem, cobertura da perda. E o DEFEITO INJETADO: a fila desligada
///     (`FilaDeJitter.SemFilaDeTeste`) com a MESMA alimentacao tem que produzir zeros.
///  7. O EMISSOR -- o portao com histerese e hangover, o anel que impede o engasgo de virar rajada e o
///     reamostrador com anti-alias, em amostras e em contagem de `Mandar`.
///  8. A TORNEIRA -- o balde novo de 15: uma rajada de 10 passa inteira, uma de 30 perde 15.
///
/// ============================ POR QUE O GERADOR E SIMULADO ============================
/// O gerador do Godot no `--headless` consome em pedacos de ~100 ms (medido: driver Dummy, mix a
/// 44,1 kHz) -- uma bancada em cima dele mediria o Dummy, nao a fila. O simulado consome exatamente
/// `delta x 16` amostras por passo, com o delta irregular que o `_Process` de verdade tem
/// (16,7 ms +- 8), e conta os ZEROS que teria tocado: e a unica medida honesta de picote, porque e o
/// que sairia no alto-falante. A fila nao sabe qual dos dois esta do outro lado -- ela so recebe a
/// ocupacao --, entao o codigo medido e o de producao, inteiro.
/// ======================================================================================
/// </summary>
public partial class RoboDeVoz
{
	// =====================================================================
	// O PLACAR DA INJECAO
	// =====================================================================
	/// <summary>
	/// SEPARADO DO OUTRO, de proposito (a mesma disciplina da `--vozdupla`): uma checagem verde e uma
	/// checagem que nao viu defeito; uma que fica vermelha com o defeito na frente e uma que SABE
	/// OLHAR. Somar as duas esconderia a diferenca.
	/// </summary>
	private int _injecoesQuePegaram;
	private readonly List<string> _injecoesQuePassaramBatido = [];

	private void Injetar(string oque, bool ficouVermelha, string detalhe = "")
	{
		if (ficouVermelha) { _injecoesQuePegaram++; GD.Print($"[diagvoz]   pegou (injecao) {oque}   {detalhe}"); return; }
		_injecoesQuePassaramBatido.Add(oque);
		GD.PrintErr($"[diagvoz]   PASSOU BATIDO (injecao) {oque}   {detalhe}");
	}

	// =====================================================================
	// 1b. O FEC EXISTE
	// =====================================================================
	/// <summary>
	/// A COPIA REDUNDANTE E ESCRITA NOS PACOTES -- medida, e nao afirmada.
	///
	/// Tons alternados por quadro (500 Hz nos pares, 1 kHz nos impares). Perde-se o quadro k+1 e
	/// decodifica-se o pacote k+2 com `decode_fec`: se a copia existe, o que sai tem o tom de k+1; se
	/// nao existe, o Opus faz PLC calado e o que sai e a extrapolacao de k -- o tom ERRADO. Foi assim
	/// que se descobriu que a 16 kbit/s a copia nunca era escrita (ver `VozLocal.BitsPorSegundo`).
	///
	/// A injecao e o proprio 16 kbit/s de antes: o mesmo teste, com o codificador de ontem, tem que
	/// dar zero.
	/// </summary>
	private void OFecExisteDeVerdade()
	{
		(int certos, double bytes) Medir(IOpusEncoder enc)
		{
			IOpusDecoder dec = OpusCodecFactory.CreateDecoder(VozLocal.TaxaDeSaida, 1);
			var buf = new byte[VozLocal.MaxBytesDeQuadro];
			var pcm = new short[VozLocal.AmostrasPorQuadro];
			var volta = new short[VozLocal.AmostrasPorQuadroDeSaida];   // decodifica em 48 kHz, como o jogo
			var pacotes = new List<byte[]>();
			double soma = 0;
			for (int k = 0; k < 40; k++)
			{
				Array.Clear(pcm);
				Somar(pcm, k % 2 == 0 ? HzPar : HzImpar, 0.4f);
				int n = enc.Encode(pcm, VozLocal.AmostrasPorQuadro, buf, buf.Length);
				pacotes.Add(buf[..n]);
				if (k >= 10) soma += n;
			}
			int certos = 0;
			for (int k = 10; k + 2 < 40; k += 3)
			{
				dec.Decode(pacotes[k], volta, VozLocal.AmostrasPorQuadroDeSaida, decode_fec: false);        // toca k
				dec.Decode(pacotes[k + 2], volta, VozLocal.AmostrasPorQuadroDeSaida, decode_fec: true);     // k+1 perdido: a copia que k+2 carrega
				double ep = Energia(volta, volta.Length, HzPar, VozLocal.TaxaDeSaida), ei = Energia(volta, volta.Length, HzImpar, VozLocal.TaxaDeSaida);
				if ((k + 1) % 2 == 0 ? ep > ei : ei > ep) certos++;
				dec.Decode(pacotes[k + 2], volta, VozLocal.AmostrasPorQuadroDeSaida, decode_fec: false);    // e k+2 normal
			}
			return (certos, soma / 30);
		}

		(int certos, double bytes) = Medir(Microfone.CriarCodificador());
		GD.Print($"[diagvoz]   ...  FEC a {VozLocal.BitsPorSegundo / 1000} kbit/s: tom certo em {certos}/10, {bytes:0.0} B/quadro com a copia");
		Conferir(certos >= 8, "o pacote seguinte CARREGA a copia do perdido (o FEC existe nesta taxa)", $"{certos}/10");

		IOpusEncoder deOntem = Microfone.CriarCodificador();
		deOntem.Bitrate = 16000;
		(int certosDeOntem, double bytesDeOntem) = Medir(deOntem);
		Injetar("a 16 kbit/s (o codificador de ontem) o Opus NAO escreve a copia: `decode_fec` vira PLC do quadro errado",
			certosDeOntem <= 2, $"{certosDeOntem}/10 certos, {bytesDeOntem:0.0} B/quadro");
	}

	// =====================================================================
	// 6. O FIO COM JITTER
	// =====================================================================
	/// <summary>O gerador do Godot, em quatro linhas: uma fila que o motor esvazia em tempo real.</summary>
	private sealed class GeradorSimulado
	{
		public const int Capacidade = 16384;   // o que 0,3 s a 48 kHz (14.400) vira depois do arredondamento do motor
		public int Ocupacao;
		public long Zeros;
		public bool Tocando;
		private double _resto;

		/// <summary>O motor pediu `ms` de audio. O que nao houver na fila sai como zero -- e e isso que se ouve.</summary>
		public void Consumir(double ms, bool falaNoAr)
		{
			_resto += ms * VozLocal.TaxaDeSaida / 1000.0;   // o gerador consome na taxa de SAIDA
			int amostras = (int)_resto;
			_resto -= amostras;
			int lidas = Math.Min(Ocupacao, amostras);
			Ocupacao -= lidas;
			if (Tocando && falaNoAr) Zeros += amostras - lidas;
		}
	}

	private sealed class Pacote
	{
		public ushort Seq;
		public byte[] Dados = [];
		/// <summary>(pedido 235e) A copia do quadro anterior que o pacote traz de carona; nulo se nao traz.</summary>
		public byte[]? Anterior;
		public double ChegaMs;
		public int Ordem;
	}

	private sealed class QuadroTocado
	{
		public FilaDeJitter.Tipo Tipo;
		public ushort Seq;
		public double Rms, EPar, EImpar;
		public double LatenciaMs;
	}

	private sealed class Rodada
	{
		public readonly GeradorSimulado Gerador = new();
		public readonly List<QuadroTocado> Tocados = [];
		public FilaDeJitter Fila = null!;

		/// <summary>(pedido 235) Cada passo em que o gerador secou com fala no ar: quando, e quantas amostras de zero.</summary>
		public readonly List<(double Quando, long Amostras)> Secas = [];

		/// <summary>(pedido 235) Quadros de pre-carga (silencio posto na frente da fala) entregues.</summary>
		public int Silencios;

		public double MsDeSecaEntre(double de, double ate) =>
			Secas.Where(s => s.Quando > de && s.Quando <= ate).Sum(s => s.Amostras) * 1000.0 / VozLocal.TaxaDeSaida;
	}

	private const int QuadrosNoFio = 150;
	private const float HzPar = 500f, HzImpar = 1000f;

	/// <summary>
	/// A ONDA DE CADA QUADRO DEPENDE DA PARIDADE DA SEQUENCIA: 500 Hz nos pares, 1 kHz nos impares.
	/// E assim que a ORDEM vira uma medida: um quadro tocado na vaga errada tem o tom errado dominando,
	/// e a bancada nao precisa confiar no numero que a fila diz ter tocado -- ela ouve. Os dois tons
	/// fecham ciclo inteiro em 20 ms (10 e 20 ciclos), entao nao ha degrau na emenda.
	/// </summary>
	private static List<Pacote> CodificarOFio(int quadros = QuadrosNoFio)
	{
		IOpusEncoder enc = Microfone.CriarCodificador();
		var buf = new byte[VozLocal.MaxBytesDeQuadro];
		var pcm = new short[VozLocal.AmostrasPorQuadro];
		var pacotes = new List<Pacote>();
		for (int k = 0; k < quadros; k++)
		{
			Array.Clear(pcm);
			Somar(pcm, k % 2 == 0 ? HzPar : HzImpar, 0.4f);
			int n = enc.Encode(pcm, VozLocal.AmostrasPorQuadro, buf, buf.Length);
			pacotes.Add(new Pacote { Seq = (ushort)k, Dados = buf[..n] });
		}
		return pacotes;
	}

	// =====================================================================
	// 9. O ACEITE DO PLAYTEST: 100 ms E 2% DE PERDA, NAS DUAS PERNAS
	// =====================================================================
	/// <summary>
	/// *"Aceite: conversa continua entre 2+ jogadores com ~100 ms de latencia e 2% de perda simulados, sem
	/// cortes perceptiveis."* -- o item 10 do playtest de 2026-10-10, e o cenario que nenhuma das familias
	/// de cima tinha: a perda na SUBIDA. Todas elas perdem pacote entre o servidor e quem ouve (a
	/// sequencia chega com buraco); nenhuma perdia entre o falante e o servidor.
	///
	/// O CAMINHO INTEIRO, com as pecas de producao nas tres pontas: o codificador do microfone, o
	/// <see cref="VozLocal.NumeradorDoRelay"/> (o que o servidor carimba em cada quadro que repassa) e a
	/// <see cref="FilaDeJitter"/> de quem ouve, contra o gerador simulado. A rede e a do roteiro abaixo --
	/// o LiteNetLib tem `SimulatePacketLoss`/`SimulateLatency`, mas os dois sao compilados FORA do binario
	/// de release que o jogo carrega, entao a simulacao mora aqui, com semente fixa:
	///
	///   * 30 s de fala continua (1500 quadros);
	///   * SUBIDA: 50 ms + 0 a 20 de jitter, 2% de perda. O servidor so le o fio no tique dele (33,3 ms), e
	///     isso tambem entra: os quadros saem dele aos pares;
	///   * DESCIDA: 50 ms + 0 a 20 de jitter, 2% de perda.
	///
	/// A MESMA REDE RODA DUAS VEZES -- com o relay de hoje e com o de antes (`RenumeraDeTeste`), que e a
	/// injecao. O que se compara e o que sai no alto-falante de quem ouve.
	/// </summary>
	private void OAceiteDoPlaytest()
	{
		GD.Print("[diagvoz] --- 9. o aceite do playtest: 100 ms de latencia e 2% de perda em CADA perna, pelo relay ---");
		const int Quadros = 1500;
		const double Perna = 50, Jitter = 20, Perda = 0.02, TiqueDoServidor = 1000.0 / 30;
		List<Pacote> fio = CodificarOFio(Quadros);

		(Rodada R, int PerdidosNaSubida, int PerdidosNaDescida) Rodar(bool renumera)
		{
			VozLocal.NumeradorDoRelay.RenumeraDeTeste = renumera;
			try
			{
				var rng = new Random(2026);
				var relay = new VozLocal.NumeradorDoRelay();
				int subida = 0, descida = 0;

				var noServidor = new List<(double Quando, Pacote P)>();
				foreach (Pacote p in fio)
				{
					double chega = 100 + 20.0 * p.Seq + Perna + rng.NextDouble() * Jitter;
					if (rng.NextDouble() < Perda) { subida++; continue; }
					noServidor.Add((chega, p));
				}
				noServidor.Sort((a, b) => a.Quando.CompareTo(b.Quando));

				var chegadas = new List<Pacote>();
				int ordem = 0;
				foreach ((double quando, Pacote p) in noServidor)
				{
					double tique = Math.Ceiling(quando / TiqueDoServidor) * TiqueDoServidor;
					ushort seq = relay.Carimbar(p.Seq);
					double chega = tique + Perna + rng.NextDouble() * Jitter;
					if (rng.NextDouble() < Perda) { descida++; continue; }
					chegadas.Add(new Pacote { Seq = seq, Dados = p.Dados, ChegaMs = chega, Ordem = ordem++ });
				}
				chegadas.Sort((a, b) => a.ChegaMs != b.ChegaMs ? a.ChegaMs.CompareTo(b.ChegaMs) : a.Ordem.CompareTo(b.Ordem));
				return (RodarOFio(chegadas), subida, descida);
			}
			finally { VozLocal.NumeradorDoRelay.RenumeraDeTeste = false; }
		}

		string Linha(string nome, Rodada r, out int esticados, out int fec, out double latencia)
		{
			FilaDeJitter f = r.Fila;
			int normais = r.Tocados.Count(q => q.Tipo == FilaDeJitter.Tipo.Normal);
			fec = r.Tocados.Count(q => q.Tipo == FilaDeJitter.Tipo.Fec);
			int plc = r.Tocados.Count(q => q.Tipo == FilaDeJitter.Tipo.Plc);
			esticados = r.Tocados.Count(q => q.Tipo == FilaDeJitter.Tipo.Esticado);
			latencia = r.Tocados.Where(q => q.Tipo == FilaDeJitter.Tipo.Normal).Select(q => q.LatenciaMs).DefaultIfEmpty(0).Average();
			return $"[diagvoz]   ...  {nome}: {normais} normais + {fec} FEC + {plc} PLC + {esticados} ESTICADOS | soltos {f.Soltos} | atrasados {f.Atrasados} | "
				 + $"zeros {r.Gerador.Zeros} | alvo final {f.Alvo} quadros | espera media no ouvinte {latencia:0} ms";
		}

		(Rodada hoje, int subida, int descida) = Rodar(renumera: false);
		(Rodada antes, _, _) = Rodar(renumera: true);
		GD.Print($"[diagvoz]   ...  rede: {Quadros} quadros (30 s), {subida} perdidos na SUBIDA e {descida} na DESCIDA ({(subida + descida) * 100.0 / Quadros:0.0}% no total), a mesma nas duas rodadas");
		GD.Print(Linha("relay de HOJE (a sequencia do falante atravessa)", hoje, out int esticadosHoje, out int fecHoje, out double latenciaHoje));
		GD.Print(Linha("relay de ANTES (o servidor renumera)           ", antes, out int esticadosAntes, out int fecAntes, out double latenciaAntes));

		Conferir(hoje.Gerador.Zeros == 0,
			"(aceite) 30 s de fala com 100 ms e 2%+2% de perda: NENHUM zero no alto-falante com fala no ar", $"{hoje.Gerador.Zeros} amostras");
		Conferir(fecHoje >= (subida + descida) * 0.7,
			"(aceite) a perda das DUAS pernas e remendada pela copia FEC do quadro seguinte (o remendo que quase nao se ouve)",
			$"{fecHoje} FEC pra {subida + descida} perdas");
		Conferir(esticadosHoje <= subida / 3,
			"(aceite) a perda da subida NAO vira engasgo: a fala quase nao e esticada", $"{esticadosHoje} esticados pra {subida} perdas na subida");
		Conferir(hoje.Fila.Alvo <= FilaDeJitter.AlvoInicial + 3,
			"(aceite) e o alvo da fila fica perto do de partida -- a conversa nao ganha atraso", $"alvo final {hoje.Fila.Alvo} quadros");

		Injetar("com o servidor RENUMERANDO (o relay de antes) a perda da subida some da sequencia: a fila ESTICA em vez de remendar",
			esticadosAntes >= subida / 2 && esticadosAntes > esticadosHoje * 3 && fecAntes < fecHoje,
			$"{esticadosAntes} esticados e {fecAntes} FEC, contra {esticadosHoje} e {fecHoje} de hoje; alvo final {antes.Fila.Alvo} contra {hoje.Fila.Alvo}; "
		  + $"espera {latenciaAntes:0} ms contra {latenciaHoje:0} ms");
	}

	/// <summary>
	/// O ROTEIRO DE CHEGADA -- determinista (semente fixa), pra dois rodadas verem o mesmo fio:
	///   * jitter de 0 a 12 ms em todo pacote;
	///   * rajadas: a cada 10, dois chegam juntos; a cada 25, tres chegam juntos;
	///   * buracos de 50 e 55 ms (tres pacotes segurados e soltos de uma vez) em 50 e 100;
	///   * 5% de perda (todo `k % 20 == 7`);
	///   * um par fora de ordem (61 antes de 60);
	///   * uma duplicata (90, duas vezes);
	///   * um atrasado alem de qualquer janela (120, 400 ms depois da hora -- o alvo maximo e 200).
	/// </summary>
	private static List<Pacote> Roteiro(List<Pacote> fio)
	{
		var rng = new Random(7);
		var chegadas = new List<Pacote>();
		int ordem = 0;
		foreach (Pacote p in fio)
		{
			int k = p.Seq;
			if (k % 20 == 7) continue;                       // perdido

			double t = 100 + 20 * k + rng.Next(0, 12);
			if (k % 10 == 3) t = 100 + 20 * (k + 1) + 4;      // junta com o seguinte (rajada de 2)
			if (k % 25 is 11 or 12) t = 100 + 20 * (k + (13 - k % 25)) + 5;   // rajada de 3
			if (k is 50 or 51 or 52) t = 100 + 20 * 52 + 50;  // buraco de 50 ms
			if (k is 100 or 101 or 102) t = 100 + 20 * 102 + 55;
			if (k == 61) t = 100 + 20 * 60 + 3;               // fora de ordem: o 61 vem antes...
			if (k == 60) t = 100 + 20 * 61 + 2;               // ...e o 60 vem depois
			if (k == 120) t = 100 + 20 * 120 + 400;           // atrasado alem da janela

			chegadas.Add(new Pacote { Seq = p.Seq, Dados = p.Dados, ChegaMs = t, Ordem = ordem++ });
			if (k == 90) chegadas.Add(new Pacote { Seq = p.Seq, Dados = p.Dados, ChegaMs = t + 8, Ordem = ordem++ });
		}
		chegadas.Sort((a, b) => a.ChegaMs != b.ChegaMs ? a.ChegaMs.CompareTo(b.ChegaMs) : a.Ordem.CompareTo(b.Ordem));
		return chegadas;
	}

	/// <summary>
	/// RODA O FIO INTEIRO na fila de producao, com o gerador simulado e o `_Process` irregular.
	/// O `delta` anda 16,7 ms +- 8 (semente fixa); a cada passo o gerador consome, os pacotes que
	/// "chegaram" entram, e a fila e puxada -- na mesma ordem do `VozOuvida._Process`.
	/// </summary>
	private Rodada RodarOFio(List<Pacote> chegadas, Func<double, bool>? falaNoAr = null, Action<double, FilaDeJitter>? aCadaPasso = null)
	{
		var r = new Rodada();
		double ocupacaoAoEntregar = 0, chegadaDoAtual = 0, agora = 0;
		// (pedido 235) A CHAVE E O NUMERO DA FILA, anotado quando o pacote entra: depois da primeira fala nova ele nao
		// e mais o numero do fio (a fila tira o salto), e e o da fila que volta no quadro tocado.
		var chegadaPorSeq = new Dictionary<ushort, double>();

		IOpusDecoder dec = OpusCodecFactory.CreateDecoder(VozLocal.TaxaDeSaida, 1);
		r.Fila = new FilaDeJitter(dec, (pcm, tipo, seq, _, _) =>
		{
			r.Gerador.Ocupacao += VozLocal.AmostrasPorQuadroDeSaida;
			if (tipo == FilaDeJitter.Tipo.Silencio) { r.Silencios++; return; }
			r.Gerador.Tocando = true;
			double soma = 0;
			for (int i = 0; i < VozLocal.AmostrasPorQuadroDeSaida; i++) { double v = pcm[i] / (double)short.MaxValue; soma += v * v; }
			chegadaPorSeq.TryGetValue(seq, out chegadaDoAtual);
			r.Tocados.Add(new QuadroTocado
			{
				Tipo = tipo, Seq = seq,
				Rms = Math.Sqrt(soma / VozLocal.AmostrasPorQuadroDeSaida),
				EPar = Energia(pcm, VozLocal.AmostrasPorQuadroDeSaida, HzPar, VozLocal.TaxaDeSaida),
				EImpar = Energia(pcm, VozLocal.AmostrasPorQuadroDeSaida, HzImpar, VozLocal.TaxaDeSaida),
				// boca-ouvido do lado de ca: quanto esperou no buffer + quanto ha na frente dele
				LatenciaMs = tipo == FilaDeJitter.Tipo.Normal
					? (agora - chegadaDoAtual) + ocupacaoAoEntregar * 1000.0 / VozLocal.TaxaDeSaida : 0,
			});
		});

		var rng = new Random(11);
		int proximo = 0;
		double ultimaChegada = double.NegativeInfinity;
		while (agora < chegadas[^1].ChegaMs + 600)
		{
			double delta = 16.7 + (rng.NextDouble() * 16 - 8);
			agora += delta;
			// FALA NO AR = chegou pacote nos ultimos 120 ms. E o unico criterio honesto pros zeros: na
			// pausa entre duas frases o gerador vazio e silencio legitimo, e num buraco de 50 ms ele e
			// picote. (O emissor manda hangover de 260 ms, entao dentro de uma frase nunca ha 120 ms
			// sem pacote.)
			//
			// (pedido 235) A REDE QUE PARA MAIS DE 120 ms escapava desse criterio -- a parada virava "pausa
			// entre duas frases" justo no pedaco em que o gerador seca. Quem roda uma fala SEGUIDA passa o
			// `falaNoAr` dela (o roteiro sabe quando ha fala), e o zero da parada e contado.
			long zerosAntes = r.Gerador.Zeros;
			r.Gerador.Consumir(delta, falaNoAr?.Invoke(agora) ?? agora - ultimaChegada <= 120);
			if (r.Gerador.Zeros > zerosAntes) r.Secas.Add((agora, r.Gerador.Zeros - zerosAntes));

			while (proximo < chegadas.Count && chegadas[proximo].ChegaMs <= agora)
			{
				Pacote p = chegadas[proximo++];
				ultimaChegada = p.ChegaMs;
				r.Fila.Receber(p.Seq, p.Dados, 0, false, (long)agora, p.Anterior);
				chegadaPorSeq.TryAdd(r.Fila.UltimoRecebido, p.ChegaMs);
			}

			ocupacaoAoEntregar = r.Gerador.Ocupacao;
			r.Fila.Puxar(r.Gerador.Ocupacao, GeradorSimulado.Capacidade - r.Gerador.Ocupacao, (long)agora);
			aCadaPasso?.Invoke(agora, r.Fila);
		}
		return r;
	}

	private void OFioComJitter()
	{
		GD.Print("[diagvoz] --- 6. o fio com jitter: a fila de producao, um gerador simulado ---");
		List<Pacote> chegadas = Roteiro(CodificarOFio());
		int perdidos = QuadrosNoFio - chegadas.Select(p => p.Seq).Distinct().Count();

		Rodada r = RodarOFio(chegadas);
		FilaDeJitter f = r.Fila;
		List<QuadroTocado> voz = r.Tocados;
		int normais = voz.Count(q => q.Tipo == FilaDeJitter.Tipo.Normal);
		int fec = voz.Count(q => q.Tipo == FilaDeJitter.Tipo.Fec);
		int plc = voz.Count(q => q.Tipo == FilaDeJitter.Tipo.Plc);
		int esticados = voz.Count(q => q.Tipo == FilaDeJitter.Tipo.Esticado);
		double latencia = voz.Where(q => q.Tipo == FilaDeJitter.Tipo.Normal).Select(q => q.LatenciaMs).DefaultIfEmpty(0).Average();

		GD.Print($"[diagvoz]   ...  fio: {QuadrosNoFio} enviados, {chegadas.Count} chegadas ({perdidos} perdidos, 1 duplicata, 1 par fora de ordem, 1 atrasado)");
		GD.Print($"[diagvoz]   ...  tocados: {normais} normais + {fec} FEC + {plc} PLC + {esticados} esticados | soltos {f.Soltos} | "
			   + $"atrasados {f.Atrasados} | duplicados {f.Duplicados} | reinicios {f.Reinicios} | alvo final {f.Alvo} quadros");
		GD.Print($"[diagvoz]   ...  zeros no alto-falante com fala no ar: {r.Gerador.Zeros} amostras | underruns contados pela fila: {f.Underruns} | "
			   + $"latencia media no ouvinte (buffer + fila do gerador): {latencia:0} ms");
		// (i) ZERO underruns depois da pre-carga -- a medida e do gerador simulado, nao da fila.
		Conferir(r.Gerador.Zeros == 0,
			"(i) depois da pre-carga NENHUM zero foi inserido com fala no ar (o gerador nunca secou)",
			$"{r.Gerador.Zeros} amostras de zero");
		Conferir(voz.Count > 0 && voz[0].Tipo == FilaDeJitter.Tipo.Normal,
			"(i) e o primeiro quadro de voz tocado e um quadro de verdade, com a pre-carga na frente dele");

		// (ii) cada quadro enviado ocupou EXATAMENTE uma vaga na saida: tocado, remendado ou solto de
		// proposito. Um a mais seria duplicata tocada; um a menos, truncamento ou vaga pulada calada.
		Conferir(normais + fec + plc + f.Soltos == QuadrosNoFio,
			$"(ii) amostras tocadas = amostras enviadas: normais + FEC + PLC + soltos = {QuadrosNoFio}",
			$"{normais} + {fec} + {plc} + {f.Soltos} = {normais + fec + plc + f.Soltos}");
		Conferir(f.Soltos <= 2, "(ii) e a deriva soltou no maximo 2 quadros em 3 s de fio cheio de rajada", $"{f.Soltos}");
		Conferir(f.Duplicados == 1, "a duplicata foi descartada (e so ela)", $"{f.Duplicados}");
		Conferir(f.Atrasados == 1, "o pacote 400 ms atrasado foi descartado (a vaga dele ja tinha sido remendada, e o alvo subiu)", $"{f.Atrasados}");

		// (iii) a ORDEM, ouvida: o i-esimo quadro que saiu tem que ser o de sequencia i -- e o tom que
		// domina nele tem que ser o da paridade de i. A primeira metade le o que a fila DIZ que tocou; a
		// segunda ouve o que saiu, e nao depende da fila dizer a verdade.
		(int posicaoErrada, int tomErrado) = ForaDaOrdem(voz);
		Conferir(posicaoErrada == 0, "(iii) as vagas tocadas sao consecutivas, do 0 ao 149, sem pular nem repetir", $"{posicaoErrada} fora da posicao");
		Conferir(tomErrado == 0,
			"(iii) o par fora de ordem (61 antes de 60) tocou na ORDEM CERTA: em cada posicao domina o tom daquela vaga (ouvido)",
			$"{tomErrado} quadro(s) decodificado(s) com o tom da outra paridade");

		// (iv) a perda coberta: cada vaga perdida saiu com FEC ou PLC, e com energia.
		double rmsNormal = Mediana(voz.Where(q => q.Tipo == FilaDeJitter.Tipo.Normal).Select(q => q.Rms));
		var perdidas = Enumerable.Range(0, QuadrosNoFio).Where(k => k % 20 == 7).Select(k => (ushort)k).ToList();
		int cobertas = perdidas.Count(k => voz.Any(q => q.Seq == k && q.Tipo is FilaDeJitter.Tipo.Fec or FilaDeJitter.Tipo.Plc && q.Rms > rmsNormal * 0.25));
		Conferir(cobertas == perdidas.Count,
			"(iv) toda vaga perdida foi coberta por FEC ou PLC com energia (nao caiu a zero no buraco)",
			$"{cobertas} de {perdidas.Count} (rms normal {rmsNormal:0.000})");
		int fecComOTomCerto = voz.Count(q => q.Tipo == FilaDeJitter.Tipo.Fec && (q.Seq % 2 == 0 ? q.EPar > q.EImpar : q.EImpar > q.EPar));
		Conferir(fec >= perdidas.Count && fecComOTomCerto * 3 >= fec * 2,
			"(iv) e pelo FEC de verdade: a copia que o seguinte carrega tem o tom do PERDIDO, nao do anterior",
			$"FEC {fec} ({fecComOTomCerto} com o tom certo), PLC {plc}");

		// a adaptacao: os buracos de 50 ms passaram do alvo inicial de 60 ms menos a reserva, entao
		// houve esticada -- e o alvo subiu por isso, sem passar do teto.
		Conferir(f.Alvo > FilaDeJitter.AlvoInicial && f.Alvo <= FilaDeJitter.AlvoMaximo,
			"o alvo subiu depois dos buracos e ficou dentro do teto (adaptativo)", $"{f.Alvo} quadros");
		Conferir(esticados <= QuadrosNoFio / 10, "e as esticadas foram poucas (o alvo maior absorveu o resto)", $"{esticados}");

		// ============================ O DEFEITO INJETADO ============================
		// A fila desligada e o `VozOuvida` de antes: decodifica e empurra na chegada. A MESMA
		// alimentacao tem que secar o gerador -- senao a linha verde de (i) nao prova nada.
		FilaDeJitter.SemFilaDeTeste = true;
		try
		{
			Rodada d = RodarOFio(chegadas);
			var seqsSemFila = d.Tocados.Select(q => q.Seq).ToList();
			bool invertido = seqsSemFila.Zip(seqsSemFila.Skip(1)).Any(p => (short)(ushort)(p.Second - p.First) < 0);
			(int posicaoErradaSemFila, int tomErradoSemFila) = ForaDaOrdem(d.Tocados);
			GD.Print($"[diagvoz]   ...  SEM a fila: zeros {d.Gerador.Zeros} | tocados {d.Tocados.Count} | fora da posicao {posicaoErradaSemFila} | tom errado {tomErradoSemFila}");
			Injetar("com a fila de jitter DESLIGADA a mesma alimentacao insere zeros (a linha (i) fica vermelha)",
				d.Gerador.Zeros > 0, $"{d.Gerador.Zeros} amostras de zero");
			Injetar("...e o par fora de ordem toca invertido, e a duplicata toca duas vezes (a linha (iii) fica vermelha)",
				invertido && tomErradoSemFila > 0, $"invertido={invertido}, {tomErradoSemFila} com o tom errado");
			Injetar("...e os perdidos nao sao cobertos (a linha (ii) fica vermelha)",
				d.Tocados.Count(q => q.Tipo == FilaDeJitter.Tipo.Normal) < QuadrosNoFio, $"{d.Tocados.Count} tocados de {QuadrosNoFio}");
		}
		finally { FilaDeJitter.SemFilaDeTeste = false; }

		AFilaNumaFalaRetomada();
	}

	/// <summary>
	/// A ORDEM PELA POSICAO: o i-esimo quadro de voz que saiu (esticadas nao contam, elas nao ocupam
	/// vaga) deveria ser a vaga `primeiro + i`. Devolve quantos a fila DISSE estar em outra vaga e
	/// quantos quadros DECODIFICADOS DE VERDADE (os normais) tem, ouvindo, o tom da outra paridade.
	///
	/// A COPIA FEC FICA DE FORA DO OUVIDO: ela e uma reconstrucao de taxa mais baixa, e em super-wide (24
	/// kHz codificado, 48 ouvido) ela devolve o tom certo em 9 de 10 (medido pela familia 2, que e quem a
	/// cobra). Contar a copia aqui fazia a ORDEM parecer errada quando o que falhou foi a copia -- um em dez.
	/// </summary>
	private static (int PosicaoErrada, int TomErrado) ForaDaOrdem(List<QuadroTocado> voz)
	{
		int posicaoErrada = 0, tomErrado = 0, i = 0;
		ushort primeiro = voz.Count > 0 ? voz[0].Seq : (ushort)0;
		foreach (QuadroTocado q in voz)
		{
			if (q.Tipo == FilaDeJitter.Tipo.Esticado) continue;
			ushort esperada = (ushort)(primeiro + i);
			if (q.Seq != esperada) posicaoErrada++;
			if (q.Tipo == FilaDeJitter.Tipo.Normal
				&& (esperada % 2 == 0 ? q.EPar < q.EImpar : q.EImpar < q.EPar)) tomErrado++;
			i++;
		}
		return (posicaoErrada, tomErrado);
	}

	private static double Mediana(IEnumerable<double> xs)
	{
		var v = xs.OrderBy(x => x).ToList();
		return v.Count == 0 ? 0 : v[v.Count / 2];
	}

	/// <summary>
	/// DUAS FRASES COM PAUSA NO MEIO: a segunda tambem comeca com pre-carga -- e continua a sequencia.
	///
	/// E o caso de toda conversa (a pessoa solta a tecla e aperta de novo), e era onde o desmonte de
	/// 1,5 s recriava tudo. Aqui a fila e a mesma, o gerador esvaziou na pausa, e a segunda frase tem
	/// que sair sem zero nenhum. E o fim de fala nao pode ter contado como engasgo: o alvo fica onde
	/// estava.
	/// </summary>
	private void AFilaNumaFalaRetomada()
	{
		List<Pacote> fio = CodificarOFio();
		var chegadas = new List<Pacote>();
		int ordem = 0;
		for (int k = 0; k < 40; k++) chegadas.Add(new Pacote { Seq = fio[k].Seq, Dados = fio[k].Dados, ChegaMs = 100 + 20 * k, Ordem = ordem++ });
		for (int k = 40; k < 80; k++) chegadas.Add(new Pacote { Seq = fio[k].Seq, Dados = fio[k].Dados, ChegaMs = 100 + 20 * k + 1500, Ordem = ordem++ });

		Rodada r = RodarOFio(chegadas);
		int normais = r.Tocados.Count(q => q.Tipo == FilaDeJitter.Tipo.Normal);
		GD.Print($"[diagvoz]   ...  duas frases com 1,5 s de pausa: {normais} normais, zeros {r.Gerador.Zeros}, reinicios {r.Fila.Reinicios}, alvo {r.Fila.Alvo}");
		Conferir(r.Gerador.Zeros == 0, "a segunda frase (mesma fila, gerador vazio) tambem saiu sem zero nenhum", $"{r.Gerador.Zeros}");
		Conferir(normais == 80, "e as duas frases tocaram inteiras", $"{normais}");
		Conferir(r.Fila.Alvo == FilaDeJitter.AlvoInicial,
			"o fim da primeira frase NAO contou como engasgo (o alvo ficou no inicial)", $"{r.Fila.Alvo}");
	}

	// =====================================================================
	// 7. O EMISSOR
	// =====================================================================
	private static void Ruido(short[] q, float amp, Random rng)
	{
		for (int i = 0; i < q.Length; i++) q[i] = (short)((rng.NextDouble() * 2 - 1) * amp * short.MaxValue);
	}

	private static short[] QuadroAlto()
	{
		var q = new short[VozLocal.AmostrasPorQuadro];
		Somar(q, 500f, 0.3f);
		return q;
	}

	private static short[] QuadroBaixo(float amp, Random rng)
	{
		var q = new short[VozLocal.AmostrasPorQuadro];
		Ruido(q, amp, rng);
		return q;
	}

	private void OEmissorNaoPicota()
	{
		GD.Print("[diagvoz] --- 7. o emissor: portao com memoria, engasgo sem rajada, anti-alias ---");
		OPortaoTemMemoria();
		OEngasgoNaoViraRajada();
		OReamostradorNaoDobra();
	}

	/// <summary>
	/// O PORTAO, medido em quadros que passam. Dez altos e quarenta de ar de quarto: saem 10 + 13 (o
	/// hangover), nem 10 (o portao antigo, que cortava a pausa) nem 50 (um portao sem limiar). E a
	/// histerese: o que fica entre a metade e o limiar mantem o portao aberto, mas nao o abre.
	/// </summary>
	private void OPortaoTemMemoria()
	{
		var rng = new Random(3);
		const float limiar = 0.02f;
		int Passam(Microfone.PortaoDeVoz p, IEnumerable<short[]> quadros) => quadros.Count(q => p.Passa(q, limiar));

		IEnumerable<short[]> FalaEPausa() =>
			Enumerable.Range(0, 10).Select(_ => QuadroAlto()).Concat(Enumerable.Range(0, 40).Select(_ => QuadroBaixo(0.004f, rng)));

		int comHangover = Passam(new Microfone.PortaoDeVoz(), FalaEPausa());
		Conferir(comHangover == 10 + Microfone.PortaoDeVoz.QuadrosDeHangover,
			$"10 quadros de fala + 40 de ar: saem 10 + {Microfone.PortaoDeVoz.QuadrosDeHangover} (o hangover de 260 ms), e depois cala",
			$"{comHangover}");
		Injetar("com o hangover ZERADO (o portao antigo) a pausa e cortada na hora: saem so os 10",
			Passam(new Microfone.PortaoDeVoz(0), FalaEPausa()) == 10);

		Conferir(Passam(new Microfone.PortaoDeVoz(), Enumerable.Range(0, 20).Select(_ => QuadroBaixo(0.004f, rng))) == 0,
			"so ar de quarto, do inicio: NENHUM quadro sai (o hangover nao abre portao)");

		// A HISTERESE: 0,015 esta entre a metade (0,01) e o limiar (0,02).
		var meio = new short[VozLocal.AmostrasPorQuadro];
		Somar(meio, 500f, 0.015f);
		var portao = new Microfone.PortaoDeVoz();
		Conferir(Passam(portao, Enumerable.Repeat(meio, 10)) == 0, "abaixo do limiar mas acima da metade, de portao FECHADO: nao abre");
		Conferir(portao.Passa(QuadroAlto(), limiar) && Passam(portao, Enumerable.Repeat(meio, 30)) == 30,
			"depois de um quadro alto, os mesmos 0,015 MANTEM o portao aberto por 30 quadros (histerese, nao hangover)");
		portao.Fechar();
		Conferir(Passam(portao, Enumerable.Repeat(meio, 5)) == 0, "e soltar a tecla (`Fechar`) apaga a memoria");
	}

	/// <summary>
	/// PELO CAMINHO DE PRODUCAO: a onda entra pela `FonteDeTeste`, passa pelo anel, pelo portao, pelo
	/// codificador, e o espiao conta o que `Mandar` mandou. Uma fonte que devolve 25 quadros numa
	/// visita so (o jogo travou meio segundo) tem que virar 5 pacotes -- e 20 descartes contados.
	/// </summary>
	private void OEngasgoNaoViraRajada()
	{
		var rng = new Random(5);
		int mandados = 0;
		void Contar(int bytes, int amostras) => mandados++;
		Microfone.Espiao += Contar;

		// A FONTE DEVOLVE ATE `cota` QUADROS POR VISITA -- e a cota e o que distingue "um quadro por
		// quadro de tela" (jogo) de "25 de uma vez" (engasgo). Sem ela o dreno esvaziaria a fila
		// inteira na primeira visita, e o teste da pausa mediria o anel em vez do portao.
		var fila = new Queue<short[]>();
		int cota = 0;
		Microfone.FonteDeTeste = q =>
		{
			if (fila.Count == 0 || cota <= 0) return false;
			cota--;
			Array.Copy(fila.Dequeue(), q, q.Length);
			return true;
		};

		var mic = new Microfone { Name = "MicrofoneDoEngasgo" };
		AddChild(mic);
		void Visita(int quadros) { cota = quadros; mic.DrenarDeTeste(); }
		try
		{
			// A PAUSA DENTRO DA FRASE, PELO CAMINHO INTEIRO: um quadro por visita, como em jogo.
			for (int i = 0; i < 10; i++) fila.Enqueue(QuadroAlto());
			for (int i = 0; i < 40; i++) fila.Enqueue(QuadroBaixo(0.004f, rng));
			while (fila.Count > 0) Visita(1);
			Conferir(mandados == 10 + Microfone.PortaoDeVoz.QuadrosDeHangover,
				$"pelo `Mandar` de producao, 10 de fala + 40 de ar mandam {10 + Microfone.PortaoDeVoz.QuadrosDeHangover} pacotes",
				$"{mandados}");

			// O ENGASGO: 25 quadros numa visita so.
			mandados = 0;
			for (int i = 0; i < 25; i++) fila.Enqueue(QuadroAlto());
			Visita(25);
			Conferir(mandados == Microfone.QuadrosProntos.Teto,
				$"25 quadros acumulados numa visita (engasgo de 500 ms) viram {Microfone.QuadrosProntos.Teto} pacotes, nao 25",
				$"{mandados} mandados");
			Conferir(mic.QuadrosDescartadosPorEngasgo == 25 - Microfone.QuadrosProntos.Teto,
				"e os 20 mais VELHOS foram os descartados (contados)", $"{mic.QuadrosDescartadosPorEngasgo}");

			// O CONTRA-EXEMPLO: tres quadros numa visita e a rajada legitima de um quadro de tela longo.
			mandados = 0;
			for (int i = 0; i < 3; i++) fila.Enqueue(QuadroAlto());
			Visita(3);
			Conferir(mandados == 3 && mic.QuadrosDescartadosPorEngasgo == 25 - Microfone.QuadrosProntos.Teto,
				"tres quadros numa visita (quadro de tela longo) saem os tres, sem descarte", $"{mandados}");
		}
		finally
		{
			// METODO NOMEADO E `-=`; os dois espioes sao estaticos e sobreviveriam a este no.
			Microfone.Espiao -= Contar;
			Microfone.FonteDeTeste = null;
			mic.QueueFree();
		}

		// E O ANEL SOZINHO, com o teto de 25 no lugar do de 5: a mesma medida passa a ver 25. E o que
		// separa "o anel corta" de "a fonte devolveu menos".
		var largo = new Microfone.QuadrosProntos(25);
		for (int i = 0; i < 25; i++) largo.Por(QuadroAlto());
		int saiu = 0;
		largo.Despachar(_ => saiu++);
		Injetar("com o anel alargado pra 25 (o dreno antigo) os 25 saem de uma vez", saiu == 25 && largo.Descartados == 0, $"{saiu}");
	}

	/// <summary>
	/// O ANTI-ALIAS, medido: 1 kHz + 12 kHz a 48 kHz. A 16 kHz o 12 kHz nao existe -- ele DOBRA pra
	/// 4 kHz, em cima das consoantes. Depois do reamostrador de producao, a energia em 4 kHz tem que
	/// ser uma fracao pequena da de 1 kHz; pegando uma amostra a cada tres (o reamostrador antigo,
	/// escrito aqui como contra-exemplo) ela e IGUAL.
	/// </summary>
	private void OReamostradorNaoDobra()
	{
		const double taxa = 48000;
		var cru = new Vector2[(int)(taxa * 0.25)];
		for (int i = 0; i < cru.Length; i++)
		{
			float v = 0.3f * MathF.Sin(2 * MathF.PI * 1000f * i / (float)taxa)
					+ 0.3f * MathF.Sin(2 * MathF.PI * 20000f * i / (float)taxa);
			cru[i] = new Vector2(v, v);
		}

		short[] ultimo = [];
		int fechados = new Microfone.Reamostrador(taxa).Alimentar(cru, q => ultimo = (short[])q.Clone());
		Conferir(fechados == 12, "250 ms a 48 kHz fecham exatamente 12 quadros de 20 ms (o passo fracionario nao deriva)", $"{fechados}");

		double e1k = Energia(ultimo, ultimo.Length, 1000f);
		double e4k = Energia(ultimo, ultimo.Length, 4000f);
		double razao = e4k / Math.Max(e1k, 1e-9);
		GD.Print($"[diagvoz]   ...  reamostrado: E(1 kHz)={e1k:0.0000} E(4 kHz, o 20 kHz dobrado)={e4k:0.0000}  razao={razao:0.000} ({20 * Math.Log10(Math.Max(razao, 1e-9)):0.0} dB)");
		Conferir(e1k > 0.1, "o 1 kHz atravessa o reamostrador (a voz nao e comida junto com o alias)", $"{e1k:0.000}");
		Conferir(razao < 0.12, "o 20 kHz dobrado em 4 kHz (48 -> 24 kHz) cai mais de 18 dB (anti-alias de verdade)", $"{razao:0.000}");

		// O CONTRA-EXEMPLO: uma amostra a cada tres, sem filtro -- o que o `Drenar` fazia.
		var pontual = new short[VozLocal.AmostrasPorQuadro];
		int ini = cru.Length - 2 * VozLocal.AmostrasPorQuadro;
		for (int i = 0; i < pontual.Length; i++)
		{
			Vector2 s = cru[ini + 2 * i];
			pontual[i] = (short)Mathf.Clamp((int)((s.X + s.Y) * 0.5f * short.MaxValue), short.MinValue, short.MaxValue);
		}
		double razaoPontual = Energia(pontual, pontual.Length, 4000f) / Math.Max(Energia(pontual, pontual.Length, 1000f), 1e-9);
		Injetar("pegando uma amostra a cada duas (o reamostrador antigo) o 20 kHz dobra INTEIRO pra 4 kHz",
			razaoPontual > 0.7, $"razao {razaoPontual:0.000}");

		// E A PLACA DE 44,1 kHz: o passo e 2,75625 e mesmo assim 250 ms fecham 12 quadros.
		var cru441 = new Vector2[(int)(44100 * 0.25)];
		for (int i = 0; i < cru441.Length; i++)
		{
			float v = 0.3f * MathF.Sin(2 * MathF.PI * 1000f * i / 44100f);
			cru441[i] = new Vector2(v, v);
		}
		int fechados441 = new Microfone.Reamostrador(44100).Alimentar(cru441, q => ultimo = (short[])q.Clone());
		Conferir(fechados441 == 12 && Energia(ultimo, ultimo.Length, 1000f) > 0.1,
			"a 44,1 kHz (passo 1,8375) tambem: 12 quadros em 250 ms, e o 1 kHz continua 1 kHz", $"{fechados441} quadros");
	}

	/// <summary>
	/// 9 -- O GANHO AUTOMATICO. O dono: "o audio do voice chat naturalmente ta muito baixo". A regra e pura
	/// (`Microfone.ControleDeGanho`), entao mede-se com senos: a voz baixa sobe ate o alvo, a alta nao e
	/// tocada, o grito depois do sussurro nao serra, o ar nao vira chiado -- e o ganho FIXO de ontem
	/// (teto 1x) deixa a voz baixa exatamente onde estava.
	/// </summary>
	private void OGanhoAutomaticoLevantaAVozBaixa()
	{
		GD.Print("[diagvoz] --- 9. o ganho automatico: voz baixa sobe, voz alta nao estoura, ar nao vira chiado ---");
		static double Rms(short[] q) { double s = 0; foreach (short a in q) { double v = a / (double)short.MaxValue; s += v * v; } return Math.Sqrt(s / q.Length); }
		static short[] Seno(float amp) { var q = new short[VozLocal.AmostrasPorQuadro]; Somar(q, 500f, amp); return q; }

		var agc = new Microfone.ControleDeGanho();
		double rmsBaixo = Rms(Seno(0.03f));
		short[] ultimo = Seno(0.03f);
		for (int i = 0; i < 60; i++) { ultimo = Seno(0.03f); agc.Aplicar(ultimo); }
		double depois = Rms(ultimo);
		Conferir(depois > rmsBaixo * 3 && depois >= Microfone.ControleDeGanho.RmsAlvo * 0.8,
			$"uma voz a -33 dBFS (RMS {rmsBaixo:0.000}) sobe em 60 quadros (1,2 s) pra perto do alvo {Microfone.ControleDeGanho.RmsAlvo}",
			$"RMS {depois:0.000}, ganho {agc.Ganho:0.00}x");
		Conferir(agc.Ganho <= Microfone.ControleDeGanho.GanhoMax + 1e-3, "...e o ganho respeita o teto de 8x", $"{agc.Ganho:0.00}x");

		var alto = new Microfone.ControleDeGanho();
		short[] forte = Seno(0.9f);
		double rmsForte = Rms(forte);
		alto.Aplicar(forte);
		Conferir(Math.Abs(alto.Ganho - 1f) < 1e-3 && Math.Abs(Rms(forte) - rmsForte) < 1e-6,
			"uma voz ja alta (-1 dBFS) passa INTACTA: ganho 1x, nem um bit mexido", $"ganho {alto.Ganho:0.00}x");

		short[] grito = Seno(0.9f);
		agc.Aplicar(grito);
		int pico = grito.Max(a => Math.Abs((int)a));
		Conferir(pico < short.MaxValue && agc.Ganho < 4f,
			"um grito logo depois do sussurro: o ganho cai na hora (metade do caminho num quadro) e o pico nao serra no teto",
			$"pico {pico}, ganho {agc.Ganho:0.00}x");

		var ar = new Microfone.ControleDeGanho();
		var rng = new Random(7);
		for (int i = 0; i < 100; i++) ar.Aplicar(QuadroBaixo(0.001f, rng));
		Conferir(Math.Abs(ar.Ganho - 1f) < 1e-3, "cem quadros de AR (abaixo do piso) nao movem o ganho: silencio nao vira chiado", $"{ar.Ganho:0.00}x");

		var preso = new Microfone.ControleDeGanho(ganhoMax: 1f);
		short[] q = Seno(0.03f);
		for (int i = 0; i < 60; i++) { q = Seno(0.03f); preso.Aplicar(q); }
		Injetar("com o teto em 1x (o ganho FIXO de ontem) a voz baixa continua exatamente baixa", Rms(q) < rmsBaixo * 1.01, $"RMS {Rms(q):0.000}");

		Conferir(VozLocal.TaxaDeAmostragem == 24000 && VozLocal.AmostrasPorQuadro == 480 && VozLocal.BitsPorSegundo >= 28000,
			"CONTRATO: a voz sai em super-wide (24 kHz, 480 amostras por quadro) com bitrate que enche a banda (>= 28 kbit/s)",
			$"{VozLocal.TaxaDeAmostragem} Hz, {VozLocal.AmostrasPorQuadro}, {VozLocal.BitsPorSegundo} bit/s");
	}

	// =====================================================================
	// 8. A TORNEIRA
	// =====================================================================
	/// <summary>
	/// O BALDE NOVO, no objeto puro (o caminho de verdade e medido na `--vozteste`, pelo contador do
	/// servidor). Dez de uma vez e a rajada honesta de dois drenos juntos: passa inteira. Vinte e a rajada
	/// de quem esta longe, depois de a rota dele parar 400 ms (pedido 235): passa inteira tambem. Quarenta
	/// e um cliente modificado: exatamente quinze morrem.
	/// </summary>
	private void ATorneiraAceitaARajadaHonesta()
	{
		GD.Print("[diagvoz] --- 8. a torneira: rajada de 20 passa, rajada de 40 perde 15 ---");
		var honesta = new VozLocal.Torneira();
		int passaram = Enumerable.Range(0, 10).Count(_ => honesta.Cabe(1000, 40));
		Conferir(passaram == 10 && honesta.Recusados == 0,
			"10 quadros no mesmo instante passam INTEIROS (era 5, e 5 picotava voz honesta)", $"{passaram} passaram, {honesta.Recusados} recusados");

		// (pedido 235) A RAJADA DE QUEM ESTA LONGE: a rota de quem fala parou 400 ms e entregou os 20 quadros de uma vez.
		// O numero e LITERAL de proposito -- uma regua que lesse a constante passaria com qualquer balde.
		var longe = new VozLocal.Torneira();
		passaram = Enumerable.Range(0, 20).Count(_ => longe.Cabe(1000, 40));
		Conferir(passaram == 20 && longe.Recusados == 0,
			"20 quadros no mesmo instante (a rota de quem fala parou 400 ms) passam INTEIROS (o balde de 15 matava 5, calado)",
			$"{passaram} passaram, {longe.Recusados} recusados");

		var desonesta = new VozLocal.Torneira();
		passaram = Enumerable.Range(0, 40).Count(_ => desonesta.Cabe(1000, 40));
		Conferir(passaram == (int)VozLocal.RajadaDeQuadros && desonesta.Recusados == 40 - (int)VozLocal.RajadaDeQuadros,
			$"40 no mesmo instante: {VozLocal.RajadaDeQuadros} passam e {40 - VozLocal.RajadaDeQuadros} sao recusados",
			$"{passaram} passaram, {desonesta.Recusados} recusados");
		Conferir(VozLocal.RajadaDeQuadros * VozLocal.MsPorQuadro == 500, "o balde vale 500 ms", $"{VozLocal.RajadaDeQuadros * VozLocal.MsPorQuadro} ms");
		Conferir(VozLocal.RajadaDeQuadros < FilaDeJitter.Capacidade,
			"e continua menor que a janela de quem ouve: rajada que passa na torneira cabe na fila",
			$"{VozLocal.RajadaDeQuadros} < {FilaDeJitter.Capacidade}");
	}

	// =====================================================================
	// 10. A REDE DE QUEM ESTA LONGE (pedido 235)
	// =====================================================================
	/// <summary>
	/// *"uns jogadores gringos estavam reclamando de bugs no audio, brasileiro tava dboa, mas alguns gringos
	/// tiveram problemas de voz picotar ou perda de qualidade"* -- o dono, 2026-11-15.
	///
	/// As familias de cima medem jitter de ate 55 ms e perda avulsa: a rede de quem esta PERTO num dia ruim. A
	/// de quem esta longe tem duas coisas que nenhuma delas tinha -- a rota que PARA mais de 100 ms e entrega
	/// de uma vez o que segurou, e a perda em RAJADA. Pra a fila, a primeira era "fim de fala" (o gerador
	/// secava e ela nao aprendia nada) e a segunda era uma fileira de remendos tocados no relogio (a fala
	/// voltava atrasada e a deriva soltava quadro bom pra desfazer).
	///
	/// Cada medida aqui roda a MESMA rede com o conserto e com o defeito de volta (os `Sem...DeTeste` da
	/// fila, ou a sequencia sem o salto do emissor): a linha verde so vale se a vermelha existe.
	/// </summary>
	private void ARedeDeQuemEstaLonge()
	{
		GD.Print("[diagvoz] --- 10. a rede de quem esta longe: a parada de rede, a pausa de fala e o buraco grande (pedido 235) ---");
		AParadaDeRedeEhMedida();
		APausaDeFalaNaoEhParada();
		ARajadaPartidaNaoViraSilencio();
		AFronteiraDeFalaNaRajada();
		OBuracoGrandeEhPulado();
		OsReordenadosNaoSaoBuraco();
		ATravadaDeQuemOuveNaoEhParada();
		AContaDaAVoltaSemRecomecar();
		OEmissorMarcaAFalaNova();
	}

	/// <summary>
	/// UMA FALA SEGUIDA COM PARADAS DE REDE: o que chegaria dentro de cada parada so chega no fim dela, em
	/// ordem (uma fila de roteador nao embaralha). A sequencia e a do emissor de producao
	/// (<see cref="VozLocal.ContaDeQuadros"/>). Com `restoDepois`, so o PRIMEIRO pacote segurado chega no fim
	/// da parada, e o resto da rajada tantos ms depois -- a rajada que atravessa duas visitas do `_Process`.
	/// </summary>
	private static List<Pacote> ComParadas(List<Pacote> fio, IReadOnlyList<(double De, double Dura)> paradas, double restoDepois = 0)
	{
		var conta = new VozLocal.ContaDeQuadros();
		var chegadas = new List<Pacote>();
		int ordem = 0;
		foreach (Pacote p in fio)
		{
			double t = 100 + 20.0 * p.Seq;
			foreach ((double de, double dura) in paradas)
			{
				if (t < de || t >= de + dura + restoDepois) continue;
				t = de + dura + (t - 20 < de ? 0 : restoDepois);
				break;
			}
			chegadas.Add(new Pacote { Seq = conta.Proximo(), Dados = p.Dados, ChegaMs = t, Ordem = ordem++ });
		}
		chegadas.Sort((a, b) => a.ChegaMs != b.ChegaMs ? a.ChegaMs.CompareTo(b.ChegaMs) : a.Ordem.CompareTo(b.Ordem));
		return chegadas;
	}

	/// <summary>
	/// 130 s de fala seguida. Nos primeiros 43 s a rota para 160 ms a cada 10 s (5 paradas) e entrega de uma
	/// vez o que segurou; depois fica limpa. A primeira parada seca o gerador (ninguem adivinha a primeira);
	/// o que se cobra e que as OUTRAS nao sequem, que o alvo fique la em cima enquanto a rota para, e que
	/// ele desca de novo quando ela parar de parar.
	/// </summary>
	private void AParadaDeRedeEhMedida()
	{
		const int Quadros = 6500;
		const double Dura = 160;
		var paradas = Enumerable.Range(0, 5).Select(i => (De: 2100.0 + 10000 * i, Dura)).ToList();
		List<Pacote> chegadas = ComParadas(CodificarOFio(Quadros), paradas);
		double fim = chegadas[^1].ChegaMs;
		double fimDaPrimeira = paradas[0].De + Dura + 100;

		(Rodada R, int AlvoAos70, int SoltosAos70) Rodar(bool semMedir)
		{
			FilaDeJitter.SemMedirParadaDeTeste = semMedir;
			try
			{
				int alvo = 0, soltos = 0;
				Rodada r = RodarOFio(chegadas, t => t >= 140 && t <= fim, (t, f) => { if (t <= 70000) { alvo = f.Alvo; soltos = f.Soltos; } });
				return (r, alvo, soltos);
			}
			finally { FilaDeJitter.SemMedirParadaDeTeste = false; }
		}

		string Linha(string nome, Rodada r, int alvoAos70, int soltosAos70) =>
			$"[diagvoz]   ...  {nome}: paradas medidas {r.Fila.Paradas} | gerador seco {r.MsDeSecaEntre(0, fimDaPrimeira):0} ms na 1a parada e "
		  + $"{r.MsDeSecaEntre(fimDaPrimeira, fim):0} ms nas outras 4 | quadros bons soltos ate os 70 s: {soltosAos70} | alvo aos 70 s {alvoAos70} quadros, no fim {r.Fila.Alvo}";

		(Rodada hoje, int alvoHoje, int soltosHoje) = Rodar(semMedir: false);
		(Rodada antes, int alvoAntes, int soltosAntes) = Rodar(semMedir: true);
		GD.Print($"[diagvoz]   ...  rede: {Quadros} quadros (130 s de fala seguida), 5 paradas de {Dura:0} ms, uma a cada 10 s, a mesma nas duas rodadas");
		GD.Print(Linha("a fila de HOJE (mede a parada)        ", hoje, alvoHoje, soltosHoje));
		GD.Print(Linha("a fila de ANTES (vao > 100 ms = fim de fala)", antes, alvoAntes, soltosAntes));

		Conferir(hoje.Fila.Paradas == 5, "(parada) as 5 paradas de 160 ms foram MEDIDAS como parada de rede (a mesma fala, segurada)", $"{hoje.Fila.Paradas}");
		Conferir(hoje.MsDeSecaEntre(fimDaPrimeira, fim) == 0,
			"(parada) depois da primeira, NENHUMA parada seca o gerador: a fila cresceu ate cobrir uma igual",
			$"{hoje.MsDeSecaEntre(fimDaPrimeira, fim):0} ms de zero (a primeira custou {hoje.MsDeSecaEntre(0, fimDaPrimeira):0} ms)");
		Conferir(soltosHoje == 0, "(parada) e nenhum quadro bom foi solto pra desfazer atraso enquanto a rota parava", $"{soltosHoje}");
		Conferir(alvoHoje >= 9 && alvoHoje <= FilaDeJitter.AlvoMaximo,
			"(parada) 28 s depois da ultima parada o alvo AINDA cobre uma igual (a memoria de 60 s)", $"alvo {alvoHoje} quadros");
		Conferir(hoje.Fila.Alvo < 9,
			"(parada) e 88 s depois ele ja desceu de novo: o atraso so e pago enquanto a rota para", $"alvo final {hoje.Fila.Alvo} quadros");
		int normais = hoje.Tocados.Count(q => q.Tipo == FilaDeJitter.Tipo.Normal);
		Conferir(normais + hoje.Fila.Soltos == Quadros,
			"(parada) a fala inteira tocou (o que nao tocou foi solto de proposito, na descida do alvo)", $"{normais} + {hoje.Fila.Soltos}");

		Injetar("sem medir a parada (a fila de antes) as paradas seguintes SECAM o gerador de novo, e a rajada vira quadro bom solto",
			antes.Fila.Paradas == 0 && antes.MsDeSecaEntre(fimDaPrimeira, fim) >= 60 && soltosAntes >= 8 && alvoAntes < 9,
			$"{antes.MsDeSecaEntre(fimDaPrimeira, fim):0} ms de zero nas outras 4, {soltosAntes} soltos, alvo aos 70 s {alvoAntes}");
	}

	/// <summary>
	/// O CONTRA-EXEMPLO DA PARADA: a pessoa que PAROU DE FALAR. O portao fecha, abre de novo, e o emissor
	/// marca a fala nova com o salto na sequencia -- entao o mesmo vao de 240 ms nao e parada de rede, e o
	/// alvo nao se mexe. A injecao e a sequencia SEM o salto (o emissor de antes): ai a pausa e lida como
	/// parada e todo mundo ganharia 200 ms de atraso a cada frase.
	///
	/// E a pausa CURTA (80 ms: cabe dentro da janela em que a fila ainda acha que ha fala): a fila estica o
	/// fim da frase, que e o que ela deve fazer, e isso nao e engasgo.
	/// </summary>
	private void APausaDeFalaNaoEhParada()
	{
		List<Pacote> fio = CodificarOFio(80);
		Rodada Rodar(double vaoMs, bool salta)
		{
			var conta = new VozLocal.ContaDeQuadros();
			var chegadas = new List<Pacote>();
			for (int k = 0; k < 80; k++)
			{
				if (k == 40 && salta) conta.Calou();   // o portao fechou: a segunda frase e fala nova
				chegadas.Add(new Pacote { Seq = conta.Proximo(), Dados = fio[k].Dados, ChegaMs = 100 + 20 * k + (k >= 40 ? vaoMs - 20 : 0), Ordem = k });
			}
			return RodarOFio(chegadas);
		}
		string Estado(Rodada r) => $"paradas {r.Fila.Paradas}, alvo {r.Fila.Alvo}, falas novas {r.Fila.FalasNovas}, fluxos {r.Fila.Reinicios}, "
								 + $"esticados {r.Fila.Esticados}, silencios {r.Silencios}, zeros {r.Gerador.Zeros}";

		Rodada longa = Rodar(240, salta: true), longaSemSalto = Rodar(240, salta: false);
		GD.Print($"[diagvoz]   ...  duas frases com 240 ms sem pacote entre elas: com o salto do emissor -> {Estado(longa)} | sem -> {Estado(longaSemSalto)}");
		Conferir(longa.Fila.Paradas == 0 && longa.Fila.Alvo == FilaDeJitter.AlvoInicial && longa.Fila.FalasNovas == 1 && longa.Fila.Reinicios == 1,
			"(pausa) a pausa de quem fala (240 ms, a fala nova marcada pelo emissor) NAO e parada de rede: o alvo fica no inicial", Estado(longa));
		Conferir(longa.Gerador.Zeros == 0 && longa.Tocados.Count(q => q.Tipo == FilaDeJitter.Tipo.Normal) == 80,
			"(pausa) e as duas frases tocaram inteiras, sem zero", Estado(longa));
		Injetar("sem o salto do emissor (a sequencia seguida de antes) a MESMA pausa e lida como parada de rede: o alvo vai ao teto",
			longaSemSalto.Fila.Paradas == 1 && longaSemSalto.Fila.Alvo >= 9, Estado(longaSemSalto));

		Rodada curta = Rodar(80, salta: true), curtaSemSalto = Rodar(80, salta: false);
		GD.Print($"[diagvoz]   ...  duas frases com 80 ms sem pacote entre elas: com o salto -> {Estado(curta)} | sem -> {Estado(curtaSemSalto)}");
		Conferir(curta.Fila.Esticados > 0 && curta.Fila.Alvo == FilaDeJitter.AlvoInicial && curta.Fila.FalasNovas == 1 && curta.Fila.Reinicios == 1,
			"(pausa) a pausa CURTA (80 ms) estica o fim da frase e NAO conta como engasgo: quem chegou foi fala nova", Estado(curta));
		Rodada semPausa = Rodar(20, salta: false);
		Conferir(curta.Silencios > semPausa.Silencios && curta.Gerador.Zeros == 0
				 && curta.Tocados.Count(q => q.Tipo == FilaDeJitter.Tipo.Normal) == 80,
			"(pausa) e a fala nova colada na anterior repoe com silencio a folga que a pausa gastou (as duas frases tocam inteiras)",
			$"{curta.Silencios} quadros de silencio, contra {semPausa.Silencios} da fala sem pausa");
		Injetar("sem o salto, a mesma pausa curta conta como engasgo e o alvo sobe (o atraso que todo mundo ganhava a cada pausa)",
			curtaSemSalto.Fila.Alvo > FilaDeJitter.AlvoInicial, Estado(curtaSemSalto));
	}

	/// <summary>
	/// A RAJADA QUE ATRAVESSA DUAS VISITAS: a parada acaba, UM pacote chega, e o resto do que a rede segurou
	/// so entra 30 ms depois (no `_Process` seguinte). O alvo acabou de subir pra 10 e a fila tem 1 quadro:
	/// encher a diferenca de silencio seriam 180 ms de buraco em cima do buraco. Depois de uma parada a
	/// pre-carga e no maximo UM quadro.
	/// </summary>
	private void ARajadaPartidaNaoViraSilencio()
	{
		List<Pacote> fio = CodificarOFio(300);
		Rodada semParada = RodarOFio(ComParadas(fio, []));
		Rodada partida = RodarOFio(ComParadas(fio, [(2100, 160)], restoDepois: 30));
		GD.Print($"[diagvoz]   ...  uma parada de 160 ms com a rajada partida em duas (1 pacote, e o resto 30 ms depois): paradas {partida.Fila.Paradas}, "
			   + $"alvo {partida.Fila.Alvo}, quadros de silencio {partida.Silencios} (sem parada nenhuma: {semParada.Silencios})");
		Conferir(partida.Fila.Paradas == 1 && partida.Fila.Alvo >= 9, "(rajada) a parada foi medida e o alvo subiu", $"paradas {partida.Fila.Paradas}, alvo {partida.Fila.Alvo}");
		Conferir(partida.Silencios - semParada.Silencios <= 1,
			"(rajada) e a retomada pos NO MAXIMO um quadro de silencio na frente da fala (o alvo novo NAO e enchido de silencio)",
			$"{partida.Silencios - semParada.Silencios} a mais que a fala sem parada");
		Conferir(partida.Tocados.Count(q => q.Tipo == FilaDeJitter.Tipo.Normal) == 300 && partida.Fila.Soltos == 0,
			"(rajada) a fala inteira tocou, e nada sobrou pra deriva soltar", $"soltos {partida.Fila.Soltos}");
	}

	/// <summary>
	/// A FRONTEIRA ENTRE DUAS FALAS, NA REDE DE QUEM ESTA LONGE. Duas frases de 40 quadros com 60 ms sem pacote
	/// entre elas (o portao fechou e abriu: a segunda leva o salto do emissor).
	///
	///   (1) A rota para e segura o FIM da primeira frase e o COMECO da segunda: os 10 ultimos quadros de uma e
	///       os 3 primeiros da outra chegam juntos. A fila nao pode recomecar na fala nova -- recomecar limpa as
	///       vagas, e o fim da primeira frase ia pro lixo sem ter tocado. Ela traduz o numero e continua.
	///   (2) O ultimo quadro da primeira frase chega DEPOIS do primeiro da segunda (a rota trocou a ordem), e na
	///       segunda dois quadros chegam trocados. O atrasado e da fala ANTERIOR: cai na vaga dele e toca, em vez
	///       de ser lido como "o falante relogou" (que derrubava a fala nova inteira).
	/// </summary>
	private void AFronteiraDeFalaNaRajada()
	{
		List<Pacote> fio = CodificarOFio(80);
		List<Pacote> Chegadas(Func<int, double, double> quando, Func<int, int> ordem)
		{
			var conta = new VozLocal.ContaDeQuadros();
			var chegadas = new List<Pacote>();
			for (int k = 0; k < 80; k++)
			{
				if (k == 40) conta.Calou();   // o portao fechou: a segunda frase e fala nova
				double t = 100 + 20 * k + (k >= 40 ? 40 : 0);
				chegadas.Add(new Pacote { Seq = conta.Proximo(), Dados = fio[k].Dados, ChegaMs = quando(k, t), Ordem = ordem(k) });
			}
			chegadas.Sort((a, b) => a.ChegaMs != b.ChegaMs ? a.ChegaMs.CompareTo(b.ChegaMs) : a.Ordem.CompareTo(b.Ordem));
			return chegadas;
		}
		string Estado(Rodada r, int posicaoErrada, int tomErrado) =>
			$"{r.Tocados.Count(q => q.Tipo == FilaDeJitter.Tipo.Normal)} normais de 80, {posicaoErrada} fora da posicao, {tomErrado} com o tom errado, "
		  + $"paradas {r.Fila.Paradas}, falas novas {r.Fila.FalasNovas}, fluxos {r.Fila.Reinicios}, atrasados {r.Fila.Atrasados}, duplicados {r.Fila.Duplicados}";

		// (1) o que chegaria entre 700 e 1000 ms chega tudo aos 1000, em ordem
		Rodada rajada = RodarOFio(Chegadas((k, t) => t >= 700 && t < 1000 ? 1000 : t, k => 2 * k));
		(int posRajada, int tomRajada) = ForaDaOrdem(rajada.Tocados);
		GD.Print($"[diagvoz]   ...  a parada de 300 ms que segura o fim de uma frase e o comeco da outra: {Estado(rajada, posRajada, tomRajada)}");
		Conferir(rajada.Tocados.Count(q => q.Tipo == FilaDeJitter.Tipo.Normal) == 80 && posRajada == 0 && tomRajada == 0,
			"(fronteira) a rajada que traz o fim de uma frase e o comeco da outra toca as DUAS inteiras, em ordem (nada do fim da primeira e jogado fora)",
			Estado(rajada, posRajada, tomRajada));
		Conferir(rajada.Fila.Paradas == 1 && rajada.Fila.FalasNovas == 1 && rajada.Fila.Reinicios == 1,
			"(fronteira) e a fila viu o que houve: UMA parada de rede, UMA fala nova, e nenhum recomeco", Estado(rajada, posRajada, tomRajada));

		// (2) o quadro 39 (o ultimo da primeira frase) chega junto com o 40, DEPOIS dele; e o 42 chega depois do 43
		Rodada trocada = RodarOFio(Chegadas((k, t) => k == 39 ? 940 : k == 42 ? 1000 : t, k => k == 39 ? 81 : k == 42 ? 87 : 2 * k));
		(int posTrocada, int tomTrocada) = ForaDaOrdem(trocada.Tocados);
		GD.Print($"[diagvoz]   ...  o ultimo quadro de uma frase chegando DEPOIS do primeiro da outra (e dois trocados na segunda): {Estado(trocada, posTrocada, tomTrocada)}");
		Conferir(trocada.Tocados.Count(q => q.Tipo == FilaDeJitter.Tipo.Normal) == 80 && posTrocada == 0 && tomTrocada == 0
				 && trocada.Fila.Atrasados == 0 && trocada.Fila.Reinicios == 1,
			"(fronteira) o pacote atrasado da fala anterior cai na vaga DELE e toca na ordem; a fala nova nao e derrubada",
			Estado(trocada, posTrocada, tomTrocada));

		// (3) entre as duas frases houve uma fala CURTA (2 quadros: um toque) que se perdeu inteira -- o passo traz
		// DOIS saltos. A parada segura o fim da primeira frase e o comeco da terceira, como em (1).
		var conta3 = new VozLocal.ContaDeQuadros();
		var comToque = new List<Pacote>();
		for (int k = 0; k < 80; k++)
		{
			if (k == 40) { conta3.Calou(); conta3.Proximo(); conta3.Proximo(); conta3.Calou(); }   // o toque perdido, e a fala seguinte
			double t = 100 + 20 * k + (k >= 40 ? 120 : 0);
			comToque.Add(new Pacote { Seq = conta3.Proximo(), Dados = fio[k].Dados, ChegaMs = t >= 700 && t < 1100 ? 1100 : t, Ordem = k });
		}
		comToque.Sort((a, b) => a.ChegaMs != b.ChegaMs ? a.ChegaMs.CompareTo(b.ChegaMs) : a.Ordem.CompareTo(b.Ordem));
		Rodada toque = RodarOFio(comToque);
		(int posToque, int tomToque) = ForaDaOrdem(toque.Tocados);
		GD.Print($"[diagvoz]   ...  o mesmo, com uma fala de 2 quadros perdida inteira entre as duas frases (dois saltos no passo): {Estado(toque, posToque, tomToque)}");
		Conferir(toque.Tocados.Count(q => q.Tipo == FilaDeJitter.Tipo.Normal) == 80 && posToque == 0 && tomToque == 0 && toque.Fila.Reinicios == 1,
			"(fronteira) uma fala curta inteira perdida no meio (dois saltos no passo) nao faz a fila recomecar: as duas frases tocam inteiras",
			Estado(toque, posToque, tomToque));
	}

	/// <summary>
	/// 22 MINUTOS DE MICROFONE ABERTO: uma fala curta, e depois UMA fala de 66.000 quadros seguidos -- mais que a
	/// volta da conta de 16 bits. O corte entre a fala anterior e a de agora fica pra tras, e a certa altura os
	/// numeros de agora, dando a volta, passam por baixo dele. O deslocamento da fala anterior ja tem que ter saido
	/// de cena: a fila nao pode recomecar, nem tratar pacote de agora como atrasado.
	/// O gerador e dado como dois quadros abaixo do alvo, pra cada visita tocar exatamente o quadro que chegou.
	/// </summary>
	private void AContaDaAVoltaSemRecomecar()
	{
		byte[] dados = CodificarOFio(1)[0].Dados;
		var f = new FilaDeJitter(OpusCodecFactory.CreateDecoder(VozLocal.TaxaDeSaida, 1), (_, _, _, _, _) => { });
		var conta = new VozLocal.ContaDeQuadros();
		int quase = (FilaDeJitter.AlvoInicial - 1) * VozLocal.AmostrasPorQuadroDeSaida;
		long t = 100;
		void Quadro() { f.Receber(conta.Proximo(), dados, 0, false, t); f.Puxar(quase, 16384, t); t += 20; }
		for (int k = 0; k < 10; k++) Quadro();
		conta.Calou();
		const int Longa = 66000;
		for (int k = 0; k < Longa; k++) Quadro();
		GD.Print($"[diagvoz]   ...  uma fala de 10 quadros e outra de {Longa} seguidos (a conta de 16 bits da a volta): falas novas {f.FalasNovas}, "
			   + $"fluxos {f.Reinicios}, atrasados {f.Atrasados}, tocados {f.Entregues}");
		Conferir(f.FalasNovas == 1 && f.Reinicios == 1 && f.Atrasados == 0 && f.Entregues == 10 + Longa,
			"(volta) numa fala mais longa que a volta da conta de 16 bits, a fila nao recomeca nem joga fora pacote de agora",
			$"falas novas {f.FalasNovas}, fluxos {f.Reinicios}, atrasados {f.Atrasados}, tocados {f.Entregues} de {10 + Longa}");
	}

	/// <summary>
	/// O CONTRA-EXEMPLO DO BURACO PULADO: com a fala ATIVA, tres pacotes que a rota atrasou 70 ms e um quarto
	/// que passou na frente deles. Vaga vazia com pacote adiante, ali, e REORDENACAO: a primeira vaga e remendada
	/// (nao deu pra esperar), e as outras duas chegam a tempo e tocam. Pular o "buraco" jogaria as duas fora.
	/// </summary>
	private void OsReordenadosNaoSaoBuraco()
	{
		List<Pacote> fio = CodificarOFio(100);
		var conta = new VozLocal.ContaDeQuadros();
		var chegadas = new List<Pacote>();
		for (int k = 0; k < 100; k++)
			chegadas.Add(new Pacote { Seq = conta.Proximo(), Dados = fio[k].Dados, ChegaMs = k is 50 or 51 or 52 ? 100 + 20 * 50 + 70 : 100 + 20 * k, Ordem = k });
		chegadas.Sort((a, b) => a.ChegaMs != b.ChegaMs ? a.ChegaMs.CompareTo(b.ChegaMs) : a.Ordem.CompareTo(b.Ordem));
		Rodada r = RodarOFio(chegadas);
		int normais = r.Tocados.Count(q => q.Tipo == FilaDeJitter.Tipo.Normal);
		GD.Print($"[diagvoz]   ...  tres pacotes atrasados 70 ms com a fala ativa (o quarto passou na frente): {normais} normais de 100, "
			   + $"puladas {r.Fila.Pulados}, atrasados {r.Fila.Atrasados}, paradas {r.Fila.Paradas}");
		Conferir(r.Fila.Pulados == 0 && normais == 99 && r.Fila.Atrasados == 1,
			"(reordenados) com a fala ativa NADA e pulado: so a primeira vaga e remendada, e os outros dois pacotes chegam a tempo e tocam",
			$"puladas {r.Fila.Pulados}, {normais} normais, atrasados {r.Fila.Atrasados}");
	}

	/// <summary>
	/// O CONTRA-EXEMPLO DA PARADA, DO LADO DE QUEM OUVE: 220 ms sem pacote e depois 10 de uma vez. Se a fila foi
	/// VISITADA durante o vao (o `_Process` de quem ouve rodou), foi a rede que segurou: parada medida. Se nao foi
	/// (a tela de quem ouve travou), os pacotes estavam la o tempo todo: nao e parada de rede, e o alvo nao se mexe.
	/// O gerador e dado como cheio, pra a fila so receber e ser visitada -- o que se mede e a decisao, nao o som.
	/// </summary>
	private void ATravadaDeQuemOuveNaoEhParada()
	{
		List<Pacote> fio = CodificarOFio(20);
		(int Paradas, int Alvo) Rodar(bool visitadaNoVao)
		{
			var f = new FilaDeJitter(OpusCodecFactory.CreateDecoder(VozLocal.TaxaDeSaida, 1), (_, _, _, _, _) => { });
			int cheio = FilaDeJitter.AlvoMaximo * VozLocal.AmostrasPorQuadroDeSaida;
			var conta = new VozLocal.ContaDeQuadros();
			long t = 100;
			for (int k = 0; k < 10; k++, t += 20) { f.Receber(conta.Proximo(), fio[k].Dados, 0, false, t); f.Puxar(cheio, 0, t); }
			for (int i = 0; i < 10; i++, t += 20) if (visitadaNoVao) f.Puxar(cheio, 0, t);
			for (int k = 10; k < 20; k++) f.Receber(conta.Proximo(), fio[k].Dados, 0, false, t);
			f.Puxar(cheio, 0, t);
			return (f.Paradas, f.Alvo);
		}
		(int paradasDaRede, int alvoDaRede) = Rodar(visitadaNoVao: true);
		(int paradasDaTela, int alvoDaTela) = Rodar(visitadaNoVao: false);
		GD.Print($"[diagvoz]   ...  220 ms sem pacote e 10 de uma vez: com a fila visitada no vao (a rede segurou) -> paradas {paradasDaRede}, alvo {alvoDaRede} | "
			   + $"sem visita (a tela de quem ouve travou) -> paradas {paradasDaTela}, alvo {alvoDaTela}");
		Conferir(paradasDaRede == 1 && alvoDaRede == FilaDeJitter.AlvoMaximo,
			"(travada) o vao que a fila VIU passar (ela foi visitada o tempo todo) e parada de rede: medida", $"paradas {paradasDaRede}, alvo {alvoDaRede}");
		Conferir(paradasDaTela == 0 && alvoDaTela == FilaDeJitter.AlvoInicial,
			"(travada) o MESMO vao sem visita nenhuma (o jogo de quem ouve travou) NAO e parada de rede: o alvo fica onde estava",
			$"paradas {paradasDaTela}, alvo {alvoDaTela}");

		// E O JOGO DE QUEM FALA: travou 300 ms, 15 quadros fecharam de uma vez, o anel derrubou 10 e mandou 5. Quem
		// ouve (visitando a fila o tempo todo) ve 320 ms sem pacote e 5 de uma vez. O emissor deixa as 10 vagas E
		// marca fala nova; so com as vagas, o que sobra do vao (120 ms) ainda seria medido como parada.
		(int Paradas, int Alvo, int FalasNovas) DoEmissor(bool marcaFalaNova)
		{
			var f = new FilaDeJitter(OpusCodecFactory.CreateDecoder(VozLocal.TaxaDeSaida, 1), (_, _, _, _, _) => { });
			int cheio = FilaDeJitter.AlvoMaximo * VozLocal.AmostrasPorQuadroDeSaida;
			var conta = new VozLocal.ContaDeQuadros();
			long t = 100;
			for (int k = 0; k < 10; k++, t += 20) { f.Receber(conta.Proximo(), fio[k].Dados, 0, false, t); f.Puxar(cheio, 0, t); }
			for (int i = 0; i < 15; i++, t += 20) f.Puxar(cheio, 0, t);
			conta.Pulou(10);
			if (marcaFalaNova) conta.Calou();
			for (int k = 10; k < 15; k++) f.Receber(conta.Proximo(), fio[k].Dados, 0, false, t);
			f.Puxar(cheio, 0, t);
			return (f.Paradas, f.Alvo, f.FalasNovas);
		}
		(int paradasDoEmissor, int alvoDoEmissor, int falasDoEmissor) = DoEmissor(marcaFalaNova: true);
		(int paradasSoComVagas, int alvoSoComVagas, _) = DoEmissor(marcaFalaNova: false);
		GD.Print($"[diagvoz]   ...  o jogo de quem FALA travou 300 ms (10 quadros derrubados, 5 mandados de uma vez): com as vagas e a fala nova -> "
			   + $"paradas {paradasDoEmissor}, alvo {alvoDoEmissor} | so com as vagas -> paradas {paradasSoComVagas}, alvo {alvoSoComVagas}");
		Conferir(paradasDoEmissor == 0 && alvoDoEmissor == FilaDeJitter.AlvoInicial && falasDoEmissor == 1,
			"(travada) o engasgo do jogo de quem FALA (vagas + fala nova, como o `Microfone` manda) NAO e parada de rede pra quem ouve",
			$"paradas {paradasDoEmissor}, alvo {alvoDoEmissor}, falas novas {falasDoEmissor}");
		Injetar("so com as vagas (sem marcar fala nova) o mesmo engasgo de quem fala ainda e medido como parada de rede",
			paradasSoComVagas == 1 && alvoSoComVagas > FilaDeJitter.AlvoInicial, $"paradas {paradasSoComVagas}, alvo {alvoSoComVagas}");
	}

	/// <summary>
	/// A PERDA EM RAJADA: 8 quadros seguidos somem (160 ms), e mais adiante 2 seguidos. O buraco de 8 nao e
	/// tocado vaga a vaga -- 7 vagas sao puladas e a ultima sai pela copia FEC do pacote seguinte. O de 2 e o
	/// CONTRA-EXEMPLO: continua sendo remendado um a um (um PLC e um FEC), que e o que o Opus faz bem.
	/// </summary>
	private void OBuracoGrandeEhPulado()
	{
		List<Pacote> fio = CodificarOFio(120);
		(Rodada R, double EsperaAntes, double EsperaDepois) Rodar(bool semPular)
		{
			FilaDeJitter.SemPularBuracoDeTeste = semPular;
			try
			{
				var conta = new VozLocal.ContaDeQuadros();
				var chegadas = new List<Pacote>();
				var seqDe = new Dictionary<ushort, int>();
				for (int k = 0; k < 120; k++)
				{
					ushort seq = conta.Proximo();
					seqDe[seq] = k;
					if (k is >= 40 and <= 47 or 80 or 81) continue;   // perdidos
					chegadas.Add(new Pacote { Seq = seq, Dados = fio[k].Dados, ChegaMs = 100 + 20 * k, Ordem = k });
				}
				Rodada r = RodarOFio(chegadas);
				double Espera(int de, int ate) => r.Tocados
					.Where(q => q.Tipo == FilaDeJitter.Tipo.Normal && seqDe[q.Seq] >= de && seqDe[q.Seq] <= ate)
					.Select(q => q.LatenciaMs).DefaultIfEmpty(0).Average();
				return (r, Espera(10, 35), Espera(50, 75));
			}
			finally { FilaDeJitter.SemPularBuracoDeTeste = false; }
		}
		string Estado(Rodada r, double antes, double depois) =>
			$"puladas {r.Fila.Pulados}, PLC {r.Tocados.Count(q => q.Tipo == FilaDeJitter.Tipo.Plc)}, FEC {r.Tocados.Count(q => q.Tipo == FilaDeJitter.Tipo.Fec)}, "
		  + $"soltos {r.Fila.Soltos}, espera no ouvinte {antes:0} ms antes do buraco e {depois:0} ms depois";

		(Rodada hoje, double antesHoje, double depoisHoje) = Rodar(semPular: false);
		(Rodada velha, double antesVelha, double depoisVelha) = Rodar(semPular: true);
		GD.Print($"[diagvoz]   ...  8 perdidos seguidos e, adiante, 2 seguidos: HOJE -> {Estado(hoje, antesHoje, depoisHoje)}");
		GD.Print($"[diagvoz]   ...                                           ANTES -> {Estado(velha, antesVelha, depoisVelha)}");

		int plc = hoje.Tocados.Count(q => q.Tipo == FilaDeJitter.Tipo.Plc), fec = hoje.Tocados.Count(q => q.Tipo == FilaDeJitter.Tipo.Fec);
		Conferir(hoje.Fila.Pulados == 7 && fec == 2 && plc == 1,
			"(buraco) dos 8 perdidos seguidos, 7 vagas sao PULADAS e so a ultima e remendada (FEC); os 2 seguidos continuam um PLC e um FEC",
			$"puladas {hoje.Fila.Pulados}, PLC {plc}, FEC {fec}");
		Conferir(depoisHoje <= antesHoje + 40,
			"(buraco) e a fala depois do buraco NAO ficou atrasada", $"{antesHoje:0} ms antes, {depoisHoje:0} ms depois");
		Conferir(hoje.Tocados.Count(q => q.Tipo == FilaDeJitter.Tipo.Normal) == 110 && hoje.Fila.Soltos == 0,
			"(buraco) tudo o que chegou tocou, e nada foi solto", $"soltos {hoje.Fila.Soltos}");
		Injetar("sem pular (a fila de antes) as 8 vagas viram remendo tocado no relogio e a fala volta mais de 100 ms atrasada",
			velha.Fila.Pulados == 0 && velha.Tocados.Count(q => q.Tipo == FilaDeJitter.Tipo.Plc) >= 8 && depoisVelha >= depoisHoje + 100,
			Estado(velha, antesVelha, depoisVelha));
	}

	/// <summary>
	/// O SALTO, PELO `Mandar` DE PRODUCAO: 10 quadros de fala, 40 de ar de quarto (o portao manda o hangover e
	/// fecha), 5 de fala. No fio, a sequencia anda de 1 em 1 dentro de cada fala e salta
	/// <see cref="VozLocal.SaltoDeFalaNova"/> na segunda -- e o servidor repassa o salto como veio.
	/// </summary>
	private void OEmissorMarcaAFalaNova()
	{
		var rng = new Random(9);
		var seqs = new List<ushort>();
		void Anotar(ushort s) => seqs.Add(s);
		Microfone.EspiaoDaSequencia += Anotar;
		Microfone.PorOndeDeTeste = RadioDoScouter.Destino.Perto;

		var fila = new Queue<short[]>();
		int cota = 0;
		Microfone.FonteDeTeste = q =>
		{
			if (fila.Count == 0 || cota <= 0) return false;
			cota--;
			Array.Copy(fila.Dequeue(), q, q.Length);
			return true;
		};
		var mic = new Microfone { Name = "MicrofoneDaFalaNova" };
		AddChild(mic);
		int naFala = 0, derrubados = 0;
		try
		{
			for (int i = 0; i < 10; i++) fila.Enqueue(QuadroAlto());
			for (int i = 0; i < 40; i++) fila.Enqueue(QuadroBaixo(0.004f, rng));
			for (int i = 0; i < 5; i++) fila.Enqueue(QuadroAlto());
			while (fila.Count > 0) { cota = 1; mic.DrenarDeTeste(); }

			// O ENGASGO DO JOGO DE QUEM FALA, no meio da fala: 25 quadros fecham numa visita so, o anel fica com
			// os 5 mais novos e derruba os 20 mais velhos.
			naFala = seqs.Count;
			for (int i = 0; i < 25; i++) fila.Enqueue(QuadroAlto());
			cota = 25;
			mic.DrenarDeTeste();
			derrubados = mic.QuadrosDescartadosPorEngasgo;
		}
		finally
		{
			Microfone.EspiaoDaSequencia -= Anotar;
			Microfone.PorOndeDeTeste = default;
			Microfone.FonteDeTeste = null;
			mic.QueueFree();
		}

		int primeira = 10 + Microfone.PortaoDeVoz.QuadrosDeHangover;
		// o ultimo quadro antes do engasgo + os que sairam depois dele; o resto da medida olha so a fala de antes
		List<ushort> doEngasgo = seqs.Skip(Math.Max(0, naFala - 1)).ToList();
		seqs = seqs.Take(naFala).ToList();
		var passosDoEngasgo = doEngasgo.Zip(doEngasgo.Skip(1), (x, y) => (int)(ushort)(y - x)).ToList();
		var passos = seqs.Zip(seqs.Skip(1), (x, y) => (int)(ushort)(y - x)).ToList();
		GD.Print($"[diagvoz]   ...  10 de fala + 40 de ar + 5 de fala, pelo `Mandar`: {seqs.Count} quadros no fio, "
			   + $"sequencias {(seqs.Count > 0 ? seqs[0] : -1)}..{(seqs.Count > 0 ? seqs[^1] : -1)}, passos diferentes de 1: "
			   + $"[{string.Join(", ", passos.Select((p, i) => (p, i)).Where(x => x.p != 1).Select(x => $"+{x.p} no quadro {x.i + 1}"))}]");
		Conferir(seqs.Count == primeira + 5, $"(emissor) sairam {primeira} quadros da primeira fala (com o hangover) e 5 da segunda", $"{seqs.Count}");
		Conferir(seqs.Count > 0 && seqs[0] == VozLocal.SaltoDeFalaNova,
			"(emissor) o primeiro quadro da primeira fala ja sai com o salto", $"{(seqs.Count > 0 ? seqs[0] : -1)}");
		Conferir(passos.Count == primeira + 4 && passos[primeira - 1] == 1 + VozLocal.SaltoDeFalaNova
				 && passos.Where((_, i) => i != primeira - 1).All(p => p == 1),
			$"(emissor) dentro da fala a sequencia anda de 1 em 1; a fala nova (o portao fechou e abriu) salta {VozLocal.SaltoDeFalaNova}",
			$"passo na fala nova: {(passos.Count >= primeira ? passos[primeira - 1] : -1)}");
		Conferir(derrubados == 20 && passosDoEngasgo.Count == Microfone.QuadrosProntos.Teto
				 && passosDoEngasgo[0] == 1 + 20 + VozLocal.SaltoDeFalaNova && passosDoEngasgo.Skip(1).All(p => p == 1),
			"(emissor) o engasgo do jogo de quem fala (25 quadros numa visita, 20 derrubados) deixa as 20 VAGAS na sequencia e marca fala nova: "
		  + "quem ouve ve perda, e nao a rede segurando a fala",
			$"derrubados {derrubados}, passos [{string.Join(", ", passosDoEngasgo)}]");

		// O OBJETO PURO, E O CAMINHO ATE QUEM OUVE: o quadro vazio do Opus deixa a vaga dele, e o relay do
		// servidor repassa o salto como veio (ele e menor que o maior salto honesto).
		var conta = new VozLocal.ContaDeQuadros();
		var relay = new VozLocal.NumeradorDoRelay();
		ushort a = conta.Proximo(), b = conta.Proximo();
		conta.Pulou();
		ushort c = conta.Proximo();
		conta.Calou();
		conta.Pulou();   // calado, o quadro vazio nao e vaga de ninguem
		ushort d = conta.Proximo();
		ushort ra = relay.Carimbar(a), rb = relay.Carimbar(b), rc = relay.Carimbar(c), rd = relay.Carimbar(d);
		Conferir((ushort)(b - a) == 1 && (ushort)(c - b) == 2 && (ushort)(d - c) == 1 + VozLocal.SaltoDeFalaNova,
			"(emissor) a conta pura: +1 na fala, +2 por cima do quadro vazio (a vaga fica), salto na fala nova",
			$"{a}, {b}, {c}, {d}");
		Conferir((ushort)(rb - ra) == 1 && (ushort)(rc - rb) == 2 && (ushort)(rd - rc) == 1 + VozLocal.SaltoDeFalaNova,
			"(emissor) o relay do servidor repassa os mesmos passos (o salto e menor que o maior salto honesto)",
			$"{ra}, {rb}, {rc}, {rd}");
		Conferir(VozLocal.SaltoDeFalaNova >= FilaDeJitter.Capacidade && VozLocal.SaltoDeFalaNova < VozLocal.NumeradorDoRelay.MaiorSaltoHonesto,
			"(emissor) o salto cobre a janela de quem ouve (fala nova cai sempre em fluxo novo) e cabe no relay",
			$"{FilaDeJitter.Capacidade} <= {VozLocal.SaltoDeFalaNova} < {VozLocal.NumeradorDoRelay.MaiorSaltoHonesto}");
	}

	// =====================================================================
	// 11. A COPIA DO QUADRO ANTERIOR NO PACOTE (pedido 235e)
	// =====================================================================
	/// <summary>
	/// O dono, perguntado se queria a redundancia de voz no pacote: *"Sim, fazer"*.
	///
	/// O LiteNetLib funde num datagrama so o que sai no mesmo instante: dois quadros de voz da mesma visita (e, na
	/// descida, os dois que o servidor repassa no mesmo tique) viajam JUNTOS, e um datagrama perdido leva os dois. A
	/// copia FEC que o Opus poe no quadro seguinte cobre um; o outro virava PLC, o som extrapolado. Agora cada pacote
	/// leva tambem o quadro anterior INTEIRO: perdidos k-1 e k-2, o pacote k devolve o k-1 inteiro e, pela FEC que
	/// vem dentro dele, o k-2.
	/// </summary>
	private void ACopiaDoQuadroAnterior()
	{
		GD.Print("[diagvoz] --- 11. a copia do quadro anterior no pacote: dois perdidos seguidos voltam sem PLC (pedido 235e) ---");
		ACopiaCobreDoisPerdidos();
		ACopiaNaRetomadaENaFalaNova();
		OEmissorMandaACopia();
	}

	/// <summary>
	/// UMA FALA SEGUIDA COM PERDAS, pelo emissor de producao (<see cref="VozLocal.ContaDeQuadros"/>). Com `comCopia`,
	/// cada pacote que vem colado no anterior traz o quadro anterior -- o que o `Microfone.Mandar` faz.
	/// </summary>
	private static List<Pacote> ComPerdas(List<Pacote> fio, Func<int, bool> perdido, bool comCopia, Func<int, double>? quando = null)
	{
		var conta = new VozLocal.ContaDeQuadros();
		var chegadas = new List<Pacote>();
		for (int k = 0; k < fio.Count; k++)
		{
			ushort seq = conta.Proximo();
			if (perdido(k)) continue;
			chegadas.Add(new Pacote
			{
				Seq = seq, Dados = fio[k].Dados, Anterior = comCopia && conta.ColadoNoAnterior ? fio[k - 1].Dados : null,
				ChegaMs = quando?.Invoke(k) ?? 100 + 20 * k, Ordem = k,
			});
		}
		chegadas.Sort((a, b) => a.ChegaMs != b.ChegaMs ? a.ChegaMs.CompareTo(b.ChegaMs) : a.Ordem.CompareTo(b.Ordem));
		return chegadas;
	}

	private static string EstadoDaCopia(Rodada r) =>
		$"{r.Tocados.Count(q => q.Tipo == FilaDeJitter.Tipo.Normal)} normais, {r.Tocados.Count(q => q.Tipo == FilaDeJitter.Tipo.Fec)} FEC, "
	  + $"{r.Tocados.Count(q => q.Tipo == FilaDeJitter.Tipo.Plc)} PLC, recuperados {r.Fila.Recuperados}, pulados {r.Fila.Pulados}, "
	  + $"duplicados {r.Fila.Duplicados}, atrasados {r.Fila.Atrasados}, esticados {r.Fila.Esticados}, alvo {r.Fila.Alvo}, pendentes {r.Fila.Pendentes}";

	/// <summary>
	/// 120 quadros com tres perdas: DOIS seguidos (o datagrama que levava dois quadros), TRES seguidos e um avulso. Com
	/// a copia no pacote, o mais novo de cada perda volta inteiro, o anterior a ele pela FEC que vem dentro da copia, e
	/// so o primeiro do trio vira PLC. Sem a copia (o fio de antes) sao 3 PLC. O contra-exemplo e a fala SEM perda,
	/// chegando aos pares: ali a copia nao pode fazer nada -- nem contar como duplicata ou atrasado.
	/// </summary>
	private void ACopiaCobreDoisPerdidos()
	{
		List<Pacote> fio = CodificarOFio(120);
		static bool Perdido(int k) => k is 40 or 41 or 60 or 61 or 62 or 80;
		static int De(Rodada r, FilaDeJitter.Tipo tipo) => r.Tocados.Count(q => q.Tipo == tipo);

		Rodada com = RodarOFio(ComPerdas(fio, Perdido, comCopia: true));
		Rodada sem = RodarOFio(ComPerdas(fio, Perdido, comCopia: false));
		(int posicaoErrada, int tomErrado) = ForaDaOrdem(com.Tocados);
		GD.Print($"[diagvoz]   ...  perdidos 2 seguidos, 3 seguidos e 1 avulso, COM a copia no pacote: {EstadoDaCopia(com)}");
		GD.Print($"[diagvoz]   ...                                       SEM a copia (o fio de antes): {EstadoDaCopia(sem)}");
		Conferir(com.Fila.Recuperados == 3 && De(com, FilaDeJitter.Tipo.Plc) == 1 && De(com, FilaDeJitter.Tipo.Fec) == 2
				 && De(com, FilaDeJitter.Tipo.Normal) == 117,
			"(copia) dois perdidos seguidos voltam SEM PLC -- o mais novo inteiro (a copia) e o outro pela FEC que vem dentro dela; do trio so um vira PLC",
			EstadoDaCopia(com));
		Conferir(posicaoErrada == 0 && tomErrado == 0,
			"(copia) e o quadro recuperado toca na vaga DELE, com o som dele (ouvido)", $"{posicaoErrada} fora da posicao, {tomErrado} com o tom errado");
		Injetar("sem a copia no pacote (o fio de antes) as mesmas perdas custam 3 PLC: um da dupla e dois do trio",
			De(sem, FilaDeJitter.Tipo.Plc) == 3 && De(sem, FilaDeJitter.Tipo.Fec) == 3 && sem.Fila.Recuperados == 0, EstadoDaCopia(sem));

		// O CONTRA-EXEMPLO: nada perdido, dois pacotes por visita (como o servidor repassa). O pacote par acha o anterior ja
		// tocado; o impar acha o anterior ainda na fila. Nos dois casos a copia nao e nada.
		Rodada limpaCom = RodarOFio(ComPerdas(fio, _ => false, comCopia: true, k => 100 + 40 * (k / 2)));
		Rodada limpaSem = RodarOFio(ComPerdas(fio, _ => false, comCopia: false, k => 100 + 40 * (k / 2)));
		GD.Print($"[diagvoz]   ...  sem perda nenhuma, aos pares, COM a copia: {EstadoDaCopia(limpaCom)}");
		Conferir(limpaCom.Fila.Recuperados == 0 && limpaCom.Fila.Duplicados == 0 && limpaCom.Fila.Atrasados == 0 && limpaCom.Fila.Pendentes == 0
				 && De(limpaCom, FilaDeJitter.Tipo.Normal) == 120 && limpaCom.Fila.Alvo == limpaSem.Fila.Alvo
				 && limpaCom.Fila.Esticados == limpaSem.Fila.Esticados && limpaCom.Gerador.Zeros == limpaSem.Gerador.Zeros,
			"(copia, contra-exemplo) sem perda nenhuma a copia nao faz NADA: nao e duplicata nem atrasado, nao ocupa vaga, e a fila anda igual a de sem copia",
			$"com: {EstadoDaCopia(limpaCom)} | sem: {EstadoDaCopia(limpaSem)}");

		// O OUTRO CONTRA-EXEMPLO: nada perdido, mas o pacote 50 chega 30 ms DEPOIS do 51 (a rota trocou a ordem). A copia que
		// o 51 trazia ja serviu a vaga do 50; o pacote dele, quando chega, nao e duplicata, nem atrasado, nem recuperado.
		Rodada trocada = RodarOFio(ComPerdas(fio, _ => false, comCopia: true, k => 100 + 20 * k + (k == 50 ? 30 : 0)));
		Rodada trocadaSem = RodarOFio(ComPerdas(fio, _ => false, comCopia: false, k => 100 + 20 * k + (k == 50 ? 30 : 0)));
		GD.Print($"[diagvoz]   ...  o pacote 50 chegando 30 ms depois do 51, COM a copia: {EstadoDaCopia(trocada)}");
		GD.Print($"[diagvoz]   ...                                           SEM a copia: {EstadoDaCopia(trocadaSem)}");
		Conferir(trocada.Fila.Atrasados == 0 && trocada.Fila.Duplicados == 0 && trocada.Fila.Recuperados == 0 && trocada.Fila.Pendentes == 0
				 && De(trocada, FilaDeJitter.Tipo.Normal) == 120 && trocada.Fila.Alvo <= trocadaSem.Fila.Alvo,
			"(copia, contra-exemplo) o pacote que chega DEPOIS de a copia dele ja ter servido a vaga nao e atrasado nem duplicata, e nao sobe o alvo",
			$"com: {EstadoDaCopia(trocada)} | sem: {EstadoDaCopia(trocadaSem)}");
	}

	/// <summary>
	/// (1) A VOLTA DE UM BURACO GRANDE: 8 perdidos seguidos, e o pacote que volta traz a copia do ultimo. Ele entra
	/// inteiro, a FEC dele remenda o penultimo, e o RESTO do buraco continua sendo pulado (o pulo acaba na copia).
	/// (2) A FALA NOVA: o PRIMEIRO quadro dela se perdeu (o comeco da palavra). O segundo e quem anuncia a fala nova pra
	/// fila, e traz a copia do primeiro: ela entra na vaga dele. (O emissor nunca poe copia no primeiro quadro de uma
	/// fala -- a medida do emissor cobra isso --, entao pacote de fala nova com copia e sempre o segundo.)
	/// </summary>
	private void ACopiaNaRetomadaENaFalaNova()
	{
		List<Pacote> fio = CodificarOFio(120);
		Rodada r = RodarOFio(ComPerdas(fio, k => k is >= 40 and <= 47, comCopia: true));
		GD.Print($"[diagvoz]   ...  8 perdidos seguidos e a fala volta com a copia do ultimo: {EstadoDaCopia(r)}");
		Conferir(r.Fila.Recuperados == 1 && r.Fila.Pulados == 6 && r.Tocados.Count(q => q.Tipo == FilaDeJitter.Tipo.Plc) == 0
				 && r.Tocados.Count(q => q.Tipo == FilaDeJitter.Tipo.Fec) == 1 && r.Tocados.Count(q => q.Tipo == FilaDeJitter.Tipo.Normal) == 113,
			"(copia) na volta de um buraco grande a copia poe o ultimo perdido INTEIRO, a FEC dela remenda o penultimo, e o resto continua sendo pulado",
			EstadoDaCopia(r));

		var conta = new VozLocal.ContaDeQuadros();
		var chegadas = new List<Pacote>();
		for (int k = 0; k < 80; k++)
		{
			if (k == 40) conta.Calou();   // a segunda frase e fala nova
			ushort seq = conta.Proximo();
			if (k == 40) continue;        // o PRIMEIRO quadro da fala nova se perdeu
			chegadas.Add(new Pacote
			{
				Seq = seq, Dados = fio[k].Dados, Anterior = conta.ColadoNoAnterior ? fio[k - 1].Dados : null,
				ChegaMs = 100 + 20 * k + (k >= 40 ? 40 : 0), Ordem = k,
			});
		}
		Rodada nova = RodarOFio(chegadas);
		(int posicaoDaNova, int tomDaNova) = ForaDaOrdem(nova.Tocados);
		GD.Print($"[diagvoz]   ...  o primeiro quadro de uma fala nova perdido, e o segundo trazendo a copia dele: {EstadoDaCopia(nova)}, falas novas {nova.Fila.FalasNovas}");
		Conferir(nova.Fila.Recuperados == 1 && nova.Fila.FalasNovas == 1 && nova.Tocados.Count(q => q.Tipo == FilaDeJitter.Tipo.Normal) == 80
				 && posicaoDaNova == 0 && tomDaNova == 0,
			"(copia) o primeiro quadro de uma fala nova se perdeu: o segundo traz a copia dele, e ela entra na vaga dele (as duas frases tocam inteiras)",
			$"{EstadoDaCopia(nova)}, {posicaoDaNova} fora da posicao, {tomDaNova} com o tom errado");
	}

	/// <summary>
	/// O EMISSOR, PELO `Mandar` DE PRODUCAO: 10 quadros de fala, 40 de ar (o portao fecha), 5 de fala, e um engasgo
	/// (25 quadros numa visita: 20 derrubados, 5 mandados). Todo pacote que vem colado no anterior leva o quadro
	/// anterior INTEIRO, byte a byte; o primeiro de cada fala (a primeira, a nova, a de depois do engasgo) nao leva nada.
	/// </summary>
	private void OEmissorMandaACopia()
	{
		var rng = new Random(13);
		var pacotes = new List<(ushort Seq, byte[] Quadro, byte[] Copia)>();
		void Anotar(ushort seq, byte[] quadro, int tam, byte[] copia, int tamDaCopia) =>
			pacotes.Add((seq, quadro.AsSpan(0, tam).ToArray(), copia.AsSpan(0, tamDaCopia).ToArray()));
		Microfone.EspiaoDoPacote += Anotar;
		Microfone.PorOndeDeTeste = RadioDoScouter.Destino.Perto;

		var fila = new Queue<short[]>();
		int cota = 0;
		Microfone.FonteDeTeste = q =>
		{
			if (fila.Count == 0 || cota <= 0) return false;
			cota--;
			Array.Copy(fila.Dequeue(), q, q.Length);
			return true;
		};
		var mic = new Microfone { Name = "MicrofoneDaCopia" };
		AddChild(mic);
		try
		{
			for (int i = 0; i < 10; i++) fila.Enqueue(QuadroAlto());
			for (int i = 0; i < 40; i++) fila.Enqueue(QuadroBaixo(0.004f, rng));
			for (int i = 0; i < 5; i++) fila.Enqueue(QuadroAlto());
			while (fila.Count > 0) { cota = 1; mic.DrenarDeTeste(); }
			for (int i = 0; i < 25; i++) fila.Enqueue(QuadroAlto());
			cota = 25;
			mic.DrenarDeTeste();
		}
		finally
		{
			Microfone.EspiaoDoPacote -= Anotar;
			Microfone.PorOndeDeTeste = default;
			Microfone.FonteDeTeste = null;
			mic.QueueFree();
		}

		int esperados = 10 + Microfone.PortaoDeVoz.QuadrosDeHangover + 5 + Microfone.QuadrosProntos.Teto;
		int semCopia = pacotes.Count(p => p.Copia.Length == 0);
		int coladosCertos = 0, coladosErrados = 0, soltosComCopia = 0;
		for (int i = 1; i < pacotes.Count; i++)
		{
			bool colado = (ushort)(pacotes[i].Seq - pacotes[i - 1].Seq) == 1;
			if (!colado) { if (pacotes[i].Copia.Length > 0) soltosComCopia++; continue; }
			if (pacotes[i].Copia.AsSpan().SequenceEqual(pacotes[i - 1].Quadro)) coladosCertos++; else coladosErrados++;
		}
		GD.Print($"[diagvoz]   ...  pelo `Mandar`: {pacotes.Count} pacotes, {semCopia} sem copia, {coladosCertos} colados no anterior com a copia certa, "
			   + $"{coladosErrados} colados com a copia errada ou sem ela, {soltosComCopia} soltos com copia");
		Conferir(pacotes.Count == esperados && semCopia == 3 && pacotes.Count > 0 && pacotes[0].Copia.Length == 0 && soltosComCopia == 0,
			"(copia) o primeiro pacote de cada fala (a primeira, a nova, a de depois do engasgo) sai SEM copia",
			$"{pacotes.Count} pacotes (esperados {esperados}), {semCopia} sem copia, {soltosComCopia} soltos com copia");
		Conferir(coladosCertos == esperados - 3 && coladosErrados == 0,
			"(copia) todo pacote colado no anterior leva o quadro anterior INTEIRO, byte a byte",
			$"{coladosCertos} certos, {coladosErrados} errados");

		// A CONTA PURA: colado e so quem vem logo depois do anterior -- nem o primeiro, nem depois de vaga pulada, nem na fala nova.
		var conta = new VozLocal.ContaDeQuadros();
		conta.Proximo(); bool primeiro = conta.ColadoNoAnterior;
		conta.Proximo(); bool segundo = conta.ColadoNoAnterior;
		conta.Pulou(); conta.Proximo(); bool depoisDoPulo = conta.ColadoNoAnterior;
		conta.Proximo(); bool depoisDele = conta.ColadoNoAnterior;
		conta.Calou(); conta.Proximo(); bool naFalaNova = conta.ColadoNoAnterior;
		Conferir(!primeiro && segundo && !depoisDoPulo && depoisDele && !naFalaNova,
			"(copia) a conta pura: colado no anterior e so o quadro que vem LOGO depois dele (nao o primeiro, nao depois de vaga pulada, nao a fala nova)",
			$"primeiro={primeiro} segundo={segundo} depois do pulo={depoisDoPulo} o seguinte={depoisDele} fala nova={naFalaNova}");
	}
}
