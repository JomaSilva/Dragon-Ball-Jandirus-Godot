using Godot;
using Jandirus.Net;

namespace Jandirus.Client;

public partial class GameClient
{
	// (2026-12-16, o pedido 412) Receber a oferta nao confirma nada. A escolha ainda volta ao servidor com o indice do botao.
	internal Quadro412? Ofertas412;
	internal Vestes412? Aparencia412;
	internal event Action? MundoMudou412;
	internal void ReceberMundo412(Quadro412 q)
	{
		// (2026-12-17, o pedido 426) A primeira oferta tambem traz a carteira, mesmo antes de abrir a loja.
		bool mudou = double.IsFinite(q.Zeni426) && Zeni != q.Zeni426 || double.IsFinite(q.Recursos426) && Recursos != q.Recursos426;
		if (double.IsFinite(q.Zeni426)) Zeni = q.Zeni426;
		if (double.IsFinite(q.Recursos426)) Recursos = q.Recursos426;
		Ofertas412 = q;
		MundoMudou412?.Invoke();
		if (mudou) CarteiraMudou?.Invoke();
	}
}

public partial class MenuJogo
{
	private static readonly (string Aba, string Nome)[] Lugares412 =
	[
		("crise", "Alertas do planeta"), ("faccao", "Organizações"), ("rancor", "Arqui-inimigo"),
		("cidade", "Cidade e lojas"), ("contratos", "Guilda de missões"), ("expedicao", "Exploração espacial"),
		("campanha", "História da raça"), ("raid", "Masmorras e incursões"), ("dojo", "Escolas de luta"),
		("liga", "Liga de torneios"), ("colecao", "Coleção e visuais"),
		("treino", "Rivais e treino"), ("alem", "Sagas e Outro Mundo"), ("viagem", "Viagens e naves"),
		("campo", "Vida selvagem"), ("oficina", "Base e fazenda"), ("mesa", "Cozinha e relíquias")
	];

	private bool _aberto412;
	private int _pagina412;
	private string _rascunho412 = "";
	private int _editor412 = -1;
	private const int PorPagina412 = 12;

	private void Reabrir412()
	{
		_assinaturas.Remove("World");
		if (_aba != "World" || !Visible) return;
		Redesenhar();
		_rolagemDaPagina.ScrollVertical = 0;
	}

	private void VerOferta412()
	{
		_editor412 = -1;
		_rascunho412 = "";
		if (!_aberto412) return;
		Reabrir412();
		if (GameClient.Instance?.Ofertas412 is not { Aba: "oficina" } q
			|| !q.Linhas.Any(l => l.Botao && l.Rotulo.StartsWith("Mudando para ", StringComparison.Ordinal))) return;

		// (2026-12-17, o pedido 420) So atualizar a oferta que pediu a mudanca, sem fechar o editor nem interromper a digitacao.
		GetTree().CreateTimer(5.4).Timeout += () =>
		{
			if (!IsInstanceValid(this) || !Visible || _aba != "World" || !_aberto412 || _editor412 >= 0) return;
			if (GameClient.Instance is { } cli && cli.Ofertas412 == q && q.Zona == cli.Zone.Hash)
				cli.SendVerbo("mundo412", "oficina");
		};
	}

	private static Button AcaoMundo412(Control onde, string legenda, Action executar, bool ativo = false)
	{
		var b = new Button
		{
			Text = Idioma.T(legenda), TooltipText = Idioma.T(legenda), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			CustomMinimumSize = new Vector2(0, 32), ClipText = true, FocusMode = Control.FocusModeEnum.None
		};
		if (ativo) b.AddThemeColorOverride("font_color", new Color("71e2dc"));
		b.Pressed += executar;
		onde.AddChild(b);
		return b;
	}

