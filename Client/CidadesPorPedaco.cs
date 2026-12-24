using Godot;
using Jandirus.Core.World;

namespace Jandirus.Client;

// (2026-12-20, o pedido 459) A planta inteira continua servindo a simulacao. Cada pedaco do pintor
// recebe depois do terreno apenas as suas referencias de rua e de lote, antes do aviso de estragos.
internal sealed class CidadesPorPedaco : PintorDePedacos.IFonte
{
	private readonly PintorDePedacos.IFonte _terreno;
	private readonly Action<CidadeProcedural, Vector2I, bool> _rua;
	private readonly Action<CidadeProcedural, CidadeProcedural.Casa, Rect2I, bool> _lote;
	private readonly Dictionary<Vector2I, Trecho> _indice = [];

	private readonly record struct Parte(CidadeProcedural Bairro, int Casa, Vector2I Rua);
	private sealed class Trecho(Rect2I area)
	{
		public readonly Rect2I Area = area;
		public readonly List<Parte> Partes = [];
		public int Pintadas;
	}

	public int Lado => _terreno.Lado;
	public Rect2I? Faixa => _terreno.Faixa;

	public CidadesPorPedaco(PintorDePedacos.IFonte terreno, IReadOnlyList<CidadeProcedural> cidades,
		Action<CidadeProcedural, Vector2I, bool> rua, Action<CidadeProcedural, CidadeProcedural.Casa, Rect2I, bool> lote)
	{
		_terreno = terreno;
		_rua = rua;
		_lote = lote;
		foreach (var b in cidades)
		{
			foreach (int i in b.Estradas)
			{
				var xy = new Vector2I(i % b.Largura, i / b.Largura);
				Incluir(xy / Lado, new Parte(b, -1, xy));
			}
			for (int i = 0; i < b.Casas.Count; i++)
			{
				var c = b.Casas[i];
				for (int y = c.Y / Lado; y <= (c.Y + c.Altura - 1) / Lado; y++)
					for (int x = c.X / Lado; x <= (c.X + c.Largura - 1) / Lado; x++)
						Incluir(new Vector2I(x, y), new Parte(b, i, default));
			}
		}
	}

	private void Incluir(Vector2I p, Parte parte)
	{
		if (!_indice.TryGetValue(p, out var t))
			_indice.Add(p, t = new Trecho(new Rect2I(p * Lado, Vector2I.One * Lado)));
		t.Partes.Add(parte);
	}

	public int Celulas(int cx, int cy) => _terreno.Celulas(cx, cy)
		+ (_indice.TryGetValue(new Vector2I(cx, cy), out var t) ? t.Partes.Count : 0);

	public int Pintar(int cx, int cy, int feitas, int maximo)
	{
		int baseDoMapa = _terreno.Celulas(cx, cy);
		if (feitas < baseDoMapa) return _terreno.Pintar(cx, cy, feitas, Math.Min(maximo, baseDoMapa - feitas));
		var t = _indice[new Vector2I(cx, cy)];
		int inicio = feitas - baseDoMapa;
		int fim = Math.Min(inicio + maximo, t.Partes.Count);
		// Um lote pode criar nos e medir a sombra. Voltar ao relogio do pintor depois de poucos lotes.
		int lotes = 0;
		for (int i = inicio; i < fim; i++)
		{
			Aplicar(t, i, true);
			t.Pintadas = i + 1;
			if (t.Partes[i].Casa >= 0 && ++lotes == 6) break;
		}
		return t.Pintadas - inicio;
	}

	public void Apagar(int cx, int cy)
	{
		_terreno.Apagar(cx, cy);
		if (!_indice.TryGetValue(new Vector2I(cx, cy), out var t)) return;
		// Uma troca brusca de camera tambem pode cortar uma carga no meio.
		for (int i = 0; i < t.Pintadas; i++) Aplicar(t, i, false);
		t.Pintadas = 0;
	}

	private void Aplicar(Trecho t, int i, bool montar)
	{
		var p = t.Partes[i];
		if (p.Casa < 0) _rua(p.Bairro, p.Rua, montar);
		else _lote(p.Bairro, p.Bairro.Casas[p.Casa], t.Area, montar);
	}
}
