using Godot;
using Jandirus.Net;
using Tarefa = System.Threading.Tasks.Task;

namespace Jandirus.Client;

/// <summary>
/// O ROBO DAS ESFERAS POR JOGADOR (`--diagesferaslocais`, 2026-10-31, o pedido 195) -- as fotos do botao do admin. Com janela e `--host` (quem
/// hospeda entra como admin), um set de jogador na Terra (o palco da janela de desejos), e o caminho do dedo:
///   E1. o menu P na aba Admin, o cartao "Esferas do Dragão" na tela -- foto `esferas-1-o-cartao-do-admin`;
///   E2. "Por jogador": o servidor liga o modo, o mundo le o anuncio, e o host ganha a copia dele do set -- foto `esferas-2-ligado`;
///   E3. o `db_ver` diz que as sete sao so dele -- foto `esferas-3-as-sete-sao-suas`;
///   E4. "Um set no servidor": o modo desliga, as copias somem e o mundo le -- foto `esferas-4-desligado`.
/// (2026-12-06, o pedido 302) E NO PONTO DE NASCIMENTO DE NAMEK, com o Porunga e varios cacadores -- o host, dois corpos de identidade
/// propria ao lado dele e as cinco pessoas do palco dos desejos, que a chave de bancada tambem faz cacar. O print do dono: *"tem mais de 7
/// esferas no mapa, o jogsdor pega 7 mas o jogo diz q ele so pegou 3 e n consegue invocar o dragao"*.
///   E5. ligado o modo, as esferas de todos os sets do planeta em roda ao redor dele: a tela so tem as sete da copia dele, e uma estatua
///       -- foto `esferas-5-namek-sete-na-tela`;
///   E6. sete `db_pegar`: o chat diz 7/7 e nao sobra esfera na tela -- foto `esferas-6-sete-na-mochila`;
///   E7. o `db_invocar`: o Porunga sobe -- foto `esferas-7-o-porunga-sobe`;
///   E8. desligado com o dragao de pe: ele vai embora, as copias somem e a tela volta a ter as sete do servidor -- foto
///       `esferas-8-namek-desligado`.
///
///     Godot --path . --host --rede 8487 --campoteste 8 --horateste 0.5 --semfauna --diagesferaslocais --raca Namekian --conta bancada_esflocais --nome Guardiao
/// </summary>
public partial class RoboDasEsferasPorJogador : Node
{
	private readonly List<string> _linhas = [];
	private readonly List<string> _falhas = [];
	private readonly List<string> _falas = [];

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

	private void AoFalar(Protocol.Fala canal, string autor, string texto) => _falas.Add(texto);

	private bool Ouviu(string trecho) => _falas.Exists(f => f.Contains(trecho, StringComparison.Ordinal));

	private string Ultimas() => string.Join(" | ", _falas.TakeLast(3));

