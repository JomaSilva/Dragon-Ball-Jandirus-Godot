using System.Collections;
using Godot;
using Jandirus.Core.Items;
using Jandirus.Core.World;
using Jandirus.Server;

namespace Jandirus.Client;

/// <summary>
/// O ROBO DOS ANIMAIS (`--diaganimais`) -- a ponta do CLIENTE do pedido do dono de 2026-10-10 (*"adicione
/// animais npcs (como lobos etc) (ja tem sprite deles nos assets...)"*). A regra inteira e medida pela bancada
/// do servidor (`--animaisteste`); o que ela nao ve e a TELA: se cada bicho e desenhado com a folha da especie
/// (e nao como um humano palido), sem cabelo nem olhos de gente por cima, se anda, se a carcaca fica tombada no
/// chao, se a tecla E a enxerga e se o menu de revistar abre com a carne.
///
/// O palco e do servidor (`GameServer.ZooDeTeste`): um bicho de cada especie em volta do host, os mansos numa
/// fileira ao norte e os bravos numa ao sul (quietos pelos primeiros segundos, pra foto). O resto e o jogo.
///
/// Rode com janela (no segundo monitor), no modo host, com BP de sobra pro host aguentar as mordidas:
///   --host --rede 8165 --campoteste 9 --horateste 0.5 --bpteste 3000000 --diaganimais
///   --raca Human --conta bancada_animais_d --nome Fotografo
/// As fotos saem em `user://animais-0N-*.png`.
///
/// (2026-12-05, o pedido 293) A TELA DE REVISTAR FECHA COM A ULTIMA CARNE: a F0 no fim do item 4, e as familias F1 (o fechamento do
/// servidor sozinho) e F2 (o `PeerLeft` da carcaca sozinho) no item 6, cada uma com o seu contra-exemplo.
/// </summary>
public partial class RoboDeAnimais : Node
{
	private int _ok, _falhou;
	private IEnumerator? _roteiro;
	private double _espera = 3.0;
	private bool _acabou;

	private void Afirmar(string nome, bool cond, string detalhe = "")
	{
		if (cond) { _ok++; GD.Print($"[danimais]   OK    {nome}" + (detalhe.Length > 0 ? $"   [{detalhe}]" : "")); }
		else { _falhou++; GD.PrintErr($"[danimais]   FALHA {nome}   [{detalhe}]"); }
	}

	public override void _Process(double delta)
	{
		if (_acabou) return;
		if (GameClient.Instance is not { Connected: true } || World.Instancia?.PosicaoLocal == null) return;

		_espera -= delta;
		if (_espera > 0) return;

		_roteiro ??= Roteiro().GetEnumerator();
		if (!_roteiro.MoveNext())
		{
			_acabou = true;
			GD.Print($"\n[danimais] ===== {_ok} OK, {_falhou} FALHA(S) =====");
			return;
		}
		_espera = _roteiro.Current is double d ? d : 0;
	}

	private void Fotografar(string nome)
	{
		Image? img = GetViewport()?.GetTexture()?.GetImage();
		if (img == null || img.IsEmpty()) { GD.Print("[danimais] sem foto (headless nao renderiza): rode com janela"); return; }
		string caminho = ProjectSettings.GlobalizePath($"user://{nome}.png");
		img.SavePng(caminho);
		GD.Print($"[danimais] foto {caminho}");
	}

	private static CharacterVisual? VisualDe(int id) =>
		World.Instancia?.CorpoDeTeste(id)?.GetNodeOrNull<CharacterVisual>("Visual");

	/// <summary>
	/// O quadro que o corpo esta mostrando: quantos pixels tem tinta (zero = folha vazia, ou pose que nao existe)
	/// e um carimbo do desenho (pra saber se ele MUDOU de um instante pro outro).
	/// </summary>
	private static (int Tinta, ulong Carimbo) Quadro(CharacterVisual vis)
	{
		if (vis.QuadroDoCorpoDeTeste() is not { } img) return (0, 0);
		int n = 0;
		ulong carimbo = 1469598103934665603UL;
		for (int y = 0; y < img.GetHeight(); y++)
			for (int x = 0; x < img.GetWidth(); x++)
			{
				Color c = img.GetPixel(x, y);
				if (c.A > 0.5f) n++;
				carimbo = (carimbo ^ c.ToRgba32()) * 1099511628211UL;
			}
		return (n, carimbo);
	}

