using Godot;
using Jandirus.Core.Npc;
using Jandirus.Core.World;
using Jandirus.Net;
using Tarefa = System.Threading.Tasks.Task;

namespace Jandirus.Client;

// (2026-12-18, o pedido 429) As artes em tamanho de jogo, com os dados entregues pelo servidor ao cliente.
public partial class RoboDasArtes429 : Node
{
	private int _ok, _falhas;
	public override void _Ready() => _ = Rodar();

	private void Prova(bool certo, string caso)
	{
		if (certo) _ok++; else _falhas++;
		GD.Print("[artes429]   " + (certo ? "OK " : "FALHA ") + caso);
	}

	private async Tarefa Foto(string nome, Vector2 centro, float zoom)
	{
		// A captura limpa esconde as camadas de HUD e chat apenas no palco.
		Jandirus.Server.GameServer.Instance!.EmbateDeFoto_CeuLimpo(GameClient.Instance!.LocalId);
		if (Chat.Instancia != null) Chat.Instancia.Visible = false;
		if (Hud.Instancia != null) Hud.Instancia.Visible = false;
		var anterior = GetViewport().GetCamera2D();
		var foto = new Camera2D { Position = centro, Zoom = Vector2.One * zoom };
		World.Instancia!.AddChild(foto);
		foto.MakeCurrent();
		await Segundos(1.7);
		using var img = GetViewport().GetTexture().GetImage();
		if (nome == "05-enma")
		{
			// (2026-12-18, o pedido 429) O no podia estar visivel na arvore e ainda assim o veu cobria o juiz.
			int roxos = 0;
			int mx = img.GetWidth() / 2, my = img.GetHeight() / 2;
			for (int y = my - 104; y < my + 8; y++)
				for (int x = mx - 80; x < mx + 92; x++)
				{
					Color cor = img.GetPixel(x, y);
					if (cor.B > .31f && cor.B > cor.R * 1.1f && cor.R > cor.G * 1.15f) roxos++;
				}
			var mundo = World.Instancia!;
			Prova(roxos > 250 && !mundo.VeuDeTeste.Breu(175, 366) && mundo.CelulaSobTeto(175, 366),
				"A429.9. Enma visivel da frente do balcao, teto preservado, pixels roxos " + roxos);
		}
		Prova(img.SavePng("user://arte429-" + nome + ".png") == Error.Ok, "foto " + nome);
		anterior?.MakeCurrent();
		foto.QueueFree();
	}

	private async Tarefa Rodar()
	{
		try { await Percurso(); }
		catch (Exception e) { Prova(false, e.ToString()); }
		GD.Print($"[artes429] ===== {_ok} OK, {_falhas} FALHA(S) =====");
		GetTree().Quit(_falhas == 0 ? 0 : 1);
	}