	private async Tarefa Percurso()
	{
		bool pronto = await Ate(() => C is { Connected: true, LocalId: > 0 } && World.Instancia != null && S != null && MenuJogo.Instancia != null
									  && C.Atributos.Tem(Protocol.Poder.Admin), 60);
		Conferir(pronto, "em 60 s o cliente conectou, o mundo e o menu nasceram, o servidor esta neste processo -- e quem hospeda e ADMIN");
		if (!pronto || C is not { } cli || S is not { } srv || MenuJogo.Instancia is not { } menu) return;
		GD.Print("[desferaslocais] ===== AS ESFERAS DO DRAGAO POR JOGADOR (dono, 2026-10-31, o pedido 195) =====");
		int eu = cli.LocalId;
		cli.Falou += AoFalar;
		srv.EmbateDeFoto_CeuLimpo(eu);
		srv.PalcoDosDesejosDeTeste(eu);   // um set de jogador na Terra, acordado
		await Segundos(1.5);

		// ------------------------------------------------------------ E1. o cartao na aba Admin
		menu.Abrir();
		await Quadros(3);
		Button? aba = Todos(menu).OfType<Button>().FirstOrDefault(b => b.IsVisibleInTree() && b.Text == "Admin");
		aba?.EmitSignal(BaseButton.SignalName.Pressed);
		await Quadros(8);
		Button? porJogador = Todos(menu).OfType<Button>().FirstOrDefault(b => b.Text == "Por jogador");
		Button? doServidor = Todos(menu).OfType<Button>().FirstOrDefault(b => b.Text == "Um set no servidor");
		if (porJogador != null) await Mostrar(porJogador);
		Conferir(aba != null && porJogador != null && doServidor != null && porJogador.IsVisibleInTree(),
				 "E1. **O CARTAO \"Esferas do Dragão\" NA ABA ADMIN**: os botoes \"Por jogador\" e \"Um set no servidor\"");
		Fotografar("esferas-1-o-cartao-do-admin");

		// ------------------------------------------------------------ E2. ligado
		_falas.Clear();
		porJogador?.EmitSignal(BaseButton.SignalName.Pressed);
		bool ligou = await Ate(() => srv.EsferasPorJogadorDeTeste.Ligado && Ouviu("agora são POR JOGADOR"), 8);
		bool copiou = await Ate(() => srv.EsferasPorJogadorDeTeste.Copias >= 1, 5);
		menu.Fechar();
		await Segundos(1.0);
		Conferir(ligou && copiou && Ouviu("ESFERAS POR JOGADOR: LIGADO"),
				 $"E2. **\"Por jogador\" LIGA O MODO**: o mundo le o anuncio, o admin le o modo, e o host ganha a copia dele [{srv.EsferasPorJogadorDeTeste}; {Ultimas()}]");
		Fotografar("esferas-2-ligado");

		// ------------------------------------------------------------ E3. o db_ver
		_falas.Clear();
		cli.SendVerbo("db_ver");
		bool disse = await Ate(() => Ouviu("estas sete são só suas"), 5);
		await Segundos(0.6);
		Conferir(disse, $"E3. **O `db_ver` DIZ QUE AS SETE SAO SO DELE** [{Ultimas()}]");
		Fotografar("esferas-3-as-sete-sao-suas");

		// ------------------------------------------------------------ E4. desligado
		_falas.Clear();
		menu.Abrir();
		await Quadros(6);
		Todos(menu).OfType<Button>().FirstOrDefault(b => b.Text == "Admin")?.EmitSignal(BaseButton.SignalName.Pressed);
		await Quadros(8);
		Todos(menu).OfType<Button>().FirstOrDefault(b => b.Text == "Um set no servidor")?.EmitSignal(BaseButton.SignalName.Pressed);
		bool desligou = await Ate(() => !srv.EsferasPorJogadorDeTeste.Ligado && srv.EsferasPorJogadorDeTeste.Copias == 0
										&& Ouviu("voltaram a ser UM SET DE CADA"), 8);
		menu.Fechar();
		await Segundos(1.0);
		Conferir(desligou, $"E4. **\"Um set no servidor\" DESLIGA**: as copias somem e o mundo le [{srv.EsferasPorJogadorDeTeste}; {Ultimas()}]");
		Fotografar("esferas-4-desligado");

		// ------------------------------------------------------------ E5. (2026-12-06, o pedido 302) Namek, o Porunga, varios cacadores
		bool palco = srv.PalcoDoPorungaPorJogadorDeTeste(eu);
		bool chegou = await Ate(() => cli.Zone.Name == "Namek", 12);
		srv.EmbateDeFoto_CeuLimpo(eu);
		await Segundos(1.5);
		_falas.Clear();
		cli.SendVerbo(Jandirus.Server.GameServer.VerboDasEsferasPorJogador, "ligar");
		// o host e os dois cacadores do palco, pelo menos: as copias nascem todas no mesmo tique
		bool copiou3 = await Ate(() => srv.EsferasPorJogadorDeTeste.Ligado && srv.EsferasPorJogadorDeTeste.Copias >= 3, 8);
		(int sets, int postas) = srv.EsferasDoPlanetaAoRedorDeTeste(eu);
		await Segundos(1.2);
		List<GameClient.EsferaInfo> naTela = [.. cli.Esferas.Where(EhEsfera)];
		int setsNaTela = naTela.Select(e => e.Id / 10).Distinct().Count();
		int estatuas = cli.Esferas.Count(e => e.Tipo == Protocol.CoisaDeEsfera.Estatua);
		Conferir(palco && chegou && copiou3 && sets >= 4 && postas == sets * 7 && naTela.Count == 7 && setsNaTela == 1 && estatuas == 1
				 && naTela.Select(e => e.Numero).Distinct().Count() == 7,
				 "E5. (o pedido 302) **EM NAMEK, COM VARIOS CACADORES, A TELA DO HOST TEM SETE ESFERAS E UMA ESTATUA**: as sete de cada set do "
				 + "planeta (o do servidor e a copia de cada cacador: quatro sets ou mais) estao em roda ao redor dele, e a tela so recebe as "
				 + $"sete da copia dele [{sets} set(s) e {postas} esfera(s) na roda; na tela {naTela.Count} de {setsNaTela} set(s) e {estatuas} "
				 + $"estatua(s); {srv.EsferasPorJogadorDeTeste}]");
		Fotografar("esferas-5-namek-sete-na-tela");

		// ------------------------------------------------------------ E6. as sete da tela, na mochila
		_falas.Clear();
		for (int i = 1; i <= 7; i++)
		{
			int ate = i;
			cli.SendVerbo("db_pegar");
			await Ate(() => _falas.Count(f => f.Contains("com você)", StringComparison.Ordinal)) >= ate, 3);
		}
		bool seteNaMao = Ouviu("(7/7 com você)");
		await Segundos(0.6);
		int sobraram = cli.Esferas.Count(EhEsfera);
		Conferir(seteNaMao && sobraram == 0,
				 "E6. **AS SETE DA TELA VAO PRA MOCHILA, E NAO SOBRA OITAVA**: sete `db_pegar` no lugar, o chat diz 7/7 e a tela fica sem esfera "
				 + $"pra pegar [{sobraram} na tela; {Ultimas()}]");
		Fotografar("esferas-6-sete-na-mochila");

		// ------------------------------------------------------------ E7. o Porunga sobe
		_falas.Clear();
		cli.SendVerbo("db_invocar");
		bool subiu = await Ate(() => srv.DragaoInvocadoPorDeTeste(eu) && cli.Esferas.Exists(e => e.Tipo == Protocol.CoisaDeEsfera.Dragao), 6);
		await Segundos(2.5);
		Conferir(subiu && !Ouviu("esferas estão reunidas"),
				 $"E7. **O PORUNGA SOBE**: com as sete na mochila o `db_invocar` invoca, e o jogo nao diz que faltam esferas [{Ultimas()}]");
		Fotografar("esferas-7-o-porunga-sobe");

		// ------------------------------------------------------------ E8. desligado, com o dragao de pe
		_falas.Clear();
		cli.SendVerbo(Jandirus.Server.GameServer.VerboDasEsferasPorJogador, "desligar");
		bool voltou = await Ate(() => !srv.EsferasPorJogadorDeTeste.Ligado && srv.EsferasPorJogadorDeTeste.Copias == 0
									  && !cli.Esferas.Exists(e => e.Tipo == Protocol.CoisaDeEsfera.Dragao) && cli.Esferas.Count(EhEsfera) == 7, 8);
		await Segundos(1.0);
		int setsEmNamek = srv.SetsNoPlanetaDeTeste(eu);
		bool asDoPorunga = cli.Esferas.Where(EhEsfera).All(e => e.Id / 10 == Jandirus.Core.Magic.Esferas.IdDoSetEterno);
		Conferir(voltou && setsEmNamek == 1 && asDoPorunga && !srv.DragaoInvocadoPorDeTeste(eu),
				 "E8. **DESLIGADO EM NAMEK, NAO SOBRA COPIA DO PORUNGA**: o dragao da copia vai embora, o planeta fica so com o set do servidor e "
				 + $"a tela volta a ter as sete dele [{setsEmNamek} set(s) em Namek; {cli.Esferas.Count(EhEsfera)} esfera(s) na tela, do "
				 + $"servidor: {asDoPorunga}; {srv.EsferasPorJogadorDeTeste}]");
		Fotografar("esferas-8-namek-desligado");
		srv.DesfazerOPalcoDoPorungaPorJogadorDeTeste();
	}

