using Godot;
using Jandirus.Core.Combat;
using Jandirus.Core.Forms;
using Jandirus.Net;

namespace Jandirus.Client;

/// <summary>
/// ============================ A BANCADA DA LINGUA DO JOGO (`--diaglingua`, 2026-10-22) ============================
/// O PEDIDO DO DONO: *"adicionar uma opçao de mudar a lingua do jogo pra ingles, mudando toda a interface do jogo pra
/// ingles, mensagens q o jogador fala automaticamente tb seriam traduzidas pro ingles, entao mesmo q um personagem q
/// esta com jogo em portugues fale frases automatizadas por raiva ou transformaçao, faça com q o jogo saiba quando é
/// automatizada pra traduzir pro ingles na hora"*.
///
/// NASCE NO LOBBY, como a `--diagopcoes`, e pelo mesmo motivo: a opcao mora na tela de opcoes que o `Boot` acabou de
/// pendurar, e o robo aperta o botao "Opções" e escolhe "English" no seletor como o dedo escolheria. Depois o
/// `--lobbyteste` disca, o mundo chega, e o robo olha o HUD, cada aba do menu P e o chat.
///
/// A REGUA DA TELA E "O QUE ESTA DESENHADO AINDA E PORTUGUES?": o texto de todo controle visivel COMO O GODOT O DESENHA
/// (`Atr`, o mesmo caminho do desenho) passa pelo `Tradutor.ParecePortugues` (acento, palavra de ligacao e o vocabulario que
/// so o lado portugues do dicionario tem -- "madrugada" nao tem acento). O que sobra e listado com o texto --
/// e a lista das faltas do jogo, pra quem for completar o dicionario. A mesma regua, com o jogo ainda em portugues,
/// ENXERGA portugues (senao ela passaria sem olhar), e com a traducao fora do Godot (`Idioma.TelaSemTraducaoDeTeste`)
/// reprova.
///
/// O CHAT E O QUE O DONO PEDIU POR ESCRITO: o grito da furia sai pela boca deste jogador pelo caminho de producao
/// (`GameServer.GritarNaErupcao`) e tem de chegar em ingles; a fala DIGITADA (uma frase que o dicionario conhece) tem de
/// chegar crua. Contra-exemplos: o servidor sem a marca de automatica (`GameServer.FalaSemMarcaDeTeste`) e o cliente
/// que traduz o digitado (`Idioma.TraduzODigitadoDeTeste`).
/// ==========================================================================================================
///
/// COMO RODAR (janela no SEGUNDO monitor):
///     Godot --path . --host --rede 10500 --lobbyteste 30 --diaglingua --raca Human --conta bancada_lingua --nome Lingua
///           --position 1920,0 --resolution 1280x720
/// Fotos `lingua-*.png` no `user://`. Fecha com `===== TUDO OK =====` ou `===== N FALHA(S) =====`.
/// </summary>
public partial class RoboDaLingua : Node
{
	private int _ok, _falha, _injOk, _injFalha;
	private readonly List<string> _reprovadas = [], _injPassou = [];
	private int _nFoto;

	private static void Nota(string linha) => GD.Print("[lingua] " + linha);

	private void Checa(string oque, bool passou, string detalhe = "")
	{
		Nota((passou ? "  OK    " : "  FALHA ") + oque + (detalhe.Length > 0 ? $"   [{detalhe}]" : ""));
		if (passou) _ok++;
		else { _falha++; _reprovadas.Add(oque); }
	}

	/// <summary>
	/// UM CONTRA-EXEMPLO: o defeito ligado tem de deixar a regua vermelha. O que passa batido sai como linha `FALHA` (e
	/// conta no placar): e por ela que o ciclo da fila le a bancada, e um contra-exemplo mudo e uma regua que nao prova nada.
	/// </summary>
	private void Injeta(string oque, bool pegou, string detalhe = "")
	{
		Nota((pegou ? "  pegou  " : "  FALHA  PASSOU BATIDO") + " (defeito injetado) " + oque + (detalhe.Length > 0 ? $"   [{detalhe}]" : ""));
		if (pegou) _injOk++;
		else { _injFalha++; _injPassou.Add(oque); }
	}

	public override void _Ready() => _ = Rodar();

	public override void _ExitTree() => DesligarDefeitos();

	private static void DesligarDefeitos()
	{
		Idioma.TelaSemTraducaoDeTeste = false;
		Idioma.TraduzODigitadoDeTeste = false;
		Jandirus.Server.GameServer.FalaSemMarcaDeTeste = false;
		Transformacao.FalaCruNoBalaoDeTeste = false;
		Jandirus.Core.Lingua.Tradutor.BordaComeAPontuacaoDeTeste = false;
	}

	private async System.Threading.Tasks.Task Rodar()
	{
		int codigo = 3;
		try
		{
			await Percurso();
			codigo = _falha == 0 && _injFalha == 0 ? 0 : 1;
		}
		catch (Exception e)
		{
			Checa("o roteiro correu ate o fim sem lancar excecao", false, $"{e.GetType().Name}: {e.Message}");
			Nota(e.ToString());
		}
		finally
		{
			DesligarDefeitos();
		}
		Placar();
		GetTree().Quit(codigo);
	}

