using Godot;
using Jandirus.Core.Skills;
using Jandirus.Net;

namespace Jandirus.Client;

// (2026-12-19, o pedido 453) As seis entradas do indice ficam ligadas a mesma pagina.
// Ela guarda o teclado, a busca e o caminho de rolar entre os comandos, inclusive nos dois monitores.
public partial class MenuJogo
{
	internal int IndiceAdmin453 { get; private set; }
	private readonly VBoxContainer?[] _capitulos453 = new VBoxContainer?[6];
	private bool _observaAdmin453, _pediOnline453;
	private string _filtroDePessoas453 = "", _filtroDeContas453 = "";
	private int _pessoa453;
	private LineEdit? _procurarConta453;
	private static readonly Color OuroAdmin453 = new("ffbc50"), GeloAdmin453 = new("71dbfe");

	private void AreaDoAdmin453(int i, (string Grupo, List<Verbo> Verbos)[] grupos, Action montar)
	{
		var pagina = _conteudo;
		var coluna = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		coluna.AddThemeConstantOverride("separation", 9);
		coluna.SetMeta("area_admin453", i);
		if (i == 5)
		{
			void Altura() => coluna.CustomMinimumSize = new Vector2(0, _rolagemDaPagina.Size.Y);
			AcompanharAltura453(coluna, Altura);
		}
		_capitulos453[i] = coluna;
		pagina.AddChild(coluna);
		_conteudo = coluna;
		try
		{
			montar();
			foreach (var (grupo, verbos) in grupos)
			{
				int area = grupo switch
				{
					"Punir" => 1,
					"Planeta" => 2,
					"Torneio" or "Bills e Whis" => 3,
					"Mundo e servidor" or Diversos => 4,
					_ => 0,
				};
				if (i != area) continue;
				var corpo = Cartao(grupo);
				corpo.GetParent().SetMeta("grupo", grupo);
				Control pai = verbos.Count >= 2 ? Colunas(corpo) : corpo;
				foreach (var v in verbos) pai.AddChild(BotaoComDescricao(BotaoDe(v), v.Descricao));
			}
		}
		finally { _conteudo = pagina; }
	}

	// Destacar e encaixar movem o menu entre janelas. Cada entrada na arvore
	// tem uma inscricao propria e a saida correspondente desfaz somente essa inscricao.
	private void AcompanharAltura453(Control no, Action atualizar)
	{
		void Entrou()
		{
			_rolagemDaPagina.Resized += atualizar;
			atualizar();
		}
		no.TreeEntered += Entrou;
		no.TreeExiting += () => _rolagemDaPagina.Resized -= atualizar;
		if (no.IsInsideTree()) Entrou();
	}

	private bool AdminAberto453() => _aba == Verbos.Admin && Visible && _busca.Text.Trim().Length == 0
		&& _atributos.Tem(Protocol.Poder.Admin);

	private void AtualizarSecaoAdmin453()
	{
		if (_observaAdmin453 || _aba != Verbos.Admin) return;
		_observaAdmin453 = true;
		_rolagemDaPagina.GetVScrollBar().ValueChanged += _ => LerAlturaAdmin453();
	}

	private void LerAlturaAdmin453()
	{
		if (!AdminAberto453()) return;
		var barra = _rolagemDaPagina.GetVScrollBar();
		int i = 0;
		for (int j = 1; j < _capitulos453.Length; j++)
		{
			var c = _capitulos453[j];
			if (c == null || !IsInstanceValid(c) || !c.IsVisibleInTree() || c.Position.Y <= 0) return;
			if (c.Position.Y <= barra.Value + 2 || j == 5 && barra.Value + barra.Page >= barra.MaxValue - 1) i = j;
		}
		if (i == IndiceAdmin453) return;
		IndiceAdmin453 = i;
		Realcar453();
	}

