#if DEBUG
using Godot;
using Jandirus.Core.Appearance;
using Jandirus.Core.World;
using Jandirus.Net;
using Jandirus.Server;
using Tarefa = System.Threading.Tasks.Task;

namespace Jandirus.Client;

// (2026-12-23, o pedido 481) O jogo de verdade com os corpos novos, num host: a tela de criacao pagina por pagina, as cores no menu P com a volta
// pela rede, e os vizinhos que batem, defendem, carregam, voam pelo golpe, desmaiam, envelhecem e morrem na frente da camera. As fotos sao as da
// janela do jogo. Cada familia tem a sua contraprova: o defeito ligado reprova a mesma conta.
internal partial class RoboDasTelas481 : Node
{
	private const string Roupas = "res://Assets/Sprites/Clothes/";
	private int _ok, _falhas, _fotos;
	public override void _Ready() => _ = Rodar();

	private void Prova(bool certo, string caso)
	{
		if (certo) _ok++; else _falhas++;
		GD.Print("[telas481]   " + (certo ? "OK " : "FALHA ") + caso);
	}

	private async Tarefa Rodar()
	{
		try { await (Papel switch { "a" => QuemLuta(), "" => Percurso(), _ => QuemOlha(int.Parse(Papel)) }); }
		catch (Exception e) { Prova(false, e.ToString().ReplaceLineEndings(" ")); }
		GD.Print($"[telas481] ===== {_ok} OK, {_falhas} FALHA(S) =====");
		GetTree().Quit(_falhas == 0 ? 0 : 1);
	}

	private async Tarefa Quadros(int n)
	{
		for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
	}

	private async Tarefa Segundos(double s)
	{
		ulong fim = Time.GetTicksMsec() + (ulong)(s * 1000);
		while (Time.GetTicksMsec() < fim) await Quadros(1);
	}

	private async System.Threading.Tasks.Task<bool> Ate(Func<bool> cond, double segundos)
	{
		ulong fim = Time.GetTicksMsec() + (ulong)(segundos * 1000);
		while (Time.GetTicksMsec() < fim)
		{
			if (cond()) return true;
			await Quadros(1);
		}
		return cond();
	}

	private async Tarefa Foto(string nome)
	{
		await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
		using var img = GetViewport().GetTexture().GetImage();
		if (img.SavePng("user://telas481-" + nome + ".png") != Error.Ok) throw new InvalidOperationException("foto " + nome);
		_fotos++;
	}

	private static CharacterVisual? Boneco(int id) => World.Instancia?.CorpoDeTeste(id)?.GetNodeOrNull<CharacterVisual>("Visual");
	private static string Folha(int id) => Boneco(id)?.FolhaDoCorpo?.GetMeta("g480", "").AsString() ?? "";
	private static string Pose(int id) => Boneco(id)?.AnimacaoDeTeste ?? "";

	private static Appearance Ficha(int corpo, string cabelo, params string[] roupas) =>
		new() { Corpo = corpo, Tom = corpo, Cabelo = cabelo, Roupa = [.. roupas.Select(r => new PecaDeRoupa(Roupas + r + ".tres"))] };

	private async Tarefa Percurso()
	{
		bool pronto = await Ate(() => GameClient.Instance is { Connected: true, LocalId: > 0 } && World.Instancia != null && MenuJogo.Instancia != null
			&& GameServer.Instance != null && VistosDeGente.Catalogo != null, 60);
		Prova(pronto, "host pronto");
		if (!pronto) return;
		await Ate(() => Aquecimento.Terminou && Aquecimento.Ensaiou, 60);
		await Ate(() => World.Instancia!.PosicaoLocal != null && TelaDeCarregamento.Instancia?.NoAr != true, 30);
		var (cli, srv) = (GameClient.Instance!, GameServer.Instance!);
		int eu = cli.LocalId;
		srv.EmbateDeFoto_CeuLimpo(eu);
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--so-quatro481") >= 0)
		{
			if (srv.Palco481_Chao(eu, 11) is { } lugar) await OsQuatro481(srv, eu, lugar); else Prova(false, "sem chao livre");
			return;
		}
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--so-tamanhos482") >= 0)
		{
			if (srv.Palco481_Chao(eu, 11) is { } lugar) await OsTamanhos482(srv, eu, lugar); else Prova(false, "sem chao livre");
			return;
		}
		await Criacao();
		await CoresNoMenu(cli, srv, eu);
		await RevisaoDoMenu(srv, eu);
		await NoMundo(cli, srv, eu);
		await OsGuiasNoAlem(cli, srv, eu);
		Prova(_fotos >= 20, $"{_fotos} fotos gravadas");
	}

