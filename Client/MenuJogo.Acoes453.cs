using Godot;

namespace Jandirus.Client;

// (2026-12-19, o pedido 453) O indice escolhe a ficha, so o botao da ficha usa o verbo. A busca chega pelo mesmo caminho.
public partial class MenuJogo
{
	private static readonly string[] Assuntos453 = ["Treino", "Combate", "Economia", "Serviços"];
	private static readonly Color OuroAcao453 = new("ffbc50"), AzulAcao453 = new("71dbfe");
	private readonly Dictionary<string, (Button Indice, Control Ficha, int Aba)> _acoes453 = new();
	private readonly string[] _preferidas453 = ["Training Session", "Toggle Knockback", "Bank: Balance", "Jornal Galactico"];
	private readonly string[] _escolha453 = ["", "", "", ""];
	private ScrollContainer? _leitura453, _atalhos453;
	private Label? _assunto453;
	private bool _ajustando453;
	internal int IndiceOutros453 { get; private set; }

	// Os temas permanecem na ficha e os cargos continuam sujeitos ao filtro Verbos.Da.
	private static int Assunto453(Verbo v)
	{
		string nome = v.Nome;
		if (nome is "Training Session" or "View Session" or "Study") return 0;
		if (nome is "Minerar" or "Tech Catalog" or "Fund Earth" || nome.StartsWith("Bank:", StringComparison.OrdinalIgnoreCase)) return 2;
		if (nome is "Atirar (arma de fogo)" or "Frost Demon Form Settings" || nome.StartsWith("Toggle C:", StringComparison.Ordinal)
			|| nome.Contains("torneio", StringComparison.OrdinalIgnoreCase)) return 1;
		return GrupoDeOutros(v) switch
		{
			"Sala do Tempo" => 0,
			"Combate" or "Cópias (Split Form)" or "Genkidama" or "Deus da Destruição" => 1,
			_ => 3,
		};
	}

	internal static string NomeAcao453(Verbo v) => v.Nome switch
	{
		"Training Session" => "Iniciar sessão",
		"View Session" => "Ver sessão",
		"Study" => "Estudar",
		"Toggle Knockback" => "Alternar recuo",
		"Clear Buffs" => "Limpar bônus",
		"Toggle SSJ Grades" => "Alternar graus do SSJ",
		"Toggle C: Mortal/Divine Forms" => "Formas mortais ou divinas",
		"Toggle C: Potential Unleashed" => "Potencial liberado",
		"Frost Demon Form Settings" => "Configurar formas",
		"Tech Catalog" => "Catálogo técnico",
		"Bolt" => "Aparafusar",
		"Bank: Balance" => "Consultar saldo",
		"Bank: Deposit All" => "Depositar tudo",
		"Bank: Withdraw All" => "Sacar tudo",
		"Jornal Galactico" => "Jornal Galáctico",
		"Who" => "Jogadores online",
		"Ranks" => "Cargos",
		"Known People" => "Conhecidos",
		"Remember Person" => "Lembrar pessoa",
		"Rank Duty" => "Dever do cargo",
		"Fund Earth" => "Financiar a Terra",
		"Title Status" => "Consultar título",
		"Line of Succession" => "Linha de sucessão",
		_ => v.Nome,
	};

	private static int Prioridade453(string nome) => nome switch
	{
		"Training Session" or "Toggle Knockback" or "Bank: Balance" or "Jornal Galactico" => 0,
		"View Session" or "Clear Buffs" or "Minerar" or "Bolt" => 1,
		"Study" or "Tech Catalog" or VerboDoGuia => 2,
		_ => 3,
	};

	private void AbrirAcao453(Verbo v)
	{
		if (v.Categoria != Verbos.Outros || !Verbos.Visivel(v)) return;
		_busca.ReleaseFocus();
		_busca.Text = "";
		FecharArvore();
		_aba = Verbos.Outros;
		IndiceOutros453 = Assunto453(v);
		_escolha453[IndiceOutros453] = v.Nome;
		Redesenhar();
		SelecionarOutros453(IndiceOutros453);
	}

