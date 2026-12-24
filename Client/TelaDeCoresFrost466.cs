using Godot;
using Jandirus.Core.Appearance;
using Jandirus.Core.Races;
using Jandirus.Core.World;

namespace Jandirus.Client;

// (2026-12-20, o pedido 466) Um rascunho por abertura. Dois degraus podem vestir a mesma folha com cores diferentes.
internal partial class TelaDeCoresFrost466 : CanvasLayer
{
	private static TelaDeCoresFrost466? _jogo, _ativa;
	internal static TelaDeCoresFrost466? Instancia => _ativa ?? _jogo;
	internal static bool Aberta => _ativa != null;
	private ColorRect _fundo = null!;
	private PanelContainer _painel = null!;
	private CharacterVisual _previa = null!;
	private GridContainer _abas = null!, _grade = null!;
	private Label _nome = null!, _semCanais = null!;
	private Button _passo = null!, _salvar = null!, _restaurar = null!;
	private readonly Button[] _formas = new Button[FormasDeFrost.Total];
	private readonly Control[] _cartoes = new Control[8];
	private readonly Label[] _rotulos = new Label[8], _codigos = new Label[8];
	private readonly ColorPickerButton[] _cores = new ColorPickerButton[8];
	private readonly Button[] _voltar = new Button[8];
	private static readonly Facing[] Rumos = [Facing.South, Facing.East, Facing.North, Facing.West];
	private Appearance _copia = null!;
	private string _genero = "";
	private string Corpo => _copia.FormasDeFrost[_slot];
	private int _slot, _id, _rumo;
	private bool _mudando, _andar;
	private Action<Appearance, int>? _aplicar;

	public override void _Ready()
	{
		if (GetParent() is not CreationScreen) _jogo = this;
		Layer = 9;
		SetProcess(false);
		SetProcessInput(false);
	}

	// (2026-12-20, o pedido 466) Vestir le a posicao zero. Projetar nela o corpo E os canais do degrau aberto apenas na previa.
	internal static Appearance ParaPrevia(Appearance original, int slot)
	{
		var mostrar = original.Copiar();
		if (slot <= 0 || slot >= original.FormasDeFrost.Count) return mostrar;
		string corpo = original.FormasDeFrost[slot];
		mostrar.FormasDeFrost[0] = corpo;
		mostrar.LimparFrost466(0);
		for (int i = 0; i < PaletaFrost466.Canais(corpo); i++)
			if (original.CorFrost466(slot, i) is { } tinta) mostrar.PintarFrost466(0, i, tinta);
		return mostrar;
	}

	internal void Abrir()
	{
		if (Aberta || World.Instancia?.MeuFrost466() is not { } eu || GameClient.Instance is not { } cli) return;
		var forma = Jandirus.Core.Forms.Catalogo.PorRede(cli.Atributos.FormaAtual);
		int degrau = Jandirus.Core.Forms.Catalogo.DegrauDoFrost(forma);
		int slot = FormasDeFrost.SlotDoDegrau(degrau, eu.Ap.FormasDeFrost.Count);
		_id = cli.LocalId;
		Editar(eu.Ap, eu.Genero, slot, null);
	}

	internal void AbrirNaCriacao(Appearance ficha, string genero, int slot, Action<Appearance, int> aplicar)
	{
		if (!Aberta) Editar(ficha.Copiar(), genero, slot, aplicar);
	}

	private void Editar(Appearance copia, string genero, int slot, Action<Appearance, int>? aplicar)
	{
		int n = copia.FormasDeFrost.Count;
		if (n != 3 && n != FormasDeFrost.Total) return;
		if (_fundo == null) Montar();
		_copia = copia;
		_genero = genero;
		_aplicar = aplicar;
		_ativa = this;
		_rumo = 0;
		_andar = false;
		_passo.SetPressedNoSignal(false);
		_salvar.Text = aplicar == null ? "Salvar cores" : "Aplicar cores";
		_abas.Columns = Math.Min(4, n);
		for (int i = 0; i < _formas.Length; i++)
		{
			_formas[i].Visible = i < n;
			if (i >= n) continue;
			int degrau = FormasDeFrost.Total - n + 1 + i;
			_formas[i].Text = EscolhaDeFormasDoFrost.NomeDaAba(degrau);
			_formas[i].TooltipText = copia.FormasDeFrost[i];
		}
		_fundo.Visible = true;
		Escolher(Math.Max(0, slot));
		SetProcessInput(true);
		SetProcess(true);
		_formas[_slot].GrabFocus();
	}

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
		_fundo = new ColorRect { AnchorRight = 1, AnchorBottom = 1, Color = new Color("080d19bb"), Visible = false };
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
		pilha.AddChild(topo);
		var titulo = Texto("Cores do Frost Demon", 22, Tema.Destaque);
		titulo.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
		topo.AddChild(titulo);
		topo.AddChild(Texto("Cada forma tem suas próprias cores.", 14, Tema.TextoFraco));