	// =====================================================================
	// O ROTEIRO
	// =====================================================================
	private async System.Threading.Tasks.Task Percurso()
	{
		Nota("==================================================================================");
		Nota(" A LINGUA DO JOGO -- a opcao, a tela inteira em ingles, e a fala automatica traduzida");
		Nota("==================================================================================");

		// ---------------- 0. o lobby, em portugues de fabrica ----------------
		bool lobby = await Ate(() => Boot.SessaoDeJogador && Botao(GetTree().Root, "Opções") != null, 30);
		Checa("o lobby montou, com o botao Opções", lobby);
		if (!lobby) return;
		await Segundos(1.0);
		Checa("de fabrica o jogo esta em portugues", !Idioma.EmIngles && Boot.Config.Lingua == Idioma.Portugues, Boot.Config.Lingua);
		List<string> emPortugues = Sobras(GetTree().Root);
		Checa("(a regua enxerga) com o jogo em portugues, a varredura acha portugues na tela", emPortugues.Count > 0, $"{emPortugues.Count} textos");
		await Foto("lobby-pt");

		// ---------------- 1. a opcao, pelo caminho do dedo ----------------
		Nota("--- 1. Opções -> Idioma / Language -> English ---");
		await Clicar(Botao(GetTree().Root, "Opções")!);
		Checa("o botao Opções do lobby abre a tela de opcoes", PauseMenu.Instancia is { Aberto: true });
		if (PauseMenu.Instancia is not { } pausa) return;
		OptionButton sel = pausa.SeletorDeLinguaDeTeste;
		Checa("o seletor de lingua esta na tela", sel.IsVisibleInTree());
		Checa("...com as duas linguas, cada uma escrita na propria lingua",
			  sel.ItemCount == 2 && sel.GetItemText(0) == "Português" && sel.GetItemText(1) == "English",
			  $"{sel.GetItemText(0)} / {sel.GetItemText(1)}");
		Checa("...e e a primeira opcao da tela (quem precisa dela nao le a lingua da tela)", PrimeiroSeletor(pausa) == sel);
		Escolher(sel, 1);
		await Quadros(4);
		Checa("escolher English poe o jogo em ingles", Idioma.EmIngles);
		Checa("...e a escolha fica gravada no config.json", Settings.Carregar().Lingua == Idioma.Ingles, Settings.Carregar().Lingua);
		Checa("...e o seletor nao se traduz (continua dizendo Português / English)",
			  sel.Atr(sel.GetItemText(0)) == "Português" || !sel.CanAutoTranslate());
		await Foto("opcoes-en");
		ChecaSemSobras("a tela de opcoes inteira em ingles", pausa);
		await Clicar(Botao(pausa, "Fechar")!);
		Checa("o Fechar fecha a tela de opcoes", !pausa.Aberto);
		await Quadros(3);
		ChecaSemSobras("o lobby inteiro em ingles", GetTree().Root);
		await Foto("lobby-en");

		// contra-exemplo da tela: a traducao fora do Godot -- a MESMA varredura tem de achar portugues
		Idioma.TelaSemTraducaoDeTeste = true;
		Idioma.Aplicar(Idioma.Portugues);
		Idioma.Aplicar(Idioma.Ingles);
		await Quadros(3);
		int semGodot = Sobras(GetTree().Root).Count;
		Idioma.TelaSemTraducaoDeTeste = false;
		Idioma.Aplicar(Idioma.Portugues);
		Idioma.Aplicar(Idioma.Ingles);
		await Quadros(3);
		Injeta("a traducao nao registrada no Godot: o lobby fica em portugues e a varredura reprova", semGodot > 0, $"{semGodot} textos");

		// ---------------- 2. o mundo ----------------
		Nota("--- 2. o mundo: o HUD e cada aba do menu P ---");
		bool mundo = await Ate(() => World.Instancia != null && GameClient.Instance is { Connected: true, LocalId: > 0 }
									 && MenuJogo.Instancia != null, 120);
		Checa("o mundo chegou", mundo);
		if (!mundo || MenuJogo.Instancia is not { } menu || GameClient.Instance is not { } cli) return;
		await Segundos(3.0);
		ChecaSemSobras("o HUD e a tela do mundo em ingles", GetTree().Root);
		await Foto("mundo-en");

		menu.Abrir();
		await Quadros(4);
		var sobrasDasAbas = new List<string>();
		foreach (string aba in menu.AbasDeTeste)
		{
			if (menu.DestinoDeTeste453(aba) is not { } b) { Checa($"a aba '{aba}' tem botao", false); continue; }
			await Clicar(b);
			await Segundos(0.9);   // a primeira visita de uma aba pode pedir listas ao servidor e remontar (ver as notas do robo das abas)
			Checa("453 o destino em ingles abriu a pagina certa " + aba, menu.AbaDeTeste == aba);
			foreach (string s in Sobras(menu)) sobrasDasAbas.Add($"{aba}: {s}");
			await Foto("aba-" + aba.ToLowerInvariant());
		}
		Checa("nenhum texto em portugues nas abas do menu P", sobrasDasAbas.Count == 0, Resumo(sobrasDasAbas));
		await AFichaDaSkill(menu);
		await OGuiaEmIngles(menu); // (2026-12-14, o pedido 376)
		menu.Fechar();
		await Quadros(3);

		// ---------------- 3. o chat ----------------
		Nota("--- 3. o chat: o recado, o grito automatico e a fala digitada ---");
		var srv = Jandirus.Server.GameServer.Instance!;
		int eu = cli.LocalId;

		const string recado = "voce esta calado.";
		string recadoEn = Idioma.Tradutor.Traduzir(recado);
		List<(Protocol.Fala Canal, string Texto)> novas = await Ouvir(() => srv.AvisoDeTeste(eu, recado), 1, 5);
		Checa("o recado do servidor chega na lingua da tela", recadoEn != recado && novas.Any(l => l.Texto == recadoEn),
			  string.Join(" | ", novas.Select(l => l.Texto)));

		const string amigo = "Kuririn";
		var gritosPt = RaivaEmDegraus.FormasDoNome(NivelDeRaiva.Extrema, amigo).Concat(RaivaEmDegraus.GritosDaFuria).ToHashSet();
		var gritosEn = gritosPt.Select(Idioma.Tradutor.Traduzir).ToHashSet();
		bool GritosEmIngles(List<(Protocol.Fala Canal, string Texto)> ls)
		{
			var ditos = ls.Where(l => l.Canal == Protocol.Fala.Diz).Select(l => l.Texto).ToList();
			return ditos.Count >= 2 && ditos.All(t => gritosEn.Contains(t) && !gritosPt.Contains(t));
		}
		novas = await Ouvir(() => srv.GritoDaFuriaDeTeste(eu, amigo), 2, 6);
		Checa("o grito da FURIA (o nome com o NAO e a frase logo depois) chega em ingles", GritosEmIngles(novas),
			  string.Join(" | ", novas.Select(l => l.Texto)));
		await Foto("chat-grito-en");

		Jandirus.Server.GameServer.FalaSemMarcaDeTeste = true;
		try
		{
			novas = await Ouvir(() => srv.GritoDaFuriaDeTeste(eu, amigo), 2, 6);
			Injeta("o servidor sem a marca de automatica: o grito chega em portugues e a mesma regua reprova", !GritosEmIngles(novas),
				   string.Join(" | ", novas.Select(l => l.Texto)));
		}
		finally { Jandirus.Server.GameServer.FalaSemMarcaDeTeste = false; }

		// A FALA DIGITADA: uma frase que o dicionario CONHECE (a fala do NPC ocupado), escrita por uma pessoa
		const string digitada = "Agora não, estou ocupado.";
		Checa("(montagem) a frase digitada e uma que o dicionario traduziria", Idioma.Tradutor.Traduzir(digitada) != digitada);
		// (2026-12-06, o pedido 303) A FRASE ADIADA DA FURIA SAI ANTES DA DIGITADA: a fala de um habitante que caia entre o nome e a frase do
		// grito de cima fechava a escuta dele mais cedo, a frase adiada (`RaivaEmDegraus.SegundosAteAFraseDaFuria`) saia nesta espera e
		// gastava a vez da fala digitada -- o teto de uma fala a cada 400 ms (`GameServer.MsEntreFalas`). Visto 1 vez em 15 rodadas
		await Segundos(RaivaEmDegraus.SegundosAteAFraseDaFuria + 1.0);
		novas = await Ouvir(() => cli.SendChat(Protocol.Fala.Diz, digitada), 1, 5);
		Checa("a fala DIGITADA chega crua, do jeito que a pessoa escreveu", novas.Any(l => l.Canal == Protocol.Fala.Diz && l.Texto == digitada),
			  string.Join(" | ", novas.Select(l => l.Texto)));

		Idioma.TraduzODigitadoDeTeste = true;
		try
		{
			await Segundos(0.6);
			novas = await Ouvir(() => cli.SendChat(Protocol.Fala.Diz, digitada), 1, 5);
			Injeta("o cliente que traduz o digitado: a frase da pessoa chega mudada e a mesma regua reprova",
				   !novas.Any(l => l.Canal == Protocol.Fala.Diz && l.Texto == digitada), string.Join(" | ", novas.Select(l => l.Texto)));
		}
		finally { Idioma.TraduzODigitadoDeTeste = false; }
		await Foto("chat-digitada");

		await ACinematicaDoSsj3();
		await OPedido303(menu, cli, srv);

		// ---------------- 4. de volta ao portugues, pelo mesmo seletor ----------------
		Nota("--- 4. de volta ao portugues ---");
		pausa.Abrir();
		await Quadros(3);
		Escolher(pausa.SeletorDeLinguaDeTeste, 0);
		await Quadros(4);
		pausa.Fechar("bancada da lingua");
		await Quadros(3);
		Checa("escolher Português volta o jogo pro portugues", !Idioma.EmIngles && Settings.Carregar().Lingua == Idioma.Portugues);
		int deVolta = Sobras(GetTree().Root).Count;
		Checa("...e a tela volta a dizer portugues", deVolta > 0, $"{deVolta} textos");
		await Foto("volta-pt");

		// ---------------- o que o tradutor viu sem traducao ----------------
		List<string> faltas = [.. Idioma.Tradutor.Faltas.OrderBy(f => f, StringComparer.Ordinal)];
		Nota($"--- o que passou pelo tradutor nesta rodada e ficou em portugues: {faltas.Count} ---");
		foreach (string f in faltas.Take(400)) Nota("  FALTA " + f.Replace("\n", "\\n"));
	}

	// =====================================================================
	// A REGUA DA TELA
	// =====================================================================
	private void ChecaSemSobras(string oque, Node raiz)
	{
		List<string> s = Sobras(raiz);
		Checa(oque, s.Count == 0, Resumo(s));
	}

	private static string Resumo(List<string> s)
	{
		if (s.Count == 0) return "";
		foreach (string x in s) Nota("    sobrou " + x.Replace("\n", "\\n"));
		return $"{s.Count} textos em portugues: " + string.Join(" | ", s.Take(6));
	}

	/// <summary>
	/// O QUE ESTA DESENHADO E AINDA PARECE PORTUGUES: o texto de cada controle visivel como o Godot o desenha (`Atr`).
	/// O chat (`RichTextLabel`) fica de fora -- la mora o que as pessoas escrevem -- e o controle que nao se traduz de
	/// proposito (o nome do personagem, o seletor de lingua) tambem.
	/// </summary>
	private static List<string> Sobras(Node raiz)
	{
		var r = new List<string>();
		foreach (Node n in Todos(raiz))
		{
			if (n is not Control c || n.IsQueuedForDeletion() || !c.IsVisibleInTree() || c is RichTextLabel || !c.CanAutoTranslate()) continue;
			foreach (string t in TextosDe(c))
			{
				if (t.Length == 0) continue;
				string visto = c.Atr(t);
				// a regua com o vocabulario do dicionario: "madrugada" e "(alto)" nao tem acento nem palavra de ligacao
				if (Idioma.Tradutor.ParecePortugues(visto)) r.Add($"{c.GetType().Name} '{visto}'");
			}
		}
		return [.. r.Distinct()];
	}

