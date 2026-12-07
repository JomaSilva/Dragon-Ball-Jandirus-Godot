using Godot;
using Jandirus.Core.World;
using Jandirus.Net;
using Tarefa = System.Threading.Tasks.Task;

namespace Jandirus.Client;

/// <summary>
/// AS FOTOS DOS PEDIDOS 212 E 213 (`--diagipecustos`, 2026-11-01) -- o dono: *"N esqueça de tirar foto de tudo pra revisao"*. Com janela e com
/// `--host` (o palco e `GameServer.FotoDoIpEDosCustos.cs`):
///   I1. o pedido 212 (*"N permita personagens de mesmo ip usarem revive , potential unlock ou qualquer coisa no outro"*): um irmao de
///       conexao colado no jogador; a cura, a fusao e o revive nele saem RECUSADOS, com a frase no chat -- foto `ipecustos-1-mesmo-ip-recusado`;
///   C1. o pedido 213 (*"faça custo de reviver, custo de visitar mundo dos vivos morto etc ser uma config de adm do server"*): os custos mudados
///       pelo verb da aba Admin, e o cartao "Custos do Outro Mundo" da aba Admin com os numeros novos -- foto `ipecustos-2-aba-admin-custos`;
///   C2. ...e a mesa do Enma escrevendo o preco novo no botao -- foto `ipecustos-3-mesa-do-enma`;
///   C3. o pedido 299 (*"mude q a config padrao do tempo q vc pode visitar um planeta como morto seja 1 dia (24 mins)"*): com os custos
///       de volta ao padrao, a mesa oferece o passe de "1 dia", no singular -- foto `ipecustos-4-mesa-do-enma-padrao`;
///   G1. o pedido 300 (*"adicione a opcao do adm pode mudar tb o valor do corte (vai ter como ele escolher a % dos ganhos ate derrota de
///       vegeta, o padrao sendo 1%)"*): o cartao "Ganhos ate a derrota do Vegeta" da aba Admin pergunta o numero sozinho e mostra o do servidor;
///   G2. ...com a aba aberta, o verb dela muda o numero, e o cartao se redesenha com o novo -- foto `ipecustos-5-aba-admin-ganho-da-saga`;
///   G3. ...e a resposta que chega com o menu FECHADO e e coberta pela lista das sagas antes de a aba abrir nao se perde: o cartao a mostra.
/// No fim o `servidor.json` desta maquina volta ao que era.
///
///     Godot --path . --host --rede 12846 --horateste 0.5 --semfauna --diagipecustos --raca Human --conta bancada_ipecustos --nome Fotografo
/// </summary>
public partial class RoboDoIpEDosCustos : Node
{
	private readonly List<string> _linhas = [];
	private readonly List<string> _falhas = [];
	private readonly List<string> _ditas = [];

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

	private void Ouvir(Protocol.Fala canal, string quem, string texto) => _ditas.Add(texto);
	private int Ditas(string trecho) => _ditas.Count(t => t.Contains(trecho, StringComparison.Ordinal));

