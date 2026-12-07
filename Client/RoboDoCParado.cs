using Godot;
using Jandirus.Core.World;
using Jandirus.Net;
using Tarefa = System.Threading.Tasks.Task;

namespace Jandirus.Client;

/// <summary>
/// O C APERTADO ANDANDO (`--diagcparado`, 2026-12-05, o pedido 288). O dono: *"ao apertar C enquanto anda o personagem ao parar ele
/// leva um leve teleporte pra tras... deveria ficar no exato local onde apertou o c"*.
///
/// A CAUSA (conferida no codigo): o passo andado so sai no envio sequenciado de 30 Hz (`LocalPlayer._Process`), e o pedido de carga
/// sai na hora pelo canal confiavel (`GameClient.SendCarregar`). A carga chegava ANTES do ultimo passo; o servidor, ja carregando,
/// recusava esse passo (`PodeMexerOCorpo` no `GameServer.AplicarInput`) e corrigia o corpo pro ultimo ponto que tinha. O conserto e a
/// DESCARGA do `LocalPlayer.LerTeclaC`: o estado de agora vai primeiro, no mesmo canal confiavel e ordenado da carga.
///
/// O ROTEIRO (o jogador de verdade, pelas teclas de producao; o servidor so e lido, menos o "sabe reunir" da familia D2):
///   A. 20 apertos de C ANDANDO, nos quatro rumos (direita, esquerda, baixo, cima, cinco voltas);
///   B. 4 apertos CORRENDO (a velocidade maxima do chao, o passo pendente maior);
///   C. o TOQUE DUPLO andando (o segundo toque pede a transformacao, que tambem trava o corpo);
///   D. as guardas: o C PARADO (D1) e o C de quem NAO SABE reunir energia (D2: o servidor recusa a carga, o corpo nao recua e volta
///      a andar quando o C solta);
///   E. o contra-exemplo: `LocalPlayer.CSemDescargaDeTeste` ligado, 4 apertos andando -- a regua A1 tem de REPROVAR (recuo >= 1 px);
///   F. (2026-12-06, a revisao) A ALTURA: o servidor grava os pedidos de subir e de descer de TODO pacote, e a descarga saia com os dois
///      falsos -- quem apertava o C subindo ou descendo voando parava por um tique. Com a tecla de subir (F1) e a de descer (F2)
///      seguradas, o estado confiavel do aperto tem de LEVAR o pedido (`GameClient.AlturaDoUltimoConfiavelDeTeste`); sem tecla nenhuma
///      (F3) nao leva; e com `LocalPlayer.DescargaSemAlturaDeTeste` ligado as reguas F1 e F2 tem de REPROVAR. No chao o servidor ignora
///      o pedido de altura, e a tecla segurada e a mesma do voo: o que se mede e o que o pacote leva.
/// As familias A, B e C cobram tambem o CANAL (a regua 4): um estado pelo canal confiavel por aperto (`GameClient.EstadosConfiaveisDeTeste`)
/// -- no localhost o estado sequenciado tambem chegaria antes da carga, e so esta conta acusa a descarga fora do canal ordenado dela.
/// Cada aperto e dado no quadro em que o envio de 30 Hz NAO vai sair (o passo do quadro do C e os de antes ficam pendentes), que e o
/// caso em que o defeito aparece.
///
///     Godot --path . --janela --resolution 1280x720 --host --rede 13221 --campoteste 8 --horateste 0.5 --semfauna --kiteste \
///           --diagcparado --raca Human --conta bancada_cparado_cn --nome Parado
///
/// Sem fotos: o recuo e de poucos pixels e quem o ve e a regua, pela posicao exata do cliente e a do servidor.
/// </summary>
public partial class RoboDoCParado : Node
{
	private int _ok, _falha, _injOk, _injFalha;
	private readonly List<string> _reprovadas = [];
	/// <summary>As correcoes que o servidor mandou desde o ultimo aperto (a posicao que cada uma impoe ao corpo).</summary>
	private readonly List<Vec2> _correcoes = [];

