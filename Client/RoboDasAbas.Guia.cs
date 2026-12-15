using Godot;
using System.Text.RegularExpressions;
using Jandirus.Core.Lingua;
using Jandirus.Net;
using Tarefa = System.Threading.Tasks.Task;

namespace Jandirus.Client;

// (2026-12-14, o pedido 376) A primeira visita ja e na volta das abas. A F18 volta depois pelos cartoes, teclas, busca e verb.
public partial class RoboDasAbas
{
	// A assinatura le o arquivo antes do cronometro do menu. O segundo ouvinte do clique mede os dois juntos, sem os quadros de espera.
	private static void MedirIndiceDoGuia(MenuJogo menu, Button aba)
	{
		double antes = menu.MsRemontandoDaAbaDeTeste(MenuJogo.AbaDoGuia);
		ulong inicio = 0;
		void Depois()
		{
			double total = (Time.GetTicksUsec() - inicio) / 1000.0;
			aba.Pressed -= Depois;
			double pagina = menu.MsRemontandoDaAbaDeTeste(MenuJogo.AbaDoGuia) - antes;
			Nota($"    guia, primeiro indice: clique {total:0.00} ms, montagem {pagina:0.00} ms");
		}
		aba.Pressed += Depois;
		inicio = Time.GetTicksUsec();
	}

	private static Control? PaginaDoGuia(MenuJogo menu, string id) =>
		NaTela(menu) && menu.AbaDeTeste == MenuJogo.AbaDoGuia && menu.SecaoDoGuiaDeTeste == id
		&& menu.BuscaDeTeste.Text.Length == 0 && menu.PaginaDeTeste(MenuJogo.AbaDoGuia) is { } pg && pg.IsVisibleInTree() ? pg : null;

	private static IEnumerable<PanelContainer> IndiceDoGuia(Control pagina) =>
		Todos(pagina).OfType<PanelContainer>().Where(c => c.IsVisibleInTree() && c.HasMeta("cartao") && c.GetMeta("cartao").AsString() == "guia");

	private static string IdDoCartaoDoGuia(PanelContainer c) => c.HasMeta("guia") ? c.GetMeta("guia").AsString() : "";

	private static Label[] ParagrafosDoGuia(Control pagina) =>
		Rotulos(pagina).Where(l => l.HasMeta("guia_texto")).ToArray();

	private static bool ChavesNoGuia(Control pg) => Rotulos(pg).Any(l => l.Text.Contains('{') || l.Text.Contains('}'));

	private static double FolgaDoGuia(ScrollContainer rolagem)
	{
		var barra = rolagem.GetVScrollBar();
		return barra.Visible ? barra.MaxValue - barra.Page : 0;
	}

	// IsVisibleInTree tambem vale para o botao que ainda esta fora do recorte da rolagem.
	private static bool NoRecorteDoGuia(Control c, ScrollContainer rol)
	{
		if (!IsInstanceValid(c) || c.IsQueuedForDeletion() || !c.IsVisibleInTree()) return false;
		var r = c.GetGlobalRect();
		return r.HasArea() && c.GetViewport().GetVisibleRect().Grow(1).Encloses(r) && rol.GetGlobalRect().Grow(1).Encloses(r)
			&& !(rol.GetVScrollBar() is { Visible: true } v && v.GetGlobalRect().HasPoint(r.GetCenter()))
			&& !(rol.GetHScrollBar() is { Visible: true } h && h.GetGlobalRect().HasPoint(r.GetCenter()));
	}

