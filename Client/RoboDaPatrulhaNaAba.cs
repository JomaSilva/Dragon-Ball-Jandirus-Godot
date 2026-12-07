using Godot;
using Jandirus.Server;
using Tarefa = System.Threading.Tasks.Task;

namespace Jandirus.Client;

/// <summary>
/// O ROBO DA PATRULHA NA ABA CARGOS (`--diagrankpg`, 2026-12-05, o pedido 290). O dono: *"entrar na patrulha etc, deveria aparecer na aba de
/// ranks pra entrar e os jogadores q sao desse rank, ser membro da patrulha galatica conta como um rank, mas n tem q luta com nenhum espirito
/// pra entrar."* Com janela e `--host` (o servidor deste processo e o palco: o poder de quem entra, `GameServer.PatrulhaNaAbaPalco.cs`).
///
/// O QUE SE MEDE E A TELA: o cartao "patrulha" da aba Cargos (o metadado `cartao`), as pilulas, a linha "membros" (metadado `membros`), a
/// linha "exige" e os botoes -- e o clique e no BOTAO do cartao, que manda o verbo de producao. Depois do clique o robo NAO pede a lista nem
/// forca o redesenho: quem traz o nome e o pacote que o servidor empurra (`AvisarAsAbasDaPatrulha`) e a assinatura da aba que muda.
///   P1.  fraco: o cartao diz "requisitos em falta" e o porque do servidor na linha "exige", e nao tem botao;
///   P1b. o mesmo cartao em ingles;
///   P2.  o contrato da aba: um cartao "cargo" por trono e UM cartao "patrulha" fora deles, sem "Reivindicar";
///   P3.  apto: a pilula de quem cumpre os requisitos e o botao "Entrar na Patrulha";
///   P4.  o clique em "Entrar na Patrulha": a pilula de membro, o meu nome na lista e o botao "Sair da Patrulha", sem pedir a lista;
///   P5.  o cartao do membro em ingles (os nomes ficam como sao);
///   P6.  o clique em "Sair da Patrulha": o meu nome sai da lista e o botao volta a "Entrar na Patrulha", sem pedir a lista.
/// E OS CONTRA-EXEMPLOS, na mesma rodada (cada um liga um botao de defeito, mede a MESMA regua e exige que ela reprove):
///   D1.  o cartao que nao desenha (`MenuJogo.CartaoDaPatrulhaForaDeTeste`) -- a P1 reprova;
///   D2.  o botao que nao manda o verbo (`MenuJogo.BotaoDaPatrulhaMudoDeTeste`) -- a P4 reprova;
///   D3.  o servidor que nao empurra a lista nova (`GameServer.PatrulhaNaoAvisaAAbaDeTeste`) -- a P4 reprova, com o robo JA membro no servidor.
/// Regua declarada e nao medida sai FALHA ("SEM MEDIDA"). O veredito e a ULTIMA linha.
///
/// AS FOTOS PRO DONO (`Trailer/bruto/pedido286/ranks/`, a tela inteira com o menu P na aba Cargos):
///   01_fraco_o_cartao_diz_o_porque ... 02_fraco_em_ingles ... 03_apto_antes_de_entrar ... 04_membro_com_o_nome_na_lista ...
///   05_membro_em_ingles ... 06_saiu_da_patrulha.
///
///     Godot --path . --janela --resolution 1280x720 --host --rede 13250 --campoteste 8 --horateste 0.5 --semfauna --diagrankpg --raca Human
///         --conta bancada_rankpg_cn --nome Jaco
/// </summary>
public partial class RoboDaPatrulhaNaAba : Node
{
	private const string P = "[drankpg] ";

	/// <summary>Onde as fotos ficam (debaixo do projeto: o `--path .` da bancada e o repo).</summary>
	private const string PastaDasFotos = "res://Trailer/bruto/pedido286/ranks/";

	/// <summary>Quanto se espera o pacote chegar e a aba remontar depois de um verbo (o verbo vai, o servidor responde, a aba se refaz).</summary>
	private const double PrazoDoPacote = 6;

	/// <summary>Quanto o contra-exemplo espera ANTES de dizer que a regua reprovou -- mais que o vai-e-volta de um verbo na mesma maquina.</summary>
	private const double PrazoDoDefeito = 3;

	/// <summary>O descanso antes de um clique que mede a lista: as fichas da troca de poder ja chegaram (ver `armadilhas-do-codigo-do-port`).</summary>
	private const double Descanso = 1;

