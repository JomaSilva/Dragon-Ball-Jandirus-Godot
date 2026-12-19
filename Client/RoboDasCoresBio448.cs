#if DEBUG
using Godot;
using Jandirus.Core.Appearance;
using Jandirus.Core.Races;
using Jandirus.Net;
using Jandirus.Server;
using Tarefa = System.Threading.Tasks.Task;

namespace Jandirus.Client;

// (2026-12-18, o pedido 448) O host de teste sai do laboratorio, mexe no painel e espera as cores voltarem da zona.
internal partial class RoboDasCoresBio448 : Node
{
	private int _ok, _erros;
	private static readonly string[] Paletas =
	[
		"39D5BF FF8C46", "20C8A6 112E57 A8F4EE FF9158 494CA7 73EAFE FFEA5D", "C886FF 492C75 F3CF94 F46C83 4856A6 51FAFA",
		"34CAC8 193873 303461 474F91 D5F6FF FFC35F 2C62AC F45670", "E68143 88234A 6A2846 B94456 FCE8C8 FFE890 A04162 A1FFDE",
		"9B76E6 3A1F69 303361 542A87 F6DFFF F5CA61 7F338C 61FFCC"
	];

	public override void _Ready() => _ = Rodar();
	private void Prova(bool passou, string oque)
	{
		if (passou) _ok++; else _erros++;
		GD.Print($"[cores448] {(passou ? "ok" : "FALHA")} {oque}");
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
		Prova(im.SavePng("user://cores448-" + nome + ".png") == Error.Ok, "foto " + nome);
	}

