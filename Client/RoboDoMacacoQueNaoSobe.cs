using Godot;
using Catalogo = Jandirus.Core.Forms.Catalogo;
using FormaOozaru = Jandirus.Core.Forms.FormaOozaru;
using Servidor = Jandirus.Server.GameServer;
using Tarefa = System.Threading.Tasks.Task;

namespace Jandirus.Client;

/// <summary>
/// O ROBO DO MACACO GIGANTE QUE NAO SE TRANSFORMA (`--diagferaescada`, 2026-12-06, o pedido 301), NA TELA. O dono: *"tem um bug com lssj ,
/// ao virar oozaru e virar ssj type c o personagem volta pra base e staca os buffs do oozaru com ssj type c, isso aconteceu com lendario
/// primal"*. Com janela e `--host`, um Saiyajin; o palco (`GameServer.FeraEscadaPalco.cs`) monta o Lendario Primal da bancada de servidor e
/// vira a fera pelo caminho de producao, e quem tenta subir e o que o robo APERTA -- o C duplo, pelo teclado de verdade -- com o servidor
/// conferido a cada passo e uma FOTO de cada um:
///
///   D1. FORA DO MACACO o C duplo sobe a escada: o Lendario Primal sai da base pro Type C dele -- foto `feraescada-1-fora-do-macaco-sobe`
///       (a contraprova: o corpo da foto de baixo tinha pra onde subir).
///   D2. DE MACACO GIGANTE o mesmo C duplo NAO sobe: a forma fica na base, a fera continua, os multiplicadores sao os de antes do gesto e
///       o chat diz o motivo -- foto `feraescada-2-de-macaco-nao-sobe`.
///
/// A foto de cima sai ao meio-dia; a de baixo, de noite: o palco poe a lua cheia no alto antes da fera (sem ela o macaco se desfaz). A hora
/// e a lua sao as do planeta do corpo (o berco do Saiyajin sai com a classe sorteada), e o mundo deste processo fica sem cadeia de sagas.
///
/// Com `--kiteste` (o Ki liberado): sem ele cada toque no C responde no chat que o corpo nao sabe reunir energia, por cima da frase medida.
/// E com o Ki abaixo do tanque cheio antes de cada gesto (o palco): o C e tambem a tecla de reunir energia, e no teto o primeiro toque ja
/// ultrapassa o tanque -- a sobrecarga machuca, e a foto saia com o corpo atordoado.
///
///     Godot --janela --resolution 1280x720 --host --rede 10882 --campoteste 8 --horateste 0.5 --semfauna --kiteste --diagferaescada
///           --raca Saiyan --conta bancada_dferaescada --nome Macaco
/// </summary>
public partial class RoboDoMacacoQueNaoSobe : Node
{
	/// <summary>O comeco da frase que a subida recusada diz (a frase inteira e do `FeraRecusaAForma`, no servidor).</summary>
	private const string FraseDaRecusa = "o macaco gigante não se transforma";

	private readonly List<string> _linhas = [];
	private readonly List<string> _falhas = [];
	private int _ok;

	private void Checa(string oque, bool passou, string detalhe = "")
	{
		_linhas.Add((passou ? "  OK    " : "  FALHA ") + oque + (detalhe.Length > 0 ? "   " + detalhe : ""));
		if (passou) _ok++;
		else _falhas.Add(oque);
	}

	private void Nota(string texto) => _linhas.Add("  --     " + texto);

	public override void _Ready() => _ = Rodar();

	private async Tarefa Rodar()
	{
		try { await Percurso(); }
		catch (Exception e) { Checa("o roteiro correu ate o fim sem excecao", false, $"{e.GetType().Name}: {e.Message}"); GD.Print(e.ToString()); }
		Fechar();
	}