	private static IEnumerable<string> TextosDe(Control c)
	{
		switch (c)
		{
			case Label l: yield return l.Text; break;
			case OptionButton ob:
				for (int i = 0; i < ob.ItemCount; i++) yield return ob.GetItemText(i);
				break;
			case Button b: yield return b.Text; break;
			case LineEdit le: yield return le.PlaceholderText; break;
		}
		if (c.TooltipText.Length > 0) yield return c.TooltipText;
	}

	// =====================================================================
	// 2b E 3b. O QUE SE MONTA PEDACO A PEDACO (o pedido do dono de 2026-10-23)
	// =====================================================================
	/// <summary>A skill cuja ficha o robo abre: tem como sobe, sete degraus (soma, habilidade nova, gene, o que ela libera) e a soma no topo.</summary>
	private const string SkillDaFicha = "/datum/skill/mind/Basic_Ki_Awareness";

	/// <summary>
	/// A FICHA DE UMA SKILL COM NIVEIS, aberta pelo caminho do dedo -- o dono, 2026-10-23: *"falta traduzir tb oq cada nivel de kill
	/// faz"* (o "kill" e "skill"). Este robo olhava cada aba e nunca abria a ficha (a aba Learning so mostra os cartoes das arvores), e
	/// por isso o buraco passou verde. Aqui: Learning, o cartao da Strength of Mind, o cartao da Basic Ki Awareness, a ficha -- como
	/// sobe, o que cada nivel da, a soma no topo. A regua e a da tela (<see cref="Sobras"/>), no painel da ficha e nas dicas dos cartoes
	/// da arvore (o resumo de cada skill); e com o jogo em portugues ela ENXERGA portugues na mesma ficha. O contra-exemplo do motor
	/// (os cortes da ficha desligados) mora na bancada `plingua`, que mede a ficha de TODA skill.
	/// </summary>
	private async System.Threading.Tasks.Task AFichaDaSkill(MenuJogo menu)
	{
		Nota("--- 2b. a ficha de uma skill com niveis: Learning -> Strength of Mind -> Basic Ki Awareness ---");
		menu.IrPara("Learning");
		await Segundos(0.9);
		Control? pg = menu.PaginaDeTeste("Learning");
		PanelContainer? mente = pg == null ? null : Cartao(pg, "arvore", c => Todos(c).OfType<Label>().Any(l => l.Text == "Strength of Mind"));
		Checa("(montagem) a aba Learning mostra o cartao da arvore Strength of Mind", mente?.GetChild(0) is Button);
		if (pg == null || mente?.GetChild(0) is not Button abrirMente) return;
		await Clicar(abrirMente);
		await Segundos(0.5);
		pg = menu.PaginaDeTeste("Learning") ?? pg;   // a arvore aberta remonta a pagina
		PanelContainer? cartao = Cartao(pg, "skill", c => c.HasMeta("path") && c.GetMeta("path").AsString() == SkillDaFicha);
		Checa("(montagem) a arvore abriu, com o cartao da Basic Ki Awareness", cartao?.GetChild(0) is Button);
		if (cartao?.GetChild(0) is not Button abrirFicha) return;

		// AS DICAS DOS CARTOES: o mouse em cima de uma skill mostra o nome, a descricao e o RESUMO do que ela da
		List<PanelContainer> cartoes = [.. Todos(pg).OfType<PanelContainer>().Where(c => !c.IsQueuedForDeletion() && c.HasMeta("cartao")
																				 && c.GetMeta("cartao").AsString() == "skill" && c.TooltipText.Length > 0)];
		List<string> dicas = [.. cartoes.Select(c => c.Atr(c.TooltipText)).Where(Idioma.Tradutor.ParecePortugues)];
		Checa($"as dicas dos cartoes da Strength of Mind (o resumo do que cada skill da) em ingles ({cartoes.Count} cartoes)",
			  cartoes.Count > 5 && dicas.Count == 0, Resumo(dicas));
		List<string> naPagina = Sobras(pg);
		Nota($"  (so de olho) o que mais sobra em portugues na pagina da arvore: {naPagina.Count}" + (naPagina.Count > 0 ? " -- " + Resumo(naPagina) : ""));

		await Clicar(abrirFicha);
		await Quadros(3);
		PanelContainer? ficha = menu.FichaDeTeste;
		Checa("o cartao abre a FICHA da Basic Ki Awareness", ficha != null);
		if (ficha == null) return;
		List<string> vistos = [.. Todos(ficha).OfType<Label>().Where(l => l.IsVisibleInTree()).Select(l => l.Atr(l.Text))];
		Checa("...e ela diz em ingles o que cada NIVEL da: '• every 5 levels: Ki awareness +1', '• level 10: new skills: Study Other, Focus Skill'",
			  vistos.Contains("• every 5 levels: Ki awareness +1") && vistos.Contains("• level 10: new skills: Study Other, Focus Skill"),
			  string.Join(" | ", vistos.Where(v => v.StartsWith("• ", StringComparison.Ordinal))));
		Checa("...como sobe ('... meditating before level 10 (×2), otherwise (×1).') e a soma no topo ('at level 100, all told: Ki awareness +20, ...')",
			  vistos.Any(v => v.Contains("Gains experience: studying someone (×2); meditating before level 10 (×2), otherwise (×1).", StringComparison.Ordinal))
			  && vistos.Any(v => v.StartsWith("at level 100, all told: Ki awareness +20", StringComparison.Ordinal)),
			  string.Join(" | ", vistos.Where(v => v.StartsWith("Max level", StringComparison.Ordinal) || v.StartsWith("at level", StringComparison.Ordinal))));
		ChecaSemSobras("a ficha inteira em ingles (descricao, como sobe, cada nivel, a soma no topo, o motivo e o botao)", ficha);
		await Foto("ficha-en");

		// (a regua enxerga) a MESMA ficha, com o jogo em portugues
		Idioma.Aplicar(Idioma.Portugues);
		await Quadros(3);
		int emPortugues = Sobras(ficha).Count;
		Idioma.Aplicar(Idioma.Ingles);
		await Quadros(3);
		Checa("(a regua enxerga) a mesma ficha com o jogo em portugues tem portugues na varredura", emPortugues >= 5, $"{emPortugues} textos");
		if (Botao(ficha, "Fechar") is { } fechar) await Clicar(fechar);
	}

	/// <summary>O cartao (`meta cartao`) deste tipo que satisfaz <paramref name="qual"/>.</summary>
	private static PanelContainer? Cartao(Node raiz, string tipo, Func<PanelContainer, bool> qual) =>
		Todos(raiz).OfType<PanelContainer>().FirstOrDefault(c => !c.IsQueuedForDeletion() && c.HasMeta("cartao")
															   && c.GetMeta("cartao").AsString() == tipo && qual(c));

	/// <summary>Ate quando a cena do SSJ3 roda no robo: o "AINDA MAIS ALEM!" dos 30 s. Dai pra frente ela e so o grito.</summary>
	private const double FimDaCenaNoRobo = 30.5;

