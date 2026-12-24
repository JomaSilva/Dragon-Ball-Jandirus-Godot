#if DEBUG
using Godot;
using Jandirus.Core.Appearance;
using Jandirus.Core.Races;
using Jandirus.Net;
using Jandirus.Server;
using Tarefa = System.Threading.Tasks.Task;

namespace Jandirus.Client;

// (2026-12-20, o pedido 466) Conferir as duas portas do editor, a resposta da zona e os pixels de cada corpo.
internal partial class RoboDasCoresFrost466 : Node
{
	private int _ok, _erros;
	public override void _Ready() => _ = Rodar();
	private void Prova(bool passou, string oque)
	{
		if (passou) _ok++; else _erros++;
		GD.Print($"[cores466] {(passou ? "ok" : "FALHA")} {oque}");
	}

	private async Tarefa Quadros(int n)
	{
		for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
	}

	private async System.Threading.Tasks.Task<bool> Ate(Func<bool> ok, int segundos)
	{
		ulong fim = Time.GetTicksMsec() + (ulong)segundos * 1000;
		while (!ok() && Time.GetTicksMsec() < fim) await Quadros(1);
		return ok();
	}

	private void Foto(string nome)
	{
		using var im = GetViewport().GetTexture().GetImage();
		Prova(im.SavePng("user://cores466-" + nome + ".png") == Error.Ok, "foto " + nome);
	}

	private Image Palco()
	{
		var corpo = (CharacterVisual)TelaDeCoresFrost466.Instancia!.FindChild("Previa466", true, false);
		var quadro = corpo.GetParent<Control>();
		var caixa = quadro.GetGlobalTransformWithCanvas() * new Rect2(Vector2.Zero, quadro.Size);
		using var im = GetViewport().GetTexture().GetImage();
		return im.GetRegion((Rect2I)caixa);
	}

	private static int Mudados(Image a, Image b)
	{
		if (a.GetSize() != b.GetSize()) throw new InvalidOperationException("O palco mudou de tamanho ao trocar uma cor.");
		int n = 0;
		for (int y = 0; y < a.GetHeight(); y++)
			for (int x = 0; x < a.GetWidth(); x++)
				if (a.GetPixel(x, y) != b.GetPixel(x, y)) n++;
		return n;
	}

	private static void Clique(string nome) =>
		TelaDeCoresFrost466.Instancia!.FindChild(nome, true, false).EmitSignal(BaseButton.SignalName.Pressed);

	private static void Cor(int i, string hex) =>
		TelaDeCoresFrost466.Instancia!.FindChild("Cor" + i, true, false).EmitSignal(ColorPickerButton.SignalName.ColorChanged, new Color(hex));

	private async Tarefa Rodar()
	{
		try { await Testar(); }
		catch (Exception e) { Prova(false, e.ToString()); }
		GD.Print($"[cores466] ===== {_ok} OK, {_erros} FALHA(S) =====");
	}

	private const string Modelo = "Changling - Form 2";
	private static readonly string[] Tons = ["42D1BD", "7643BA", "E9DDC2", "F19349", "FFCD66", "A4F2FB"];

	private static Rgb TintaDeTeste(int i)
	{
		Color c = new(Tons[i]);
		return new Rgb((byte)c.R8, (byte)c.G8, (byte)c.B8);
	}