	private async Tarefa F18_Guia(MenuJogo menu, GameClient cli)
	{
		Nota("--- F18: o guia do jogo ---");
		GuiaDoJogo guia = MenuJogo.LerOGuia();
		if (!menu.Visible) menu.Abrir();
		menu.IrPara("Stats");
		await Quadros(2);
		Button? aba = BotaoDeTextoExato(menu, MenuJogo.AbaDoGuia);
		var barra = aba == null ? null : Ancestral<ScrollContainer>(aba);
		if (barra != null && aba != null) barra.EnsureControlVisible(aba);
		await Quadros(2);
		bool clicavel = aba != null && barra != null && NoRecorteDoGuia(aba, barra) && aba is { Disabled: false, ToggleMode: true };
		if (clicavel) await Clicar(aba!);
		ScrollContainer rolagem = menu.RolagemDeTeste;
		await Quadros(2);
		Control? indice = PaginaDoGuia(menu, "");
		string[] ids = indice == null ? [] : IndiceDoGuia(indice).Select(IdDoCartaoDoGuia).ToArray();
		bool enquadrada = aba != null && barra != null && NoRecorteDoGuia(aba, barra) && aba.ButtonPressed;
		Checa("R1. Guia no fim da barra e um cartao por secao, na ordem do livro",
			clicavel && enquadrada && menu.AbasDeTeste.LastOrDefault() == MenuJogo.AbaDoGuia
			&& ids.Length > 0 && ids.SequenceEqual(guia.Secoes.Select(s => s.Id)), $"aba no recorte {enquadrada}, {string.Join(",", ids)}");
		if (indice == null || guia.Secoes.Length == 0)
		{
			ProvaNaoMedida("demais gestos do guia", "sem indice ou sem secoes");
			return;
		}

		menu.IrPara("Stats");
		LineEdit procura = menu.BuscaDeTeste;
		procura.Text = "ki";
		procura.EmitSignal(LineEdit.SignalName.TextChanged, "ki");
		await Quadros(3);
		bool consultou = procura.Text == "ki" && menu.AbaDeTeste == "Stats";
		var guiaNaBarra = BotaoDeTextoExato(menu, MenuJogo.AbaDoGuia);
		if (guiaNaBarra != null) await Clicar(guiaNaBarra);
		await Quadros(2);
		Checa("R1b. o clique na aba Guia deixa a busca anterior e abre o livro",
			consultou && procura.Text == "" && PaginaDoGuia(menu, "") != null, $"busca {procura.Text}, aba {menu.AbaDeTeste}");
		menu.AbrirNoGuia();
		await Quadros(3);
		indice = PaginaDoGuia(menu, "");
		if (indice == null) { ProvaNaoMedida("indice depois da consulta", "sem indice"); return; }

		var paginasRuins = new List<string>();
		var teclasRuins = new List<string>();
		var altas = new HashSet<string>();
		if (Todos(indice).Any(n => n.HasMeta("guia_texto"))) paginasRuins.Add("paragrafo no indice");
		if (ChavesNoGuia(indice)) teclasRuins.Add("indice");
		int comTecla = 0;
		await Guardar("guia-indice", await Foto());
		for (int i = 0; i < guia.Secoes.Length; i++)
		{
			SecaoDoGuia secao = guia.Secoes[i];
			// A visita anterior destruiu os botoes. Buscar de novo, inclusive depois de uma falha.
			indice = PaginaDoGuia(menu, "");
			var cartao = indice == null ? null : IndiceDoGuia(indice).FirstOrDefault(c => IdDoCartaoDoGuia(c) == secao.Id);
			if (cartao == null || cartao.GetChildCount() == 0 || cartao.GetChild(0) is not Button { Disabled: false } entrar || !entrar.IsVisibleInTree())
			{
				paginasRuins.Add(secao.Id + " sem botao");
				continue;
			}

			rolagem.EnsureControlVisible(cartao);
			await Quadros(2);
			if (i == guia.Secoes.Length - 1 && FolgaDoGuia(rolagem) > 1)
				await Guardar("guia-indice-fim", await Foto());
			if (!NoRecorteDoGuia(entrar, rolagem))
			{
				paginasRuins.Add(secao.Id + " fora do recorte");
				continue;
			}
			double antes = menu.MsRemontandoDaAbaDeTeste(MenuJogo.AbaDoGuia);
			ulong inicio = Time.GetTicksUsec();
			entrar.EmitSignal(BaseButton.SignalName.Pressed);
			double total = (Time.GetTicksUsec() - inicio) / 1000.0;
			if (i == 0)
			{
				double pagina = menu.MsRemontandoDaAbaDeTeste(MenuJogo.AbaDoGuia) - antes;
				Nota($"    guia, primeira secao: clique {total:0.00} ms, montagem {pagina:0.00} ms");
			}
			await Quadros(3);
			if (PaginaDoGuia(menu, secao.Id) is { } pg)
			{
				var textos = secao.Partes.SelectMany(p => p.Textos).ToArray();
				var vistos = ParagrafosDoGuia(pg);
				if (textos.Length == 0 || !vistos.Select(l => l.GetMeta("guia_texto").AsString()).SequenceEqual(textos.Select(t => t.Molde))
					|| Todos(pg).Count(n => n.HasMeta("guia_texto")) != textos.Length)
					paginasRuins.Add($"{secao.Id} ({vistos.Length}/{textos.Length} paragrafos)");
				if (BotaoDeTextoExato(pg, MenuJogo.AnteriorDoGuia)?.Disabled != (i == 0)
					|| BotaoDeTextoExato(pg, MenuJogo.ProximaDoGuia)?.Disabled != (i == guia.Secoes.Length - 1))
					paginasRuins.Add(secao.Id + " rodape");
				if (ChavesNoGuia(pg)) teclasRuins.Add(secao.Id + " com chaves");
				foreach (var t in textos.Where(t => t.Teclas.Length > 0))
				{
					comTecla++;
					string esperado = GuiaDoJogo.Montado(t, Teclas.NomeDaAcao);
					if (!vistos.Any(l => l.GetMeta("guia_texto").AsString() == t.Molde && l.Text == esperado)
						|| t.Teclas.Any(a => !esperado.Contains(Teclas.NomeDaAcao(a), StringComparison.Ordinal)))
						teclasRuins.Add($"{secao.Id} ({string.Join(",", t.Teclas)})");
				}

				string foto = $"guia-{i + 1:00}-{secao.Id}";
				rolagem.ScrollVertical = 0;
				await Guardar(foto, await Foto());
				if (FolgaDoGuia(rolagem) > 1)
				{
					altas.Add(secao.Id);
					rolagem.ScrollVertical = (int)rolagem.GetVScrollBar().MaxValue;
					await Guardar(foto + "-fim", await Foto());
				}
			}
			else paginasRuins.Add($"{secao.Id} abriu '{menu.SecaoDoGuiaDeTeste}'");

			if (menu.SecaoDoGuiaDeTeste.Length > 0)
			{
				if (PaginaDoGuia(menu, menu.SecaoDoGuiaDeTeste) is { } atual && BotaoDeTextoExato(atual, MenuJogo.VoltarDoGuia) is { Disabled: false } voltar)
				{
					rolagem.EnsureControlVisible(voltar);
					await Quadros(2);
					if (NoRecorteDoGuia(voltar, rolagem)) await Clicar(voltar);
					else paginasRuins.Add(secao.Id + " volta fora do recorte");
				}
				if (PaginaDoGuia(menu, "") == null)
				{
					paginasRuins.Add(secao.Id + " sem volta");
					if (menu.Visible && menu.AbaDeTeste == MenuJogo.AbaDoGuia) await TeclaNoGuia(Key.Escape);
				}
			}
		}
		Checa("R2. indice sem paragrafos e cada cartao abre so os seus, na ordem, com navegacao nas pontas",
			paginasRuins.Count == 0, $"{guia.Secoes.Length} secoes, {altas.Count} altas. " + string.Join(", ", paginasRuins));
		await AtalhosDoGuia(menu);
		await RolagemDoGuia(menu, altas);
		Checa("R7. rotulos sem chaves e cada paragrafo com as teclas de agora", comTecla > 0 && teclasRuins.Count == 0,
			$"{comTecla} paragrafos com tecla. " + string.Join(", ", teclasRuins.Take(5)));
		await ReligarNoGuia(menu, cli, guia);
		await BuscarNoGuia(menu, guia);
		await AcaoNovaNoGuia(menu);
		await AtualizarBuscasDoGuia(menu, guia);
		await VerboNoGuia(menu);
		await AjudaDoGuia(menu);
	}