	private async Tarefa Percurso()
	{
		bool pronto = await Ate(() => GameClient.Instance is { Connected: true, LocalId: > 0 } && Servidor.Instance != null
									  && World.Instancia != null && Chat.Instancia != null, 90);
		Checa("(montagem) em 90 s o cliente conectou, o servidor e deste processo e o chat nasceu", pronto);
		if (!pronto || GameClient.Instance is not { } cli || Servidor.Instance is not { } srv) return;
		await Segundos(1.5);
		GD.Print("[dferaescada] ===== O MACACO GIGANTE NAO SE TRANSFORMA, NA TELA (dono, 2026-12-06, o pedido 301) =====");

		int id = cli.LocalId;
		string classe = Jandirus.Core.Forms.Oozaru.ClasseLegendaryPrimal;
		bool montado = srv.PalcoFE_Montar(id) && await Ate(() => cli.Atributos.Classe == classe && NoCliente(cli) == Catalogo.IdBase, 8);
		Checa("(montagem) Saiyajin Lendario Primal na base e sem fera, com o Type C dele ja assumido: o servidor e o cliente concordam", montado,
			  $"[classe {cli.Atributos.Classe}, forma {NoCliente(cli)}, fera {cli.MeuOozaru}]");
		if (!montado) return;
		try
		{
			await D1_ForaDoMacaco(cli, srv);
			await D2_DeMacaco(cli, srv);
		}
		finally { srv.PalcoFE_ABase(id); }
	}

	// =====================================================================
	// D1) FORA DO MACACO O C DUPLO SOBE -- a contraprova da foto de baixo
	// =====================================================================
	private async Tarefa D1_ForaDoMacaco(GameClient cli, Servidor srv)
	{
		int id = cli.LocalId;
		srv.PalcoFE_KiDaFoto(id);
		await DuploC();
		bool subiu = await Ate(() =>
		{
			srv.PalcoFE_KiDaFoto(id);
			return srv.PalcoFE_Retrato(id).Forma != Catalogo.IdBase && NoCliente(cli) == srv.PalcoFE_Retrato(id).Forma;
		}, 6);
		var r = srv.PalcoFE_Retrato(id);
		Checa("D1a. (contraprova) **fora do macaco o C duplo (o teclado de verdade) sobe a escada**: o Lendario Primal sai da base, e o "
			  + "multiplicador da forma entra na ficha", subiu && r.Fera == FormaOozaru.Nao && r.Ssj > 1,
			  $"[servidor {r.Forma}, cliente {NoCliente(cli)}, ssjBuff x{r.Ssj:0.##}, giantFormbuff x{r.Gigante:0.##}]");
		// o brilho da transformacao instantanea some antes da foto, e ate la o palco segura o Ki: a forma cobra pontos de Ki por segundo
		await SegundosComOKi(srv, id, 2.0);
		var naFoto = srv.PalcoFE_Retrato(id);
		bool atordoado = Atordoado();
		Checa("(montagem) na hora da foto de cima o corpo continua na forma em que subiu, de pe e sem o aviso de atordoado no painel",
			  naFoto.Forma == r.Forma && naFoto.Fera == FormaOozaru.Nao && NoCliente(cli) == r.Forma && srv.PalcoFE_DePe(id) && !atordoado,
			  $"[servidor {Dito(naFoto)}, cliente {NoCliente(cli)}, de pe {srv.PalcoFE_DePe(id)}, atordoado {atordoado}]");
		await Fotografar("feraescada-1-fora-do-macaco-sobe");

		srv.PalcoFE_ABase(id);
		bool naBase = await Ate(() => NoCliente(cli) == Catalogo.IdBase, 5);
		Checa("(montagem) de volta a base, pro macaco entrar com a escada no chao", naBase, $"[cliente {NoCliente(cli)}]");
		await Segundos(0.4);
	}