	private bool QuadroDoMundo412(GameClient cli)
	{
		if (!_aberto412)
		{
			AcaoMundo412(_conteudo, "Universo vivo   ·   Cidades, missões e torneios", () =>
			{
				_aberto412 = true;
				_pagina412 = 0;
				_editor412 = -1;
				cli.Ofertas412 = null;
				Reabrir412();
				cli.SendVerbo("mundo412", "crise");
			}, true);
			return false;
		}

		var q = cli.Ofertas412;
		var titulo = Lugares412.FirstOrDefault(x => x.Aba == q?.Aba).Nome ?? "Universo vivo";
		// (2026-12-17, o pedido 426) As duas listas rolam separadamente. Carteira e controles de pagina ficam sempre a vista.
		var corpo = MontarMundo426(cli, q, titulo);
		if (q == null)
		{
			Nota("Escolha uma atividade. Para rever uma saga, abra Sagas e Outro Mundo.", corpo);
			return true;
		}
		if (q.Zona != cli.Zone.Hash)
		{
			Nota("Você mudou de lugar. Atualize o painel.", corpo);
			AcaoMundo412(corpo, "Atualizar", () => cli.SendVerbo("mundo412", q.Aba));
			return true;
		}
		int paginas = Math.Max(1, (q.Linhas.Count + PorPagina412 - 1) / PorPagina412);
		_pagina412 = Math.Clamp(_pagina412, 0, paginas - 1);
		void Mudar(int d) { _pagina412 += d; _editor412 = -1; Reabrir412(); }
		if (paginas > 1)
		{
			var topo = Colunas(corpo, 3);
			Botao426(topo, "Página anterior", () => Mudar(-1)).Disabled = _pagina412 == 0;
			var pag = Letra426(topo, $"{_pagina412 + 1} / {paginas}", Tema.Texto);
			pag.HorizontalAlignment = HorizontalAlignment.Center;
			Botao426(topo, "Próxima página", () => Mudar(1)).Disabled = _pagina412 >= paginas - 1;
		}
		if (q.Aviso426.Length != 0)
		{
			var aviso = Bloco426(corpo, new Color("43232d"), new Color("a54d58"));
			Letra426(aviso, q.Aviso426, Coral426, 14, true).Name = "Aviso426";
			void ConferirSaldo() => aviso.GetParent<PanelContainer>().Visible = cli.Zeni == q.Zeni426;
			ConferirSaldo();
			Viva(ConferirSaldo);
		}
		if (_editor412 >= 0 && _editor412 < q.Linhas.Count)
		{
			int indice = _editor412;
			var l = q.Linhas[indice];
			Nota(l.Rotulo, corpo);
			Nota(l.Dica, corpo);
			var campo = new LineEdit { Name = "Escolha412", MaxLength = 96, Text = _rascunho412, SelectAllOnFocus = true };
			corpo.AddChild(campo);
			campo.TextChanged += v => _rascunho412 = v;
			void Enviar(string texto) => cli.SendVerbo("mundo412", $"{q.Nonce}|{indice}|{texto}");
			campo.TextSubmitted += Enviar;
			var botoes = Colunas(corpo, 2);
			AcaoMundo412(botoes, "Confirmar", () => Enviar(campo.Text));
			AcaoMundo412(botoes, "Cancelar", () => Mudar(0));
			campo.CallDeferred(Control.MethodName.GrabFocus);
			return true;
		}
		bool praca = Destinos426(cli, q, corpo);
		int inicio = _pagina412 * PorPagina412;
		for (int i = inicio; i < Math.Min(q.Linhas.Count, inicio + PorPagina412); i++)
		{
			int indice = i;
			var l = q.Linhas[i];
			if (!l.Botao)
			{
				// O quadro tambem carrega as duas frases de localizacao dos clientes antigos.
				if (praca && (l.Rotulo.StartsWith("Vá até o centro cívico. ", StringComparison.Ordinal)
					|| l.Rotulo.StartsWith("Praça de ", StringComparison.Ordinal) && l.Rotulo.Contains(" · célula "))) continue;
				bool tituloDeGrupo = i + 1 < q.Linhas.Count && q.Linhas[i + 1].Botao;
				Letra426(corpo, l.Rotulo, tituloDeGrupo ? Ouro426 : Tema.Texto, 13, true);
				continue;
			}
			var linha = new HBoxContainer();
			corpo.AddChild(linha);
			var botao = Botao426(linha, l.Rotulo, () =>
			{
				if (l.Dica.Length == 0) cli.SendVerbo("mundo412", $"{q.Nonce}|{indice}|");
				else { _editor412 = indice; _rascunho412 = ""; Reabrir412(); }
			});
			botao.Alignment = HorizontalAlignment.Left;
			botao.AutowrapMode = TextServer.AutowrapMode.WordSmart;
			if (q.Precos426.TryGetValue(i, out var preco))
			{
				var valor = Letra426(linha, "", Ouro426, 12);
				valor.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
				valor.CustomMinimumSize = new(112, 0);
				valor.HorizontalAlignment = HorizontalAlignment.Right;
				void Preco()
				{
					double saldo = preco.Recursos ? cli.Recursos : cli.Zeni;
					double falta = preco.Valor - saldo;
					string moeda = preco.Recursos ? "Recursos" : "Zeni";
					string aviso = preco.Recursos ? "Faltam {0} Recursos" : "Faltam {0} Zeni";
					string custo = $"{Numero426(preco.Valor)} {Idioma.T(moeda)}";
					valor.Text = falta > 0 ? string.Format(Idioma.T(aviso), Numero426(falta)) : custo;
					valor.TooltipText = custo;
					valor.AddThemeColorOverride("font_color", falta > 0 ? Coral426 : Ouro426);
				}
				Preco();
				Viva(Preco);
			}
		}
		if (q.Aba is "crise" or "faccao" or "rancor" && q.Linhas.Count <= 4 && q.Locais.Count == 0)
			Atalhos426(cli, corpo, q.Aba);
		return true;
	}