	private async Tarefa Percurso()
	{
		bool pronto = await Ate(() => C is { Connected: true, LocalId: > 0 } && World.Instancia != null && S != null
										 && MenuDeInteracao.Instancia != null && MenuJogo.Instancia != null, 60);
		Conferir(pronto, "em 60 s o cliente conectou, o mundo nasceu, e o servidor esta neste processo");
		if (!pronto || C is not { } cli || S is not { } srv || MenuDeInteracao.Instancia is not { } e || MenuJogo.Instancia is not { } menu) return;
		int eu = cli.LocalId;
		// (2026-12-06, o pedido 300) o `servidor.json` desta maquina como estava: os custos e os ganhos ate a derrota do Vegeta mudam pelo verb da
		// aba (que grava o arquivo), e ele volta no fim
		string? arquivoDoServidor = srv.PalcoIP_ArquivoDoServidor();
		await Segundos(1.5);
		GD.Print("[dipecustos] ===== AS FOTOS DO MESMO IP E DOS CUSTOS DO OUTRO MUNDO (dono, 2026-11-01) =====");
		cli.Falou += Ouvir;
		try
		{
			// ---------------------------------------------------------------- I1: o irmao de conexao (o pedido 212)
			int irmao = srv.PalcoIP_IrmaoDeConexao(eu);
			await Segundos(1.0);
			srv.PalcoIP_TentarTudo(eu);
			bool recusou = await Ate(() => Ditas("um personagem não usa nada no outro") >= 3, 5);
			await Segundos(1.0);
			Fotografar("ipecustos-1-mesmo-ip-recusado");
			Conferir(irmao != 0 && recusou,
					 "I1. O IRMAO DE CONEXAO: a cura, a fusao e o revive nele saem RECUSADOS, com a frase no chat (*\"N permita personagens de mesmo ip "
					 + $"usarem revive , potential unlock ou qualquer coisa no outro\"*) [irmao {irmao}; frases {Ditas("um personagem não usa nada no outro")}]");
			srv.PalcoIP_Desfazer();

			// ---------------------------------------------------------------- C1: o cartao da aba Admin (o pedido 213)
			srv.PalcoIP_MudarCustos(eu, "revive 350000", "passe 50000", "dias 3");
			bool chegou = await Ate(() => CustosDoAlem.PrecoDoRevive == 350_000 && CustosDoAlem.PrecoDoPasse == 50_000 && CustosDoAlem.DiasDoPasse == 3, 5);
			menu.Abrir();
			menu.IrPara("Admin");
			await Quadros(4);
			Control? cartao = Achar<Label>(menu, l => l.Text.Contains("Custos do Outro Mundo", StringComparison.OrdinalIgnoreCase));
			if (cartao != null && Ancestral<ScrollContainer>(cartao) is { } rol)
			{
				// O CARTAO INTEIRO NA FOTO: a rolagem vai ate o ULTIMO controle dele (o Salvar da ultima linha), e nao so ate o titulo -- a r2 do
				// agente botoes fotografou so o titulo, no pe da aba, com os campos dos precos abaixo da borda.
				Control fundo = Ancestral<PanelContainer>(cartao) is { } painel && UltimoControle(painel) is { } ultimo ? ultimo : cartao;
				rol.EnsureControlVisible(fundo);
				await Quadros(4);
			}
			bool campoNovo = Achar<LineEdit>(menu, l => l.Text == "350.000") != null;
			Fotografar("ipecustos-2-aba-admin-custos");
			Conferir(chegou && cartao != null && campoNovo,
					 "C1. O CARTAO \"CUSTOS DO OUTRO MUNDO\" DA ABA ADMIN mostra os numeros que o verb dela gravou [chegou "
					 + $"{chegou}; cartao {cartao != null}; campo da volta com 350.000 {campoNovo}; {CustosDoAlem.Resumo()}]");
			menu.Fechar();
			await Quadros(3);

			// ---------------------------------------------------------------- C2: a mesa do Enma com o preco novo
			bool naMesa = srv.PalcoV30_MortoAoLadoDoEnma(eu, 1_000_000);
			bool morto = naMesa && await Ate(() => cli.Sheet.Morto && Alem.EhOAlem(cli.Zone.Name), 15);
			const string BotaoNovo = "Voltar à vida (350.000 zeni)";
			bool aberto = morto && await AbrirOMenuDoEnma(e, BotaoNovo);
			await Segundos(0.6);
			Fotografar("ipecustos-3-mesa-do-enma");
			Conferir(aberto, $"C2. A MESA DO ENMA ESCREVE O PRECO NOVO no botao [{(aberto ? BotaoNovo : string.Join(" | ", e.BotoesDesenhados()))}]");
			if (e.NaTela) Tecla(Key.Escape);
			await Quadros(3);

			// ---------------------------------------------------------------- C3: a mesa do Enma com os custos PADRAO (o pedido 299)
			// (2026-12-06) O padrao do passe e 1 dia do jogo, e o botao escreve o prazo no singular: "1 dia", e nao "1 dias".
			srv.PalcoIP_MudarCustos(eu, "revive 200000", "passe 100000", $"dias {Alem.DiasDoPasseDoEnma}");
			bool noPadrao = await Ate(() => CustosDoAlem.PrecoDoPasse == 100_000 && CustosDoAlem.DiasDoPasse == 1, 5);
			const string BotaoDoPasse = "Visitar os vivos (100.000 zeni, 1 dia)";
			bool padraoAberto = noPadrao && await AbrirOMenuDoEnma(e, BotaoDoPasse);
			await Segundos(0.6);
			Fotografar("ipecustos-4-mesa-do-enma-padrao");
			Conferir(padraoAberto, "C3. COM OS CUSTOS PADRAO A MESA DO ENMA OFERECE O PASSE DE UM DIA, no singular "
					 + $"[{(padraoAberto ? BotaoDoPasse : string.Join(" | ", e.BotoesDesenhados()))}; {CustosDoAlem.Resumo()}]");
			if (e.NaTela) Tecla(Key.Escape);
			srv.PalcoV30_Reviver(eu);

			// ---------------------------------------------------------------- G1/G2: os ganhos ate a derrota do Vegeta (o pedido 300)
			// (2026-12-06) O cartao pergunta o numero sozinho (a aba ja foi desenhada em C1); com a aba ABERTA, o verb muda o numero, e o cartao se
			// redesenha com o que o servidor tem -- a resposta chega pelas escolhas, sem pacote novo. No host o numero do servidor e o do Core.
			menu.Abrir();
			menu.IrPara("Admin");
			await Quadros(4);
			string LinhaDoServidor() =>
				MenuJogo.LinhaDoGanhoDaSaga(Jandirus.Core.Stats.CorteDaSaga.Porcento, Jandirus.Core.Stats.CorteDaSaga.Ligado);
			bool antesDaMudanca = await Ate(() => Achar<Label>(menu, l => l.Text == LinhaDoServidor()) != null, 5);
			string linhaAntes = LinhaDoServidor();
			srv.PalcoIP_MudarGanhoDaSaga(eu, "2,5");
			bool mostrou = await Ate(() => Jandirus.Core.Stats.CorteDaSaga.Porcento == 2.5 && Achar<Label>(menu, l => l.Text == LinhaDoServidor()) != null, 5);
			Control? cartaoDoGanho = Achar<Label>(menu, l => l.Text.Contains("Ganhos até a derrota do Vegeta", StringComparison.OrdinalIgnoreCase));
			if (cartaoDoGanho != null && Ancestral<ScrollContainer>(cartaoDoGanho) is { } rolDoGanho)
			{
				Control fundoDoGanho = Ancestral<PanelContainer>(cartaoDoGanho) is { } painelDoGanho && UltimoControle(painelDoGanho) is { } ultimoDoGanho
					? ultimoDoGanho : cartaoDoGanho;
				rolDoGanho.EnsureControlVisible(fundoDoGanho);
				await Quadros(4);
			}
			bool campoDoGanho = Achar<LineEdit>(menu, l => l.Text == "2,5") != null;
			Fotografar("ipecustos-5-aba-admin-ganho-da-saga");
			Conferir(antesDaMudanca, "G1. O CARTAO \"GANHOS ATE A DERROTA DO VEGETA\" DA ABA ADMIN PERGUNTA SOZINHO e mostra o numero que o servidor tem "
					 + $"[\"{linhaAntes}\"]");
			Conferir(mostrou && cartaoDoGanho != null && campoDoGanho,
					 "G2. ...COM A ABA ABERTA, O VERB DELA MUDA O NUMERO e o cartao se redesenha com o do servidor (2,5%, com virgula) [mostrou "
					 + $"{mostrou}; cartao {cartaoDoGanho != null}; campo com 2,5 {campoDoGanho}; \"{LinhaDoServidor()}\"]");
			menu.Fechar();
			await Quadros(3);

			// ---------------------------------------------------------------- G3: a resposta que chega com o menu fechado
			// (2026-12-06, a revisao do pedido 300) A lista das escolhas do cliente e UMA: com o menu fechado o numero muda (a resposta chega)
			// e a lista das sagas toma o lugar dela. O cartao guarda a resposta quando ela CHEGA -- lida so no desenho, ela se perdia aqui, e
			// a aba aberta depois seguia nos 2,5%.
			srv.PalcoIP_MudarGanhoDaSaga(eu, "3,5");
			bool chegouFechado = await Ate(() => cli.Escolhas is { Verbo: Jandirus.Server.GameServer.VerboDoGanhoDaSaga, Itens.Count: > 0 } nova
												 && nova.Itens[0].StartsWith("3.5", StringComparison.Ordinal), 5);
			cli.SendVerbo("admin_sagas", "");
			bool cobertaPelasSagas = chegouFechado && await Ate(() => cli.Escolhas is { Verbo: "admin_sagas" }, 5);
			menu.Abrir();
			menu.IrPara("Admin");
			await Quadros(4);
			bool guardouAResposta = cobertaPelasSagas && Jandirus.Core.Stats.CorteDaSaga.Porcento == 3.5
									&& await Ate(() => Achar<Label>(menu, l => l.Text == LinhaDoServidor()) != null, 5);
			Conferir(guardouAResposta,
					 "G3. ...E A RESPOSTA QUE CHEGA COM O MENU FECHADO NAO SE PERDE: o numero muda pra 3,5% com o menu fechado, a lista das sagas "
					 + $"toma o lugar da resposta, e a aba aberta depois mostra os 3,5% [chegou {chegouFechado}; coberta {cobertaPelasSagas}; "
					 + $"\"{LinhaDoServidor()}\" na aba: {guardouAResposta}]");
			menu.Fechar();
			await Quadros(3);
		}
		finally
		{
			cli.Falou -= Ouvir;
			srv.PalcoIP_Desfazer();
			// (2026-12-06, o pedido 299) o padrao do passe e 1 dia: devolver "dias 7" gravaria 7 COM a marca do padrao novo no `servidor.json`
			// desta maquina, e as bancadas seguintes (a `--v030teste` mede o prazo padrao) leriam 7 como escolha do admin
			srv.PalcoIP_MudarCustos(eu, "revive 200000", "passe 100000", "dias 1");
			srv.PalcoIP_DevolverOArquivoDoServidor(arquivoDoServidor);   // (o pedido 300) e o arquivo volta ao que era, com os numeros dele
		}
	}