	/// <summary>A tolerancia de "no exato local": o servidor guarda o `Vec2` que o cliente mandou, bit a bit. Um centesimo de pixel.</summary>
	private const float Exato = 0.01f;
	/// <summary>O recuo minimo que o contra-exemplo tem de mostrar: o passo pendente de um quadro, na velocidade base, passa de 2 px.</summary>
	private const float RecuoDoDefeito = 1f;
	/// <summary>Quanto o corpo anda (ou fica parado) antes do C.</summary>
	private const double AndarAntes = 0.3;
	/// <summary>Quanto o C fica segurado: ~15 envios de 30 Hz, todos recusados pela carga (cada um com a sua correcao).</summary>
	private const double SegurarOC = 0.5;
	/// <summary>A pausa depois de soltar o C: com o aperto seguinte, passa da janela do toque duplo (`LocalPlayer.JanelaDoDuplo`, 1 s)
	/// com folga -- senao o aperto seguinte das familias A, B e E viraria um C duplo (um pedido de transformacao a mais).</summary>
	private const double DepoisDoAperto = 0.6;

	private static readonly string[] Rumos = ["move_right", "move_left", "move_down", "move_up"];

	private static void Nota(string s) => GD.Print("[dcparado] " + s);

	private void Checa(string oque, bool passou, string detalhe = "")
	{
		Nota((passou ? "  OK     " : "  FALHA  ") + oque + (detalhe.Length > 0 ? $"   [{detalhe}]" : ""));
		if (passou) _ok++;
		else { _falha++; _reprovadas.Add(oque); }
	}

	private void Injeta(string oque, bool ficouVermelha, string detalhe = "")
	{
		Nota((ficouVermelha ? "  pegou  " : "  FALHA  ") + oque + (detalhe.Length > 0 ? $"   [{detalhe}]" : ""));
		if (ficouVermelha) _injOk++;
		else { _injFalha++; _reprovadas.Add(oque); }
	}

	private static GameClient? C => GameClient.Instance;
	private static Jandirus.Server.GameServer? S => Jandirus.Server.GameServer.Instance;
	private LocalPlayer? Corpo => GetTree().Root.FindChild("LocalPlayer", true, false) as LocalPlayer;

	public override void _Ready()
	{
		// PENSA ANTES DO CORPO: a tecla apertada aqui vale no MESMO quadro do passo dele (a licao do `RoboDoTranse`).
		ProcessPriority = -100;
		ProcessMode = ProcessModeEnum.Always;
		_ = Rodar();
	}

	public override void _ExitTree() => Desligar();

	private void AoCorrigir(Vec2 pos) => _correcoes.Add(pos);

	/// <summary>Nenhum botao de defeito, nenhuma tecla e nenhum ouvido sobrevivem ao roteiro.</summary>
	private void Desligar()
	{
		LocalPlayer.CSemDescargaDeTeste = false;
		LocalPlayer.DescargaSemAlturaDeTeste = false;
		foreach (string acao in new[] { "move_up", "move_down", "move_left", "move_right", "run", "transformar", "subir", "descer" })
			Input.ActionRelease(Teclas.NomeNoMotor(acao));
		if (C is { } c) c.Corrected -= AoCorrigir;
	}

	/// <summary>Uma excecao no roteiro e um vermelho com placar, e nao uma bancada muda ate o prazo.</summary>
	private async Tarefa Rodar()
	{
		try { await Percurso(); }
		catch (Exception e)
		{
			Checa("o roteiro correu ate o fim sem lancar excecao", false, $"{e.GetType().Name}: {e.Message}");
			Nota(e.ToString());
		}
		Encerrar();
	}

