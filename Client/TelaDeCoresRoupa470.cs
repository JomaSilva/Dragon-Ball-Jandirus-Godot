using Godot;
using Jandirus.Core.Appearance;
using Jandirus.Core.Races;
using Jandirus.Core.World;

namespace Jandirus.Client;

// (2026-12-20, o pedido 470) Na criacao o destino e a ficha em preparo. No menu P o servidor recebe uma unica peca.
// O boneco de prova usa uma copia em ambos os casos. Cancelar nunca chama o destino.
internal partial class TelaDeCoresRoupa470 : CanvasLayer
{
	private static TelaDeCoresRoupa470? _jogo, _ativa;
	internal static TelaDeCoresRoupa470? Instancia => _ativa ?? _jogo;
	internal static bool Aberta => _ativa != null;
	private ColorRect _fundo = null!;
	private PanelContainer _painel = null!;
	private CharacterVisual _previa = null!;
	private HBoxContainer _abas = null!;
	private GridContainer _grade = null!;
	private Label _nome = null!, _dica = null!, _semCores = null!;
	private Button _passo = null!, _salvar = null!, _restaurar = null!;
	private readonly Button[] _pecas = new Button[Appearance.MaxRoupa];
	private readonly PanelContainer[] _cartoes = new PanelContainer[8];
	private readonly ColorRect[] _originais = new ColorRect[8];
	private readonly Label[] _codigos = new Label[8];
	private readonly ColorPickerButton[] _cores = new ColorPickerButton[8];
	private readonly Button[] _voltar = new Button[8];
	private static readonly Facing[] Rumos = [Facing.South, Facing.East, Facing.North, Facing.West];
	private Appearance _copia = null!;
	private PecaDeRoupa[] _antes = [];
	private string _raca = "", _genero = "";
	private int _slot, _id, _rumo;
	private bool _mudando, _andar;
	private Action<PecaDeRoupa>? _aplicar;
	private PecaDeRoupa Atual => _copia.Roupa[_slot];
	private bool Mudou => Atual != _antes[_slot];

	public override void _Ready()
	{
		if (GetParent() is not CreationScreen) _jogo = this;
		Layer = 9;
		SetProcess(false);
		SetProcessInput(false);
	}

	internal void Abrir()
	{
		if (Aberta || GameClient.Instance is not { Connected: true } cli) return;
		if (World.Instancia?.MinhaRoupa470() is not { } eu)
		{
			Chat.Sistema("Só é possível pintar as peças que você veste no seu próprio corpo.");
			return;
		}
		if (eu.Ap.Roupa.Count == 0)
		{
			Chat.Sistema("Vista uma peça para personalizar suas cores.");
			return;
		}
		MenuJogo.Instancia?.Fechar();
		_id = cli.LocalId;
		var ficha = eu.Ap;
		if (FormasDeFrost.EhFrost(eu.Raca))
		{
			var forma = Jandirus.Core.Forms.Catalogo.PorRede(cli.Atributos.FormaAtual);
			int degrau = Jandirus.Core.Forms.Catalogo.DegrauDoFrost(forma);
			int i = FormasDeFrost.SlotDoDegrau(degrau, ficha.FormasDeFrost.Count);
			if (i > 0) ficha = TelaDeCoresFrost466.ParaPrevia(ficha, i);
		}
		Editar(ficha, eu.Raca, eu.Genero, 0, null);
	}

	internal void AbrirNaCriacao(Appearance ficha, string raca, string genero, int slot, Action<PecaDeRoupa> aplicar)
	{
		if (!Aberta) Editar(ficha, raca, genero, slot, aplicar);
	}

