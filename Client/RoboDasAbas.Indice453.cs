using Godot;
using Jandirus.Core.Combat;
using Tarefa = System.Threading.Tasks.Task;

namespace Jandirus.Client;

// (2026-12-19, o pedido 453) Gestos no indice do menu e fotos das paginas no proprio jogo.
public partial class RoboDasAbas
{
	private async Tarefa ConferirIndice453(MenuJogo menu)
	{
		if (!menu.Visible) menu.Abrir();
		menu.BuscaDeTeste.Clear();
		menu.IrPara("Stats");
		menu.ForcarRedesenho();
		await Quadros(5);
		Button? Grupo(int g) => Todos(menu).OfType<Button>().FirstOrDefault(b => b.IsVisibleInTree()
			&& b.HasMeta("grupo453") && b.GetMeta("grupo453").AsInt32() == g);
		Button? Destino(string id, int sub = 0) => Todos(menu).OfType<Button>().FirstOrDefault(b => b.IsVisibleInTree()
			&& b.HasMeta("destino453") && b.GetMeta("destino453").AsString() == id && b.GetMeta("sub453").AsInt32() == sub);
		async Tarefa Captura(string n)
		{
			await Quadros(6);
			await Guardar("menu453-" + n, await Foto());
		}
		Checa("453.1 Grupos do menu e Admin apenas com a permissao", Enumerable.Range(0, 7).All(g =>
			(Grupo(g) != null) == (g != 5 || menu.AbasDeTeste.Contains(Verbos.Admin))));
		if (Grupo(1) is not { } skills) { ProvaNaoMedida("453.2", "grupo ausente"); return; }
		await Clicar(skills);
		Checa("453.2 Habilidades reune as quatro abas e nao exibe as de outro grupo",
			menu.AbaDeTeste == "Skills" && new[] { "Skills", "Learning", "Passivas", "Ki" }.All(a => Destino(a) != null) && Destino("Stats") == null);
		await Captura("01-skills");
		if (Destino("Learning") is { } aprender) await Clicar(aprender);
		Checa("453.3 Aprender abre a pagina real de arvores", menu.AbaDeTeste == "Learning" && menu.PaginaDeTeste("Learning")?.IsVisibleInTree() == true);
		await Captura("02-aprender");
		menu.BuscaDeTeste.Text = "Learning";
		menu.BuscaDeTeste.EmitSignal(LineEdit.SignalName.TextChanged, "Learning");
		await Captura("03-busca");
		var achado = Todos(menu).OfType<Button>().FirstOrDefault(b => b.IsVisibleInTree() && b.Text.Contains("›") && b.Text.Contains("Aprender"));
		if (achado != null) await Clicar(achado);
		Checa("453.4 Busca pelo nome antigo abre a aba sem deixar o termo preso", achado != null && menu.BuscaDeTeste.Text.Length == 0 && menu.AbaDeTeste == "Learning");
		if (Grupo(3) is { } mundo) await Clicar(mundo);
		if (Destino("World", 1) is { } vivo) await Clicar(vivo);
		await Segundos(.8);
		await Captura("04-universo");
		Checa("453.5 Universo vivo no grupo Mundo", Destino("World", 1)?.ButtonPressed == true && menu.AbaDeTeste == "World");
		if (Destino("World") is { } planeta) await Clicar(planeta);
		Checa("453.6 Planeta sai do quadro vivo", Destino("World")?.ButtonPressed == true && Destino("World", 1)?.ButtonPressed == false);
		if (Grupo(5) is { } adm)
		{
			await Clicar(adm);
			await Segundos(.5);
			await Captura("05-admin");
			if (Destino(Verbos.Admin, 1) is { } contas) await Clicar(contas);
			await Captura("06-contas");
		}
		if (Grupo(0) is { } ficha) await Clicar(ficha);
		await Captura("07-resumo");
		if (Grupo(2) is { } gente) await Clicar(gente);
		await Captura("08-pessoas");
		if (Grupo(4) is { } acoes) await Clicar(acoes);
		await Captura("09-acoes");
		if (Grupo(6) is { } guia) await Clicar(guia);
		await Captura("10-guia");
		foreach (var (i, id) in new[] { (1, "comecar"), (2, "luta"), (3, "espaco"), (0, "") })
		{
			if (Destino("Guia", i) is { } atalho) await Clicar(atalho);
			await Quadros(4);
			Checa("453 guia abre o capitulo " + (id.Length > 0 ? id : "indice"),
				menu.SecaoDoGuiaDeTeste == id && Destino("Guia", i)?.ButtonPressed == true);
			if (i != 0) await Captura("guia-" + id);
		}
		var recolher = Todos(menu).OfType<Button>().FirstOrDefault(b => b.IsVisibleInTree() && b.Text == "Recolher");
		if (recolher != null)
		{
			await Clicar(recolher);
			await Quadros(5);
			Checa("453 recolher preserva os icones e os nomes acessiveis", Grupo(1) is { Text: "", TooltipText: "Habilidades" });
			await Captura("compacto");
			await Clicar(recolher);
			await Quadros(5);
			Checa("453 expandir devolve os nomes", Grupo(1)?.Text == "Habilidades");
		}
		else Checa("453 botao de recolher", false);
		Idioma.Aplicar(Idioma.Ingles);
		menu.ForcarRedesenho();
		await Quadros(5);
		if (Grupo(1) is { } en) await Clicar(en);
		await Captura("11-skills-en");
		if (Grupo(5) is { } enAdm) await Clicar(enAdm);
		await Captura("12-admin-en");
		Idioma.Aplicar(Idioma.Portugues);
	}