	// ============================ A CRIACAO ============================
	private async Tarefa Criacao()
	{
		var t = new CreationScreen { Name = "Criacao481" };
		AddChild(t);
		try
		{
			t.Reabrir();
			string[] gi = [Roupas + "Clothes_TurtleSuit.tres"], armadura = [Roupas + "Clothes_SaiyanSuit.tres"];
			(string Foto, string Raca, string Genero, int Corpo, string Cabelo, int Idade, string Etapa, string[] Roupa, string Folha)[] casos =
			[
				("01-racas", "Human", "Male", 0, "Goku", 18, "ESCOLHA SUA RAÇA", gi, "A41"),
				("02-humano", "Human", "Male", 0, "Goku", 18, "APARÊNCIA", [], "A41"),
				("03-humana", "Human", "Female", 0, "Android 18", 18, "APARÊNCIA", [], "A40"),
				("04-saiyajin", "Saiyan", "Male", 0, "Vegeta", 18, "APARÊNCIA", armadura, "A41"),
				("05-namek", "Namekian", "Male", 0, "Bald", 18, "APARÊNCIA", [], ""),
				("06-majin", "Majin", "Male", 0, "Bald", 18, "APARÊNCIA", [], "A131"),
				("07-majin-mulher", "Majin", "Female", 1, "Bald", 18, "APARÊNCIA", [], "A134"),
				("08-bio", "BioAndroid", "Male", 0, "Bald", 18, "APARÊNCIA", [], ""),
				("09-demonio", "Demon", "Male", 0, "Bald", 18, "APARÊNCIA", [], ""),
				("10-roupa", "Human", "Male", 0, "Future Gohan", 18, "ROUPA", gi, "A41"),
				("11-jovem", "Human", "Male", 0, "Goku", 10, "QUEM É VOCÊ?", gi, "J41"),
				("12-adulto", "Human", "Male", 0, "Goku", 18, "QUEM É VOCÊ?", gi, "A41"),
				("13-jovem-saiyajin", "Saiyan", "Female", 0, "Goten", 12, "ROUPA", armadura, "J40"),
			];
			var fora = new List<string>();
			foreach (var c in casos)
			{
				bool abriu = t.Montar481DeTeste(c.Raca, c.Genero, c.Corpo, c.Cabelo, c.Idade, c.Etapa, c.Roupa);
				await Quadros(12);
				var (grade, visivel, boneco) = t.Cores481DeTeste;
				string folha = boneco.FolhaDoCorpo?.GetMeta("g480", "").AsString() ?? "";
				Prova(abriu && (c.Folha.Length == 0 || folha == c.Folha),
					$"T1.{c.Foto} corpo {folha}, cores [{string.Join(", ", grade.RotulosDeTeste)}] {visivel}");
				Rect2 painel = t.Painel481DeTeste, janela = GetViewport().GetVisibleRect();
				if (!janela.Encloses(painel)) fora.Add($"{c.Foto} {painel}");
				await Foto(c.Foto);
			}
			Prova(fora.Count == 0, "T1.janela as paginas cabem em 1280x720: " + string.Join("; ", fora));
			await RevisaoDaCriacao(t);
			// as cores mudam o boneco, e a volta devolve o desenho original ponto por ponto
			t.Montar481DeTeste("Namekian", "Male", 0, "Bald", 18, "APARÊNCIA", []);
			await Quadros(8);
			var (cores, _, _) = t.Cores481DeTeste;
			using var antes = await Palco(t);
			cores.Pintar(0, new Rgb(40, 150, 210));
			cores.Pintar(1, new Rgb(250, 150, 30));
			await Quadros(4);
			using var pintado = await Palco(t);
			await Foto("14-namek-pintado");
			int mudou = Diferentes(antes, pintado);
			cores.Pintar(0, null);
			cores.Pintar(1, null);
			await Quadros(4);
			using var volta = await Palco(t);
			Prova(mudou > 200 && Diferentes(antes, volta) == 0, $"T1.cores pintar muda {mudou} pontos e restaurar devolve todos");
			// os icones das duas grades: a arte nova em todo corte e em toda peca que a tem
			foreach (bool cabelo in new[] { true, false })
			{
				var grade = t.GradeDeIcones481DeTeste(cabelo);
				int novos = grade.Count(b => b.Caminho.Length > 0 && Geracoes480.Retrato(b.Caminho) != null), certos = grade.Count(b => b.Caminho.Length > 0
					&& Geracoes480.Retrato(b.Caminho) is { } r && b.Botao.Icon is AtlasTexture a && a.Atlas == r && a.Region.Size.X >= 2);
				int vazios = grade.Count(b => b.Caminho.Length > 0 && b.Botao.Icon == null);
				string velhos = string.Join(", ", grade.Where(b => b.Caminho.Length > 0 && Geracoes480.Retrato(b.Caminho) is { } r
					&& (b.Botao.Icon as AtlasTexture)?.Atlas != r).Select(b => b.Caminho.GetFile()));
				Prova(novos > (cabelo ? 70 : 150) && certos == novos && vazios == 0,
					$"T1.icones {(cabelo ? "cabelos" : "roupas")}: {certos} de {novos} com a arte nova, {vazios} vazios {velhos}");
			}
		}
		finally { t.QueueFree(); }
		await Quadros(4);
	}