	/// <summary>
	/// A CINEMATICA DO SSJ3 EM INGLES -- o dono, 2026-10-23: *"e tb a cinematica do ssj3"*. E a unica cena falada do jogo (sete baloes e
	/// nove narracoes em 140 s), e nenhuma das metades chegava em ingles: o BALAO recebia a fala crua (ele desenha a mao, e esta fala nasce
	/// no cliente, sem passar pelo `S2C.Chat` que traduz as outras) e a NARRACAO ia ao chat com o "* " colado, e a borda do tradutor
	/// tirava o ponto que a chave do dicionario tem.
	///
	/// A cena roda no MEU corpo pelo tocador de producao (`Transformacao.Rodar`, o mesmo do pacote de forma), com o relogio dela nas
	/// maos do robo (`SetProcess(false)` e um `_Process` por beat que fala, ate os 30 s: esperar os 140 s de verdade seria a bancada
	/// inteira), e um segundo de tela entre um beat e outro, pro balao cumprir o piso de leitura. O robo le o balao
	/// (`BalaoDeFala.TextoDeTeste`) e o chat (`Chat.LinhasDeTeste`). Contra-exemplos, cada um num beat que o tradutor ainda nao viu (ele
	/// lembra o que ja traduziu): o balao com a fala crua (`Transformacao.FalaCruNoBalaoDeTeste`, no "E PARA IR...") e a borda que come o
	/// ponto (`Tradutor.BordaComeAPontuacaoDeTeste`, na narracao dos 23 s).
	/// </summary>
	private async System.Threading.Tasks.Task ACinematicaDoSsj3()
	{
		Nota("--- 3b. a cinematica do SSJ3 em ingles: o balao e a narracao ---");
		if (GetTree().Root.FindChild("LocalPlayer", true, false) is not Node2D corpo || corpo.GetNodeOrNull<BalaoDeFala>("Balao") is not { } balao
			|| Jandirus.Core.Forms.Catalogo.Def("ssj3") is not { } def)
		{
			Checa("(montagem) o corpo local, com o balao, e a forma ssj3 no catalogo", false);
			return;
		}
		Cinematica cena = Cinematicas.Ssj3;
		Beat[] comTexto = [.. cena.Beats.Where(b => b.Em <= FimDaCenaNoRobo && (b.Fala.Length > 0 || b.Narra.Length > 0))];
		Beat? cruNoBalao = comTexto.Where(b => b.Fala.Length > 0 && b.Narra.Length == 0).Skip(4).Cast<Beat?>().FirstOrDefault();
		Beat? bordaQueCome = comTexto.Where(b => b.Narra.Length > 0).Skip(1).Cast<Beat?>().FirstOrDefault();
		Checa("(montagem) a cena tem, ate os 30 s, as falas e as narracoes que o robo confere (e um beat de cada pra cada defeito)",
			  comTexto.Count(b => b.Fala.Length > 0) >= 6 && comTexto.Count(b => b.Narra.Length > 0) >= 3 && cruNoBalao != null && bordaQueCome != null,
			  $"{comTexto.Length} beats com texto");
		if (cruNoBalao == null || bordaQueCome == null) return;
		await Segundos(1.2);   // o balao do chat de antes (a fala digitada) cumpre o piso e nao segura a primeira fala da cena na fila

		Transformacao t = Transformacao.Rodar(corpo.GetParent(), corpo, def, cena, souEu: true);
		t.SetProcess(false);
		double relogio = 0;
		int nFoto = 0;
		var baloesPt = new List<string>();
		var chatPt = new List<string>();
		int baloes = 0, narracoes = 0;
		string pegouBalao = "(nao rodou)", pegouBorda = "(nao rodou)";
		bool balaoCruPegou = false, bordaPegou = false;
		try
		{
			foreach (Beat b in comTexto)
			{
				bool cru = b.Equals(cruNoBalao.Value), come = b.Equals(bordaQueCome.Value);
				Transformacao.FalaCruNoBalaoDeTeste = cru;
				Jandirus.Core.Lingua.Tradutor.BordaComeAPontuacaoDeTeste = come;
				int antes = Chat.LinhasDeTeste().Count;
				t._Process(b.Em + 0.01 - relogio);
				relogio = b.Em + 0.01;
				List<string> novas = [.. Chat.LinhasDeTeste().Skip(antes).Select(l => l.Texto)];

				if (b.Fala.Length > 0)
				{
					string en = Comeco(Idioma.Tradutor.Traduzir(b.Fala)), pt = Comeco(b.Fala);
					// o balao chegou a ESTA fala (numa lingua ou na outra): sem isto o defeito "pegaria" so por o balao ainda estar na anterior
					bool chegou = await Ate(() => balao.TextoDeTeste.StartsWith(en, StringComparison.Ordinal) || balao.TextoDeTeste.StartsWith(pt, StringComparison.Ordinal), 3.0);
					bool emIngles = chegou && balao.Visible && balao.TextoDeTeste.StartsWith(en, StringComparison.Ordinal) && (en == pt || !balao.TextoDeTeste.StartsWith(pt, StringComparison.Ordinal));
					string minha = novas.FirstOrDefault(l => !l.StartsWith("* ", StringComparison.Ordinal)) ?? "(nenhuma linha)";
					if (cru)
					{
						balaoCruPegou = chegou && !emIngles;
						pegouBalao = $"balao: '{balao.TextoDeTeste}'";
					}
					else
					{
						baloes++;
						if (!emIngles) baloesPt.Add($"{b.Em:0.#}s balao '{balao.TextoDeTeste}' (esperava comecar com '{en}')");
					}
					if (Idioma.Tradutor.ParecePortugues(minha)) chatPt.Add($"{b.Em:0.#}s chat '{minha}'");
				}
				if (b.Narra.Length > 0)
				{
					string linha = novas.FirstOrDefault(l => l.StartsWith("* ", StringComparison.Ordinal)) ?? "(nenhuma narracao no chat)";
					bool emIngles = linha.StartsWith("* ", StringComparison.Ordinal) && !Idioma.Tradutor.ParecePortugues(linha);
					if (come)
					{
						bordaPegou = linha.StartsWith("* ", StringComparison.Ordinal) && !emIngles;
						pegouBorda = $"chat: '{linha}'";
					}
					else
					{
						narracoes++;
						if (!emIngles) chatPt.Add($"{b.Em:0.#}s narracao '{linha}'");
					}
				}
				Transformacao.FalaCruNoBalaoDeTeste = false;
				Jandirus.Core.Lingua.Tradutor.BordaComeAPontuacaoDeTeste = false;

				// as fotos: a primeira fala, a primeira narracao e o "AINDA MAIS ALEM!" do fim
				if (nFoto == 0 && b.Fala.Length > 0 && !cru) { await Foto("cena-ssj3-fala"); nFoto++; }
				else if (nFoto == 1 && b.Narra.Length > 0 && !come) { await Foto("cena-ssj3-narracao"); nFoto++; }
				else if (b.Equals(comTexto[^1])) { await Foto("cena-ssj3-alem"); nFoto++; }
				await Segundos(1.0);   // o piso de leitura do balao (`BalaoDeFala.PisoDeLeitura`): a proxima fala entra na hora, e nao na fila
			}
		}
		finally
		{
			Transformacao.FalaCruNoBalaoDeTeste = false;
			Jandirus.Core.Lingua.Tradutor.BordaComeAPontuacaoDeTeste = false;
			if (IsInstanceValid(t)) t.Free();
		}
		Checa($"os baloes da cena do SSJ3 sairam em ingles ({baloes} falas ate os 30 s, a do 'AINDA MAIS ALEM!' inclusa)", baloes >= 5 && baloesPt.Count == 0,
			  string.Join(" | ", baloesPt));
		Checa($"...e o chat dela tambem: a minha linha ('You: ...') e as narracoes ('* ...', {narracoes} delas)", narracoes >= 2 && chatPt.Count == 0,
			  string.Join(" | ", chatPt));
		Injeta("o balao com a fala crua (o jogo de antes): ele mostra o portugues e a mesma regua reprova", balaoCruPegou, pegouBalao);
		Injeta("a borda que come o ponto da narracao (o jogo de antes): o chat mostra o portugues e a mesma regua reprova", bordaPegou, pegouBorda);
	}

	/// <summary>O comeco de uma frase, pra comparar com o balao: ele quebra em ate tres linhas e corta o resto com reticencia.</summary>
	private static string Comeco(string frase) => frase[..Math.Min(18, frase.Length)];