	private async Tarefa TeclaNoGuia(Key tecla)
	{
		GetViewport().PushInput(new InputEventKey { Keycode = tecla, PhysicalKeycode = tecla, Pressed = true });
		GetViewport().PushInput(new InputEventKey { Keycode = tecla, PhysicalKeycode = tecla, Pressed = false });
		await Quadros(2);
	}

	private async Tarefa AtalhosDoGuia(MenuJogo menu)
	{
		menu.Fechar();
		await Quadros(2);
		bool naPausa = false;
		if (PauseMenu.Instancia is { Aberto: false } pausa)
		{
			pausa.Abrir();
			try
			{
				await TeclaNoGuia(Key.F1);
				naPausa = pausa.Aberto && !menu.Visible
					&& Verbos.Todos.Any(v => v.Nome == MenuJogo.VerboDoGuia && !v.PodeAgora);
			}
			finally { pausa.Fechar(); }
		}
		Checa("R4c. o F1 nao abre o livro atras da pausa", naPausa, $"menu aberto {menu.Visible}");
		// Partir de outra aba, com o livro marcado. Assim reabrir apenas a aba anterior nao passa.
		menu.AbrirNoGuia("comecar");
		menu.IrPara("Stats");
		menu.Fechar();
		await Quadros(2);
		await TeclaNoGuia(Key.F1);
		bool abriu = PaginaDoGuia(menu, "comecar") != null;
		await TeclaNoGuia(Key.F1);
		bool fechou = !menu.Visible && !MenuJogo.Aberto;
		menu.Abrir();
		menu.IrPara("Stats");
		await Quadros(2);
		bool stats = NaTela(menu) && menu.AbaDeTeste == "Stats";
		await TeclaNoGuia(Key.F1);
		bool trocou = stats && PaginaDoGuia(menu, "comecar") != null;
		Checa("R3. F1 abre o guia, fecha e vem da Stats com a pagina marcada", abriu && fechou && trocou,
			$"abriu {abriu}, fechou {fechou}, trocou {trocou}");

		menu.Fechar();
		await Quadros(2);
		await TeclaNoGuia(Key.Enter);
		bool digitando = Chat.Digitando;
		await TeclaNoGuia(Key.F1);
		bool calado = !menu.Visible && !MenuJogo.Aberto && Chat.Digitando;
		// Se o atalho vazou, tirar o menu do caminho do Esc do chat.
		if (menu.Visible) menu.Fechar();
		if (Chat.Digitando) await TeclaNoGuia(Key.Escape);
		Checa("R4. o F1 nao abre o menu enquanto se escreve no chat", digitando && calado && !Chat.Digitando,
			$"digitando {digitando}, calado {calado}, chat fechado {!Chat.Digitando}");

		menu.AbrirNoGuia("comecar");
		await Quadros(3);
		var busca = menu.BuscaDeTeste;
		busca.GrabFocus();
		busca.Text = "ki";
		busca.EmitSignal(LineEdit.SignalName.TextChanged, busca.Text);
		await Quadros(2);
		bool foco = busca.HasFocus() && MenuJogo.Digitando;
		await TeclaNoGuia(Key.F1);
		bool manteve = NaTela(menu) && menu.AbaDeTeste == MenuJogo.AbaDoGuia && busca.HasFocus() && busca.Text == "ki";
		busca.ReleaseFocus();   // Perder o teclado da janela do menu tambem solta o campo.
		if (manteve) await TeclaNoGuia(Key.Escape);
		bool limpou = PaginaDoGuia(menu, "comecar") != null && !MenuJogo.Digitando;
		Checa("R4b. F1 se cala na busca e Esc limpa a consulta mesmo sem foco, mantendo a secao", foco && manteve && limpou,
			$"foco {foco}, manteve a busca {manteve}, voltou ao texto {limpou}");
		if (!limpou) { menu.AbrirNoGuia("comecar"); await Quadros(3); }
		bool secao = PaginaDoGuia(menu, "comecar") is { } pg && ParagrafosDoGuia(pg).Length > 0;
		await TeclaNoGuia(Key.Escape);
		bool voltou = PaginaDoGuia(menu, "") is { } indice && IndiceDoGuia(indice).Any();
		if (voltou) await TeclaNoGuia(Key.Escape);
		Checa("R5. Esc volta ao indice e so o segundo fecha", secao && voltou && !menu.Visible && !MenuJogo.Aberto,
			$"secao {secao}, indice {voltou}, fechado {!menu.Visible}");
	}

