using Godot;
using Jandirus.Core.World;
using Jandirus.Net;

namespace Jandirus.Client;

/// <summary>
/// (2026-12-14, o pedido 377) As quests em andamento, sob o corpo. O servidor manda a lista inteira quando ela
/// muda, inclusive a vazia. O painel so mostra a lista, sem tomar o clique que deve chegar ao mundo.
/// </summary>
public partial class PainelDeQuests : PanelContainer
{
	private const int Margem = 8;
	private VBoxContainer _lista = null!;
	private string? _assinatura;
	private bool _ensaio;
	private double _desde = Holograma.SegundosDoTremor;

	public static PainelDeQuests? Instancia { get; private set; }
	public bool NaTela => Visible;
	public ColorRect Varredura { get; private set; } = null!;

	/// <summary>(2026-12-14, o pedido 377) DEFEITO INJETADO pelo robo dos servicos. A lista chega e o painel nao a ouve.</summary>
	public static bool SurdoDeTeste;

	/// <summary>(2026-12-14, o pedido 377) DEFEITO INJETADO pelo mesmo robo. A imagem nasce inteira, sem tremor.</summary>
	public static bool SemTremorDeTeste;

	/// <summary>(2026-12-14, o pedido 377) O desenho do ato no palco, mesmo com a pipeline ja quente pelo cache.</summary>
	public static bool EnsaiouDeTeste { get; private set; }

	public override void _Ready()
	{
		Visible = false;
		SetProcess(false);
		MouseFilter = MouseFilterEnum.Ignore;
		AddThemeStyleboxOverride("panel", Holograma.Caixa(8, 5, Margem));
		_lista = Coluna(3);
		AddChild(_lista);

		// (2026-12-14, o pedido 377) O PanelContainer reserva as margens nos filhos diretos. A varredura cobre a moldura toda.
		var vidro = new Control { MouseFilter = MouseFilterEnum.Ignore };
		AddChild(vidro);
		Varredura = Holograma.NovaVarredura();
		Varredura.OffsetLeft = Varredura.OffsetTop = -Margem;
		Varredura.OffsetRight = Varredura.OffsetBottom = Margem;
		vidro.AddChild(Varredura);

		if (_ensaio)
		{
			Varredura.Draw += AoDesenharNoPalco;
			return;
		}

		Instancia = this;
		AnchorLeft = AnchorRight = 1;
		OffsetLeft = OffsetRight = -Janelas.MargemDoHud;
		GrowHorizontal = GrowDirection.Begin;
		if (GameClient.Instance is { } cli)
		{
			cli.QuestsMudaram += AoMudar;
			AoMudar();
		}
	}

	public override void _ExitTree()
	{
		if (_ensaio) return;
		if (GameClient.Instance is { } cli) cli.QuestsMudaram -= AoMudar;
		if (Instancia == this) Instancia = null;
	}

	private void AoMudar()
	{
		if (!SurdoDeTeste && GameClient.Instance is { } cli) Refazer(cli.Quests);
	}

	private void Refazer(QuestsState estado)
	{
		string assinatura = FioDasQuests.Assinatura(estado);
		if (_assinatura == assinatura) return;
		_assinatura = assinatura;
		bool abrindo = _lista.GetChildCount() == 0;
		foreach (Node antigo in _lista.GetChildren())
		{
			_lista.RemoveChild(antigo);
			antigo.QueueFree();
		}

		Visible = estado.Quests.Count > 0;
		if (estado.Quests.Count == 0)
		{
			SetProcess(false);
			Modulate = Colors.White;
			return;
		}

		foreach (QuestAtiva quest in estado.Quests)
		{
			if (_lista.GetChildCount() != 0)
				_lista.AddChild(new ColorRect
				{
					Color = new Color(JornalGalactico.CianoBorda, 0.6f),
					CustomMinimumSize = new Vector2(0, 1), MouseFilter = MouseFilterEnum.Ignore,
				});
			_lista.AddChild(Cartao(quest));
		}

		// (2026-12-14, o pedido 377) Os segundos de meditacao mudam a lista mas nao fazem o painel piscar outra vez.
		if (abrindo)
		{
			_desde = 0;
			Tremer();
		}
	}

	public override void _Process(double delta)
	{
		_desde += delta;
		Tremer();
	}

	private void Tremer()
	{
		float alfa = SemTremorDeTeste ? 1f : Holograma.AlfaDoTremor(_desde);
		Modulate = new Color(1, 1, 1, alfa);
		SetProcess(_desde < Holograma.SegundosDoTremor);
	}