	// =====================================================================
	// O PEDIDO 303: O QUE AINDA SAIA EM PORTUGUES
	// =====================================================================
	/// <summary>
	/// (2026-12-06, o pedido 303) O QUE AINDA SAIA EM PORTUGUES NO JOGO EM INGLES. O dono: *"Tem varios textos q mesmo botando o jogo em
	/// ingles ainda fica em portugues, tipo quando um boss aparece q o jogo fala "vegeta em earth" e tb em view session, cor de pele na
	/// criacao do personagem entre outros"*, com a foto do "[E] Rocha de minerio".
	///
	/// DOIS JEITOS DE CONSERTO, e uma regua pra cada um. A FRASE COMPOSTA NO CODIGO ("em {0}", "[E] {0}", "{0} e {1}", "ha {0} h",
	/// "{0}o de {1}") nao tem letra fixa que o tradutor ancore: ela passou a nascer inteira na lingua de quem joga, numa funcao pequena,
	/// e a regua (R303a a R303e, R303q e R303x; a R303w com o jogo em portugues) chama a funcao de producao com valores fixos e confere a frase inteira.
	/// A LINHA QUE FALTAVA NO DICIONARIO tem a regua dela (R303g a R303r): a frase como a tela a compoe passa pelo tradutor. O ingles
	/// esperado esta escrito por extenso, e quem prova que cada regua reprova sao os mutantes do ciclo (`mutantes_303_cliente.py`).
	///
	/// E AS TELAS DO DONO, com o jogo em ingles: a pergunta do bebe de producao (R303c), a dica ao lado de uma rocha (R303t, foto), a
	/// chegada de um chefe (R303u, foto), o View Session no chat (R303v, foto), a aba Alunos plantada (R303f) e a criacao com os tons
	/// de pele (R303s, foto).
	/// </summary>
	private async System.Threading.Tasks.Task OPedido303(MenuJogo menu, GameClient cli, Jandirus.Server.GameServer srv)
	{
		Nota("--- 3c. o pedido 303: as frases que nasciam compostas, as linhas novas do dicionario e as telas do dono ---");
		Checa("(montagem) o pedido 303 corre com o jogo em ingles", Idioma.EmIngles);
		AsContasDoPedido303();
		await AsContasEmPortugues303();
		await OsPaisDoBebe303();
		await ADicaDaRocha303(cli, srv);
		await AChegadaDoChefe303(cli, srv);
		await OViewSession303(cli);
		await AAbaDeAlunos303(menu, cli, srv);
		await ACriacaoComOsTonsDePele303();
	}

	/// <summary>(2026-12-06, o pedido 303) A conta das reguas de tela: a frase vista e a esperada, inteiras, e nada dela parece portugues.</summary>
	private static bool Bate303(string visto, string esperado) => visto == esperado && !Idioma.Tradutor.ParecePortugues(visto);

	/// <summary>
	/// (2026-12-06, o pedido 303) Uma regua de conta: cada caso (a frase vista e o ingles esperado, escrito por extenso) tem de ser igual.
	/// Quem prova que ela reprova e o mutante de cada linha (`pedido/303/cliente/mutantes_303_cliente.py`).
	/// </summary>
	private void Regua303(string oque, (string Visto, string Esperado)[] casos)
	{
		string[] erradas = [.. casos.Where(c => c.Visto != c.Esperado).Select(c => $"'{c.Visto}' (queria '{c.Esperado}')")];
		Checa(oque, erradas.Length == 0, erradas.Length > 0 ? string.Join(" | ", erradas) : string.Join(" | ", casos.Select(c => c.Visto)));
	}

	/// <summary>(2026-12-06, o pedido 303) As contas com o jogo em ingles: as funcoes de producao com valores fixos, e as frases da tela pelo tradutor.</summary>
	private void AsContasDoPedido303()
	{
		static (string, string) Pelo(string pt, string en) => (Idioma.T(pt), en);
		static (string, string) Dica(string pt, string en) => (MenuDeInteracao.TextoDaDica(pt), en);

		Regua303("R303a. **A LINHA DO LUGAR NA CHEGADA DO CHEFE SAI EM INGLES**: on no planeta, in no alem (`CenaDaChegada.LinhaDoLugar`)",
			[(CenaDaChegada.LinhaDoLugar("Terra"), "on Earth"), (CenaDaChegada.LinhaDoLugar("Namek"), "on Namek"),
			 (CenaDaChegada.LinhaDoLugar(Jandirus.Core.World.Alem.ZonaDoInferno), "in Hell")]);

		string rocha = Jandirus.Core.Economia.RochaDeMinerio.Nome;
		string esfera = Jandirus.Core.Magic.Esferas.NomeDaEsfera(4);
		string zeni = Jandirus.Core.Items.Chao.Nome(Jandirus.Core.Items.TipoDeLargado.Zeni, "", 500);
		Regua303("R303b. **A DICA DA TECLA E SAI EM INGLES**: a rocha da foto do dono e as vizinhas (`MenuDeInteracao.TextoDaDica`)",
			[Dica($"[E] {rocha}", "[E] Ore Rock"), Dica("[E] Console da Ponte", "[E] Bridge Console"), Dica("[E] Aqui jaz Goku", "[E] Here lies Goku"),
			 Dica("[E] Sua porta", "[E] Your door"), Dica("[E] Porta trancada", "[E] Locked door"), Dica("[E] corpo", "[E] body"),
			 Dica("[E] Observando a nave", "[E] Watching the ship"), Dica("[E] revistar Goku", "[E] search Goku"),
			 Dica($"[E] pegar a {esfera}", "[E] pick up the 4-Star Dragon Ball"), Dica("[E] pegar 3x Maçã", "[E] pick up 3x Apple"),
			 Dica($"[E] pegar {zeni}", "[E] pick up 500 zeni"), Dica("[E] revistar João", "[E] search João"),
			 Dica("[E] revistar Soldado Saiyajin", "[E] search Saiyan Soldier"), Dica("[E] corpo de João", "[E] João's body"),
			 Dica("[E] corpo de Soldado Saiyajin", "[E] Saiyan Soldier's body"), Dica("[E] Aqui jaz João", "[E] Here lies João")]);

		Regua303("R303d. **HA QUANTO TEMPO SAI EM INGLES**: os quatro degraus (`MenuJogo.HaQuantoTempo`)",
			[(MenuJogo.HaQuantoTempo(30), "just now"), (MenuJogo.HaQuantoTempo(300), "5 min ago"), (MenuJogo.HaQuantoTempo(7_200), "2 h ago"),
			 (MenuJogo.HaQuantoTempo(3 * 86_400), "3 days ago")]);

		Regua303("R303e. **A POSICAO ENTRE OS COLEGAS SAI EM INGLES**: com e sem empate (`MenuJogo.PosicaoNoRanking`)",
			[(MenuJogo.PosicaoNoRanking(1, 3, false), "#1 of 3"), (MenuJogo.PosicaoNoRanking(2, 4, true), "#2 of 4 · tie")]);

		Regua303("R303x. **O CONTADOR DE ALUNOS E O NIVEL DA LICAO SAEM EM INGLES**: (`MenuJogo.DeQuantos`)",
			[(MenuJogo.DeQuantos(4, Jandirus.Core.Skills.Discipulado.MaxAlunos), "4 of 5"), (MenuJogo.DeQuantos(2, 3), "2 of 3")]);

		Regua303("R303g. **A MIRA DO HUD SAI EM INGLES**: cabeca e bracos (linhas novas do dicionario)",
			[Pelo($"mira: {Protocol.ZonaDe(1)}", "aim: head"), Pelo($"mira: {Protocol.ZonaDe(4)}", "aim: arms")]);

		int nivelMax = Jandirus.Core.Tech.Drill.NivelMaximo;
		Regua303("R303h. **O PAINEL DA DRILL SAI EM INGLES**: o nivel com a taxa e o estoque (linhas novas do dicionario)",
			[Pelo($"Nível 2 de {nivelMax}: {Jandirus.Core.Tech.Drill.TaxaEmTexto(2)}", $"Level 2 of {nivelMax}: 200 resources per second"),
			 Pelo("Estoque: 120 de 4,320,000 (cheio em 2 h 13 min)", "Stock: 120 of 4,320,000 (full in 2 h 13 min)")]);

		var aluno = new Jandirus.Core.Skills.PessoaNoPainel("303a", "Gohan", "", false, 7_200, 12 * 86_400);
		var mestre = new Jandirus.Core.Skills.PessoaNoPainel("303m", "Bardock", "", true, 0, 9 * 86_400);
		Regua303("R303i. **OS TEXTOS DA ABA ALUNOS SAEM EM INGLES**: desde quando, tentativas e ensinada (`MenuJogo.QuemEDesdeQuando`)",
			[Pelo(MenuJogo.QuemEDesdeQuando(aluno, 0, "seu aluno"), "your student (joined 12 days ago)  ·  last seen 2 h ago"),
			 Pelo(MenuJogo.QuemEDesdeQuando(mestre, 0, "seu mestre"), "your master (joined 9 days ago)"),
			 Pelo($"você tentou 3 vezes  ·  a primeira {MenuJogo.HaQuantoTempo(2 * 86_400)}", "you tried 3 times  ·  first attempt 2 days ago"),
			 Pelo("você tentou 1 vez", "you tried once"), Pelo("ele tentou 3 vezes", "they tried 3 times"),
			 Pelo($"ele tentou 1 vez  ·  a primeira {MenuJogo.HaQuantoTempo(300)}", "they tried once  ·  first attempt 5 min ago"),
			 Pelo($"ensinada {MenuJogo.HaQuantoTempo(3 * 3_600)}", "taught 3 h ago")]);

		Regua303("R303j. **A CONTAGEM DE PEDIDOS DO DRAGAO SAI EM INGLES**: o relogio e o que resta (linhas novas do dicionario)",
			[Pelo("Pedidos restantes nesta invocação: 2 de 3  ·  o dragão espera mais 4:05", "Wishes left this summoning: 2 of 3  ·  the dragon waits another 4:05"),
			 Pelo("3 pedidos por invocação  ·  restam 1 nesta ativação", "3 wishes per summoning  ·  1 left this activation")]);

		Regua303("R303k. **O CLIMA FORCADO DA ABA MUNDO SAI EM INGLES**: (linha nova do dicionario)",
			[Pelo("chuva (50%) -- forçado", "rain (50%) -- forced")]);

		Regua303("R303l. **A TECNICA ENSINADA PELO MESTRE SAI EM INGLES**: a linha do titulo da tela de tecnicas (linha nova do dicionario)",
			[Pelo("Kamehameha  —  raio canalizado  ·  ensinada pelo seu mestre", "Kamehameha  —  channeled beam  ·  taught by your master")]);

		Regua303("R303m. **A FAIXA DO RADIO SAI EM INGLES**: transmitindo e ouvindo (`RadioOuvido.TextoDaFaixa`)",
			[Pelo(RadioOuvido.TextoDaFaixa(42, true, []), "RADIO 042  ·  transmitting"),
			 Pelo(RadioOuvido.TextoDaFaixa(42, false, ["Goku"]), "RADIO 042  ·  listening to Goku")]);

		Regua303("R303n. **A MAESTRIA DA TECNICA DA ABA FORMAS SAI EM INGLES**: o rotulo e a nota (linhas novas do dicionario)",
			[Pelo("Maestria da técnica", "Technique mastery"),
			 Pelo("A maestria da técnica cresce lutando com ela ligada -- três vezes mais rápido treinando com o mestre. "
				  + "Ela abre os degraus seguintes: 25%, 50%, 100%.",
				  "Technique mastery grows by fighting with it on -- three times faster when training with your master. "
				  + "It unlocks the next stages: 25%, 50%, 100%.")]);

		Regua303("R303o. **A LEGENDA DA SUPER ESFERA SAI EM INGLES**: uma e quatro estrelas, o dono cru (`SuperEsferaDesenhada.Legenda`)",
			[Pelo(SuperEsferaDesenhada.Legenda(4, "Lobo", false), "4 stars · Lobo's"), Pelo(SuperEsferaDesenhada.Legenda(1, "Lobo", false), "1 star · Lobo's")]);

		Regua303("R303p. **O NPC GERADO DO PAINEL DE ADMIN SAI EM INGLES**: (linha nova do dicionario)",
			[Pelo("Raditz   [gerado]", "Raditz   [generated]")]);

		Regua303("R303q. **O PRE-REQUISITO DO CARTAO DE SKILL SAI EM INGLES**: cada nome pelo dicionario (`MenuJogo.DepoisDe`)",
			[(MenuJogo.DepoisDe(["Ki Blast"]), "after Ki Blast"),
			 (MenuJogo.DepoisDe(["Aprendiz de Kaioshin", "Genkidama (aposentada)"]), "after Kaioshin Apprentice, Genkidama (retired)")]);

		Regua303("R303r. **A RESOLUCAO ESTICADA DAS OPCOES SAI EM INGLES**: a que cintila e a nitida (linha do dicionario com o ingles novo)",
			[Pelo("1280 x 720  (estica 1.5x, pode cintilar)", "1280 x 720  (stretched 1.5x, may shimmer)"),
			 Pelo("1920 x 1080  (estica 2x, nitida)", "1920 x 1080  (stretched 2x, sharp)")]);
	}