	private async Tarefa RolagemDoGuia(MenuJogo menu, HashSet<string> altas)
	{
		// A barra encolhe sozinha se o proximo texto couber. A prova exige folga nas duas paginas, na visita e aqui.
		menu.AbrirNoGuia("racas");
		await Quadros(4);
		var rolagem = menu.RolagemDeTeste;
		rolagem.ScrollVertical = (int)rolagem.GetVScrollBar().MaxValue;
		await Quadros(2);
		double primeira = FolgaDoGuia(rolagem);
		int fim = rolagem.ScrollVertical;
		bool clicou = false;
		if (PaginaDoGuia(menu, "racas") is { } pg && BotaoDeTextoExato(pg, MenuJogo.ProximaDoGuia) is { Disabled: false } proxima
			&& NoRecorteDoGuia(proxima, rolagem))
		{
			proxima.EmitSignal(BaseButton.SignalName.Pressed);
			clicou = true;
		}
		await Quadros(2);
		int topo = rolagem.ScrollVertical;
		double segunda = FolgaDoGuia(rolagem);
		Checa("R6. do fim de racas ao topo de morte em dois quadros, ambas mais altas que a janela",
			altas.Contains("racas") && altas.Contains("morte") && primeira > 1 && fim > 0 && Math.Abs(fim - primeira) <= 1
			&& clicou && PaginaDoGuia(menu, "morte") != null && segunda > 1 && topo == 0,
			$"racas {fim}/{primeira:0}, {menu.SecaoDoGuiaDeTeste} {topo}/{segunda:0}, tela {DisplayServer.WindowGetSize()}");
	}

