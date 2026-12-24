using Godot;
using Jandirus.Core.Appearance;
using Jandirus.Core.Races;
using Jandirus.Net;
using LiteNetLib.Utils;
using Tarefa = System.Threading.Tasks.Task;

namespace Jandirus.Client;

/// <summary>
/// O ROBO DOS CORPOS DE RACA E DOS FROST DO TORNEIO (`--diagcorposderaca`, 2026-10-18). Os dois pedidos do dono que sao de CARA:
/// *"a raça saibamen n ta com o icone do saibamen, ta com de humano, (talvez outras raças tb, resolva isso)"* e *"e no torneio os frost
/// demons tao sempre usando o mesmo sprite, coloca mais variaçao, tem varios sprites de frost"*.
///
/// Com janela e com `--host`, nascendo Humano no campo aberto da Terra:
///   1. uma fila de figurantes, um por raca, cada um com o corpo de repouso que o catalogo da (o primeiro da lista: o retrato da raca) -- o
///      Humano no comeco, de referencia -- foto `racas-1-corpos.png`; e (2026-10-19) o Saibaman SEM os olhos de gente por cima dos dele (*"o
///      overlay de olho no saibaman pode tirar, pq ele fica bugado"*), com o Humano de referencia vestindo os seus;
///   1c. CONTRA-EXEMPLO (`VisualCatalog.SaibamanComOlhosDeGenteDeTeste`): um Saibaman novo com os olhos de gente, o jogo de antes -- foto
///      `racas-1c-defeito-olhos.png`;
///   2. CONTRA-EXEMPLO (`VisualCatalog.SemOsCorposDasRacasNovasDeTeste`): a mesma fila com o catalogo de antes, todos humanos palidos -- foto
///      `racas-2-defeito.png`;
///   3. a CRIACAO do Saibaman, na etapa da aparencia, sem o "None" do DM no texto e (2026-10-19) sem os olhos de gente na previa nem o
///      "Colorir os olhos" -- foto `racas-3-criacao-saibaman.png`; e os contra-exemplos (`CreationScreen.NoneNaListaDeTeste`, "Linhagens
///      possíveis: None.") -- foto `racas-3b-criacao-defeito.png` -- e (`VisualCatalog.SaibamanComOlhosDeGenteDeTeste`) -- foto
///      `racas-3c-criacao-olhos-defeito.png`;
///   4. oito Frost Demons vestidos pela porta dos NPCs (`AparenciaDeNpc`, com o molde do torneio) -- foto `frost-1-variedade.png`;
///   5. CONTRA-EXEMPLO (`GameServer.FrostNpcSemVariedadeDeTeste`): os oito iguais, o "Changeling Frieza 2" de antes -- foto `frost-2-defeito.png`.
///
///     Godot --path . --host --rede 8465 --campoteste 12 --horateste 0.5 --semfauna --diagcorposderaca --raca Human --conta bancada_corpos --nome Retratista
/// </summary>
public partial class RoboDosCorposDeRaca : Node
{
	private readonly List<string> _linhas = [];
	private readonly List<string> _falhas = [];

	private static GameClient? C => GameClient.Instance;
	private static Jandirus.Server.GameServer? S => Jandirus.Server.GameServer.Instance;

	/// <summary>As racas da fila, na ordem: o Humano de referencia e as onze que ganharam corpo proprio.</summary>
	private static readonly string[] Racas =
		["Human", "Saibaman", "Makyo", "Android", "Alien", "Arlian", "Kanassa", "Gray", "Heran", "Meta", "Yardrat", "SpiritDoll"];

	/// <summary>
	/// AS CASAS DA FOTO, em tiles a partir do jogador (que a camera poe no centro da tela de 1280x720, 96 px por tile): fora dos paineis -- o
	/// de status (no alto a esquerda), o do boneco (no alto a direita) e o chat (embaixo a esquerda) -- e fora do proprio jogador. A primeira
	/// rodada (job89) fotografou o Humano de referencia atras do painel de status, o Arlian atras do boneco e um Frost em cima do jogador.
	/// </summary>
	private static readonly (float X, float Y)[] CasasDasRacas =
		[(-3, -2), (-1.5f, -2), (0, -2), (1.5f, -2), (3, -2), (-6, 0), (-4.5f, 0), (-3, 0), (-1.5f, 0), (1.5f, 0), (3, 0), (4.5f, 0)];

	/// <summary>As oito casas dos Frost: a fileira do jogador, quatro de cada lado.</summary>
	private static readonly (float X, float Y)[] CasasDosFrost =
		[(-6, 0), (-4.5f, 0), (-3, 0), (-1.5f, 0), (1.5f, 0), (3, 0), (4.5f, 0), (6, 0)];

	/// <summary>O corpo de repouso que cada uma tem que vestir -- o nome da folha (sem pasta nem extensao).</summary>
	private static readonly Dictionary<string, string> Esperado = new()
	{
		["Human"] = "NewPaleMale", ["Saibaman"] = "Saibaman - Form 1", ["Makyo"] = "Makyojin", ["Android"] = "GochekAndroid",
		["Alien"] = "Konatsu", ["Arlian"] = "Arlian", ["Kanassa"] = "Kanassan", ["Gray"] = "Jiren", ["Heran"] = "spacepirate",
		["Meta"] = "MetaM", ["Yardrat"] = "Yardrat", ["SpiritDoll"] = "Spirit Doll",
	};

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

	private static CharacterVisual? Boneco(int id) =>
		(World.Instancia?.FindChild($"Remoto{id}", true, false) as RemotePlayer)?.GetNodeOrNull<CharacterVisual>("Visual");