	private async System.Threading.Tasks.Task<Image> Palco(CreationScreen t)
	{
		await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
		var moldura = t.Cores481DeTeste.Boneco.GetParent<Control>();
		using var tela = GetViewport().GetTexture().GetImage();
		return tela.GetRegion((Rect2I)(moldura.GetGlobalTransformWithCanvas() * new Rect2(Vector2.Zero, moldura.Size)));
	}

	private static int Diferentes(Image a, Image b)
	{
		if (a.GetSize() != b.GetSize()) return int.MaxValue;
		byte[] x = a.GetData(), y = b.GetData();
		int n = 0;
		for (int i = 0; i < x.Length; i++) if (x[i] != y[i]) n++;
		return n;
	}

	// ============================ AS CORES NO MENU P ============================
	private async Tarefa CoresNoMenu(GameClient cli, GameServer srv, int eu)
	{
		srv.Palco481_Eu(eu, "Namekian", "Male", 25, Ficha(0, "Bald"));
		await Ate(() => Folha(eu).Length > 0 && World.Instancia!.MeuCorpo481() != null, 8);
		var menu = MenuJogo.Instancia!;
		menu.Abrir();
		menu.IrPara("Body");
		await Quadros(15);
		var botao = menu.PaginaDeTeste("Body")?.FindChild("CoresCorpo481", true, false) as Button;
		Prova(botao is { Disabled: false } && botao.IsVisibleInTree(), "T2.1 o menu P mostra o botao das cores do corpo");
		await Foto("20-menu-p");
		if (botao == null) return;
		botao.EmitSignal(BaseButton.SignalName.Pressed);
		await Quadros(8);
		var tela = TelaDeCoresCorpo481.Instancia!;
		Prova(TelaDeCoresCorpo481.Aberta && !MenuJogo.Aberto, "T2.2 a tela abre e o menu sai da frente");
		await Foto("21-cores");
		tela.GradeDeTeste.Pintar(0, new Rgb(40, 150, 210));
		tela.GradeDeTeste.Pintar(1, new Rgb(250, 150, 30));
		await Quadros(6);
		await Foto("22-cores-pintadas");
		Prova(srv.Palco481_Visual(eu)?.CorDoCorpo481(0) == null, "T2.3 a previa nao muda o personagem");
		tela.SalvarDeTeste();
		bool chegou = await Ate(() => srv.Palco481_Visual(eu)?.CorDoCorpo481(0)?.ToString() == "#2896D2"
			&& World.Instancia!.MeuCorpo481(false)?.Ap.CorDoCorpo481(1)?.ToString() == "#FA961E", 6);
		Prova(chegou, "T2.4 salvar grava no servidor e volta pra tela pela zona");
		await Segundos(0.6);
		await Foto("23-namek-no-mundo");
	}

	// ============================ OS VIZINHOS ============================
	private Camera2D? _camera;

	private async Tarefa Enquadrar(Vec2 centro, float zoom)
	{
		if (Chat.Instancia != null) Chat.Instancia.Visible = false;
		if (Hud.Instancia != null) Hud.Instancia.Visible = false;
		if (_camera == null || !IsInstanceValid(_camera)) { _camera = new Camera2D(); World.Instancia!.AddChild(_camera); }
		(_camera.Position, _camera.Zoom) = (new Vector2(centro.X, centro.Y), Vector2.One * zoom);
		_camera.MakeCurrent();
		await Quadros(3);
	}

	private const float T = 32;

	// O filme: a tela a cada 1/15 de segundo, num recorte, em arquivos numerados.
	private async Tarefa Filme(string nome, double segundos, Rect2I corte)
	{
		var quadros = new List<Image>();
		ulong inicio = Time.GetTicksMsec();
		for (int n = 0; Time.GetTicksMsec() - inicio < segundos * 1000; )
		{
			await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
			if (Time.GetTicksMsec() - inicio < (ulong)(n * 1000 / 15)) continue;
			n++;
			using var tela = GetViewport().GetTexture().GetImage();
			quadros.Add(tela.GetRegion(corte));
		}
		for (int k = 0; k < quadros.Count; k++) { quadros[k].SavePng($"user://filme481-{nome}-{k:000}.png"); quadros[k].Dispose(); }
	}