	internal void SelecionarAdmin453(int i)
	{
		if (!AdminAberto453() || i is < 0 or > 5) return;
		IndiceAdmin453 = i;
		Realcar453();
		if (i == 0) _rolagemDaPagina.ScrollVertical = 0;
		else Callable.From(() =>
		{
			if (!AdminAberto453() || _capitulos453[i] is not { } c || !IsInstanceValid(c) || !c.IsVisibleInTree()) return;
			_rolagemDaPagina.ScrollVertical = (int)c.Position.Y;
			LerAlturaAdmin453();
		}).CallDeferred();
	}

	private static Button AcaoAdmin453(string texto, bool perigo = false)
	{
		var b = new Button
		{
			Text = texto, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			CustomMinimumSize = new Vector2(0, 34), FocusMode = Control.FocusModeEnum.None,
		};
		b.AddThemeFontSizeOverride("font_size", 13);
		b.AddThemeStyleboxOverride("normal", Tema.Caixa(new Color(perigo ? "512934" : "203552"), new Color(perigo ? "884449" : "416080"), 6));
		b.AddThemeStyleboxOverride("hover", Tema.Caixa(new Color(perigo ? "67363b" : "2a4763"), perigo ? Tema.Perigo : GeloAdmin453, 6));
		b.AddThemeStyleboxOverride("pressed", Tema.Caixa(new Color("101a29"), perigo ? Tema.Perigo : GeloAdmin453, 6));
		b.AddThemeStyleboxOverride("disabled", Tema.Caixa(Tema.PainelApagado, Tema.BordaApagada, 6));
		b.AddThemeColorOverride("font_color", new Color(perigo ? "ffb4ad" : "d7edff"));
		return b;
	}

	private static LineEdit FiltroAdmin453(string dica, string atual) => new()
	{
		PlaceholderText = dica, Text = atual, ClearButtonEnabled = true, MaxLength = 64,
		SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
	};

	private static Label NomeAdmin453(string nome, int tamanho, Color cor)
	{
		var l = new Label
		{
			Text = nome, AutoTranslateMode = Node.AutoTranslateModeEnum.Disabled, TooltipText = nome,
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
		};
		l.AddThemeFontSizeOverride("font_size", tamanho);
		l.AddThemeColorOverride("font_color", cor);
		return l;
	}