	/// <summary>O nome da folha do corpo que o boneco veste agora (sem pasta nem extensao), ou "" sem boneco.</summary>
	private static string Folha(int id) => Boneco(id)?.FolhaDoCorpoDeTeste is { Length: > 0 } f ? System.IO.Path.GetFileNameWithoutExtension(f) : "";

	private async Tarefa Percurso()
	{
		bool pronto = await Ate(() => C is { Connected: true, LocalId: > 0 } && World.Instancia != null && S != null, 60);
		Conferir(pronto, "em 60 s o cliente conectou, o mundo nasceu e o servidor esta neste processo");
		if (!pronto || C is not { } cli || S is not { } srv) return;
		int eu = cli.LocalId;
		await Segundos(1.5);
		GD.Print("[dcorpos] ===== OS CORPOS DE RACA E OS FROST DO TORNEIO, NA TELA (dono, 2026-10-18) =====");
		srv.EmbateDeFoto_CeuLimpo(eu);

		// ---- 1. a fila das racas ----
		List<int> fila = srv.PalcoCorpos_Fila(eu, Racas, CasasDasRacas);
		bool vestidos = await Ate(() => fila.All(i => Folha(i).Length > 0), 10);
		await Segundos(0.6);
		List<string> erradas = [.. Racas.Select((r, i) => (r, f: Folha(fila[i]))).Where(x => x.f != Esperado[x.r]).Select(x => $"{x.r}={x.f}")];
		Conferir(vestidos && erradas.Count == 0,
				 "1. CADA RACA COM O SEU CORPO (*\"a raça saibamen n ta com o icone do saibamen, ta com de humano\"*): o Saibaman de Saibaman, o Makyo, o "
				 + "Androide, os alienigenas (Alien, Arlian, Kanassa, Gray) e as quatro do corpo proprio que o DM nao alcancava (Heran, Meta, Yardrat, "
				 + $"Spirit Doll) -- e o Humano de referencia, de humano{(erradas.Count > 0 ? $" (erradas: {string.Join(", ", erradas)})" : "")}");
		CharacterVisual? saibaman = Boneco(fila[Array.IndexOf(Racas, "Saibaman")]), humano = Boneco(fila[0]);
		Conferir(saibaman is { OlhosVisiveisDeTeste: false } && humano is { OlhosVisiveisDeTeste: true },
				 "1b. (2026-10-19) O SAIBAMAN SEM OS OLHOS DE GENTE (*\"o overlay de olho no saibaman pode tirar, pq ele fica bugado\"*): a folha dele ja traz "
				 + "os olhos vermelhos, e a camada de olhos fica apagada nele -- e acesa no Humano de referencia "
				 + $"(Saibaman {saibaman?.OlhosVisiveisDeTeste}, Humano {humano?.OlhosVisiveisDeTeste})");
		Fotografar("user://racas-1-corpos.png");
		srv.PalcoCorpos_Tirar(fila);
		await Segundos(0.8);

		// ---- 1c. o contra-exemplo dos olhos ----
		VisualCatalog.SaibamanComOlhosDeGenteDeTeste = true;
		try
		{
			List<int> comOlhos = srv.PalcoCorpos_Fila(eu, ["Saibaman"], [(0, -2)]);
			bool vestido = await Ate(() => comOlhos.All(i => Folha(i).Length > 0), 10);
			await Segundos(0.6);
			CharacterVisual? defeito = comOlhos.Count > 0 ? Boneco(comOlhos[0]) : null;
			Conferir(vestido && defeito is { OlhosVisiveisDeTeste: true },
					 "CONTRA-EXEMPLO (defeito injetado: o Saibaman com os olhos de gente, o jogo de antes): um Saibaman novo nasce com a camada de olhos acesa "
					 + $"por cima dos dele ({defeito?.OlhosVisiveisDeTeste}) -- a regua do passo 1b reprovaria");
			Fotografar("user://racas-1c-defeito-olhos.png");
			srv.PalcoCorpos_Tirar(comOlhos);
		}
		finally { VisualCatalog.SaibamanComOlhosDeGenteDeTeste = false; }
		await Segundos(0.8);

		// ---- 2. o contra-exemplo ----
		VisualCatalog.SemOsCorposDasRacasNovasDeTeste = true;
		try
		{
			List<int> velha = srv.PalcoCorpos_Fila(eu, Racas, CasasDasRacas);
			await Ate(() => velha.All(i => Folha(i).Length > 0), 10);
			await Segundos(0.6);
			int humanos = velha.Count(i => Folha(i) == "NewPaleMale");
			Conferir(humanos == Racas.Length,
					 $"CONTRA-EXEMPLO (defeito injetado: o catalogo sem as racas novas, o jogo de antes): a mesma fila sai inteira de humano palido ({humanos} de "
					 + $"{Racas.Length}) -- a regua do passo 1 reprovaria");
			Fotografar("user://racas-2-defeito.png");
			srv.PalcoCorpos_Tirar(velha);
		}
		finally { VisualCatalog.SemOsCorposDasRacasNovasDeTeste = false; }
		await Segundos(0.8);

		// ---- 3. a criacao do Saibaman ----
		// No jogo a criacao vem ANTES do mundo: a interface dele (o chat, os paineis) e apagada pra foto, como o robo do vestido faz.
		var tela = new CreationScreen { Name = "CriacaoDoSaibaman" };
		AddChild(tela);
		await Quadros(2);
		await ReabrirNaAparencia(tela);
		List<CanvasLayer> apagadas = ApagarAInterfaceMenos(tela);
		try
		{
			string titulo = tela.TituloDaEtapaDeTeste;
			string corpo = srv.PalcoCorpos_PrimeiroCorpo("Saibaman");
			string texto = tela.DescricaoDeTeste;
			Conferir(titulo == "APARÊNCIA" && corpo.Contains("Saibaman - Form 1") && texto.Contains("Sem variação de linhagem") && !texto.Contains("None"),
						   $"3. A CRIACAO do Saibaman chega a etapa da aparencia ('{titulo}') com o corpo dele na previa ({System.IO.Path.GetFileNameWithoutExtension(corpo)}), "
						   + $"e o texto da raca sem o \"None\" do DM (\"{texto}\")");
			Conferir(!tela.ColorirOsOlhosDeTeste && !tela.OlhosNaPreviaDeTeste,
						   "3b. (2026-10-19) ...e SEM OS OLHOS DE GENTE: a previa do Saibaman sem a camada de olhos, e a etapa sem o \"Colorir os olhos\" (nao ha o "
						   + $"que tingir) -- linha {tela.ColorirOsOlhosDeTeste}, olhos na previa {tela.OlhosNaPreviaDeTeste}");
			await Segundos(0.5);
			Fotografar("user://racas-3-criacao-saibaman.png");

			CreationScreen.NoneNaListaDeTeste = true;
			try
			{
				await ReabrirNaAparencia(tela);
				string comODefeito = tela.DescricaoDeTeste;
				Conferir(comODefeito.Contains("Linhagens possíveis: None"),
							   $"CONTRA-EXEMPLO (defeito injetado: o \"None\" do DM na lista, o jogo de antes): o texto volta a dizer \"{comODefeito}\" -- a regua do "
							   + "passo 3 reprovaria");
				await Segundos(0.4);
				Fotografar("user://racas-3b-criacao-defeito.png");
			}
			finally { CreationScreen.NoneNaListaDeTeste = false; }

			VisualCatalog.SaibamanComOlhosDeGenteDeTeste = true;
			try
			{
				await ReabrirNaAparencia(tela);
				Conferir(tela.ColorirOsOlhosDeTeste && tela.OlhosNaPreviaDeTeste,
							   "CONTRA-EXEMPLO (defeito injetado: o Saibaman com os olhos de gente, o jogo de antes): a previa volta a vestir os olhos e a etapa volta a "
							   + $"oferecer o \"Colorir os olhos\" (linha {tela.ColorirOsOlhosDeTeste}, olhos {tela.OlhosNaPreviaDeTeste}) -- a regua do passo 3b reprovaria");
				await Segundos(0.4);
				Fotografar("user://racas-3c-criacao-olhos-defeito.png");
			}
			finally { VisualCatalog.SaibamanComOlhosDeGenteDeTeste = false; }

			await ProvarJanemba430(tela);
			await ProvarBardock432(tela);
		}
		finally { DevolverAInterface(apagadas); }
		tela.QueueFree();
		await Segundos(0.5);

		// ---- 4. os Frost do torneio ----
		List<int> frost = srv.PalcoCorpos_FrostDoTorneio(eu, CasasDosFrost);
		await Ate(() => frost.All(i => Folha(i).Length > 0), 10);
		await Segundos(0.6);
		string[] bases = [.. frost.Select(Folha)];
		Conferir(bases.Distinct().Count() >= 5,
				 $"4. OS FROST DO TORNEIO VARIAM (*\"tem varios sprites de frost\"*): oito vestidos pela porta dos NPCs com o molde do torneio saem com "
				 + $"{bases.Distinct().Count()} corpos de repouso diferentes ({string.Join(", ", bases)})");
		Fotografar("user://frost-1-variedade.png");
		srv.PalcoCorpos_Tirar(frost);
		await Segundos(0.8);

		// ---- 5. o contra-exemplo ----
		Jandirus.Server.GameServer.FrostNpcSemVariedadeDeTeste = true;
		try
		{
			List<int> iguais = srv.PalcoCorpos_FrostDoTorneio(eu, CasasDosFrost);
			await Ate(() => iguais.All(i => Folha(i).Length > 0), 10);
			await Segundos(0.6);
			string[] basesIguais = [.. iguais.Select(Folha)];
			Conferir(basesIguais.Distinct().Count() == 1,
					 $"CONTRA-EXEMPLO (defeito injetado: a lista padrao do DM, o jogo de antes): os oito saem com o MESMO corpo ({basesIguais.FirstOrDefault()}) "
					 + "-- a regua do passo 4 reprovaria");
			Fotografar("user://frost-2-defeito.png");
			srv.PalcoCorpos_Tirar(iguais);
		}
		finally { Jandirus.Server.GameServer.FrostNpcSemVariedadeDeTeste = false; }
		await Segundos(0.5);

		// ---- 6. (2026-10-24) os Androides 17 e 18, com a arte que o dono trouxe ----
		(float X, float Y)[] casasDosAndroides = [(-1.5f, 0), (1.5f, 0)];
		List<int> andr = srv.PalcoCorpos_Androides(eu, casasDosAndroides);
		bool vestidos2 = andr.Count == 2 && await Ate(() => andr.All(i => Folha(i).Length > 0), 10);
		await Segundos(0.6);
		CharacterVisual? v17 = vestidos2 ? Boneco(andr[0]) : null, v18 = vestidos2 ? Boneco(andr[1]) : null;
		Conferir(v17 != null && Folha(andr[0]) == "NewPaleMale"
				 && v17.RoupasNoCorpoDeTeste() is [var roupa17] && roupa17.EndsWith("/Android17 Suit.tres", StringComparison.Ordinal)
				 && v17.CabeloDeTeste.Contains("Hair_Long", StringComparison.Ordinal)
				 && v17.TintaDoCabeloDeTeste is { Modo: 0 } t17 && t17.Tinta.DistanceTo(new Vector3(10, 10, 10) / 255f) < 0.01f,
				 "6. O ANDROIDE 17 (*\"o 17 vai usar a roupa do 17\"*): a roupa dele por cima do corpo palido do DM, e o cabelo `Long` preto "
				 + $"(*\"deve usar o cabelo q era no DM\"*) -- corpo {(andr.Count > 0 ? Folha(andr[0]) : "?")}, roupa "
				 + $"[{string.Join(", ", v17?.RoupasNoCorpoDeTeste() ?? [])}], cabelo {v17?.CabeloDeTeste} {v17?.TintaDoCabeloDeTeste}");
		Conferir(v18 != null && Folha(andr[1]) == "Android 18 Base" && v18.RoupasNoCorpoDeTeste().Count == 0 && !v18.OlhosVisiveisDeTeste
				 && v18.CabeloDeTeste.Contains("Android18", StringComparison.Ordinal)
				 && v18.TintaDoCabeloDeTeste is { Modo: 0 } t18 && t18.Tinta.DistanceTo(new Vector3(255, 222, 120) / 255f) < 0.01f,
				 "6b. A ANDROIDE 18 (*\"a 18 vai ter o corpo base da 18\"*): a folha dela, sem roupa por cima e sem os olhos de gente (a folha "
				 + $"traz os dela), com o corte `Android 18` no loiro do DM -- corpo {(andr.Count > 1 ? Folha(andr[1]) : "?")}, "
				 + $"{v18?.RoupasNoCorpoDeTeste().Count} peca(s), olhos {v18?.OlhosVisiveisDeTeste}, cabelo {v18?.CabeloDeTeste} {v18?.TintaDoCabeloDeTeste}");
		Fotografar("user://androides-1.png");
		srv.PalcoCorpos_Tirar(andr);
		await Segundos(0.8);

		// ---- 7. o contra-exemplo da 18 ----
		Jandirus.Server.GameServer.AndroideComOCorpoDoPovoDeTeste = true;
		try
		{
			List<int> doPovo = srv.PalcoCorpos_Androides(eu, casasDosAndroides);
			await Ate(() => doPovo.Count == 2 && doPovo.All(i => Folha(i).Length > 0), 10);
			await Segundos(0.6);
			string folha18 = doPovo.Count > 1 ? Folha(doPovo[1]) : "";
			Conferir(folha18.Length > 0 && folha18 != "Android 18 Base",
					 $"CONTRA-EXEMPLO (defeito injetado: a 18 com o corpo do povo, o jogo de antes): ela sai de `{folha18}` -- a regua do passo 6b reprovaria");
			Fotografar("user://androides-2-defeito.png");
			srv.PalcoCorpos_Tirar(doPovo);
		}
		finally { Jandirus.Server.GameServer.AndroideComOCorpoDoPovoDeTeste = false; }
		await Segundos(0.5);
	}