	// (2026-12-18, o pedido 429) A folha vestida deve unir quatro cantos em cada passo. A assinatura comeca em y=256.
	private static bool DinoInteiro429(CharacterVisual? visual)
	{
		if (visual?.FolhaDoCorpo is not { } f || visual.DeslocamentoDoCorpo421 != new Vector2(0, -16)) return false;
		string[] direcoes = ["walk_south", "walk_north", "walk_east", "walk_west"];
		if (f.GetAnimationNames().Length != direcoes.Length) return false;
		for (int d = 0; d < direcoes.Length; d++)
		{
			string nome = direcoes[d];
			if (!f.HasAnimation(nome) || f.GetFrameCount(nome) != 4 || f.GetAnimationLoopMode(nome) != SpriteFrames.LoopMode.Linear) return false;
			for (int q = 0; q < 4; q++)
			{
				if (f.GetFrameTexture(nome, q) is not AtlasTexture a || a.Region != new Rect2(q * 64, d * 64, 64, 64)) return false;
				if (Math.Abs(f.GetFrameDuration(nome, q) / f.GetAnimationSpeed(nome) - 0.2) > 0.001) return false;
			}
		}
		return true;
	}

	private IEnumerable Roteiro()
	{
		GameClient cli = GameClient.Instance!;
		World mundo = World.Instancia!;
		if (GameServer.Instance is not { } srv) { Afirmar("(montagem) o robo roda no modo host", false); yield break; }

		// ------------------------------------------------------------ 1. o palco: um de cada especie
		srv.EmbateDeFoto_CeuLimpo(cli.LocalId);
		List<(int Id, string Nome, string Folha, bool Bravo)> zoo = srv.ZooDeTeste(cli.LocalId);
		Afirmar("(montagem) o palco pos um bicho de cada especie em volta do host, mansos e bravos",
				zoo.Count >= 4 && zoo.Exists(z => z.Bravo) && zoo.Exists(z => !z.Bravo),
				string.Join(", ", zoo.Select(z => z.Nome)));
		if (zoo.Count == 0) yield break;
		yield return 2.5;

		// ------------------------------------------------------------ 2. desenhados como bicho
		var errados = new List<string>();
		foreach ((int id, string nome, string folha, bool _) in zoo)
		{
			if (VisualDe(id) is not { } vis) { errados.Add($"{nome}: sem corpo na tela"); continue; }
			if (vis.FolhaDoCorpoDeTeste != folha) errados.Add($"{nome}: folha '{vis.FolhaDoCorpoDeTeste}'");
			if (vis.TemCabeloVisivelDeTeste) errados.Add($"{nome}: com cabelo");
			if (vis.OlhosVisiveisDeTeste) errados.Add($"{nome}: com olhos de gente");
			if (vis.RoupasNoCorpoDeTeste().Count > 0) errados.Add($"{nome}: com roupa");
			if (Math.Abs(vis.RotationDegrees) > 1f) errados.Add($"{nome}: vivo e girado {vis.RotationDegrees:0} graus");
			int tinta = Quadro(vis).Tinta;
			if (tinta < 40) errados.Add($"{nome}: quadro vazio na pose '{vis.PoseDeTeste}' ({tinta} px)");
		}
		Afirmar("**CADA BICHO E DESENHADO COM A FOLHA DA ESPECIE**, com tinta no quadro, de pe, e sem cabelo, olhos ou roupa de gente por cima",
				errados.Count == 0, string.Join(" | ", errados));
		foreach (string folha in new[] { "TRex", "Triceratops" })
		{
			var dino = zoo.Find(z => z.Folha == $"res://Assets/Sprites/Saga429/{folha}.tres");
			Afirmar($"D429.7 {folha} centralizado, quatro passos por direcao, sem a assinatura na animacao",
				dino.Id != 0 && DinoInteiro429(VisualDe(dino.Id)));
		}
		// (2026-12-18, o pedido 429) A mira do canto cobria os chifres do triceratops.
		var hud429 = Hud.Instancia;
		var chat429 = Chat.Instancia;
		bool painel429 = hud429?.Visible == true, fala429 = chat429?.Visible == true;
		if (hud429 != null) hud429.Visible = false;
		if (chat429 != null) chat429.Visible = false;
		// (2026-12-18, o pedido 429) A fileira termina a direita do jogador. Incluir a cauda do ultimo animal.
		var normal429 = GetViewport().GetCamera2D();
		var foto429 = new Camera2D { Position = (mundo.PosicaoDesenhadaDe(cli.LocalId) ?? Vector2.Zero)
			+ new Vector2(48, -20), Zoom = Vector2.One * 2.5f };
		mundo.AddChild(foto429);
		foto429.MakeCurrent();
		yield return 0.15;
		Fotografar("animais-01-um-de-cada-especie");
		normal429?.MakeCurrent();
		foto429.QueueFree();
		if (hud429 != null) hud429.Visible = painel429;
		if (chat429 != null) chat429.Visible = fala429;

		// ------------------------------------------------------------ 3. andando
		var antes = new Dictionary<int, Vector2>();
		var desenhos = new Dictionary<int, HashSet<ulong>>();
		foreach ((int id, string _, string _, bool _) in zoo)
		{
			if (mundo.PosicaoDesenhadaDe(id) is { } p) antes[id] = p;
			desenhos[id] = [];
		}
		var andou = new HashSet<int>();
		for (int i = 0; i < 140; i++)
		{
			yield return 0.1;
			foreach ((int id, string _, string _, bool _) in zoo)
			{
				if (mundo.PosicaoDesenhadaDe(id) is { } p && antes.TryGetValue(id, out Vector2 a) && p.DistanceTo(a) > 12f) andou.Add(id);
				if (VisualDe(id) is { } vis) desenhos[id].Add(Quadro(vis).Carimbo);
			}
		}
		// (DOIS TERCOS de quem andou, e nao todos: a amostra e a cada decimo de segundo, e um passo curto -- doze
		// pixels sao um setimo de segundo andando -- cabe inteiro dentro de UM quadro de uma caminhada de dois.)
		int animaram = zoo.Count(z => andou.Contains(z.Id) && desenhos[z.Id].Count >= 2);
		Afirmar("**ELES ANDAM NA TELA**: em catorze segundos a maioria saiu do lugar, e quem andou trocou de quadro (a caminhada anima)",
				andou.Count * 2 >= zoo.Count && animaram * 3 >= andou.Count * 2,
				$"{andou.Count} de {zoo.Count} andaram; {animaram} deles mostraram mais de um quadro");
		string? quemMordeu = srv.QuemMordeuDeTeste(cli.LocalId);
		Afirmar("...e um BRAVO veio ate o host e mordeu (os mansos, nao)",
				quemMordeu != null && zoo.Exists(z => z.Bravo && z.Nome == quemMordeu), quemMordeu ?? "ninguem mordeu");
		Fotografar("animais-02-pastando-e-mordendo");

		// ------------------------------------------------------------ 4. o abate, a carcaca e a tecla E
		(int Id, string Nome, string Folha, bool Bravo) caca = zoo.Find(z => !z.Bravo && z.Nome == "Vaca");
		if (caca.Id == 0) caca = zoo.Find(z => !z.Bravo);
		// (Os outros saem do palco: a foto do menu nao pode ter um leao mordendo o fotografo.)
		srv.LimparZooDeTeste(caca.Id);
		yield return 0.6;
		Afirmar("(montagem) o servidor abateu o bicho ao lado do host, em nome dele", srv.AbaterDeTeste(caca.Id, cli.LocalId), caca.Nome);
		yield return 1.5;

		(int Id, int Carne, Vec2 Onde)? carcaca = srv.CarcacaDeTeste(caca.Nome);
		Afirmar("o bicho abatido SAIU da tela e a CARCACA entrou no lugar",
				carcaca != null && mundo.CorpoDeTeste(caca.Id) == null && mundo.CorpoDeTeste(carcaca.Value.Id) != null,
				carcaca == null ? "o servidor nao tem a carcaca" : $"carcaca #{carcaca.Value.Id}");
		if (carcaca is not { } c) yield break;
		CharacterVisual? visDaCarcaca = VisualDe(c.Id);
		Afirmar("**A CARCACA E O MESMO BICHO, TOMBADO**: a folha da especie, girada de lado (um bicho morto nao pode parecer um vivo parado)",
				visDaCarcaca != null && visDaCarcaca.FolhaDoCorpoDeTeste == caca.Folha
				&& Math.Abs(Math.Abs(visDaCarcaca.RotationDegrees) - 90f) < 1f && Quadro(visDaCarcaca).Tinta >= 40,
				visDaCarcaca == null ? "sem corpo" : $"folha '{visDaCarcaca.FolhaDoCorpoDeTeste}', girada {visDaCarcaca.RotationDegrees:0} graus");

		Vector2 eu = mundo.PosicaoDesenhadaDe(cli.LocalId) ?? Vector2.Zero;
		(int Id, string Nome, Vector2 Onde)? naMao = mundo.CaidoPerto(eu, Jandirus.Core.Tech.Interacoes.Alcance, cli.CadaverPerto);
		Afirmar("**A TECLA E ENXERGA A CARCACA** (o alvo de revistar do menu), e o servidor nao a oferece pra enterrar",
				naMao?.Id == c.Id && cli.CadaverPerto != c.Id, naMao == null ? "nenhum caido ao alcance" : $"#{naMao.Value.Id} '{naMao.Value.Nome}'");
		Fotografar("animais-03-a-carcaca-no-chao");

		// o gesto do menu: o mesmo verbo que a tecla E manda
		cli.Falou += AoOuvir;   // (o pedido 293) o aviso de ninguem nocauteado, se vier
		cli.SendVerbo(Saque.Verbo);
		yield return 1.2;
		// (2026-10-13) quem desenha o saque e a tela da mochila, aberta na "mochila" da carcaca -- ver `TelaDeInventario.AbrirSaque`
		(bool Aberto, int Itens, string Titulo) menu = TelaDeInventario.Instancia?.SaqueDeTeste ?? (false, 0, "sem tela");
		Afirmar("**A TELA DE REVISTAR ABRE COM A CARNE**", menu.Aberto && menu.Itens == 1 && menu.Titulo.StartsWith("MOCHILA DE", StringComparison.Ordinal),
				$"aberto={menu.Aberto}, {menu.Itens} item(ns), titulo '{menu.Titulo}'");
		Fotografar("animais-04-revistar-a-carcaca");

		int carneAntes = cli.Mochila.Quantos(CatalogoDeItens.Carne);
		for (int i = 0; i < c.Carne; i++)
		{
			// (mais que o respiro entre um item e outro -- `Saque.SegundosEntreSaques` --, senao o servidor
			// responde "um de cada vez" e o pedaco fica)
			cli.SendVerbo(Saque.Verbo, CatalogoDeItens.Carne);
			yield return Saque.SegundosEntreSaques + 0.5;
		}
		Afirmar("**A CARNE VAI PRA MOCHILA DO JOGADOR**, pedaco por pedaco, e a carcaca vazia some da tela",
				cli.Mochila.Quantos(CatalogoDeItens.Carne) == carneAntes + c.Carne && mundo.CorpoDeTeste(c.Id) == null,
				$"{cli.Mochila.Quantos(CatalogoDeItens.Carne) - carneAntes} de {c.Carne} na mochila");

		// (2026-12-05, o pedido 293) A TELA FECHA COM A ULTIMA CARNE. O dono: *"quando vc pega a ultima carne o jogo ainda diz q tem carne e ao
		// clicar ... fala q n tem corpo perto e o menu fecha"*. Fechada agora, e fechada nos 10 quadros seguintes; se ainda estiver aberta (o
		// jogo de antes), o robo faz o gesto do dono -- clica na carne que sobrou na foto -- e o aviso de ninguem nocauteado chega.
		bool abertaDepois = TelaDeInventario.Instancia?.SaqueDeTeste.Aberto ?? false;
		for (int q = 0; q < 10 && !abertaDepois; q++)
		{
			yield return 0;
			abertaDepois = TelaDeInventario.Instancia?.SaqueDeTeste.Aberto ?? false;
		}
		Afirmar("F0. **A TELA FECHA COM A ULTIMA CARNE**: logo depois de a carcaca esvaziar, e fica fechada por 10 quadros", !abertaDepois,
				$"aberta {abertaDepois}; o que a tela ainda mostrava: '{string.Join(", ", TelaDeInventario.Instancia?.RotulosDoSaqueDeTeste() ?? [])}'");
		if (abertaDepois && TelaDeInventario.Instancia?.RotulosDoSaqueDeTeste() is [string sobra, ..])
		{
			TelaDeInventario.Instancia.LevarDoSaqueDeTeste(sobra);
			yield return 1.6;
		}
		Afirmar("F0b. ...e o jogador nao ouve que nao ha ninguem nocauteado (nenhum clique numa carne que ja saiu)",
				!_ouvido.Exists(t => t.Contains("nocauteado ao seu alcance", StringComparison.Ordinal)), string.Join(" | ", _ouvido.TakeLast(3)));
		ItemDef? def = CatalogoDeItens.Get(CatalogoDeItens.Carne);
		Afirmar("a carne tem ficha e ARTE no cliente (o icone da mochila)", def != null && ResourceLoader.Exists(def.Arte), def?.Arte ?? "sem ficha");

		// ------------------------------------------------------------ 5. comer
		srv.EsvaziarEstomagoDeTeste(cli.LocalId);
		cli.SendVerbo("item_comer", CatalogoDeItens.Carne);
		yield return 1.2;
		Afirmar("**COMER A CARNE** pela porta da mochila: um pedaco a menos, e o estomago enche bastante",
				cli.Mochila.Quantos(CatalogoDeItens.Carne) == carneAntes + c.Carne - 1 && srv.NutricaoDeTeste(cli.LocalId) >= 25,
				$"nutricao {srv.NutricaoDeTeste(cli.LocalId):0.#}");
		Fotografar("animais-05-depois-da-caca");
		srv.LimparZooDeTeste(0);

		// ------------------------------------------------------------ 6. (2026-12-05, o pedido 293) quem fecha a tela, cada um sozinho
		// No jogo as duas portas fecham a tela de quem tira a ultima carne: o `S2C.Saque` de id zero do servidor e o `S2C.PeerLeft` da
		// carcaca desfeita (o complemento do cliente, `TelaDeInventario.AoSairDoMundo`). A F0 passa com qualquer uma; aqui cada uma e
		// provada com a outra desligada pelo botao dela, e cada contra-exemplo desliga as duas.
		TelaDeInventario.Instancia?.Fechar();
		TelaDeInventario.CorpoSomeSemFecharDeTeste = true;   // palco: so a linha do servidor pode fechar
		try { foreach (object passo in TirarTudo(srv, cli, "Ovelha")) yield return passo; }
		finally { TelaDeInventario.CorpoSomeSemFecharDeTeste = false; }
		Afirmar("F1. **O SERVIDOR FECHA A TELA DE QUEM TIROU A ULTIMA CARNE** (sem a ajuda do cliente)", _abriu && !_aindaAberta, _medida);

		TelaDeInventario.Instancia?.Fechar();
		TelaDeInventario.CorpoSomeSemFecharDeTeste = true;
		srv.SaqueVazioNaoFechaDeTeste = true;
		try { foreach (object passo in TirarTudo(srv, cli, "Galinha")) yield return passo; }
		finally { TelaDeInventario.CorpoSomeSemFecharDeTeste = false; srv.SaqueVazioNaoFechaDeTeste = false; }
		Afirmar("(defeito injetado: a carcaca esvaziada some sem mandar fechar) a mesma regua F1 REPROVA -- a tela fica aberta",
				_abriu && _aindaAberta, _medida);

		TelaDeInventario.Instancia?.Fechar();
		foreach (object passo in SumirComATelaAberta(srv, cli, "Sapo")) yield return passo;
		Afirmar("F2. **O CORPO QUE SAI DO MUNDO FECHA A TELA DELE** (a carcaca desfeita por fora, sem o fechamento do servidor)",
				_abriu && !_aindaAberta, _medida);

		TelaDeInventario.Instancia?.Fechar();
		TelaDeInventario.CorpoSomeSemFecharDeTeste = true;
		try { foreach (object passo in SumirComATelaAberta(srv, cli, "Tartaruga")) yield return passo; }
		finally { TelaDeInventario.CorpoSomeSemFecharDeTeste = false; }
		Afirmar("(defeito injetado: a tela ignora o corpo que saiu do mundo) a mesma regua F2 REPROVA -- a tela fica aberta",
				_abriu && _aindaAberta, _medida);

		TelaDeInventario.Instancia?.Fechar();
		cli.Falou -= AoOuvir;
		srv.LimparZooDeTeste(0);
	}