	private async Tarefa Percurso()
	{
		await Ate(() => GameClient.Instance is { Connected: true, LocalId: > 0 } && World.Instancia != null
			&& Jandirus.Server.GameServer.Instance != null, 60);
		var cli = GameClient.Instance!;
		var srv = Jandirus.Server.GameServer.Instance!;
		int eu = cli.LocalId;
		await Ate(() => Aquecimento.Terminou && Aquecimento.Ensaiou, 45);
		await Ate(() => NaTela(cli, ZoneKey.Premade("Earth")), 30);
		srv.EmbateDeFoto_CeuLimpo(eu);
		// (2026-12-21, o pedido 480) --diagartes429 --enma480 vai direto ao balcao e fotografa um ciclo completo.
		if (OS.GetCmdlineArgs().Contains("--enma480"))
		{
			await Enma(cli, srv, eu, ciclo: true);
			return;
		}
		string Corpo(int id) => World.Instancia?.CorpoDeTeste(id)?.GetNodeOrNull<CharacterVisual>("Visual")?.FolhaDoCorpoDeTeste ?? "";
		NinePatchRect? Arena() => Achar<NinePatchRect>(World.Instancia!, n => n.Name == "ArenaDoCell429" && n.IsVisibleInTree());
		Prova(Arena() == null, "A429.1. antes dos Jogos o terreno esta livre");
		var (piso, voltar) = srv.FotoArenaCell429(eu);
		try
		{
			await Ate(() => Arena() != null, 20);
			Prova(Arena()?.Texture?.GetSize() == new Vector2(352, 384), "A429.2. tablado dos Jogos do Cell");
			// (2026-12-18, o pedido 441) A folha continua pequena. Conferir o piso renderizado e seus limites no mundo.
			Prova(Arena() is { } palco && palco.Size == new Vector2(1280, 1392)
				&& palco.Position + new Vector2(640, 728) == new Vector2(piso.X, piso.Y)
				&& palco.AxisStretchHorizontal == NinePatchRect.AxisStretchMode.Tile && palco.AxisStretchVertical == NinePatchRect.AxisStretchMode.Tile,
				"A441.1. o topo do piso coincide com a primeira linha valida e a frente com a primeira linha de fora");
			await Foto("01-arena", new Vector2(piso.X, piso.Y - 32), 0.32f);
		}
		finally { voltar(); }
		await Segundos(1);
		foreach (bool terra in new[] { false, true })
		{
			// (2026-12-18, o pedido 429) A montagem falha se a nave chegou antes da hora ou nao chegou.
			// Registrar a falha e ainda verificar as outras zonas, inclusive o balcao do Outro Mundo.
			if (srv.PalcoGN_Foto429(eu, terra) is not { } p)
			{
				Prova(false, "A429.3. falhou o desembarque em " + (terra ? "Earth" : "Namek"));
				continue;
			}
			var z = ZoneKey.Premade(terra ? "Earth" : "Namek");
			await Ate(() => NaTela(cli, z) && Obra("nave-freeza.tres") != null, 25);
			var onde = new Vector2(p.Nave.X, p.Nave.Y);
			Prova(NaTela(cli, z) && Obra("nave-freeza.tres") != null, "A429.3. nave na zona " + z);
			if (terra)
			{
				await Ate(() => Corpo(p.Mecha).Length > 0 && Corpo(p.Cold).Length > 0, 8);
				Prova(Corpo(p.Mecha).EndsWith("Changling - Mecha.tres"), "A429.4. Mecha Freeza " + Corpo(p.Mecha));
				Prova(Corpo(p.Cold).EndsWith("Changling - Form 2.tres"), "A429.5. King Cold " + Corpo(p.Cold));
				await Foto("04-terra", onde + new Vector2(0, -56), 2f);
				await Foto("04-dupla", onde + new Vector2(0, 10), 5f);
				continue;
			}
			await Foto("02-namek", onde + new Vector2(0, -72), 2f);
			// Nao carregar a faixa da chegada de Cui para as imagens do Porunga e da visita silenciosa a Terra.
			await Ate(() => CenaDaChegada.NaTelaDeTeste == null, 12);
			await Foto("02b-namek-pouso", onde + new Vector2(0, -72), 2f);
			var dragao = new EsferaDesenhada { Tipo = Protocol.CoisaDeEsfera.Dragao, Folha = "porunga", Position = onde + new Vector2(284, 72) };
			World.Instancia!.AddChild(dragao);
			await Quadros(4);
			var desenho = Achar<AnimatedSprite2D>(dragao, n => n.Animation == "porunga");
			Prova(desenho?.Scale == Vector2.One * 2 && desenho.SpriteFrames.GetFrameTexture("porunga", 0).GetSize() == new Vector2(120, 174)
				&& EsferaDesenhada.EscalaDoDragao("shenron") == 1, "A429.6. Porunga inteiro, escala do Shenron preservada");
			await Foto("03-porunga", dragao.Position + new Vector2(32, -156), 1.5f);
			dragao.QueueFree();
		}
		await Enma(cli, srv, eu, ciclo: false);
	}

