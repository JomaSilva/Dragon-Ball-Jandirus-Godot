using Concentus;
using Jandirus.Core.Social;

namespace Jandirus.Client;

/// <summary>
/// ============================ A FILA DE JITTER: O QUE FICA ENTRE O PACOTE E O ALTO-FALANTE ============================
/// A voz chegava e ia DIRETO pro gerador de audio: `Play()` com a fila vazia e 20 ms empurrados por
/// pacote. A ocupacao alvo era UM quadro -- qualquer atraso maior que 20 ms entre dois pacotes virava
/// zeros no alto-falante (o motor nao avisa, so toca silencio). Como o emissor manda no `_Process`
/// dele (a 60 fps o padrao e 0,1,1,0,1,1 -- ate 17 ms de jitter imposto pelo proprio laco do jogo) e
/// a rede poe o resto, o resultado era exatamente o relato do dono: *"picotando, nao fica fluido"*.
///
/// Esta classe e o amortecedor que faltava. Ela nao sabe o que e Godot: recebe pacotes numerados e,
/// quando o dono dela pergunta *"quantas amostras o gerador ja tem?"*, decide o que entregar. Quem le
/// o gerador de verdade e o `VozOuvida`; quem le um gerador SIMULADO e a bancada (`--diagvoz`) -- e o
/// codigo que decide e o MESMO nos dois, que e o unico jeito de a bancada provar alguma coisa.
///
/// ============================ O RELOGIO E O DO GERADOR, E NAO O DO PACOTE ============================
/// A reproducao e guiada pela OCUPACAO da fila do gerador: a cada `_Process` o dono chama
/// <see cref="Puxar"/> com quantas amostras ainda estao esperando pra tocar, e esta classe completa ate
/// o alvo, EM ORDEM, tirando do buffer de reordenacao. O pacote que chega so entra no buffer; ele
/// nunca toca no gerador. E isso que separa "chegou" de "e a hora de tocar" -- e e essa separacao que
/// absorve o jitter.
/// ====================================================================================================
///
/// ============================ A PRE-CARGA E SILENCIO, E NAO ESPERA ============================
/// Pra converter jitter em atraso constante e preciso tocar cada quadro D ms depois de ele chegar.
/// O jeito mais simples e exato: no comeco de cada fala, empurrar D ms de SILENCIO na frente do
/// primeiro quadro. O ouvinte ouviria silencio de qualquer forma (a fala ainda nao chegou), e quando
/// o primeiro quadro toca ja ha D ms de folga atras dele. Esperar acumular N pacotes daria um atraso
/// que depende do jitter da chegada (que e o que se quer eliminar) e exigiria uma maquina de estados
/// pro caso de os N nunca chegarem.
/// =============================================================================================
///
/// ============================ O ALVO E ADAPTATIVO, E A REGRA E ASSIMETRICA ============================
/// Comeca em <see cref="AlvoInicial"/> (60 ms). Sobe DEPRESSA (+2 quadros por evento) sempre que a fila
/// mostra que nao bastou: secou (<see cref="Underruns"/>), precisou esticar num engasgo que depois
/// acabou (<see cref="Esticados"/>) ou um pacote chegou depois de a vaga dele ja ter sido remendada
/// (<see cref="Atrasados"/>). Desce DEVAGAR (-1 quadro a cada <see cref="MsEstavelAteEncolher"/> de
/// fala sem evento) ate <see cref="AlvoMinimo"/>. Subir rapido e barato (uns ms de atraso); descer
/// rapido custa um picote a cada tentativa -- e o picote e o que a pessoa lembra.
/// ======================================================================================================
///
/// ============================ O QUE ACONTECE COM CADA TIPO DE PACOTE ============================
///   | chegou                                | o que se faz                                              |
///   |---------------------------------------|-----------------------------------------------------------|
///   | em ordem                              | entra na vaga dele; toca quando chegar a vez               |
///   | fora de ordem (ainda dentro da vez)   | entra na vaga dele; toca na ORDEM CERTA                    |
///   | atrasado (a vaga ja foi remendada)    | descartado, e o alvo sobe                                  |
///   | duplicado                             | descartado                                                 |
///   | salto grande (falante relogou)        | fluxo novo: buffer limpo, pre-carga de novo                |
///   | faltando, e o seguinte chegou         | FEC do seguinte (o Opus carrega uma copia grosseira)      |
///   | faltando, e so um mais adiante chegou | PLC (`Decode` sem dados: o decodificador extrapola)       |
///   | faltando, e NADA chegou (engasgo)     | estica com PLC SEM avancar a sequencia, ate 3 quadros     |
///
/// O "estica sem avancar" e a diferenca entre engasgo e perda: no engasgo os pacotes ainda vao chegar,
/// entao a vaga deles NAO e remendada -- o tempo e esticado na frente e eles tocam depois, inteiros.
/// Remendar a vaga faria os pacotes chegarem "atrasados" e serem jogados fora: 60 ms de fala perdidos
/// pra cobrir 60 ms de rede lenta.
/// ============================================================================================
///
/// ============================ DERIVA: SOLTA UM QUADRO, NUNCA TRUNCA ============================
/// Duas placas de som nunca marcam os mesmos 48 kHz; a que manda pode ser um pouco mais rapida, e ai o
/// buffer cresce um quadro a cada tantos segundos. E depois de um engasgo o excesso chega de uma vez.
/// Quando o total guardado passa do alvo em 2 quadros por mais de <see cref="MsDeExcessoAteSoltar"/>,
/// UM quadro pendente e solto (<see cref="Soltos"/>). Um quadro inteiro, e nao um pedaco: cortar no
/// meio de um quadro e um estalo; pular 20 ms de fala uma vez a cada dois segundos nao se ouve. E o
/// excesso some sozinho no fim de cada fala, porque a proxima comeca com pre-carga nova.
/// ==============================================================================================
/// </summary>
public sealed class FilaDeJitter
{
	/// <summary>O que foi entregue ao gerador -- a bancada conta cada tipo.</summary>
	public enum Tipo : byte
	{
		/// <summary>Pre-carga: zeros na frente do primeiro quadro de uma fala.</summary>
		Silencio,
		/// <summary>Um pacote de verdade, decodificado.</summary>
		Normal,
		/// <summary>A vaga estava vazia e o pacote SEGUINTE trazia a copia FEC dela.</summary>
		Fec,
		/// <summary>A vaga estava vazia e so havia pacote mais adiante: o decodificador extrapolou.</summary>
		Plc,
		/// <summary>Engasgo: nada chegou e a fila ia secar. PLC sem avancar a sequencia.</summary>
		Esticado,
	}

