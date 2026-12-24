using Godot;
using Jandirus.Core.Appearance;
using Jandirus.Core.World;

namespace Jandirus.Client;

// (2026-12-22, o pedido 481) As familias de cor do corpo novo, uma celula por familia. A mesma grade serve a criacao (no lugar da antiga linha
// "Cor do corpo") e o painel do menu P. Ela escreve direto na ficha que recebeu: a do rascunho da criacao ou a copia do painel.
internal partial class GradeDeCores481 : GridContainer
{
	internal event Action? Mudou;
	private readonly Control[] _celulas = new Control[PaletaCorpo481.Casas];
	private readonly Label[] _rotulos = new Label[PaletaCorpo481.Casas];
	private readonly ColorPickerButton[] _cores = new ColorPickerButton[PaletaCorpo481.Casas];
	private readonly Button[] _voltar = new Button[PaletaCorpo481.Casas];
	private Appearance? _ficha;
	private PaletaCorpo481.Folha481? _folha;
	private bool _mudando;

	public GradeDeCores481()
	{
		Columns = 2;
		SizeFlagsHorizontal = SizeFlags.ExpandFill;
		AddThemeConstantOverride("h_separation", 8);
		AddThemeConstantOverride("v_separation", 6);
		for (int i = 0; i < _celulas.Length; i++) Celula(i);
	}

	private void Celula(int casa)
	{
		var caixa = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, Visible = false };
		caixa.AddThemeStyleboxOverride("panel", Tema.Caixa(Tema.PainelClaro, Tema.Borda, 6));
		AddChild(caixa);
		_celulas[casa] = caixa;
		var linha = new HBoxContainer();
		linha.AddThemeConstantOverride("separation", 6);
		caixa.AddChild(linha);
		var rotulo = _rotulos[casa] = new Label { SizeFlagsHorizontal = SizeFlags.ExpandFill, VerticalAlignment = VerticalAlignment.Center };
		rotulo.AddThemeFontSizeOverride("font_size", 13);
		linha.AddChild(rotulo);
		var cor = _cores[casa] = new ColorPickerButton { Name = "Cor" + casa, EditAlpha = false, CustomMinimumSize = new Vector2(74, 26) };
		cor.ColorChanged += c =>
		{
			if (_mudando || _folha?.Pinta(casa) != true) return;
			var rgb = new Rgb((byte)c.R8, (byte)c.G8, (byte)c.B8);
			Pintar(casa, rgb.Equals(_folha.Padrao(casa)) ? null : rgb);
		};
		linha.AddChild(cor);
		var volta = _voltar[casa] = new Button { Name = "Voltar" + casa, Text = "↺", TooltipText = "Restaurar cor original", CustomMinimumSize = new Vector2(30, 26) };
		volta.Pressed += () => Pintar(casa, null);
		linha.AddChild(volta);
	}

	/// <summary>Quantas familias este corpo deixa pintar. Zero = nada a mostrar.</summary>
	internal int Mostrar(Appearance ficha, PaletaCorpo481.Folha481? folha)
	{
		(_ficha, _folha) = (ficha, folha);
		int quantas = 0;
		for (int casa = 0; casa < _celulas.Length; casa++)
		{
			bool tem = folha?.Pinta(casa) == true;
			_celulas[casa].Visible = tem;
			if (!tem) continue;
			quantas++;
			_rotulos[casa].Text = folha!.Familias[casa];
			Atualizar(casa);
		}
		return quantas;
	}

	private void Atualizar(int casa)
	{
		Rgb? tinta = _ficha!.CorDoCorpo481(casa);
		var cor = new Color((tinta ?? _folha!.Padrao(casa)).ToString());
		_mudando = true;
		if (!_cores[casa].Color.IsEqualApprox(cor)) _cores[casa].Color = cor;
		_mudando = false;
		_voltar[casa].Disabled = tinta == null;
	}

	internal void Pintar(int casa, Rgb? cor)
	{
		if (_ficha == null || _folha?.Pinta(casa) != true) return;
		_ficha.PintarCorpo481(casa, cor);
		Atualizar(casa);
		Mudou?.Invoke();
	}

	internal bool Escolhendo => _cores.Any(c => c.GetPopup().Visible);

	internal void FecharSeletores()
	{
		foreach (var c in _cores)
			if (IsInstanceValid(c) && c.GetPopup().Visible) c.GetPopup().Hide();
	}

	internal string[] RotulosDeTeste => [.. Enumerable.Range(0, _celulas.Length).Where(i => _celulas[i].Visible).Select(i => _rotulos[i].Text)];
	internal Color CorDeTeste(int casa) => _cores[casa].Color;
}