	// =====================================================================
	// (2026-12-05, o pedido 293) AS FAMILIAS DA TELA QUE FECHA
	// =====================================================================
	/// <summary>Os avisos do sistema ouvidos desde o revistar da carcaca (o "nao ha ninguem nocauteado ao seu alcance").</summary>
	private readonly List<string> _ouvido = [];

	private void AoOuvir(Jandirus.Net.Protocol.Fala canal, string autor, string texto)
	{
		if (canal == Jandirus.Net.Protocol.Fala.Sistema) _ouvido.Add(texto);
	}

	/// <summary>O que a ultima familia mediu: a tela abriu na carcaca, ainda estava aberta no fim do prazo, e a linha do relatorio.</summary>
	private bool _abriu, _aindaAberta;
	private string _medida = "";
	private (int Id, int Carne, string Nome)? _nova;

	/// <summary>Quanto se espera a tela abrir (o verbo vai e a lista volta) e fechar (o ultimo pacote chega).</summary>
	private const double PrazoDaTela = 3.0;

	private static bool TelaAberta => TelaDeInventario.Instancia?.SaqueDeTeste.Aberto ?? false;

	/// <summary>UMA CARCACA NOVA ao lado do host: um bicho do palco (a especie pedida, ou outro manso), abatido em nome dele.</summary>
	private IEnumerable CarcacaNova(GameServer srv, GameClient cli, string especie)
	{
		_nova = null;
		List<(int Id, string Nome, string Folha, bool Bravo)> zoo = srv.ZooDeTeste(cli.LocalId);
		(int Id, string Nome, string Folha, bool Bravo) bicho = zoo.Find(z => !z.Bravo && z.Nome == especie);
		if (bicho.Id == 0) bicho = zoo.Find(z => !z.Bravo);
		srv.LimparZooDeTeste(bicho.Id);
		if (bicho.Id == 0) yield break;
		yield return 0.6;
		if (!srv.AbaterDeTeste(bicho.Id, cli.LocalId)) yield break;
		for (double prazo = PrazoDaTela; prazo > 0 && srv.CarcacaDeTeste(bicho.Nome) == null; prazo -= 0.1) yield return 0.1;
		if (srv.CarcacaDeTeste(bicho.Nome) is not { } c) yield break;
		// a carcaca chega a tela do cliente antes do revistar (o mesmo caminho da tecla E)
		for (double prazo = PrazoDaTela; prazo > 0 && World.Instancia?.CorpoDeTeste(c.Id) == null; prazo -= 0.1) yield return 0.1;
		_nova = (c.Id, c.Carne, bicho.Nome);
	}