	/// <summary>Quem recebe cada quadro pronto: (PCM de um quadro de SAIDA, 960 amostras a 48 kHz, o tipo, a sequencia, distancia, parede).</summary>
	public delegate void Entrega(short[] pcm, Tipo tipo, ushort seq, byte distancia, bool parede);

	// O QUE O DECODIFICADOR DEVOLVE E DE SAIDA (960 a 48 kHz), nao o do microfone -- ver `VozLocal.TaxaDeSaida`.
	private const int Amostras = VozLocal.AmostrasPorQuadroDeSaida;

	/// <summary>
	/// O ALVO DE PARTIDA: 3 quadros = 60 ms de folga na fila do gerador.
	///
	/// E o menor valor que cobre o jitter que o proprio jogo impoe (ate 17 ms do laco do emissor, ate
	/// 17 ms do laco do receptor) com um quadro de sobra pra rede. Menos que isso a fila seca no
	/// primeiro pacote que chegar um pouco tarde; mais que isso e atraso pago mesmo em rede boa.
	/// </summary>
	public const int AlvoInicial = 3;

	public const int AlvoMinimo = 3;

	/// <summary>
	/// 10 quadros = 200 ms. Acima disso a conversa vira walkie-talkie: as pessoas comecam a falar uma
	/// por cima da outra porque a resposta demora a chegar. Rede que precisa de mais do que isso picota
	/// de qualquer jeito, e picotar um pouco e melhor do que falar com meio segundo de atraso.
	/// </summary>
	public const int AlvoMaximo = 10;

	/// <summary>
	/// QUANTAS VAGAS O BUFFER DE REORDENACAO TEM: 32 quadros = 640 ms.
	///
	/// Potencia de dois QUE DIVIDE 65536, porque a vaga e `seq % Capacidade` e a sequencia e `ushort`:
	/// na virada 65535 -> 0 as vagas continuam consecutivas. Com 30 nao continuariam.
	/// </summary>
	public const int Capacidade = 32;

	/// <summary>
	/// A RESERVA: abaixo de 2 quadros (40 ms) a fila esta prestes a secar e o remendo (FEC/PLC) entra
	/// no lugar do pacote que nao chegou. Acima disso a vaga vazia ESPERA -- e essa espera e o que
	/// deixa um pacote fora de ordem tocar na ordem certa.
	///
	/// Dois quadros e nao um: entre duas visitas do `_Process` passam 17 ms (e 33 num engasgo de um
	/// quadro de tela). Com a reserva em um quadro, a fila secaria entre a visita que decidiu esperar e
	/// a seguinte.
	/// </summary>
	public const int QuadrosDeReserva = 2;

	/// <summary>
	/// DEPOIS DE QUANTO SEM PACOTE O FLUXO E DADO COMO PARADO, em ms.
	///
	/// 100 ms = 5 quadros. O emissor manda ~250 ms de quadros ainda depois de a voz parar (o hangover do
	/// `Microfone`), entao dentro de uma fala nunca ha 100 ms sem pacote; e a proxima fala comeca com
	/// pre-carga nova. Um engasgo de REDE maior que isso vai parecer um fim de fala -- e a retomada e
	/// tratada como continuacao (mesma sequencia), entao o que se perde e so a pre-carga de silencio.
	/// </summary>
	public const long MsDeInatividade = 100;

	/// <summary>
	/// QUANTOS QUADROS DE PLC SEGUIDOS UM ENGASGO PODE ESTICAR: 3 = 60 ms.
	///
	/// O PLC do Opus extrapola o ultimo quadro e vai apagando; depois de tres ja e quase silencio, e
	/// continuar seria gastar CPU pra tocar nada. E no FIM de uma fala o engasgo e legitimo (a pessoa
	/// parou): tres quadros extrapolados do hangover (que ja e quase silencio) nao se ouvem.
	/// </summary>
	public const int MaxEsticadosSeguidos = 3;

	/// <summary>
	/// QUANTAS VAGAS VAZIAS SEGUIDAS AINDA SAO REMENDADAS UMA A UMA: 2 = um PLC e a copia FEC do seguinte.
	/// E o que o remendo do Opus faz bem; do terceiro quadro extrapolado em diante ja e chiado. Um buraco
	/// maior que isso e pulado -- ver <see cref="PularOBuraco"/>.
	/// </summary>
	public const int MaxRemendosSeguidos = 2;

	public const long MsDeExcessoAteSoltar = 2000;

	/// <summary>Quanto tempo de fala SEM evento faz o alvo descer um quadro.</summary>
	public const long MsEstavelAteEncolher = 8000;

	/// <summary>
	/// Um engasgo produz varios sintomas em sequencia (esticou, secou, pacote atrasado). Dentro desta
	/// janela eles contam como UM evento -- senao um engasgo so levaria o alvo do minimo ao maximo.
	/// </summary>
	public const long MsDeFolgaEntreEventos = 500;