	private const string Entrar = "Entrar na Patrulha", Sair = "Sair da Patrulha";

	private static readonly string[] Fotos =
	[
		"01_fraco_o_cartao_diz_o_porque", "02_fraco_em_ingles", "03_apto_antes_de_entrar", "04_membro_com_o_nome_na_lista",
		"05_membro_em_ingles", "06_saiu_da_patrulha",
	];

	private static readonly (string Id, string Nome)[] Reguas =
	[
		("P1", "FRACO: o cartao da Patrulha esta na aba Cargos, diz 'requisitos em falta', traz o porque do servidor na linha 'exige' e nao tem botao"),
		("P1b", "FRACO EM INGLES: titulo, pilulas, nota e o porque do servidor saem em ingles"),
		("P2", "O CONTRATO DA ABA: um cartao 'cargo' por trono da lista e UM cartao 'patrulha' fora deles, sem 'Reivindicar'"),
		("P3", "APTO: o cartao diz que cumpre os requisitos e oferece 'Entrar na Patrulha' (e nada de 'Reivindicar': sem prova de Espirito)"),
		("P4", "ENTRAR PELO BOTAO: sem o robo pedir a lista, o cartao diz que sou membro, o meu nome esta em 'membros' e o botao vira 'Sair da Patrulha'"),
		("P5", "MEMBRO EM INGLES: o cartao inteiro em ingles ('Galactic Patrol', 'Leave the Patrol') e os nomes como sao"),
		("P6", "SAIR PELO BOTAO: sem o robo pedir a lista, o meu nome sai de 'membros' e o botao volta a 'Entrar na Patrulha'"),
		("D1", "(defeito injetado: a aba sem o cartao da Patrulha) a regua P1 REPROVA"),
		("D2", "(defeito injetado: o botao Entrar nao manda o verbo) a regua P4 REPROVA"),
		("D3", "(defeito injetado: o servidor nao empurra a lista nova) a regua P4 REPROVA, com o robo ja membro no servidor"),
	];

	private int _ok, _falhou, _eu;
	private readonly HashSet<string> _medidas = [];
	private readonly HashSet<string> _fotos = [];
	private string _linguaDeAntes = Idioma.Portugues;

	/// <summary>O `Boot.MontarMundo` roda a cada entrada no mundo: um robo so por processo.</summary>
	private static bool _vivo;

	private static GameClient? C => GameClient.Instance;
	private static GameServer? S => GameServer.Instance;

	private void Afirmar(string nome, bool cond, string detalhe = "")
	{
		if (cond) { _ok++; GD.Print($"{P}  OK   {nome}" + (detalhe.Length > 0 ? $"   [{detalhe}]" : "")); }
		else { _falhou++; GD.Print($"{P}  FALHA   {nome}   [{detalhe}]"); }
	}

	private bool Montagem(string nome, bool cond, string detalhe = "")
	{
		Afirmar($"(montagem) {nome}", cond, detalhe);
		return cond;
	}

	private void Regua(string id, bool cond, string detalhe)
	{
		_medidas.Add(id);
		Afirmar($"{id}. {Array.Find(Reguas, r => r.Id == id).Nome}", cond, detalhe);
	}

	private static void Nota(string texto) => GD.Print($"{P}  --   {texto}");

	public override void _Ready()
	{
		if (_vivo) { QueueFree(); return; }
		_vivo = true;
		_linguaDeAntes = Idioma.Atual;
		_ = Rodar();
	}

	public override void _ExitTree() => DesligarOsDefeitos();

	private static void DesligarOsDefeitos()
	{
		MenuJogo.CartaoDaPatrulhaForaDeTeste = false;
		MenuJogo.BotaoDaPatrulhaMudoDeTeste = false;
		GameServer.PatrulhaNaoAvisaAAbaDeTeste = false;
		GameServer.PatrulhaForaDoPacoteDeTeste = false;
	}

	private async Tarefa Rodar()
	{
		try { await Percurso(); }
		catch (Exception e)
		{
			Montagem("o roteiro correu ate o fim sem excecao", false, $"{e.GetType().Name}: {e.Message}");
			GD.Print(e.ToString());
		}
		finally { Desmontar(); }
		Fechar();
	}

