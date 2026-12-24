using Godot;
using Jandirus.Core.Appearance;
using Jandirus.Core.Forms;
using Jandirus.Core.Races;
using Jandirus.Core.World;

namespace Jandirus.Client;

// (2026-12-18, o pedido 448) O dono do Bio escolhe as seis paletas. Somente a copia da previa troca de forma.
internal partial class TelaDeCoresBio448 : CanvasLayer
{
	internal static TelaDeCoresBio448? Instancia { get; private set; }
	internal static bool Aberta => Instancia?._fundo?.Visible == true;
	private static readonly string[] Formas = ["Larva", "Imperfeito", "Semiperfeito", "Perfeito", "Golden Perfect", "MAX"];
	private static readonly string[][] Regioes =
	[
		["Carapaça", "Olhos"],
		["Carapaça", "Manchas", "Pele", "Anéis", "Asas", "Cristais", "Olhos"],
		["Carapaça", "Manchas", "Pele", "Anéis", "Placas", "Olhos"],
		["Carapaça", "Manchas", "Placas", "Asas", "Pele", "Ornamentos", "Marcas faciais", "Olhos"]
	];
	private static readonly string[][] Tons =
	[
		["957000", "FFA6A6"],
		["339900", "003333", "99CC33", "CC6600", "10008C", "0066FF", "9F0000"],
		["339900", "003333", "99CC33", "CC6600", "0066CC", "0099FF"],
		["99CC33", "003333", "2A2A2A", "383838", "99CCCC", "FFCC00", "660066", "CC0066"],
		["F1F13B", "003333", "704C77", "383838", "99CCCC", "FFCC00", "660066", "CC0066"],
		["800000", "3B0000", "2A2A2A", "383838", "99CCCC", "FFCC00", "660066", "CC0066"]
	];

	private ColorRect _fundo = null!;
	private PanelContainer _painel = null!;
	private Label _titulo = null!;
	private GridContainer _grade = null!;
	private CharacterVisual _previa = null!;
	private readonly Button[] _abas = new Button[6], _reset = new Button[8];
	private readonly ColorPickerButton[] _cores = new ColorPickerButton[8];
	private readonly Label[] _codigos = new Label[8], _rotulos = new Label[8];
	private readonly Control[] _cartoes = new Control[8];
	private int _forma, _id, _laboratorio467;
	private Label _cabecalho467 = null!;
	private bool _mudando, _andar;
	private Button _passo = null!;
	private Facing _rumo;
	private (string Raca, string Genero, Appearance Ap) _bio;
	private readonly Facing[] _direcoes = [Facing.South, Facing.East, Facing.North, Facing.West];

	private static Label Texto(string nome, int tamanho, Color tinta)
	{
		var l = new Label { Text = nome };
		l.AddThemeFontSizeOverride("font_size", tamanho);
		l.AddThemeColorOverride("font_color", tinta);
		return l;
	}