	private static Color CorDoSelo(byte origem) => (OrigemDaQuest)origem switch
	{
		OrigemDaQuest.DeverDoCargo => new Color("ffb347"),
		OrigemDaQuest.TarefaDoDeus => new Color("c58bff"),
		OrigemDaQuest.MissaoDaPatrulha => new Color("7ee08a"),
		_ => new Color("7fd4ff"),
	};

	private static VBoxContainer Coluna(int folga)
	{
		var v = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
		v.AddThemeConstantOverride("separation", folga);
		return v;
	}

	private static Label Rotulo(string nome, string texto, int tamanho, Color cor)
	{
		var l = new Label
		{
			Name = nome, Text = texto, MouseFilter = MouseFilterEnum.Ignore,
			AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsHorizontal = SizeFlags.ExpandFill,
		};
		l.AddThemeFontSizeOverride("font_size", tamanho);
		l.AddThemeColorOverride("font_color", cor);
		return l;
	}

	private static VBoxContainer Cartao(QuestAtiva quest)
	{
		Color ciano = JornalGalactico.Ciano;
		var v = Coluna(1);
		v.AddChild(Rotulo("Selo", QuestsNaTela.SeloDe(quest.Origem), 10, CorDoSelo(quest.Origem)));
		if (quest.Titulo.Length > 0) v.AddChild(Rotulo("Titulo", quest.Titulo, 13, ciano));
		foreach (TarefaDaQuest tarefa in quest.Tarefas)
		{
			var h = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
			h.AddThemeConstantOverride("separation", 4);
			string marca = tarefa.Feita ? "✓" : "○";
			var sinal = Rotulo("Marca", marca, 12, tarefa.Feita ? Tema.Bom : new Color(ciano, 0.55f));
			sinal.AutowrapMode = TextServer.AutowrapMode.Off;
			sinal.SizeFlagsHorizontal = sinal.SizeFlagsVertical = SizeFlags.ShrinkBegin;
			h.AddChild(sinal);
			h.AddChild(Rotulo("Texto", tarefa.Texto, 12, new Color(0.88f, 0.98f, 1f)));
			v.AddChild(h);
		}
		if (quest.Rodape.Length > 0) v.AddChild(Rotulo("Rodape", quest.Rodape, 11, new Color(ciano, 0.7f)));
		return v;
	}

	/// <summary>(2026-12-14, o pedido 377) O robo le a letra e a cor no controle, nao no pacote do cliente.</summary>
	public List<(string Selo, string Titulo, string Rodape, List<(string Marca, Color Cor, string Texto)> Tarefas)> QuestsDesenhadas()
	{
		var saida = new List<(string, string, string, List<(string, Color, string)>)>();
		foreach (VBoxContainer v in _lista.GetChildren().OfType<VBoxContainer>())
		{
			var tarefas = new List<(string, Color, string)>();
			foreach (HBoxContainer h in v.GetChildren().OfType<HBoxContainer>())
				if (h.GetNodeOrNull<Label>("Marca") is { } m && h.GetNodeOrNull<Label>("Texto") is { } t)
					tarefas.Add((m.Text, m.GetThemeColor("font_color"), t.Text));
			string Ler(string nome) => v.GetNodeOrNull<Label>(nome)?.Text ?? "";
			saida.Add((Ler("Selo"), Ler("Titulo"), Ler("Rodape"), tarefas));
		}
		return saida;
	}

	private void AoDesenharNoPalco()
	{
		if (Varredura.IsVisibleInTree() && Varredura.Size.X > 0 && Varredura.Size.Y > 0 && Varredura.Material == Holograma.Material)
			EnsaiouDeTeste = true;
	}

	/// <summary>(2026-12-14, o pedido 377) A mesma arvore do HUD no lado escuro do palco, sem tomar a assinatura do cliente.</summary>
	public static void Ensaiar(Node2D pai, Vector2 onde)
	{
		var painel = new PainelDeQuests
		{
			_ensaio = true, Name = "QuestsDoEnsaio", CustomMinimumSize = new Vector2(216, 0),
			Position = onde - new Vector2(108, 54),
		};
		Tema.Aplicar(painel);
		pai.AddChild(painel);
		var corrida = new QuestAtiva((byte)OrigemDaQuest.SnakeWay, QuestsNaTela.TituloDaSnakeWay,
			QuestsNaTela.RodapeDaSnakeWay, [new TarefaDaQuest(QuestsNaTela.TarefaDaSnakeWay, false)]);
		painel.Refazer(new QuestsState([corrida]));
	}
}