	/// <summary>Devolve tudo: os defeitos desligados, a lingua de antes, o robo fora da Patrulha (pelo verbo) e o menu fechado.</summary>
	private void Desmontar()
	{
		DesligarOsDefeitos();
		if (Idioma.Atual != _linguaDeAntes) Idioma.Aplicar(_linguaDeAntes);
		if (S is { } srv && _eu != 0) srv.PalcoRankPG_Sair(_eu);
		if (MenuJogo.Instancia is { } menu && IsInstanceValid(menu) && menu.Visible) menu.Fechar();
	}

	private void Fechar()
	{
		foreach ((string id, string nome) in Reguas)
			if (!_medidas.Contains(id)) Afirmar($"{id}. {nome}", false, "SEM MEDIDA: a fase dela nao rodou");
		GD.Print(_falhou == 0 ? $"{P}===== TUDO OK ({_ok} reguas) =====" : $"{P}===== {_falhou} FALHA(S) =====");
		GetTree().Quit(_falhou == 0 ? 0 : 1);
	}

	// =====================================================================
	// O ROTEIRO
	// =====================================================================
	private async Tarefa Percurso()
	{
		bool pronto = await Ate(() => C is { Connected: true, LocalId: > 0 } && World.Instancia != null && MenuJogo.Instancia != null
									  && S is { Running: true } && C.LocalName.Length > 0, 60);
		if (!Montagem("em 60 s o cliente conectou, o mundo e o menu nasceram, e o servidor deste mundo roda neste processo", pronto)) return;
		GD.Print($"{P}===== A PATRULHA GALACTICA NA ABA CARGOS (dono, 2026-12-05, o pedido 290) =====");
		GameClient cli = C!;
		GameServer srv = S!;
		MenuJogo menu = MenuJogo.Instancia!;
		_eu = cli.LocalId;
		string eu = cli.LocalName;

		// O COMECO LIMPO: a pasta da bancada guarda o `patrulha.json` de uma rodada pra outra (uma rodada cortada no meio deixa o robo membro)
		srv.PalcoRankPG_Sair(_eu);
		srv.PalcoCP_Fraco(_eu);
		cli.SendCargo();
		bool fracoNoFio = await Ate(() => cli.PatrulhaNaAba is { Veio: true, Membro: false } p && p.Falta.Contains("só aceita quem tem", StringComparison.Ordinal),
									PrazoDoPacote);
		if (!Montagem("o pacote de cargos trouxe a Patrulha: fora dela e fraco demais (o porque do BP)", fracoNoFio, Resumo(cli))) return;

		menu.Abrir();
		menu.IrPara("Cargos");
		bool temCartao = await Ate(() => Ler(menu).Existe, PrazoDoPacote);
		Montagem("a aba Cargos abriu e o cartao da Patrulha esta nela", temCartao);
		RolarProTopo(menu);
		await Quadros(3);

		// ------------------------------------------------------------ P1, D1, P1b, P2 -- o fraco
		string falta = cli.PatrulhaNaAba.Falta;
		bool ReguaDoFraco(Cartao c) => c.Existe && c.Pilulas.Contains("requisitos em falta") && !c.Pilulas.Contains("você é membro")
										&& c.Rotulos.Contains("exige") && c.Rotulos.Contains(falta) && c.Botoes.Count == 0;
		Cartao fraco = Ler(menu);
		Regua("P1", ReguaDoFraco(fraco), $"falta '{falta}'; {fraco}");
		await Fotografar(Fotos[0]);

		MenuJogo.CartaoDaPatrulhaForaDeTeste = true;
		menu.ForcarRedesenho();
		await Quadros(3);
		Cartao semCartao = Ler(menu);
		MenuJogo.CartaoDaPatrulhaForaDeTeste = false;
		_medidas.Add("D1");
		Afirmar($"D1. {Array.Find(Reguas, r => r.Id == "D1").Nome}", !ReguaDoFraco(semCartao), semCartao.ToString());
		menu.ForcarRedesenho();
		await Quadros(3);

		Idioma.Aplicar(Idioma.Ingles);
		await Quadros(4);
		(List<string> sobrasDoFraco, string tituloEn, string faltaEn) = NoIngles(menu, falta);
		Regua("P1b", Ler(menu).Existe && sobrasDoFraco.Count == 0 && tituloEn == "Galactic Patrol" && faltaEn.StartsWith("the Galactic Patrol", StringComparison.Ordinal),
			  $"titulo '{tituloEn}', exige '{faltaEn}', {sobrasDoFraco.Count} texto(s) em portugues: {string.Join(" | ", sobrasDoFraco.Take(4))}");
		await Fotografar(Fotos[1]);
		Idioma.Aplicar(_linguaDeAntes);
		await Quadros(4);

		Control? pg = menu.PaginaDeTeste("Cargos");
		int cartoesDeCargo = pg == null ? -1 : Todos(pg).OfType<PanelContainer>().Count(p => p.IsVisibleInTree() && Meta(p, "cartao") == "cargo");
		int cartoesDaPatrulha = pg == null ? -1 : Todos(pg).OfType<PanelContainer>().Count(p => p.IsVisibleInTree() && Meta(p, "cartao") == "patrulha");
		Cartao contrato = Ler(menu);
		Regua("P2", cartoesDeCargo == cli.Cargos.Count && cartoesDaPatrulha == 1
					&& !contrato.Textos.Any(t => t.Contains("reivindicar", StringComparison.OrdinalIgnoreCase)),
			  $"{cartoesDeCargo} cartoes 'cargo' de {cli.Cargos.Count} tronos, {cartoesDaPatrulha} 'patrulha'");

		// ------------------------------------------------------------ P3 -- apto
		srv.PalcoCP_Candidato(_eu);
		cli.SendCargo();   // o poder mudou: a lista nova (o "exige" sai) -- e o UNICO pedido de lista do roteiro, antes de qualquer clique
		bool apto = await Ate(() => Ler(menu).Botoes.Contains(Entrar), PrazoDoPacote);
		Cartao antes = Ler(menu);
		Regua("P3", apto && antes.Pilulas.Contains("você cumpre os requisitos") && !antes.Rotulos.Contains("exige")
					&& !antes.Textos.Any(t => t.Contains("reivindicar", StringComparison.OrdinalIgnoreCase)), antes.ToString());
		await Fotografar(Fotos[2]);

		// ------------------------------------------------------------ D2 -- o botao mudo
		bool ReguaDoMembro(Cartao c) => c.Existe && c.Pilulas.Contains("você é membro") && c.Membros.Contains(eu)
										 && c.Botoes.Contains(Sair) && !c.Botoes.Contains(Entrar);
		await Segundos(Descanso);
		MenuJogo.BotaoDaPatrulhaMudoDeTeste = true;
		bool clicouMudo = Clicar(menu, Entrar);
		bool passouMudo = await Ate(() => ReguaDoMembro(Ler(menu)), PrazoDoDefeito);
		MenuJogo.BotaoDaPatrulhaMudoDeTeste = false;
		_medidas.Add("D2");
		Afirmar($"D2. {Array.Find(Reguas, r => r.Id == "D2").Nome}", clicouMudo && !passouMudo && !srv.PalcoRankPG_Membro(_eu),
				$"clicou {clicouMudo}; membro no servidor {srv.PalcoRankPG_Membro(_eu)}; {Ler(menu)}");

		// ------------------------------------------------------------ P4 -- entrar pelo botao
		await Segundos(Descanso);
		bool clicou = Clicar(menu, Entrar);
		double t0 = Time.GetTicksMsec() / 1000.0;
		bool virou = await Ate(() => ReguaDoMembro(Ler(menu)), PrazoDoPacote);
		double levou = Time.GetTicksMsec() / 1000.0 - t0;
		Cartao membro = Ler(menu);
		Regua("P4", clicou && virou && srv.PalcoRankPG_Membro(_eu),
			  $"clicou {clicou}; medido {levou:0.00} s (teto {PrazoDoPacote} s); membro no servidor {srv.PalcoRankPG_Membro(_eu)}; {membro}");
		await Fotografar(Fotos[3]);

		// ------------------------------------------------------------ P5 -- o membro em ingles
		Idioma.Aplicar(Idioma.Ingles);
		await Quadros(4);
		(List<string> sobrasDoMembro, string tituloDoMembro, _) = NoIngles(menu, "");
		string sairEn = BotaoNaTela(menu, Sair) is { } bs ? bs.Atr(bs.Text) : "";
		Label? lista = ListaDeMembros(menu);
		Regua("P5", virou && sobrasDoMembro.Count == 0 && tituloDoMembro == "Galactic Patrol" && sairEn == "Leave the Patrol"
					&& lista != null && !lista.CanAutoTranslate() && lista.Text.Split(", ").Contains(eu),
			  $"titulo '{tituloDoMembro}', botao '{sairEn}', lista '{lista?.Text}' (traduz: {lista?.CanAutoTranslate()}); "
			  + $"{sobrasDoMembro.Count} texto(s) em portugues: {string.Join(" | ", sobrasDoMembro.Take(4))}");
		await Fotografar(Fotos[4]);
		Idioma.Aplicar(_linguaDeAntes);
		await Quadros(4);

		// ------------------------------------------------------------ P6 -- sair pelo botao
		await Segundos(Descanso);
		bool clicouSair = Clicar(menu, Sair);
		bool ReguaDeFora(Cartao c) => c.Existe && !c.Pilulas.Contains("você é membro") && !c.Membros.Contains(eu) && c.Botoes.Contains(Entrar);
		t0 = Time.GetTicksMsec() / 1000.0;
		bool saiu = await Ate(() => ReguaDeFora(Ler(menu)), PrazoDoPacote);
		levou = Time.GetTicksMsec() / 1000.0 - t0;
		Regua("P6", clicouSair && saiu && !srv.PalcoRankPG_Membro(_eu),
			  $"clicou {clicouSair}; medido {levou:0.00} s (teto {PrazoDoPacote} s); membro no servidor {srv.PalcoRankPG_Membro(_eu)}; {Ler(menu)}");
		await Fotografar(Fotos[5]);

		// ------------------------------------------------------------ D3 -- o servidor que nao empurra
		await Segundos(Descanso);
		GameServer.PatrulhaNaoAvisaAAbaDeTeste = true;
		bool clicouCalado = Clicar(menu, Entrar);
		bool membroNoServidor = await Ate(() => srv.PalcoRankPG_Membro(_eu), PrazoDoDefeito);
		bool passouCalado = await Ate(() => ReguaDoMembro(Ler(menu)), PrazoDoDefeito);
		GameServer.PatrulhaNaoAvisaAAbaDeTeste = false;
		_medidas.Add("D3");
		Afirmar($"D3. {Array.Find(Reguas, r => r.Id == "D3").Nome}", clicouCalado && membroNoServidor && !passouCalado,
				$"clicou {clicouCalado}; membro no servidor {membroNoServidor}; {Ler(menu)}");
		// de volta ao comeco: a lista pedida mostra o membro, e ele sai pelo verbo
		cli.SendCargo();
		await Ate(() => ReguaDoMembro(Ler(menu)), PrazoDoPacote);
		srv.PalcoRankPG_Sair(_eu);
		await Ate(() => ReguaDeFora(Ler(menu)), PrazoDoPacote);

		var faltam = Fotos.Where(f => !_fotos.Contains(f)).ToList();
		Montagem("as seis fotos pro dono foram gravadas nesta rodada", faltam.Count == 0,
				 faltam.Count == 0 ? ProjectSettings.GlobalizePath(PastaDasFotos) : "faltam: " + string.Join(", ", faltam));
	}

