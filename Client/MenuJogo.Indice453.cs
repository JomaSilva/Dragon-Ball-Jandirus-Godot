using Godot;
using Jandirus.Core.Lingua;
using Jandirus.Core.Skills;

namespace Jandirus.Client;

// (2026-12-19, o pedido 453) O indice organiza as paginas que a ficha permite. Nao cria permissoes nem uma segunda ficha.
public partial class MenuJogo
{
	private static readonly string[] Grupos453 = ["Personagem", "Habilidades", "Pessoas", "Mundo", "Ações", "Admin", "Guia"];
	private static readonly string[] Inicio453 = ["Stats", "Skills", "People", "World", Verbos.Outros, Verbos.Admin, AbaDoGuia];
	private static readonly string[] Administrar453 = ["Jogadores", "Contas", "Mundo", "Eventos", "Servidor", "Perigo"];
	private static readonly string[] Acoes453 = ["Treino", "Combate", "Economia", "Serviços"];
	private static readonly string[] Guias453 = ["Índice", "Primeiros passos", "Combate", "Universo"];
	private static readonly Color Dourado453 = new("ffbf58"), Gelo453 = new("76dcff"), Linha453 = new("30475e");
	private static readonly Color Texto453 = new("c3d5e8"), Azul453 = new("132135"), Fundo453 = new("0d192a");
	private readonly Dictionary<int, Button> _grupos453 = [];
	private readonly List<(Button Botao, int Grupo, string Aba, int Sub)> _paginas453 = [];
	private VBoxContainer _coluna453 = null!;
	private ScrollContainer _indice453 = null!, _sub453 = null!;
	private Label _saldo453 = null!, _local453 = null!, _pontos453 = null!, _legenda453 = null!;
	private PanelContainer _perfil453 = null!;
	private Button _recolher453 = null!;
	private bool _compacto453, _recolhido453;
	private static readonly string[] Secoes453 = ["", "comecar", "luta", "espaco"];

	private static int Grupo453(string aba) => aba switch
	{
		"Skills" or "Learning" or "Passivas" or "Ki" => 1,
		"People" or AbaDeAlunos or AbaDeMestre or AbaDosAliados or "Cargos" => 2,
		"World" or "Tech" or "Sense" or "Nav" => 3,
		Verbos.Outros => 4, Verbos.Admin => 5, AbaDoGuia => 6, _ => 0
	};

	private static string Nome453(string aba) => aba switch
	{
		"Stats" => "Resumo", "Equip" => "Equipamento", "Body" => "Corpo", "Forms" => "Formas", "Skills" => "Técnicas",
		"Learning" => "Aprender", "People" => "Conhecidos", AbaDosAliados => "Aliados", "World" => "Planeta", Verbos.Outros => "Ações", _ => aba
	};