	/// <summary>Uma das sete no chao (sem as Black Star, que sao do servidor pra todos).</summary>
	private static bool EhEsfera(GameClient.EsferaInfo e) =>
		e.Tipo == Protocol.CoisaDeEsfera.Esfera && e.Id / 10 != Jandirus.Core.Magic.EsferasNegras.IdDoSet;

	private static IEnumerable<Node> Todos(Node raiz)
	{
		foreach (Node f in raiz.GetChildren())
		{
			yield return f;
			foreach (Node n in Todos(f)) yield return n;
		}
	}

	/// <summary>Rola o menu ate o controle aparecer inteiro na foto.</summary>
	private async Tarefa Mostrar(Control c)
	{
		for (Node? n = c.GetParent(); n != null; n = n.GetParent())
			if (n is ScrollContainer s) { s.EnsureControlVisible(c); break; }
		await Quadros(6);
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
		if (C is { } cli) cli.Falou -= AoFalar;
		foreach (string l in _linhas) GD.Print("[desferaslocais] " + l);
		GD.Print(_falhas.Count == 0 ? "[desferaslocais] ===== TUDO OK =====" : $"[desferaslocais] ===== {_falhas.Count} FALHA(S) =====");
		foreach (string f in _falhas) GD.Print("[desferaslocais]   - " + f);
		GetTree().Quit(_falhas.Count == 0 ? 0 : 1);
	}
}