	private async Tarefa ReligarNoGuia(MenuJogo menu, GameClient cli, GuiaDoJogo guia)
	{
		menu.AbrirNoGuia("comecar");
		await Quadros(3);
		var texto = guia.Secoes.FirstOrDefault(s => s.Id == "comecar")?.Partes.SelectMany(p => p.Textos).FirstOrDefault(t => t.Teclas.Contains("ui_menu"));
		string? Lido() => PaginaDoGuia(menu, "comecar") is { } pg
			? ParagrafosDoGuia(pg).FirstOrDefault(l => l.GetMeta("guia_texto").AsString() == texto?.Molde)?.Text : null;
		string? antes = Lido();
		Key[] iniciais = Teclas.Teclado("ui_menu");
		Key livre = new[] { Key.F8, Key.F9, Key.F10, Key.F11, Key.F12 }.FirstOrDefault(k => Teclas.DonoDe(k) == null);
		bool mudou = false, ficha = false, andou = false;
		void Chegou(SheetState _) => ficha = true;
		if (texto != null && iniciais.Length == 1 && livre != Key.None)
		{
			bool padrao = Teclas.Acao("ui_menu") is { } acao && iniciais.SequenceEqual(acao.Padrao);
			cli.SheetUpdated += Chegou;
			try
			{
				if (Teclas.Religar("ui_menu", livre))
				{
					// O servidor omite fichas identicas. Se estiver tudo parado, virar o corpo chama uma ficha sem tocar no menu.
					if (!await Ate(() => ficha, 0.6))
					{
						andou = true;
						World.Instancia?.AndarDeTeste(Vector2.Right);
						if (!await Ate(() => ficha, 0.5)) World.Instancia?.AndarDeTeste(Vector2.Left);
						await Ate(() => ficha, 2);
					}
					string? depois = Lido();
					string nome = Teclas.NomeDaAcao("ui_menu");
					mudou = ficha && antes != null && depois != antes && nome == Teclas.Nome(livre)
						&& depois == GuiaDoJogo.Montado(texto, Teclas.NomeDaAcao) && depois.Contains(nome, StringComparison.Ordinal);
				}
			}
			finally
			{
				cli.SheetUpdated -= Chegou;
				if (andou) World.Instancia?.PararDeTeste();
				if (padrao) Teclas.Restaurar("ui_menu");
				else Teclas.Religar("ui_menu", iniciais[0]);
			}
		}
		bool restaurou = Teclas.Teclado("ui_menu").SequenceEqual(iniciais) && livre != Key.None && Teclas.DonoDe(livre) == null;
		Checa("R7b. a proxima ficha troca a tecla do menu no paragrafo ja aberto", mudou && restaurou,
			$"tecla livre {livre}, ficha {ficha}, texto mudou {mudou}, restaurou {restaurou}");
	}