// O painel do menu P. O boneco de prova usa uma copia, sem roupa, e cancelar nao manda nada. O servidor confere a folha de novo.
internal partial class TelaDeCoresCorpo481 : CanvasLayer
{
	internal static TelaDeCoresCorpo481? Instancia { get; private set; }
	internal static bool Aberta => Instancia is { _copia: not null };
	private ColorRect? _fundo;
	private PanelContainer _painel = null!;
	private CharacterVisual _previa = null!;
	private GradeDeCores481 _grade = null!;
	private Button _passo = null!, _salvar = null!, _restaurar = null!;
	private static readonly Facing[] Rumos = [Facing.South, Facing.East, Facing.North, Facing.West];
	private Appearance? _copia;
	private PaletaCorpo481.Folha481 _folha = null!;
	private string _raca = "", _genero = "", _antes = "";
	private int _id, _rumo;
	private bool _andar;

	public override void _Ready()
	{
		Instancia = this;
		Layer = 9;
		SetProcess(false);
		SetProcessInput(false);
	}

	public override void _ExitTree()
	{
		if (Instancia == this) Instancia = null;
	}

	internal void Abrir()
	{
		if (Aberta || GameClient.Instance is not { Connected: true } cli) return;
		if (World.Instancia?.MeuCorpo481() is not { } eu)
		{
			Chat.Sistema("As cores só podem ser alteradas no seu próprio corpo.");
			return;
		}
		if (_fundo == null) Montar();
		(_copia, _folha, _raca, _genero, _id) = (eu.Ap, eu.Folha, eu.Raca, eu.Genero, cli.LocalId);
		_antes = Net.Protocol.CoresDoCorpo481(_copia, _folha);
		_rumo = 0;
		_andar = false;
		_passo.SetPressedNoSignal(false);
		_grade.Columns = _grade.Mostrar(_copia, _folha) < 4 ? 1 : 2;
		_fundo!.Visible = true;
		Atualizar();
		SetProcessInput(true);
		SetProcess(true);
		_passo.GrabFocus();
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
		var b = new Button { Name = id, Text = rotulo, CustomMinimumSize = new Vector2(0, 34), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		b.Pressed += aoClicar;
		pai.AddChild(b);
		return b;
	}

	private void Montar()
	{
		_fundo = new ColorRect { AnchorRight = 1, AnchorBottom = 1, Color = new Color("080d19bb"), Visible = false, MouseFilter = Control.MouseFilterEnum.Stop };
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
		var titulo = Texto("Cores do corpo", 22, Tema.Destaque);
		titulo.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
		topo.AddChild(titulo);
		topo.AddChild(Texto("Partes da mesma cor mudam juntas.", 14, Tema.TextoFraco));

		var linha = new HBoxContainer();
		linha.AddThemeConstantOverride("separation", 14);
		pilha.AddChild(linha);
		var caixa = new PanelContainer { CustomMinimumSize = new Vector2(252, 300) };
		caixa.AddThemeStyleboxOverride("panel", Tema.Caixa(new Color("242e43"), new Color("405377"), 12));
		linha.AddChild(caixa);
		var coluna = new VBoxContainer();
		caixa.AddChild(coluna);
		var palco = new Control { ClipContents = true, SizeFlagsVertical = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 210) };
		coluna.AddChild(palco);
		_previa = new CharacterVisual { Name = "Previa481", Scale = new Vector2(6, 6) };
		palco.AddChild(_previa);
		palco.Resized += () => _previa.Position = (palco.Size * .5f).Round();
		var giro = new HBoxContainer();
		coluna.AddChild(giro);
		Botao(giro, "Esquerda", "◀", () => Girar(-1));
		_passo = Botao(giro, "Andar", "Andar", () => { _andar = !_andar; Girar(0); });
		_passo.ToggleMode = true;
		_passo.CustomMinimumSize = new Vector2(90, 34);
		Botao(giro, "Direita", "▶", () => Girar(1));
		_grade = new GradeDeCores481 { CustomMinimumSize = new Vector2(300, 0), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
		_grade.Mudou += Atualizar;
		linha.AddChild(_grade);

		var rodape = new HBoxContainer();
		rodape.AddThemeConstantOverride("separation", 12);
		pilha.AddChild(rodape);
		_restaurar = Botao(rodape, "Restaurar", "Restaurar cores", () =>
		{
			for (int casa = 0; casa < PaletaCorpo481.Casas; casa++) _grade.Pintar(casa, null);
		});
		rodape.AddChild(new Control { CustomMinimumSize = new Vector2(40, 0) });
		Botao(rodape, "Cancelar", "Cancelar (Esc)", Fechar);
		_salvar = Botao(rodape, "Salvar", "Salvar cores", Salvar);
		_salvar.AddThemeColorOverride("font_color", Tema.Destaque);
	}

	private void Ajustar()
	{
		if (_fundo is not { Visible: true }) return;
		Vector2 min = _painel.GetCombinedMinimumSize();
		if (min.X <= 0 || min.Y <= 0 || _fundo.Size.X <= 12 || _fundo.Size.Y <= 12) return;
		float k = Mathf.Min(1, Mathf.Min((_fundo.Size.X - 12) / min.X, (_fundo.Size.Y - 12) / min.Y));
		_painel.Size = min;
		_painel.Scale = Vector2.One * k;
		_painel.Position = ((_fundo.Size - min * k) / 2).Round();
	}

	private void Girar(int passo)
	{
		_rumo = (_rumo + passo + Rumos.Length) % Rumos.Length;
		_previa.SetMotion(Rumos[_rumo], _andar);
	}

	private void Atualizar()
	{
		if (_copia == null) return;
		string agora = Net.Protocol.CoresDoCorpo481(_copia, _folha);
		_salvar.Disabled = agora == _antes;
		_restaurar.Disabled = !Enumerable.Range(0, PaletaCorpo481.Casas).Any(c => _folha.Pinta(c) && _copia.CorDoCorpo481(c) != null);
		if (VistosDeGente.Catalogo is { } cat)
		{
			var mostrar = _copia.Copiar();
			mostrar.Roupa.Clear();
			CrescerNaPrevia(mostrar);
			_previa.Vestir(cat, mostrar, _raca, _genero);
			Girar(0);
		}
		Ajustar();
	}

	/// <summary>
	/// (2026-12-23) O bebe anda na folha dele, que nao tem familia nenhuma nem veste roupa. A previa das duas janelas de cores mostra o corpo
	/// jovem: e nele que a cor aparece quando ele crescer.
	/// </summary>
	internal static void CrescerNaPrevia(Appearance copia)
	{
		if (copia.Bebe && !BebeNaPreviaDeTeste) (copia.Bebe, copia.Jovem480) = (false, true);
	}

	private void Salvar()
	{
		if (_copia != null && EmUso()) GameClient.Instance!.SendVerbo("corpo_cores", Net.Protocol.CoresDoCorpo481(_copia, _folha));
		Fechar();
	}

	private bool EmUso() => GameClient.Instance is { Connected: true } cli && cli.LocalId == _id && World.Instancia?.MeuCorpo481(false)?.Folha == _folha;

	internal void Fechar()
	{
		if (_copia == null) return;
		_grade.FecharSeletores();
		_copia = null;
		_fundo!.Visible = false;
		SetProcess(false);
		SetProcessInput(false);
	}

	public override void _Process(double delta)
	{
		if (!EmUso()) Fechar();
	}

	public override void _Input(InputEvent evento)
	{
		if (_copia == null || evento is not InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape } || _grade.Escolhendo) return;
		GetViewport().SetInputAsHandled();
		Fechar();
	}

	internal GradeDeCores481 GradeDeTeste => _grade;
	internal void SalvarDeTeste() => Salvar();
	internal CharacterVisual PreviaDeTeste => _previa;

	/// <summary>
	/// DEFEITOS INJETADOS (`--telas481`): a previa de quem e bebe mostra o bebe, que cor nenhuma muda; e o Neo Tuffle pinta um corpo que ele nao
	/// usa mais. Falsos em jogo, sempre.
	/// </summary>
	internal static bool BebeNaPreviaDeTeste, TufflePintaDeTeste;
}