	/// <summary>A tecla E com o Enma ao alcance (a dica do pe dela diz que o Outro Mundo ja carregou), ate o menu desenhar este botao.</summary>
	private async System.Threading.Tasks.Task<bool> AbrirOMenuDoEnma(MenuDeInteracao e, string botao)
	{
		for (int tentativa = 0; tentativa < 3; tentativa++)
		{
			if (e.NaTela && e.BotoesDesenhados().Contains(botao)) return true;
			if (e.NaTela) { Tecla(Key.Escape); await Quadros(3); }
			await Ate(() => e.DicaNaTela.Contains("Enma"), 10);
			Tecla(Key.E);
			if (await Ate(() => e.NaTela && e.BotoesDesenhados().Contains(botao), 4)) { await Quadros(2); return true; }
		}
		return false;
	}

	// =====================================================================
	// AS MAOS
	// =====================================================================
	private void Tecla(Key k) => GetViewport().PushInput(new InputEventKey { PhysicalKeycode = k, Keycode = k, Pressed = true });

	private static T? Achar<T>(Node raiz, Func<T, bool> serve) where T : Node
	{
		if (raiz is T t && !t.IsQueuedForDeletion() && serve(t)) return t;
		foreach (Node filho in raiz.GetChildren())
			if (Achar(filho, serve) is { } achado) return achado;
		return null;
	}