	// Uma palavra de um unico paragrafo, sem ocorrencia nem por pedaco nos titulos e resumos. A consulta perde o acento e muda de caixa.
	private static (string, string, string) PalavraDoGuia(GuiaDoJogo guia, string marcada)
	{
		var linhas = guia.Textos().Select(RastroDoSense.Normalizar).ToArray();
		foreach (var secao in guia.Secoes.Where(s => s.Id != marcada))
		foreach (var t in secao.Partes.SelectMany(p => p.Textos))
		foreach (Match m in Regex.Matches(t.Molde, @"\p{L}{7,}"))
		{
			string palavra = RastroDoSense.Normalizar(m.Value);
			if (palavra != m.Value.ToLowerInvariant() && linhas.Count(l => l.Contains(palavra, StringComparison.Ordinal)) == 1)
				return (palavra.ToUpperInvariant(), secao.Id, secao.Titulo);
		}
		return ("", "", "");
	}

	private async Tarefa BuscarNoGuia(MenuJogo menu, GuiaDoJogo guia)
	{
		menu.IrPara("Stats");
		(string termo, string id, string titulo) = PalavraDoGuia(guia, menu.SecaoDoGuiaDeTeste);
		LineEdit campo = menu.BuscaDeTeste;
		campo.GrabFocus();
		campo.Text = termo;
		campo.EmitSignal(LineEdit.SignalName.TextChanged, termo);
		await Quadros(3);
		bool abriu = false;
		if (termo.Length > 0 && menu.AbaDeTeste == "Stats" && menu.PaginaDeTeste("Stats") is { } pg && Rotulo(pg, "GUIA") is { } cabecalho)
		{
			var resultados = pg.GetChildren().SkipWhile(n => n != cabecalho).OfType<Button>().Where(b => b.IsVisibleInTree()).ToArray();
			if (resultados.Length == 1 && resultados[0].Text == titulo && !resultados[0].Disabled)
			{
				await Clicar(resultados[0]);
				abriu = campo.Text.Length == 0 && !campo.HasFocus() && PaginaDoGuia(menu, id) is { } pagina && ParagrafosDoGuia(pagina).Length > 0;
			}
		}
		Checa("R8. buscar uma palavra de um paragrafo acha sua secao, abre e limpa o campo", abriu, $"{termo} -> {id}, aba {menu.AbaDeTeste}");
		campo.ReleaseFocus();
		if (campo.Text.Length > 0)
		{
			campo.Text = "";
			campo.EmitSignal(LineEdit.SignalName.TextChanged, "");
			await Quadros(2);
		}
	}

	// Verbo local e temporario, como as acoes que entram ou saem ao ganhar um cargo.
	private async Tarefa AcaoNovaNoGuia(MenuJogo menu)
	{
		const string nome = "AcaoUnicaDaBancada376";
		menu.AbrirNoGuia();
		LineEdit campo = menu.BuscaDeTeste;
		bool Tem() => menu.PaginaDeTeste(MenuJogo.AbaDoGuia) is { } pg &&
			Todos(pg).OfType<Button>().Any(b => b.IsVisibleInTree() && b.Text.Contains(nome, StringComparison.Ordinal));
		campo.Text = nome;
		campo.EmitSignal(LineEdit.SignalName.TextChanged, nome);
		await Quadros(3);
		bool antes = Tem(), entrou;
		try
		{
			Verbos.Registrar(new Verbo(nome, Verbos.Outros, nome, () => { }));
			await Quadros(3);
			entrou = Tem();
		}
		finally { Verbos.Esquecer(nome); }
		await Quadros(3);
		Checa("R8c. a busca no guia acompanha uma acao que entra e sai", !antes && entrou && !Tem(), $"{antes}, {entrou}, {Tem()}");
		menu.AbrirNoGuia();
		await Quadros(3);
	}