	// (2026-12-19, o pedido 453) Somente o catalogo de botoes do cliente de bancada. O livro, os marcos,
	// os poderes e as contas do servidor nunca sao alterados para medir o desenho.
	private async Tarefa ConferirEfeitos453(MenuJogo menu, GameClient cli)
	{
		string idioma = Idioma.Atual;
		string[] chaves = ["hab:Kamehameha", "hab:GalicGun", "hab:Final_Flash", "hab:SpiritBomb", "hab:Energy_Shield", "hab:Ki_Wave"];
		var originais = Verbos.Todos.Select(v => v.ChaveOuNome).ToHashSet();
		var exibir = chaves.Select(k => k[4..]).Where(id => !cli.VerbosAtivos.Contains(id)).ToArray();
		var livro = cli.SkillsAprendidas.ToHashSet();
		var botoes = cli.VerbosAtivos;
		try
		{
			botoes.AddRange(exibir);
			Habilidades.DasSkills();
			bool prontas = await Ate(() => chaves.All(k => Verbos.PorChave(k) is { Categoria: Verbos.Skills, Acionar: not null }), 3);
			Checa("453 tecnicas da bancada com verbos reais", prontas, string.Join(", ", Verbos.Da(Verbos.Skills).Select(v => v.Chave)));
			if (!prontas) return;
			await Teclas.ComTeclasDeTesteDoGuia(async () =>
			{
				for (int i = 0; i < chaves.Length; i++)
				{
					var v = Verbos.PorChave(chaves[i])!;
					var a = new Atalho("verbo", v.ChaveOuNome, v.Nome);
					Teclas.Fixar417(i + 1, a);
					if (i == 0) Teclas.Ligar((Key)KeyModifierMask.MaskCtrl | Key.Key1, a);
				}
				Idioma.Aplicar(Idioma.Portugues);
				if (!menu.Visible) menu.Abrir();
				menu.BuscaDeTeste.Clear();
				menu.IrPara("Skills");
				menu.ForcarRedesenho();
				await Quadros(5);
				var pg = menu.PaginaDeTeste("Skills");
				if (pg == null || BotaoDeTextoExato(pg, "Kamehameha") is not { } b)
				{
					Checa("453 Kamehameha na lista", false);
					return;
				}
				await Clicar(b);
				await Quadros(5);
				Checa("453 Kamehameha no menu com destaque e atalho",
					Rotulos(pg).Any(l => l.Text == "Kamehameha" && l.GetThemeFontSize("font_size") == 19)
					&& Teclas.Barra417(1)?.Chave == chaves[0] && Teclas.TeclaDo("verbo", chaves[0]) != Key.None);
				await Guardar("menu453-kamehameha", await Foto());
				var variante = cli.ArteDoKamehameha;
				var vistas = Todos(pg).OfType<AmostraDeKi>().Where(v => v.IsVisibleInTree()).ToArray();
				bool MaterialCerto(AmostraDeKi v) => v.Vestida && v.Material is ShaderMaterial m &&
					m.Shader.ResourcePath == (v.Tipo == TipoDeProjetil.Beam ? PintorDeKi.ShaderDoFeixe : PintorDeKi.ShaderDaEsfera);
				bool Mostruario() => vistas.Length == 11 && vistas.All(MaterialCerto)
					&& vistas.Count(v => v.Arte == variante && v.Tipo == TipoDeProjetil.Beam) == 3
					&& vistas.Count(v => v.Arte == ArteDeKi.SpiritBomb && v.Tipo == TipoDeProjetil.Blast) == 2
					&& vistas.All(v => v.Cor == World.Instancia!.CorDoKiDe(cli.LocalId));
				Checa("453 shaders do combate na lista, ficha e atalhos com variante e cor pessoais", Mostruario(),
					$"{variante} / {string.Join(", ", vistas.Select(v => v.Arte))}");
				if (vistas.FirstOrDefault(v => v.Arte == variante && v.Size.X > 90) is { Material: ShaderMaterial vivo } destaque)
				{
					double antes = vivo.GetShaderParameter("tempo").AsDouble();
					await Quadros(6);
					Checa("453 shader da ficha anima sozinho", vivo.GetShaderParameter("tempo").AsDouble() > antes);
					destaque.Material = null;
					Injeta("453 sumiu shader da ficha", !Mostruario());
					destaque.Material = vivo;
					Checa("453 todos os materiais de volta", Mostruario());
				}
				else Checa("453 amostra animada no destaque", false);
				Idioma.Aplicar(Idioma.Ingles);
				menu.ForcarRedesenho();
				await Quadros(5);
				await Segundos(1.25);
				Checa("453 trocar de idioma preserva a tecnica selecionada e os seis atalhos",
					chaves.All(k => Verbos.PorChave(k)?.Acionar != null)
					&& Rotulos(pg).Any(l => l.Text == "Kamehameha" && l.GetThemeFontSize("font_size") == 19)
					&& chaves.Select((k,i) => Teclas.Barra417(i + 1)?.Chave == k).All(ok => ok));
				await Guardar("menu453-kamehameha-en", await Foto());
				Idioma.Aplicar(Idioma.Portugues);
				menu.ForcarRedesenho();
				await Quadros(5);
				foreach (var (nome, foto, arte) in new[] {
					("Galick Ho", "galick", ArteDeKi.GalacticGun), ("Final Flash", "finalflash", ArteDeKi.BeamBigFire),
					("Genkidama", "genkidama", ArteDeKi.SpiritBomb) })
				{
					if (BotaoDeTextoExato(pg, nome) is { } outro)
					{
						await Clicar(outro);
						await Quadros(6);
						Checa($"453 {nome} tem efeito proprio na ficha", Todos(pg).OfType<AmostraDeKi>()
							.Any(v => v.IsVisibleInTree() && v.Size.Y >= 59 && v.Arte == arte && MaterialCerto(v)));
						await Guardar("menu453-" + foto, await Foto());
					}
					else Checa($"453 abrir {nome}", false);
				}
				menu.IrPara("Passivas");
				menu.ForcarRedesenho();
				await Quadros(5);
			});
		}
		finally
		{
			Idioma.Aplicar(idioma);
			foreach (string id in exibir) botoes.Remove(id);
			foreach (var v in Verbos.Todos.Where(v => chaves.Contains(v.Chave) && !originais.Contains(v.ChaveOuNome)).ToList())
				Verbos.Esquecer(v.Nome);
			Checa("453 o desenho nao alterou o livro de tecnicas", cli.SkillsAprendidas.SetEquals(livro));
		}
	}
}