	/// <summary>O ultimo botao ou campo (na ordem da arvore) dentro deste no.</summary>
	private static Control? UltimoControle(Node raiz)
	{
		Control? ultimo = null;
		foreach (Node filho in raiz.GetChildren())
		{
			if (filho is Button or LineEdit) ultimo = (Control)filho;
			if (UltimoControle(filho) is { } dentro) ultimo = dentro;
		}
		return ultimo;
	}

	private static T? Ancestral<T>(Node n) where T : Node
	{
		for (Node? p = n.GetParent(); p != null; p = p.GetParent()) if (p is T t) return t;
		return null;
	}

	private void Fotografar(string nome)
	{
		Image? img = GetViewport()?.GetTexture()?.GetImage();
		if (img == null || img.IsEmpty()) { _linhas.Add("  --     sem foto (headless nao renderiza)"); return; }
		string caminho = ProjectSettings.GlobalizePath($"user://{nome}.png");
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
		foreach (string l in _linhas) GD.Print("[dipecustos] " + l);
		GD.Print(_falhas.Count == 0 ? "[dipecustos] ===== TUDO OK =====" : $"[dipecustos] ===== {_falhas.Count} FALHA(S) =====");
		foreach (string f in _falhas) GD.Print("[dipecustos]   - " + f);
		GetTree().Quit(_falhas.Count == 0 ? 0 : 1);
	}
}
