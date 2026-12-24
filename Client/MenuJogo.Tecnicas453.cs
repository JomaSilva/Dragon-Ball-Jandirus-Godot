using Godot;
using Jandirus.Core.Skills;

namespace Jandirus.Client;

public partial class MenuJogo
{
	// (2026-12-19, o pedido 453) A lista seleciona; apenas Usar dispara. Os dez lugares pertencem
	// a barra clicavel da 417. Os numeros do teclado continuam sendo os da mira, se configurados.
	private string _ativa453 = "";
	private int _filtroDeTecnica453;
	private int _rolouTecnicas453;
	private string _filtroPassivas453 = "";

	private static readonly Color AzulTec453 = new Color("71dbfe"), OuroTec453 = new Color("ffbc50"), CinzaTec453 = new Color("abc1d9");
	private static readonly Color BordaTec453 = new Color("314963"), FundoTec453 = new Color("132135");

	private static Label LetraTec453(string texto, Color cor, int tamanho, bool quebra = false)
	{
		var l = new Label { Text = texto, VerticalAlignment = VerticalAlignment.Center };
		l.AddThemeFontSizeOverride("font_size", tamanho);
		l.AddThemeColorOverride("font_color", cor);
		if (quebra) l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		return l;
	}

	private static Button BotaoTec453(string texto, Action? clique, bool ouro = false)
	{
		var b = new Button { Text = texto, CustomMinimumSize = new(0, 33), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		b.AddThemeFontSizeOverride("font_size", 13);
		b.AddThemeConstantOverride("outline_size", 0);
		b.AddThemeStyleboxOverride("normal", Tema.Caixa(ouro ? OuroTec453 : new Color("203552"), ouro ? OuroTec453 : new Color("416080"), 5));
		b.AddThemeStyleboxOverride("hover", Tema.Caixa(ouro ? new Color("ffdc91") : new Color("2b4968"), ouro ? OuroTec453 : AzulTec453, 5));
		b.AddThemeStyleboxOverride("pressed", Tema.Caixa(ouro ? new Color("df9f35") : new Color("152c44"), ouro ? OuroTec453 : AzulTec453, 5));
		b.AddThemeStyleboxOverride("disabled", Tema.Caixa(new Color("1a293b"), BordaTec453, 5));
		b.AddThemeColorOverride("font_disabled_color", CinzaTec453);
		foreach (string estado in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color" })
			b.AddThemeColorOverride(estado, ouro ? new Color("231807") : new Color("d7edff"));
		if (clique != null) b.Pressed += clique;
		return b;
	}

	private static TextureRect MiniTec453(Texture2D? arte, int lado) => new()
	{
		Texture = arte, CustomMinimumSize = new(lado, lado),
		SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
		TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
		ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
		MouseFilter = Control.MouseFilterEnum.Ignore,
	};

	private static Texture2D? IlustracaoTec453(Verbo v)
	{
		string id = v.Chave.StartsWith("hab:") ? v.Chave[4..] : "";
		if (ArtePorVerbo.TryGetValue(id, out var arte))
			return Arte("tec:" + id, () => Miniaturas.De($"res://Assets/Sprites/Techniques/{arte.Folha}.tres", arte.Estado));
		string nome = v.Chave.StartsWith("estilo:") ? "melee" : v.Chave.StartsWith("custom:") ? "blast"
			: v.Acionar == null || id == "regenerar" ? "buff" : id == "oozaru" || id == "evoluir" ? "transformation" : "ability";
		return Arte("cat:" + nome, () =>
		{
			string caminho = $"res://Assets/Sprites/DU/UI/{nome}.jpg";
			return ResourceLoader.Exists(caminho) ? ResourceLoader.Load<Texture2D>(caminho) : null;
		});
	}

	private static string TipoTec453(Verbo v)
	{
		if (v.Acionar == null) return "Passiva";
		if (v.Chave.StartsWith("estilo:")) return "Estilo de luta";
		if (v.Chave.StartsWith("custom:")) return "Técnica personalizada";
		if (!v.Chave.StartsWith("hab:")) return "Habilidade";
		string id = v.Chave[4..];
		var tecnica = Tecnicas.Todas.FirstOrDefault(t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase));
		return tecnica?.Modo switch
		{
			Modo.Instantanea => "Instantânea",
			Modo.Sustentada => "Sustentada",
			_ => "Habilidade",
		};
	}

	private static int PosicaoTec453(Verbo v) => Teclas.Posicao417("verbo", v.ChaveOuNome);

	private bool CabeTec453(Verbo v) => _filtroDeTecnica453 switch
	{
		1 => v.Acionar != null && v.PodeAgora,
		2 => PosicaoTec453(v) > 0,
		3 => v.Acionar != null && PosicaoTec453(v) == 0,
		_ => true,
	};

	private static string AssinaturaBarraTec453() =>
		string.Join("|", Enumerable.Range(1, Teclas.Total417).Select(Teclas.Barra417)) + "/" + string.Join("|", Teclas.Ligados);

	private void ListaTecnicas453(List<Verbo> acoes)
	{
		var visiveis = acoes.Where(CabeTec453).ToList();
		Verbo? atual = visiveis.Find(v => v.ChaveOuNome == _ativa453) ?? visiveis.FirstOrDefault();
		if (atual != null) _ativa453 = atual.ChaveOuNome;
		var colunas = new HBoxContainer();
		colunas.AddThemeConstantOverride("separation", 14);
		_conteudo.AddChild(colunas);
		var esq = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsStretchRatio = 0.82f };
		esq.AddThemeConstantOverride("separation", 8);
		colunas.AddChild(esq);
		var topo = new HBoxContainer();
		esq.AddChild(topo);
		var rotulo = LetraTec453($"{Idioma.T("Técnicas")}  ({visiveis.Count})", Tema.Texto, 16);
		rotulo.VerticalAlignment = VerticalAlignment.Center;
		rotulo.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
		rotulo.AddThemeFontSizeOverride("font_size", 16);
		rotulo.AddThemeColorOverride("font_color", Tema.Texto);
		topo.AddChild(rotulo);
		var filtro = new OptionButton { Name = "FiltroTecnicas453", CustomMinimumSize = new(134, 28), FocusMode = Control.FocusModeEnum.None };
		filtro.AddThemeFontSizeOverride("font_size", 12);
		foreach (string titulo in new[] { "Todas", "Disponíveis", "Na barra", "Fora da barra" }) filtro.AddItem(Idioma.T(titulo));
		filtro.Select(_filtroDeTecnica453);
		filtro.ItemSelected += indice =>
		{
			_filtroDeTecnica453 = (int)indice;
			_rolouTecnicas453 = 0;
			ForcarRedesenho();
		};
		topo.AddChild(filtro);
		var rolar = new ScrollContainer
		{
			CustomMinimumSize = new(0, 300), SizeFlagsVertical = Control.SizeFlags.ExpandFill,
			HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true,
		};
		esq.AddChild(rolar);
		var lista = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		lista.AddThemeConstantOverride("separation", 5);
		rolar.AddChild(lista);
		var detalhe = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		detalhe.AddThemeStyleboxOverride("panel", Tema.Caixa(FundoTec453, BordaTec453, 13));
		colunas.AddChild(detalhe);
		if (atual == null)
		{
			var vazio = LetraTec453("Nenhuma ação neste filtro.", CinzaTec453, 14, true);
			vazio.HorizontalAlignment = HorizontalAlignment.Center;
			detalhe.AddChild(vazio);
			lista.AddChild(BotaoTec453("Mostrar todas", () => { _filtroDeTecnica453 = 0; ForcarRedesenho(); }));
			return;
		}

		foreach (Verbo v in visiveis)
		{
			bool aqui = atual == v;
			var fundo = new PanelContainer();
			var chapa = Tema.Caixa(aqui ? new Color("413325") : new Color("1a293e"), aqui ? OuroTec453 : BordaTec453, 6);
			if (aqui) chapa.BorderWidthLeft = 3;
			fundo.AddThemeStyleboxOverride("panel", chapa);
			lista.AddChild(fundo);
			var linha = new HBoxContainer();
			linha.AddThemeConstantOverride("separation", 8);
			fundo.AddChild(linha);
			linha.AddChild(MiniDoVerbo453(v, 34));
			var coluna = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
			coluna.AddThemeConstantOverride("separation", 1);
			linha.AddChild(coluna);
			var nome = new Button
			{
				Text = v.Nome, Alignment = HorizontalAlignment.Left, Flat = true, ClipText = true,
				TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
			};
			nome.AddThemeConstantOverride("outline_size", 0);
			nome.AddThemeFontSizeOverride("font_size", 13);
			nome.AddThemeColorOverride("font_color", aqui ? OuroTec453 : v.PodeAgora ? Tema.Texto : CinzaTec453);
			nome.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
			coluna.AddChild(nome);
			var descricao = LetraTec453(TipoTec453(v), aqui ? new Color("dfcdb7") : CinzaTec453, 11);
			descricao.ClipText = true;
			descricao.MaxLinesVisible = 1;
			descricao.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
			coluna.AddChild(descricao);
			int pos = PosicaoTec453(v);
			if (pos > 0)
				linha.AddChild(LetraTec453("#" + pos, OuroTec453, 12));
			IgnorarMouse(linha);
			nome.MouseFilter = Control.MouseFilterEnum.Stop;
			void Escolher()
			{
				if (_ativa453 == v.ChaveOuNome) return;
				_ativa453 = v.ChaveOuNome;
				_rolouTecnicas453 = rolar.ScrollVertical;
				ForcarRedesenho();
			}
			nome.Pressed += Escolher;
			fundo.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
			fundo.GuiInput += ev =>
			{
				if (ev is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) Escolher();
			};
			nome.TooltipText = fundo.TooltipText = v.Nome;
			StyleBoxFlat hover = (StyleBoxFlat)chapa.Duplicate();
			hover.BorderColor = AzulTec453;
			fundo.MouseEntered += () => fundo.AddThemeStyleboxOverride("panel", hover);
			fundo.MouseExited += () => fundo.AddThemeStyleboxOverride("panel", chapa);
		}
		if (_rolouTecnicas453 > 0) rolar.SetDeferred(ScrollContainer.PropertyName.ScrollVertical, _rolouTecnicas453);
		DetalheTec453(detalhe, atual, acoes, rolar);
	}