		_abas = new GridContainer();
		_abas.AddThemeConstantOverride("h_separation", 6);
		_abas.AddThemeConstantOverride("v_separation", 5);
		pilha.AddChild(_abas);
		var grupo = new ButtonGroup();
		for (int i = 0; i < _formas.Length; i++)
		{
			int slot = i;
			var aba = Botao(_abas, "Forma" + i, "", () => Escolher(slot));
			aba.ToggleMode = true;
			aba.ButtonGroup = grupo;
			_formas[i] = aba;
		}

		var linha = new HBoxContainer();
		linha.AddThemeConstantOverride("separation", 14);
		pilha.AddChild(linha);
		var caixa = new PanelContainer { CustomMinimumSize = new Vector2(252, 321) };
		caixa.AddThemeStyleboxOverride("panel", Tema.Caixa(new Color("242e43"), new Color("405377"), 12));
		linha.AddChild(caixa);
		var coluna = new VBoxContainer();
		caixa.AddChild(coluna);
		_nome = Texto("", 15, Tema.Texto);
		_nome.HorizontalAlignment = HorizontalAlignment.Center;
		_nome.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		coluna.AddChild(_nome);
		var palco = new Control { ClipContents = true, SizeFlagsVertical = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 200) };
		coluna.AddChild(palco);
		_previa = new CharacterVisual { Name = "Previa466", Scale = new Vector2(6, 6) };
		palco.AddChild(_previa);
		palco.Resized += () => _previa.Position = (palco.Size * .5f).Round();
		var giro = new HBoxContainer();
		coluna.AddChild(giro);
		Botao(giro, "Esquerda", "◀", () => Girar(-1));
		_passo = Botao(giro, "Andar", "Andar", () => { _andar = !_andar; Girar(0); });
		_passo.ToggleMode = true;
		_passo.CustomMinimumSize = new Vector2(90, 34);
		Botao(giro, "Direita", "▶", () => Girar(1));

		_grade = new GridContainer { Columns = 2, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
		_grade.AddThemeConstantOverride("h_separation", 10);
		_grade.AddThemeConstantOverride("v_separation", 8);
		linha.AddChild(_grade);
		for (int i = 0; i < _cores.Length; i++) Canal(i);
		_semCanais = Texto("Este corpo usa as cores originais.", 14, Tema.TextoFraco);
		_grade.AddChild(_semCanais);
		var rodape = new HBoxContainer();
		rodape.AddThemeConstantOverride("separation", 12);
		pilha.AddChild(rodape);
		_restaurar = Botao(rodape, "Restaurar", "Restaurar esta forma", () => { _copia.LimparFrost466(_slot); Escolher(_slot); });
		rodape.AddChild(new Control { CustomMinimumSize = new Vector2(72, 0) });
		Botao(rodape, "Cancelar", "Cancelar (Esc)", Fechar);
		_salvar = Botao(rodape, "Salvar", "Salvar cores", Salvar);
		_salvar.AddThemeColorOverride("font_color", Tema.Destaque);
	}

	private void Canal(int i)
	{
		var cartao = new PanelContainer { CustomMinimumSize = new Vector2(230, 72), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		_cartoes[i] = cartao;
		cartao.AddThemeStyleboxOverride("panel", Tema.Caixa(Tema.PainelClaro, Tema.Borda, 8));
		_grade.AddChild(cartao);
		var coluna = new VBoxContainer();
		cartao.AddChild(coluna);
		_rotulos[i] = Texto("", 14, Tema.Texto);
		coluna.AddChild(_rotulos[i]);
		var linha = new HBoxContainer();
		linha.AddThemeConstantOverride("separation", 9);
		coluna.AddChild(linha);
		_cores[i] = new ColorPickerButton
		{
			Name = "Cor" + i, EditAlpha = false, CustomMinimumSize = new Vector2(68, 31), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
		};
		linha.AddChild(_cores[i]);
		_codigos[i] = Texto("", 14, Tema.Texto);
		_codigos[i].CustomMinimumSize = new Vector2(76, 0);
		linha.AddChild(_codigos[i]);
		var volta = _voltar[i] = Botao(linha, "Voltar" + i, "↺", () => Pintar(i, null));
		volta.TooltipText = "Restaurar cor original";
		volta.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
		volta.CustomMinimumSize = new Vector2(36, 31);
		_cores[i].ColorChanged += cor =>
		{
			if (_mudando || !_fundo.Visible || !_cartoes[i].Visible) return;
			var rgb = new Rgb((byte)cor.R8, (byte)cor.G8, (byte)cor.B8);
			Pintar(i, rgb.ToString()[1..].Equals(PaletaFrost466.Cor(Corpo, i), StringComparison.OrdinalIgnoreCase) ? null : rgb);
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
		if (_ativa != this || (uint)slot >= _copia.FormasDeFrost.Count) return;
		_slot = slot;
		for (int i = 0; i < _formas.Length; i++) _formas[i].SetPressedNoSignal(i == _slot);
		_nome.Text = Corpo;
		int n = PaletaFrost466.Canais(Corpo);
		_semCanais.Visible = n == 0;
		_grade.Columns = n < 4 ? 1 : 2;
		for (int i = 0; i < _cartoes.Length; i++)
		{
			_cartoes[i].Visible = i < n;
			if (i >= n) continue;
			_rotulos[i].Text = PaletaFrost466.Rotulo(Corpo, i);
			MostrarCor(i);
		}
		Previa();
		Ajustar();
	}

	private void MostrarCor(int i)
	{
		_mudando = true;
		Rgb? cor = _copia.CorFrost466(_slot, i);
		string hex = cor?.ToString() ?? "#" + PaletaFrost466.Cor(Corpo, i);
		_codigos[i].Text = hex;
		_cores[i].Color = new Color(hex);
		_voltar[i].Disabled = cor == null;
		_mudando = false;
	}

	private void Pintar(int i, Rgb? cor)
	{
		_copia.PintarFrost466(_slot, i, cor);
		MostrarCor(i);
		Previa();
	}

	private void Girar(int passo)
	{
		_rumo = (_rumo + passo + Rumos.Length) % Rumos.Length;
		_previa.SetMotion(Rumos[_rumo], _andar);
	}

	private void Previa()
	{
		int n = PaletaFrost466.Canais(Corpo);
		_restaurar.Disabled = !Enumerable.Range(0, n).Any(i => _copia.CorFrost466(_slot, i) != null);
		if (VistosDeGente.Catalogo is not { } cat) return;
		Appearance mostrar = ParaPrevia(_copia, _slot);
		mostrar.Roupa.Clear();
		_previa.Vestir(cat, mostrar, FormasDeFrost.Raca, _genero);
		Girar(0);
	}

	private void Salvar()
	{
		if (_aplicar is { } aplicar) aplicar(_copia, _slot);
		else if (GameClient.Instance is { Connected: true } cli && cli.LocalId == _id && World.Instancia?.MeuFrost466() is { } eu
			&& eu.Ap.FormasDeFrost.SequenceEqual(_copia.FormasDeFrost))
			cli.SendCoresFrost466(_copia);
		Fechar();
	}

	internal void Fechar()
	{
		if (_ativa != this) return;
		_ativa = null;
		_aplicar = null;
		_fundo.Visible = false;
		SetProcess(false);
		SetProcessInput(false);
		_copia = null!;
	}

	public override void _Process(double delta)
	{
		if (_aplicar != null)
		{
			if (GetParent() is not CreationScreen { Visible: true }) Fechar();
			return;
		}
		if (GameClient.Instance is not { Connected: true } cli || cli.LocalId != _id || !FormasDeFrost.EhFrost(cli.Atributos.Raca)
			|| World.Instancia?.MeuLook is not { } eu || !eu.Ap.FormasDeFrost.SequenceEqual(_copia.FormasDeFrost)) Fechar();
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
