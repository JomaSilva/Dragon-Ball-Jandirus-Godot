using Godot;
using Jandirus.Net;

namespace Jandirus.Client;

// (2026-12-20, o pedido 476) A lente fica no HUD. O servidor decide o que o aparelho le.
// A camera e o corpo interpolado decidem onde fica a ponta da seta em cada quadro.
internal partial class VisorScouter : Control
{
	internal readonly record struct Etiqueta(int Corpo, string Texto, bool Borda, Vector2 Rumo, Rect2 Caixa, int Quantidade = 1, int Grupo = -1);
	internal IReadOnlyList<Etiqueta> Etiquetas => _etiquetas;
	private readonly List<Etiqueta> _etiquetas = [];
	private readonly List<Rect2> _paineis = [];
	private readonly Dictionary<int, (double Bp, string Texto)> _numeros = [];
	private static readonly Color Ouro = new("ffe859"), Claro = new("fff393"), Sombra = new("192813ed");
	private readonly Vector2[] _ponta = new Vector2[3];
	private readonly Vector2[] _contorno = new Vector2[3];
	private readonly HashSet<int> _ocupadas = [];

	public override void _Process(double delta)
	{
		bool ativo = GameClient.Instance is { Connected: true, VisorScouter: true } cli && cli.Atributos.Tem(Protocol.Poder.Scouter);
		if (Visible != ativo)
		{
			Visible = ativo;
			_etiquetas.Clear();
			_numeros.Clear();
			foreach (var grupo in _grupos) grupo.Limpar();
		}
		if (ativo) QueueRedraw();
	}

	private void Grade()
	{
		DrawRect(new Rect2(Vector2.Zero, Size), new Color("50c06122"));
		Color fina = new("a9ff9c21"), forte = new("adff9740");
		const int passo = 13;
		for (int i = 0; i * passo < Size.X; i++)
			DrawLine(new Vector2(i * passo, 0), new Vector2(i * passo, Size.Y), i % 5 == 0 ? forte : fina);
		for (int i = 0; i * passo < Size.Y; i++)
			DrawLine(new Vector2(0, i * passo), new Vector2(Size.X, i * passo), i % 5 == 0 ? forte : fina);
	}

	private void Reservar(Rect2? painel)
	{
		if (painel is { } r && r.HasArea()) _paineis.Add(r.Grow(3));
	}

	public override void _Draw()
	{
		_etiquetas.Clear();
		foreach (var grupo in _grupos) grupo.Limpar();
		_paineis.Clear();
		_ocupadas.Clear();
		if (GameClient.Instance is not { Connected: true, VisorScouter: true } cli || World.Instancia is not { } mundo
			|| !mundo.LugarMontado.Zona.Equals(cli.Zone) || mundo.PosicaoLocal is not { } aqui || Size.X < 100 || Size.Y < 80) return;
		Grade();
		Reservar(Hud.RetanguloDoStatus);
		Reservar(Hud.RetanguloDasLetras);
		Reservar(Hud.RetanguloDoCorpo);
		Reservar(Hud.RetanguloDasQuests);
		Reservar(Chat.RetanguloNaTela);
		if (RadarNaTela.Instancia is { Visible: true } radar) Reservar(radar.GetGlobalRect());

		Transform2D tela = mundo.GetViewport().GetCanvasTransform();
		Vector2 eu = tela * aqui;
		Reservar(new Rect2(eu - Vector2.One * 45, Vector2.One * 90));
		Rect2 campo = new(Vector2.Zero, Size);
		if (_numeros.Count > 64 + 2 * cli.LeiturasScouter.Count) _numeros.Clear();
		string titulo = Idioma.Desenhar("PODER DE LUTA");
		foreach (var leitura in cli.LeiturasScouter)
		{
			int id = leitura.Corpo;
			if (id == cli.LocalId) continue;
			Vector2 pos = new(leitura.Pos.X, leitura.Pos.Y);
			float altura = 16;
			if (mundo.VisualDe(id) is { } visual)
			{
				pos = visual.GlobalPosition;
				altura = 32 * visual.TamanhoDoCorpo - 16 * visual.Scale.Y;
			}
			pos = mundo.Perto447(aqui, pos);
			Vector2 centro = tela * pos;
			if (campo.HasPoint(centro))
			{
				Vector2 topo = tela * (pos + Vector2.Up * altura);
				// (2026-12-20, o pedido 476) Reservar o corpo e o triangulo, alem do proprio numero.
				float raio = Math.Max(16, Math.Abs(centro.Y - topo.Y));
				Reservar(new Rect2(centro - Vector2.One * raio, Vector2.One * (2 * raio)));
				Reservar(new Rect2(topo - new Vector2(12, 26), new Vector2(24, 26)));
				if (!_numeros.TryGetValue(id, out var info) || !info.Bp.Equals(leitura.Bp))
					_numeros[id] = info = (leitura.Bp, double.IsNaN(leitura.Bp) ? "???" : leitura.Bp.ToString("N0"));
				NaCabeca(id, info.Texto, titulo, topo);
			}
			else
			{
				Vector2 rumo = (centro - eu).Normalized();
				Agrupar(id, leitura.Bp, rumo);
			}
		}
		DistribuirNasBordas(eu);
	}