	/// <summary>
	/// ============================ A PARADA DE REDE (pedido 235, 2026-11-15) ============================
	/// *"uns jogadores gringos estavam reclamando de bugs no audio, brasileiro tava dboa, mas alguns gringos
	/// tiveram problemas de voz picotar ou perda de qualidade"* -- o dono.
	///
	/// Quem esta longe do servidor nao tem so mais atraso: a rota PARA por 120, 180, 250 ms e depois entrega
	/// de uma vez tudo o que segurou. Pra esta fila, um vao maior que <see cref="MsDeInatividade"/> era FIM DE
	/// FALA: o gerador secava (o buraco que se ouve), a retomada nao contava como evento, o alvo ficava nos
	/// 60 ms de partida, e a rajada que chegava virava excesso que a deriva soltava um quadro a cada 2 s. Na
	/// parada seguinte, tudo de novo. Quem esta perto (vao sempre abaixo de 100 ms) nunca passava por isso.
	///
	/// AGORA O VAO E MEDIDO. O emissor marca o comeco de cada fala com um salto na sequencia
	/// (<see cref="VozLocal.SaltoDeFalaNova"/>), entao um pacote que chega depois de um vao com a sequencia
	/// SEGUIDA e a MESMA fala, que a rede segurou. O atraso dele (o vao, menos o que a perda explica: cada vaga
	/// pulada vale 20 ms) vira o alvo: quadros bastantes pra cobrir uma parada IGUAL, mais um de folga, ate o
	/// teto. E o alvo nao desce abaixo disso por <see cref="MsDeMemoriaDaParada"/>: rota que parou uma vez
	/// para de novo.
	///
	/// ACIMA DESTE TETO (400 ms) nao se mede: fila nenhuma cobre (o alvo maximo e 200 ms), e uma parada desse
	/// tamanho costuma ser avulsa (a rota trocou, o wi-fi caiu). Fica a retomada simples de antes.
	/// =====================================================================================================
	/// </summary>
	public const long MsDeParadaDeRede = 400;

	/// <summary>
	/// POR QUANTO TEMPO O TAMANHO DE UMA PARADA SEGURA O ALVO: 60 s depois dela. Sem isto o alvo desceria um
	/// quadro a cada <see cref="MsEstavelAteEncolher"/>, e em 8 s a folga ja nao cobriria a parada seguinte.
	/// Custa atraso (ate 200 ms) so pra quem TEM parada; rede boa nunca entra aqui.
	/// </summary>
	public const long MsDeMemoriaDaParada = 60000;

	/// <summary>Quantas paradas a memoria guarda (as mais novas). O piso do alvo e a MAIOR delas ainda dentro do prazo.</summary>
	private const int ParadasLembradas = 8;

	/// <summary>
	/// ============================ O DEFEITO INJETADO -- SO BANCADA ============================
	/// Falso em jogo. Ligado, esta classe volta a ser o que o `VozOuvida` era antes dela: o pacote e
	/// decodificado e entregue NA CHEGADA, sem pre-carga, sem reordenacao, sem remendo -- e
	/// <see cref="Puxar"/> nao faz nada. A `--diagvoz` liga isto, alimenta a MESMA sequencia de
	/// pacotes com jitter e exige que o gerador simulado seque. Sem essa linha vermelha, a linha verde
	/// da fila ligada nao provaria que a bancada enxerga um picote.
	/// ===========================================================================================
	/// </summary>
	public static bool SemFilaDeTeste;

	/// <summary>
	/// DEFEITOS INJETADOS -- SO BANCADA (pedido 235). Falsos em jogo. Ligados, a fila volta a ser a de antes
	/// num ponto so: nao mede a parada de rede (o vao maior que 100 ms e fim de fala), ou nao pula o buraco
	/// grande (cada vaga perdida e remendada na vez dela). A `--diagvoz` roda a MESMA rede com e sem.
	/// </summary>
	public static bool SemMedirParadaDeTeste, SemPularBuracoDeTeste;

	private sealed class Vaga
	{
		public bool Ocupada;
		/// <summary>(pedido 235e) A vaga foi servida pela COPIA que o pacote seguinte trazia, e o pacote dela ainda nao chegou. Ver `GuardarACopia`.</summary>
		public bool DaCopia;
		public ushort Seq;
		public byte N;
		public byte Distancia;
		public bool Parede;
		public readonly byte[] Dados = new byte[VozLocal.MaxBytesDeQuadro];
	}

	private readonly Vaga[] _vagas = new Vaga[Capacidade];
	private readonly IOpusDecoder _decodificador;
	private readonly Entrega _entregar;

	/// <summary>PCM de saida, reusado. Quem recebe consome na hora (a mesma disciplina do `GameClient.VozRecebida`).</summary>
	private readonly short[] _pcm = new short[Amostras];

	/// <summary>A pre-carga. Nunca e escrito: quem recebe nao pode filtrar em cima dele.</summary>
	private readonly short[] _silencio = new short[Amostras];

	/// <summary>A proxima sequencia a tocar.</summary>
	private ushort _proximo;

	/// <summary>Ja houve um comeco de fluxo (a primeira sequencia foi fixada).</summary>
	private bool _tocando;

	/// <summary>O proximo <see cref="Puxar"/> deve refazer a pre-carga (fluxo novo ou retomado).</summary>
	private bool _reiniciar;

	/// <summary>Quadros de silencio ainda por entregar na frente da fala.</summary>
	private int _preCarga;

	private int _pendentes;
	private int _esticadosSeguidos;
	private long _ultimoPacoteMs;
	private long _ultimoPuxarMs;
	private long _ultimoEventoMs;
	private long _excessoDesde;
	private long _msEstavel;

	/// <summary>A maior sequencia que ja chegou neste fluxo: o passo ate a seguinte diz quantas vagas a PERDA pulou.</summary>
	private ushort _maiorSeq;

	/// <summary>A memoria das paradas de rede: o alvo que cada uma pediu, e quando. Ver <see cref="MsDeMemoriaDaParada"/>.</summary>
	private readonly int[] _alvoDaParada = new int[ParadasLembradas];
	private readonly long[] _quandoDaParada = new long[ParadasLembradas];
	private int _proximaParada;

	/// <summary>A retomada que o proximo <see cref="Puxar"/> vai fazer e a de uma parada de rede (a pre-carga e menor).</summary>
	private bool _retomadaDeParada;