	private void Editar(Appearance ficha, string raca, string genero, int slot, Action<PecaDeRoupa>? aplicar)
	{
		if ((uint)slot >= ficha.Roupa.Count || ficha.Roupa.Count > _pecas.Length) return;
		if (_fundo == null) Montar();
		_copia = ficha.Copiar();
		TelaDeCoresCorpo481.CrescerNaPrevia(_copia);
		_antes = [.. ficha.Roupa];
		_raca = raca;
		_genero = genero;
		_aplicar = aplicar;
		_ativa = this;
		_rumo = 0;
		_andar = false;
		_passo.SetPressedNoSignal(false);
		_salvar.Text = aplicar == null ? "Salvar cores" : "Aplicar cores";
		_abas.Visible = aplicar == null && _antes.Length > 1;
		for (int i = 0; i < _pecas.Length; i++)
		{
			_pecas[i].Visible = i < _antes.Length;
			if (i < _antes.Length) _pecas[i].TooltipText = Nome(_antes[i]);
		}
		_fundo.Visible = true;
		Escolher(slot);
		SetProcessInput(true);
		SetProcess(true);
		if (_abas.Visible) _pecas[slot].GrabFocus();
		else _passo.GrabFocus();
	}

	private static string Nome(PecaDeRoupa p) => VisualCatalog.NomeDoArquivo(p.Caminho).Replace('_', ' ');

	private static Label Texto(string s, int tamanho, Color tinta)
	{
		var l = new Label { Text = s };
		l.AddThemeFontSizeOverride("font_size", tamanho);
		l.AddThemeColorOverride("font_color", tinta);
		return l;
	}

	private static Button Botao(Control pai, string id, string rotulo, Action aoClicar)
	{
		var b = new Button
		{
			Name = id, Text = rotulo, CustomMinimumSize = new Vector2(0, 34), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
		};
		b.Pressed += aoClicar;
		pai.AddChild(b);
		return b;
	}

	private void Montar()
	{
		_fundo = new ColorRect
		{
			AnchorRight = 1, AnchorBottom = 1, Color = new Color("080d19bb"), Visible = false, MouseFilter = Control.MouseFilterEnum.Stop
		};
		Tema.Aplicar(_fundo);
		AddChild(_fundo);
		_painel = new PanelContainer();
		_painel.AddThemeStyleboxOverride("panel", Tema.Caixa(Tema.PainelApagado, Tema.Borda, 18));
		_fundo.AddChild(_painel);
		_fundo.Resized += Ajustar;
		_painel.MinimumSizeChanged += Ajustar;
		var pilha = new VBoxContainer();
		pilha.AddThemeConstantOverride("separation", 12);
		_painel.AddChild(pilha);

		var topo = new HBoxContainer();
		topo.AddThemeConstantOverride("separation", 18);
		pilha.AddChild(topo);
		var titulo = Texto("Cores das roupas", 22, Tema.Destaque);
		titulo.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
		topo.AddChild(titulo);
		_dica = Texto("", 14, Tema.TextoFraco);
		_dica.VerticalAlignment = VerticalAlignment.Center;
		topo.AddChild(_dica);

		_abas = new HBoxContainer();
		_abas.AddThemeConstantOverride("separation", 6);
		pilha.AddChild(_abas);
		var grupo = new ButtonGroup();
		for (int i = 0; i < _pecas.Length; i++)
		{
			int slot = i;
			var aba = Botao(_abas, "Peca" + i, $"Peça {i + 1}", () => Escolher(slot));
			aba.ToggleMode = true;
			aba.ButtonGroup = grupo;
			_pecas[i] = aba;
		}

		var linha = new HBoxContainer();
		linha.AddThemeConstantOverride("separation", 14);
		pilha.AddChild(linha);
		var caixa = new PanelContainer { CustomMinimumSize = new Vector2(274, 336) };
		caixa.AddThemeStyleboxOverride("panel", Tema.Caixa(new Color("242e43"), new Color("405377"), 12));
		linha.AddChild(caixa);
		var coluna = new VBoxContainer();
		caixa.AddChild(coluna);
		_nome = Texto("", 15, Tema.Texto);
		_nome.HorizontalAlignment = HorizontalAlignment.Center;
		_nome.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		coluna.AddChild(_nome);
		var palco = new Control { ClipContents = true, SizeFlagsVertical = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 232) };
		coluna.AddChild(palco);
		_previa = new CharacterVisual { Name = "Previa470", Scale = new Vector2(6, 6) };
		palco.AddChild(_previa);
		palco.Resized += () => _previa.Position = (palco.Size * .5f).Round();
		var giro = new HBoxContainer();
		coluna.AddChild(giro);
		Botao(giro, "Esquerda", "◀", () => Girar(-1));
		_passo = Botao(giro, "Andar", "Andar", () => { _andar = !_andar; Girar(0); });
		_passo.ToggleMode = true;
		_passo.CustomMinimumSize = new Vector2(92, 34);
		Botao(giro, "Direita", "▶", () => Girar(1));