	// =====================================================================
	// D2) DE MACACO GIGANTE O MESMO C DUPLO NAO SOBE, E O CHAT DIZ O MOTIVO
	// =====================================================================
	private async Tarefa D2_DeMacaco(GameClient cli, Servidor srv)
	{
		int id = cli.LocalId;
		srv.PalcoFE_VirarFera(id);
		bool macaco = await Ate(() => cli.MeuOozaru == FormaOozaru.Regular && srv.PalcoFE_Retrato(id).Fera == FormaOozaru.Regular, 8);
		// a cena da fera corre no relogio de verdade: enquanto ela dura o C e ignorado pelo portao do pedido 267, e nao e ele o medido aqui
		bool foraDaCena = await Ate(() => !srv.PalcoFE_EmCena(id), 20);
		await Segundos(1.5);
		var antes = srv.PalcoFE_Retrato(id);
		// o cliente desenha o macaco pela forma de rede da fera (a ficha lenta diz a fera no lugar do degrau): e ela que nao pode mudar
		string naTelaAntes = NoCliente(cli);
		bool atordoado = Atordoado();
		Checa("(montagem) o corpo virou macaco gigante pelo caminho de producao, com a escada na base, e continua macaco, de pe e sem o aviso "
			  + "de atordoado no painel, depois da cena da fera",
			  macaco && foraDaCena && antes.Fera == FormaOozaru.Regular && antes.Forma == Catalogo.IdBase && antes.Gigante > 1
			  && srv.PalcoFE_DePe(id) && !atordoado,
			  $"[cliente {cli.MeuOozaru}, na tela {naTelaAntes}; servidor {Dito(antes)}; fora da cena {foraDaCena}, de pe {srv.PalcoFE_DePe(id)}, "
			  + $"atordoado {atordoado}]");

		int marca = TextoDoChat().Length;
		srv.PalcoFE_KiDaFoto(id);
		await DuploC();
		bool disse = await Ate(() => NovoNoChat(marca).Contains(FraseDaRecusa, StringComparison.OrdinalIgnoreCase), 5);
		await Segundos(0.8);
		var depois = srv.PalcoFE_Retrato(id);
		Checa("D2a. **DE MACACO GIGANTE O C DUPLO (o teclado de verdade) NAO SOBE**: no servidor a forma fica na base, a fera continua e os "
			  + "multiplicadores sao os de antes do gesto; no cliente o corpo continua o macaco de antes do gesto",
			  depois == antes && depois.Fera == FormaOozaru.Regular && depois.Forma == Catalogo.IdBase
			  && cli.MeuOozaru == FormaOozaru.Regular && NoCliente(cli) == naTelaAntes,
			  $"[antes {Dito(antes)} | depois {Dito(depois)} | cliente {cli.MeuOozaru}, na tela {naTelaAntes} -> {NoCliente(cli)}]");
		string frase = PrimeiraCom(NovoNoChat(marca), FraseDaRecusa);
		Checa("D2b. **...E O CHAT DIZ O MOTIVO**: o macaco gigante nao se transforma, a fera precisa se desfazer primeiro", disse, $"[\"{frase}\"]");
		await Fotografar("feraescada-2-de-macaco-nao-sobe");
	}

	private static string Dito((string Forma, FormaOozaru Fera, double Ssj, double Gigante) r) =>
		$"forma {r.Forma}, fera {r.Fera}, ssjBuff x{r.Ssj:0.##}, giantFormbuff x{r.Gigante:0.##}";

	// =====================================================================
	// OS GESTOS
	// =====================================================================
	/// <summary>O C DUPLO pelo teclado: dois toques dentro da janela do duplo (`LocalPlayer.JanelaDoDuplo`, 1 s).</summary>
	private async Tarefa DuploC()
	{
		await Toque(Key.C);
		await Segundos(0.15);
		await Toque(Key.C);
		await Segundos(0.3);
	}

	/// <summary>TECLADO DE MENTIRA, eventos de verdade: as duas metades preenchidas, como na `--diagtecla` (`RoboDeTecla.Tecla`).</summary>
	private static void Tecla(Key k, bool apertada) =>
		Input.ParseInputEvent(new InputEventKey { Keycode = k, PhysicalKeycode = k, Pressed = apertada });