	private async Tarefa NoMundo(GameClient cli, GameServer srv, int eu)
	{
		// ---- a idade de adulto (2026-12-23, o pedido 482: a de cada raca), no proprio corpo do robo: a regra na tabela e a troca na tela ----
		string[] racas = ["Human", "Saiyan", "Half-Saiyan", "Namekian", "Alien", "Demon", "Kai", "Majin", "BioAndroid", "Android", "Frost Demon",
			"Demigod"];
		Prova(racas.All(r => !Jandirus.Core.Races.Envelhecimento.CorpoJovem(r, 18)) && Jandirus.Core.Races.Envelhecimento.CorpoJovem("Human", 17)
			&& Jandirus.Core.Races.Envelhecimento.CorpoJovem("Saiyan", 14) && !Jandirus.Core.Races.Envelhecimento.CorpoJovem("Saiyan", 15)
			&& Jandirus.Core.Races.Envelhecimento.CorpoJovem("Namekian", 2) && !Jandirus.Core.Races.Envelhecimento.CorpoJovem("Namekian", 3)
			&& !Jandirus.Core.Races.Envelhecimento.CorpoJovem("Majin", 1) && !Jandirus.Core.Races.Envelhecimento.CorpoJovem("BioAndroid", 1),
			"T3.0 com 18 anos ninguem e jovem; o Humano ate os 18, o Saiyajin ate os 15, o Namekuseijin ate os 3, o Majin e o Bio nunca");
		srv.Palco481_Eu(eu, "Human", "Male", 17, Ficha(0, "Goku", "Clothes_TurtleSuit"));
		bool jovem = await Ate(() => Folha(eu) == "J41", 5);
		srv.Palco481_Idade(eu, 18);
		bool cresceu = await Ate(() => Folha(eu) == "A41", 5);
		srv.Palco481_Idade(eu, 9);
		Prova(jovem && cresceu && await Ate(() => Folha(eu) == "J41", 5),
			$"T3.6 17 anos jovem {jovem}, 18 anos adulto {cresceu}, a juventude devolve o jovem: {Folha(eu)}");
		srv.Palco481_Idade(eu, 25);

		if (srv.Palco481_Chao(eu, 11) is not { } chao) { Prova(false, "sem chao livre"); return; }
		await NasTeclas(srv, eu, chao);
		await Formas(srv, eu, chao);
		await RoupaNoSsj4(srv, eu, chao);
		await OsTamanhos482(srv, eu, chao);
		await Viloes(srv, eu, chao);
		await OsQuatro481(srv, eu, chao);
		await Luta(srv, eu, chao);
		await CargaEArremesso(srv, eu, chao);
		await RevisaoNoMundo(srv, cli, eu, chao);   // por ultimo: ela arremessa e arranca membro, e a cratera e o sangue ficariam nas fotos
	}

	private Vec2 _chao;
	private int[] _quatro = [];
	private Vec2 Em(double tile) => new((float)(_chao.X + tile * T), _chao.Y);

	// Dois adultos e dois jovens, frente a frente.
	private async Tarefa Quatro(GameServer srv, int eu, Vec2 chao)
	{
		_chao = chao;
		_quatro =
		[
			srv.Palco481_Corpo(eu, Em(2), "Human", "Male", 30, Ficha(0, "Goku", "Clothes_TurtleSuit"), Facing.East),
			srv.Palco481_Corpo(eu, Em(3), "Saiyan", "Male", 30, Ficha(0, "Vegeta", "Clothes_SaiyanSuit"), Facing.West),
			srv.Palco481_Corpo(eu, Em(7), "Human", "Male", 10, Ficha(0, "Kid Gohan", "Clothes_TurtleSuit"), Facing.East),
			srv.Palco481_Corpo(eu, Em(8), "Saiyan", "Female", 12, Ficha(0, "Kid Gohan", "Clothes_SaiyanSuit"), Facing.West),
		];
		await Ate(() => _quatro.All(i => Folha(i).Length > 0), 10);
		await Enquadrar(new Vec2(chao.X + 176, chao.Y), 3.4f);
	}

	private void Lugares(GameServer srv)
	{
		for (int i = 0; i < 4; i++) srv.Palco481_Por(_quatro[i], Em(new[] { 2, 3, 7, 8 }[i]), i % 2 == 0 ? Facing.East : Facing.West);
	}