	// =====================================================================
	// A LEITURA DA TELA
	// =====================================================================
	/// <summary>O que o cartao da Patrulha desenha agora: as pilulas, os botoes, a lista de membros, os rotulos e todos os textos.</summary>
	private readonly record struct Cartao(bool Existe, List<string> Pilulas, List<string> Botoes, List<string> Membros, List<string> Rotulos,
										  List<string> Textos)
	{
		public override string ToString() => !Existe ? "SEM o cartao da Patrulha na aba"
			: $"pilulas [{string.Join("|", Pilulas)}] botoes [{string.Join("|", Botoes)}] membros [{string.Join("|", Membros)}]";
	}

	private static Cartao Ler(MenuJogo menu)
	{
		PanelContainer? card = CartaoNaTela(menu);
		if (card == null) return new Cartao(false, [], [], [], [], []);
		List<Node> nos = [.. Todos(card)];
		List<string> pilulas = [.. nos.OfType<PanelContainer>().Where(p => p.IsVisibleInTree() && p.HasMeta("pilula")).Select(p => p.GetMeta("pilula").AsString())];
		List<string> botoes = [.. nos.OfType<Button>().Where(b => b.IsVisibleInTree()).Select(b => b.Text)];
		List<string> rotulos = [.. nos.OfType<Label>().Where(l => l.IsVisibleInTree()).Select(l => l.Text)];
		Label? lista = nos.OfType<Label>().FirstOrDefault(l => l.IsVisibleInTree() && l.HasMeta("membros"));
		List<string> membros = lista == null ? [] : [.. lista.Text.Split(", ")];
		return new Cartao(true, pilulas, botoes, membros, rotulos, [.. rotulos.Concat(botoes).Concat(pilulas)]);
	}