	private void DetalheTec453(PanelContainer detalhe, Verbo atual, List<Verbo> acoes, ScrollContainer rolar)
	{
		var corpo = new VBoxContainer();
		corpo.AddThemeConstantOverride("separation", 10);
		detalhe.AddChild(corpo);
		var cabeca = new PanelContainer();
		cabeca.AddThemeStyleboxOverride("panel", Tema.Caixa(new Color("0c1a2a"), new Color("28425f"), 10));
		corpo.AddChild(cabeca);
		var chamada = new HBoxContainer();
		chamada.AddThemeConstantOverride("separation", 10);
		cabeca.AddChild(chamada);
		var texto = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
		chamada.AddChild(texto);
		texto.AddChild(LetraTec453(TipoTec453(atual), AzulTec453, 12));
		texto.AddChild(LetraTec453(atual.Nome, Tema.Texto, 19, true));
		var arte = MiniDoVerbo453(atual, 60);
		arte.CustomMinimumSize = new Vector2(arte.GetChildCount() > 0 && arte.GetChild(0) is AmostraDeKi
			{ Tipo: Jandirus.Core.Combat.TipoDeProjetil.Beam } ? 146 : 84, 60);
		chamada.AddChild(arte);

		var frase = new ScrollContainer
		{
			CustomMinimumSize = new(0, 140), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
			SizeFlagsVertical = Control.SizeFlags.ExpandFill,
		};
		corpo.AddChild(frase);
		var descricao = LetraTec453(atual.Descricao, new Color("c4d4e7"), 13, true);
		descricao.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
		frase.AddChild(descricao);
		int posicao = PosicaoTec453(atual);
		Key tecla = Teclas.TeclaDo("verbo", atual.ChaveOuNome);
		bool ativa = atual.Acionar != null;
		Linha("Estado", !ativa ? "Passiva" : atual.PodeAgora ? "Disponível" : "Indisponível", ativa && atual.PodeAgora ? new Color("67e3b9") : CinzaTec453, corpo);
		Linha("Teclado", tecla == Key.None ? "Sem tecla" : Teclas.Nome(tecla), AzulTec453, corpo);
		Linha("Barra", posicao == 0 ? "Fora da barra" : "#" + posicao, OuroTec453, corpo);

		var rodape = new HBoxContainer();
		rodape.AddThemeConstantOverride("separation", 7);
		corpo.AddChild(rodape);
		var usar = BotaoTec453("Usar", () =>
		{
			if (Verbos.PorChave(atual.ChaveOuNome) is { PodeAgora: true, Categoria: Verbos.Skills } v) v.Acionar?.Invoke();
			Redesenhar();
		}, ouro: true);
		usar.Name = "UsarTecnica453";
		usar.Disabled = !ativa || !atual.PodeAgora;
		rodape.AddChild(usar);

		void Refazer()
		{
			_rolouTecnicas453 = rolar.ScrollVertical;
			ForcarRedesenho();
		}

		bool escolhendo = false;
		var trocar = BotaoTec453(posicao > 0 ? "Trocar posição" : "Fixar na barra", null);
		trocar.Name = "FixarTecnica453";
		trocar.Disabled = !ativa;
		rodape.AddChild(trocar);
		var vinculo = new Atalho("verbo", atual.ChaveOuNome, atual.Nome);
		if (posicao > 0)
		{
			var soltar = BotaoTec453("Desvincular", () => { Teclas.Fixar417(0, vinculo); Refazer(); });
			soltar.TooltipText = "Remover da barra sem alterar o teclado";
			rodape.AddChild(soltar);
		}

		Espaco(7);
		var faixa = new HBoxContainer();
		faixa.AddThemeConstantOverride("separation", 6);
		_conteudo.AddChild(faixa);
		var legenda = new VBoxContainer { SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
		faixa.AddChild(legenda);
		legenda.AddChild(LetraTec453("Atalhos", Tema.Texto, 14));
		legenda.AddChild(LetraTec453("Barra", CinzaTec453, 11));
		var chamadaBarra = LetraTec453("Escolha uma posição na barra.", AzulTec453, 12, true);
		chamadaBarra.Visible = false;
		_conteudo.AddChild(chamadaBarra);
		var lugares = new List<Button>();
		trocar.Pressed += () =>
		{
			escolhendo = !escolhendo;
			trocar.Text = escolhendo ? "Cancelar" : posicao > 0 ? "Trocar posição" : "Fixar na barra";
			chamadaBarra.Visible = escolhendo;
			foreach (Button item in lugares) item.Disabled = !escolhendo && !item.GetMeta("selecionavel").AsBool();
		};

		for (int i = 1; i <= Teclas.Total417; i++)
		{
			int lugar = i;
			Atalho? a = Teclas.Barra417(i);
			Verbo? daBarra = a?.Tipo == "verbo" ? acoes.Find(v => v.ChaveOuNome == a.Chave) : null;
			bool escolher = daBarra != null || a == null && ativa;
			void Aplicar()
			{
				if (Teclas.Barra417(lugar) != a || Teclas.Posicao417("verbo", vinculo.Chave) != posicao) return;
				if (Verbos.PorChave(vinculo.Chave) is not { Categoria: Verbos.Skills, Acionar: not null }) return;
				Teclas.Fixar417(lugar, vinculo);
				if (a != null && posicao > 0 && posicao != lugar) Teclas.Fixar417(posicao, a);
				_filtroDeTecnica453 = 0;
				Refazer();
			}

			void Apertar()
			{
				if (!escolhendo && daBarra != null)
				{
					_ativa453 = daBarra.ChaveOuNome;
					_filtroDeTecnica453 = 0;
					_rolouTecnicas453 = Math.Max(0, acoes.IndexOf(daBarra) - 2) * 53;
					ForcarRedesenho();
					return;
				}
				if (a == null || lugar == posicao) { Aplicar(); return; }
				var pergunta = AbrirMoldura("ConfirmarBarra453");
				var aviso = new VBoxContainer { CustomMinimumSize = new(372, 0) };
				aviso.AddThemeConstantOverride("separation", 12);
				pergunta.AddChild(aviso);
				aviso.AddChild(LetraTec453(posicao > 0 ? "Trocar os atalhos?" : "Substituir o atalho?", OuroTec453, 17));
				aviso.AddChild(LetraTec453("#" + lugar + "   ·   " + Idioma.T(atual.Nome), Tema.Texto, 14, true));
				string destino = posicao > 0 ? "#" + posicao : Idioma.T("Fora da barra");
				aviso.AddChild(LetraTec453(destino + "   ·   " + Idioma.T(a.Rotulo), CinzaTec453, 14, true));
				var linha = new HBoxContainer();
				aviso.AddChild(linha);
				linha.AddChild(BotaoTec453("Cancelar", () => FecharFicha()));
				linha.AddChild(BotaoTec453("Confirmar", () => { FecharFicha(); Aplicar(); }, true));
			}

			var slot = BotaoTec453("#" + lugar + (a == null ? "\n+" : "\n" + Idioma.T(a.Rotulo)), Apertar);
			slot.Name = "Atalho453_" + lugar;
			if (daBarra != null)
			{
				slot.Text = "";
				var simbolo = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
				slot.AddChild(simbolo);
				simbolo.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
				simbolo.AddThemeConstantOverride("separation", 3);
				simbolo.AddChild(LetraTec453("#" + lugar, lugar == posicao ? OuroTec453 : CinzaTec453, 10));
				simbolo.AddChild(MiniDoVerbo453(daBarra, 26));
				IgnorarMouse(simbolo);
			}
			slot.ClipText = true;
			slot.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
			slot.SetMeta("selecionavel", escolher);
			slot.Disabled = !escolher;
			slot.CustomMinimumSize = new(0, 43);
			slot.AddThemeFontSizeOverride("font_size", 11);
			slot.TooltipText = a != null ? Idioma.T(a.Rotulo) : (ativa ? Idioma.T("Fixar na barra") + " · " + Idioma.T(atual.Nome) : "");
			if (lugar == posicao)
			{
				slot.AddThemeStyleboxOverride("normal", Tema.Caixa(new Color("413325"), OuroTec453, 5));
				slot.AddThemeColorOverride("font_color", OuroTec453);
			}
			lugares.Add(slot);
			faixa.AddChild(slot);
		}
	}

	// (2026-12-19, o pedido 453) A mesma loja pode ser lida em lista com requisitos navegaveis.
	// A ficha original continua fazendo a confirmacao de compra, linhagem e esquecimento.
	private bool _listaDeFolhas453;
	private string _folha453 = "";

	private void MudarVista453(bool lista, string caminho, string folha = "")
	{
		_arvoreAberta = caminho;
		_listaDeFolhas453 = lista;
		_folha453 = folha;
		ForcarRedesenho();
		_rolagemDaPagina.ScrollVertical = 0;
	}

	// (2026-12-19, o pedido 453) A lista so tem alturas finais depois que a largura real distribui as quebras de texto.
	private async System.Threading.Tasks.Task CentralizarFolha453(ScrollContainer lista, Control item)
	{
		for (int quadro = 0; quadro < 2; quadro++)
		{
			await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
			if (!IsInstanceValid(lista) || !lista.IsVisibleInTree() || !IsInstanceValid(item) || !item.IsVisibleInTree()) return;
			lista.ScrollVertical = Math.Max(0, Mathf.RoundToInt(item.Position.Y + (item.Size.Y - lista.Size.Y) * 0.5f));
		}
	}

	private void FolhasEmLista453(SkillCatalog cat, List<Skill> arvores, Skill arv, string raca, string classe)
	{
		var fontes = arvores.Where(a => Folhas(cat, a).Any()).ToList();
		var folhas = Folhas(cat, arv).OrderBy(s => s.Tier).ToList();
		if (!fontes.Contains(arv) || folhas.Count == 0) { _listaDeFolhas453 = false; SkillsDaArvore(cat, arv, raca, classe); return; }
		var topo = new HBoxContainer();
		topo.AddThemeConstantOverride("separation", 8);
		_conteudo.AddChild(topo);
		topo.AddChild(BotaoTec453("‹  todas as árvores", () => MudarVista453(false, "")));
		var escolha = new OptionButton { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsStretchRatio = 1.7f };
		foreach (Skill fonte in fontes) escolha.AddItem(fonte.Nome);
		escolha.AddThemeFontSizeOverride("font_size", 13);
		escolha.Select(fontes.IndexOf(arv));
		escolha.ItemSelected += i => MudarVista453(true, fontes[(int)i].Path);
		topo.AddChild(escolha);
		topo.AddChild(BotaoTec453("Ver em grade", () => MudarVista453(false, arv.Path)));
		Espaco(3);

		var colunas = new HBoxContainer();
		colunas.AddThemeConstantOverride("separation", 12);
		_conteudo.AddChild(colunas);
		var rolar = new ScrollContainer
		{
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsStretchRatio = 0.8f,
			CustomMinimumSize = new(0, 360), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
		};
		colunas.AddChild(rolar);
		var lista = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		rolar.AddChild(lista);
		Skill alvo = folhas.Find(s => s.Path == _folha453) ?? folhas.FirstOrDefault(s => !_livro.Sabe(s.Path)) ?? folhas[0];
		_folha453 = alvo.Path;
		foreach (Skill s in folhas)
		{
			Veredito v = Avaliar(cat, s, raca, classe);
			var (estado, cor) = EstadoDoCartao(cat, s, v);
			var linha = new HBoxContainer();
			linha.AddThemeConstantOverride("separation", 8);
			linha.AddChild(MiniDaSkill453(s, 33));
			var texto = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
			texto.AddThemeConstantOverride("separation", 1);
			linha.AddChild(texto);
			texto.AddChild(LetraTec453(s.Nome, s == alvo ? OuroTec453 : Tema.Texto, 13, true));
			string dado = v.Motivo == Recusa.TierTrancado ? Idioma.T("Trancada") : Idioma.T(estado);
			texto.AddChild(LetraTec453("Tier " + s.Tier + "   ·   " + dado, cor, 11, true));
			var moldura = Tema.Caixa(s == alvo ? new Color("413325") : new Color("1a293e"), s == alvo ? OuroTec453 : BordaTec453, 6);
			var item = CartaoRico(linha, moldura, () => MudarVista453(true, arv.Path, s.Path));
			item.SetMeta("folha453", s.Path);
			lista.AddChild(item);
			if (alvo == s) _ = CentralizarFolha453(rolar, item);
		}

		var quadro = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		quadro.AddThemeStyleboxOverride("panel", Tema.Caixa(FundoTec453, BordaTec453, 12));
		colunas.AddChild(quadro);
		var lado = new VBoxContainer();
		lado.AddThemeConstantOverride("separation", 9);
		quadro.AddChild(lado);
		var cabeca = new HBoxContainer();
		lado.AddChild(cabeca);
		var nome = LetraTec453(alvo.Nome, Tema.Texto, 19, true);
		nome.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
		cabeca.AddChild(nome);
		cabeca.AddChild(MiniDaSkill453(alvo, 44));
		Veredito regra = Avaliar(cat, alvo, raca, classe);
		var efeitos = FichaDeSkill.Montar(cat, alvo, RegrasDeNivel.Get(alvo.Path));
		var resumo = new ScrollContainer
		{
			SizeFlagsVertical = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 75),
			HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
		};
		lado.AddChild(resumo);
		var dados = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		dados.AddThemeConstantOverride("separation", 9);
		resumo.AddChild(dados);
		string historia = alvo.Desc.Replace("\\n", "\n").Trim();
		if (efeitos.Resumo.Length > 0)
		{
			nome.TooltipText = historia;
			dados.AddChild(LetraTec453(efeitos.Resumo, AzulTec453, 14, true));
		}
		else if (historia.Length > 0) dados.AddChild(LetraTec453(historia, CinzaTec453, 13, true));
		if (regra.Motivo != Recusa.FaltaPreRequisito)
			dados.AddChild(LetraTec453(MotivoPorExtenso(cat, alvo, regra), Tema.Texto, 13, true));

		var passos = new List<Skill>();
		Skill anterior = alvo;
		while (anterior.PreReqs.Length == 1 && cat.Get(anterior.PreReqs[0]) is { } pre && pre != alvo && !passos.Contains(pre))
		{
			passos.Insert(0, pre);
			anterior = pre;
		}
		if (alvo.PreReqs.Length > 1)
			foreach (string p in alvo.PreReqs)
				if (cat.Get(p) is { } anteriorDaLista) passos.Add(anteriorDaLista);
		if (passos.Count > 0)
		{
			lado.AddChild(LetraTec453("Requisitos", CinzaTec453, 12));
			var caminho = new HFlowContainer();
			lado.AddChild(caminho);
			foreach (Skill passo in passos)
			{
				Skill? fonte = folhas.Contains(passo) ? arv : fontes.Find(a => a.Galhos.Contains(passo.Path));
				string estado = _livro.Sabe(passo.Path) ? "✓ " : "";
				if (caminho.GetChildCount() > 0) caminho.AddChild(LetraTec453("  ›  ", CinzaTec453, 19));
				var abrir = BotaoTec453(estado + passo.Nome, () =>
				{
					if (fonte != null) MudarVista453(true, fonte.Path, passo.Path);
				});
				abrir.Disabled = fonte == null;
				abrir.AddThemeFontSizeOverride("font_size", 12);
				abrir.AddThemeColorOverride("font_color", _livro.Sabe(passo.Path) ? new Color("67e3b9") : OuroTec453);
				abrir.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
				caminho.AddChild(abrir);
			}
		}
		EstadoDeArvore est = EstadoDa(cat, arv);
		if (est.ProximoInvestir > 0)
			LinhaComBarra("Marcos na árvore", est.Investido + " / " + est.ProximoInvestir, (double)est.Investido / est.ProximoInvestir, AzulTec453, lado);
		string titulo = regra.Motivo == Recusa.Pode ? "Revisar compra" : "Abrir ficha";
		lado.AddChild(BotaoTec453(titulo, () => AbrirFicha(alvo), regra.Motivo == Recusa.Pode));
	}
}
