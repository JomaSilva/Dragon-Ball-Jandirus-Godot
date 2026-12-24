using Godot;
using Jandirus.Core.Skills;
using Jandirus.Net;
using Tarefa = System.Threading.Tasks.Task;

namespace Jandirus.Client;

/// <summary>
/// O ROBO DOS SENTIDOS (`--diagsentidos`, 2026-10-18): as fotos de dois pedidos do dono --
///   * *"coloque um bp maximo no scouter de 100m de bp, acima disso o scouter marca com ???, e pessoas q estao em formas com godki, ou
///     estao em constante uso de ki divino (...) n podem ter o poder lido com scouter ou ter o ki sentido"* -- e *"scouter NUNCA consegue
///     detectar ou sentir ki divino"*;
///   * *"adicione niveis na skill de sense, assim aumentando a area de efeito, começando no campo de visao, dps regiao, dps planeta, dps
///     sistema, e dps o universo"*.
///
/// Com janela e com `--host`, nascendo Humano no campo aberto da Terra, com os corpos do palco em volta (`PalcoSN_Montar`):
///   S1. (2026-12-20, o pedido 476) G liga o visor. Abaixo tem numero, Acima tem ??? e a borda aponta para leste.
///       O Sense continua ativo. Fotos diagsentidos-476-visor e diagsentidos-476-sense. O defeito de ki divino
///       faz o Dourado e o Supremo Kaioh aparecerem no visor (sentidos-1b-defeito-divino).
///   S2. a aba STATS com o proprio poder acima de 100 milhoes: "???" -- foto `sentidos-2-stats-acima`; CONTRA-EXEMPLO
///       (`Scouter.SemTetoDeTeste`): o numero;
///   S3. o SENSE (sem scouter) nos cinco niveis: a faixa diz o nivel e o alcance, e a cada nivel entra o corpo do alcance novo -- fotos
///       `sentidos-3-nivel-1` a `-5`; o Dourado e o Kaioh nunca (o ki divino, pra quem nao o tem).
///   S4. (2026-10-23) QUEM SO DESPERTOU o God Ki (o Desperto, na forma base, a um tile e pouco): o Sense do jogador mortal nao o sente --
///       foto `sentidos-4-desperto-fora`; CONTRA-EXEMPLO (`GameServer.DespertoAparecerNoSenseDeTeste`, o jogo de antes): ele aparece --
///       foto `sentidos-4b-defeito-desperto`; com o God Ki desperto no proprio jogador, ele o sente -- foto `sentidos-4c-quem-tem-sente`.
///   S5. (2026-10-31, o pedido 199) A SALA DO TEMPO E OUTRA DIMENSAO: no nivel 5, da Terra, o EmNamek aparece e o NaSala (na Sala da Terra) e
///       o NaSalaDePlaneta nao -- foto `sentidos-5-de-fora-quem-esta-na-sala-nao-se-sente`; CONTRA-EXEMPLO (`GameServer.SenseCruzaASalaDeTeste`,
///       o jogo de antes): os dois aparecem -- foto `sentidos-5b-defeito-a-sala-se-sente`; e DE DENTRO da Sala da Terra so o NaSala, que a
///       divide -- foto `sentidos-5c-de-dentro-nao-se-sente-ninguem-de-fora`.
///   S6. (2026-11-02, o pedido 224) QUEM ESTA ABSORVIDO, COMO QUEM ESTA NA SALA: no nivel 5 o EmNamek e o Majin (ao lado do jogador)
///       aparecem, e o Absorvido e o OutroAbsorvido (no interior do Majin) nao -- foto `sentidos-6-de-fora-quem-esta-absorvido-nao-se-sente`;
///       CONTRA-EXEMPLO (`GameServer.SenseCruzaOInteriorDeTeste`, o jogo de antes): os dois aparecem -- foto
///       `sentidos-6b-defeito-o-absorvido-se-sente`; e DE DENTRO do Majin so os dois presos com o jogador, nem o EmNamek, nem o Vizinho,
///       nem o proprio Majin -- foto `sentidos-6c-de-dentro-nao-se-sente-ninguem-de-fora`.
///
///     Godot --path . --host --rede 8472 --campoteste 12 --horateste 0.5 --semfauna --diagsentidos --raca Human --conta bancada_sentidos --nome Sensor
/// </summary>
public partial class RoboDosSentidos : Node
{
	private readonly List<string> _linhas = [];
	private readonly List<string> _falhas = [];

	private static GameClient? C => GameClient.Instance;
	private static Jandirus.Server.GameServer? S => Jandirus.Server.GameServer.Instance;