	// A mesma busca sem resultado fica guardada em duas abas. Atualizar uma nao pode dar por atualizada a outra.
	private async Tarefa AtualizarBuscasDoGuia(MenuJogo menu, GuiaDoJogo guia)
	{
		LineEdit campo = menu.BuscaDeTeste;
		string tecla = Teclas.Nome(Key.F8);
		string titulo = guia.Secoes.FirstOrDefault(s => s.Id == "comecar")?.Titulo ?? "";
		bool Confere(string aba, bool achar)
		{
			menu.IrPara(aba);
			if (menu.AbaDeTeste != aba || campo.Text != tecla || menu.PaginaDeTeste(aba) is not { } pg || !pg.IsVisibleInTree()) return false;
			bool cabecalho = Rotulo(pg, "GUIA") != null;
			return achar ? cabecalho && titulo.Length > 0 && BotaoDeTextoExato(pg, titulo) != null : !cabecalho;
		}

		bool antes = false, depois = false, voltou = false;
		menu.IrPara("Equip");
		campo.Text = tecla;
		campo.EmitSignal(LineEdit.SignalName.TextChanged, tecla);
		await Quadros(2);
		try
		{
			antes = Confere("Equip", false) && Confere(Verbos.Outros, false);
			if (Teclas.DonoDe(Key.F8) == null && Teclas.Religar("ui_menu", Key.F8))
			{
				depois = Confere("Equip", true) && Confere(Verbos.Outros, true);
				Teclas.Restaurar("ui_menu");
				voltou = Confere("Equip", false) && Confere(Verbos.Outros, false);
			}
		}
		finally
		{
			if (Teclas.Teclado("ui_menu").Contains(Key.F8)) Teclas.Restaurar("ui_menu");
			campo.Text = "";
			campo.EmitSignal(LineEdit.SignalName.TextChanged, "");
		}
		Checa("R8b. a mesma busca nas abas Equip e Other acompanha a tecla de agora, inclusive ao restaurar",
			antes && depois && voltou, $"{tecla}, vazias {antes}, acharam {depois}, vazias de novo {voltou}");
	}

	private async Tarefa VerboNoGuia(MenuJogo menu)
	{
		menu.AbrirNoGuia("comecar");
		menu.IrPara(Verbos.Outros);
		await Quadros(3);
		bool abriu = false;
		if (menu.AbaDeTeste == Verbos.Outros && menu.PaginaDeTeste(Verbos.Outros) is { } pg
			&& BotaoDeTextoExato(pg, MenuJogo.VerboDoGuia) is { Disabled: false } b && CartaoDoTema(b) is { } cartao
			&& cartao.GetMeta("grupo").AsString() == "Treino e estudo")
		{
			await Clicar(b);
			abriu = PaginaDoGuia(menu, "comecar") != null;
		}
		Checa("R9. Guia do Jogo em Other, Treino e estudo, retoma a leitura", abriu, $"aba {menu.AbaDeTeste}, secao {menu.SecaoDoGuiaDeTeste}");
	}