	// (2026-12-18, o pedido 430) Aperta os controles da criacao real, sem enviar outra ficha ao servidor da bancada.
	private async Tarefa ProvarJanemba430(CreationScreen tela)
	{
		async Tarefa Clicar(string texto)
		{
			tela.FindChildren("*", nameof(Button), true, false).OfType<Button>()
				.FirstOrDefault(b => b.Text == texto && b.IsVisibleInTree() && !b.Disabled)?.EmitSignal(BaseButton.SignalName.Pressed);
			await Quadros(3);
		}

		await ReabrirNaAparencia(tela, "Demon");
		if (tela.FindChild("CorpoDaCriacao", true, false) is not OptionButton corpo || corpo.ItemCount <= EvolucaoDemonio.CorpoInicial
			|| tela.FindChild("Previa", true, false) is not CharacterVisual boneco
			|| tela.FindChild("Roxo430", true, false) is not ColorPickerButton roxo
			|| tela.FindChild("Vermelho430", true, false) is not ColorPickerButton vermelho)
		{
			Conferir(false, "CR430.0. Faltaram os controles do Demon ou a previa.");
			return;
		}
		async Tarefa Selecionar(int indice)
		{
			corpo.Select(indice);
			corpo.EmitSignal(OptionButton.SignalName.ItemSelected, (long)indice);
			await Quadros(3);
		}
		static string Hex(ColorPickerButton botao) => botao.Color.ToHtml(false).ToUpperInvariant();
		static void Pintar(ColorPickerButton botao, string hex)
		{
			botao.Color = new Color(hex);
			botao.EmitSignal(ColorPickerButton.SignalName.ColorChanged, botao.Color);
		}
		bool Padrao() => Hex(roxo) == "A486C8" && Hex(vermelho) == "DA2C2C";
		bool Personalizado() => Hex(roxo) == "40D7C4" && Hex(vermelho) == "53427E";

		await Selecionar(1);
		await Clicar("Avançar");
		Conferir(tela.TituloDaEtapaDeTeste == "ROUPA" && !roxo.IsVisibleInTree() && !vermelho.IsVisibleInTree(),
			"CR430.1. Outro corpo do Demon pula a etapa de cores.");
		await Clicar("Voltar");
		await Selecionar(EvolucaoDemonio.CorpoInicial);
		bool inicial = boneco.FolhaDoCorpoDeTeste == EvolucaoDemonio.FolhaInicial;
		Fotografar("user://racas-430-inicial.png");
		await Clicar("Avançar");
		Conferir(inicial && tela.TituloDaEtapaDeTeste == "CORES DA EVOLUÇÃO" && roxo.IsVisibleInTree() && vermelho.IsVisibleInTree()
			&& !roxo.EditAlpha && !vermelho.EditAlpha && Padrao() && boneco.FolhaDoCorpoDeTeste == EvolucaoDemonio.FolhaDoCorpo(111),
			"CR430.2. DemonForm1 abre o Janemba com o roxo e o vermelho originais.");
		Fotografar("user://racas-430-padrao.png");

		Pintar(roxo, "40D7C4");
		bool soORoxo = Hex(roxo) == "40D7C4" && Hex(vermelho) == "DA2C2C";
		Pintar(vermelho, "53427E");
		bool osDois = Personalizado();
		await Clicar("Restaurar cores originais");
		Conferir(soORoxo && osDois && Padrao(), "CR430.3. Os seletores sao independentes e a restauracao devolve as duas cores.");
		Pintar(roxo, "40D7C4");
		Pintar(vermelho, "53427E");
		await Quadros(3);
		Fotografar("user://racas-430-cores.png");

		await Clicar("Avançar");
		Conferir(tela.TituloDaEtapaDeTeste == "ROUPA" && boneco.FolhaDoCorpoDeTeste == EvolucaoDemonio.FolhaInicial,
			"CR430.4. Sair da previa traz o corpo inicial de volta.");
		await Clicar("Voltar");
		Conferir(Personalizado() && boneco.FolhaDoCorpoDeTeste == EvolucaoDemonio.FolhaDoCorpo(111),
			"CR430.5. As escolhas sobrevivem ao Voltar.");
		for (int i = 0; i < 4 && tela.TituloDaEtapaDeTeste != "QUEM É VOCÊ?"; i++) await Clicar("Avançar");
		var nome = tela.FindChildren("*", nameof(LineEdit), true, false).OfType<LineEdit>().FirstOrDefault(b => b.PlaceholderText == "nome do personagem");
		var historia = tela.FindChildren("*", nameof(TextEdit), true, false).OfType<TextEdit>().FirstOrDefault(b => b.IsVisibleInTree());
		if (nome != null) nome.Text = "Rovian";
		if (historia != null) historia.Text = "Visitante de outro mundo.";
		bool enviado = false;
		void Capturar(CharacterDraft ficha, Appearance visual)
		{
			var w = new NetDataWriter();
			w.PutDraft(ficha);
			w.PutAppearance(visual);
			var r = new NetDataReader(w.CopyData());
			var d = r.GetDraft();
			var v = r.GetAppearance();
			enviado = d.Race == "Demon" && v.Corpo == EvolucaoDemonio.CorpoInicial && v.CorPele == null && r.AvailableBytes == 0
				&& v.CorJanemba?.ToString() == "#40D7C4" && v.CorJanemba2?.ToString() == "#53427E";
		}
		tela.Pronto += Capturar;
		try { await Clicar("Entrar no mundo"); }
		finally { tela.Pronto -= Capturar; }
		Conferir(enviado, "CR430.6. A ficha sai com o corpo inicial e suas duas cores futuras, sem tingir a pele atual.");
		bool voltou = tela.ReabrirComOMotivo("Nome ocupado.");
		for (int i = 0; i < 3 && voltou; i++) await Clicar("Voltar");
		Conferir(voltou && roxo.IsVisibleInTree() && Personalizado(), "CR430.7. Recusar o nome nao apaga as cores.");
		await ReabrirNaAparencia(tela, "Demon");
		await Selecionar(EvolucaoDemonio.CorpoInicial);
		await Clicar("Avançar");
		Conferir(roxo.IsVisibleInTree() && Padrao(), "CR430.8. Uma nova vaga recebe as cores originais.");
	}