	// (2026-12-17, o pedido 426) Em tempos de paz, o painel de alertas tambem leva as atividades com uma miniatura do jogo.
	private void Atalhos426(GameClient cli, Control corpo, string aba)
	{
		Espaco(5, corpo);
		Letra426(corpo, "Atividades", Agua426, 14);
		var grade = Colunas(corpo, 2);
		void Atalho(string abaAlvo, string detalhe, string arte, string pose = "default")
		{
			string titulo = Lugares412.First(l => l.Aba == abaAlvo).Nome;
			var b = Botao426(grade, "", () => { _pagina412 = 0; cli.SendVerbo("mundo412", abaAlvo); });
			b.TooltipText = Idioma.T(titulo);
			var linha = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
			b.AddChild(linha);
			linha.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect, margin: 9);
			linha.AddThemeConstantOverride("separation", 10);
			linha.AddChild(new TextureRect
			{
				Texture = Miniaturas.Recortada($"res://Assets/Sprites/Misc/Objects/Technology/{arte}.tres", pose),
				CustomMinimumSize = new(42, 42), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
				MouseFilter = Control.MouseFilterEnum.Ignore
			});
			var info = new VBoxContainer
			{
				SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			linha.AddChild(info);
			Letra426(info, titulo, Ouro426, 13, true).MouseFilter = Control.MouseFilterEnum.Ignore;
			Letra426(info, detalhe, Tema.Texto, 12, true).MouseFilter = Control.MouseFilterEnum.Ignore;
			b.CustomMinimumSize = new(0, 89);
		}
		if (aba == "crise")
		{
			Atalho("cidade", "Encontre a praça e os serviços locais.", "Car", "walk_south");
			Atalho("contratos", "Veja missões e pedidos de moradores.", "Books");
			Atalho("treino", "Treine com seu rival.", "punchmachine");
			Atalho("expedicao", "Negocie rotas para outros mundos.", "rocketship", "stable");
		}
		else
		{
			Atalho("crise", "Procure uma ocupação em andamento.", "Locater");
			if (aba == "rancor") Atalho("faccao", "Encontre bases ocupadas.", "FactionBadge");
			else Atalho("rancor", "Confira quem quer uma revanche.", "Scouter", "walk_south");
		}
	}

	// (2026-12-17, o pedido 426) A navegacao usa as mesmas chaves das ofertas, sem reinterpretar os indices no cliente.
	private static readonly Color Agua426 = new("70e6df"), Ouro426 = new("ffcc64"), Coral426 = new("ff9a97");
	private static string Numero426(double valor)
	{
		var cultura = System.Globalization.CultureInfo.GetCultureInfo(Idioma.EmIngles ? "en-US" : "pt-BR");
		return valor.ToString(valor is > 0 and < .000001 ? "G" : "#,##0.######", cultura);
	}

	private static Label Letra426(Control pai, string texto, Color cor, int tamanho = 13, bool quebrar = false)
	{
		var l = Tema.Legenda(Idioma.T(texto), cor, tamanho);
		l.AddThemeConstantOverride("outline_size", 1);
		l.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
		l.VerticalAlignment = VerticalAlignment.Center;
		if (quebrar) l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		pai.AddChild(l);
		return l;
	}