	// O mesmo corpo na base e na evolucao. Cada pixel pintado deve seguir o degrau 6, inclusive nas folhas compartilhadas.
	private async Tarefa ConferirAtlas()
	{
		var nomes = FormasDeFrost.Catalogo;
		var tela = new SubViewport { World2D = new World2D(), Disable3D = true, Size = new Vector2I(9 * 36, 6 * 42) };
		AddChild(tela);
		tela.CanvasItemDefaultTextureFilter = Viewport.DefaultCanvasItemTextureFilter.Nearest;
		tela.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
		tela.RenderTargetClearMode = SubViewport.ClearMode.Always;
		tela.AddChild(new ColorRect { Size = (Vector2)tela.Size, Color = new Color("35495f") });
		try
		{
			var evolucao = Jandirus.Core.Forms.Catalogo.Todas.First(d => Jandirus.Core.Forms.Catalogo.DegrauDoFrost(d) == 6);
			var poses = new List<AnimatedSprite2D>();
			foreach (string nome in nomes)
			{
				var ap = new Appearance { FormasDeFrost = [nome, nome, nome] };
				for (int j = 0; j < PaletaFrost466.Canais(nome); j++)
				{
					ap.PintarFrost466(0, j, new Rgb(200, 50, 120));
					ap.PintarFrost466(1, j, TintaDeTeste(j));
				}
				var v = new CharacterVisual { Visible = false, ProcessMode = ProcessModeEnum.Disabled };
				tela.AddChild(v);
				v.Vestir(VistosDeGente.Catalogo!, ap, FormasDeFrost.Raca, "Male");
				v.CorpoDaForma(evolucao);
				var corpo = v.GetChildren().OfType<AnimatedSprite2D>().Single(s => s.HasMeta("ordem") && s.GetMeta("ordem").AsInt32() == 1);
				var pos = new Vector2(poses.Count % 9 * 36 + 2, poses.Count / 9 * 42 + 9);
				var pose = new AnimatedSprite2D { SpriteFrames = corpo.SpriteFrames, Centered = false, Position = pos, Material = corpo.Material };
				tela.AddChild(pose);
				pose.Play("enrage");
				poses.Add(pose);
			}
			await Quadros(10);
			using var foto = tela.GetTexture().GetImage();
			Prova(poses.Count == 54 && foto.SavePng("user://cores466-54.png") == Error.Ok, "as 54 folhas lado a lado");
			for (int i = 0; i < poses.Count; i++)
			{
				var pose = poses[i];
				var q = (AtlasTexture)pose.SpriteFrames.GetFrameTexture("enrage", 0);
				var origem = (Vector2I)q.Region.Position;
				var pos = (Vector2I)pose.Position;
				using var arte = q.Atlas.GetImage();
				if (arte.IsCompressed()) arte.Decompress();
				using var mapa = PeleNeutra419.Ler((ShaderMaterial)pose.Material)!.GetImage();
				if (mapa.IsCompressed()) mapa.Decompress();
				// (2026-12-23, o pedido 481) A dourada veste a forma final do Generations, sem linha nem boca fora da tinta: ali so os quatro pontos
				// dos olhos se protegem, com lugar e cor certos, e as duas familias (o ouro e o roxo) recebem tinta. As outras folhas sao as de antes.
				bool dourada = nomes[i] == "GoldIcer";
				var familias = new HashSet<int>();
				int desvios = 0, pintados = 0, fixos = 0, olhos = 0;
				for (int y = 0; y < q.Region.Size.Y; y++)
				for (int x = 0; x < q.Region.Size.X; x++)
				{
					var alvo = arte.GetPixel(origem.X + x, origem.Y + y);
					if (alvo.A8 != 255) continue;
					var m = mapa.GetPixel(origem.X + x, origem.Y + y);
					int j = Mathf.RoundToInt(m.A * 8) - 1;
					if (j >= 0)
					{
						pintados++;
						familias.Add(j);
						var c = new Color(Tons[j]);
						alvo = m.R8 <= 192 ? c * (m.R8 / 192f) : c.Lerp(Colors.White, (m.R8 - 192) / 209f);
					}
					else
					{
						fixos++;
						string olho = y != 11 ? "" : (x is 13 or 18) ? "ffffff" : (x is 14 or 17) ? "ff0000" : "";
						if (alvo.ToHtml(false).Equals(olho, StringComparison.OrdinalIgnoreCase)) olhos++;
					}
					var px = foto.GetPixel(pos.X + x, pos.Y + y);
					if (Math.Abs(px.R8 - alvo.R8) > 3 || Math.Abs(px.G8 - alvo.G8) > 3 || Math.Abs(px.B8 - alvo.B8) > 3) desvios++;
				}
				bool protegidos = dourada ? fixos == 4 && olhos == 4 && familias.SetEquals(new[] { 0, 1 }) : fixos >= 6;
				Prova(desvios == 0 && pintados > 0 && protegidos, $"C466.ATLAS.{i}. {nomes[i]} ({pintados} pintados, {fixos} protegidos, {desvios} desvios)");
			}
		}
		finally { tela.QueueFree(); }
	}