	/// <summary>Abre a tela na carcaca nova pelo verbo da tecla E e espera ela abrir NELA (e nao num caido que esteja mais perto).
	/// `_abriu` diz se abriu.</summary>
	private IEnumerable AbrirNaCarcaca(GameClient cli, int idDaCarcaca)
	{
		cli.SendVerbo(Saque.Verbo);
		for (double prazo = PrazoDaTela; prazo > 0 && !NaCarcaca(idDaCarcaca); prazo -= 0.1) yield return 0.1;
		_abriu = NaCarcaca(idDaCarcaca);
	}

	private static bool NaCarcaca(int id) => TelaAberta && TelaDeInventario.Instancia?.CaidoDoSaqueDeTeste == id;

	/// <summary>Espera a tela fechar, com prazo. `_aindaAberta` diz se ela continuou aberta.</summary>
	private IEnumerable EsperarFechar()
	{
		for (double prazo = PrazoDaTela; prazo > 0 && TelaAberta; prazo -= 0.1) yield return 0.1;
		_aindaAberta = TelaAberta;
	}

	/// <summary>A FAMILIA F1: uma carcaca nova, a tela aberta nela, e toda a carne tirada, um pedaco por vez (o respiro do servidor).</summary>
	private IEnumerable TirarTudo(GameServer srv, GameClient cli, string especie)
	{
		_abriu = _aindaAberta = false;
		_medida = "sem carcaca";
		foreach (object passo in CarcacaNova(srv, cli, especie)) yield return passo;
		if (_nova is not { } n) yield break;
		foreach (object passo in AbrirNaCarcaca(cli, n.Id)) yield return passo;
		if (!_abriu) { _medida = $"carcaca #{n.Id}: a tela nao abriu"; yield break; }
		for (int i = 0; i < n.Carne; i++)
		{
			cli.SendVerbo(Saque.Verbo, CatalogoDeItens.Carne);
			yield return Saque.SegundosEntreSaques + 0.5;
		}
		foreach (object passo in EsperarFechar()) yield return passo;
		_medida = $"carcaca #{n.Id} ({n.Nome}) com {n.Carne} carne(s); ainda no servidor {srv.CarcacaDeTeste(n.Nome) != null}; tela aberta no fim {_aindaAberta}";
	}