	private void Texto(string valor, Vector2 centro, int tamanho, Color cor)
	{
		Font fonte = ThemeDB.FallbackFont;
		Vector2 canto = (centro + new Vector2(-64, (fonte.GetAscent(tamanho) - fonte.GetDescent(tamanho)) / 2)).Round();
		DrawStringOutline(fonte, canto, valor, HorizontalAlignment.Center, 128, tamanho, 4, Sombra);
		DrawString(fonte, canto, valor, HorizontalAlignment.Center, 128, tamanho, cor);
	}

	private void Seta(Vector2 centro, Vector2 rumo, float r, bool borda = false)
	{
		Vector2 frente = rumo * (borda ? 1.32f * r : r), lado = rumo.Orthogonal() * (borda ? 0.74f * r : r);
		_ponta[0] = centro + frente;
		_ponta[1] = centro - frente * 0.75f + lado;
		_ponta[2] = centro - frente * 0.75f - lado;
		for (int i = 0; i < 3; i++) _contorno[i] = centro + (_ponta[i] - centro) * 1.35f;
		DrawColoredPolygon(_contorno, Sombra);
		DrawColoredPolygon(_ponta, Ouro);
	}

	private void NaCabeca(int corpo, string texto, string titulo, Vector2 topo)
	{
		Vector2 ponta = new(Mathf.Clamp(topo.X, 9, Size.X - 9), Math.Max(51, topo.Y - 11));
		float largura = Math.Max(94, ThemeDB.FallbackFont.GetStringSize(texto, fontSize: 18).X + 8);
		Vector2 p = new(Mathf.Clamp(ponta.X, largura / 2, Size.X - largura / 2), ponta.Y - 26);
		Rect2 caixa = new(p - new Vector2(largura / 2, 18), new Vector2(largura, 36));
		for (int n = 0; n < 4 && caixa.Position.Y > 42; n++)
		{
			bool livre = true;
			foreach (var outra in _etiquetas)
				if (outra.Caixa.Intersects(caixa)) { livre = false; break; }
			if (livre) break;
			caixa.Position += Vector2.Up * 40;
		}
		Vector2 centro = caixa.GetCenter();
		if (centro.Y < p.Y - 2) DrawLine(centro + Vector2.Down * 17, ponta + Vector2.Up * 8, Ouro, 1);
		Texto(titulo, centro + Vector2.Up * 10, 10, Claro);
		Texto(texto, centro + Vector2.Down * 5, 18, Ouro);
		Seta(ponta.Round(), Vector2.Down, 7);
		_etiquetas.Add(new(corpo, texto, false, Vector2.Down, caixa));
	}

	// (2026-12-20, o pedido 476) A mesma direcao ocupa uma unica leitura. A soma e a quantidade
	// usam so os corpos fora da camera. Um BP desconhecido torna desconhecido tambem o total.
	private sealed class Grupo
	{
		internal readonly List<int> Corpos = [];
		internal Vector2 Direcoes;
		internal double Soma;
		internal string Total = "", Quantidade = "";
		internal double Anterior = -1;
		internal int Contagem;
		internal void Limpar()
		{
			Corpos.Clear();
			Direcoes = default;
			Soma = 0;
		}
	}

	private readonly Grupo[] _grupos = Enumerable.Range(0, 12).Select(_ => new Grupo()).ToArray();

	private void Agrupar(int id, double bp, Vector2 rumo)
	{
		int n = Size.X < 900 ? 8 : 12;
		int indice = (Mathf.RoundToInt(rumo.Angle() * n / Mathf.Tau) + n) % n;
		var grupo = _grupos[indice];
		grupo.Corpos.Add(id);
		grupo.Direcoes += rumo;
		grupo.Soma += bp;
	}