	private async Tarefa Criacao()
	{
		var t = new CreationScreen();
		AddChild(t);
		t.Reabrir(racaSorteada: FormasDeFrost.Raca, classeDoFrost: FormasDeFrost.ClasseMutante);
		t.AbrirFormas466DeTeste();
		await Quadros(10);
		var escolha = t.EscolhaDeFormasDeTeste;
		for (int i = 0; i < 2; i++)
		{
			escolha.AbrirAbaDeTeste(i);
			escolha.EscolherDeTeste(Modelo);
		}
		escolha.AbrirAbaDeTeste(0);
		await Quadros(10);
		Foto("00-criacao");
		var b = (Button)escolha.FindChild("CoresFrost466", true, false);
		Prova(b.IsVisibleInTree() && !b.Disabled, "abrir as cores na criacao");
		b.EmitSignal(BaseButton.SignalName.Pressed);
		await Quadros(9);
		Prova(TelaDeCoresFrost466.Aberta && t.VisualFrost466DeTeste.FormasDeFrost.Count == 7, "sete formas no mutante");
		Foto("01-natural");
		using var natural = Palco();
		for (int i = 0; i < Tons.Length; i++) Cor(i, Tons[i]);
		await Quadros(6);
		using var pintado = Palco();
		Prova(Mudados(natural, pintado) > 350, "muda o corpo na previa");
		Foto("02-mutante");
		Clique("Forma1");
		await Quadros(5);
		using var outro = Palco();
		Prova(Mudados(natural, outro) == 0, "repetir o modelo conserva cores independentes");
		Cor(0, "FC913D");
		Cor(1, "21509F");
		await Quadros(5);
		Foto("03-repetido");
		Clique("Salvar");
		var a = t.VisualFrost466DeTeste;
		Prova(a.CorFrost466(0, 0)?.ToString() == "#42D1BD" && a.CorFrost466(1, 0)?.ToString() == "#FC913D", "aplica as duas cores ao rascunho");
		escolha.AbrirAbaDeTeste(1);
		escolha.EscolherDeTeste("GoldIcer");
		a = t.VisualFrost466DeTeste;
		Prova(a.CorFrost466(0, 0)?.ToString() == "#42D1BD" && a.CorFrost466(1, 0) == null, "a troca limpa so a posicao alterada");
		t.QueueFree();
		await Quadros(5);
	}

	// (2026-12-20, o pedido 470) Usar os botoes e o seletor real nas duas telas. O personagem so muda no Salvar.
	private async Tarefa RoupaNaCriacao470()
	{
		var t = new CreationScreen();
		AddChild(t);
		try
		{
			t.Reabrir("", "Saiyan", "Primal Saiyan");
			t.VestirNaCriacao470DeTeste("res://Assets/Sprites/Clothes/Clothes_GokuDBSSuit.tres");
			await Quadros(10);
			var busca = (LineEdit)t.FindChild("BuscaRoupa433", true, false);
			busca.Text = "Goku";
			busca.EmitSignal(LineEdit.SignalName.TextChanged, busca.Text);
			await Quadros(5);
			Foto("470-01-criacao");
			var b = (Button)t.FindChild("CoresPeca470", true, false);
			Prova(b.IsVisibleInTree() && !b.Disabled, "C470.UI.ABRIR. o conjunto da criacao tem cores editaveis");
			b.EmitSignal(BaseButton.SignalName.Pressed);
			await Quadros(8);
			var editor = TelaDeCoresRoupa470.Instancia!;
			var palco = editor.FindChild("Previa470", true, false).GetParent<Control>();
			Image LerPalco()
			{
				using var tela = GetViewport().GetTexture().GetImage();
				var caixa = palco.GetGlobalTransformWithCanvas() * new Rect2(Vector2.Zero, palco.Size);
				return tela.GetRegion((Rect2I)caixa);
			}
			Foto("470-02-cores-originais");
			using var natural = LerPalco();
			var primeira = t.VisualFrost466DeTeste.Roupa.Single();
			PintarRoupa470(0, "42D1BD");
			PintarRoupa470(1, "7643BA");
			await Quadros(8);
			using var pintada = LerPalco();
			Prova(Mudados(natural, pintada) > 200, "C470.UI.PIXEL. a paleta muda o tecido na previa");
			Prova(t.VisualFrost466DeTeste.Roupa.Single() == primeira && Foco.AtalhosMudos, "C470.UI.PREVIA. rascunho isolado e atalhos suspensos");
			Foto("470-03-criacao-colorida");
			ClicarRoupa470("Voltar0");
			ClicarRoupa470("Salvar");
			var peca = t.VisualFrost466DeTeste.Roupa.Single();
			Prova(!TelaDeCoresRoupa470.Aberta && peca.Cor470(0) == null && peca.Cor470(1)?.ToString() == "#7643BA",
				"C470.UI.UMA. restaurar so a primeira cor conserva a segunda na criacao");
		}
		finally { t.QueueFree(); }
		await Quadros(4);
	}

	private static void ClicarRoupa470(string botao) =>
		TelaDeCoresRoupa470.Instancia!.FindChild(botao, true, false).EmitSignal(BaseButton.SignalName.Pressed);