	private static ObraDesenhada? Obra(string fim) => Achar<ObraDesenhada>(World.Instancia!, o => o.Arte.EndsWith(fim) && o.IsVisibleInTree());

	private async Tarefa Enma(GameClient cli, Jandirus.Server.GameServer srv, int eu, bool ciclo)
	{
		srv.PalcoV30_MortoAoLadoDoEnma(eu, 0);
		await Ate(() => NaTela(cli, ZoneKey.Premade(Alem.ZonaDoOutroMundo)) && Obra("/enma.tres") != null, 30);
		var juiz = Obra("/enma.tres");
		Prova(juiz?.Pixel == new Vector2(-48, 0), "A429.7. Enma e mesa ancorados na cadeira");
		var decor = Achar<TileMapLayer>(World.Instancia!, n => n.Name == "Decor");
		Prova(decor != null && Enumerable.Range(174, 4).All(x => decor.GetCellSourceId(new Vector2I(x, 367)) == -1),
			"A429.8. sem a mesa antiga por baixo da nova");
		if (juiz == null) return;
		Vector2 base429 = juiz.GlobalPosition;
		Vector2 centro429 = base429 + new Vector2(32, -100);
		await Foto("05-enma", centro429, 2f);
		Prova(juiz.ZIndex == 0 && juiz.GetParent() is Node2D { YSortEnabled: true }
			&& World.Instancia!.PosicaoLocal is { } frente && frente.Y > base429.Y && frente.Y - base429.Y <= 32,
			"A429.10. jogador na frente da mesa, ao alcance do E e acima do tampo");
		if (ciclo) await Ciclo480(juiz, cli);
		srv.PalcoV30_MortoAoLadoDoEnma(eu, 0, atras429: true);
		bool atras = await Ate(() => NaTela(cli, ZoneKey.Premade(Alem.ZonaDoOutroMundo)) && Obra("/enma.tres") != null
			&& World.Instancia!.PosicaoLocal is { } pos && pos.Y < base429.Y - 64, 10);
		Prova(atras, "A429.11. passagem livre atras do Enma, rumo a porta");
		await Foto("06-enma-porta", centro429, 2f);
	}