	private void Encerrar()
	{
		Desligar();
		if (C is { LocalId: not 0 } c) S?.PalcoM_SabeReunir(c.LocalId, true);
		Nota("==================================================================================");
		Nota($" PLACAR: {_ok} OK, {_falha} FALHA(S)   |   DEFEITOS INJETADOS: {_injOk} pegos, {_injFalha} passaram batido");
		foreach (string r in _reprovadas) Nota("   FALHA  " + r);
		int vermelhas = _falha + _injFalha;
		Nota(vermelhas == 0 ? $"===== TUDO OK ({_ok + _injOk} reguas) =====" : $"===== {vermelhas} FALHA(S) =====");
		GetTree().Quit(vermelhas == 0 ? 0 : 1);
	}

	// =====================================================================
	// O ROTEIRO
	// =====================================================================
	private async Tarefa Percurso()
	{
		Nota("==================================================================================");
		Nota(" O C APERTADO ANDANDO -- o corpo para onde o C foi apertado, sem recuo (o pedido 288)");
		Nota("==================================================================================");
		bool pronto = await Ate(() => C is { Connected: true, LocalId: not 0 } c && c.Sheet.SpeedStat > 0 && Corpo != null && S != null, 40);
		Checa("(montagem) o mundo chegou: conexao, ficha, o corpo e o servidor deste processo (--host)", pronto);
		if (!pronto || C is not { } cli || S is not { } srv || Corpo is not { } corpo) return;
		bool dePe = await Ate(() => !cli.Sheet.KO && !cli.Sheet.Morto, 25);
		Checa("(montagem) o corpo entrou de pe", dePe);
		if (!dePe) return;
		int id = cli.LocalId;
		cli.Corrected += AoCorrigir;

		// O MUNDO QUE NASCE: a fila do povoamento (~16 s) termina, e o povo sai da zona -- ninguem esbarra no corpo nem o acerta.
		bool povoou = await Ate(() => srv.PorNascerNoPovoamentoDeTeste == 0, 40);
		Nota($"habitantes tirados da zona: {srv.PalcoC_SemPovo(id)} (a fila do povoamento {(povoou ? "acabou" : "NAO acabou em 40 s")})");
		srv.PalcoM_SabeReunir(id, true);   // o Ki Unlocked (o `--kiteste` tambem da; aqui fica explicito)
		bool livre = await Ate(() => corpo.PorQueNaoAnda.Length == 0, 10);
		Checa("(montagem) o corpo esta livre pra andar", livre, $"motivo '{corpo.PorQueNaoAnda}'");
		if (!livre) return;
		Nota($"o passo da ficha: SpeedStat {corpo.SpeedStat:0.###} = {MoveRules.SpeedPx(corpo.SpeedStat):0.#} px/s andando");

		await Andando(srv, id);
		await Correndo(srv, id);
		await ToqueDuplo(srv, id, corpo);
		await Guardas(srv, id, corpo);
		await ContraExemplo(srv, id);
		await AAlturaNaDescarga(srv, id);
	}

	// ---------------------------------------------------------------- A
	private async Tarefa Andando(Jandirus.Server.GameServer srv, int id)
	{
		Nota("--- A: 20 apertos de C andando, nos quatro rumos ---");
		var lista = new List<Aperto>();
		for (int i = 0; i < 20; i++) lista.Add(await Apertar(srv, id, Rumos[i % 4], correndo: false, duplo: false, $"A{i + 1:00}"));
		Julgar("A", "andando, 20 apertos nos quatro rumos", lista, correndo: false, devemCarregar: true);
	}

	// ---------------------------------------------------------------- B
	private async Tarefa Correndo(Jandirus.Server.GameServer srv, int id)
	{
		Nota("--- B: 4 apertos de C correndo (a velocidade maxima do chao) ---");
		var lista = new List<Aperto>();
		for (int i = 0; i < 4; i++) lista.Add(await Apertar(srv, id, Rumos[i % 4], correndo: true, duplo: false, $"B{i + 1:00}"));
		Julgar("B", "correndo, 4 apertos", lista, correndo: true, devemCarregar: true);
	}