	/// <summary>(2026-12-06, o pedido 303) As mesmas funcoes com o jogo em PORTUGUES: as frases saem como antes.</summary>
	private async System.Threading.Tasks.Task AsContasEmPortugues303()
	{
		Idioma.Aplicar(Idioma.Portugues);
		await Quadros(2);
		List<string> mudaram;
		try { mudaram = FrasesDoPedido303QueMudaram(); }
		finally { Idioma.Aplicar(Idioma.Ingles); }
		await Quadros(2);
		Checa("R303w. **COM O JOGO EM PORTUGUES AS FRASES DO PEDIDO 303 SAO AS DE ANTES**: as oito frases consertadas no codigo",
			  mudaram.Count == 0, string.Join(" | ", mudaram));
		int emIngles = FrasesDoPedido303QueMudaram().Count;
		Injeta("contraprova do R303w: com o jogo em ingles a mesma conta acha as oito frases mudadas", emIngles == 8, $"{emIngles} mudadas");
	}

	/// <summary>(2026-12-06, o pedido 303) As oito frases com valores fixos, contra o portugues de antes: devolve as que sairam diferentes.</summary>
	private static List<string> FrasesDoPedido303QueMudaram()
	{
		Label pais = CharacterSelect.RotuloDosPais(new Jandirus.Core.Races.OfertaDeBebe(303, "Goku", "Chichi", "Saiyan", [], false));
		string doBebe = pais.Text;
		pais.Free();
		string rocha = $"[E] {Jandirus.Core.Economia.RochaDeMinerio.Nome}";
		(string Visto, string Antes)[] frases =
		[
			(CenaDaChegada.LinhaDoLugar("Terra"), "em Terra"),
			(MenuDeInteracao.TextoDaDica(rocha), rocha),
			(doBebe, "Goku e Chichi"),
			(MenuJogo.HaQuantoTempo(7_200), "há 2 h"),
			(MenuJogo.DesdeQuando("seu aluno", MenuJogo.HaQuantoTempo(12 * 86_400)), "seu aluno há 12 dias"),
			(MenuJogo.PosicaoNoRanking(2, 4, true), "2º de 4 · empate"),
			(MenuJogo.DeQuantos(2, 3), "2 de 3"),
			(MenuJogo.DepoisDe(["Ki Blast"]), "depois de Ki Blast"),
		];
		return [.. frases.Where(f => f.Visto != f.Antes).Select(f => $"'{f.Visto}' (antes '{f.Antes}')")];
	}

	/// <summary>(2026-12-06, o pedido 303) A pergunta do bebe de PRODUCAO (`CharacterSelect.PerguntarSeNasceDoBebe`), montada com uma oferta fixa.</summary>
	private async System.Threading.Tasks.Task OsPaisDoBebe303()
	{
		var tela = new CharacterSelect { Name = "SelecaoDaLingua303" };
		GetTree().Root.AddChild(tela);
		await Quadros(2);
		tela.PerguntarSeNasceDoBebe(0, new Jandirus.Core.Races.OfertaDeBebe(303, "Goku", "Chichi", "Saiyan", [], false));
		await Quadros(2);
		Label? pais = tela.FindChildren("*", "Label", true, false).OfType<Label>().FirstOrDefault(l => l.Text.StartsWith("Goku ", StringComparison.Ordinal));
		string visto = pais?.Text ?? "";
		bool crua = pais?.AutoTranslateMode == Node.AutoTranslateModeEnum.Disabled;
		Checa("R303c. **OS PAIS DO BEBE NA PERGUNTA SAEM EM INGLES**: a caixa de producao, com o rotulo que nao se traduz de novo",
			  Bate303(visto, "Goku and Chichi") && crua, $"'{visto}'; rotulo {(pais == null ? "nenhum" : crua ? "sem traducao automatica" : "COM traducao automatica")}");
		tela.QueueFree();
		await Quadros(2);
	}