	// As formas dominadas, sem a cena: o corpo, o cabelo e a cauda de cada uma.
	private async Tarefa Formas(GameServer srv, int eu, Vec2 chao)
	{
		string[] formas = ["", "ssj1", "ssj2", "ssj3", "ssj4", "ssg", "blue", "legendary", "ui_perfected", "ultra_ego"];
		foreach (var (jovem, mulher, foto) in new[] { (false, false, "50-formas-adulto"), (true, false, "51-formas-jovem"), (false, true, "53-formas-mulher") })
		{
			var ids = new List<int>();
			for (int i = 0; i < formas.Length; i++)
				ids.Add(srv.Palco481_Corpo(eu, new Vec2(chao.X + i * 38, chao.Y), "Saiyan", mulher ? "Female" : "Male", jovem ? 10 : 25,
					Ficha(0, jovem ? "Kid Gohan" : mulher ? "Vegeta" : "Goku", "Clothes_TurtleSuit"), Facing.South));
			await Ate(() => ids.All(i => Folha(i).Length > 0), 10);
			string vestiu = string.Join(' ', formas.Select((f, i) => f.Length == 0 ? "base" : f + (srv.Palco481_Forma(ids[i], f) ? "" : " NAO")));
			await Enquadrar(new Vec2(chao.X + 171, chao.Y), 3.2f);
			await Segundos(2.5);
			Prova(ids.All(i => Folha(i).Length > 0) && !vestiu.Contains("NAO"), $"T5 {foto[3..]}: {vestiu}");
			await Foto(foto);
			foreach (int i in ids) srv.Palco481_Virar(i, Facing.East);
			await Segundos(0.4);
			await Foto(foto + "-lado");
			srv.Palco481_Limpar();
			await Segundos(0.6);
		}
	}

	// (2026-12-23, o pedido 481) O Super Saiyajin 4 tira a roupa acima da cintura, e ela volta ao sair: antes, dentro (frente, costas e lado) e depois.
	private async Tarefa RoupaNoSsj4(GameServer srv, int eu, Vec2 chao)
	{
		string[][] trajes =
		[
			["Clothes_TurtleSuit"], ["Clothes_SaiyanSuit", "Armor/Armor1"], ["Clothes_GokuJacketandPants", "Clothes_Gloves", "Clothes_Boots"], ["Clothes_KaioSuit"],
			["Clothes_Pants", "Clothes_ShortSleeveShirt", "FlowingCape"], ["Clothes Guardian"], ["Clothes_HoodedCloak"],
				["Clothes_WarriorPants", "ClothesNeroJacket", "Clothes_Headband"],
			["Clothes_TimePatrolCoat"]
		];
		var ids = new List<int>();
		for (int i = 0; i < trajes.Length; i++)
			ids.Add(srv.Palco481_Corpo(eu, new Vec2(chao.X + i * 42, chao.Y), "Saiyan", i % 4 == 2 ? "Female" : "Male", 25,
				Ficha(0, i % 2 == 0 ? "Goku" : "Vegeta", trajes[i]), Facing.South));
		await Ate(() => ids.All(i => Folha(i).Length > 0), 10);
		await Enquadrar(new Vec2(chao.X + 168, chao.Y), 3.2f);
		await Segundos(1);
		await Foto("52-ssj4-roupa-antes");
		bool entrou = ids.All(i => srv.Palco481_Forma(i, "ssj4"));
		await Segundos(2.5);
		await Foto("52-ssj4-roupa-na-forma");
		foreach (var (rumo, nome) in new[] { (Facing.North, "costas"), (Facing.East, "lado") })
		{
			foreach (int i in ids) srv.Palco481_Virar(i, rumo);
			await Segundos(0.4);
			await Foto("52-ssj4-roupa-" + nome);
		}
		foreach (int i in ids) { srv.Palco481_Virar(i, Facing.South); srv.Palco481_SairDaForma(i); }
		await Segundos(2.5);
		await Foto("52-ssj4-roupa-depois");
		Prova(entrou && ids.All(i => Folha(i).Length > 0), "T5.1 a roupa dos nove no SSJ4 e de volta");
		srv.Palco481_Limpar();
		await Segundos(0.6);
	}