	private static void PintarRoupa470(int canal, string hex) =>
		TelaDeCoresRoupa470.Instancia!.FindChild("Cor" + canal, true, false).EmitSignal(ColorPickerButton.SignalName.ColorChanged, new Color(hex));

	private async Tarefa RoupaNoMenu470(GameServer srv, GameClient cli, World mundo, MenuJogo menu)
	{
		PecaDeRoupa[] antes = [.. cli.Vestindo];
		var armadura = new PecaDeRoupa("res://Assets/Sprites/Clothes/Bardock432/Armadura Bardock 3.tres");
		var faixa = new PecaDeRoupa("res://Assets/Sprites/Clothes/Bardock432/Bandana Bardock.tres");
		bool NoJogo(PecaDeRoupa p) => mundo.MinhaRoupa470() is { } eu && eu.Ap.Roupa.SequenceEqual([p, faixa])
			&& srv.Roupa470DeTeste(cli.LocalId)?.Roupa.SequenceEqual([p, faixa]) == true;
		try
		{
			bool pronto = srv.Vestir470DeTeste(cli.LocalId, armadura, faixa) && await Ate(() => NoJogo(armadura), 6);
			Prova(pronto, "C470.UI.VESTIR. armadura e faixa no corpo e na mochila");
			if (!pronto) return;
			menu.Abrir();
			menu.IrPara("Equip");
			await Quadros(15);
			var b = (Button)menu.PaginaDeTeste("Equip")!.FindChild("CoresRoupa470", true, false);
			Prova(b.IsVisibleInTree() && !b.Disabled, "C470.UI.EQUIP. cores das roupas em Equipamento");
			Foto("470-04-equipamento");
			b.EmitSignal(BaseButton.SignalName.Pressed);
			await Quadros(8);
			Prova(TelaDeCoresRoupa470.Aberta && !MenuJogo.Aberto && Foco.AtalhosMudos, "C470.UI.FOCO. o editor ficou com as teclas");
			ClicarRoupa470("Peca1");
			PintarRoupa470(0, "49C9FF");
			await Quadros(6);
			Foto("470-05-bandana");
			ClicarRoupa470("Restaurar");
			ClicarRoupa470("Peca0");
			PintarRoupa470(0, "FC913D");
			PintarRoupa470(1, "F9D27B");
			PintarRoupa470(2, "59A4DA");
			await Quadros(8);
			Foto("470-06-armadura");
			ClicarRoupa470("Direita");
			await Quadros(6);
			Foto("470-07-perfil");
			var outra = (Button)TelaDeCoresRoupa470.Instancia!.FindChild("Peca1", true, false);
			Prova(outra.Disabled && NoJogo(armadura), "C470.UI.ISOLAR. a previa nao altera a roupa no jogo ou outra peca");
			ClicarRoupa470("Salvar");
			var nova = armadura.Pintar470(0, new Rgb(252, 145, 61)).Pintar470(1, new Rgb(249, 210, 123)).Pintar470(2, new Rgb(89, 164, 218));
			Prova(await Ate(() => NoJogo(nova), 6), "C470.UI.REDE. tres cores salvas na armadura, faixa intacta");
			await Quadros(8);
			Foto("470-08-mundo");
			TelaDeCoresRoupa470.Instancia!.Abrir();
			await Quadros(5);
			ClicarRoupa470("Restaurar");
			ClicarRoupa470("Cancelar");
			Prova(!TelaDeCoresRoupa470.Aberta && NoJogo(nova), "C470.UI.CANCELAR. cancelar a restauracao conserva a paleta salva");

			// A maior paleta deve caber na tela. A edicao de uma cor substitui a tinta antiga apenas se for confirmada.
			var maior = VistosDeGente.Catalogo!.Roupas.OrderByDescending(p => PaletaRoupa470.Canais(p)).First();
			int n = PaletaRoupa470.Canais(maior);
			var antiga = new PecaDeRoupa(maior, new Rgb(112, 160, 199));
			bool vestiu = srv.Vestir470DeTeste(cli.LocalId, antiga, faixa) && await Ate(() => NoJogo(antiga), 6);
			Prova(vestiu && n is > 0 and <= 8, "C470.UI.ANTIGA. peca com tinta unica na maior paleta");
			if (!vestiu || n is < 1 or > 8) return;
			var editor = TelaDeCoresRoupa470.Instancia!;
			editor.Abrir();
			await Quadros(8);
			var salvar = (Button)editor.FindChild("Salvar", true, false);
			bool limpa = salvar.Disabled;
			PintarRoupa470(n - 1, "E870A2");
			await Quadros(6);
			bool Cabe(Control c) => c.IsVisibleInTree()
				&& GetViewport().GetVisibleRect().Encloses(c.GetGlobalTransformWithCanvas() * new Rect2(Vector2.Zero, c.Size));
			Prova(Cabe(salvar) && limpa && !salvar.Disabled && Enumerable.Range(0, n).All(i => Cabe((Control)editor.FindChild("Cor" + i, true, false))),
				"C470.UI.LIMITE. todas as cores e o botao Salvar estao visiveis");
			Foto("470-09-maior-paleta");
			ClicarRoupa470("Cancelar");
			Prova(NoJogo(antiga), "C470.UI.ORIGINAL. cancelar preserva a tinta unica");
		}
		finally
		{
			TelaDeCoresRoupa470.Instancia?.Fechar();
			if (MenuJogo.Aberto) menu.Fechar();
			srv.Vestir470DeTeste(cli.LocalId, antes);
		}
		await Quadros(6);
	}