	private static VBoxContainer Bloco426(Control pai, Color fundo, Color borda, int margem = 8)
	{
		var moldura = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		moldura.AddThemeStyleboxOverride("panel", Tema.Caixa(fundo, borda, margem));
		var corpo = new VBoxContainer();
		corpo.AddThemeConstantOverride("separation", 5);
		moldura.AddChild(corpo);
		pai.AddChild(moldura);
		return corpo;
	}

	private static Button Botao426(Control pai, string texto, Action acao, bool lateral = false, bool atual = false)
	{
		var b = AcaoMundo412(pai, texto, acao);
		b.CustomMinimumSize = new(0, lateral ? 25 : 29);
		b.AddThemeFontSizeOverride("font_size", 13);
		b.AddThemeConstantOverride("outline_size", 1);
		b.AddThemeColorOverride("font_color", atual ? Agua426 : Tema.Texto);
		b.AddThemeColorOverride("font_hover_color", Colors.White);
		if (lateral) b.Alignment = HorizontalAlignment.Left;
		void Estado(string nome, Color fundo, Color borda)
		{
			var caixa = Tema.Caixa(fundo, borda, lateral ? 2 : 5);
			caixa.SetCornerRadiusAll(4);
			caixa.ContentMarginLeft = caixa.ContentMarginRight = 9;
			if (atual) caixa.BorderWidthLeft = 3;
			b.AddThemeStyleboxOverride(nome, caixa);
		}
		Color baseNormal = atual ? new("17404c") : lateral ? Tema.PainelApagado : new("29364c");
		Estado("normal", baseNormal, atual ? Agua426 : lateral ? baseNormal : new("425572"));
		Estado("hover", new("324966"), Agua426);
		Estado("pressed", new("1a3444"), Agua426);
		Estado("disabled", Tema.Fundo, Tema.BordaApagada);
		return b;
	}

	private static VBoxContainer Lista426(Control pai, string nome)
	{
		var sc = new ScrollContainer
		{
			Name = nome, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
			SizeFlagsVertical = Control.SizeFlags.ExpandFill, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
		};
		var lista = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		lista.AddThemeConstantOverride("separation", 5);
		sc.AddChild(lista);
		pai.AddChild(sc);
		return lista;
	}

	private VBoxContainer MontarMundo426(GameClient cli, Quadro412? q, string titulo)
	{
		var cabeca = Bloco426(_conteudo, new("171f2e"), new("425572"), 6);
		var faixa = new HBoxContainer();
		faixa.AddThemeConstantOverride("separation", 12);
		cabeca.AddChild(faixa);
		Letra426(faixa, "Universo vivo", Tema.Destaque, 17);
		void Carteira(string moeda, Func<double> saldo, Color cor)
		{
			var v = Letra426(faixa, "", cor, 14);
			v.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
			void Atualizar()
			{
				v.Text = $"{Numero426(saldo())} {Idioma.T(moeda)}";
				v.TooltipText = v.Text;
			}
			Atualizar();
			Viva(Atualizar);
		}
		Carteira("Zeni", () => cli.Zeni, Ouro426);
		faixa.AddChild(new VSeparator());
		Carteira("Recursos", () => cli.Recursos, Agua426);
		var volta = Botao426(faixa, "Voltar ao planeta", () => { _aberto412 = false; _editor412 = -1; Reabrir412(); });
		volta.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
		volta.ClipText = false;
		var divisao = new HBoxContainer { CustomMinimumSize = new(0, 372) };
		divisao.AddThemeConstantOverride("separation", 8);
		_conteudo.AddChild(divisao);
		var lado = Bloco426(divisao, Tema.PainelApagado, Tema.Borda, 5);
		var painel = lado.GetParent<PanelContainer>();
		painel.CustomMinimumSize = new(207, 0);
		painel.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
		var lista = Lista426(lado, "Atividades426");
		lista.AddThemeConstantOverride("separation", 2);
		void Grupo(string nome, params string[] chaves)
		{
			Letra426(lista, Idioma.T(nome).ToUpperInvariant(), Tema.TextoFraco, 11);
			foreach (string chave in chaves)
			{
				var lugar = Lugares412.First(l => l.Aba == chave);
				bool atual = lugar.Aba == q?.Aba;
				var b = Botao426(lista, lugar.Nome, () => { _pagina412 = 0; cli.SendVerbo("mundo412", lugar.Aba); }, true, atual);
				if (atual) Callable.From(() =>
				{
					if (IsInstanceValid(b) && b.IsVisibleInTree()) lista.GetParent<ScrollContainer>().EnsureControlVisible(b);
				}).CallDeferred();
			}
		}
		Grupo("No planeta", "cidade", "contratos", "crise", "faccao", "rancor");
		Grupo("Aventuras", "campanha", "raid", "alem", "expedicao", "viagem");
		Grupo("Vida e treino", "dojo", "treino", "liga", "campo", "oficina", "mesa", "colecao");
		var parte = Bloco426(divisao, new("191f2d"), Tema.Borda, 9);
		var topo = new HBoxContainer();
		parte.AddChild(topo);
		Letra426(topo, titulo, Tema.Texto, 17);
		if (q != null && q.Zona == cli.Zone.Hash)
		{
			var atualizar = Botao426(topo, "Atualizar", () => cli.SendVerbo("mundo412", q.Aba));
			atualizar.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
			atualizar.ClipText = false;
		}
		return Lista426(parte, "Ofertas426");
	}