	// As teclas do jogador: o golpe que a mao dele escolhe e o que o servidor conta pra todo mundo; a guarda e o C no proprio corpo.
	private async Tarefa NasTeclas(GameServer srv, int eu, Vec2 chao)
	{
		_chao = chao;
		srv.Palco481_Por(eu, Em(5), Facing.South);
		await Enquadrar(new Vec2(chao.X + 176, chao.Y), 3.4f);
		await Segundos(0.8);
		string soco = Teclas.NomeNoMotor("attack"), guarda = Teclas.NomeNoMotor("guard"), carga = Teclas.NomeNoMotor("transformar");
		string[] familias = ["attack", "lpunch", "kick", "lkick"];
		var meus = new List<string>();
		int discorda = 0;
		for (int k = 0; k < 12 || k < 40 && meus.Distinct().Count(m => m.Length > 0) < 4; k++)
		{
			string meu = "";
			Input.ActionPress(soco);
			await Ate(() => (meu = Familia(Pose(eu))).Length > 0, 1);
			Input.ActionRelease(soco);
			await Segundos(0.2);
			if (meu.Length == 0 || familias[srv.Palco481_GolpeDe(eu)] != meu) discorda++;
			meus.Add(meu);
			await Ate(() => Familia(Pose(eu)).Length == 0, 1.2);
			await Segundos(0.3);
		}
		Prova(discorda == 0 && meus.Distinct().Count() == 4 && !meus.Zip(meus.Skip(1)).Any(g => g.First == g.Second),
			$"T3.9 o golpe da minha tecla e o que o servidor conta: {string.Join(' ', meus)}, {discorda} diferentes");
		Input.ActionPress(guarda);
		bool ergueu = await Ate(() => Pose(eu) == "block_south", 2);
		await Foto("29-minha-guarda");
		Input.ActionRelease(guarda);
		bool baixou = await Ate(() => Pose(eu).StartsWith("default") || Pose(eu).StartsWith("walk"), 2);
		Input.ActionPress(carga);
		bool carregou = await Ate(() => Pose(eu) == "powerup_south", 2);
		await Segundos(0.4);
		await Foto("29-minha-carga");
		Input.ActionRelease(carga);
		bool soltou = await Ate(() => Pose(eu).StartsWith("default") || Pose(eu).StartsWith("walk"), 2);
		Prova(ergueu && baixou && carregou && soltou, $"T3.10 a guarda e o C no meu corpo: {ergueu} {baixou} {carregou} {soltou}, {Pose(eu)}");
		srv.Palco481_Por(eu, new Vec2(chao.X + 5 * T, chao.Y - 3 * T), Facing.South);
		await Segundos(0.5);
	}

	private async Tarefa Luta(GameServer srv, int eu, Vec2 chao)
	{
		await Quatro(srv, eu, chao);
		var (a, b, c, d) = (_quatro[0], _quatro[1], _quatro[2], _quatro[3]);
		Prova((Folha(a), Folha(b), Folha(c), Folha(d)) is ("A41", "A41", "J41", "J40"),
			$"T3.1 adultos e menores de 18 na tela do vizinho: {Folha(a)} {Folha(b)} {Folha(c)} {Folha(d)}");
		await Segundos(0.8);
		World.Instancia?.DecalquesDeTeste?.Limpar();   // o palco tira o rabo de quem nao e Saiyajin, e isso respinga sangue em volta deles
		await Foto("30-parados");
		srv.Palco481_Guarda(b, true);
		srv.Palco481_Guarda(d, true);
		Prova(await Ate(() => Pose(b).StartsWith("block_") && Pose(d).StartsWith("block_"), 3), $"T3.2 a guarda usa o quadro de guarda: {Pose(b)} {Pose(d)}");
		await Foto("31-guarda");
		srv.Palco481_Guarda(b, false);
		srv.Palco481_Guarda(d, false);
		var vistos = new List<string>();
		for (int golpe = 0; golpe < 16 || golpe < 40 && vistos.Distinct().Count(v => v.Length > 0) < 4; golpe++)
		{
			Lugares(srv);
			await Segundos(0.25);
			srv.Palco481_Golpe(a, b);
			srv.Palco481_Golpe(c, d);
			string novo = "";
			await Ate(() => (novo = Familia(Pose(a))).Length > 0, 0.8);
			vistos.Add(novo);
			if (golpe < 6) { await Ate(() => Boneco(a)!.QuadroDeTeste481 > 0, 0.3); await Foto("32-golpe-" + (golpe + 1)); }
			await Ate(() => Familia(Pose(a)).Length == 0, 1.2);
		}
		int repetidos = vistos.Zip(vistos.Skip(1)).Count(p => p.First == p.Second && p.First.Length > 0);
		Prova(vistos.All(v => v.Length > 0) && vistos.Distinct().Count() == 4 && repetidos == 0,
			$"T3.3 soco e chute se revezam ao acaso: {string.Join(' ', vistos)}");
		await Segundos(1.2);
		Lugares(srv);
		var filme = Filme("luta", 5, new Rect2I(60, 200, 1160, 320));
		for (int golpe = 0; golpe < 9; golpe++)
		{
			Lugares(srv);
			srv.Palco481_Golpe(golpe % 3 == 2 ? b : a, golpe % 3 == 2 ? a : b);
			srv.Palco481_Golpe(golpe % 3 == 2 ? d : c, golpe % 3 == 2 ? c : d);
			await Segundos(0.5);
		}
		await filme;

		// ---- o que vai na cabeca ----
		foreach (int i in new[] { a, c }) srv.Palco481_Aureola(i, scouter: true);
		await Ate(() => Boneco(a)!.UsandoDeTeste.Scouter && Boneco(c)!.UsandoDeTeste.Scouter, 4);
		foreach (int i in new[] { a, c }) { Boneco(i)!.MostrarAureola(true); srv.Palco481_Virar(i, Facing.South); }
		await Segundos(0.4);
		await Foto("36-scouter-e-aureola");
		foreach (int i in new[] { a, c }) Boneco(i)!.MostrarAureola(false);

		srv.Palco481_Limpar();
		await Segundos(0.6);
	}