	// (2026-12-18, o pedido 433) A busca e o filtro da criacao agem sobre os botoes que vestiram a previa.
	private async Tarefa ProvarGrade433(CreationScreen tela, Button escolhido, bool cabelo)
	{
		string nome = cabelo ? "cabelos" : "roupas";
		string controle = cabelo ? "Cabelo" : "Roupa";
		string prefixo = "user://racas-433-" + nome;
		string termo = cabelo ? "Goku" : "Bardock";
		int colunas = cabelo ? 5 : 4;
		int grupoDaEscolha = cabelo ? 4 : 2;   // Espetados e Armaduras
		if (escolhido.GetParent() is not GridContainer grade || grade.GetParent() is not ScrollContainer rolagem
			|| tela.FindChild("Busca" + controle + "433", true, false) is not LineEdit busca || !busca.IsVisibleInTree()
			|| tela.FindChild("Grupo" + controle + "433", true, false) is not OptionButton filtro || !filtro.IsVisibleInTree()
			|| filtro.ItemCount <= (cabelo ? grupoDaEscolha : 8)
			|| tela.FindChild("Vazio" + controle + "433", true, false) is not Label vazio)
		{
			Conferir(false, $"CR433.0. Faltou a grade de {nome} com a busca e a categoria.");
			return;
		}
		Button[] Visiveis() => grade.GetChildren().OfType<Button>().Where(b => b.IsVisibleInTree()).ToArray();
		async Tarefa Buscar(string texto)
		{
			busca.Text = texto;
			busca.EmitSignal(LineEdit.SignalName.TextChanged, texto);
			await Quadros(4);
		}
		async Tarefa Filtrar(int i)
		{
			filtro.Select(i);
			filtro.EmitSignal(OptionButton.SignalName.ItemSelected, (long)i);
			await Quadros(4);
		}

		int posicaoAnterior = rolagem.ScrollVertical;
		rolagem.ScrollVertical = 0;
		await Quadros(4);
		var todas = Visiveis();
		Conferir(grade.Columns == colunas && todas.Length > colunas && escolhido.Icon != null && escolhido.ButtonPressed
			&& escolhido.Size.X >= (cabelo ? 80 : 96) && escolhido.Size.Y >= 72 && filtro.Selected == 0 && busca.Text == "" && !vazio.IsVisibleInTree(),
			$"CR433.1. Grade de {nome} em {colunas} colunas, miniatura com botao ampliado ({escolhido.Size}) e sem filtros iniciais.");
		Fotografar(prefixo + ".png");

		await Filtrar(grupoDaEscolha);
		var grupo = Visiveis();
		Conferir(grupo.Contains(escolhido) && grupo.Length < todas.Length && escolhido.ButtonPressed,
			$"CR433.2. A categoria de {nome} mostra parte das opcoes e preserva a escolha.");
		Fotografar(prefixo + "-categoria.png");

		await Filtrar(0);
		await Buscar(termo);
		var encontrados = Visiveis();
		bool certos = encontrados.Contains(escolhido) && encontrados.Length == (cabelo ? 1 : 2)
			&& (cabelo || encontrados.Any(b => b.TooltipText == "Bandana Bardock"));
		Conferir(certos && escolhido.ButtonPressed, $"CR433.3. A busca de {termo} na grade de {nome} encontrou apenas as opcoes correspondentes.");
		Fotografar(prefixo + "-busca.png");

		if (!cabelo)
		{
			await Filtrar(8);   // Cabeca
			var faixa = Visiveis();
			Conferir(faixa.Length == 1 && faixa[0].TooltipText == "Bandana Bardock" && escolhido.ButtonPressed,
				"CR433.4. Buscar Bardock na categoria de cabeca deixa so a bandana, com a armadura ainda marcada.");
			await Filtrar(0);
		}
		await Buscar("zzz433");
		Conferir(Visiveis().Length == 0 && vazio.IsVisibleInTree() && vazio.Text.Length > 0 && escolhido.ButtonPressed,
			$"CR433.5. Uma busca sem resultados em {nome} avisa que a lista esta vazia e preserva a escolha.");
		await Buscar("");
		Conferir(!vazio.IsVisibleInTree() && Visiveis().SequenceEqual(todas) && escolhido.ButtonPressed,
			$"CR433.6. Limpar os filtros de {nome} devolve a grade completa na ordem original com a mesma escolha.");
		rolagem.ScrollVertical = posicaoAnterior;
		await Quadros(3);
	}