	// ---------------------------------------------------------------- C
	private async Tarefa ToqueDuplo(Jandirus.Server.GameServer srv, int id, LocalPlayer corpo)
	{
		Nota("--- C: o toque duplo andando (o segundo toque pede a transformacao) ---");
		var lista = new List<Aperto> { await Apertar(srv, id, "move_right", correndo: false, duplo: true, "C01") };
		Julgar("C", "toque duplo andando", lista, correndo: false, devemCarregar: true);
		// Se a forma subiu (uma cena), o corpo so volta a andar quando ela acaba -- a familia seguinte espera por isso.
		bool solto = await Ate(() => srv.PalcoM_Estado(id) is { Cena: <= 0 } && corpo.PorQueNaoAnda.Length == 0, 60);
		Nota($"depois do toque duplo: forma '{srv.PalcoM_Estado(id)?.Forma}', corpo livre {solto} (motivo '{corpo.PorQueNaoAnda}')");
	}

	// ---------------------------------------------------------------- D
	private async Tarefa Guardas(Jandirus.Server.GameServer srv, int id, LocalPlayer corpo)
	{
		Nota("--- D: as guardas (o C parado; o C de quem nao sabe reunir energia) ---");
		Aperto parado = await Apertar(srv, id, null, correndo: false, duplo: false, "D1");
		Checa("D1. **PARADO, O C NAO MEXE O CORPO**: nem no cliente, nem no servidor, nem por correcao -- e o servidor carrega",
			parado.Carregou && parado.Recuo <= Exato && parado.RecuoNoServidor <= Exato && parado.MaiorCorrecao <= Exato,
			$"{parado} (teto {Exato} px)");

		srv.PalcoM_SabeReunir(id, false);
		Aperto semPoder;
		try { semPoder = await Apertar(srv, id, "move_right", correndo: false, duplo: false, "D2"); }
		finally { srv.PalcoM_SabeReunir(id, true); }
		Checa("D2. **SEM SABER REUNIR, O C NAO RECUA O CORPO**: o servidor recusa a carga e o corpo fica onde o C foi apertado",
			!semPoder.Carregou && semPoder.Andou > 0 && semPoder.Recuo <= Exato && semPoder.RecuoNoServidor <= Exato
			&& semPoder.MaiorCorrecao <= Exato, $"{semPoder} (teto {Exato} px)");

		// ...e soltando o C ele volta a andar (o C nao deixou o corpo preso)
		Vec2 de = corpo.PosicaoExataDeTeste;
		Input.ActionPress(Teclas.NomeNoMotor("move_left"));
		try { await Segundos(0.4); }
		finally { Input.ActionRelease(Teclas.NomeNoMotor("move_left")); }
		await Segundos(0.2);
		float andou = (corpo.PosicaoExataDeTeste - de).Length;
		float esperado = (float)(0.4 * MoveRules.SpeedPx(corpo.SpeedStat));
		Checa("D3. depois do C recusado o corpo volta a andar (ao menos metade do passo de 0,4 s)", andou >= 0.5f * esperado,
			$"andou {andou:0.0} px de ~{esperado:0.0}; motivo '{corpo.PorQueNaoAnda}'");
	}

	// ---------------------------------------------------------------- E
	private async Tarefa ContraExemplo(Jandirus.Server.GameServer srv, int id)
	{
		Nota("--- E: o contra-exemplo -- o C sem a descarga (o jogo de antes) ---");
		var lista = new List<Aperto>();
		LocalPlayer.CSemDescargaDeTeste = true;
		try
		{
			for (int i = 0; i < 4; i++) lista.Add(await Apertar(srv, id, Rumos[i % 4], correndo: false, duplo: false, $"E{i + 1:00}"));
		}
		finally { LocalPlayer.CSemDescargaDeTeste = false; }
		float maior = lista.Max(a => a.Recuo);
		Injeta("(defeito injetado: o C sem a descarga do passo andado) a mesma regua A1 REPROVA -- o corpo recua >= 1 px em ao menos um aperto",
			maior >= RecuoDoDefeito, $"maior recuo {maior:0.00} px (piso {RecuoDoDefeito} px); "
			+ string.Join(" | ", lista.Select(a => $"{a.Rotulo} {a.Recuo:0.00}")));
	}