	// (2026-12-17, o pedido 426) O norte fica para cima, como no mapa. O rumo e a distancia saem da posicao local atual.
	private static string Rumo426(Vector2 delta)
	{
		string rumo = ((Mathf.RoundToInt(delta.Angle() / (Mathf.Pi / 4)) + 8) % 8) switch
		{
			0 => "Leste", 1 => "Sudeste", 2 => "Sul", 3 => "Sudoeste", 4 => "Oeste", 5 => "Noroeste", 6 => "Norte", _ => "Nordeste"
		};
		int n = Mathf.CeilToInt(delta.Length() / Jandirus.Core.World.ZoneCollision.TileSize);
		if (n == 0) return Idioma.T("Você chegou à praça.");
		return n == 1 ? string.Format(Idioma.T("1 bloco · {0}"), Idioma.T(rumo))
			: string.Format(Idioma.T("{0} blocos · {1}"), n, Idioma.T(rumo));
	}

	private bool Destinos426(GameClient cli, Quadro412 q, VBoxContainer corpo)
	{
		bool praca = false;
		var outros = new List<(Vector2 Pos, string Nome)>();
		foreach (var (p, nome) in q.Locais)
		{
			Vector2 alvo = new(p.X, p.Y);
			if (!alvo.IsFinite()) continue;
			if (!praca && q.Aba is ("cidade" or "contratos") && cli.EhPraca426(alvo))
			{
				Praca426(cli, q, corpo, alvo, nome);
				praca = true;
			}
			else outros.Add((alvo, nome));
		}
		if (outros.Count > 0)
		{
			var destinos = Bloco426(corpo, new("172c38"), new("305367"));
			Letra426(destinos, "Outros destinos", Agua426, 12);
			foreach (var (alvo, nome) in outros.Take(8))
			{
				var linha = new HBoxContainer();
				destinos.AddChild(linha);
				Letra426(linha, nome, Tema.Texto, 13, true);
				var texto = Letra426(linha, "", Agua426, 12);
				texto.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
				var pos = alvo / Jandirus.Core.World.ZoneCollision.TileSize;
				void Atualizar()
				{
					string rumo = World.Instancia?.PosicaoLocal is { } eu && !eu.IsEqualApprox(alvo) ? Rumo426(alvo - eu) : "";
					texto.Text = $"{rumo}    X {(int)pos.X}   Y {(int)pos.Y}";
				}
				Atualizar();
				Viva(Atualizar);
			}
		}
		return praca;
	}