	private async Tarefa Testar()
	{
		bool pronto = await Ate(() => GameClient.Instance is { Connected: true, LocalId: > 0 }
			&& World.Instancia != null && MenuJogo.Instancia != null && GameServer.Instance != null && VistosDeGente.Catalogo != null, 60);
		Prova(pronto, "host pronto");
		if (!pronto) return;
		var cli = GameClient.Instance!;
		var srv = GameServer.Instance!;
		var mundo = World.Instancia!;
		var menu = MenuJogo.Instancia!;
		await ToSignal(GetTree().CreateTimer(1.5), SceneTreeTimer.SignalName.Timeout);
		srv.EmbateDeFoto_CeuLimpo(cli.LocalId);
		Prova(mundo.MeuFrost466() == null, "humano sem editor");
		await ConferirAtlas();
		await Criacao();
		await RoupaNaCriacao470();
		await RoupaNoMenu470(srv, cli, mundo, menu);
		Prova(srv.VirarFrostDeTeste(cli.LocalId, [Modelo, Modelo, "GoldIcer"], 5000000), "Frost normal no servidor");
		bool frost = await Ate(() => mundo.MeuFrost466()?.Ap.FormasDeFrost.Count == 3, 10);
		Prova(frost, "tres formas no cliente");
		if (!frost) return;
		menu.Abrir();
		menu.IrPara("Body");
		await Quadros(15);
		var b = (Button)menu.PaginaDeTeste("Body")!.FindChild("CoresFrost466", true, false);
		Prova(b.IsVisibleInTree() && !b.Disabled, "menu P mostra a paleta");
		Foto("04-menu");
		b.EmitSignal(BaseButton.SignalName.Pressed);
		await Quadros(9);
		Prova(TelaDeCoresFrost466.Aberta, "abre o editor pelo menu P");
		Clique("Forma0");
		using var natural = Palco();
		for (int i = 0; i < Tons.Length; i++) Cor(i, Tons[i]);
		await Quadros(6);
		Foto("05-normal");
		Clique("Forma1");
		Cor(0, "F3AD56");
		Cor(1, "374793");
		Clique("Direita");
		await Quadros(6);
		Foto("06-perfil");
		Prova(mundo.MeuFrost466() is { } antes && !antes.Ap.TemTintasFrost466(), "a previa nao muda o personagem");
		Clique("Salvar");
		bool Gravado(Appearance? a) => a != null && a.CorFrost466(1, 0)?.ToString() == "#F3AD56" && a.CorFrost466(0, 0)?.ToString() == "#42D1BD";
		Prova(await Ate(() => Gravado(mundo.MeuFrost466()?.Ap) && Gravado(srv.PaletaDoFrostDeTeste466(cli.LocalId)), 6), "cores voltam da zona");
		await ToSignal(GetTree().CreateTimer(.65), SceneTreeTimer.SignalName.Timeout);
		Foto("07-mundo");
		TelaDeCoresFrost466.Instancia!.Abrir();
		await Quadros(5);
		Clique("Forma0");
		Clique("Restaurar");
		await Quadros(6);
		using var limpa = Palco();
		Prova(Mudados(natural, limpa) == 0, "restaurar devolve todos os tons originais");
		Clique("Cancelar");
		Prova(!TelaDeCoresFrost466.Aberta && Gravado(mundo.MeuFrost466()?.Ap), "cancelar nao altera as cores salvas");
	}
}
#endif