	// ---------------------------------------------------------------- F
	private async Tarefa AAlturaNaDescarga(Jandirus.Server.GameServer srv, int id)
	{
		Nota("--- F: a descarga do C repete os pedidos de altura (as teclas de subir e de descer seguradas) ---");
		(bool valeu, bool subir, bool descer) = await ApertarComAltura(srv, id, "subir", "F1");
		Checa("F1. **SEGURANDO A SUBIDA, A DESCARGA DO C LEVA O PEDIDO DE SUBIR** (e nao o de descer)", valeu && subir && !descer,
			$"um estado confiavel no aperto {valeu}; levou subir {subir}, descer {descer}");
		(valeu, subir, descer) = await ApertarComAltura(srv, id, "descer", "F2");
		Checa("F2. **SEGURANDO A DESCIDA, A DESCARGA DO C LEVA O PEDIDO DE DESCER** (e nao o de subir)", valeu && descer && !subir,
			$"um estado confiavel no aperto {valeu}; levou subir {subir}, descer {descer}");
		(valeu, subir, descer) = await ApertarComAltura(srv, id, null, "F3");
		Checa("F3. (controle) sem tecla de altura a descarga do C vai sem os dois pedidos", valeu && !subir && !descer,
			$"um estado confiavel no aperto {valeu}; levou subir {subir}, descer {descer}");

		LocalPlayer.DescargaSemAlturaDeTeste = true;
		try
		{
			(bool v1, bool s1, bool d1) = await ApertarComAltura(srv, id, "subir", "F4a");
			(bool v2, bool s2, bool d2) = await ApertarComAltura(srv, id, "descer", "F4b");
			Injeta("(defeito injetado: a descarga do C sem os pedidos de altura) as mesmas reguas F1 e F2 REPROVAM -- o pacote vai sem o subir e sem o descer",
				v1 && v2 && !s1 && !d2, $"segurando a subida: valeu {v1}, subir {s1}, descer {d1} | segurando a descida: valeu {v2}, subir {s2}, descer {d2}");
		}
		finally { LocalPlayer.DescargaSemAlturaDeTeste = false; }
	}

	/// <summary>
	/// Um aperto de C andando pra direita com uma tecla de altura segurada desde antes do passo (nenhuma = so andando): devolve se o aperto
	/// mandou UM estado confiavel (sem isso o "ultimo" seria de outro aperto) e os dois pedidos de altura que ele levou.
	/// </summary>
	private async System.Threading.Tasks.Task<(bool Valeu, bool Subir, bool Descer)> ApertarComAltura(Jandirus.Server.GameServer srv, int id,
		string? altura, string rotulo)
	{
		if (altura != null) Input.ActionPress(Teclas.NomeNoMotor(altura));
		try
		{
			Aperto a = await Apertar(srv, id, "move_right", correndo: false, duplo: false, rotulo);
			(bool subir, bool descer) = C?.AlturaDoUltimoConfiavelDeTeste ?? (false, false);
			return (a.Confiaveis == 1 && a.Andou > 0.3f, subir, descer);
		}
		finally
		{
			if (altura != null) Input.ActionRelease(Teclas.NomeNoMotor(altura));
		}
	}