	private Image Palco()
	{
		var corpo = (CharacterVisual)TelaDeCoresBio448.Instancia!.FindChild("Previa448", true, false);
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
		TelaDeCoresBio448.Instancia!.FindChild(nome, true, false).EmitSignal(BaseButton.SignalName.Pressed);

	private static void Cor(int i, string hex) =>
		TelaDeCoresBio448.Instancia!.FindChild("Cor" + i, true, false).EmitSignal(ColorPickerButton.SignalName.ColorChanged, new Color(hex));

	private async Tarefa Rodar()
	{
		try { await Testar(); }
		catch (Exception e) { Prova(false, e.ToString()); }
		GD.Print($"[cores448] ===== {_ok} OK, {_erros} FALHA(S) =====");
	}

	private bool TemCorNaFoto(string hex)
	{
		using var im = GetViewport().GetTexture().GetImage();
		Color cor = new(hex);
		int n = 0;
		for (int y = 26; y < 106; y++)
			for (int x = 24; x < 106; x++)
			{
				Color px = im.GetPixel(x, y);
				if (Math.Abs(px.R8 - cor.R8) < 3 && Math.Abs(px.G8 - cor.G8) < 3 && Math.Abs(px.B8 - cor.B8) < 3) n++;
			}
		GD.Print($"[cores448] pixels no HUD {hex}: {n}");
		return n >= 24;
	}

	private async Tarefa Testar()
	{
		bool pronto = await Ate(() => GameClient.Instance is { Connected: true, LocalId: > 0 }
			&& World.Instancia != null && MenuJogo.Instancia != null && GameServer.Instance != null, 60);
		Prova(pronto, "host pronto");
		if (!pronto) return;
		var cli = GameClient.Instance!;
		var srv = GameServer.Instance!;
		var mundo = World.Instancia!;
		var menu = MenuJogo.Instancia!;
		await ToSignal(GetTree().CreateTimer(1.5), SceneTreeTimer.SignalName.Timeout);
		Prova(mundo.MeuBio448() == null, "o humano nao abre a paleta");
		srv.EmbateDeFoto_CeuLimpo(cli.LocalId);
		srv.VirarBioDeLaboratorioDeTeste(cli.LocalId, BioAndroids.Perfeito, 2);
		srv.DarSangueDeTeste(cli.LocalId, ["Majin"]);
		bool bio = await Ate(() => mundo.MeuBio448() is { } eu && eu.Ap.Corpo == 3, 10);
		Prova(bio, "Bio com sangue Majin chega ao cliente");
		if (!bio) return;
		menu.Abrir();
		menu.IrPara("Body");
		await Quadros(15);
		var botao = menu.PaginaDeTeste("Body")?.FindChild("CoresBio448", true, false) as Button;
		Prova(botao?.IsVisibleInTree() == true, "aba Body tem a paleta");
		if (botao == null) return;
		Foto("00-menu");
		botao.EmitSignal(BaseButton.SignalName.Pressed);
		await Quadros(8);
		Prova(TelaDeCoresBio448.Aberta, "abre o painel");
		if (!TelaDeCoresBio448.Aberta) return;
		Foto("01-natural");
		using var inicial = Palco();
		Cor(3, "FF00A9");
		await Quadros(5);
		using var asa = Palco();
		int altera = Mudados(inicial, asa);
		Prova(altera > 120 && altera < 3000, $"C448.ASA. muda somente a asa ({altera} pixels)");
		Clique("Voltar3");
		await Quadros(4);
		using var voltou = Palco();
		Prova(Mudados(inicial, voltou) == 0, "restaurar uma regiao devolve o desenho original");
		var escolhidas = new Appearance();
		for (int i = 0; i < 6; i++)
		{
			Clique("Forma" + i);
			await Quadros(6);
			bool ativa = Enumerable.Range(0, 6).All(k =>
				TelaDeCoresBio448.Instancia!.FindChild("Forma" + k, true, false) is Button b && b.ButtonPressed == (k == i));
			Prova(ativa, $"C448.ABA.{i}. so a forma escolhida esta marcada");
			using var original = Palco();
			string[] tons = Paletas[i].Split(' ');
			for (int j = 0; j < tons.Length; j++)
			{
				Cor(j, tons[j]);
				var c = new Color(tons[j]);
				escolhidas.PintarBio448(i, j, new Rgb((byte)c.R8, (byte)c.G8, (byte)c.B8));
			}
			await Quadros(6);
			using var novo = Palco();
			int quantos = Mudados(original, novo);
			Prova(quantos > 300, $"C448.PINTA.{i}. a cor aparece na janela ({quantos} pixels)");
			Foto($"0{i + 2}-forma-{i}");
			if (i == 3)
			{
				Clique("Direita");
				Clique("Direita");
				await Quadros(5);
				Foto("08-costas");
				Clique("Direita");
				Clique("Direita");
			}
		}
		Prova(mundo.MeuBio448() is { } antes && !antes.Ap.TemTintasBio448() && antes.Ap.Corpo == 3, "previa nao muda a ficha nem a forma");
		Clique("Salvar");
		bool gravou = await Ate(() => mundo.MeuBio448() is { } eu && Protocol.PaletaBio448(eu.Ap) == Protocol.PaletaBio448(escolhidas), 6);
		Prova(gravou && mundo.MeuBio448()?.Ap.Corpo == 3, "C448.FIO. os 39 canais voltam da zona sem trocar o corpo");
		// (2026-12-18, o pedido 448) Conferir o recorte que o jogador ve no canto da tela. O retrato tem relogio proprio.
		await ToSignal(GetTree().CreateTimer(.6), SceneTreeTimer.SignalName.Timeout);
		Prova(TemCorNaFoto("34CAC8"), "C448.FOTO. o retrato do HUD mostra a carapaca turquesa do Perfeito");
		Foto("09-mundo");
		TelaDeCoresBio448.Instancia!.Abrir();
		await Quadros(6);
		Clique("Restaurar");
		await Quadros(5);
		using var restaurada = Palco();
		Prova(Mudados(inicial, restaurada) == 0, "restaura o perfeito na reabertura");
		Clique("Cancelar");
		Prova(!TelaDeCoresBio448.Aberta && mundo.MeuBio448()?.Ap.CorBio448(3, 0) != null, "cancelar descarta a restauracao");
		TelaDeCoresBio448.Instancia!.Abrir();
		Cor(0, "D75C93");
		Clique("Salvar");
		await Ate(() => mundo.MeuBio448()?.Ap.CorBio448(3, 0)?.ToString() == "#D75C93", 4);
		await ToSignal(GetTree().CreateTimer(.6), SceneTreeTimer.SignalName.Timeout);
		Prova(TemCorNaFoto("D75C93") && !TemCorNaFoto("34CAC8"), "C448.TROCA. a nova carapaca troca so a cor no mesmo rosto");
		Foto("10-troca");
	}
}
#endif