	private void Conferir(bool ok, string oque)
	{
		_linhas.Add((ok ? "  ok    " : "  FALHA ") + oque);
		if (!ok) _falhas.Add(oque);
	}

	public override void _Ready() => _ = Rodar();

	private async Tarefa Rodar()
	{
		try { await Percurso(); }
		catch (Exception e) { Conferir(false, $"o roteiro correu ate o fim sem excecao ({e.GetType().Name}: {e.Message})"); GD.Print(e.ToString()); }
		Fechar();
	}

	private async Tarefa Percurso()
	{
		bool pronto = await Ate(() => C is { Connected: true, LocalId: > 0 } && World.Instancia != null && S != null && MenuJogo.Instancia != null, 60);
		Conferir(pronto, "em 60 s o cliente conectou, o mundo e o menu P nasceram, e o servidor esta neste processo");
		if (!pronto || C is not { } cli || S is not { } srv || MenuJogo.Instancia is not { } menu) return;
		int eu = cli.LocalId;
		await Segundos(1.5);
		GD.Print("[dsentidos] ===== O SCOUTER COM TETO E SEM KI DIVINO, E OS CINCO NIVEIS DO SENSE (dono, 2026-10-18) =====");
		srv.EmbateDeFoto_CeuLimpo(eu);
		Conferir(srv.PalcoSN_Montar(eu), "(palco) os corpos em volta: Abaixo, Acima, Dourado, Kaioh, Vizinho, NaRegiao, NoPlaneta, NoEspaco e EmNamek");
		try
		{
			await OVisor(cli, srv, menu, eu);
			await AFichaAcimaDoTeto(cli, srv, menu, eu);
			await OsNiveisDoSense(cli, srv, menu, eu);
			await ODespertoNaBase(cli, srv, menu, eu);
			await ASalaDoTempo(cli, srv, menu, eu);
			await OAbsorvido(cli, srv, menu, eu);
		}
		finally
		{
			Jandirus.Server.GameServer.KiDivinoAparecerDeTeste = false;
			Jandirus.Server.GameServer.DespertoAparecerNoSenseDeTeste = false;
			Jandirus.Server.GameServer.SenseCruzaASalaDeTeste = false;
			Jandirus.Server.GameServer.SenseCruzaOInteriorDeTeste = false;
			Jandirus.Core.Stats.Scouter.SemTetoDeTeste = false;
			srv.PalcoSN_Limpar(eu);
		}
	}

	private static bool Tem(GameClient cli, string nome) => cli.Sentidos.Any(p => p.Nome == nome);

	private static string Lista(GameClient cli) =>
		string.Join(", ", cli.Sentidos.Select(p => $"{(p.Nome.Length > 0 ? p.Nome : "???")}[a{p.Alcance} {(double.IsNaN(p.Bp) ? "bp ???" : $"bp {p.Bp:N0}")}]"));

	/// <summary>Abre o menu P na aba pedida (pelo botao dela, o caminho do dedo) e espera ela montar.</summary>
	private async Tarefa Aba(MenuJogo menu, string aba)
	{
		if (!menu.Visible) menu.Abrir();
		await Quadros(3);
		Button? b = menu.DestinoDeTeste453(aba);
		b?.EmitSignal(BaseButton.SignalName.Pressed);
		await Quadros(6);
	}

	// =====================================================================
	// S1) O VISOR E O SENSE (2026-12-20, o pedido 476)
	// =====================================================================
	private void ApertarG()
	{
		// O evento passa pelo foco e pelos atalhos de producao. O eco da tecla segurada nao pode alternar de novo.
		GetViewport().PushInput(new InputEventKey { Keycode = Key.G, PhysicalKeycode = Key.G, Pressed = true });
		GetViewport().PushInput(new InputEventKey { Keycode = Key.G, PhysicalKeycode = Key.G, Pressed = true, Echo = true });
		GetViewport().PushInput(new InputEventKey { Keycode = Key.G, PhysicalKeycode = Key.G, Pressed = false });
	}

	private static bool Apagado(GameClient cli) =>
		!cli.VisorScouter && cli.LeiturasScouter.Count == 0 && Hud.Visor476 is { Visible: false, Etiquetas.Count: 0 };