	// =====================================================================
	// O JULGAMENTO DE UMA FAMILIA
	// =====================================================================
	/// <summary>As cinco reguas de uma familia de apertos: o aperto valeu (0), o corpo do cliente nao recuou (1), o servidor guardou o
	/// lugar do C (2), nenhuma correcao mexeu o corpo (3), a descarga foi pelo canal da carga (4). O rotulo e `{familia}{n}.`, unico.</summary>
	private void Julgar(string familia, string oque, List<Aperto> lista, bool correndo, bool devemCarregar)
	{
		bool valeu = lista.All(a => a.Andou > 0.3f && a.Carregou == devemCarregar && (!correndo || a.Correu));
		Checa($"{familia}0. {oque}: todo aperto saiu do corpo em movimento{(correndo ? " correndo" : "")} e o servidor carregou",
			valeu, $"menor passo no quadro do C {lista.Min(a => a.Andou):0.00} px; carregou {lista.Count(a => a.Carregou)}/{lista.Count}"
			+ (correndo ? $"; correndo {lista.Count(a => a.Correu)}/{lista.Count}" : ""));
		float recuo = lista.Max(a => a.Recuo);
		Checa($"{familia}1. **{oque.ToUpperInvariant()}: O CORPO FICA ONDE O C FOI APERTADO** (o maior recuo na tela)", recuo <= Exato,
			$"medido {recuo:0.000} px (teto {Exato} px); " + string.Join(" | ", lista.Select(a => $"{a.Rotulo} {a.Recuo:0.00}")));
		float noServidor = lista.Max(a => a.RecuoNoServidor);
		Checa($"{familia}2. {oque}: o servidor guarda o corpo onde o C foi apertado", noServidor <= Exato,
			$"medido {noServidor:0.000} px (teto {Exato} px)");
		float correcao = lista.Max(a => a.MaiorCorrecao);
		Checa($"{familia}3. {oque}: nenhuma correcao do servidor mexe o corpo (ele corrige todo pacote da carga, todas pro mesmo ponto)",
			correcao <= Exato, $"maior desvio de uma correcao {correcao:0.000} px (teto {Exato} px); correcoes {lista.Sum(a => a.Correcoes)}");
		Checa($"{familia}4. {oque}: a descarga do passo sai pelo canal confiavel e ordenado da carga -- um estado confiavel por aperto",
			lista.All(a => a.Confiaveis == 1), "por aperto: " + string.Join(" ", lista.Select(a => a.Confiaveis)));
	}

	// =====================================================================
	// UM APERTO DE C
	// =====================================================================
	/// <summary>O que um aperto de C fez: o passo do quadro do C (o corpo estava andando), o tempo que ja esperava o envio de 30 Hz, o
	/// maior recuo na tela, a distancia do corpo do servidor ao ponto do C, as correcoes e a maior distancia delas ao ponto do C, se o
	/// corpo corria e se o servidor carregou.</summary>
	private readonly record struct Aperto(string Rotulo, float Andou, double Pendente, float Recuo, float RecuoNoServidor, int Correcoes,
		float MaiorCorrecao, bool Correu, bool Carregou, int Confiaveis)
	{
		public override string ToString() =>
			$"{Rotulo}: passo no quadro do C {Andou:0.00} px; pendente {Pendente * 1000:0} ms; recuo {Recuo:0.000} px; servidor a {RecuoNoServidor:0.000} px; "
			+ $"correcoes {Correcoes} (maior {MaiorCorrecao:0.000} px); correndo {Correu}; carregou {Carregou}; estados confiaveis {Confiaveis}";
	}