	private async Tarefa CargaEArremesso(GameServer srv, int eu, Vec2 chao)
	{
		await Quatro(srv, eu, chao);
		var (a, b, c, d) = (_quatro[0], _quatro[1], _quatro[2], _quatro[3]);
		// ---- a carga do C ----
		foreach (int i in _quatro) srv.Palco481_Virar(i, Facing.South);
		await Segundos(0.6);
		var filme = Filme("carga", 2.6, new Rect2I(60, 160, 1160, 360));
		foreach (int i in _quatro) srv.Palco481_Carga(i, true);
		Prova(await Ate(() => _quatro.All(i => Pose(i).StartsWith("powerup")), 3), $"T3.4 segurar o C usa o quadro powerup: {Pose(a)} {Pose(c)}");
		await Segundos(0.6);
		await Foto("33-carga");
		await Segundos(0.8);
		foreach (int i in _quatro) srv.Palco481_Carga(i, false);
		await filme;

		// ---- o arremesso: voo no ar, nocaute so no chao ----
		srv.Palco481_Por(a, Em(0), Facing.East);
		srv.Palco481_Por(c, Em(0), Facing.East);
		srv.Palco481_Por(d, Em(10.4), Facing.West);
		srv.Palco481_Por(b, Em(2), Facing.West);
		srv.Palco481_Nocaute(b);
		srv.Palco481_Nocaute(d);
		Prova(await Ate(() => Pose(b).StartsWith("ko") && Pose(d).StartsWith("ko"), 3), $"T3.5 desmaiado no chao: {Pose(b)} {Pose(d)}");
		await Segundos(0.6);
		await Foto("34-nocaute");
		filme = Filme("arremesso", 2.4, new Rect2I(60, 200, 1160, 320));
		await NoArremesso(srv, b, new Vec2(1, 0), "35-arremesso", certo: true);
		await filme;
		await Segundos(1.5);
		srv.Palco481_Por(b, Em(2), Facing.West);
		await Segundos(0.6);
		GameServer.KoNoArremessoDeTeste = true;
		try { await NoArremesso(srv, b, new Vec2(1, 0), "", certo: false); }
		finally { GameServer.KoNoArremessoDeTeste = false; }
		await Segundos(0.6);
		srv.Palco481_Por(b, Em(2), Facing.West);
		await Segundos(0.6);
		RemotePlayer.PousoNaHoraDeTeste = true;
		try { await NoArremesso(srv, b, new Vec2(1, 0), "", certo: false, pousoCedo: true); }
		finally { RemotePlayer.PousoNaHoraDeTeste = false; }

		// ---- o mesmo no corpo do proprio jogador ----
		srv.Palco481_Por(b, Em(0), Facing.West);
		srv.Palco481_Por(eu, Em(2), Facing.West);
		await Segundos(0.8);
		srv.Palco481_Nocaute(eu);
		await Ate(() => Pose(eu).StartsWith("ko"), 3);
		await NoArremesso(srv, eu, new Vec2(1, 0), "39-arremesso-meu", certo: true);
		srv.Palco481_Acordar(eu);

		// ---- a morte do jovem ----
		int morto = srv.Palco481_Morte(d);
		Prova(await Ate(() => Folha(morto).Length > 0, 8) && Folha(morto) == "J40" && Pose(morto).StartsWith("ko"),
			$"T3.8 o cadaver conserva o corpo jovem, deitado: {Folha(morto)} {Pose(morto)}");
		await Foto("38-cadaver");
		srv.Palco481_Limpar();
	}

	private static string Familia(string pose) =>
		new[] { "lpunch", "lkick", "attack", "kick" }.FirstOrDefault(f => pose.StartsWith(f + "_", StringComparison.Ordinal)) ?? "";