		_grade = new GridContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
		_grade.AddThemeConstantOverride("h_separation", 10);
		_grade.AddThemeConstantOverride("v_separation", 8);
		linha.AddChild(_grade);
		for (int i = 0; i < _cores.Length; i++) Canal(i);
		_semCores = Texto("Esta peça usa as cores originais.", 14, Tema.TextoFraco);
		_grade.AddChild(_semCores);

		var rodape = new HBoxContainer();
		rodape.AddThemeConstantOverride("separation", 12);
		pilha.AddChild(rodape);
		_restaurar = Botao(rodape, "Restaurar", "Restaurar peça", () =>
		{
			if (_ativa == this) Trocar(new PecaDeRoupa(Atual.Caminho));
		});
		rodape.AddChild(new Control { CustomMinimumSize = new Vector2(54, 0) });
		Botao(rodape, "Cancelar", "Cancelar (Esc)", Fechar);
		_salvar = Botao(rodape, "Salvar", "Salvar cores", Salvar);
		_salvar.AddThemeColorOverride("font_color", Tema.Destaque);
	}

	private void Canal(int i)
	{
		var cartao = new PanelContainer { CustomMinimumSize = new Vector2(252, 72), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		_cartoes[i] = cartao;
		cartao.AddThemeStyleboxOverride("panel", Tema.Caixa(Tema.PainelClaro, Tema.Borda, 8));
		_grade.AddChild(cartao);
		var coluna = new VBoxContainer();
		cartao.AddChild(coluna);
		var topo = new HBoxContainer();
		coluna.AddChild(topo);
		var rotulo = Texto($"Cor {i + 1}", 14, Tema.Texto);
		rotulo.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
		topo.AddChild(rotulo);
		_codigos[i] = Texto("", 14, Tema.TextoFraco);
		_codigos[i].AutoTranslateMode = Node.AutoTranslateModeEnum.Disabled;
		topo.AddChild(_codigos[i]);
		var linha = new HBoxContainer();
		linha.AddThemeConstantOverride("separation", 9);
		coluna.AddChild(linha);
		_originais[i] = new ColorRect { CustomMinimumSize = new Vector2(33, 31), TooltipText = "Cor original" };
		linha.AddChild(_originais[i]);
		_cores[i] = new ColorPickerButton
		{
			Name = "Cor" + i, EditAlpha = false, CustomMinimumSize = new Vector2(88, 31), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
		};
		linha.AddChild(_cores[i]);
		var volta = _voltar[i] = Botao(linha, "Voltar" + i, "↺", () => Pintar(i, null));
		volta.TooltipText = "Restaurar cor original";
		volta.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
		volta.CustomMinimumSize = new Vector2(36, 31);
		_cores[i].ColorChanged += cor =>
		{
			if (_mudando || _ativa != this || !_cartoes[i].Visible) return;
			var rgb = new Rgb((byte)cor.R8, (byte)cor.G8, (byte)cor.B8);
			Pintar(i, rgb.Equals(PaletaRoupa470.Padrao(Atual.Caminho, i)) ? null : rgb);
		};
	}

	private void Ajustar()
	{
		if (!_fundo.Visible) return;
		Vector2 min = _painel.GetCombinedMinimumSize();
		if (min.X <= 0 || min.Y <= 0 || _fundo.Size.X <= 12 || _fundo.Size.Y <= 12) return;
		float k = Mathf.Min(1, Mathf.Min((_fundo.Size.X - 12) / min.X, (_fundo.Size.Y - 12) / min.Y));
		_painel.Size = min;
		_painel.Scale = Vector2.One * k;
		_painel.Position = ((_fundo.Size - min * k) / 2).Round();
	}

	private void Escolher(int slot)
	{
		if (_ativa != this || (uint)slot >= _antes.Length) return;
		_slot = slot;
		for (int i = 0; i < _pecas.Length; i++) _pecas[i].SetPressedNoSignal(i == slot);
		_nome.Text = Nome(Atual);
		int n = PaletaRoupa470.Canais(Atual.Caminho);
		_semCores.Visible = n == 0;
		_grade.Columns = n < 4 ? 1 : 2;
		for (int i = 0; i < _cartoes.Length; i++) _cartoes[i].Visible = i < n;
		Atualizar();
	}

	private void Pintar(int i, Rgb? cor)
	{
		if (_ativa == this && _cartoes[i].Visible) Trocar(Atual.Pintar470(i, cor));
	}

	private void Trocar(PecaDeRoupa peca)
	{
		_copia.Roupa[_slot] = peca;
		Atualizar();
	}

	private void Girar(int passo)
	{
		_rumo = (_rumo + passo + Rumos.Length) % Rumos.Length;
		_previa.SetMotion(Rumos[_rumo], _andar);
	}

	private void Atualizar()
	{
		var p = Atual;
		int n = PaletaRoupa470.Canais(p.Caminho);
		_mudando = true;
		for (int i = 0; i < n; i++)
		{
			Rgb original = PaletaRoupa470.Padrao(p.Caminho, i);
			Rgb? tinta = p.Cor470(i) ?? p.Cor;
			string hex = (tinta ?? original).ToString();
			_originais[i].Color = new Color(original.ToString());
			_codigos[i].Text = hex;
			var cor = new Color(hex);
			Color anterior = _cores[i].Color;
			if (anterior.R8 != cor.R8 || anterior.G8 != cor.G8 || anterior.B8 != cor.B8) _cores[i].Color = cor;
			_voltar[i].Disabled = tinta == null;
		}
		_mudando = false;
		bool mudou = Mudou;
		for (int i = 0; i < _antes.Length; i++) _pecas[i].Disabled = mudou && _slot != i;
		_dica.Text = p.Cor != null ? "A primeira edição substitui a tinta única."
			: mudou && _abas.Visible ? "Salve ou cancele para trocar de peça."
			: "Partes da mesma cor mudam juntas.";
		_salvar.Disabled = !mudou;
		_restaurar.Disabled = p != new PecaDeRoupa(p.Caminho);
		if (VistosDeGente.Catalogo is { } cat)
		{
			_previa.Vestir(cat, _copia, _raca, _genero);
			Girar(0);
		}
		Ajustar();
	}

	internal CharacterVisual PreviaDeTeste => _previa;

	private bool EmUso() => GameClient.Instance is { Connected: true } cli && cli.LocalId == _id
		&& World.Instancia?.MinhaRoupa470() is { } eu && eu.Raca == _raca && eu.Ap.Roupa.SequenceEqual(_antes);

	private void Salvar()
	{
		if (_ativa != this || !Mudou) return;
		if (_aplicar is { } aplicar) aplicar(Atual);
		else if (EmUso()) GameClient.Instance!.SendRoupa470(_slot, _antes[_slot], Atual);
		else Chat.Sistema("A peça ou as cores mudaram. Reabra o painel de roupas.");
		Fechar();
	}

	internal void Fechar()
	{
		if (_ativa != this) return;
		_ativa = null;
		_aplicar = null;
		foreach (var c in _cores)
			if (IsInstanceValid(c) && c.GetPopup().Visible) c.GetPopup().Hide();
		_fundo.Visible = false;
		SetProcess(false);
		SetProcessInput(false);
		_copia = null!;
		_antes = [];
	}

	public override void _Process(double delta)
	{
		if (_aplicar != null)
		{
			if (GetParent() is not CreationScreen { Visible: true }) Fechar();
			return;
		}
		if (!EmUso()) Fechar();
	}

	public override void _Input(InputEvent evento)
	{
		if (_ativa != this || evento is not InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape }) return;
		if (_cores.Any(c => c.GetPopup().Visible)) return;
		GetViewport().SetInputAsHandled();
		Fechar();
	}

	public override void _ExitTree()
	{
		if (_ativa == this) _ativa = null;
		if (_jogo == this) _jogo = null;
	}
}