	// A lista chega do servidor com id, nome e zona. Nao e o alvo da luta. Nenhuma acao rapida muda cli.AlvoId.
	// O id precisa continuar na lista quando se confirma. O servidor valida todo verbo, inclusive se a pessoa saiu.
	private void JogadoresAdmin453(GameClient cli)
	{
		if (!_pediOnline453) { _pediOnline453 = true; cli.SendVerbo("admin_online"); }
		// Reservar uma tela para a ficha. O alvo da luta aparece na rolagem e nao se confunde com a pessoa selecionada.
		var painel = new HBoxContainer();
		void Altura()
		{
			float altura = _rolagemDaPagina.Size.Y;
			painel.CustomMinimumSize = new Vector2(0, Math.Max(414f, altura > 0 ? altura - 2 : 474f));
		}
		AcompanharAltura453(painel, Altura);
		painel.AddThemeConstantOverride("separation", 13);
		_conteudo.AddChild(painel);

		var lado = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsStretchRatio = 0.8f };
		lado.AddThemeConstantOverride("separation", 8);
		painel.AddChild(lado);
		var topo = new HBoxContainer();
		var total = Titulo("Jogadores", Tema.Texto, 17);
		total.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
		total.VerticalAlignment = VerticalAlignment.Center;
		topo.AddChild(total);
		var atualizar = AcaoAdmin453("Atualizar jogadores");
		atualizar.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
		atualizar.Pressed += () => cli.SendVerbo("admin_online");
		topo.AddChild(atualizar);
		lado.AddChild(topo);
		var filtro = FiltroAdmin453("Nome ou planeta", _filtroDePessoas453);
		filtro.SetMeta("filtro_jogador453", true);
		lado.AddChild(filtro);
		var rol = new ScrollContainer
		{
			HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
			SizeFlagsVertical = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 165),
		};
		lado.AddChild(rol);
		var lista = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		lista.AddThemeConstantOverride("separation", 5);
		rol.AddChild(lista);
		var vazio = Nota(cli.Online.Count == 0 ? "pedindo a lista ao servidor..." : "Nenhum jogador encontrado.", lista);

		var corpo = Cartao("Personagem selecionado", painel);
		corpo.AddThemeConstantOverride("separation", 9);
		var topoDaFicha = new HBoxContainer();
		topoDaFicha.AddThemeConstantOverride("separation", 10);
		corpo.AddChild(topoDaFicha);
		var legenda = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
		topoDaFicha.AddChild(legenda);
		var nome = NomeAdmin453("", 21, Tema.Texto);
		var local = NomeAdmin453("", 13, GeloAdmin453);
		legenda.AddChild(nome);
		legenda.AddChild(local);

		var dados = new VBoxContainer();
		corpo.AddChild(dados);
		var barras = Colunas(dados);
		VitalVivo("Vida", barras, cli.Sheet, f =>
		{
			double vida = Hud.VidaNaTela(f);
			return new Vital($"{vida:0}%", vida / 100, Tema.Bom, null);
		});
		VitalVivo("Ki", barras, cli.Sheet, f => new Vital($"{f.RazaoDeKi * 100:0}%", f.RazaoDeKi, GeloAdmin453, null, f.TrilhoDeKi));
		// O BP pode estar oculto. Nesse caso so se mostra o vigor do proprio personagem.
		var medidor = Linha("BP base", "", GeloAdmin453, dados);
		var tipo = medidor.GetChild<Label>(0);
		var valor = medidor.GetChild<Label>(1);
		void Medida()
		{
			var f = cli.Sheet;
			bool oculto = double.IsNaN(f.BP);
			tipo.Text = oculto ? "Vigor" : "BP base";
			valor.Text = oculto ? $"{f.RazaoDeVigor * 100:0}%" : Lido(f.BP);
		}
		Medida();
		Viva(Medida);
		var lembrete = Nota("Ver ficha mostra os dados do jogador no chat do administrador.", corpo);
		var titulo = Tema.Rotulo("Ações rápidas");
		corpo.AddChild(titulo);
		var acoes = Colunas(corpo);
		var rodape = new HBoxContainer();
		var revisao = new VBoxContainer { Visible = false };
		revisao.SetMeta("revisao453", true);
		revisao.AddThemeConstantOverride("separation", 8);
		corpo.AddChild(revisao);
		var espaco = new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
		corpo.AddChild(espaco);
		corpo.AddChild(rodape);

		var membros = new List<(GameClient.OnlineInfo Pessoa, Button Botao)>();
		Control? foto = null;
		GameClient.OnlineInfo atual = default;
		void Cancelar()
		{
			revisao.Visible = false;
			acoes.Visible = rodape.Visible = true;
			foreach (Node n in revisao.GetChildren()) { revisao.RemoveChild(n); n.QueueFree(); }
		}
		void Mostrar(GameClient.OnlineInfo o)
		{
			Cancelar();
			atual = o;
			_pessoa453 = o.Id;
			if (foto != null) { topoDaFicha.RemoveChild(foto); foto.QueueFree(); foto = null; }
			bool tem = o.Id != 0;
			nome.Text = nome.TooltipText = tem ? o.Nome : Idioma.T("Sem seleção");
			local.Text = local.TooltipText = tem ? $"{Lugar453(o.Onde)}  ·  #{o.Id}" : "";
			corpo.SetMeta("jogador453", o.Id);
			dados.Visible = tem && o.Id == cli.LocalId;
			lembrete.Visible = tem && !dados.Visible;
			titulo.Visible = acoes.Visible = rodape.Visible = tem;
			if (tem)
			{
				foto = Retrato(o.Nome, 2);
				if (o.Id == cli.LocalId && foto.GetNodeOrNull<Label>("SemFoto") is { } semFoto)
				{
					semFoto.Visible = false;
					foto.TooltipText = "";
					foto.AddChild(new RostoNoPainel { Scale = new Vector2(.78f, .78f), TextureFilter = Control.TextureFilterEnum.Nearest });
				}
				topoDaFicha.AddChild(foto);
				topoDaFicha.MoveChild(foto, 0);
			}
			foreach (var (p, item) in membros) item.SetPressedNoSignal(p.Id == o.Id);
			foreach (var b in rodape.GetChildren().OfType<Button>())
				if (b.HasMeta("rapida453")) b.Disabled = o.Id == cli.LocalId;
		}

		void Rever(string texto, string verbo, string dica)
		{
			if (atual.Id == 0) return;
			Cancelar();
			var pessoa = atual;
			bool perigo = verbo == "admin_expulsar";
			bool Pode() => AdminAberto453() && pessoa == atual && cli.Online.Any(o => o.Id == pessoa.Id && o.Nome == pessoa.Nome);
			void Enviar(string argumento)
			{
				if (!Pode()) return;
				cli.SendVerbo(verbo, pessoa.Id + argumento);
				Cancelar();
			}
			if (verbo == "admin_ficha") { Enviar(""); return; }
			acoes.Visible = rodape.Visible = false;
			revisao.Visible = true;
			revisao.AddChild(Titulo(texto, perigo ? Tema.Perigo : OuroAdmin453, 16));
			Nota(dica, revisao);
			Func<string> argumento = () => "";
			if (verbo == "admin_marco")
			{
				var numero = new SpinBox { MinValue = 1, MaxValue = 100, Step = 1, Value = 1, Rounded = true };
				revisao.AddChild(numero);
				argumento = () => { numero.Apply(); return $"|{(int)numero.Value}"; };
			}
			if (verbo == "admin_forma")
			{
				var formas = Jandirus.Core.Forms.Catalogo.Todas.ToList();
				var combo = new OptionButton { FitToLongestItem = false };
				foreach (var forma in formas) combo.AddItem(forma.Nome);
				revisao.AddChild(combo);
				argumento = () => "|" + formas[combo.Selected].Id;
			}
			var linha = new HBoxContainer();
			revisao.AddChild(linha);
			var cancelar = AcaoAdmin453("Cancelar");
			cancelar.Pressed += Cancelar;
			linha.AddChild(cancelar);
			var confirmar = AcaoAdmin453("Confirmar", perigo);
			confirmar.Pressed += () => Enviar(argumento());
			linha.AddChild(confirmar);
		}
		void DarAcao(Control pai, string texto, string verbo, string dica)
		{
			var b = AcaoAdmin453(texto, verbo == "admin_expulsar");
			b.SetMeta("rapida453", verbo);
			b.TooltipText = dica;
			b.Pressed += () => Rever(texto, verbo, dica);
			pai.AddChild(b);
		}
		DarAcao(acoes, "Ver ficha", "admin_ficha", "Mostra a ficha completa no chat do administrador.");
		DarAcao(acoes, "Curar", "admin_curar", "Restaura a vida e os membros. Não revive.");
		DarAcao(acoes, "Ir até", "admin_ir", "Você vai até o jogador selecionado.");
		DarAcao(acoes, "Trazer", "admin_trazer", "Traz o jogador selecionado até você.");
		DarAcao(acoes, "Dar marcos", "admin_marco", "Escolha uma quantidade de 1 a 100.");
		DarAcao(acoes, "Forçar forma", "admin_forma", "Aplica a forma escolhida ao jogador selecionado.");
		DarAcao(acoes, "Reviver", "admin_reviver", "Revive o jogador selecionado.");
		DarAcao(acoes, "Voltar ao início", "admin_spawn_alvo", "Devolve o jogador ao seu ponto inicial.");
		var buscar = AcaoAdmin453("Buscar conta");
		buscar.Pressed += () =>
		{
			if (!AdminAberto453() || atual.Id == 0 || _procurarConta453 is not { } campo || !IsInstanceValid(campo)) return;
			// O nome serve apenas de filtro. Nao e a identidade da conta nem um alvo de punicao.
			campo.Text = atual.Nome;
			campo.EmitSignal(LineEdit.SignalName.TextChanged, campo.Text);
			SelecionarAdmin453(1);
		};
		rodape.AddChild(buscar);
		DarAcao(rodape, "Expulsar", "admin_expulsar", "Encerra a sessão do jogador. Ele poderá entrar novamente.");

		var normal = Tema.Caixa(new Color("1a293e"), new Color("314963"), 8);
		var marcado = Tema.Caixa(new Color("423527"), OuroAdmin453, 8);
		marcado.BorderWidthLeft = 3;
		marcado.ContentMarginLeft = normal.ContentMarginLeft = 55;
		var hover = Tema.Caixa(new Color("23374b"), GeloAdmin453, 8); hover.ContentMarginLeft = 55;
		foreach (var o in cli.Online.OrderByDescending(p => p.Id == cli.LocalId).ThenBy(p => p.Nome))
		{
			var b = new Button
			{
				ToggleMode = true, FocusMode = Control.FocusModeEnum.None, Alignment = HorizontalAlignment.Left,
				Text = o.Nome + (o.Id == cli.LocalId ? "  " + Idioma.T("(você)") : "") + "\n" + Lugar453(o.Onde) + "  ·  #" + o.Id,
				AutoTranslateMode = Node.AutoTranslateModeEnum.Disabled, ClipText = true, CustomMinimumSize = new Vector2(0, 54),
				TooltipText = o.Nome + "  ·  " + Lugar453(o.Onde) + "  ·  #" + o.Id,
			};
			b.AddThemeFontSizeOverride("font_size", 14);
			b.AddThemeStyleboxOverride("normal", normal);
			b.AddThemeStyleboxOverride("hover", hover);
			b.AddThemeStyleboxOverride("pressed", marcado);
			b.AddThemeStyleboxOverride("hover_pressed", marcado);
			b.AddThemeColorOverride("font_pressed_color", OuroAdmin453);
			b.AddThemeColorOverride("font_hover_pressed_color", OuroAdmin453);
			var mini = new Control
			{
				Position = new Vector2(7, 6), Size = new Vector2(42, 42), ClipContents = true,
				MouseFilter = Control.MouseFilterEnum.Ignore,
			};
			b.AddChild(mini);
			if (o.Id == cli.LocalId)
				mini.AddChild(new RostoNoPainel { Scale = new Vector2(.42f, .42f), TextureFilter = Control.TextureFilterEnum.Nearest });
			else
			{
				var avatar = Retrato(o.Nome, 1);
				mini.AddChild(avatar);
				IgnorarMouse(avatar);
			}
			b.Pressed += () => Mostrar(o);
			membros.Add((o, b));
			lista.AddChild(b);
		}

		void Filtrar(string t)
		{
			_filtroDePessoas453 = t;
			string termo = t.Trim();
			foreach (var (_, b) in membros) b.Visible = b.Text.Contains(termo, StringComparison.OrdinalIgnoreCase);
			var candidatas = membros.Where(p => p.Botao.Visible).ToList();
			total.Text = $"{Idioma.T("Jogadores")}  ({candidatas.Count})";
			total.AutoTranslateMode = Node.AutoTranslateModeEnum.Disabled;
			vazio.Visible = candidatas.Count == 0;
			Mostrar(candidatas.FirstOrDefault(p => p.Pessoa.Id == _pessoa453, candidatas.FirstOrDefault()).Pessoa);
		}
		filtro.TextChanged += Filtrar;
		Filtrar(_filtroDePessoas453);
	}
}