	private void Praca426(GameClient cli, Quadro412 q, Control corpo, Vector2 alvo, string nome)
	{
		const float t = Jandirus.Core.World.ZoneCollision.TileSize;
		bool distante = q.Linhas.Any(l => l.Rotulo.StartsWith("Vá até o centro cívico. ", StringComparison.Ordinal));
		var cartao = Bloco426(corpo, new("142937"), new("386278"), 9);
		var linha = new HBoxContainer();
		linha.AddThemeConstantOverride("separation", 15);
		cartao.AddChild(linha);
		float lado = distante ? 136 : 48;
		var radar = new Control { CustomMinimumSize = new(lado, lado), MouseFilter = Control.MouseFilterEnum.Ignore };
		linha.AddChild(radar);
		var detalhes = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
		detalhes.AddThemeConstantOverride("separation", 4);
		linha.AddChild(detalhes);
		if (distante) Letra426(detalhes, "Centro cívico mais próximo", Agua426, 12);
		Letra426(detalhes, nome, Tema.Texto, distante ? 19 : 15, true);
		var distancia = Letra426(detalhes, "", Ouro426, distante ? 16 : 13);
		distancia.Name = "Distancia426";
		string xy = $"X {(int)(alvo.X / t)}    Y {(int)(alvo.Y / t)}";
		if (distante) Letra426(detalhes, xy, new Color("b0c4df"), 12);
		var marcar = Botao426(distante ? detalhes : linha, "Marcar praça", () =>
		{
			if (q.Zona != cli.Zone.Hash) return;
			cli.Marcar426(cli.Marca426 == alvo ? null : alvo);
			Reabrir412();
		}, atual: cli.Marca426 == alvo);
		if (cli.Marca426 == alvo) marcar.Text = marcar.TooltipText = Idioma.T("Desmarcar praça");
		if (!distante)
		{
			marcar.ClipText = false;
			marcar.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
			marcar.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
		}
		bool? estava = null;
		Vector2? vetor = null;
		radar.Draw += () => Radar426(radar, vetor);
		void Atualizar()
		{
			if (q.Zona != cli.Zone.Hash || World.Instancia?.PosicaoLocal is not { } pos)
			{
				distancia.Text = Idioma.T("Localização indisponível");
				return;
			}
			Vector2 delta = alvo - pos;
			if (vetor is { } v && v.IsEqualApprox(delta)) return;
			vetor = delta;
			radar.QueueRedraw();
			bool perto = delta.Length() <= 6 * t;
			distancia.Text = perto ? $"{Idioma.T("No centro cívico")}    ·    {xy}" : Rumo426(delta);
			if (estava.HasValue && estava != perto && _editor412 < 0 && q == cli.Ofertas412 && _aberto412 && _aba == "World")
				cli.SendVerbo("mundo412", q.Aba);
			estava = perto;
		}
		Atualizar();
		Viva(Atualizar);
		if (!distante) return;
		var legenda = new HBoxContainer();
		cartao.AddChild(legenda);
		Letra426(legenda, "●  " + Idioma.T("Você"), Agua426, 12);
		Letra426(legenda, "◆  " + Idioma.T("Praça"), Ouro426, 12);
		Letra426(cartao, "Chegue a até 6 blocos do centro para usar os serviços.", Tema.Texto, 13, true);
		if (q.Aba != "cidade") return;
		var servicos = Bloco426(corpo, Tema.PainelClaro, Tema.Borda, 8);
		Letra426(servicos, "Serviços na praça", Tema.Destaque, 13);
		var itens = Colunas(servicos, 3);
		foreach (string item in new[] { "Imóveis e lojas", "Hospital e academia", "Prefeitura e fretes" })
			Letra426(itens, item, Tema.Texto, 12, true);
	}

	private static void Radar426(Control tela, Vector2? delta)
	{
		float r = Mathf.Min(tela.Size.X, tela.Size.Y) / 2 - 3;
		if (r < 5) return;
		Vector2 c = tela.Size / 2;
		tela.DrawCircle(c, r, new Color("0d1927"));
		for (int i = 1; i <= 3; i++) tela.DrawArc(c, i * r / 3, 0, Mathf.Tau, 72, new Color("315267"), 1, true);
		for (int i = 0; i < 16; i++)
		{
			var raio = Vector2.Right.Rotated(i * Mathf.Pi / 8);
			tela.DrawLine(c + raio * (i % 4 == 0 ? 0 : r - 4), c + raio * r, new Color("376076"), 1, true);
		}
		if (r >= 32) tela.DrawString(ThemeDB.FallbackFont, c + new Vector2(-4, -r + 13), "N", HorizontalAlignment.Left, -1, 11, Tema.Texto);
		if (delta is not { } v) return;
		float d = Mathf.Min(r * .69f, v.Length() / Jandirus.Core.World.ZoneCollision.TileSize * r / 9f);
		Vector2 alvo = c + v.Normalized() * d;
		if (d > 14) tela.DrawDashedLine(c, alvo, Agua426, 2, 4);
		tela.DrawCircle(c, 8, new Color("26646e"));
		tela.DrawCircle(c, 4, Agua426);
		tela.DrawCircle(alvo, 9, new Color("ffbd543d"));
		tela.DrawColoredPolygon([alvo + new Vector2(0, -7), alvo + new Vector2(6, 0), alvo + new Vector2(0, 7), alvo + new Vector2(-6, 0)], Ouro426);
	}
}
