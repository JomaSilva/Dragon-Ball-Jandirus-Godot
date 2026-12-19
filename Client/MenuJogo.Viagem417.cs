using Godot;
using Jandirus.Core.World;
using Jandirus.Net;

namespace Jandirus.Client;

public partial class World
{
	internal int LadoDaCarta417(string nome) => _catalogo?.Get(ZoneKey.Premade(nome))?.W ?? 500;
}

public partial class MenuJogo
{
	// (2026-12-16, o pedido 417) Mantem os filtros nas duas escalas. Fechar a aba comeca uma pesquisa limpa.
	private static void OpcoesViagem417(VBoxContainer cartao, GameClient cli, MapaEstelar carta, TelaDoSistema sistema)
	{
		var linha = new HFlowContainer();
		cartao.AddChild(linha);
		OptionButton Escolha(params string[] rotulos)
		{
			var menu = new OptionButton();
			foreach (string texto in rotulos) menu.AddItem(Idioma.T(texto));
			linha.AddChild(menu);
			return menu;
		}
		var g = Escolha("Gravidade", "Até 5 G", "6 a 15 G", "16 a 40 G", "Acima de 40 G");
		var lado = Escolha("Tamanho", "Até 299 tiles", "300 a 500 tiles", "Mais de 500 tiles");
		var tem = Escolha("Conteúdo", "Cidades", "Fauna", "Gerado sem cidade");
		void Filtrar(long indice)
		{
			var filtro = new FiltroDeViagem417(g.Selected, lado.Selected, tem.Selected);
			bool Aceita(PlanetaNoEspaco p) => !p.Premade ? filtro.Aceita(p, 0, 0)
				: filtro.Aceita(p, Planetas.Catalogo?.De(p.Nome).Gravidade ?? 1, World.Instancia?.LadoDaCarta417(p.Nome) ?? 500);
			Func<PlanetaNoEspaco, bool>? ativo = filtro == default ? null : Aceita;
			carta.Filtrar417(ativo);
			sistema.Filtrar417(ativo);
		}
		g.ItemSelected += Filtrar;
		lado.ItemSelected += Filtrar;
		tem.ItemSelected += Filtrar;
		var minhas = MapaEstelar.Estado417(cli)?.Capitais417.Where(c => c.TemCeu).ToArray();
		if (minhas is not { Length: > 0 }) return;
		var nav = Escolha("Minhas capitais");
		foreach (var c in minhas) nav.AddItem(c.Pane ? Idioma.T($"Capital #{c.Id} · avariada") : $"Capital #{c.Id}");
		nav.ItemSelected += indice =>
		{
			if (indice == 0) return;
			int id = minhas[(int)indice - 1].Id;
			nav.Select(0);
			if (MapaEstelar.Estado417(cli) is not { } v) return;
			foreach (var c in v.Capitais417)
			{
				if (c.Id != id || !c.TemCeu) continue;
				sistema.VoltarParaCarta417();
				carta.VerCapital417(c);
				return;
			}
		};
	}
}

public partial class TelaDoSistema
{
	private Func<PlanetaNoEspaco, bool>? _filtro417;
	internal void VoltarParaCarta417() { if (Visible) PediuVoltar?.Invoke(); }
	private bool Visivel417(int k) => _sis.NaCarta(k) && (_filtro417 == null || _filtro417(_sis.Planeta(k)));
	internal void Filtrar417(Func<PlanetaNoEspaco, bool>? filtro)
	{
		_filtro417 = filtro;
		if (_tem && _alvo is { } k && k >= 0 && !Visivel417(k))
		{
			_alvo = null;
			SelecaoMudou?.Invoke();
		}
		QueueRedraw();
	}
}

public partial class MapaEstelar
{
	private Func<PlanetaNoEspaco, bool>? Filtro417;

	internal static Vestes412? Estado417(GameClient? cli)
	{
#if DEBUG
		if (Mostruario417 != null) return Mostruario417;
#endif
		return cli?.Aparencia412;
	}

	internal void Filtrar417(Func<PlanetaNoEspaco, bool>? filtro)
	{
		Filtro417 = filtro;
		_blocosQuandoEnquadrei = -1;
		if (Selecionado is { } p && filtro != null && !filtro(p))
		{
			Selecionado = null;
			SelecaoMudou?.Invoke();
		}
		QueueRedraw();
	}

	internal void VerCapital417(Capital417 c)
	{
		_centro = new Vector2(c.Ceu.X, c.Ceu.Y);
		_escala = Mathf.Clamp(0.02f, EscalaMin, EscalaMax);
		Selecionado = null;
		SistemaSelecionado = null;
		SelecaoMudou?.Invoke();
		QueueRedraw();
	}

	// (2026-12-16, o pedido 417) Mesmo losango nas duas escalas. A borda escura mantem a leitura sobre os discos claros dos planetas.
	internal static void CapitalNoMapa417(Control mapa, Vector2 q, Capital417 c)
	{
		Color tinta = c.Pane ? new Color("ff9355") : new Color("52f4de");
		Vector2 x = new(6, 0), y = new(0, 8);
		mapa.DrawColoredPolygon([q - y, q + x, q + y, q - x], tinta);
		mapa.DrawPolyline([q - y, q + x, q + y, q - x, q - y], Colors.Black, 1.5f, true);
		mapa.DrawCircle(q, 2.2f, Colors.Black);
		string nome = c.Pane ? $"! #{c.Id}" : $"#{c.Id}";
		Vector2 onde = q + new Vector2(9, -3);
		mapa.DrawStringOutline(ThemeDB.FallbackFont, onde, nome, HorizontalAlignment.Left, -1, 12, 3, Colors.Black);
		mapa.DrawString(ThemeDB.FallbackFont, onde, nome, HorizontalAlignment.Left, -1, 12, tinta);
	}

	private void DesenharCapitais417()
	{
		if (Estado417(GameClient.Instance) is not { Capitais417.Count: > 0 } v) return;
		var porPonto = new Dictionary<Vec2, int>();
		foreach (var c in v.Capitais417)
		{
			if (!c.TemCeu) continue;
			Vector2 q = ParaTela(new Vector2(c.Ceu.X, c.Ceu.Y));
			if (!new Rect2(Vector2.Zero, Size).HasPoint(q)) continue;
			int fila = porPonto.GetValueOrDefault(c.Ceu);
			porPonto[c.Ceu] = fila + 1;
			CapitalNoMapa417(this, q + new Vector2(0, -12 - 17 * fila), c);
		}
	}
}

public partial class MapaDoLugarNaTela
{
	private void DesenharCapitais417()
	{
		if (_mapa == null || GameClient.Instance is not { } cli || MapaEstelar.Estado417(cli) is not { } estado || estado.Zona != cli.Zone.Hash) return;
		int w = _mapa.LarguraEmTiles, h = _mapa.AlturaEmTiles;
		if (w <= 0 || h <= 0) return;
		foreach (var c in estado.Capitais417)
		{
			if (!c.Aqui) continue;
			var (u, v, fora) = MapaDoLugar.Marcador(c.Local, w, h);
			if (fora) continue;
			if (_recorte is { } janela)
			{
				u = (u * w / _mapa.Bloco - janela.Position.X) / janela.Size.X;
				v = (v * h / _mapa.Bloco - janela.Position.Y) / janela.Size.Y;
			}
			if (u is >= 0 and <= 1 && v is >= 0 and <= 1)
				MapaEstelar.CapitalNoMapa417(this, _retangulo.Position + new Vector2(u, v) * _retangulo.Size, c);
		}
	}
}