	private static Button Botao(Control pai, string nome, Action fazer, string id)
	{
		var b = new Button { Name = id, Text = nome, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 34) };
		b.Pressed += fazer;
		pai.AddChild(b);
		return b;
	}

	public override void _Ready()
	{
		Instancia = this;
		Layer = 5;
		SetProcess(false);
		SetProcessInput(false);
	}

	// (2026-12-18, o pedido 448) So quem abre a paleta cria os seletores e o personagem da previa.
	private void Montar()
	{
		_fundo = new ColorRect { AnchorRight = 1, AnchorBottom = 1, Visible = false, Color = new Color("080d19bb") };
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
		var titulo = new HBoxContainer();
		pilha.AddChild(titulo);
		var cab = _cabecalho467 = Texto("Cores do Bio", 22, Tema.Destaque);
		cab.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
		titulo.AddChild(cab);
		titulo.AddChild(Texto("A prévia não desbloqueia formas.", 14, Tema.TextoFraco));
		var abas = new HBoxContainer();
		pilha.AddChild(abas);
		var grupo = new ButtonGroup();
		for (int i = 0; i < Formas.Length; i++)
		{
			int k = i;
			var b = Botao(abas, Formas[i], () => Escolher(k), "Forma" + i);
			b.ToggleMode = true;
			b.ButtonGroup = grupo;
			_abas[i] = b;
		}
		var colunas = new HBoxContainer();
		colunas.AddThemeConstantOverride("separation", 14);
		pilha.AddChild(colunas);
		var caixa = new PanelContainer { CustomMinimumSize = new Vector2(226, 321) };
		caixa.AddThemeStyleboxOverride("panel", Tema.Caixa(new Color("242e43"), new Color("405377"), 12));
		colunas.AddChild(caixa);
		var mostra = new VBoxContainer();
		caixa.AddChild(mostra);
		_titulo = Texto("", 17, Tema.Texto);
		_titulo.HorizontalAlignment = HorizontalAlignment.Center;
		mostra.AddChild(_titulo);
		var palco = new Control { ClipContents = true, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
		mostra.AddChild(palco);
		_previa = new CharacterVisual { Name = "Previa448", Scale = new Vector2(6, 6) };
		palco.AddChild(_previa);
		palco.Resized += Posicionar;
		var giro = new HBoxContainer();
		mostra.AddChild(giro);
		Botao(giro, "◀", () => Girar(3), "Esquerda");
		var andar = _passo = Botao(giro, "Andar", () => { _andar = !_andar; _previa.SetMotion(_rumo, _andar); }, "Andar");
		andar.ToggleMode = true;
		andar.CustomMinimumSize = new Vector2(90, 34);
		Botao(giro, "▶", () => Girar(1), "Direita");
		var grade = _grade = new GridContainer { Columns = 2, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		grade.AddThemeConstantOverride("h_separation", 10);
		grade.AddThemeConstantOverride("v_separation", 8);
		colunas.AddChild(grade);
		for (int i = 0; i < 8; i++) Canal(i, grade);
		var rodape = new HBoxContainer();
		rodape.AddThemeConstantOverride("separation", 12);
		pilha.AddChild(rodape);
		Botao(rodape, "Restaurar esta forma", () => { _bio.Ap.LimparBio448(_forma); Escolher(_forma); }, "Restaurar");
		rodape.AddChild(new Control { CustomMinimumSize = new Vector2(88, 0) });
		Botao(rodape, "Cancelar (Esc)", Fechar, "Cancelar");
		var aplicar = Botao(rodape, "Salvar cores", Salvar, "Salvar");
		aplicar.AddThemeColorOverride("font_color", Tema.Destaque);
		SetProcess(false);
	}

	private void Canal(int i, GridContainer grade)
	{
		var cartao = new PanelContainer { CustomMinimumSize = new Vector2(230, 72), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		_cartoes[i] = cartao;
		cartao.AddThemeStyleboxOverride("panel", Tema.Caixa(Tema.PainelClaro, Tema.Borda, 8));
		grade.AddChild(cartao);
		var coluna = new VBoxContainer();
		coluna.AddThemeConstantOverride("separation", 3);
		cartao.AddChild(coluna);
		coluna.AddChild(_rotulos[i] = Texto("", 14, Tema.Texto));
		var linha = new HBoxContainer();
		linha.AddThemeConstantOverride("separation", 9);
		coluna.AddChild(linha);
		_cores[i] = new ColorPickerButton
		{
			Name = "Cor" + i, EditAlpha = false, CustomMinimumSize = new Vector2(68, 31), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
		};
		linha.AddChild(_cores[i]);
		var valor = Texto("", 14, Tema.Texto);
		valor.CustomMinimumSize = new Vector2(76, 0);
		linha.AddChild(_codigos[i] = valor);
		_reset[i] = Botao(linha, "↺", () => Pintar(i, null), "Voltar" + i);
		_reset[i].TooltipText = "Restaurar cor original";
		_reset[i].SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
		_reset[i].CustomMinimumSize = new Vector2(36, 31);
		_cores[i].ColorChanged += cor =>
		{
			if (_mudando || !_fundo.Visible) return;
			var rgb = new Rgb((byte)cor.R8, (byte)cor.G8, (byte)cor.B8);
			Pintar(i, rgb.ToString()[1..] == Tons[_forma][i] ? null : rgb);
		};
	}

	private void Ajustar()
	{
		if (!_fundo.Visible) return;
		Vector2 min = _painel.GetCombinedMinimumSize();
		if (min.X <= 0 || min.Y <= 0) return;
		float k = Mathf.Min(1, Mathf.Min((_fundo.Size.X - 12) / min.X, (_fundo.Size.Y - 12) / min.Y));
		_painel.Size = min;
		_painel.Scale = Vector2.One * k;
		_painel.Position = ((_fundo.Size - min * k) / 2).Round();
	}

	internal void Abrir()
	{
		if (World.Instancia?.MeuBio448() is { } bio) Mostrar467(bio, 0);
	}

	// (2026-12-20, o pedido 467) A previa fica numa ficha independente da pessoa que instalou o tanque.
	internal void AbrirLaboratorio467(int id, Appearance cores) => Mostrar467((BioAndroids.Raca, "Male", cores), id);

	internal void ConfirmarLaboratorio467(int id, string paleta)
	{
		if (!Aberta || _laboratorio467 != id) return;
		string atual = _bio.Ap.TemTintasBio448() ? Jandirus.Net.Protocol.PaletaBio448(_bio.Ap) : "";
		if (atual == paleta) Fechar();
	}

	private void Mostrar467((string Raca, string Genero, Appearance Ap) bio, int lab)
	{
		if (Aberta || GameClient.Instance is not { } cli) return;
		if (_fundo == null) Montar();
		SetProcessInput(true);
		_laboratorio467 = lab;
		_cabecalho467.Text = lab == 0 ? "Cores do Bio" : "Personalizar Bio-Androide";
		_bio = bio;
		_id = cli.LocalId;
		_rumo = Facing.South;
		_andar = false;
		_passo.SetPressedNoSignal(false);
		_fundo.Visible = true;
		Escolher(Math.Clamp(bio.Ap.Corpo, 0, 3));
		SetProcess(true);
	}

	private void Escolher(int forma)
	{
		_forma = forma;
		// (2026-12-18, o pedido 448) A escolha por codigo nao avisa o grupo, inclusive ao reabrir no corpo atual.
		for (int i = 0; i < _abas.Length; i++) _abas[i].SetPressedNoSignal(i == forma);
		_titulo.Text = Formas[forma];
		_grade.Columns = forma == 0 ? 1 : 2;
		_grade.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
		string[] nomes = Regioes[Math.Min(forma, 3)];
		for (int i = 0; i < 8; i++)
		{
			_cartoes[i].Visible = i < nomes.Length;
			if (i >= nomes.Length) continue;
			_rotulos[i].Text = nomes[i];
			MostrarCor(i);
		}
		Previa();
		Ajustar();
	}

	private void Girar(int passo)
	{
		_rumo = _direcoes[(Array.IndexOf(_direcoes, _rumo) + passo) % _direcoes.Length];
		_previa.SetMotion(_rumo, _andar);
	}

	private void MostrarCor(int i)
	{
		_mudando = true;
		Rgb? atual = _bio.Ap.CorBio448(_forma, i);
		string hex = atual?.ToString() ?? "#" + Tons[_forma][i];
		_codigos[i].Text = hex;
		_cores[i].Color = new Color(hex);
		_reset[i].Disabled = atual == null;
		_mudando = false;
	}

	private void Pintar(int i, Rgb? cor)
	{
		_bio.Ap.PintarBio448(_forma, i, cor);
		MostrarCor(i);
		Previa();
	}

	private void Posicionar()
	{
		Vector2 centro = _previa.GetParent<Control>().Size * .5f;
		_previa.Position = (centro - new Vector2(0, _forma == 0 ? 42 : 0)).Round();
	}

	private void Previa()
	{
		if (VistosDeGente.Catalogo is not { } cat) return;
		Appearance visual = _bio.Ap.Copiar();
		visual.Corpo = Math.Min(_forma, 3);
		visual.Roupa.Clear();
		_previa.Vestir(cat, visual, _bio.Raca, _bio.Genero);
		_previa.CorpoDaForma(_forma switch { 4 => CorpoDeForma.BioGolden, 5 => CorpoDeForma.BioMax, _ => CorpoDeForma.Nenhum });
		_previa.SetMotion(_rumo, _andar);
		Posicionar();
	}

	private void Salvar()
	{
		if (GameClient.Instance is { } cli && cli.LocalId == _id)
		{
			if (_laboratorio467 != 0)
			{
				cli.SendVerbo("lab_cores", $"{_laboratorio467}:{Jandirus.Net.Protocol.PaletaBio448(_bio.Ap)}");
				return;
			}
			if (World.Instancia?.MeuBio448() != null) cli.SendCoresBio448(_bio.Ap);
		}
		Fechar();
	}

	private void Fechar()
	{
		_fundo.Visible = false;
		SetProcess(false);
		SetProcessInput(false);
		_bio = default;
		_laboratorio467 = 0;
	}

	public override void _Process(double delta)
	{
		if (!Aberta) return;
		if (GameClient.Instance is not { Connected: true } cli || cli.LocalId != _id) { Fechar(); return; }
		if (_laboratorio467 == 0 ? !BioAndroids.EhBio(cli.Atributos.Raca)
			: !cli.Obras.Any(o => o.Id == _laboratorio467 && o.Lab == 2 && o.Aparafusada)) Fechar();
	}

	public override void _Input(InputEvent evento)
	{
		if (!Aberta || evento is not InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape }) return;
		if (_cores.Any(c => c.GetPopup().Visible)) return;
		GetViewport().SetInputAsHandled();
		Fechar();
	}

	public override void _ExitTree()
	{
		if (Instancia == this) Instancia = null;
	}
}

