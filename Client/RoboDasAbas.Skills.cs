using Godot;
using Jandirus.Core.Skills;

namespace Jandirus.Client;

/// <summary>
/// A familia de provas da aba Skills da `--diagabas` (F15). Ver o cabecalho de `RoboDasAbas.cs`.
///
/// (2026-10-24) AS DUAS ABAS: o dono, com o print de um jogador -- *"separar skills ativas de passivas nas abas"*. A Skills ficou so
/// com as ACOES (o cartao "Ações"), e o que se sabe por arvore foi pra aba Passivas -- e os contratos da F8 de baixo moram nela.
/// Contra-exemplo: com `MenuJogo.PassivasNaAbaDeSkillsDeTeste` (o jogo de antes) as arvores voltam pra Skills e a regua da separacao
/// REPROVA.
///
/// ELA REPETE OS CONTRATOS DA `--diagskills` F8 -- o rotulo que COMECA com "STRENGTH OF BODY" e traz
/// a contagem, o `ValorDesenhado("Skills", "Basic Training") == "tier 1  ·  buff"`, o rotulo com
/// "ataque físico +0,1" -- porque a aba virou cartoes e e exatamente isso que um redesenho quebra
/// sem querer. Como este personagem nasce sem skill, ela aprende Basic Training pelo MESMO pacote
/// que o botao "Comprar" da ficha manda (`C2S.Aprender`) e so entao le a aba.
/// </summary>
public partial class RoboDasAbas
{
	private async System.Threading.Tasks.Task F15_Skills(MenuJogo menu, GameClient cli)
	{
		Nota("--- F15: Skills: o que ja sei, em cartoes por arvore (os contratos da --diagskills F8) ---");
		SkillCatalog? cat = MenuJogo.CatalogoPublico();
		Checa("o catalogo de skills existe no cliente", cat != null);
		if (cat == null) return;
		Skill? bt = cat.Todas.FirstOrDefault(s => s.Nome == "Basic Training");
		Checa("'Basic Training' existe no catalogo", bt != null);
		if (bt == null) return;

		Button? aba = Botao(menu, "Skills");
		if (aba == null) { Checa("achei a aba Skills na barra", false); return; }
		await Clicar(aba);
		await Quadros(2);
		Control? pg = menu.PaginaDeTeste("Skills");
		Checa("a aba Skills esta na tela", pg is { Visible: true } && menu.AbaDeTeste == "Skills", menu.AbaDeTeste);
		if (pg == null) return;

		// ---- antes de aprender: o cartao das acoes (a aba Skills) e o cartao vazio (a aba Passivas)
		bool nadaAinda = !cli.SkillsAprendidas.Contains(bt.Path);
		List<Verbo> acoes = Verbos.Da(Verbos.Skills).ToList();
		if (acoes.Count > 0)
		{
			Checa($"o cartao 'Técnicas ({acoes.Count})' lista cada verb de Skills como Button com o texto exato",
				  acoes.All(v => BotaoDeTextoExato(pg, v.Nome) != null) && Rotulos(pg).Any(l => l.Text.StartsWith("Técnicas  (") && l.Text.Contains($"({acoes.Count})")),
				  string.Join(", ", acoes.Select(v => v.Nome)));
			// A descricao integral fica na ficha de cada tecnica selecionada.
			foreach (var v in acoes)
			{
				var escolha = BotaoDeTextoExato(pg, v.Nome);
				if (escolha != null) await Clicar(escolha);
				Checa($"...{v.Nome} com a frase do que faz visivel na ficha",
					escolha != null && (v.Descricao.Length == 0 || Rotulo(pg, v.Descricao)?.IsVisibleInTree() == true));
			}
		}
		// (2026-12-19, o pedido 453) As teclas da bancada sao temporarias, sem escrita nas preferencias.
		await Teclas.ComTeclasDeTesteDoGuia(() => Selecao453(menu, pg, acoes));
		Control? pgP = await AbaPassivas(menu);
		if (pgP == null) return;
		if (nadaAinda && cli.SkillsAprendidas.Count == 0)
			Checa("sem nada aprendido, a aba Passivas diz isso num cartao ('APRENDIDAS (0)')", Rotulos(pgP).Any(l => l.Text.StartsWith("APRENDIDAS") && l.Text.Contains("(0)")));

		// ---- aprende Basic Training pelo MESMO pacote que o botao 'Comprar' da ficha manda
		if (nadaAinda)
		{
			int marcos = cli.MarcosLivres;
			cli.SendAprender(bt.Path);
			bool chegou = await Ate(() => cli.SkillsAprendidas.Contains(bt.Path), 6);
			Checa("Basic Training foi aprendida (C2S.Aprender, o pacote do botao 'Comprar' da ficha)", chegou, $"marcos {marcos} -> {cli.MarcosLivres}");
			if (!chegou) return;
			await Quadros(4);
		}
		pg = menu.PaginaDeTeste("Passivas")!;
		Checa("a aba Passivas continua a da vez depois de aprender", pg.Visible && menu.AbaDeTeste == "Passivas");

		// ---- os contratos da F8, agora na aba Passivas
		Checa("CONTRATO F8: um rotulo COMECA com 'STRENGTH OF BODY' e traz a contagem entre parenteses",
			  Rotulos(pg).Any(l => l.Text.StartsWith("STRENGTH OF BODY") && l.Text.Contains("(")));
		PanelContainer? cartao = Todos(pg).OfType<PanelContainer>()
			.FirstOrDefault(c => c.HasMeta("titulo") && c.GetMeta("titulo").AsString().StartsWith("Strength of Body"));
		Checa("...e ele e o TITULO de um cartao (a arvore virou cartao)", cartao != null);
		string? valor = menu.ValorDesenhado("Passivas", "Basic Training");
		Checa("CONTRATO F8: ValorDesenhado('Passivas','Basic Training') == 'tier 1  ·  buff'", valor == "tier 1  ·  buff", valor ?? "(nao achei a linha)");
		HBoxContainer? linha = Todos(pg).OfType<HBoxContainer>().FirstOrDefault(h => h.HasMeta("linha") && h.GetMeta("linha").AsString() == "Basic Training");
		Checa("a linha de Basic Training mora DENTRO do cartao da arvore dela", linha != null && cartao != null && cartao.IsAncestorOf(linha));
		Checa("CONTRATO F8: um rotulo diz o efeito ('ataque físico +0,1')",
			  Rotulos(pg).Any(l => l.Text.Contains("ataque físico +0,1") || l.Text.Contains("ataque físico +0.1")));
		Checa("o nome da skill sai em destaque (Tema.Texto, 14 px), nao apagado como um rotulo comum",
			  linha?.GetChild(0) is Label nome && nome.GetThemeColor("font_color") == Tema.Texto && nome.GetThemeFontSize("font_size") == 14);
		Checa("DEFEITO H continua morto: nenhum rotulo com o `type` cru do DM",
			  !Rotulos(pg).Any(l => l.Text is "Body Buff" or "Sprit Buff" or "misc" or "Misc" or "Physical"));
		Checa("CONTRA-EXEMPLO: 'Evasion Training' (nao aprendida) NAO tem linha", menu.ValorDesenhado("Passivas", "Evasion Training") == null);
		Checa("CONTRA-EXEMPLO: sem skill ensinada nao ha cartao 'Avulsas'",
			  !Todos(pg).OfType<PanelContainer>().Any(c => c.HasMeta("titulo") && c.GetMeta("titulo").AsString().StartsWith("Avulsas")));
		Checa("...e o cartao 'APRENDIDAS (0)' sumiu", !Rotulos(pg).Any(l => l.Text.StartsWith("APRENDIDAS")));

		Checa("...e a aba Passivas NAO tem o cartao das acoes (elas moram na Skills)", !Rotulos(pg).Any(l => l.Text.StartsWith("Técnicas  (")));

		// ---- (2026-10-24) A SEPARACAO: a aba Skills so com as acoes, sem nenhuma arvore -- e o contra-exemplo, o jogo de antes
		bool SkillsSoComAcoes(Control p) =>
			!Todos(p).OfType<PanelContainer>().Any(c => c.HasMeta("titulo") && c.GetMeta("titulo").AsString().StartsWith("Strength of Body"))
			&& !Rotulos(p).Any(l => l.Text.StartsWith("APRENDIDAS"));
		Control? pgS = await AbaSkills(menu);
		Checa("A SEPARACAO (*\"separar skills ativas de passivas nas abas\"*): a aba Skills so tem as ACOES -- nenhuma arvore, nenhum 'Aprendidas'",
			  pgS != null && SkillsSoComAcoes(pgS) && (acoes.Count == 0 || Rotulos(pgS).Any(l => l.Text.StartsWith("Técnicas  ("))));
		MenuJogo.PassivasNaAbaDeSkillsDeTeste = true;
		try
		{
			// a pagina da aba e reaproveitada enquanto a assinatura nao muda: o defeito so aparece remontando (`ForcarRedesenho`)
			menu.ForcarRedesenho();
			await Quadros(2);
			Control? velha = menu.PaginaDeTeste("Skills");
			Checa("(defeito injetado: o que se sabe de volta na aba Skills, o jogo de antes) a arvore volta pra Skills -- a regua da separacao REPROVA",
				  velha != null && !SkillsSoComAcoes(velha));
		}
		finally
		{
			MenuJogo.PassivasNaAbaDeSkillsDeTeste = false;
			menu.ForcarRedesenho();
			await Quadros(2);
		}
		pg = (await AbaPassivas(menu))!;

		// ---- foto e pixel
		if (Ancestral<ScrollContainer>(pg) is { } rol) rol.ScrollVertical = 0;
		await Quadros(2);
		Image? foto = await Foto();
		await Guardar("depois-09-skills", foto);
		if (cartao != null)
		{
			(Color cor, float frac) = Moda(foto, Caixa(cartao.GetGlobalRect(), 4));
			ChecaNoPixel("o cartao da arvore e pintado com a paleta do tema (moda de pixel)", foto != null, NaPaleta(cor), $"moda {Hex(cor)} ({frac * 100:0}%)");
		}
		// (2026-12-19, o pedido 453) O caminho da loja usa os requisitos do catalogo e so a ficha permite comprar.
		menu.IrPara("Learning");
		await Quadros(3);
		var aprender = menu.PaginaDeTeste("Learning");
		if (aprender != null && BotaoDeTextoExato(aprender, "Ver em lista") is { } lista)
		{
			int saldo = cli.MarcosLivres;
			await Clicar(lista);
			var speed = cat.Todas.FirstOrDefault(s => s.Nome == "Speed Drills");
			Button? passo = Todos(aprender).OfType<PanelContainer>()
				.FirstOrDefault(p => p.HasMeta("folha453") && p.GetMeta("folha453").AsString() == speed?.Path)?.GetChild<Button>(0);
			Checa("453 a lista de aprendizado mostra Speed Drills", passo != null);
			if (passo != null)
			{
				await Clicar(passo);
				await Quadros(2);
				await Guardar("menu453-aprender", await Foto());
				var ativo = Todos(aprender).OfType<PanelContainer>()
					.FirstOrDefault(p => p.HasMeta("folha453") && p.GetMeta("folha453").AsString() == speed?.Path);
				Checa("453 Speed Drills inteiro na area da lista apos o layout", ativo != null
					&& Ancestral<ScrollContainer>(ativo) is { } rolar && rolar.GetGlobalRect().Encloses(ativo.GetGlobalRect().Grow(-1)));
				Checa("453 nenhuma quebra literal na descricao", !Rotulos(aprender).Any(l => l.Text.Contains("\\n")));
				var requisito = BotaoDeTextoExato(aprender, "Evasion Training");
				Checa("453 o requisito fica sempre ao alcance", requisito != null
					&& Ancestral<ScrollContainer>(requisito) is { } externo && !aprender.IsAncestorOf(externo));
				Checa("453 o requisito pendente tem um caminho clicavel", requisito != null);
				if (requisito != null) await Clicar(requisito);
				Checa("453 abrir requisito destaca Evasion Training sem descontar marcos",
					Rotulos(aprender).Any(l => l.Text == "Evasion Training" && l.GetThemeFontSize("font_size") == 19) && cli.MarcosLivres == saldo);
			}
		}
		else Checa("453 existe o modo de lista", false);
		menu.IrPara("Passivas");
		await Quadros(3);
	}