	// (2026-12-21, o pedido 480) Os quadros 1 e 3 sao iguais. Conferir a piscada na tela e o retorno pelo indice do sprite vivo.
	private async Tarefa Ciclo480(ObraDesenhada juiz, GameClient cli)
	{
		var sprite = Achar<AnimatedSprite2D>(juiz, n => n.Animation == "default");
		if (sprite == null) { Prova(false, "E480.1. Enma sem sprite"); return; }
		var folha = sprite.SpriteFrames;
		int[] decimos = [10, 2, 25];
		Prova(!sprite.Centered && sprite.Position + sprite.Offset == new Vector2(-50, -150) && sprite.Scale == Vector2.One,
			"E480.1. margens do novo DMI compensadas, mesma base visivel da mesa");
		Prova(sprite.IsPlaying() && sprite.SpeedScale == 1 && folha.GetAnimationSpeed("default") == 10
			&& folha.GetAnimationLoopMode("default") == SpriteFrames.LoopMode.Linear && folha.GetFrameCount("default") == 3
			&& Enumerable.Range(0, 3).All(i => folha.GetFrameDuration("default", i) == decimos[i]
				&& folha.GetFrameTexture("default", i) is AtlasTexture quadro && quadro.Atlas.GetSize() == new Vector2(326, 290)
				&& quadro.Region == new Rect2(i % 2 * 163, i / 2 * 145, 163, 145)),
			"E480.2. tres quadros 163x145 do King Yemma, 10/2/25 decimos em ciclo");

		var anterior = GetViewport().GetCamera2D();
		var foto = new Camera2D { Position = juiz.GlobalPosition + new Vector2(32, -64), Zoom = Vector2.One * 3 };
		World.Instancia!.AddChild(foto);
		foto.MakeCurrent();
		var menu = MenuDeInteracao.Instancia;
		bool visivel = menu?.Visible == true;
		try
		{
			if (menu != null) menu.Visible = false;
			await Quadros(3);
			// Observar a troca real depois do desenho. O teste nao altera o relogio, o quadro ou a velocidade.
			int indice = 0, anteriorQuadro = sprite.Frame;
			float[] luz = new float[4];
			ulong limite = Time.GetTicksMsec() + 15000, inicio = 0;
			while (indice < 4 && Time.GetTicksMsec() < limite)
			{
				await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
				int atual = sprite.Frame, antes = anteriorQuadro;
				anteriorQuadro = atual;
				if (atual == antes || atual != indice % 3 || (indice == 0 && antes != 2)) continue;
				ulong agora = Time.GetTicksMsec();
				if (indice == 0) inicio = agora;
				using var img = GetViewport().GetTexture().GetImage();
				Vector2 olho = sprite.GetGlobalTransformWithCanvas() * (sprite.Offset + new Vector2(78.5f, 21.5f));
				olho *= new Vector2(img.GetWidth(), img.GetHeight()) / GetViewport().GetVisibleRect().Size;
				luz[indice] = img.GetPixel((int)olho.X, (int)olho.Y).G;
				Prova(img.SavePng($"user://enma480-{indice + 1}.png") == Error.Ok,
					$"E480.3. foto {indice + 1}, quadro {atual}, {agora - inicio} ms, verde do olho {luz[indice]:F2}");
				indice++;
			}
			Prova(indice == 4 && luz[0] > luz[1] + .1f && luz[2] > luz[1] + .1f && luz[3] > luz[1] + .1f,
				"E480.4. Enma pisca, reabre os olhos e volta ao primeiro quadro");
			if (menu == null) { Prova(false, "E480.5. sem menu de interacao"); return; }
			menu.Visible = visivel;
			foto.Position = juiz.GlobalPosition + new Vector2(220, -64);
			foto.Zoom = Vector2.One * 2;
			await Interacao480(cli, menu);
		}
		finally
		{
			if (menu != null) menu.Visible = visivel;
			anterior?.MakeCurrent();
			foto.QueueFree();
		}
	}

	private async Tarefa Interacao480(GameClient cli, MenuDeInteracao menu)
	{
		const string botao = "Ouvir o Enma";
		await Quadros(3);
		await Ate(() => menu.DicaNaTela.Contains("Enma"), 10);
		menu.TocarE422DeTeste();
		bool abriu = await Ate(() => menu.NaTela && menu.BotoesDesenhados().Contains(botao), 4);
		Prova(abriu, "E480.5. tecla E na frente do balcao abre o menu do Enma");
		if (!abriu) return;
		await Quadros(3);
		using var img = GetViewport().GetTexture().GetImage();
		Prova(img.SavePng("user://enma480-menu.png") == Error.Ok, "E480.6. foto da interacao");
		bool ouvi = false;
		void Ouvir(Protocol.Fala canal, string quem, string texto)
		{
			if (canal == Protocol.Fala.Sistema && texto.Contains("15 minutos")) ouvi = true;
		}
		cli.Falou += Ouvir;
		try { Prova(menu.ApertarDesenhado(botao) && await Ate(() => ouvi, 5), "E480.7. Enma responde ao jogador"); }
		finally { cli.Falou -= Ouvir; }
	}

	private static bool NaTela(GameClient cli, ZoneKey z) =>
		cli.Zone.Equals(z) && World.Instancia?.ZonaMontadaDeTeste == z.Hash && TelaDeCarregamento.Instancia?.NoAr != true;

	private static N? Achar<N>(Node raiz, Func<N, bool> serve) where N : Node
	{
		if (raiz is N n && !n.IsQueuedForDeletion() && serve(n)) return n;
		foreach (Node filho in raiz.GetChildren())
			if (Achar(filho, serve) is { } achado) return achado;
		return null;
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