	/// <summary>A FAMILIA F2: uma carcaca nova, a tela aberta nela, e a carcaca desfeita POR FORA (`DesfazerCarcacaDeTeste`, a porta unica
	/// `DesfazerOCadaver`, que manda o `PeerLeft` e nao fecha tela nenhuma) -- o que o teto, o dano, o prazo ou outro jogador fariam.</summary>
	private IEnumerable SumirComATelaAberta(GameServer srv, GameClient cli, string especie)
	{
		_abriu = _aindaAberta = false;
		_medida = "sem carcaca";
		foreach (object passo in CarcacaNova(srv, cli, especie)) yield return passo;
		if (_nova is not { } n) yield break;
		foreach (object passo in AbrirNaCarcaca(cli, n.Id)) yield return passo;
		if (!_abriu) { _medida = $"carcaca #{n.Id}: a tela nao abriu"; yield break; }
		bool desfez = srv.DesfazerCarcacaDeTeste(n.Id);
		foreach (object passo in EsperarFechar()) yield return passo;
		_medida = $"carcaca #{n.Id} ({n.Nome}) desfeita {desfez}; saiu da tela {World.Instancia?.CorpoDeTeste(n.Id) == null}; tela aberta no fim {_aindaAberta}";
		if (!desfez) _abriu = false;   // sem a carcaca desfeita a medida nao vale
	}

	/// <summary>Nenhum botao de defeito nem ouvido sobrevive ao robo (o roteiro pode ser cortado no meio de uma familia).</summary>
	public override void _ExitTree()
	{
		TelaDeInventario.CorpoSomeSemFecharDeTeste = false;
		if (GameServer.Instance is { } srv) srv.SaqueVazioNaoFechaDeTeste = false;
		if (GameClient.Instance is { } cli) cli.Falou -= AoOuvir;
	}
}