	// (2026-12-19, o pedido 453) A selecao de uma tecnica nao a dispara, e a barra nao ocupa as teclas de mira.
	private async System.Threading.Tasks.Task Selecao453(MenuJogo menu, Control pg, List<Verbo> acoes)
	{
		var nadar = acoes.Find(v => v.Chave == "hab:nadar");
		if (nadar == null) { Checa("453 existe a acao de nadar", false); return; }
		menu.ForcarRedesenho();
		await Quadros(3);
		Button? Achar(string nome) => Todos(pg).OfType<Button>().FirstOrDefault(b => b.Name == nome);
		bool Destacada(Verbo v) => Rotulos(pg).Any(l => l.Text == v.Nome && l.GetThemeFontSize("font_size") == 19);
		var outra = acoes.Find(v => v != nadar);
		if (outra != null && BotaoDeTextoExato(pg, outra.Nome) is { } primeiro)
		{
			await Clicar(primeiro);
			Checa("453 selecionar outra acao muda o destaque e preserva a disponibilidade",
				Destacada(outra) && Achar("UsarTecnica453")?.Disabled == (!outra.PodeAgora || outra.Acionar == null));
		}
		if (BotaoDeTextoExato(pg, nadar.Nome) is not { } escolher) { Checa("453 seletor de Nadar", false); return; }
		await Clicar(escolher);
		Checa("453 Nadar selecionado tem botao de uso separado", Destacada(nadar) && Achar("UsarTecnica453") is { Disabled: false });
		var antes = Teclas.DonoDe(Key.Key1);
		if (Achar("FixarTecnica453") is not { } fixar) { Checa("453 existe o botao da barra", false); return; }
		await Clicar(fixar);
		Checa("453 a barra tem dez destinos", Enumerable.Range(1, 10).All(i => Achar("Atalho453_" + i) is { Disabled: false }));
		if (Achar("Atalho453_1") is not { } lugar) return;
		await Clicar(lugar);
		Checa("453 a barra guarda a chave sem substituir a mira", Teclas.Barra417(1)?.Chave == nadar.Chave && Teclas.DonoDe(Key.Key1) == antes);
		await Guardar("menu453-tecnicas", await Foto());
		if (BotaoDeTextoExato(pg, "Desvincular") is { } soltar) await Clicar(soltar);
		Checa("453 desvincular limpa a posicao sem alterar a mira", Teclas.Barra417(1) == null && Teclas.DonoDe(Key.Key1) == antes);
	}

	/// <summary>Clica no botao da aba e devolve a pagina dela, ja na tela (nula, com a falha dita, quando nao achou o botao).</summary>
	private async System.Threading.Tasks.Task<Control?> AbaDe(MenuJogo menu, string aba)
	{
		Button? b = Botao(menu, aba);
		if (b == null) { Checa($"achei a aba {aba} na barra", false); return null; }
		await Clicar(b);
		await Quadros(2);
		Control? pg = menu.PaginaDeTeste(aba);
		return pg is { Visible: true } && menu.AbaDeTeste == aba ? pg : null;
	}

	private System.Threading.Tasks.Task<Control?> AbaPassivas(MenuJogo menu) => AbaDe(menu, "Passivas");

	private System.Threading.Tasks.Task<Control?> AbaSkills(MenuJogo menu) => AbaDe(menu, "Skills");
}