	// (2026-12-18, o pedido 432) A armadura 3 e a faixa saem da grade de roupa real. O cabelo vem da grade anterior.
	private async Tarefa ProvarBardock432(CreationScreen tela)
	{
		const string pasta = "res://Assets/Sprites/Clothes/Bardock432/";
		const string a3 = pasta + "Armadura Bardock 3.tres", faixa = pasta + "Bandana Bardock.tres";
		const string cabelo = "res://Assets/Sprites/Hair/Hair_Goku.tres";
		Button? Botao(string nome) => tela.FindChildren("*", nameof(Button), true, false).OfType<Button>()
			.FirstOrDefault(b => b.IsVisibleInTree() && !b.Disabled && (b.Text == nome || b.TooltipText == nome));
		async Tarefa Apertar(Button b)
		{
			if (b.GetParent()?.GetParent() is ScrollContainer rolagem) rolagem.EnsureControlVisible(b);
			b.EmitSignal(BaseButton.SignalName.Pressed);
			await Quadros(4);
		}
		async Tarefa Girar(string seta)
		{
			if (Botao(seta) is { } b) await Apertar(b);
		}

		await ReabrirNaAparencia(tela, "Human");
		if (Botao("Goku") is not { } penteado || Botao("Avançar") is not { } avancar || tela.FindChild("Previa", true, false) is not CharacterVisual vis)
		{
			Conferir(false, "CR432.0. Faltou o cabelo ou o palco da criacao.");
			return;
		}
		await Apertar(penteado);
		await ProvarGrade433(tela, penteado, true);
		await Apertar(avancar);
		if (Botao("Armadura Bardock 3") is not { Icon: not null } tres
			|| Botao("Bandana Bardock") is not { Icon: not null } bandana)
		{
			Conferir(false, "CR432.1. A grade precisa da armadura 3 e da bandana separadas, com miniaturas.");
			return;
		}
		// (2026-12-23, o pedido 481) A ficha continua dizendo `Hair_Goku.tres`, e a cabeca nova veste a folha do corte na idade da previa: a camada
		// do cabelo se acha pelo PNG dela. A folha nova da roupa conserva o caminho antigo.
		string Fio() => $"res://Assets/Sprites/Generations/Cabelos/{(vis.Jovem480 ? "Jovem" : "Adulto")}/Goku.png";
		int Posicao(string caminho) => vis.GetChildren().OfType<AnimatedSprite2D>()
			.FirstOrDefault(s => s.IsVisibleInTree() && !s.IsQueuedForDeletion()
				&& s.SpriteFrames?.ResourcePath == (caminho == cabelo ? Fio() : caminho))?.GetIndex() ?? -1;
		bool Vestiu(params string[] itens) => vis.CabeloDeTeste == cabelo && Posicao(cabelo) >= 0
			&& vis.RoupasNoCorpoDeTeste().SequenceEqual(itens) && itens.All(i => Posicao(i) >= 0);
		var grade = tres.GetParent().GetChildren().OfType<Button>().ToList();
		Conferir(tela.TituloDaEtapaDeTeste == "ROUPA" && tres.GetParent() == bandana.GetParent()
			&& grade.Count(b => b.TooltipText == "Armadura Bardock 3") == 1 && grade.Count(b => b.TooltipText == "Bandana Bardock") == 1
			&& !grade.Any(b => b.TooltipText == "Armadura Bardock 2"),
			"CR432.1. A grade tem uma armadura 3 e uma bandana, sem a armadura 2 duplicada.");
		await Apertar(bandana);
		Conferir(Vestiu(faixa) && Posicao(a3) < 0, "CR432.2. A bandana veste sozinha, sem a armadura.");
		await Apertar(bandana);
		await Apertar(tres);
		Conferir(Vestiu(a3) && Posicao(a3) < Posicao(cabelo) && Posicao(faixa) < 0, "CR432.3. A armadura 3 veste sozinha.");
		Fotografar("user://racas-432-armadura3.png");
		await ProvarGrade433(tela, tres, false);
		await Girar("▶");
		Fotografar("user://racas-432-armadura3-perfil.png");
		await Girar("▼");
		await Apertar(bandana);
		Conferir(Vestiu(a3, faixa) && Posicao(faixa) > Posicao(a3) && Posicao(faixa) < Posicao(cabelo),
			"CR432.4. A bandana fica acima da armadura 3 e abaixo do cabelo.");
		Fotografar("user://racas-432-bandana.png");
		await Girar("▶");
		Fotografar("user://racas-432-bandana-perfil.png");
		await Girar("▲");
		Fotografar("user://racas-432-bandana-costas.png");
		await Girar("▼");
		await Apertar(tres);
		await Apertar(tres);
		bool invertida = Vestiu(faixa, a3) && Posicao(faixa) < Posicao(cabelo) && Posicao(a3) < Posicao(faixa);
		await Apertar(bandana);
		Conferir(invertida && Vestiu(a3) && Posicao(a3) < Posicao(cabelo) && Posicao(faixa) < 0,
			"CR432.5. A ordem de vestir nao importa. Tirar a bandana preserva a armadura abaixo do cabelo.");

		// Completa a grade com tres pecas antigas e tenta uma quinta peca. O limite continua valendo para a bandana.
		foreach (var outra in grade.Where(b => b != tres && b != bandana).Take(3)) await Apertar(outra);
		var cheias = vis.RoupasNoCorpoDeTeste();
		await Apertar(bandana);
		Conferir(cheias.Count == 4 && vis.RoupasNoCorpoDeTeste().SequenceEqual(cheias) && !bandana.ButtonPressed && Posicao(faixa) < 0,
			"CR432.6. O limite continua em quatro pecas.");

		// (2026-12-18, o pedido 442) Na mesma grade da criacao, deixar a armadura vestida.
		// As pecas saem e voltam pelos botoes. A previa e a mesma durante o percurso.
		foreach (var extra in grade.Where(b => b != tres && b.ButtonPressed).ToArray()) await Apertar(extra);
		const string chapeu442 = "res://Assets/Sprites/Clothes/ClothesPimpHat.tres";
		const string capuz442 = "res://Assets/Sprites/Clothes/Clothes_Hood.tres";
		if (Botao("ClothesPimpHat") is not { Icon: not null } chapeu || Botao("Clothes Hood") is not { Icon: not null } capuz
			|| Botao("Voltar") is not { } voltar || vis.CamadasDeTeste().FirstOrDefault(c => c.Nome == "cabelo").Sprite is not { } fios)
		{
			Conferir(false, "CR442.0. Faltou o chapeu, o capuz, o botao Voltar ou o cabelo da previa.");
			return;
		}
		bool MesmoCabelo(bool aceso) => IsInstanceValid(fios) && fios.GetParent() == vis && !fios.IsQueuedForDeletion()
			&& fios.SpriteFrames?.ResourcePath == Fio() && vis.CabeloDeTeste == cabelo && vis.TemCabeloDeTeste
			&& vis.TemCabeloVisivelDeTeste == aceso && fios.IsVisibleInTree() == aceso;
		bool DeChapeu() => chapeu.ButtonPressed && Vestiu(a3, chapeu442) && MesmoCabelo(true)
			&& Posicao(a3) < Posicao(cabelo) && Posicao(cabelo) < Posicao(chapeu442);
		bool DeCapuz() => capuz.ButtonPressed && vis.RoupasNoCorpoDeTeste().SequenceEqual(new[] { a3, capuz442 })
			&& Posicao(a3) >= 0 && Posicao(capuz442) >= 0 && Posicao(chapeu442) < 0 && MesmoCabelo(false);

		await Apertar(chapeu);
		bool deFrente = DeChapeu() && vis.FacingDesenhadoDeTeste == Jandirus.Core.World.Facing.South;
		Fotografar("user://racas-442-chapeu.png");
		await Girar("▶");
		Conferir(deFrente && DeChapeu() && vis.FacingDesenhadoDeTeste == Jandirus.Core.World.Facing.East,
			"CR442.1. Na previa de frente e de lado o chapeu fica acima do cabelo visivel.");
		Fotografar("user://racas-442-chapeu-perfil.png");
		await Girar("▼");
		await Apertar(chapeu);
		bool semChapeu = Vestiu(a3) && !chapeu.ButtonPressed && MesmoCabelo(true);

		await Apertar(capuz);
		bool coberto = DeCapuz() && vis.FacingDesenhadoDeTeste == Jandirus.Core.World.Facing.South;
		Fotografar("user://racas-442-capuz.png");
		await Girar("▶");
		Conferir(semChapeu && coberto && DeCapuz() && vis.FacingDesenhadoDeTeste == Jandirus.Core.World.Facing.East,
			"CR442.2. Tirar o chapeu conserva o penteado. O capuz esconde o cabelo mesmo de perfil.");
		Fotografar("user://racas-442-capuz-perfil.png");
		await Girar("▼");

		await Apertar(voltar);
		bool guardou = tela.TituloDaEtapaDeTeste == "APARÊNCIA" && penteado.ButtonPressed && DeCapuz();
		await Apertar(avancar);
		Conferir(guardou && tela.TituloDaEtapaDeTeste == "ROUPA" && DeCapuz(),
			"CR442.3. Voltar e avancar conservam o cabelo Goku selecionado sob o capuz.");
		await Apertar(capuz);
		Conferir(!capuz.ButtonPressed && Posicao(capuz442) < 0 && Vestiu(a3) && MesmoCabelo(true),
			"CR442.4. Tirar o capuz mostra o mesmo cabelo, sem precisar selecionar de novo nem trocar a armadura.");
		Fotografar("user://racas-442-sem-capuz.png");

		// (2026-12-18, o pedido 444) A terceira linha da foto dos chapeus. Reutilizar a mesma vaga do capuz.
		if (Botao("Clothes Heros Hat") is not { Icon: not null } verde)
		{
			Conferir(false, "CR444.0. Faltou o chapeu verde na grade.");
			return;
		}
		await Apertar(verde);
		const string folhaVerde = "res://Assets/Sprites/Clothes/Clothes_Heros_Hat.tres";
		bool vestiuVerde = verde.ButtonPressed && Posicao(folhaVerde) > Posicao(a3) && Posicao(a3) >= 0 && MesmoCabelo(false);
		Fotografar("user://racas-444-verde.png");
		await Girar("▶");
		bool deLado = Posicao(folhaVerde) >= 0 && MesmoCabelo(false) && vis.FacingDesenhadoDeTeste == Jandirus.Core.World.Facing.East;
		Fotografar("user://racas-444-verde-perfil.png");
		await Girar("▼");
		await Apertar(verde);
		Conferir(vestiuVerde && deLado && Posicao(folhaVerde) < 0 && !verde.ButtonPressed && Vestiu(a3) && MesmoCabelo(true),
			"CR444.1. Chapeu verde esconde o cabelo de frente e de lado, retirar restaura o penteado.");
	}