	private async Tarefa AjudaDoGuia(MenuJogo menu)
	{
		menu.Fechar();
		await Quadros(2);
		if (Hud.Instancia is not { } hud) { Checa("R10. a ajuda do TAB mostra a tecla do guia", false, "sem HUD"); return; }
		bool Aberta() => Rotulo(hud, "esconder esta lista") != null;
		bool estava = Aberta();
		try
		{
			if (estava) await TeclaNoGuia(Key.Tab);
			await TeclaNoGuia(Key.Tab);
			Image? foto = await Foto();
			await Guardar("guia-tab", foto);
			Label? texto = Rotulo(hud, "menu do jogo / guia do jogo");
			Label? tecla = texto?.GetParent() is GridContainer grade && texto.GetIndex() > 0 ? grade.GetChild(texto.GetIndex() - 1) as Label : null;
			Label? dica = Rotulos(hud).FirstOrDefault(l => l.Text.EndsWith("  teclas", StringComparison.Ordinal));
			string esperado = $"{Teclas.NomeDaAcao("ui_menu")} / {Teclas.NomeDaAcao("ui_guia")}";
			bool juntas = Aberta() && texto != null && tecla != null && tecla.IsVisibleInTree() && tecla.Text == esperado
				&& Teclas.Bate("ui_guia", new InputEventKey { PhysicalKeycode = Key.F1 });
			Rect2 t = tecla?.GetGlobalRect() ?? default, d = texto?.GetGlobalRect() ?? default, aviso = dica?.GetGlobalRect() ?? default;
			Checa("R10. o TAB abre a lista com F1 na linha do menu e do guia", juntas && foto != null && t.HasArea() && d.HasArea()
				&& aviso.HasArea() && Math.Abs(t.GetCenter().Y - d.GetCenter().Y) <= 1, $"tecla '{tecla?.Text}', esperada '{esperado}', dica {aviso}");
			// (2026-12-14, o pedido 376) Os retangulos sao os dos rotulos inteiros, nao apenas os pixels das letras.
			Rect2 tela = GetViewport().GetVisibleRect(), chat = Chat.RetanguloNaTela ?? default;
			// A ultima linha existe mesmo quando o mutante da R10 tira o F1. Medir o painel inteiro, inclusive essa linha.
			Control? painel = Rotulo(hud, "pausa (e a tela de teclas)")?.GetParent()?.GetParent() as Control;
			Rect2 caixa = painel?.GetGlobalRect() ?? default;
			bool cabe = caixa.HasArea() && tela.Encloses(caixa) && caixa.End.Y < aviso.Position.Y && Math.Abs(aviso.End.Y - tela.End.Y + 14) <= 1;
			Checa("R11. a lista inteira do TAB cabe acima do rodape", cabe, $"lista {caixa}, rodape {aviso}, tela {tela}");
			// (2026-12-14, o pedido 376) A R11 prova que a caixa cabe. Agora medir as teclas justamente onde o chat passava na frente.
			int camada = painel == null ? -1 : Ancestral<CanvasLayer>(painel)?.Layer ?? -1;
			int camadaChat = Chat.Instancia?.Layer ?? -1, laranjas = 0;
			if (painel?.GetChild(0) is GridContainer colunas && foto != null)
			{
				for (int i = 0; i < colunas.GetChildCount(); i += 2)
				{
					Rect2 parte = colunas.GetChild<Control>(i).GetGlobalRect().Intersection(chat).Intersection(tela);
					for (int y = (int)parte.Position.Y; y < (int)parte.End.Y; y++)
						for (int x = (int)parte.Position.X; x < (int)parte.End.X; x++)
							if (Perto(foto.GetPixel(x, y), Tema.Destaque)) laranjas++;
				}
			}
			bool naFrente = camadaChat == 2 && camada > camadaChat && chat.Intersects(caixa) && laranjas >= 10;
			Checa("R12. as teclas da ajuda aparecem na frente do chat", naFrente, $"ajuda {camada}, chat {camadaChat}, pixels acesos {laranjas}");
			Nota($"    guia, TAB: tela {tela}, tecla {t}, descricao {d}, dica {aviso}, chat {chat}");
			Nota($"    guia, TAB: linha inteira na tela {tela.Encloses(t) && tela.Encloses(d)}, sobreposicao com a dica "
				+ $"{t.Intersection(aviso).Size} e {d.Intersection(aviso).Size}, com o chat {t.Intersection(chat).Size} e {d.Intersection(chat).Size}");
		}
		finally
		{
			if (Aberta() != estava) await TeclaNoGuia(Key.Tab);
		}
	}
}