	private static PanelContainer? CartaoNaTela(MenuJogo menu) =>
		menu.PaginaDeTeste("Cargos") is { } pg
			? Todos(pg).OfType<PanelContainer>().FirstOrDefault(p => p.IsVisibleInTree() && Meta(p, "cartao") == "patrulha")
			: null;

	private static Button? BotaoNaTela(MenuJogo menu, string texto) =>
		CartaoNaTela(menu) is { } card ? Todos(card).OfType<Button>().FirstOrDefault(b => b.IsVisibleInTree() && b.Text == texto) : null;

	private static Label? ListaDeMembros(MenuJogo menu) =>
		CartaoNaTela(menu) is { } card ? Todos(card).OfType<Label>().FirstOrDefault(l => l.IsVisibleInTree() && l.HasMeta("membros")) : null;

	/// <summary>O clique de verdade: o sinal do botao do cartao, que e o que o mouse aperta.</summary>
	private static bool Clicar(MenuJogo menu, string texto)
	{
		if (BotaoNaTela(menu, texto) is not { } b) return false;
		b.EmitSignal(BaseButton.SignalName.Pressed);
		return true;
	}

	/// <summary>
	/// O CARTAO EM INGLES, como o Godot o desenha (`Atr`): os textos que ainda parecem portugues (a regua do `--diaglingua`; a lista de
	/// nomes fica de fora porque nao se traduz), o titulo e a linha "exige" (o texto do servidor).
	/// </summary>
	private static (List<string> Sobras, string Titulo, string Exige) NoIngles(MenuJogo menu, string falta)
	{
		var sobras = new List<string>();
		string titulo = "", exige = "";
		if (CartaoNaTela(menu) is not { } card) return (["(sem o cartao)"], "", "");
		foreach (Node n in Todos(card))
		{
			if (n is not Control c || !c.IsVisibleInTree() || !c.CanAutoTranslate()) continue;
			string texto = c is Label l ? l.Text : c is Button b ? b.Text : "";
			if (texto.Length == 0) continue;
			string visto = c.Atr(texto);
			if (texto == "Patrulha Galáctica" && c is Label) titulo = visto;
			if (falta.Length > 0 && texto == falta) exige = visto;
			if (Idioma.Tradutor.ParecePortugues(visto)) sobras.Add($"{c.GetType().Name} '{visto}'");
		}
		return (sobras, titulo, exige);
	}