	/// <summary>Reabre a criacao e avanca ate a etapa da aparencia (cinco "Avançar" no maximo).</summary>
	private async Tarefa ReabrirNaAparencia(CreationScreen tela, string raca = "Saibaman")
	{
		tela.Reabrir("", raca, "");
		await Quadros(2);
		for (int i = 0; i < 5 && tela.TituloDaEtapaDeTeste != "APARÊNCIA"; i++)
		{
			tela.FindChildren("*", nameof(Button), true, false).OfType<Button>()
				.FirstOrDefault(b => b.Text == "Avançar" && b.IsVisibleInTree() && !b.Disabled)?.EmitSignal(BaseButton.SignalName.Pressed);
			await Segundos(0.3);
		}
	}

	/// <summary>
	/// Apaga toda a interface do jogo (as `CanvasLayer` visiveis) menos <paramref name="fica"/>, e devolve a lista do que apagou -- o metodo do
	/// robo do vestido (`RoboDeVestido.EsconderAInterface`): o mundo nao e `CanvasLayer`, entao so a interface some. So os que estavam acesos
	/// entram na lista, pra a volta nao acender painel que o jogo tinha fechado.
	/// </summary>
	private List<CanvasLayer> ApagarAInterfaceMenos(CanvasLayer fica)
	{
		var apagadas = new List<CanvasLayer>();
		Varrer(GetTree().Root);
		return apagadas;

		void Varrer(Node no)
		{
			foreach (Node f in no.GetChildren())
			{
				if (f == fica) continue;
				if (f is CanvasLayer cl && cl.Visible) { cl.Visible = false; apagadas.Add(cl); }
				Varrer(f);
			}
		}
	}