	internal void SelecionarOutros453(int i)
	{
		IndiceOutros453 = Math.Clamp(i, 0, 3);
		if (_aba != Verbos.Outros || _busca.Text.Trim().Length > 0 || _leitura453 == null || !IsInstanceValid(_leitura453) || !_leitura453.IsInsideTree()) return;
		string nome = _escolha453[IndiceOutros453];
		if (!_acoes453.TryGetValue(nome, out var alvo) || alvo.Aba != IndiceOutros453)
			nome = _preferidas453[IndiceOutros453];
		if (!_acoes453.TryGetValue(nome, out alvo) || alvo.Aba != IndiceOutros453)
			nome = _acoes453.FirstOrDefault(a => a.Value.Aba == IndiceOutros453).Key ?? "";
		MarcarAcao453(nome, true);
	}

	private void MarcarAcao453(string nome, bool mover)
	{
		if (!_acoes453.TryGetValue(nome, out var alvo)) return;
		IndiceOutros453 = alvo.Aba;
		_escolha453[alvo.Aba] = nome;
		_assunto453!.Text = Assuntos453[alvo.Aba];
		foreach (var (chave, linha) in _acoes453)
		{
			linha.Indice.Visible = linha.Aba == alvo.Aba;
			linha.Indice.SetPressedNoSignal(chave == nome);
		}
		if (mover) AlinharFicha453();
		Realcar453();
	}

	// A posicao e medida na propria coluna, depois de o Godot quebrar os rotulos na lingua e na largura da janela.
	private void AlinharFicha453()
	{
		if (_ajustando453 || _aba != Verbos.Outros || _busca.Text.Trim().Length > 0 || _leitura453 is not { } rol
			|| !IsInstanceValid(rol) || !rol.IsInsideTree() || !_acoes453.TryGetValue(_escolha453[IndiceOutros453], out var alvo)) return;
		_ajustando453 = true;
		rol.ScrollVertical = Mathf.RoundToInt(alvo.Ficha.GlobalPosition.Y - rol.GetChild<Control>(0).GlobalPosition.Y - 10);
		_atalhos453!.EnsureControlVisible(alvo.Indice);
		_ajustando453 = false;
	}

	private void AcompanharLeitura453(ScrollContainer rol)
	{
		if (_ajustando453 || _aba != Verbos.Outros || rol != _leitura453 || !rol.IsVisibleInTree() || _acoes453.Count == 0) return;
		var perto = _acoes453.MinBy(a => Math.Abs(a.Value.Ficha.GlobalPosition.Y - rol.GlobalPosition.Y - 10));
		if (perto.Value.Aba != IndiceOutros453 || perto.Key != _escolha453[IndiceOutros453]) MarcarAcao453(perto.Key, false);
	}

	private const int AlturaAcoes453 = 376;

	private void MontarAcoes453()
	{
		var verbos = Verbos.Da(Verbos.Outros).ToList();
		_acoes453.Clear();
		if (verbos.Count == 0) { Nota("Nenhuma acao aqui ainda.", Cartao(Verbos.Outros)); return; }

		var par = new HBoxContainer { Name = "Acoes453", CustomMinimumSize = new Vector2(460, AlturaAcoes453) };
		par.AddThemeConstantOverride("separation", 14);
		_conteudo.AddChild(par);
		var lado = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsStretchRatio = .82f };
		lado.AddThemeConstantOverride("separation", 10);
		par.AddChild(lado);
		_assunto453 = Titulo(Assuntos453[IndiceOutros453], Tema.Texto, 17);
		lado.AddChild(_assunto453);
		_atalhos453 = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
		lado.AddChild(_atalhos453);
		var indice = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		indice.AddThemeConstantOverride("separation", 6);
		_atalhos453.AddChild(indice);

		var leitura = new ScrollContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
		_leitura453 = leitura;
		par.AddChild(leitura);
		var coluna = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		leitura.AddChild(coluna);
		foreach ((string grupo, List<Verbo> itens) in GruposDeVerbos(verbos, Verbos.Outros))
		{
			VBoxContainer corpo = Cartao("", coluna);
			var cartao = corpo.GetParent<PanelContainer>();
			cartao.AddThemeStyleboxOverride("panel", Tema.Caixa(new Color("132135"), new Color("314963"), 10));
			cartao.SetMeta("grupo", grupo);
			cartao.SetMeta("titulo", grupo);
			corpo.AddThemeConstantOverride("separation", 20);
			foreach (Verbo v in itens)
			{
				int aba = Assunto453(v);
				Button b = LinhaDoIndice453(v, grupo);
				Control ficha = FichaDaAcao453(v, grupo);
				corpo.AddChild(ficha);
				_acoes453[v.Nome] = (b, ficha, aba);
			}
		}
		foreach (var a in _acoes453.OrderBy(x => Prioridade453(x.Key))) indice.AddChild(a.Value.Indice);