	/// <summary>
	/// A TRADUCAO DO NUMERO DO FIO (pedido 235). O emissor salta <see cref="VozLocal.SaltoDeFalaNova"/> no comeco de cada
	/// fala; aqui dentro a fila continua contando SEGUIDO -- o primeiro quadro da fala nova entra logo depois do ultimo
	/// da anterior. `_desloc` e quanto se tira do numero que veio no fio. `_deslocAnterior` e o que valia antes da
	/// ultima fala nova: serve pros pacotes dela que chegarem atrasados, os de numero menor que `_cruDaFalaNova`.
	/// Ver <see cref="AFalaNova"/>.
	/// </summary>
	private ushort _desloc, _deslocAnterior, _cruDaFalaNova;

	/// <summary>O primeiro pacote que chegou depois de o fluxo dormir: o buraco que acaba NELE e o que se pula. Ver <see cref="PularOBuraco"/>.</summary>
	private ushort _seqDaRetomada;
	private bool _temRetomada;

	/// <summary>Os metadados do ultimo pacote de verdade -- e o que os quadros sinteticos carregam.</summary>
	private byte _ultimaDistancia;
	private bool _ultimaParede;

	/// <summary>Quantos quadros de folga a fila do gerador deve manter. Ver o cabecalho.</summary>
	public int Alvo { get; private set; } = AlvoInicial;

	public int Pendentes => _pendentes;

	// ---- os contadores: a bancada le, o resto do jogo ignora ----
	/// <summary>A fila do gerador secou enquanto ainda havia fala (zeros no alto-falante).</summary>
	public int Underruns { get; private set; }
	/// <summary>Quadros de PLC inseridos num engasgo, sem avancar a sequencia.</summary>
	public int Esticados { get; private set; }
	/// <summary>Vagas vazias remendadas com FEC ou PLC (perda de verdade).</summary>
	public int Remendados { get; private set; }
	/// <summary>Pacotes que chegaram depois de a vaga deles ja ter tocado.</summary>
	public int Atrasados { get; private set; }
	public int Duplicados { get; private set; }
	/// <summary>Quadros pendentes soltos pra tirar deriva.</summary>
	public int Soltos { get; private set; }
	/// <summary>Vagas vazias puladas sem tocar remendo (o miolo de um buraco grande). Ver <see cref="PularOBuraco"/>.</summary>
	public int Pulados { get; private set; }
	public int Reinicios { get; private set; }
	/// <summary>Paradas de rede medidas: a mesma fala, segurada por mais de <see cref="MsDeInatividade"/>.</summary>
	public int Paradas { get; private set; }
	/// <summary>Falas novas reconhecidas pelo salto do emissor (a fila NAO recomeca: ela so traduz o numero).</summary>
	public int FalasNovas { get; private set; }
	/// <summary>(pedido 235e) Quadros perdidos que voltaram INTEIROS pela copia que o pacote seguinte trazia. Ver <see cref="GuardarACopia"/>.</summary>
	public int Recuperados { get; private set; }
	/// <summary>O numero DA FILA do ultimo pacote recebido (o do fio, traduzido). So a bancada le: e por ele que ela casa chegada com quadro tocado.</summary>
	public ushort UltimoRecebido { get; private set; }
	/// <summary>Quadros de VOZ entregues (tudo menos a pre-carga).</summary>
	public int Entregues { get; private set; }

	public FilaDeJitter(IOpusDecoder decodificador, Entrega entregar)
	{
		_decodificador = decodificador;
		_entregar = entregar;
		for (int i = 0; i < Capacidade; i++) _vagas[i] = new Vaga();
	}

	/// <summary>Ha pacote recente? Ver <see cref="MsDeInatividade"/>.</summary>
	public bool Ativa(long agoraMs) => _tocando && agoraMs - _ultimoPacoteMs <= MsDeInatividade;