	/// <summary>(2026-12-06, o pedido 303) A FOTO (b): uma rocha de minerio posta ao lado do corpo, pelo caminho de producao, e a dica do pe da tela.</summary>
	private async System.Threading.Tasks.Task ADicaDaRocha303(GameClient cli, Jandirus.Server.GameServer srv)
	{
		Nota("--- 3d. a foto (b): a dica da tecla E ao lado de uma rocha de minerio ---");
		await Ate(() => !Transformacao.InterfaceForaDaTela, 10);
		if (World.Instancia?.PosicaoDesenhadaDe(cli.LocalId) is not { } eu || MenuDeInteracao.Instancia is not { } teclaE)
		{
			Checa("(montagem) o corpo local e o menu da tecla E, pra foto da rocha", false);
			return;
		}
		(int cx, int cy) = Jandirus.Core.World.CelulaInterna.CelulaDoCorpo(new Jandirus.Core.World.Vec2(eu.X, eu.Y));
		(int X, int Y) celula = (cx + 1, cy);
		bool posta = srv.PorRochaDeTeste(cli.Zone, celula.X, celula.Y);
		string esperada = $"[E] {Idioma.T(Jandirus.Core.Economia.RochaDeMinerio.Nome)}";
		await Ate(() => cli.Rochas.Contains(celula) && teclaE.DicaNaTela == esperada, 4);
		await Segundos(0.4);
		string dica = teclaE.DicaNaTela;
		Label? rotulo = teclaE.FindChildren("*", "Label", true, false).OfType<Label>().FirstOrDefault(l => l.IsVisibleInTree() && l.Text == dica);
		bool crua = rotulo?.AutoTranslateMode == Node.AutoTranslateModeEnum.Disabled;
		await Foto("rocha-dica-en");
		Checa("R303t. **A DICA DA TECLA E AO LADO DA ROCHA DE MINERIO SAI EM INGLES**: a foto do dono, com o rotulo que nao se traduz de novo",
			  posta && esperada == "[E] Ore Rock" && Bate303(dica, esperada) && crua,
			  $"rocha posta {posta}; dica '{dica}'; rotulo {(rotulo == null ? "nenhum" : crua ? "sem traducao automatica" : "COM traducao automatica")}");
		srv.TirarRochaDeTeste(cli.Zone, celula.X, celula.Y);
		await Ate(() => !cli.Rochas.Contains(celula), 3);
	}

	/// <summary>(2026-12-06, o pedido 303) A frase da chegada do Raditz (`npcs.json`, `anuncioDaChegada`): a que a cena da foto (c) mostra embaixo do lugar.</summary>
	private const string FraseDeChegada303 = "Uma space pod cai na Terra e abre uma cratera! "
		+ "De dentro sai RADITZ, um guerreiro Saiyajin -- e ele procura quem tem poder.";

	/// <summary>(2026-12-06, o pedido 303) A FOTO (c): a cena da chegada pelo anuncio de producao, com o proprio corpo no papel do chefe, na Terra.</summary>
	private async System.Threading.Tasks.Task AChegadaDoChefe303(GameClient cli, Jandirus.Server.GameServer srv)
	{
		Nota("--- 3e. a foto (c): a cena da chegada de um chefe, com a linha do lugar ---");
		int antes = CenaDaChegada.CenasDeTeste;
		string planeta = srv.ChegadaDoChefeDeTeste(cli.LocalId, "Earth", FraseDeChegada303);
		bool chegou = planeta.Length > 0 && await Ate(() => CenaDaChegada.CenasDeTeste > antes && CenaDaChegada.NaTelaDeTeste != null, 5);
		await Segundos(1.5);
		CenaDaChegada? cena = CenaDaChegada.NaTelaDeTeste;
		bool naTela = cena != null && IsInstanceValid(cena);
		string onde = naTela ? cena!.OndeDeTeste : "";
		Label? rotulo = naTela ? cena!.FindChildren("*", "Label", true, false).OfType<Label>().FirstOrDefault(l => l.Text == onde) : null;
		bool crua = rotulo?.AutoTranslateMode == Node.AutoTranslateModeEnum.Disabled;
		// (2026-12-06, o pedido 303) o ingles esperado por extenso: a Terra de catalogo e "on Earth"; batizada, "on" e o nome que ela ganhou
		string esperado = planeta == "Terra" ? "on Earth" : $"on {planeta}";
		await Foto("chegada-chefe-en");
		Checa("R303u. **A CENA DA CHEGADA DO CHEFE DIZ O LUGAR EM INGLES**: o 'vegeta em earth' do dono, com o rotulo que nao se traduz de novo",
			  chegou && Bate303(onde, esperado) && crua,
			  $"'{onde}' (queria '{esperado}'); rotulo {(rotulo == null ? "nenhum" : crua ? "sem traducao automatica" : "COM traducao automatica")}");
		await Ate(() => CenaDaChegada.NaTelaDeTeste == null, 10);
	}

	/// <summary>(2026-12-06, o pedido 303) A FOTO (d): o "Training Session" e o "View Session" pelos verbos de producao, e as linhas que chegam ao chat.</summary>
	private async System.Threading.Tasks.Task OViewSession303(GameClient cli)
	{
		Nota("--- 3f. a foto (d): o Training Session e o View Session no chat ---");
		await Segundos(0.6);
		List<(Protocol.Fala Canal, string Texto)> linhas = await Ouvir(() => cli.SendVerbo("sessao_nova"), 1, 5);
		await Segundos(1.2);
		linhas.AddRange(await Ouvir(() => cli.SendVerbo("sessao_ver"), 1, 5));
		List<string> doSistema = [.. linhas.Where(l => l.Canal == Protocol.Fala.Sistema).Select(l => l.Texto)];
		List<string> emPortugues = [.. doSistema.Where(Idioma.Tradutor.ParecePortugues)];
		await Foto("view-session-en");
		Checa("R303v. **O VIEW SESSION CHEGA AO CHAT EM INGLES**: a linha do comeco da sessao e a do View Session, nenhuma em portugues",
			  doSistema.Count >= 2 && emPortugues.Count == 0, $"{doSistema.Count} linhas: {string.Join(" | ", doSistema)}");
	}

	/// <summary>
	/// (2026-12-06, o pedido 303) A ABA ALUNOS DE VERDADE: o palco das duas partes (`PlantarAlunosDeTeste` e `PlantarMestreDeTeste`, os do robo `--diagalunos`), e a
	/// pagina como o Godot a desenha. E onde o contador, a pilula da posicao entre os colegas e o tempo aparecem juntos.
	/// </summary>
	private async System.Threading.Tasks.Task AAbaDeAlunos303(MenuJogo menu, GameClient cli, Jandirus.Server.GameServer srv)
	{
		Nota("--- 3g. a aba Alunos de verdade: o contador, a posicao entre os colegas e o tempo ---");
		srv.RecolherDiscipuladoDeTeste();
		await Segundos(0.5);
		bool plantou = srv.PlantarAlunosDeTeste(cli.LocalId) && srv.PlantarMestreDeTeste(cli.LocalId);
		await Ate(() => (cli.Fatos & Jandirus.Core.Verbos.Fatos.TemMestre) != 0 && (cli.Fatos & Jandirus.Core.Verbos.Fatos.TemAluno) != 0, 6);
		menu.Abrir();
		await Quadros(3);
		menu.IrPara(MenuJogo.AbaDeAlunos);
		await Ate(() => cli.MestreEAlunos is { Mestre: not null, Alunos.Count: 4 }, 6);
		await Segundos(1.0);
		List<string> vistos = menu.PaginaDeTeste(MenuJogo.AbaDeAlunos) is { } pg ? Desenhados(pg) : [];
		List<string> faltas = FaltasDaAbaDeAlunos303(vistos);
		foreach (string s in vistos.Where(Idioma.Tradutor.ParecePortugues).Distinct()) Nota("    (fora do pedido 303) ainda em portugues na aba: " + s);
		Checa("R303f. **A ABA ALUNOS DE VERDADE ESTA EM INGLES**: o contador, o nivel da licao, a pilula da posicao, o desde quando e as datas",
			  plantou && faltas.Count == 0, faltas.Count > 0 ? string.Join(" | ", faltas) : $"{vistos.Count} textos na pagina");
		menu.Fechar();
		await Quadros(3);
		srv.RecolherDiscipuladoDeTeste();
		await Segundos(0.5);
	}

