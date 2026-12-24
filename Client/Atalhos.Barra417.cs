using Godot;

namespace Jandirus.Client;

public static partial class Teclas
{
	// (2026-12-16, o pedido 417) A tecla original mantem a acao simples. So uma combinacao ligada tem preferencia.
	internal const int Total417 = 10;
	private const Key Ctrl417 = (Key)KeyModifierMask.MaskCtrl, Shift417 = (Key)KeyModifierMask.MaskShift;
	private const Key Mods417 = Ctrl417 | Shift417;

	internal static Key Combinar417(InputEventKey e)
	{
		Key k = Fisica(e);
		if (k is Key.Ctrl or Key.Shift or Key.None || DonoDe(k) is { Fixa: true } || MouseComoTecla.NomeNaTela(k) != null) return k;
		return k | (e.CtrlPressed ? Ctrl417 : 0) | (e.ShiftPressed ? Shift417 : 0);
	}

	internal static InputEventKey Evento417(Key k) => new()
	{
		PhysicalKeycode = k & ~Mods417, CtrlPressed = (k & Ctrl417) != 0, ShiftPressed = (k & Shift417) != 0
	};

	internal static Key Resolver417(InputEventKey e)
	{
		Key k = Combinar417(e);
		return (k & Mods417) != 0 && DonoDe(k) != null ? k : Fisica(e);
	}

	// (2026-12-16, o pedido 417) O toque tem um unico dono ate soltar a tecla base. Um toque curto ainda vale no seu quadro.
	private static readonly Dictionary<Key, (Key Dono, bool Solta, ulong Quadro)> _toques417 = [];
	internal static void SoltarTudo417() => _toques417.Clear();

	internal static void Registrar417(InputEventKey e)
	{
		if (e.Echo || Fisica(e) == Key.None) return;
		Key baseFisica = Fisica(e);
		if (e.Pressed) _toques417[baseFisica] = (Resolver417(e), false, 0);
		else if (_toques417.TryGetValue(baseFisica, out var toque))
			_toques417[baseFisica] = (toque.Dono, true, Engine.GetProcessFrames());
	}

	internal static bool Disponivel417(string id, bool pulso = false)
	{
		bool recebido = false;
		foreach (Key k in Teclado(id))
		{
			if (!_toques417.TryGetValue(k & ~Mods417, out var toque)) continue;
			if (toque.Solta && toque.Quadro != Engine.GetProcessFrames()) continue;
			recebido = true;
			if (toque.Dono == k && (!toque.Solta || pulso)) return true;
		}
		if (recebido) return false;
		Key sinal = (Input.IsKeyPressed(Key.Ctrl) ? Ctrl417 : 0) | (Input.IsKeyPressed(Key.Shift) ? Shift417 : 0);
		if (sinal == 0) return true;
		foreach (Key k in Teclado(id))
		{
			if ((k & Mods417) != 0)
			{
				if ((k & Mods417) == sinal) return true;
			}
			else if (DonoDe(k | sinal) == null && (Teclado(id).Length == 1 || Input.IsPhysicalKeyPressed(k))) return true;
		}
		return false;
	}

	internal static bool Apertou417(string id) => Input.IsActionJustPressed(NomeNoMotor(id)) && Disponivel417(id, pulso: true);
	// (2026-12-20, o pedido 476) So o G simples muda de funcao. Uma ligacao personalizada tem precedencia.
	internal static bool ParaOVisor476(InputEventKey tecla) =>
		Resolver417(tecla) == Key.G && (Bate("descer", tecla) || DonoDe(Key.G) == null);

	internal static bool Descer476(bool comScouter)
	{
		if (!Segura417("descer")) return false;
		if (!comScouter || Array.IndexOf(Teclado("descer"), Key.G) < 0) return true;
		// Se G e Page Down estao juntos, soltar um nao deve cancelar o outro.
		foreach (Key k in Teclado("descer"))
		{
			if (k == Key.G) continue;
			if (_toques417.TryGetValue(k & ~Mods417, out var toque) && !toque.Solta && toque.Dono == k) return true;
			if (Input.IsPhysicalKeyPressed(k & ~Mods417) && !_toques417.ContainsKey(k & ~Mods417)) return true;
		}
		return false;
	}

	internal static bool Segura417(string id) => Input.IsActionPressed(NomeNoMotor(id)) && Disponivel417(id);
	internal static float Forca417(string id)
	{
		float valor = Input.GetActionStrength(NomeNoMotor(id));
		return valor > 0 && Disponivel417(id) ? valor : 0;
	}

	internal static Atalho? Barra417(int pos)
	{
		if (_cfg == null || pos < 1 || pos > Total417 || pos > _cfg.Barra417.Count) return null;
		var a = _cfg.Barra417[pos - 1];
		return a is { Tipo: "forma" or "verbo", Chave.Length: > 0 } ? new(a.Tipo, a.Chave, a.Rotulo) : null;
	}

	// (2026-12-16, o pedido 417) A barra pode ser o unico vinculo de uma acao indisponivel neste personagem.
	internal static IEnumerable<KeyValuePair<Key, Atalho>> Vinculos417()
	{
		foreach (var par in Ligados) yield return par;
		for (int i = 1; i <= Total417; i++)
			if (Barra417(i) is { } a && TeclaDo(a.Tipo, a.Chave) == Key.None)
				yield return new KeyValuePair<Key, Atalho>(Key.None, a);
	}