	private void DistribuirNasBordas(Vector2 eu)
	{
		int n = Size.X < 900 ? 8 : 12;
		// Duas setas quase paralelas podem cair em lados opostos de uma divisao, inclusive ao redor do leste.
		for (int i = 0; i < n; i++)
		{
			var a = _grupos[i];
			var b = _grupos[(i + 1) % n];
			if (a.Corpos.Count == 0 || b.Corpos.Count == 0 || a.Direcoes.Normalized().Dot(b.Direcoes.Normalized()) < 0.96593f) continue;
			a.Corpos.AddRange(b.Corpos);
			a.Soma += b.Soma;
			a.Direcoes += b.Direcoes;
			b.Limpar();
		}

		// Procure a vaga mais proxima da intersecao do rumo com a borda, desviando do HUD e das cabecas.
		int nx = Math.Max(1, (int)((Size.X - 12) / 134)), ny = Math.Max(1, (int)((Size.Y - 66) / 28));
		Vector2 passo = new((Size.X - 12) / nx, (Size.Y - 66) / ny);
		Vector2 inicio = new Vector2(6, 8) + passo / 2;
		Vector2 fim = Size - new Vector2(6, 58) - passo / 2;
		Vector2 origem = eu.Clamp(inicio, fim);
		int naTela = _etiquetas.Count;
		for (int i = 0; i < n; i++)
		{
			var g = _grupos[i];
			if (g.Corpos.Count == 0) continue;
			Vector2 rumo = g.Direcoes.Normalized();
			float tx = rumo.X == 0 ? float.PositiveInfinity : ((rumo.X > 0 ? fim.X : inicio.X) - origem.X) / rumo.X;
			float ty = rumo.Y == 0 ? float.PositiveInfinity : ((rumo.Y > 0 ? fim.Y : inicio.Y) - origem.Y) / rumo.Y;
			Vector2 ideal = origem + rumo * Math.Min(tx, ty);
			if (!g.Anterior.Equals(g.Soma))
			{
				g.Anterior = g.Soma;
				g.Total = double.IsNaN(g.Soma) ? "???" : g.Soma.ToString("N0");
			}
			if (g.Contagem != g.Corpos.Count)
			{
				g.Contagem = g.Corpos.Count;
				g.Quantidade = $"×{g.Contagem}";
			}
			Font fonte = ThemeDB.FallbackFont;
			float q = fonte.GetStringSize(g.Quantidade, fontSize: 12).X + 10;
			int tamanho = 14;
			float valor = fonte.GetStringSize(g.Total, fontSize: tamanho).X;
			while (tamanho > 9 && valor + q > 101)
				valor = fonte.GetStringSize(g.Total, fontSize: --tamanho).X;
			float largura = Math.Min(132, valor + q + 31);
			Vector2 dimensoes = new(largura, 24);
			int vaga = -1;
			float menor = float.PositiveInfinity;
			Rect2 caixa = default;
			for (int y = 0; y < ny; y++)
			for (int x = 0; x < nx; x++)
			{
				int chave = y * nx + x;
				if (_ocupadas.Contains(chave)) continue;
				int faixa = Math.Min(Math.Min(x, nx - 1 - x), Math.Min(y, ny - 1 - y));
				Vector2 p = (inicio + new Vector2(x, y) * passo).Round();
				float custo = p.DistanceSquaredTo(ideal) + faixa * 18000;
				if (custo >= menor) continue;
				Rect2 lugar = new((p - dimensoes / 2).Round(), dimensoes);
				if (Ocupada(lugar, naTela)) custo += 1e8f;
				if (custo >= menor) continue;
				menor = custo;
				caixa = lugar;
				vaga = chave;
			}
			if (vaga < 0) continue;
			_ocupadas.Add(vaga);
			Vector2 centro = caixa.GetCenter();
			float lado = rumo.X < 0 ? -1 : 1;
			float meio = lado * largura / 2;
			DrawRect(caixa, new Color("0c2725db"));
			DrawRect(caixa, new Color("9ee79785"), false, 1);
			Vector2 conta = centro + Vector2.Right * (lado * q / 2 - meio);
			DrawRect(new Rect2(conta - new Vector2(q / 2 - 1, 11), new Vector2(q - 2, 22)), new Color("a6ffce2b"));
			Texto(g.Quantidade, conta, 12, new Color("c2ffdd"));
			Texto(g.Total, centro + Vector2.Right * ((q - 19) * lado / 2), tamanho, Ouro);
			Seta((centro + Vector2.Right * (meio - 11 * lado)).Round(), rumo, 6, borda: true);
			foreach (int corpo in g.Corpos)
				_etiquetas.Add(new(corpo, g.Total, true, rumo, caixa, g.Contagem, i));
		}
	}

	private bool Ocupada(Rect2 caixa, int naTela)
	{
		foreach (Rect2 painel in _paineis)
			if (painel.Intersects(caixa)) return true;
		for (int j = 0; j < naTela; j++)
			if (_etiquetas[j].Caixa.Intersects(caixa)) return true;
		return false;
	}
}