	// Os dois alvos de perto estao em pe. A caixa inteira fica acima da cabeca e alinhada com o corpo desenhado.
	private static bool SobreACabeca(int id, string texto)
	{
		if (Hud.Visor476 is not { } v || World.Instancia?.VisualDe(id) is not { } corpo || !corpo.IsVisibleInTree()) return false;
		Vector2 topo = corpo.GetViewport().GetCanvasTransform() * (corpo.GlobalPosition + Vector2.Up * 16);
		return v.Etiquetas.Any(e => e.Corpo == id && !e.Borda && e.Texto == texto && e.Caixa.End.Y < topo.Y
									&& Math.Abs(e.Caixa.GetCenter().X - topo.X) < 2 && new Rect2(Vector2.Zero, v.Size).Encloses(e.Caixa));
	}

	private async Tarefa OVisor(GameClient cli, Jandirus.Server.GameServer srv, MenuJogo menu, int eu)
	{
		// Os nomes sao unicos no palco. O pacote e o desenho se encontram pelo id, inclusive para quem o Sense nao ve.
		Protocol.LeituraScouter Ler(string nome) => cli.LeiturasScouter.FirstOrDefault(p => srv.PalcoAl_Nome(p.Corpo) == nome);
		bool NaTela(string nome) => Hud.Visor476 is { } v && v.IsVisibleInTree() && v.Etiquetas.Any(e => srv.PalcoAl_Nome(e.Corpo) == nome);
		bool Ausente(string nome) => Ler(nome).Corpo == 0 && !NaTela(nome);
		string Vidro() => Hud.Visor476 is { } v
			? string.Join(", ", v.Etiquetas.Select(e =>
			e.Borda ? $"#{e.Grupo} {e.Texto} x{e.Quantidade}" : $"{srv.PalcoAl_Nome(e.Corpo)} {e.Texto}").Distinct())
			: "sem visor";

		if (menu.Visible) menu.Fechar();
		srv.PalcoSN_Sense(eu, 1);
		srv.PalcoSN_Scouter(eu, true);
		bool equipou = await Ate(() => cli.Atributos.Tem(Protocol.Poder.Scouter) && cli.NivelDoSense == 1 && Tem(cli, "Vizinho"), 8);
		Conferir(equipou && Apagado(cli), "S1a. Equipar deixa o visor apagado ate G, com o Sense ja ativo.");
		void Tecla(Key k, bool apertada) => Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = k, Keycode = k, Pressed = apertada });
		Tecla(Key.G, true);
		await Quadros(4);
		bool g = cli.VisorScouter && !Teclas.Descer476(true) && Teclas.Descer476(false);
		Tecla(Key.G, false);
		Tecla(Key.Pagedown, true);
		await Quadros(4);
		bool pg = Teclas.Descer476(true) && Teclas.Descer476(false);
		Tecla(Key.Pagedown, false);
		await Quadros(4);
		Conferir(g && pg && !Teclas.Descer476(true), $"S1k. G desce so sem scouter. Page Down desce nos dois casos [G {g}, PgDown {pg}]");
		bool leu = await Ate(() => cli.VisorScouter && NaTela("Abaixo") && NaTela("Acima") && NaTela("NaRegiao"), 8);
		await Segundos(0.5);
		var abaixo = Ler("Abaixo");
		var acima = Ler("Acima");
		double expresso = srv.PalcoDoPoder_Verdade(abaixo.Corpo)?.Expresso ?? double.NaN;
		double esperado = Math.Round(expresso, MidpointRounding.AwayFromZero);
		bool numero = SobreACabeca(abaixo.Corpo, $"{esperado:N0}");
		bool interrogacao = SobreACabeca(acima.Corpo, "???");
		Conferir(leu && !menu.Visible && abaixo.Corpo != 0 && abaixo.Bp == esperado && esperado <= Jandirus.Core.Stats.Scouter.TetoDeLeitura
				 && numero && acima.Corpo != 0 && double.IsNaN(acima.Bp) && interrogacao,
				 $"S1. O SCOUTER TEM TETO. G mostra o BP efetivo de Abaixo ({esperado:N0}) e ??? em Acima, sobre os corpos [{Vidro()}]");
		Conferir(leu && Ausente("Dourado") && Ausente("Kaioh"),
				 $"S1b. O SCOUTER NAO DETECTA KI DIVINO. Dourado e Kaioh ficam fora do pacote e das etiquetas [{Vidro()}]");
		var longe = Ler("NaRegiao");
		var planeta = Ler("NoPlaneta");
		// (2026-12-20, o pedido 476) Dois corpos no mesmo rumo compartilham a seta. Nenhum BP fica em duas somas.
		VisorScouter.Etiqueta Etiqueta(int id) => Hud.Visor476?.Etiquetas.FirstOrDefault(e => e.Corpo == id) ?? default;
		var leste = Etiqueta(longe.Corpo);
		Conferir(longe.Corpo != 0 && planeta.Corpo != 0 && Hud.Visor476 is { } borda && leste.Borda && leste.Quantidade >= 2
			&& leste.Caixa.GetCenter().X > borda.Size.X * 0.75f && leste.Rumo.Dot(Vector2.Right) > 0.96f
			&& Etiqueta(planeta.Corpo).Caixa == leste.Caixa && borda.Etiquetas.All(e => e.Grupo == leste.Grupo || !e.Caixa.Intersects(leste.Caixa)),
			$"S1c. NaRegiao e NoPlaneta na mesma seta para leste, sem sobrepor outro grupo [{Vidro()}]");
		bool Totais()
		{
			if (Hud.Visor476 is not { } visor || visor.Etiquetas.Count != cli.LeiturasScouter.Count) return false;
			var bps = cli.LeiturasScouter.ToDictionary(l => l.Corpo, l => l.Bp);
			foreach (var grupo in visor.Etiquetas.Where(e => e.Borda).GroupBy(e => e.Grupo))
			{
				double soma = grupo.Sum(e => bps.GetValueOrDefault(e.Corpo, double.NaN));
				string valor = double.IsNaN(soma) ? "???" : $"{soma:N0}";
				if (!grupo.All(e => e.Quantidade == grupo.Count() && e.Texto == valor && e.Caixa == grupo.First().Caixa)) return false;
			}
			return visor.Etiquetas.All(e => bps.Remove(e.Corpo)) && bps.Count == 0;
		}
		Conferir(Totais() && leste.Texto != "???", $"S1l. Soma e quantidade de cada grupo na borda. Leste {leste.Texto} em {leste.Quantidade} corpos.");
		Fotografar("user://diagsentidos-476-visor.png");
		Conferir(Hud.Visor476 is { } bichos && bichos.Etiquetas.Any(e => e.Texto == "1" && !e.Borda),
				 $"S1h. A galinha de 1 BP aparece na lente sem precisar de Sense [{Vidro()}]");
		srv.PalcoSN_Aproximar476(eu, longe.Corpo, true);
		bool chegou = await Ate(() =>
		{
			var visita = Ler("NaRegiao");
			return visita.Corpo != 0 && visita.Bp != longe.Bp && SobreACabeca(visita.Corpo, $"{visita.Bp:N0}");
		}, 6);
		await Segundos(0.4);
		Conferir(chegou && Hud.Visor476 is { } perto && perto.Etiquetas.Count(e => e.Corpo == longe.Corpo) == 1,
				 $"S1i. O mesmo corpo entrou na camera, o BP mudou e a seta saiu da borda [{Vidro()}]");
		Fotografar("user://diagsentidos-476-perto.png");
		Conferir(!Etiqueta(longe.Corpo).Borda && Etiqueta(planeta.Corpo).Borda && Totais(),
			"S1m. Quem entra na tela sai da contagem e do total dos grupos.");
		srv.PalcoSN_Aproximar476(eu, longe.Corpo, false, acima: true);
		bool semNumero = await Ate(() => double.IsNaN(Ler("NaRegiao").Bp) && Etiqueta(planeta.Corpo) is { Borda: true, Texto: "???", Quantidade: >= 2 }, 6);
		Conferir(semNumero, "S1n. Uma leitura acima do teto conserva a contagem e oculta a soma do grupo.");
		srv.PalcoSN_Aproximar476(eu, longe.Corpo, false);
		bool voltou = await Ate(() => Hud.Visor476 is { } v && v.Etiquetas.Any(e => e.Borda && e.Corpo == longe.Corpo)
									 && Ler("NaRegiao").Bp == longe.Bp && !Tem(cli, "NaRegiao"), 6);
		Conferir(voltou, $"S1j. Quando sai da camera de novo so fica a direcao e o BP atualizado [{Vidro()}]");

		await Aba(menu, "Sense");
		await Segundos(0.5);
		Conferir(cli.VisorScouter && Ler("Abaixo").Corpo != 0 && menu.AbasDeTeste.Contains("Sense") && !menu.AbasDeTeste.Contains("Scan")
				 && menu.ValorDesenhado("Sense", "Presenças") is { Length: > 0 } && Tem(cli, "Vizinho") && !Tem(cli, "NaRegiao")
				 && cli.Sentidos.All(p => double.IsNaN(p.Bp)),
				 $"S1d. Com o visor ligado, o menu P conserva o Sense de nivel 1 sem BP absoluto [{Lista(cli)}]");
		Fotografar("user://diagsentidos-476-sense.png");
		menu.Fechar();

		Jandirus.Server.GameServer.KiDivinoAparecerDeTeste = true;
		bool apareceram;
		try
		{
			apareceram = await Ate(() => Ler("Dourado").Corpo != 0 && Ler("Kaioh").Corpo != 0 && NaTela("Dourado") && NaTela("Kaioh"), 5);
			await Quadros(8);
			Fotografar("user://sentidos-1b-defeito-divino.png");
		}
		finally { Jandirus.Server.GameServer.KiDivinoAparecerDeTeste = false; }
		Conferir(apareceram, $"CONTRA-EXEMPLO de S1b. Com o defeito de ki divino o visor mostra os dois [{Vidro()}]");
		Conferir(await Ate(() => Ausente("Dourado") && Ausente("Kaioh") && NaTela("Abaixo"), 5), "S1e. Tirar o defeito apaga apenas os divinos.");
		ApertarG();
		Conferir(await Ate(() => Apagado(cli), 3) && Tem(cli, "Vizinho"), "S1f. Outro G fecha o visor, limpa os BPs e preserva o Sense.");
		ApertarG();
		Conferir(await Ate(() => cli.VisorScouter && NaTela("Abaixo"), 5), "S1g. G reabre e recebe de novo mesmo sem mover o alvo.");
	}

	// =====================================================================
	// S2) A FICHA ACIMA DO TETO
	// =====================================================================
	private async Tarefa AFichaAcimaDoTeto(GameClient cli, Jandirus.Server.GameServer srv, MenuJogo menu, int eu)
	{
		srv.PalcoSN_MeuPoder(eu, 160_000_000);
		bool estourou = await Ate(() => double.IsNaN(cli.Sheet.ExpressedBP), 5);
		await Aba(menu, "Stats");
		await Segundos(0.5);
		string faixa = menu.ValorDesenhado("Stats", "Battle Power") ?? "";
		Conferir(estourou && faixa.StartsWith("???", StringComparison.Ordinal),
				 $"S2. **A PROPRIA FICHA ACIMA DE 100 MILHOES**: com o scouter ligado, a aba Stats escreve ??? [faixa \"{faixa}\"]");
		Fotografar("user://sentidos-2-stats-acima.png");

		Jandirus.Core.Stats.Scouter.SemTetoDeTeste = true;
		string faixaDeAntes;
		try
		{
			srv.PalcoSN_Ficha(eu);
			await Ate(() => !double.IsNaN(cli.Sheet.ExpressedBP), 5);
			await Quadros(8);
			faixaDeAntes = menu.ValorDesenhado("Stats", "Battle Power") ?? "";
		}
		finally { Jandirus.Core.Stats.Scouter.SemTetoDeTeste = false; }
		Conferir(faixaDeAntes.Length > 0 && char.IsDigit(faixaDeAntes[0]),
				 $"CONTRA-EXEMPLO (defeito injetado: o scouter sem teto, o de antes): a faixa traz o numero -- a regua de S2 reprovaria [\"{faixaDeAntes}\"]");
		srv.PalcoSN_MeuPoder(eu, -1);
		menu.Fechar();
		srv.PalcoSN_Scouter(eu, false);
		bool saiu = await Ate(() => !cli.Atributos.Tem(Protocol.Poder.Scouter) && Apagado(cli), 5);
		ApertarG();
		await Quadros(5);
		Conferir(saiu && Apagado(cli), "S2b. Tirar o scouter desliga o visor. G sem equipamento nao reabre.");
	}

	// =====================================================================
	// S3) OS CINCO NIVEIS DO SENSE
	// =====================================================================
	private async Tarefa OsNiveisDoSense(GameClient cli, Jandirus.Server.GameServer srv, MenuJogo menu, int eu)
	{
		(int Nivel, string Entra)[] degraus = [(1, "Vizinho"), (2, "NaRegiao"), (3, "NoPlaneta"), (4, "NoEspaco"), (5, "EmNamek")];
		foreach ((int nivel, string entra) in degraus)
		{
			srv.PalcoSN_Sense(eu, nivel);
			bool chegou = await Ate(() => !cli.VisorScouter && cli.NivelDoSense == nivel && Tem(cli, entra), 8);
			await Aba(menu, "Sense");
			await Segundos(0.6);
			string faixa = menu.ValorDesenhado("Sense", "Presenças") ?? "";
			bool proximoFora = nivel == SenseEmNiveis.NivelMaximo || !Tem(cli, degraus[nivel].Entra);
			Conferir(chegou && proximoFora && faixa.Contains($"Sense nível {nivel} de {SenseEmNiveis.NivelMaximo}", StringComparison.Ordinal)
					 && faixa.Contains(SenseEmNiveis.NomeDoAlcance(nivel), StringComparison.Ordinal)
					 && !Tem(cli, "Dourado") && !Tem(cli, "Kaioh"),
					 $"S3.{nivel} **SENSE NIVEL {nivel}, {SenseEmNiveis.NomeDoAlcance(nivel).ToUpperInvariant()}**: a faixa diz o nivel e o alcance, o {entra} "
					 + "entra, o do alcance seguinte ainda nao -- e os divinos nunca (o ki divino, pra quem nao o tem) "
					 + $"[faixa \"{faixa}\"; {Lista(cli)}]");
			Fotografar($"user://sentidos-3-nivel-{nivel}.png");
		}
	}

	// =====================================================================
	// S4) QUEM SO DESPERTOU O GOD KI (dono, 2026-10-23)
	// =====================================================================
	/// <summary>
	/// *"quem tem god ki despertado , ou é da raça androide n deve ter o ki sentido por ki sense, a nao ser q o usuario do sense tb tenha god
	/// ki"*. O Desperto (despertou, na forma base) nasce a um tile e pouco do jogador -- e e o corpo mais perto, o primeiro cartao da aba
	/// quando aparece.
	/// </summary>
	private async Tarefa ODespertoNaBase(GameClient cli, Jandirus.Server.GameServer srv, MenuJogo menu, int eu)
	{
		bool montou = srv.PalcoSN_Desperto(eu);
		// O NIVEL DESCE DE 5 PRA 1 DEPOIS de o Desperto nascer: a lista muda (os de longe saem) e o pacote que chega ja foi feito com ele no
		// mundo -- "nao apareceu" so vale pra uma lista que podia te-lo.
		srv.PalcoSN_Sense(eu, 1);
		bool chegou = await Ate(() => !cli.VisorScouter && cli.NivelDoSense == 1 && Tem(cli, "Vizinho") && !Tem(cli, "NaRegiao"), 8);
		await Aba(menu, "Sense");
		await Segundos(1.5);   // mais um tique de 1 Hz: o Desperto teria entrado nele
		Conferir(montou && chegou && !Tem(cli, "Desperto"),
				 "S4a. **QUEM SO DESPERTOU O GOD KI NAO E SENTIDO POR QUEM NAO O TEM** (dono, 2026-10-23): o Desperto, na forma base e a um tile e "
				 + $"pouco, nao esta na aba Sense do jogador mortal [palco {montou}; nivel 1 {chegou}; {Lista(cli)}]");
		Fotografar("user://sentidos-4-desperto-fora.png");

		Jandirus.Server.GameServer.DespertoAparecerNoSenseDeTeste = true;
		bool apareceu;
		try
		{
			apareceu = await Ate(() => Tem(cli, "Desperto"), 5);
			await Quadros(8);
			Fotografar("user://sentidos-4b-defeito-desperto.png");
		}
		finally { Jandirus.Server.GameServer.DespertoAparecerNoSenseDeTeste = false; }
		Conferir(apareceu, "CONTRA-EXEMPLO (defeito injetado: quem so despertou sentido por qualquer um, o jogo de antes): o Desperto aparece na "
						   + $"aba -- a regua de S4a reprovaria [{Lista(cli)}]");
		await Ate(() => !Tem(cli, "Desperto"), 5);

		srv.PalcoSN_Despertar(eu, true);
		bool sente = await Ate(() => Tem(cli, "Desperto"), 5);
		await Quadros(8);
		Conferir(sente, "S4c. ...e com o God Ki desperto no PROPRIO jogador, a aba sente o Desperto (*\"a nao ser q o usuario do sense tb tenha "
						+ $"god ki\"*) [{Lista(cli)}]");
		Fotografar("user://sentidos-4c-quem-tem-sente.png");
		srv.PalcoSN_Despertar(eu, false);
	}

	// =====================================================================
	// S5) A SALA DO TEMPO E OUTRA DIMENSAO (dono, 2026-10-31, o pedido 199)
	// =====================================================================
	/// <summary>
	/// *"n permita sentir o ki de pessoas dentro da sala do tempo usando sense mesmo ele em nivel 5, nem de dentro e nem pra fora da sala do
	/// tempo"*. O NaSala espera na Sala da Terra, o NaSalaDePlaneta numa sala de mundo sorteado; o jogador olha de fora (a Terra) e de dentro.
	/// </summary>
	private async Tarefa ASalaDoTempo(GameClient cli, Jandirus.Server.GameServer srv, MenuJogo menu, int eu)
	{
		bool montou = srv.PalcoSN_Salas(eu);
		srv.PalcoSN_Sense(eu, 5);
		bool chegou = await Ate(() => !cli.VisorScouter && cli.NivelDoSense == 5 && Tem(cli, "EmNamek"), 8);
		await Aba(menu, "Sense");
		await Segundos(1.5);   // mais um tique de 1 Hz: os das salas teriam entrado nele
		Conferir(montou && chegou && !Tem(cli, "NaSala") && !Tem(cli, "NaSalaDePlaneta"),
				 "S5a. (o pedido 199) **DE FORA NAO SE SENTE QUEM ESTA NA SALA DO TEMPO**: no nivel 5, da Terra, o EmNamek aparece -- e o NaSala (na "
				 + $"Sala da Terra) e o NaSalaDePlaneta NAO [palco {montou}; nivel 5 {chegou}; {Lista(cli)}]");
		Fotografar("user://sentidos-5-de-fora-quem-esta-na-sala-nao-se-sente.png");

		Jandirus.Server.GameServer.SenseCruzaASalaDeTeste = true;
		bool apareceram;
		try
		{
			apareceram = await Ate(() => Tem(cli, "NaSala") && Tem(cli, "NaSalaDePlaneta"), 5);
			await Quadros(8);
			Fotografar("user://sentidos-5b-defeito-a-sala-se-sente.png");
		}
		finally { Jandirus.Server.GameServer.SenseCruzaASalaDeTeste = false; }
		Conferir(apareceram, "CONTRA-EXEMPLO (defeito injetado: o Sense atravessa a sala, o jogo de antes): os dois das salas aparecem na aba -- a "
							 + $"regua de S5a reprovaria [{Lista(cli)}]");
		await Ate(() => !Tem(cli, "NaSala"), 5);

		// DE DENTRO: o jogador entra na Sala da Terra (a viagem de producao) e o NaSala esta a tres tiles do ponto de chegada.
		menu.Fechar();
		bool dentro = srv.PalcoSN_NaSala(eu, true)
					  && await Ate(() => Jandirus.Core.World.SalaDoTempo.EhASala(cli.Zone) && World.Instancia?.ZonaMontadaDeTeste == cli.Zone.Hash, 30);
		await Segundos(2.5);
		bool senteODaSala = await Ate(() => Tem(cli, "NaSala"), 8);
		await Aba(menu, "Sense");
		await Segundos(1.5);
		Conferir(dentro && senteODaSala && !Tem(cli, "EmNamek") && !Tem(cli, "Vizinho") && !Tem(cli, "NaSalaDePlaneta"),
				 "S5c. (o pedido 199) **DE DENTRO DA SALA NAO SE SENTE NINGUEM DE FORA**: na Sala da Terra, no nivel 5, nem o EmNamek nem o Vizinho que "
				 + $"ficou na Terra -- so o NaSala, que divide a sala [dentro {dentro}; zona {cli.Zone.Name}; {Lista(cli)}]");
		Fotografar("user://sentidos-5c-de-dentro-nao-se-sente-ninguem-de-fora.png");
		menu.Fechar();
		srv.PalcoSN_NaSala(eu, false);
		await Ate(() => !Jandirus.Core.World.SalaDoTempo.EhASala(cli.Zone) && World.Instancia?.ZonaMontadaDeTeste == cli.Zone.Hash, 30);
	}

	// =====================================================================
	// S6) QUEM ESTA ABSORVIDO, COMO QUEM ESTA NA SALA (dono, 2026-11-02, o pedido 224)
	// =====================================================================
	/// <summary>
	/// *"assim como sala do tempo n permita dar sense em quem esta absorvido e nem quem ta absorvido conseguir dar sense pra fora"*. O Majin
	/// fica ao lado do jogador, e o Absorvido e o OutroAbsorvido no interior dele; o jogador olha de fora e, depois, de dentro.
	/// </summary>
	private async Tarefa OAbsorvido(GameClient cli, Jandirus.Server.GameServer srv, MenuJogo menu, int eu)
	{
		bool montou = srv.PalcoSN_Absorvidos(eu);
		srv.PalcoSN_Sense(eu, 5);
		bool chegou = await Ate(() => !cli.VisorScouter && cli.NivelDoSense == 5 && Tem(cli, "EmNamek") && Tem(cli, "Majin"), 8);
		await Aba(menu, "Sense");
		await Segundos(1.5);   // mais um tique de 1 Hz: os absorvidos teriam entrado nele
		Conferir(montou && chegou && !Tem(cli, "Absorvido") && !Tem(cli, "OutroAbsorvido"),
				 "S6a. (o pedido 224) **DE FORA NAO SE SENTE QUEM ESTA ABSORVIDO**: no nivel 5 o EmNamek e o Majin (ao lado) aparecem -- e os dois "
				 + $"absorvidos dentro dele NAO [palco {montou}; nivel 5 {chegou}; {Lista(cli)}]");
		Fotografar("user://sentidos-6-de-fora-quem-esta-absorvido-nao-se-sente.png");

		Jandirus.Server.GameServer.SenseCruzaOInteriorDeTeste = true;
		bool apareceram;
		try
		{
			apareceram = await Ate(() => Tem(cli, "Absorvido") && Tem(cli, "OutroAbsorvido"), 5);
			await Quadros(8);
			Fotografar("user://sentidos-6b-defeito-o-absorvido-se-sente.png");
		}
		finally { Jandirus.Server.GameServer.SenseCruzaOInteriorDeTeste = false; }
		Conferir(apareceram, "CONTRA-EXEMPLO (defeito injetado: o Sense atravessa o corpo do Majin, o jogo de antes): os dois absorvidos aparecem na "
							 + $"aba -- a regua de S6a reprovaria [{Lista(cli)}]");
		await Ate(() => !Tem(cli, "Absorvido"), 5);

		// DE DENTRO: o jogador vai pro interior do Majin (a viagem de producao), entre os dois absorvidos.
		menu.Fechar();
		bool dentro = srv.PalcoSN_NaBarriga(eu)
					  && await Ate(() => Jandirus.Core.World.InteriorDoMajin.EhOInterior(cli.Zone) && World.Instancia?.ZonaMontadaDeTeste == cli.Zone.Hash, 30);
		await Segundos(2.5);
		bool senteOsDeDentro = await Ate(() => Tem(cli, "Absorvido") && Tem(cli, "OutroAbsorvido"), 8);
		await Aba(menu, "Sense");
		await Segundos(1.5);
		Conferir(dentro && senteOsDeDentro && !Tem(cli, "EmNamek") && !Tem(cli, "Vizinho") && !Tem(cli, "Majin"),
				 "S6c. (o pedido 224) **QUEM ESTA ABSORVIDO NAO SENTE PRA FORA**: dentro do Majin, no nivel 5, nem o EmNamek, nem o Vizinho, nem o "
				 + $"proprio Majin -- so os dois presos com o jogador [dentro {dentro}; zona {cli.Zone.Name}; {Lista(cli)}]");
		Fotografar("user://sentidos-6c-de-dentro-nao-se-sente-ninguem-de-fora.png");
		menu.Fechar();
		srv.PalcoSN_NaSala(eu, false);   // a volta e a mesma da Sala (o mesmo lugar guardado)
		await Ate(() => !Jandirus.Core.World.InteriorDoMajin.EhOInterior(cli.Zone) && World.Instancia?.ZonaMontadaDeTeste == cli.Zone.Hash, 30);
	}

	// =====================================================================
	// AS MAOS
	// =====================================================================
	private void Fotografar(string destino)
	{
		Image? img = GetViewport()?.GetTexture()?.GetImage();
		if (img == null || img.IsEmpty()) { _linhas.Add("  --     sem foto (headless nao renderiza)"); return; }
		string caminho = ProjectSettings.GlobalizePath(destino);
		img.SavePng(caminho);
		_linhas.Add("  --     foto salva em " + caminho);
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

	private void Fechar()
	{
		Jandirus.Server.GameServer.KiDivinoAparecerDeTeste = false;
		Jandirus.Server.GameServer.DespertoAparecerNoSenseDeTeste = false;
		Jandirus.Server.GameServer.SenseCruzaASalaDeTeste = false;
		Jandirus.Core.Stats.Scouter.SemTetoDeTeste = false;
		foreach (string l in _linhas) GD.Print("[dsentidos] " + l);
		GD.Print(_falhas.Count == 0 ? "[dsentidos] ===== TUDO OK =====" : $"[dsentidos] ===== {_falhas.Count} FALHA(S) =====");
		foreach (string f in _falhas) GD.Print("[dsentidos]   - " + f);
		GetTree().Quit(_falhas.Count == 0 ? 0 : 1);
	}
}