	internal static int Posicao417(string tipo, string chave)
	{
		for (int i = 1; i <= Total417; i++)
			if (Barra417(i) is { } a && a.Tipo == tipo && a.Chave == chave) return i;
		return 0;
	}

	internal static void Fixar417(int pos, Atalho a)
	{
		if (_cfg == null || pos < 0 || pos > Total417) return;
		var barra = _cfg.Barra417;
		int anterior = Posicao417(a.Tipo, a.Chave);
		if (anterior > 0) barra[anterior - 1] = new();
		if (pos > 0)
		{
			while (barra.Count < pos) barra.Add(new());
			barra[pos - 1] = new() { Tipo = a.Tipo, Chave = a.Chave, Rotulo = a.Rotulo };
		}
		Salvar();
	}
}

public partial class Atalhos
{
	private CanvasLayer _camada417 = null!;
	private GridContainer _barra417 = null!;
	private float _borda417;
	private double _pulso417;
	private readonly List<(Button Botao, Atalho Item)> _itens417 = [];

	public override void _Input(InputEvent evento)
	{
		if (evento is InputEventKey k) Teclas.Registrar417(k);
	}

	public override void _Ready()
	{
		_camada417 = new CanvasLayer { Name = "BarraDeAcoes", Layer = 1 };
		AddChild(_camada417);
		_barra417 = new GridContainer { AnchorLeft = 1, AnchorRight = 1, AnchorTop = 1, AnchorBottom = 1,
			GrowHorizontal = Control.GrowDirection.Begin, GrowVertical = Control.GrowDirection.Begin,
			OffsetTop = -15, OffsetBottom = -15, OffsetRight = -15, OffsetLeft = -15, MouseFilter = Control.MouseFilterEnum.Ignore };
		_barra417.AddThemeConstantOverride("h_separation", 4);
		_barra417.AddThemeConstantOverride("v_separation", 4);
		_camada417.AddChild(_barra417);
		Tema.Aplicar(_barra417);
		GetWindow().FocusExited += Teclas.SoltarTudo417;
		Teclas.Mudou += Refazer417;
		GetViewport().SizeChanged += Refazer417;
		Refazer417();
	}

	public override void _ExitTree()
	{
		GetWindow().FocusExited -= Teclas.SoltarTudo417;
		Teclas.SoltarTudo417();
		Teclas.Mudou -= Refazer417;
		GetViewport().SizeChanged -= Refazer417;
	}

	private void Refazer417()
	{
		foreach (var n in _barra417.GetChildren()) { _barra417.RemoveChild(n); n.QueueFree(); }
		_itens417.Clear();
		float largura = 120;
		for (int i = 1; i <= Teclas.Total417; i++)
		{
			if (Teclas.Barra417(i) is not { } a) continue;
			Key k = Teclas.TeclaDo(a.Tipo, a.Chave);
			string tecla = k == Key.None ? $"#{i}" : Teclas.Nome(k);
			string titulo = Idioma.T(a.Rotulo);
			var b = new Button { Text = tecla + "\n" + titulo, TooltipText = $"{i}  ·  {titulo}", ClipText = true, CustomMinimumSize = new(largura, 46),
				FocusMode = Control.FocusModeEnum.None, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis };
			b.AddThemeFontSizeOverride("font_size", 11);
			b.AddThemeColorOverride("font_color", new Color("89ebdd"));
			b.Pressed += () => { if (!MenuJogo.Aberto && !Foco.AtalhosMudos) Disparar(a); };
			_barra417.AddChild(b);
			_itens417.Add((b, a));
		}
		Acomodar417();
		_pulso417 = 0;
	}

	private void Acomodar417()
	{
		float tela = GetViewport().GetVisibleRect().Size.X;
		_borda417 = Chat.RetanguloNaTela?.End.X ?? 0;
		float area = Math.Max(86, tela - Math.Max(_borda417 + 8, tela * .5f + 90) - 15);
		int colunas = Math.Clamp((int)(area / 115), 1, Math.Max(1, _itens417.Count));
		_barra417.Columns = colunas;
		float largura = Math.Clamp(MathF.Floor(area / colunas) - 4, 82, 150);
		foreach (var (botao, _) in _itens417) botao.CustomMinimumSize = new(largura, 46);
		_barra417.OffsetLeft = _barra417.OffsetRight = -15;
		_barra417.OffsetTop = _barra417.OffsetBottom = -15;
		_barra417.ResetSize();
	}

	public override void _Process(double delta)
	{
		if ((_pulso417 -= delta) > 0) return;
		_pulso417 = .15;
		_camada417.Visible = _itens417.Count > 0 && GameClient.Instance != null && !MenuJogo.Aberto && !Foco.AtalhosMudos;
		if (!_camada417.Visible) return;
		if (Math.Abs((Chat.RetanguloNaTela?.End.X ?? 0) - _borda417) > 1) Acomodar417();
		foreach (var (botao, a) in _itens417)
			botao.Disabled = a.Tipo == "forma" ? !FormasDespertas.Sei(a.Chave) : Verbos.PorChave(a.Chave) is not { PodeAgora: true, Acionar: not null };
	}
}