	// =====================================================================
	// CHEGOU UM PACOTE
	// =====================================================================
	/// <param name="anterior">(pedido 235e) A copia do quadro ANTERIOR que o pacote trouxe de carona; vazia se nao trouxe. Ver <see cref="GuardarACopia"/>.</param>
	public void Receber(ushort seq, ReadOnlySpan<byte> dados, byte distancia, bool parede, long agoraMs, ReadOnlySpan<byte> anterior = default)
	{
		if (dados.Length == 0 || dados.Length > VozLocal.MaxBytesDeQuadro) return;
		ushort cru = seq;   // o numero como veio no fio
		UltimoRecebido = seq;

		if (SemFilaDeTeste)
		{
			// O CAMINHO ANTIGO, inteiro: decodifica e entrega na chegada. Ver o cabecalho da flag.
			int n = _decodificador.Decode(dados, _pcm, Amostras, decode_fec: false);
			if (n > 0) _entregar(_pcm, Tipo.Normal, seq, distancia, parede);
			return;
		}

		bool ativa = Ativa(agoraMs);
		long vao = agoraMs - _ultimoPacoteMs;
		_ultimoPacoteMs = agoraMs;

		// ESTICOU E DEPOIS CHEGOU: era engasgo, nao fim de fala. So agora da pra saber -- e so agora o
		// alvo sobe. Contar na hora de esticar faria o alvo subir a cada fim de frase, porque o fim
		// de frase e indistinguivel de um engasgo enquanto ele acontece.
		bool esticou = _esticadosSeguidos > 0 && ativa;
		_esticadosSeguidos = 0;

		bool falaNova = false;
		if (!_tocando) Iniciar(seq, cru);
		else
		{
			// (pedido 235) DAQUI PRA BAIXO `seq` E O NUMERO DA FILA, e nao mais o do fio. Ver `AFalaNova`.
			falaNova = AFalaNova(ref seq);
			UltimoRecebido = seq;

			// (pedido 235e) ESTE QUADRO JA ENTROU PELA COPIA que o pacote seguinte trazia, e so agora chegou o pacote
			// dele (a rota trocou a ordem dos dois). Nao e duplicata nem atrasado, e nao e sinal de rede ruim: a vaga
			// ja esta servida, ou ja tocou, com o mesmo audio. So deixa de contar como recuperado -- ele nao se perdeu.
			Vaga jaServida = _vagas[seq % Capacidade];
			if (jaServida.DaCopia && jaServida.Seq == seq)
			{
				jaServida.DaCopia = false;
				Recuperados--;
				return;
			}
			int d = (short)(ushort)(seq - _proximo);

			// ...E SO E ENGASGO SE QUEM CHEGOU E A MESMA FALA (pedido 235). O emissor marca a fala nova com um
			// salto na sequencia (`VozLocal.SaltoDeFalaNova`): a pessoa fechou a boca por 300 ms, o portao
			// fechou e abriu, e a fila esticou o FIM da frase anterior -- que e o que ela deve fazer. Contar
			// isso como engasgo subia o alvo de todo mundo a cada pausa curta, em rede perfeita.
			if (esticou && !falaNova && d >= 0 && d < Capacidade) Evento(agoraMs);
			if (!ativa)
			{
				// O FLUXO DORMIA. Dentro da janela e a mesma conversa retomada -- e a vaga que faltar
				// entre a ultima tocada e esta NAO e pulada: ela e remendada na vez dela, como
				// qualquer outra. Pular parecia barato (a cauda perdida costuma ser hangover) e engolia
				// fala: num engasgo de rede de 100 ms em que o pacote seguinte chega ANTES dos
				// segurados, pular pra ele descartava os segurados como "atrasados" -- 60 ms de voz
				// jogados fora pra economizar 60 ms de PLC quase mudo. Fora da janela, ou uma
				// sequencia MENOR (o falante relogou e o contador do servidor voltou a zero), e fluxo
				// novo.
				if (d < 0 || d >= Capacidade) Iniciar(seq, cru);
				else
				{
					// A MESMA FALA VOLTANDO e parada de rede (mede); a fala NOVA e so a pessoa que parou de falar.
					if (!falaNova) MedirAParada(seq, vao, agoraMs);
					_seqDaRetomada = seq;
					_temRetomada = true;
				}
				_reiniciar = true;
			}
			else if (d < 0)
			{
				if (d < -Capacidade) Iniciar(seq, cru);
				else { Atrasados++; Evento(agoraMs); return; }
			}
			else if (d >= Capacidade) Iniciar(seq, cru);
			// A FALA NOVA COLADA NA ANTERIOR (a pausa foi curta, o fluxo nem dormiu): a pausa gastou folga do
			// gerador, e a pre-carga repoe SO o que faltar -- silencio no lugar onde a pessoa estava calada.
			else if (falaNova) _reiniciar = true;
		}

		if ((short)(ushort)(seq - _maiorSeq) > 0) _maiorSeq = seq;

		Vaga v = _vagas[seq % Capacidade];
		if (v.Ocupada)
		{
			// A vaga so pode estar ocupada pelo MESMO numero: qualquer outro estaria fora da janela e
			// teria reiniciado o fluxo acima.
			Duplicados++;
			return;
		}
		v.Ocupada = true;
		v.DaCopia = false;
		v.Seq = seq;
		v.N = (byte)dados.Length;
		v.Distancia = distancia;
		v.Parede = parede;
		dados.CopyTo(v.Dados);
		_pendentes++;

		// (pedido 235e) O PACOTE TROUXE A COPIA DO QUADRO ANTERIOR. Vale tambem no pacote que ANUNCIOU uma fala nova: o
		// emissor nunca poe copia no primeiro quadro de uma fala, entao, se este trouxe, ele e o SEGUNDO -- o primeiro se
		// perdeu, e a copia e ele (o comeco da palavra).
		if (!anterior.IsEmpty) GuardarACopia(seq, anterior, distancia, parede);
	}

	/// <summary>
	/// ============================ A COPIA DO QUADRO ANTERIOR (pedido 235e) ============================
	/// O dono, perguntado se queria a redundancia de voz no pacote: *"Sim, fazer"*.
	///
	/// O LiteNetLib funde num datagrama so o que sai no mesmo instante: dois quadros de voz fechados na mesma visita
	/// (e, na descida, os dois que o servidor repassa no mesmo tique) viajam JUNTOS, e um datagrama perdido leva os
	/// dois. A copia FEC que o Opus poe no quadro seguinte cobre so um; o outro virava PLC, o som extrapolado.
	///
	/// Agora cada pacote traz o quadro anterior INTEIRO. Se a vaga dele ainda esta vazia e ainda nao tocou, a copia
	/// entra nela como se o pacote tivesse chegado: toca na ordem, com a qualidade de um quadro de verdade -- e, como
	/// e um quadro de verdade, traz dentro a copia FEC do quadro antes DELE. Perdidos k-1 e k-2, o pacote k devolve o
	/// k-1 inteiro e o k-2 pela FEC: dois perdidos seguidos, nenhum PLC.
	///
	/// A COPIA DE UM QUADRO QUE CHEGOU NAO E NADA: nao e duplicata, nao e pacote atrasado, nao mexe no alvo. E o
	/// caso de quase todo pacote -- por isso ela nao passa pelo <see cref="Receber"/>, que contaria as duas coisas.
	/// ==================================================================================================
	/// </summary>
	private void GuardarACopia(ushort seq, ReadOnlySpan<byte> anterior, byte distancia, bool parede)
	{
		if (anterior.Length > VozLocal.MaxBytesDeQuadro) return;
		ushort ant = (ushort)(seq - 1);
		int dDaCopia = (short)(ushort)(ant - _proximo);
		if (dDaCopia < 0 || dDaCopia >= Capacidade) return;   // a vaga ja tocou (ou ja foi remendada), ou nao cabe na janela
		Vaga vagaDaCopia = _vagas[ant % Capacidade];
		if (vagaDaCopia.Ocupada) return;                       // o pacote dele chegou: a copia so e desnecessaria

		vagaDaCopia.Ocupada = true;
		vagaDaCopia.DaCopia = true;
		vagaDaCopia.Seq = ant;
		vagaDaCopia.N = (byte)anterior.Length;
		vagaDaCopia.Distancia = distancia;
		vagaDaCopia.Parede = parede;
		anterior.CopyTo(vagaDaCopia.Dados);
		_pendentes++;
		Recuperados++;

		// O BURACO QUE ACABAVA NESTE PACOTE AGORA ACABA NA COPIA (ver `PularOBuraco`). Sem isto, a vaga recuperada no
		// fim de um buraco grande desligaria o pulo, e o buraco inteiro voltaria a ser remendado vaga a vaga.
		if (_temRetomada && _seqDaRetomada == seq) _seqDaRetomada = ant;
	}