		SelecionarOutros453(IndiceOutros453);
		coluna.Resized += () => { if (leitura == _leitura453) Callable.From(AlinharFicha453).CallDeferred(); };
		indice.Resized += () =>
		{
			if (leitura == _leitura453 && _acoes453.TryGetValue(_escolha453[IndiceOutros453], out var alvo))
				_atalhos453!.EnsureControlVisible(alvo.Indice);
		};
		leitura.GetVScrollBar().ValueChanged += _ =>
		{
			if (!_ajustando453) Callable.From(() => { if (IsInstanceValid(leitura)) AcompanharLeitura453(leitura); }).CallDeferred();
		};
	}

	// (2026-12-19, o pedido 453) Simbolos de 32 px da lista de acoes. Sem folha extra e sem textura por botao.
	private static Control SimboloAcao453(Verbo v)
	{
		var c = new Control { CustomMinimumSize = new Vector2(32, 32), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
		int ordem = Prioridade453(v.Nome);
		Color tinta = ordem == 1 ? new Color("ffa46e") : ordem == 2 ? OuroAcao453 : AzulAcao453;
		Color fundo = new Color("102035").Lerp(tinta, .10f);
		var caixa = Tema.Caixa(fundo, new Color("37526b"), 2);
		c.Draw += () =>
		{
			void Traco(float x, float y, float xx, float yy) => c.DrawLine(new(x, y), new(xx, yy), tinta, 1.6f, true);
			void Quad(float x, float y, float w, float h) => c.DrawRect(new(x, y, w, h), tinta, false, 1.5f, true);
			void Arco(float raio) => c.DrawArc(new Vector2(16, 16), raio, 0, Mathf.Tau, 32, tinta, 1.6f, true);
			c.DrawStyleBox(caixa, new Rect2(Vector2.Zero, c.Size));
			switch (v.Nome)
			{
				case "Training Session":
					Arco(8); Traco(16, 10, 16, 16); Traco(16, 16, 20, 19); break;
				case "View Session":
					for (int y = 15; y <= 21; y += 6) { Traco(10, y, 16, y - 6); Traco(16, y - 6, 22, y); }
					break;
				case "Study":
					Quad(8, 8, 6, 6); Quad(8, 19, 6, 6); Quad(19, 19, 6, 6);
					Traco(11, 14, 11, 19); Traco(11, 16, 22, 16); Traco(22, 16, 22, 19); break;
				case "Clear Buffs":
					Traco(10, 10, 22, 22); Traco(10, 22, 22, 10); break;
				case "Toggle Knockback":
					Traco(8, 13, 24, 13); Traco(24, 13, 20, 9); Traco(24, 19, 8, 19); Traco(8, 19, 12, 23); break;
				case "Bank: Balance": case "Bank: Deposit All": case "Bank: Withdraw All": case "Fund Earth":
					Arco(8); Traco(13, 12, 19, 12); Traco(19, 12, 13, 20); Traco(13, 20, 19, 20); Traco(13, 16, 19, 16); break;
				case "Minerar":
					Quad(9, 13, 14, 11); Traco(13, 16, 13, 9); Traco(13, 9, 19, 9); Traco(19, 9, 19, 16); break;
				case "Tech Catalog":
					Quad(8, 8, 6, 6); Quad(18, 8, 6, 6); Quad(8, 18, 6, 6); Quad(18, 18, 6, 6); break;
				case VerboDoGuia: case "Jornal Galactico":
					Quad(7, 10, 18, 13); Traco(16, 9, 16, 24); Traco(9, 13, 14, 13); Traco(18, 13, 23, 13);
					Traco(9, 16, 14, 16); Traco(18, 16, 23, 16); break;
				default:
					Arco(7); Traco(16, 6, 16, 12); Traco(16, 20, 16, 26); Traco(6, 16, 12, 16); Traco(20, 16, 26, 16); break;
			}
		};
		return c;
	}

	private Button LinhaDoIndice453(Verbo v, string grupo)
	{
		string titulo = NomeAcao453(v);
		var b = new Button
		{
			ToggleMode = true, FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(0, 52),
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, TooltipText = v.Descricao,
		};
		b.SetMeta("acao453", v.Nome);
		b.AddThemeStyleboxOverride("normal", Tema.Caixa(new Color("1a293e"), new Color("314963"), 0));
		b.AddThemeStyleboxOverride("hover", Tema.Caixa(new Color("22384d"), new Color("55718e"), 0));
		var aceso = Tema.Caixa(new Color("3a3027"), OuroAcao453, 0);
		aceso.BorderWidthLeft = 3;
		b.AddThemeStyleboxOverride("pressed", aceso);
		b.AddThemeStyleboxOverride("hover_pressed", aceso);
		var h = new HBoxContainer { AnchorRight = 1, AnchorBottom = 1, OffsetLeft = 12, OffsetRight = -10 };
		h.AddThemeConstantOverride("separation", 10);
		var textos = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
		textos.AddThemeConstantOverride("separation", 1);
		var rotulo = new Label { Text = titulo, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis };
		rotulo.AddThemeFontSizeOverride("font_size", 14);
		textos.AddChild(rotulo);
		var dica = new Label { Text = titulo == v.Nome ? grupo : v.Nome, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis };
		dica.AddThemeColorOverride("font_color", new Color("afc3dc"));
		dica.AddThemeFontSizeOverride("font_size", 11);
		textos.AddChild(dica);
		h.AddChild(SimboloAcao453(v));
		h.AddChild(textos);
		var seta = new Label { Text = "›", VerticalAlignment = VerticalAlignment.Center };
		seta.AddThemeColorOverride("font_color", AzulAcao453);
		seta.AddThemeFontSizeOverride("font_size", 20);
		h.AddChild(seta);
		IgnorarMouse(h);
		b.AddChild(h);
		b.Pressed += () => MarcarAcao453(v.Nome, true);
		return b;
	}

	private Control FichaDaAcao453(Verbo v, string grupo)
	{
		var ficha = new VBoxContainer { CustomMinimumSize = new Vector2(0, AlturaAcoes453 - 20) };
		ficha.SetMeta("ficha453", v.Nome);
		ficha.AddThemeConstantOverride("separation", 12);
		var t = Tema.Rotulo(grupo);
		t.AddThemeColorOverride("font_color", AzulAcao453);
		ficha.AddChild(t);
		ficha.AddChild(Titulo(NomeAcao453(v), Tema.Texto, 21));
		Label descricao = Nota(v.Descricao, ficha);
		descricao.AddThemeFontSizeOverride("font_size", 14);
		descricao.AddThemeColorOverride("font_color", new Color("cfdfed"));
		if (Assunto453(v) == 2 && GameClient.Instance is { } cli)
		{
			var zeni = Linha("Zeni", "", OuroAcao453, ficha).GetChild<Label>(1);
			var rec = Linha("Recursos", "", AzulAcao453, ficha).GetChild<Label>(1);
			void Valores() { zeni.Text = $"{cli.Zeni:N0}"; rec.Text = $"{cli.Recursos:N0}"; }
			Valores();
			Viva(Valores);
		}
		ficha.AddChild(new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
		Button executar = BotaoDe(v);
		executar.CustomMinimumSize = new Vector2(0, 37);
		executar.Alignment = HorizontalAlignment.Center;
		executar.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
		executar.FocusMode = Control.FocusModeEnum.None;
		executar.AddThemeConstantOverride("outline_size", 0);
		executar.AddThemeFontSizeOverride("font_size", 14);
		executar.AddThemeStyleboxOverride("normal", Tema.Caixa(OuroAcao453, new Color("ffcf78"), 7));
		executar.AddThemeStyleboxOverride("hover", Tema.Caixa(new Color("ffd477"), new Color("ffdc98"), 7));
		executar.AddThemeStyleboxOverride("pressed", Tema.Caixa(new Color("e9a846"), OuroAcao453, 7));
		executar.AddThemeStyleboxOverride("disabled", Tema.Caixa(new Color("1a293b"), new Color("30445c"), 7));
		foreach (string estado in new[] { "font_color", "font_hover_color", "font_pressed_color" })
			executar.AddThemeColorOverride(estado, new Color("231807"));
		ficha.AddChild(executar);
		return ficha;
	}
}