	/// <summary>UM TOQUE, com quadros no meio: o `LocalPlayer` le o C por `IsActionJustPressed` no `_Process`.</summary>
	private async Tarefa Toque(Key k)
	{
		Tecla(k, true);
		await Quadros(3);
		Tecla(k, false);
		await Quadros(2);
	}

	// =====================================================================
	// LER A TELA
	// =====================================================================
	private static string NoCliente(GameClient cli) => Catalogo.PorRede(cli.Atributos.FormaAtual)?.Id ?? "?";

	/// <summary>Se o painel esta dizendo "ATORDOADO" (`Hud.Avisos.cs`): o corpo que a sobrecarga do Ki derrubou sai assim na foto.</summary>
	private static bool Atordoado() => Hud.Instancia is { } hud && hud.AvisosDoCorpoDeTeste.Exists(a => a.Contains(Hud.AvisoDeAtordoado));

	private static string TextoDoChat() =>
		Chat.Instancia is { } c && Todos(c).OfType<RichTextLabel>().FirstOrDefault() is { } r ? r.GetParsedText() : "";

	private static string NovoNoChat(int marca)
	{
		string tudo = TextoDoChat();
		return tudo.Length > marca ? tudo[marca..] : "";
	}

	private static string PrimeiraCom(string texto, string termo) =>
		texto.Split('\n').Select(s => s.Trim()).FirstOrDefault(s => s.Contains(termo, StringComparison.OrdinalIgnoreCase)) ?? "(nada no chat)";

	/// <summary>A arvore inteira, SEM os nos que ja vao embora.</summary>
	private static IEnumerable<Node> Todos(Node raiz)
	{
		foreach (Node f in raiz.GetChildren())
		{
			if (f.IsQueuedForDeletion()) continue;
			yield return f;
			foreach (Node n in Todos(f)) yield return n;
		}
	}

	// =====================================================================
	// A FOTO E O RELOGIO
	// =====================================================================
	private async Tarefa Fotografar(string nome)
	{
		await Quadros(3);
		await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
		Image? img = GetViewport()?.GetTexture()?.GetImage();
		if (img == null || img.IsEmpty()) { Nota($"sem foto `{nome}` (headless nao renderiza)"); return; }
		string caminho = ProjectSettings.GlobalizePath($"user://{nome}.png");
		img.SavePng(caminho);
		Nota("foto salva em " + caminho);
	}

	private static double Agora => Time.GetTicksMsec() / 1000.0;

	private async Tarefa Quadros(int n)
	{
		for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
	}

	private async Tarefa Segundos(double s)
	{
		double fim = Agora + s;
		while (Agora < fim) await Quadros(1);
	}

	/// <summary>A ESPERA COM O KI SEGURO: a cada quadro o palco devolve o Ki da foto (`PalcoFE_KiDaFoto`), e a forma nao se desfaz por falta dele.</summary>
	private async Tarefa SegundosComOKi(Servidor srv, int id, double s)
	{
		double fim = Agora + s;
		while (Agora < fim)
		{
			srv.PalcoFE_KiDaFoto(id);
			await Quadros(1);
		}
	}

	private async System.Threading.Tasks.Task<bool> Ate(Func<bool> cond, double segundos)
	{
		double fim = Agora + segundos;
		while (Agora < fim)
		{
			if (cond()) return true;
			await Quadros(1);
		}
		return cond();
	}

	private void Fechar()
	{
		foreach (string l in _linhas) GD.Print("[dferaescada] " + l);
		GD.Print($"[dferaescada] PLACAR: {_ok} OK, {_falhas.Count} FALHA(S)");
		GD.Print(_falhas.Count == 0 ? "[dferaescada] ===== TUDO OK =====" : $"[dferaescada] ===== {_falhas.Count} FALHA(S) =====");
		foreach (string f in _falhas) GD.Print("[dferaescada]   - " + f);
		GetTree().Quit(_falhas.Count == 0 ? 0 : 1);
	}
}