	private void Iniciar(ushort seq, ushort cru)
	{
		Limpar();
		_proximo = seq;
		_tocando = true;
		_reiniciar = true;
		_retomadaDeParada = false;
		_temRetomada = false;
		_maiorSeq = seq;
		// O RECOMECO VALE PELO NUMERO DO FIO DESTE PACOTE: o que foi tirado dele pra dar `seq` passa a ser O
		// deslocamento, e o corte e ele mesmo. (O pacote pode ter sido traduzido com o deslocamento da fala anterior;
		// recomecar com o outro deixaria os 31 pacotes seguintes "atrasados".)
		_desloc = _deslocAnterior = (ushort)(cru - seq);
		_cruDaFalaNova = cru;
		_excessoDesde = 0;
		Reinicios++;
	}

	/// <summary>
	/// ============================ O NUMERO DO FIO VIRA O NUMERO DA FILA (pedido 235) ============================
	/// Troca `seq` (o numero que veio no fio) pelo numero que a fila usa, e diz se este pacote COMECA UMA FALA NOVA.
	///
	/// O emissor soma <see cref="VozLocal.SaltoDeFalaNova"/> no primeiro quadro de cada fala. Um passo desse
	/// tamanho em cima do maior numero ja recebido e fala nova -- e a fila NAO recomeca por causa disso: ela tira o
	/// salto e o quadro entra na vaga seguinte a do ultimo da fala anterior. Recomecar (`Iniciar`) limpava as vagas,
	/// e a rota de quem esta longe entrega JUNTOS, na mesma rajada, o fim de uma frase e o comeco da outra: o fim
	/// da frase ia pro lixo sem ter tocado.
	///
	/// O QUE CHEGA ATRASADO DA FALA ANTERIOR (depois de o primeiro pacote da nova ja ter chegado) tem numero
	/// menor que o corte `_cruDaFalaNova`, e e traduzido com o deslocamento que valia antes: cai na vaga dele, e
	/// toca se ainda der tempo.
	///
	/// O que sobra do passo depois de tirar os saltos e perda de verdade, e fica como buraco; se o buraco nao cabe
	/// na janela, quem chama recomeca o fluxo.
	/// ============================================================================================================
	/// </summary>
	private bool AFalaNova(ref ushort seq)
	{
		ushort cru = seq;
		int antes = (short)(ushort)(cru - _cruDaFalaNova);
		bool daFalaAnterior = antes < 0 && antes >= -VozLocal.NumeradorDoRelay.MaiorSaltoHonesto;

		// A FALA DE AGORA JA DUROU MAIS QUE A JANELA DOS ATRASADOS: o que era da anterior nao chega mais, e o
		// deslocamento dela sai de cena. Sem isto, 22 minutos de microfone aberto depois (a conta de 16 bits deu a
		// volta), os pacotes de AGORA cairiam do lado "anterior" do corte e seriam traduzidos com um salto a menos.
		if (!daFalaAnterior && antes > VozLocal.NumeradorDoRelay.MaiorSaltoHonesto) _deslocAnterior = _desloc;

		seq = (ushort)(cru - (daFalaAnterior ? _deslocAnterior : _desloc));

		// QUANTOS SALTOS CABEM NO PASSO. Um (o caso de sempre), ou mais de um quando uma fala curta inteira se perdeu
		// no caminho (um toque de radio de 2 quadros): cada fala somou o salto dela. O que sobra depois de tirar os
		// saltos (de 1 a 32 vagas) e a perda de verdade.
		int saltos = ((short)(ushort)(seq - _maiorSeq) - 1) / VozLocal.SaltoDeFalaNova;
		if (daFalaAnterior || saltos < 1) return false;

		ushort tira = (ushort)(saltos * VozLocal.SaltoDeFalaNova);
		_deslocAnterior = _desloc;
		_desloc = (ushort)(_desloc + tira);
		// O CORTE fica logo depois do maior numero JA RECEBIDO da fala anterior (em numero do fio): tudo o que e
		// dela, mesmo o que ainda nao chegou, esta abaixo; tudo o que e da nova, em qualquer ordem, esta acima.
		_cruDaFalaNova = (ushort)(_maiorSeq + 1 + _desloc);
		seq = (ushort)(seq - tira);
		FalasNovas++;
		return true;
	}