	// Na tela: enquanto o corpo anda pelo golpe ele veste o voo; o nocaute so aparece com ele parado.
	private async Tarefa NoArremesso(GameServer srv, int b, Vec2 rumo, string foto, bool certo, bool pousoCedo = false)
	{
		var node = World.Instancia!.CorpoDeTeste(b)!;
		srv.Palco481_Arremesso(b, rumo, 6);
		Vector2 antes = node.Position, inicio = antes;
		int voando = 0, deitadoAndando = 0;
		bool fotografei = foto.Length == 0;
		for (ulong fim = Time.GetTicksMsec() + 1800; Time.GetTicksMsec() < fim; )
		{
			await Quadros(1);
			float andou = node.Position.DistanceTo(antes);
			antes = node.Position;
			if (andou < 1.5f) continue;
			if (Pose(b).StartsWith("flight")) voando++;
			else if (Pose(b).StartsWith("ko")) deitadoAndando++;
			if (!fotografei && voando > 5) { fotografei = true; await Foto(foto); }
		}
		string conta = $"{voando} quadros voando, {deitadoAndando} deitado em movimento, {node.Position.DistanceTo(inicio):0} pontos, no fim {Pose(b)}";
		if (certo) Prova(voando > 5 && deitadoAndando <= 1 && Pose(b).StartsWith("ko"), "T3.5a o desmaiado arremessado voa e so deita no pouso: " + conta);
		else if (pousoCedo) Prova(voando > 5 && deitadoAndando > 3, "T3.5c CONTRAPROVA com o pouso na chegada do pacote: " + conta);
		else Prova(voando == 0 && deitadoAndando > 5, "T3.5b CONTRAPROVA com o defeito ligado: " + conta);
	}

	// Todos os lutadores que tinham folha propria, em fila, e os quatro golpes de cada um na vez deles.
	private async Tarefa Viloes(GameServer srv, int eu, Vec2 chao)
	{
		string[][] filas =
		[
			["raditz", "nappa", "vegeta_saiyajin", "cui", "guldo", "recoome", "burter", "jeice", "ginyu", "soldado_do_freeza"],
			["freeza_vegeta", "freeza_namek", "mecha_freeza", "king_cold", "androide_17", "androide_18", "cell", "cell_jr", "bills", "whis"],
			["babidi", "pui_pui", "dabura", "saibaman_1", "patriarca", "rei_vegeta", "principe_vegeta", "majin_boo", "mestre_yardrat", "yakon"],
			["cidadao", "cidadao", "lutador_de_torneio", "habitante_yardrat", "patrulheiro_galactico", "soldado_do_freeza", "soldado_do_freeza",
				"soldado_do_freeza", "supremo_kaioh", "broly_vampa"],
		];
		int f = 0;
		foreach (string[] fila in filas)
		{
			f++;
			var ids = new List<(string Molde, int Id)>();
			// o Yakon ocupa tres lugares: os outros da fila dele ficam mais juntos
			float passo = fila[^1] == "yakon" ? 34 : 38;
			for (int i = 0; i < fila.Length; i++)
				ids.Add((fila[i], srv.Palco481_Npc(eu, fila[i], new Vec2(chao.X + i * passo + (fila[i] == "yakon" ? 30 : 0), chao.Y), Facing.South)));
			await Ate(() => ids.All(p => p.Id == 0 || Boneco(p.Id)?.FolhaDoCorpo != null), 12);
			await Segundos(1.2);
			await Enquadrar(new Vec2(chao.X + 171, chao.Y), 3.2f);
			foreach (var (molde, id) in ids)
				Prova(id != 0 && Boneco(id)?.FolhaDoCorpo != null, $"T4.{f} {molde}: corpo {Folha(id)} de {Boneco(id)?.FolhaDoCorpo?.ResourcePath.GetFile()}");
			await Foto($"4{f}-viloes");
			foreach (Facing rumo in new[] { Facing.East, Facing.North })
			{
				foreach (var (_, id) in ids) srv.Palco481_Virar(id, rumo);
				await Segundos(0.35);
				await Foto($"4{f}-viloes-{(rumo == Facing.East ? "lado" : "costas")}");
			}
			foreach (var (_, id) in ids) { srv.Palco481_Virar(id, Facing.South); srv.Palco481_Guarda(id, true); }
			await Segundos(0.35);
			await Foto($"4{f}-viloes-guarda");
			foreach (var (_, id) in ids) { srv.Palco481_Guarda(id, false); srv.Palco481_Nocaute(id); }
			await Segundos(0.6);
			await Foto($"4{f}-viloes-nocaute");
			srv.Palco481_Limpar();
			await Segundos(0.6);
		}
	}
}
#endif