	/// <summary>
	/// UM APERTO: anda `AndarAntes` no rumo (nenhum = parado), espera o quadro em que o envio de 30 Hz NAO sai (o passo fica pendente),
	/// aperta o C e o segura `SegurarOC`, medindo quadro a quadro. Com `duplo`, um primeiro toque curto antes (a janela e de 1 s).
	/// </summary>
	private async System.Threading.Tasks.Task<Aperto> Apertar(Jandirus.Server.GameServer srv, int id, string? rumo, bool correndo,
		bool duplo, string rotulo)
	{
		LocalPlayer corpo = Corpo!;
		StringName c = Teclas.NomeNoMotor("transformar");
		Aperto a;
		if (rumo != null) Input.ActionPress(Teclas.NomeNoMotor(rumo));
		if (correndo) Input.ActionPress(Teclas.NomeNoMotor("run"));
		try
		{
			await Segundos(AndarAntes);
			if (duplo)
			{
				Input.ActionPress(c);
				await Ate(() => corpo.PorQueNaoAnda.StartsWith("carregando", StringComparison.Ordinal), 1);
				Input.ActionRelease(c);
				await Ate(() => corpo.PorQueNaoAnda.Length == 0, 1);
				await Segundos(AndarAntes);
			}

			// A HORA DO APERTO: o envio de 30 Hz NAO sai neste quadro e ja ha passo pendente (ver `LocalPlayer.DesdeOUltimoEnvioDeTeste`).
			// Com `d` o quadro de agora: pendente + 1,5 d ainda cabe antes do envio, e pendente + 2,5 d nao.
			bool naHora = await Ate(() =>
			{
				double d = GetProcessDeltaTime(), p = corpo.DesdeOUltimoEnvioDeTeste;
				return p + 1.5 * d < LocalPlayer.SendInterval && p + 2.5 * d >= LocalPlayer.SendInterval;
			}, 1);
			double pendente = corpo.DesdeOUltimoEnvioDeTeste;
			if (!naHora) Nota($"  {rotulo}: nao achei o quadro do meio do envio em 1 s (aperto assim mesmo; pendente {pendente * 1000:0} ms)");
			Vec2 antes = corpo.PosicaoExataDeTeste;
			_correcoes.Clear();
			int confiaveisAntes = C?.EstadosConfiaveisDeTeste ?? 0;
			Input.ActionPress(c);
			// o quadro em que o C pegou: o passo dele ja foi dado, e o corpo para dali em diante
			bool pegou = await Ate(() => corpo.PorQueNaoAnda.StartsWith("carregando", StringComparison.Ordinal), 1);
			Vec2 p0 = corpo.PosicaoExataDeTeste;
			bool correu = corpo.CorrendoDeTeste;
			float recuo = 0f;
			bool carregou = false;
			double fim = Time.GetTicksMsec() / 1000.0 + SegurarOC;
			while (Time.GetTicksMsec() / 1000.0 < fim)
			{
				await Quadros(1);
				recuo = Math.Max(recuo, (corpo.PosicaoExataDeTeste - p0).Length);
				carregou |= srv.PalcoM_Estado(id)?.Carregando == true;
			}
			float noServidor = srv.PosicaoDeTeste(id) is { } v ? (v - p0).Length : float.PositiveInfinity;
			float maiorCorrecao = _correcoes.Count == 0 ? 0f : _correcoes.Max(q => (q - p0).Length);
			a = new Aperto(rotulo, pegou ? (p0 - antes).Length : 0f, pendente, recuo, noServidor, _correcoes.Count, maiorCorrecao, correu, carregou,
				(C?.EstadosConfiaveisDeTeste ?? 0) - confiaveisAntes);
		}
		finally
		{
			Input.ActionRelease(c);
			if (rumo != null) Input.ActionRelease(Teclas.NomeNoMotor(rumo));
			if (correndo) Input.ActionRelease(Teclas.NomeNoMotor("run"));
		}
		Nota("  " + a);
		// o C solto chega ao servidor, e o corpo fica livre de novo antes do proximo aperto
		await Ate(() => srv.PalcoM_Estado(id)?.Carregando != true && corpo.PorQueNaoAnda.Length == 0, 3);
		await Segundos(DepoisDoAperto);
		return a;
	}

	private async Tarefa Quadros(int n)
	{
		for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
	}

	private async Tarefa Segundos(double s)
	{
		double fim = Time.GetTicksMsec() / 1000.0 + s;
		while (Time.GetTicksMsec() / 1000.0 < fim) await Quadros(1);
	}

	private async System.Threading.Tasks.Task<bool> Ate(Func<bool> cond, double segundos)
	{
		double fim = Time.GetTicksMsec() / 1000.0 + segundos;
		while (Time.GetTicksMsec() / 1000.0 < fim)
		{
			if (cond()) return true;
			await Quadros(1);
		}
		return cond();
	}
}