	/// <summary>
	/// A MESMA FALA VOLTOU DEPOIS DE UM VAO: foi a rede que parou? Ver <see cref="MsDeParadaDeRede"/>.
	///
	/// O ATRASO e o vao menos o que a PERDA explica: se entre o ultimo pacote e este faltam 5 vagas, 100 ms
	/// do vao sao fala que se perdeu, e fila maior nenhuma a traria de volta. So o que sobra e pacote
	/// SEGURADO -- e e isso que uma fila maior cobre.
	/// </summary>
	private void MedirAParada(ushort seq, long vao, long agoraMs)
	{
		if (SemMedirParadaDeTeste) return;

		// O ENGASGO DE QUEM OUVE NAO E PARADA DE REDE. Se este cliente passou o vao sem visitar a fila (a tela dele
		// travou), o pacote estava aqui o tempo todo e so foi entregue agora -- a rota nao segurou nada. O relato
		// e da rota, e e a rota que se mede; o engasgo do proprio jogo fica como sempre foi.
		if (agoraMs - _ultimoPuxarMs > MsDeInatividade) return;
		int passo = (short)(ushort)(seq - _maiorSeq);
		if (passo < 1) return;   // fora de ordem ou repetido: nao mede nada
		long atraso = vao - (passo - 1) * (long)VozLocal.MsPorQuadro;
		if (atraso <= MsDeInatividade || atraso > MsDeParadaDeRede) return;

		Paradas++;
		int precisa = Math.Min(AlvoMaximo, (int)((atraso + VozLocal.MsPorQuadro - 1) / VozLocal.MsPorQuadro) + 1);
		_alvoDaParada[_proximaParada] = precisa;
		_quandoDaParada[_proximaParada] = agoraMs;
		_proximaParada = (_proximaParada + 1) % ParadasLembradas;

		// OS SINTOMAS DESTA MESMA PARADA (secou, esticou) nao contam de novo como evento.
		_msEstavel = 0;
		_ultimoEventoMs = agoraMs;
		if (Alvo < precisa) Alvo = precisa;
		_retomadaDeParada = true;
	}

	/// <summary>O alvo que as paradas de rede ainda lembradas pedem (0 = nenhuma dentro do prazo).</summary>
	private int PisoDaParada(long agoraMs)
	{
		int piso = 0;
		for (int i = 0; i < ParadasLembradas; i++)
			if (_alvoDaParada[i] > piso && agoraMs - _quandoDaParada[i] < MsDeMemoriaDaParada) piso = _alvoDaParada[i];
		return piso;
	}

	private void Limpar()
	{
		foreach (Vaga v in _vagas) v.Ocupada = false;
		_pendentes = 0;
	}

	// =====================================================================
	// A HORA DE TOCAR
	// =====================================================================
	/// <summary>
	/// COMPLETA A FILA DO GERADOR ATE O ALVO. Chamado a cada `_Process` do dono.
	/// </summary>
	/// <param name="ocupacao">Quantas amostras o gerador ainda tem pra tocar.</param>
	/// <param name="vagasNoGerador">Quantas amostras ainda cabem nele. Nunca se empurra meio quadro.</param>
	/// <returns>Quantos quadros foram entregues nesta visita.</returns>
	public int Puxar(int ocupacao, int vagasNoGerador, long agoraMs)
	{
		if (!_tocando || SemFilaDeTeste) return 0;

		bool ativa = Ativa(agoraMs);

		// A FILA SECOU COM FALA NO AR: e o picote. Nao conta no reinicio (a fila esta vazia porque a
		// fala esta comecando) nem depois de a esticada desistir (dai o fluxo acabou de verdade).
		if (ocupacao == 0 && !_reiniciar
			&& (_pendentes > 0 || (ativa && _esticadosSeguidos < MaxEsticadosSeguidos)))
		{
			Underruns++;
			Evento(agoraMs);
		}

		if (_reiniciar)
		{
			// A PRE-CARGA E SO O QUE FALTA pra haver `Alvo` quadros na frente: o que ja esta no
			// gerador (o fim da fala anterior) e o que ja chegou em rajada contam. Depois de um
			// engasgo os pacotes vem todos juntos, e por silencio na frente deles sao 60 ms de buraco
			// a mais num buraco que ja existiu.
			_preCarga = Math.Max(0, Alvo - ocupacao / Amostras - _pendentes);

			// DEPOIS DE UMA PARADA DE REDE, NO MAXIMO UM QUADRO DE SILENCIO. A parada ja pagou o atraso: o que a
			// rede segurou chega em rajada e E a folga nova. Se a rajada ainda nao entrou inteira (ela pode
			// atravessar duas visitas), encher o alvo novo de silencio seria um buraco de 180 ms em cima do
			// buraco que acabou de acontecer -- e depois sobraria fila, que a deriva soltaria quadro a quadro.
			if (_retomadaDeParada) _preCarga = Math.Min(_preCarga, 1);
			_retomadaDeParada = false;
			_reiniciar = false;
			_esticadosSeguidos = 0;
		}

		int alvo = Alvo * Amostras;
		int reserva = QuadrosDeReserva * Amostras;
		int entregues = 0;

		while (vagasNoGerador >= Amostras)
		{
			if (_preCarga > 0)
			{
				if (ocupacao >= alvo) break;
				_entregar(_silencio, Tipo.Silencio, _proximo, _ultimaDistancia, _ultimaParede);
				_preCarga--;
			}
			else if (Presente(_proximo, out Vaga? v))
			{
				if (ocupacao >= alvo) break;
				if (!Tocar(v!)) continue;   // a vaga foi consumida, mas nada entrou no gerador
			}
			else if (_pendentes > 0)
			{
				// A VAGA ESTA VAZIA E HA PACOTE MAIS ADIANTE. Enquanto a reserva permitir, ESPERA: o
				// pacote pode estar so fora de ordem. Quando nao da mais pra esperar, remenda.
				if (ocupacao >= reserva) break;
				PularOBuraco();
				if (!Remendar()) continue;
			}
			else
			{
				// NADA CHEGOU: engasgo ou fim de fala. Estica enquanto a reserva pedir, o fluxo
				// parecer vivo e o limite de esticadas nao tiver sido atingido -- SEM avancar a
				// sequencia (ver o cabecalho: engasgo nao e perda).
				if (ocupacao >= reserva || !ativa || _esticadosSeguidos >= MaxEsticadosSeguidos) break;
				int n = _decodificador.Decode(ReadOnlySpan<byte>.Empty, _pcm, Amostras, decode_fec: false);
				if (n <= 0) break;
				_entregar(_pcm, Tipo.Esticado, _proximo, _ultimaDistancia, _ultimaParede);
				Esticados++;
				Entregues++;
				_esticadosSeguidos++;
			}

			ocupacao += Amostras;
			vagasNoGerador -= Amostras;
			entregues++;
		}

		Deriva(ocupacao, agoraMs);
		Encolher(ativa, agoraMs);
		return entregues;
	}