	private static void DevolverAInterface(List<CanvasLayer> apagadas)
	{
		foreach (CanvasLayer cl in apagadas)
			if (IsInstanceValid(cl)) cl.Visible = true;
	}

	private void Fotografar(string destino)
	{
		Image? img = GetViewport()?.GetTexture()?.GetImage();
		if (img == null || img.IsEmpty()) { _linhas.Add("  --     sem foto (headless nao renderiza)"); return; }
		string caminho = ProjectSettings.GlobalizePath(destino);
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
		VisualCatalog.SemOsCorposDasRacasNovasDeTeste = false;
		VisualCatalog.SaibamanComOlhosDeGenteDeTeste = false;
		Jandirus.Server.GameServer.FrostNpcSemVariedadeDeTeste = false;
		Jandirus.Server.GameServer.AndroideComOCorpoDoPovoDeTeste = false;
		CreationScreen.NoneNaListaDeTeste = false;
		foreach (string l in _linhas) GD.Print("[dcorpos] " + l);
		GD.Print(_falhas.Count == 0 ? "[dcorpos] ===== TUDO OK =====" : $"[dcorpos] ===== {_falhas.Count} FALHA(S) =====");
		foreach (string f in _falhas) GD.Print("[dcorpos]   - " + f);
		GetTree().Quit(_falhas.Count == 0 ? 0 : 1);
	}
}