	private static Theme Estilo453()
	{
		var t = (Theme)Tema.Atual.Duplicate();
		foreach (string estado in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled" })
		{
			bool ligado = estado is "pressed" or "hover_pressed";
			Color cor = new(estado switch { "normal" => "203652", "hover" => "2a4d69", "disabled" => "162436", _ => "21475b" });
			var caixa = Tema.Caixa(cor, ligado ? Gelo453 : estado == "hover" ? new Color("5990ab") : new Color("3b5570"), 6);
			t.SetStylebox(estado, "Button", caixa);
			t.SetStylebox(estado, "OptionButton", caixa);
			t.SetColor(estado == "normal" ? "font_color" : $"font_{estado}_color", "Button",
				ligado ? Gelo453 : estado == "disabled" ? new Color("93a5ba") : new Color("e4f4ff"));
		}
		t.SetConstant("outline_size", "Button", 0);
		t.SetConstant("outline_size", "OptionButton", 0);
		t.SetStylebox("normal", "LineEdit", Tema.Caixa(new Color("091523"), Linha453, 8));
		t.SetStylebox("focus", "LineEdit", Tema.Caixa(new Color("0b1d31"), Gelo453, 8));
		return t;
	}

	private static Label Letra453(string texto, int tamanho, Color cor)
	{
		var l = new Label { Text = texto, MouseFilter = Control.MouseFilterEnum.Ignore };
		l.AddThemeFontSizeOverride("font_size", tamanho);
		l.AddThemeColorOverride("font_color", cor);
		return l;
	}

	private static PanelContainer Base453(Control pai, Color fundo, int margem)
	{
		var p = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		p.AddThemeStyleboxOverride("panel", Tema.Caixa(fundo, Linha453, margem));
		pai.AddChild(p);
		return p;
	}

	private void Identidade453(HBoxContainer topo)
	{
		_perfil453 = Base453(topo, new Color("234763"), 0);
		_perfil453.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
		_perfil453.CustomMinimumSize = new Vector2(48, 40);
		_perfil453.ClipContents = true;
		var janela = new Control();
		_perfil453.AddChild(janela);
		var rosto = new RostoNoPainel { Scale = new Vector2(.46f, .46f), TextureFilter = Control.TextureFilterEnum.Nearest };
		janela.AddChild(rosto);
		rosto.VisibilityChanged += () => rosto.SetProcess(rosto.IsVisibleInTree());
		rosto.SetProcess(rosto.IsVisibleInTree());
		var dados = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		dados.AddThemeConstantOverride("separation", 0);
		topo.AddChild(dados);
		_titulo = Letra453("", 17, new Color("f4f9ff"));
		dados.AddChild(_titulo);
		_local453 = Letra453("", 11, Texto453);
		_local453.ClipText = true;
		dados.AddChild(_local453);
		_pontos453 = Letra453("", 13, Dourado453);
		_saldo453 = Letra453("", 13, new Color("deedff"));
		topo.AddChild(_pontos453);
		topo.AddChild(_saldo453);
	}

	private static string Lugar453(string onde) => onde == "Earth" ? Idioma.T("Terra") : Idioma.T(onde);

	private void Cabecalho453()
	{
		var c = GameClient.Instance;
		string raca = Jandirus.Core.Races.NomeDaRaca.Bonito(_atributos.Raca ?? "");
		_local453.Text = Idioma.T(raca == "Saiyan" ? "Saiyajin" : raca) + "   ·   " + Lugar453(c?.NomeDoLugar ?? "");
		_pontos453.Text = $"{Idioma.T("Marcos")}  {c?.MarcosLivres ?? 0:N0}";
		_saldo453.Text = $"{ZeniDaStats(c)} Zeni";
	}

	private VBoxContainer Dividir453(VBoxContainer coluna)
	{
		var miolo = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
		miolo.AddThemeConstantOverride("separation", 12);
		coluna.AddChild(miolo);
		var lado = Base453(miolo, Fundo453, 7);
		lado.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
		_indice453 = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
		lado.AddChild(_indice453);
		_coluna453 = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
		_coluna453.AddThemeConstantOverride("separation", 6);
		_indice453.AddChild(_coluna453);
		_legenda453 = Letra453("  MENU    P", 12, new Color("91acca"));
		_coluna453.AddChild(_legenda453);
		foreach (int i in Enumerable.Range(0, Grupos453.Length))
		{
			if (i == 5) _coluna453.AddChild(new HSeparator());
			int g = i;
			var b = Tecla453(Grupos453[g], true, false);
			b.SetMeta("grupo453", g);
			b.Pressed += () => Navegar453(Inicio453[g], 0);
			b.Draw += () => Simbolo453(b, g);
			_coluna453.AddChild(b);
			_grupos453[g] = b;
		}
		_coluna453.AddChild(new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
		_recolher453 = Tecla453("Recolher", true, false);
		_recolher453.ToggleMode = false;
		_recolher453.Draw += () => Simbolo453(_recolher453, 7);
		_recolher453.Pressed += () => { _recolhido453 = !_recolhido453; Largura453(); };
		_coluna453.AddChild(_recolher453);
		var conteudo = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		conteudo.AddThemeConstantOverride("separation", 7);
		miolo.AddChild(conteudo);
		_sub453 = new ScrollContainer
		{
			VerticalScrollMode = ScrollContainer.ScrollMode.Disabled, HorizontalScrollMode = ScrollContainer.ScrollMode.Auto,
			CustomMinimumSize = new Vector2(0, 40)
		};
		conteudo.AddChild(_sub453);
		_barraAbas = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		_barraAbas.AddThemeConstantOverride("separation", 4);
		_sub453.AddChild(_barraAbas);
		_painel.Resized += Largura453;
		Largura453();
		return conteudo;
	}

	private void Largura453()
	{
		float w = _painel.Size.X;
		bool estreito = w < 875;
		_compacto453 = estreito || _recolhido453;
		_indice453.CustomMinimumSize = new Vector2(_compacto453 ? 46 : 142, 0);
		_legenda453.Visible = !_compacto453;
		_recolher453.Visible = !estreito;
		_recolher453.Text = _compacto453 ? "" : Idioma.T("Recolher");
		_recolher453.TooltipText = Idioma.T(_compacto453 ? "Expandir menu" : "Recolher");
		_saldo453.Visible = w >= 790;
		_pontos453.Visible = w >= 690;
		_perfil453.Visible = w >= 575;
		_busca.CustomMinimumSize = new Vector2(w < 730 ? 158 : 244, 0);
		_busca.PlaceholderText = w < 730 ? "Buscar no menu" : "Buscar em todo o menu";
		foreach (var (i, b) in _grupos453)
		{
			b.Text = _compacto453 ? "" : Idioma.T(Grupos453[i]);
			b.TooltipText = Idioma.T(Grupos453[i]);
		}
	}

	internal void ConferirCache453() => Redesenhar();

	private static Button Tecla453(string nome, bool lado = false, bool risco = false)
	{
		var b = new Button
		{
			Text = Idioma.T(nome), ToggleMode = true, FocusMode = Control.FocusModeEnum.None,
			CustomMinimumSize = new Vector2(0, lado ? 40 : 34), ClipText = lado,
			Alignment = lado ? HorizontalAlignment.Left : HorizontalAlignment.Center
		};
		b.AddThemeFontSizeOverride("font_size", 13);
		var cor = risco ? new Color("ff988f") : lado ? Dourado453 : Gelo453;
		foreach (string k in new[] { "normal", "hover", "pressed", "hover_pressed" })
		{
			bool ativo = k is "pressed" or "hover_pressed";
			var fundo = ativo ? new Color(risco ? "452331" : lado ? "362b23" : "163448") : k == "hover" ? new Color("1c334a") : Fundo453;
			var cx = Tema.Caixa(fundo, ativo ? cor : fundo, 5);
			cx.SetBorderWidthAll(0);
			if (lado) { cx.BorderWidthLeft = ativo ? 3 : 0; cx.ContentMarginLeft = 35; }
			else { cx.BorderWidthBottom = ativo ? 2 : 0; cx.ContentMarginLeft = cx.ContentMarginRight = 12; }
			b.AddThemeStyleboxOverride(k, cx);
			b.AddThemeColorOverride(k == "normal" ? "font_color" : $"font_{k}_color", ativo || risco ? cor : Texto453);
		}
		return b;
	}

	private static void Simbolo453(Button b, int i)
	{
		var c = b.ButtonPressed ? Dourado453 : Texto453;
		var o = new Vector2(11, b.Size.Y / 2 - 9);
		void L(params int[] p)
		{
			for (int a = 2; a < p.Length; a += 2)
				b.DrawLine(o + new Vector2(p[a - 2], p[a - 1]), o + new Vector2(p[a], p[a + 1]), c, 1.45f, true);
		}
		void O(int x, int y, int r) => b.DrawArc(o + new Vector2(x, y), r, 0, Mathf.Tau, 20, c, 1.4f, true);
		switch (i)
		{
			case 0: O(9,5,4); L(2,17,3,13,6,11,12,11,15,13,16,17,2,17); break;
			case 1: L(11,1,2,11,8,11,7,18,17,7,10,7,11,1); break;
			case 2: O(6,6,3); O(13,6,3); L(0,16,1,13,4,11,9,11,12,14,12,16); L(12,11,15,11,18,14,18,16); break;
			case 3: O(9,9,7); L(5,8,0,13,0,15,4,15,13,10,18,5,18,3,14,4); break;
			case 4: foreach (int x in new[] { 1,11 }) foreach (int y in new[] { 1,11 }) L(x,y,x+6,y,x+6,y+6,x,y+6,x,y); break;
			case 5: L(9,1,17,4,16,12,13,15,9,18,5,15,2,12,1,4,9,1); L(5,9,8,12,13,6); break;
			case 6: L(9,4,4,2,1,2,1,15,5,15,9,17,13,15,17,15,17,2,14,2,9,4,9,17); break;
			case 7: L(1,2,17,2,17,16,1,16,1,2); L(6,2,6,16); L(13,6,10,9,13,12); break;
		}
	}

	private void Opcoes453(List<string> abas)
	{
		foreach (Node n in _barraAbas.GetChildren()) { _barraAbas.RemoveChild(n); n.QueueFree(); }
		_botoes.Clear();
		_paginas453.Clear();
		_grupos453[5].Visible = abas.Contains(Verbos.Admin);
		void Pagina(string aba, string texto, int sub = 0)
		{
			int grupo = Grupo453(aba);
			var b = Tecla453(texto, risco: grupo == 5 && sub == 5);
			b.Pressed += () => Navegar453(aba, sub);
			b.SetMeta("destino453", aba);
			b.SetMeta("sub453", sub);
			_barraAbas.AddChild(b);
			_paginas453.Add((b, grupo, aba, sub));
			if (sub == 0) _botoes[aba] = b;
		}
		foreach (string a in abas.Where(a => Grupo453(a) == 0)) Pagina(a, Nome453(a));
		foreach (string a in new[] { "Skills", "Learning", "Passivas", "Ki" }) if (abas.Contains(a)) Pagina(a, Nome453(a));
		foreach (string a in abas.Where(a => Grupo453(a) == 2)) Pagina(a, Nome453(a));
		Pagina("World", "Planeta");
		Pagina("World", "Universo vivo", 1);
		foreach (string a in abas.Where(a => Grupo453(a) == 3 && a != "World")) Pagina(a, Nome453(a));
		for (int i = 0; i < Acoes453.Length; i++) Pagina(Verbos.Outros, Acoes453[i], i);
		if (abas.Contains(Verbos.Admin))
			for (int i = 0; i < Administrar453.Length; i++) Pagina(Verbos.Admin, Administrar453[i], i);
		for (int i = 0; i < Guias453.Length; i++) Pagina(AbaDoGuia, Guias453[i], i);
		_botoes[AbaDoGuia] = _grupos453[6];
		_botoes[Verbos.Outros] = _grupos453[4];
		if (abas.Contains(Verbos.Admin)) _botoes[Verbos.Admin] = _grupos453[5];
		Largura453();
	}

	private void Realcar453()
	{
		int g = Grupo453(_aba);
		int atual = _aba switch
		{
			"World" when _aberto412 => 1, Verbos.Admin => IndiceAdmin453, Verbos.Outros => IndiceOutros453,
			AbaDoGuia => Math.Max(0, Array.IndexOf(Secoes453, _secaoDoGuia)), _ => 0
		};
		foreach (var (i, b) in _grupos453) b.SetPressedNoSignal(g == i);
		foreach (var (b, grupo, aba, sub) in _paginas453)
		{
			if (b.Visible != (g == grupo)) b.Visible = g == grupo;
			b.SetPressedNoSignal(_aba == aba && atual == sub);
		}
	}

	private void Navegar453(string aba, int indice)
	{
		if (!Abas().Contains(aba)) return;
		bool busca = _busca.Text.Length > 0;
		_busca.Clear();
		_busca.ReleaseFocus();
		if (aba == AbaDoGuia)
		{
			_secaoDoGuia = Secoes453[indice];
			AbrirNoGuia(_secaoDoGuia);
			_rolagemDaPagina.ScrollVertical = 0;
			return;
		}
		if (_aba != aba || busca) FecharArvore();
		_aba = aba;
		_rolagemDaPagina.ScrollVertical = 0;
		_rolagemDaPagina.ScrollHorizontal = 0;
		_sub453.ScrollHorizontal = 0;
		if (aba == "World" && _aberto412 != (indice == 1))
		{
			_aberto412 = indice == 1;
			_pagina412 = 0;
			_editor412 = -1;
			_assinaturas.Remove("World");
			if (_aberto412 && GameClient.Instance is { } c)
			{
				c.Ofertas412 = null;
				c.SendVerbo("mundo412", "crise");
			}
		}
		Redesenhar();
		if (aba == Verbos.Admin) SelecionarAdmin453(indice);
		if (aba == Verbos.Outros) SelecionarOutros453(indice);
		Realcar453();
		if (_paginas453.FirstOrDefault(x => x.Aba == aba && x.Sub == indice).Botao is { } ativo)
			Callable.From(() => { if (IsInstanceValid(ativo) && ativo.IsVisibleInTree()) _sub453.EnsureControlVisible(ativo); }).CallDeferred();
	}

	private int BuscarDestino453(string termo)
	{
		string t = RastroDoSense.Normalizar(termo);
		if (t.Length < 2) return 0;
		var correspondencias = new List<(string Titulo, string Aba, int Sub)>();
		foreach (var (_, grupo, aba, sub) in _paginas453)
		{
			string item = grupo switch
			{
				4 => Acoes453[sub], 5 => Administrar453[sub], 6 => Guias453[sub],
				3 when sub == 1 => "Universo vivo", _ => Nome453(aba)
			};
			string chave = sub == 0 ? aba : "";
			if (sub == 0 && aba == Inicio453[grupo]) chave += " " + Grupos453[grupo] + " " + Idioma.T(Grupos453[grupo]);
			if (aba == "World" && sub == 1) chave += "Living World";
			if (RastroDoSense.Normalizar(item + " " + Idioma.T(item) + " " + chave).Contains(t))
				correspondencias.Add((Idioma.T(Grupos453[grupo]) + "   ›   " + Idioma.T(item), aba, sub));
		}
		if (correspondencias.Count == 0) return 0;
		var caixa = Colunas();
		foreach (var (titulo, aba, sub) in correspondencias)
		{
			var b = new Button { Text = titulo, Alignment = HorizontalAlignment.Left, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
			b.Pressed += () => Navegar453(aba, sub);
			caixa.AddChild(b);
		}
		return correspondencias.Count;
	}

	// O robo percorre o mesmo caminho que o jogador, primeiro o grupo e depois a subaba.
	internal Button? DestinoDeTeste453(string aba)
	{
		aba = _botoes.Keys.FirstOrDefault(k => k.Equals(aba, StringComparison.OrdinalIgnoreCase)) ?? aba;
		if (!_botoes.TryGetValue(aba, out Button? b)) return null;
		if (!b.IsVisibleInTree())
		{
			var pai = _grupos453[Grupo453(aba)];
			if (!pai.IsVisibleInTree()) return null;
			pai.EmitSignal(BaseButton.SignalName.Pressed);
		}
		return b.IsVisibleInTree() && !b.Disabled ? b : null;
	}

}