	/// <summary>
	/// O BURACO GRANDE NAO E TOCADO VAGA A VAGA (pedido 235). Uma perda em rajada (a rota de quem esta longe
	/// derruba 5, 8 pacotes seguidos) deixava 8 vagas vazias, e cada uma era remendada na vez dela: 160 ms de
	/// PLC -- o decodificador extrapolando o ultimo som ate virar chiado -- tocados no ritmo do relogio, pra
	/// uma fala que ja passou. A fala de verdade voltava 160 ms atrasada, a fila ficava com 8 quadros de
	/// sobra, e a deriva soltava um quadro BOM a cada 2 s pra desfazer o atraso.
	///
	/// Acima de <see cref="MaxRemendosSeguidos"/> vagas vazias seguidas, so a ULTIMA e remendada (com a copia
	/// FEC que o pacote seguinte carrega) e as outras sao puladas (<see cref="Pulados"/>): o que se perdeu se
	/// perdeu, e a fala que chegou toca na hora dela.
	///
	/// SO O BURACO QUE ACABA NA RETOMADA -- no primeiro pacote que chegou depois de o fluxo dormir mais de
	/// <see cref="MsDeInatividade"/>. Com a fala ATIVA, vaga vazia com pacote adiante pode ser so reordenacao (tres
	/// pacotes que a rota atrasou e um quarto que passou na frente): pular ali jogaria fora os tres quando
	/// chegassem. La cada vaga continua sendo remendada na vez dela, e a seguinte ganha mais uma visita pra chegar.
	/// </summary>
	private void PularOBuraco()
	{
		if (SemPularBuracoDeTeste || !_temRetomada) return;
		int ate = 1;
		while (ate < Capacidade && !Presente((ushort)(_proximo + ate), out _)) ate++;
		if (ate <= MaxRemendosSeguidos || ate >= Capacidade || (ushort)(_proximo + ate) != _seqDaRetomada) return;
		_proximo = (ushort)(_proximo + ate - 1);
		Pulados += ate - 1;
		_temRetomada = false;
	}

	private bool Presente(ushort seq, out Vaga? vaga)
	{
		Vaga v = _vagas[seq % Capacidade];
		bool ha = v.Ocupada && v.Seq == seq;
		vaga = ha ? v : null;
		return ha;
	}

	/// <summary>Decodifica a vaga da vez e a libera. Falso se o decodificador nao devolveu nada.</summary>
	private bool Tocar(Vaga v)
	{
		int n = _decodificador.Decode(v.Dados.AsSpan(0, v.N), _pcm, Amostras, decode_fec: false);
		_ultimaDistancia = v.Distancia;
		_ultimaParede = v.Parede;
		v.Ocupada = false;
		_pendentes--;
		_proximo++;
		if (_temRetomada && v.Seq == _seqDaRetomada) _temRetomada = false;   // a retomada ja tocou: nao ha mais buraco dela
		_esticadosSeguidos = 0;
		if (n <= 0) return false;
		_entregar(_pcm, Tipo.Normal, (ushort)(_proximo - 1), v.Distancia, v.Parede);
		Entregues++;
		return true;
	}

	/// <summary>
	/// A VAGA DA VEZ NAO CHEGOU E NAO DA MAIS PRA ESPERAR. Com o SEGUINTE presente, o FEC dele e uma
	/// copia grosseira desta; sem ele, o PLC extrapola. Um so de cada vez: o FEC so carrega o quadro
	/// imediatamente anterior, e a vaga seguinte vai passar por esta mesma decisao na proxima volta.
	/// </summary>
	private bool Remendar()
	{
		ushort seq = _proximo;
		Tipo tipo;
		int n;
		if (Presente((ushort)(seq + 1), out Vaga? seguinte))
		{
			n = _decodificador.Decode(seguinte!.Dados.AsSpan(0, seguinte.N), _pcm, Amostras, decode_fec: true);
			tipo = Tipo.Fec;
		}
		else
		{
			n = _decodificador.Decode(ReadOnlySpan<byte>.Empty, _pcm, Amostras, decode_fec: false);
			tipo = Tipo.Plc;
		}
		_proximo++;
		Remendados++;
		if (n <= 0) return false;
		_entregar(_pcm, tipo, seq, _ultimaDistancia, _ultimaParede);
		Entregues++;
		return true;
	}

	// =====================================================================
	// DERIVA E ADAPTACAO
	// =====================================================================
	private void Deriva(int ocupacao, long agoraMs)
	{
		int excesso = _pendentes + ocupacao / Amostras - Alvo;
		if (excesso < 2) { _excessoDesde = 0; return; }
		if (_excessoDesde == 0) { _excessoDesde = agoraMs; return; }
		if (agoraMs - _excessoDesde < MsDeExcessoAteSoltar) return;

		// SOLTA O MAIS VELHO PENDENTE. Se a vaga da vez esta vazia, pula-la e soltar tambem (e o
		// remendo que ela receberia deixa de existir).
		if (Presente(_proximo, out Vaga? v)) { v!.Ocupada = false; _pendentes--; }
		_proximo++;
		Soltos++;
		_excessoDesde = agoraMs;
	}

	private void Encolher(bool ativa, long agoraMs)
	{
		if (ativa && _ultimoPuxarMs != 0) _msEstavel += Math.Min(agoraMs - _ultimoPuxarMs, 100);
		_ultimoPuxarMs = agoraMs;
		if (_msEstavel < MsEstavelAteEncolher) return;
		_msEstavel = 0;
		Alvo = Math.Max(Math.Max(AlvoMinimo, PisoDaParada(agoraMs)), Alvo - 1);
	}

	private void Evento(long agoraMs)
	{
		_msEstavel = 0;
		if (_ultimoEventoMs != 0 && agoraMs - _ultimoEventoMs < MsDeFolgaEntreEventos) return;
		_ultimoEventoMs = agoraMs;
		Alvo = Math.Min(AlvoMaximo, Alvo + 2);
	}
}