	private static string Meta(Node n, string chave) => n.HasMeta(chave) ? n.GetMeta(chave).AsString() : "";

	private static string Resumo(GameClient cli) =>
		$"veio {cli.PatrulhaNaAba.Veio}, membro {cli.PatrulhaNaAba.Membro}, falta '{cli.PatrulhaNaAba.Falta}', total {cli.PatrulhaNaAba.Total}";

	/// <summary>Os nos debaixo de um no, sem os que ja estao saindo (o `QueueFree` deixa a pagina velha na arvore ate o fim do quadro).</summary>
	private static IEnumerable<Node> Todos(Node raiz)
	{
		foreach (Node f in raiz.GetChildren())
		{
			if (f.IsQueuedForDeletion()) continue;
			yield return f;
			foreach (Node n in Todos(f)) yield return n;
		}
	}

	/// <summary>A pagina rolada pro topo: o cartao da Patrulha mora logo abaixo da faixa, e a foto tem de mostra-lo.</summary>
	private static void RolarProTopo(MenuJogo menu)
	{
		for (Node? n = menu.PaginaDeTeste("Cargos")?.GetParent(); n != null; n = n.GetParent())
			if (n is ScrollContainer rolo) { rolo.ScrollVertical = 0; return; }
	}

	// =====================================================================
	// A FOTO, O TEMPO
	// =====================================================================
	private async Tarefa Fotografar(string nome)
	{
		if (PauseMenu.Instancia is { Aberto: true } pausa) pausa.Fechar("bancada fechou a pausa aberta por tecla de fora");
		await Quadros(2);
		await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
		Image? img = GetViewport()?.GetTexture()?.GetImage();
		if (img == null || img.IsEmpty()) { Nota($"sem foto pra {nome} (headless nao desenha)"); return; }
		string pasta = ProjectSettings.GlobalizePath(PastaDasFotos);
		DirAccess.MakeDirRecursiveAbsolute(pasta);
		string caminho = System.IO.Path.Combine(pasta, nome + ".png");
		if (img.SavePng(caminho) == Error.Ok) _fotos.Add(nome);
		Nota("foto " + caminho);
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