	/// <summary>(2026-12-06, o pedido 303) O que falta (e o que sobrou em portugues) na aba Alunos, so nas frases consertadas.</summary>
	private static List<string> FaltasDaAbaDeAlunos303(List<string> vistos)
	{
		int maxAlunos = Jandirus.Core.Skills.Discipulado.MaxAlunos;
		var faltas = new List<string>();
		void Tem(string oque, Func<string, bool> como)
		{
			if (!vistos.Any(como)) faltas.Add("falta " + oque);
		}
		Tem($"o contador '4 of {maxAlunos}'", t => t == $"4 of {maxAlunos}");
		Tem("o nivel de uma licao 'N of M'", t => t != $"4 of {maxAlunos}" && System.Text.RegularExpressions.Regex.IsMatch(t, "^[0-9]+ of [0-9]+$"));
		Tem("a pilula '#N of M'", t => t.StartsWith('#') && t.Contains(" of ", StringComparison.Ordinal));
		Tem("'your student (joined ...)'", t => t.Contains("your student (joined ", StringComparison.Ordinal));
		Tem("'your master (joined ...)'", t => t.Contains("your master (joined ", StringComparison.Ordinal));
		Tem("'first attempt ... ago'", t => t.Contains("first attempt ", StringComparison.Ordinal) && t.Contains(" ago", StringComparison.Ordinal));
		Tem("'taught ... ago'", t => t.Contains("taught ", StringComparison.Ordinal) && t.Contains(" ago", StringComparison.Ordinal));
		string[] antigas = ["º de", "há ", "seu aluno", "seu mestre", "tentou", "a primeira", "ensinada"];
		foreach (string t in vistos)
		{
			if (antigas.FirstOrDefault(x => t.Contains(x, StringComparison.Ordinal)) is { } velha) faltas.Add($"'{velha}' em '{t}'");
			else if (System.Text.RegularExpressions.Regex.IsMatch(t, "[0-9]+ de [0-9]+")) faltas.Add($"'N de M' em '{t}'");
		}
		return faltas;
	}

	/// <summary>(2026-12-06, o pedido 303) O texto de cada controle visivel como o Godot o desenha (`Atr` quando o controle se traduz sozinho).</summary>
	private static List<string> Desenhados(Node raiz) =>
		[.. Todos(raiz).OfType<Control>().Where(c => c.IsVisibleInTree() && !c.IsQueuedForDeletion())
			.SelectMany(c => TextosDe(c).Where(t => t.Length > 0).Select(t => c.CanAutoTranslate() ? c.Atr(t) : t))];

	/// <summary>
	/// (2026-12-06, o pedido 303) A FOTO (a): a criacao de personagem de producao (`CreationScreen`), reaberta pro Humano e levada ate a etapa da aparencia -- a dos
	/// tons de pele. A interface do mundo e apagada pra foto, como no robo dos corpos de raca (`RoboDosCorposDeRaca`).
	/// </summary>
	private async System.Threading.Tasks.Task ACriacaoComOsTonsDePele303()
	{
		Nota("--- 3h. a foto (a): a criacao de personagem, com os tons de pele ---");
		var tela = new CreationScreen { Name = "CriacaoDaLingua303" };
		AddChild(tela);
		await Quadros(2);
		tela.Reabrir("", "Human", "");
		await Quadros(2);
		for (int i = 0; i < 5 && tela.TituloDaEtapaDeTeste != "APARÊNCIA"; i++)
		{
			tela.FindChildren("*", nameof(Button), true, false).OfType<Button>()
				.FirstOrDefault(b => b.Text == "Avançar" && b.IsVisibleInTree() && !b.Disabled)?.EmitSignal(BaseButton.SignalName.Pressed);
			await Segundos(0.3);
		}
		List<CanvasLayer> apagadas = ApagarAInterfaceMenos303(tela);
		try
		{
			bool tons = Todos(tela).OfType<OptionButton>()
				.Any(o => o.IsVisibleInTree() && Enumerable.Range(0, o.ItemCount).Any(i => o.GetItemText(i) == "Pele clara"));
			List<string> sobras = Sobras(tela);
			await Segundos(0.5);
			await Foto("pele-criacao-en");
			Checa("R303s. **A CRIACAO DE PERSONAGEM COM OS TONS DE PELE ESTA INTEIRA EM INGLES**: a etapa da aparencia do Humano",
				  tela.TituloDaEtapaDeTeste == "APARÊNCIA" && tons && sobras.Count == 0,
				  $"etapa '{tela.TituloDaEtapaDeTeste}', tons {tons}; " + (sobras.Count > 0 ? Resumo(sobras) : "nada em portugues"));
			Idioma.Aplicar(Idioma.Portugues);
			await Quadros(3);
			int emPortugues = Sobras(tela).Count;
			Idioma.Aplicar(Idioma.Ingles);
			await Quadros(3);
			Injeta("contraprova do R303s: com o jogo em portugues a mesma varredura acha portugues na criacao", emPortugues > 0, $"{emPortugues} textos");
		}
		finally
		{
			foreach (CanvasLayer cl in apagadas)
				if (IsInstanceValid(cl)) cl.Visible = true;
		}
		tela.QueueFree();
		await Quadros(3);
	}

	/// <summary>(2026-12-06, o pedido 303) Apaga as `CanvasLayer` acesas menos <paramref name="fica"/> e devolve as que apagou.</summary>
	private List<CanvasLayer> ApagarAInterfaceMenos303(CanvasLayer fica)
	{
		var apagadas = new List<CanvasLayer>();
		foreach (CanvasLayer cl in Todos(GetTree().Root).OfType<CanvasLayer>())
			if (cl != fica && cl.Visible && !fica.IsAncestorOf(cl)) { cl.Visible = false; apagadas.Add(cl); }
		return apagadas;
	}

	// =====================================================================
	// O CHAT
	// =====================================================================
	/// <summary>Faz <paramref name="gesto"/> e devolve as linhas que chegaram ao chat depois dele (espera ate <paramref name="quantas"/>).</summary>
	private async System.Threading.Tasks.Task<List<(Protocol.Fala Canal, string Texto)>> Ouvir(Action gesto, int quantas, double prazo)
	{
		int antes = Chat.LinhasDeTeste().Count;
		gesto();
		await Ate(() => Chat.LinhasDeTeste().Count - antes >= quantas, prazo);
		await Quadros(2);
		return [.. Chat.LinhasDeTeste().Skip(antes)];
	}

	// =====================================================================
	// LER E APERTAR A TELA
	// =====================================================================
	private static IEnumerable<Node> Todos(Node raiz)
	{
		yield return raiz;
		foreach (Node f in raiz.GetChildren())
			foreach (Node n in Todos(f)) yield return n;
	}

	/// <summary>Um botao visivel pelo TEXTO (o de fonte, em portugues -- o `Text` nao muda com a lingua).</summary>
	private static Button? Botao(Node raiz, string texto) =>
		Todos(raiz).OfType<Button>().FirstOrDefault(b => b.IsVisibleInTree() && !b.IsQueuedForDeletion() && b.Text == texto);

	private static OptionButton? PrimeiroSeletor(Node raiz) => Todos(raiz).OfType<OptionButton>().FirstOrDefault(o => o.IsVisibleInTree());

	/// <summary>Escolhe o item <paramref name="i"/> como o mouse escolheria: o item fica selecionado e o sinal sai.</summary>
	private static void Escolher(OptionButton ob, int i)
	{
		ob.Select(i);
		ob.EmitSignal(OptionButton.SignalName.ItemSelected, (long)i);
	}

	private async System.Threading.Tasks.Task Clicar(Button b)
	{
		b.EmitSignal(BaseButton.SignalName.Pressed);
		await Quadros(3);
	}

	private async System.Threading.Tasks.Task Quadros(int n)
	{
		for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
	}

	private async System.Threading.Tasks.Task Segundos(double s)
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

	private async System.Threading.Tasks.Task Foto(string nome)
	{
		await Quadros(2);
		await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
		Image? img = GetViewport()?.GetTexture()?.GetImage();
		if (img == null || img.IsEmpty()) { Nota($"  --     sem foto pra {nome} (headless?)"); return; }
		string caminho = ProjectSettings.GlobalizePath($"user://lingua-{++_nFoto:00}-{nome}.png");
		img.SavePng(caminho);
		Nota("  foto   " + caminho);
	}

	private void Placar()
	{
		Nota("==================================================================");
		int total = _falha + _injFalha;
		Nota($"PLACAR: {_ok + _injOk} OK, {total} FALHA(S)   (contra-exemplos: {_injOk} pegaram, {_injFalha} passaram batido)");
		foreach (string r in _reprovadas) Nota("  reprovou: " + r);
		foreach (string r in _injPassou) Nota("  contra-exemplo que passou batido: " + r);
		Nota(total == 0 ? "===== TUDO OK =====" : $"===== {total} FALHA(S) =====");
	}
}
