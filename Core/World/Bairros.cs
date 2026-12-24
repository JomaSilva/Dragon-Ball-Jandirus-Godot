namespace Jandirus.Core.World;

// (2026-12-15, o pedido 393) Quadras medidas sobre os mapas de 500 x 500. As duas pontas usam a mesma planta.
// A avenida ocupa duas celulas. Cada porta abre para uma calcada ligada a ela. A praca deixa um terreno livre no miolo.
public static class Bairros
{
	// (2026-12-15, o pedido 393) Telhados e paredes nos atlas ja carregados. Cada lugar conserva seu pavimento.
	private static CidadeProcedural.Estilo Casa(string nome, string teto, string parede, string janela, string porta) =>
		new(nome, new("Roofs", teto), new("Walls", parede), new("Walls", janela), new(porta, "Closed"), default);

	private static readonly CidadeProcedural.Estilo[] Terra =
	[
		Casa("telha", "Roof7", "Wall26", "Wall1", "Door4"),
		Casa("ardosia", "Roof24", "Wall50", "Wall1", "Door4"),
		Casa("madeira", "Roof19", "Wall24", "Wall1", "Door4"),
		Casa("grafite", "Roof23", "Wall26", "Wall1", "Door6") with { Janela = new("Turf 57", "window2") },
		Casa("ocre", "Roof25", "Wall9", "Wall1", "Door4"),
	];

	private static readonly CidadeProcedural.Estilo[] Vegeta =
	[
		Casa("aco", "Roof6B", "Wall4", "Wall6B", "Door1"),
		Casa("carmesim", "Roof6R", "Wall31", "Wall6R", "Door1"),
		Casa("basalto", "Roof3", "Wall58", "Wall6Y", "Door6"),
		Casa("prata", "Roof18", "Wall35", "Wall6W", "Door1"),
		Casa("oficina", "Roof22", "Wall22", "Wall6R", "Door6"),
	];

	private static readonly CidadeProcedural.Estilo[] Icer =
	[
		Casa("gelo", "Roof1", "Wall33", "Wall6B", "Door2"),
		Casa("polar", "Roof6W", "Wall35", "Wall6W", "Door1"),
		Casa("azul", "Roof24", "Wall50", "Wall6B", "Door6"),
		Casa("neve", "Roof18", "Wall38", "Wall6W", "Door2"),
		Casa("cobalto", "Roof8", "Wall33", "Wall6B", "Door1"),
	];

	private static readonly CidadeProcedural.Estilo[] Arlia =
	[
		Casa("areia", "Roof9", "Wall2", "Wall1", "Door4"),
		Casa("cobre", "Roof25", "Wall15", "Wall1", "Door4") with { Janela = new("Turf 57", "window2") },
		Casa("terracota", "Roof19", "Wall8", "Wall1", "Door4"),
		Casa("argila", "Roof5", "Wall26", "Wall1", "Door6"),
		Casa("barro", "Roof16", "Wall21", "Wall1", "Door4"),
	];

	private static readonly CidadeProcedural.Estilo[] Makyo =
	[
		Casa("carvao", "Roof11", "Wall29", "Wall1", "Door6"),
		Casa("musgo", "Roof24", "Wall54", "Wall1", "Door6") with { Parede = new("castle_wall", "middle"), Janela = new("castle_wall", "window") },
		Casa("pedra", "Roof23", "Wall35", "Wall1", "Door6"),
		Casa("brasa", "Roof7", "Wall37", "Wall1", "Door4"),
		Casa("torre", "Roof13", "Wall24", "Wall1", "Door4") with { Janela = new("castle_wall", "window") },
	];

	private static readonly CidadeProcedural.Planta[] Formatos = Enum.GetValues<CidadeProcedural.Planta>();

	private static readonly Dictionary<string, CidadeProcedural[]> Plantas = new(StringComparer.OrdinalIgnoreCase)
	{
		["Earth"] =
		[
			Quadra("Earth", Terra, 70, 222, 4, 3,
				[(4, -3, 2), (-4, -2, 1), (4, -2, 4), (-4, -1, 2), (3, -1, 5), (-4, 0, 3), (4, 0, 4), (-4, 1, 4), (4, 1, 4),
				(-4, 2, 2), (3, 2, 5), (-4, 3, 2), (3, 3, 4), (-3, 4, 1), (3, 4, 3), (2, 5, 3)],
				[(-24, -11, 1, 8), (-24, -1, 1, 8), (-24, 9, 1, 8), (-24, 19, 1, 8), (-24, 29, 1, 8), (-24, 39, 1, 8),
				(24, -1, 1, 8), (24, 19, 1, 8), (24, 29, 1, 8), (24, 39, 1, 8), (24, 49, 1, 8), (32, -21, 1, 8), (32, -11, 1, 8),
				(32, -1, 1, 8), (32, 19, 1, 8), (32, 29, 1, 8), (32, 39, 1, 8), (32, 49, 1, 8), (48, -21, 1, 8), (48, -11, 1, 8),
				(48, -1, 1, 8), (48, 9, 1, 8), (48, 19, 1, 8), (48, 29, 1, 8), (48, 39, 1, 8)]),
			Quadra("Earth", Terra, 162, 255, 4, 4,
				[(-1, -3, 6), (-3, -2, 10), (-3, -1, 1), (-1, -1, 8), (-4, 0, 4), (5, 0, 3), (4, 1, 4), (0, 2, 7), (0, 3, 7),
				(2, 4, 3)],
				[(-24, -11, 1, 8), (-24, -1, 1, 8), (0, -21, 1, 8), (0, -11, 1, 8), (0, -1, 1, 8), (0, 19, 1, 8), (0, 29, 1, 8),
				(24, -21, 1, 8), (24, -11, 1, 8), (24, -1, 1, 8), (24, 19, 1, 8), (24, 29, 1, 8), (24, 39, 1, 8),
				(32, -21, 1, 8), (32, -11, 1, 8), (32, -1, 1, 8), (32, 19, 1, 8), (32, 29, 1, 8), (32, 39, 1, 8),
				(48, -11, 1, 8), (48, -1, 1, 8), (48, 9, 1, 8), (48, 19, 1, 8), (48, 29, 1, 8)]),
			Quadra("Earth", Terra, 286, 138, 4, 0,
				[(3, -6, 2), (5, -5, 2), (3, -4, 1), (5, -4, 1), (7, -4, 1), (-1, -3, 2), (-5, -2, 9), (-5, -1, 4), (0, -1, 5),
				(-4, 0, 4), (4, 0, 1), (-2, 1, 2)],
				[(-24, -11, 1, 8), (-24, -1, 1, 8), (0, -21, 1, 8), (0, -11, 1, 8), (0, -1, 1, 8), (24, -11, 1, 8),
				(24, -1, 1, 8), (32, -31, 1, 18), (32, -11, 1, 8), (32, -1, 1, 8), (40, -51, 1, 8), (48, -41, 1, 8),
				(33, -33, 7, 1), (49, -33, 7, 1)]),
			Quadra("Earth", Terra, 411, 216, 4, 2,
				[(1, -4, 2), (2, -3, 3), (-3, -2, 1), (2, -2, 3), (-4, -1, 2), (3, -1, 3), (-3, 0, 3), (4, 0, 2), (-2, 1, 2),
				(4, 1, 4), (-1, 2, 2), (2, 2, 1), (4, 2, 4), (1, 3, 1), (3, 3, 4), (-2, 4, 1), (0, 4, 1), (4, 4, 2)],
				[(-24, -11, 1, 8), (-24, -1, 1, 8), (0, 19, 1, 8), (8, 39, 1, 8), (24, -31, 1, 8), (24, -21, 1, 8),
				(24, -11, 1, 8), (24, -1, 1, 8), (24, 19, 1, 8), (24, 29, 1, 8), (32, -21, 1, 8), (32, -11, 1, 8),
				(32, -1, 1, 8), (32, 19, 1, 8), (32, 29, 1, 8), (32, 39, 1, 8), (48, -1, 1, 8), (48, 9, 1, 8), (48, 19, 1, 8),
				(48, 29, 1, 8), (48, 39, 1, 8), (17, 37, 7, 1), (-7, 48, 7, 1)]),
		],
		["Vegeta"] =
		[
			Quadra("Vegeta", Vegeta, 97, 130, 5, 5,
				[(-1, -5, 4), (5, -5, 1), (0, -4, 8), (0, -3, 8), (0, -2, 10), (0, -1, 10), (5, 0, 1), (-1, 1, 1), (9, 1, 1),
				(3, 2, 1), (3, 3, 1), (1, 6, 4)],
				[(0, -41, 1, 8), (21, 43, 1, 19), (24, -41, 1, 8), (24, -31, 1, 8), (24, -21, 1, 8), (24, -11, 1, 8),
				(24, -1, 1, 8), (24, 19, 1, 8), (24, 29, 1, 8), (24, 39, 1, 5), (24, 61, 1, 6), (40, -41, 1, 8), (40, -31, 1, 8),
				(40, -21, 1, 8), (40, -11, 1, 8), (40, -1, 1, 8), (48, -41, 1, 8), (48, -31, 1, 8), (48, -21, 1, 8),
				(48, -11, 1, 8), (48, -1, 1, 8), (72, -11, 1, 8), (81, -2, 1, 20), (22, 43, 2, 1), (22, 61, 2, 1)]),
			Quadra("Vegeta", Vegeta, 49, 123, 5, 4,
				[(1, -4, 3), (-1, -3, 7), (-3, -2, 9), (-3, -1, 9), (-4, 0, 4), (-4, 1, 4), (-3, 2, 6), (4, 2, 1), (3, 4, 3)],
				[(-24, -11, 1, 8), (-24, -1, 1, 8), (-24, 9, 1, 8), (-24, 19, 1, 8), (0, -21, 1, 8), (0, -11, 1, 8),
				(0, -1, 1, 8), (0, 19, 1, 8), (24, -31, 1, 8), (24, -21, 1, 8), (24, -11, 1, 8), (24, -1, 1, 8), (24, 19, 1, 8),
				(24, 41, 1, 6), (40, -21, 1, 8), (40, -11, 1, 8), (40, -1, 1, 8), (27, 27, 5, 1), (25, 41, 1, 1)]),
			Quadra("Vegeta", Vegeta, 34, 179, 3, 5,
				[(-3, -3, 1), (-3, -2, 6), (-3, -1, 6), (-3, 0, 3), (-3, 1, 3), (3, 1, 5), (-3, 2, 4), (-3, 3, 4), (-3, 4, 4),
				(-3, 5, 4)],
				[(-24, -21, 1, 8), (-24, -11, 1, 8), (-24, -1, 1, 8), (-24, 9, 1, 8), (-24, 19, 1, 8), (-24, 29, 1, 8),
				(-24, 39, 1, 8), (-24, 49, 1, 8), (0, -11, 1, 8), (0, -1, 1, 8), (0, 19, 1, 8), (0, 29, 1, 8), (0, 39, 1, 8),
				(0, 49, 1, 8), (24, -11, 1, 8), (24, -1, 1, 8)]),
		],
		["Icer"] =
		[
			Quadra("Icer", Icer, 188, 104, 3, 5,
				[(-1, -5, 3), (-1, -4, 3), (-2, -3, 3), (-4, -2, 5), (-5, -1, 7), (-8, 0, 8), (-7, 1, 6), (-6, 2, 1)],
				[(-48, 9, 1, 8), (-48, 19, 1, 8), (-24, -11, 1, 8), (-24, -1, 1, 8), (-24, 9, 1, 8), (0, -41, 1, 8),
				(0, -31, 1, 8), (0, -21, 1, 8), (0, -11, 1, 8), (0, -1, 1, 8)]),
			Quadra("Icer", Icer, 142, 308, 4, 4,
				[(-3, -2, 1), (-1, -2, 5), (-1, -1, 5), (-1, 1, 1), (7, 1, 3), (1, 2, 2), (7, 2, 4), (-6, 3, 1), (1, 3, 2),
				(7, 3, 3), (1, 4, 5), (9, 4, 1), (1, 5, 1), (6, 5, 1), (0, 6, 1), (3, 6, 1), (6, 6, 1), (0, 7, 2), (4, 7, 1)],
				[(0, -11, 1, 8), (0, -1, 1, 8), (0, 69, 1, 8), (8, 49, 1, 8), (8, 59, 1, 8), (24, -11, 1, 8), (24, -1, 1, 8),
				(24, 19, 1, 8), (24, 29, 1, 8), (24, 39, 1, 8), (32, -11, 1, 8), (32, -1, 1, 8), (32, 69, 1, 8), (48, 49, 1, 8),
				(56, 39, 1, 18), (56, 59, 1, 8), (72, 19, 1, 8), (72, 29, 1, 8), (72, 39, 1, 8), (-15, -13, 7, 1),
				(-39, 37, 47, 1), (9, 67, 15, 1)]),
		],
		["Makyo_Star"] =
		[
			Quadra("Makyo_Star", Makyo, 234, 210, 4, 7,
				[(-1, -3, 6), (-2, -2, 8), (-3, -1, 10), (-4, 0, 4), (4, 0, 4), (-4, 1, 4), (4, 1, 4), (-3, 2, 3), (4, 2, 3),
				(-2, 3, 1), (5, 3, 1)],
				[(-24, -1, 1, 8), (-24, 9, 1, 8), (-24, 19, 1, 8), (-16, 29, 1, 8), (0, -21, 1, 8), (0, -11, 1, 8),
				(0, -1, 1, 8), (0, 19, 1, 8), (24, -21, 1, 8), (24, -11, 1, 8), (24, -1, 1, 8), (32, -21, 1, 8), (32, -11, 1, 8),
				(32, -1, 1, 8), (32, 19, 1, 8), (48, -11, 1, 8), (48, -1, 1, 8), (48, 9, 1, 8), (48, 19, 1, 8), (48, 29, 1, 8)]),
			Quadra("Makyo_Star", Makyo, 152, 277, 4, 2,
				[(-1, -3, 6), (-3, -2, 1), (-1, -2, 8), (-3, -1, 10), (-4, 0, 4), (4, 0, 2), (7, 0, 1), (-4, 1, 4), (-3, 2, 1),
				(-3, 3, 2), (-1, 4, 2)],
				[(-24, -11, 1, 8), (-24, -1, 1, 8), (-24, 9, 1, 8), (-24, 19, 1, 8), (-24, 29, 1, 8), (-8, 39, 1, 8),
				(0, -21, 1, 8), (0, -11, 1, 8), (0, -1, 1, 8), (24, -21, 1, 8), (24, -11, 1, 8), (24, -1, 1, 8), (32, -21, 1, 8),
				(32, -11, 1, 8), (32, -1, 1, 8), (48, -11, 1, 8), (48, -1, 1, 8), (49, 7, 7, 1)]),
		],
		["Arlia"] =
		[
			Quadra("Arlia", Arlia, 151, 240, 4, 6,
				[(-1, -3, 6), (-2, -2, 8), (0, -1, 7), (-2, 0, 1), (4, 0, 4), (-2, 1, 1), (4, 1, 4), (-2, 2, 1), (0, 2, 7),
				(0, 3, 6), (-1, 4, 6)],
				[(-23, 28, 1, 8), (-16, 9, 1, 8), (-16, 19, 1, 8), (0, -21, 1, 8), (0, -11, 1, 8), (0, -1, 1, 8), (0, 19, 1, 8),
				(0, 29, 1, 8), (0, 39, 1, 8), (24, -21, 1, 8), (24, -11, 1, 8), (24, -1, 1, 8), (24, 19, 1, 8), (24, 29, 1, 8),
				(24, 39, 1, 8), (32, -21, 1, 8), (32, -11, 1, 8), (32, -1, 1, 8), (32, 19, 1, 8), (32, 29, 1, 8), (32, 39, 1, 8),
				(48, -11, 1, 8), (48, -1, 1, 8), (48, 9, 1, 8), (48, 19, 1, 8), (48, 29, 1, 8), (-22, 28, 6, 1),
				(-22, 35, 22, 1)]),
			Quadra("Arlia", Arlia, 56, 310, 4, 1,
				[(-1, -2, 6), (-2, -1, 8), (-3, 0, 3), (4, 0, 2), (-3, 1, 3), (4, 1, 2), (-2, 2, 8), (-1, 3, 6)],
				[(-24, 9, 1, 8), (0, -11, 1, 8), (0, -1, 1, 8), (0, 19, 1, 8), (0, 29, 1, 8), (24, -11, 1, 8), (24, -1, 1, 8),
				(24, 19, 1, 8), (24, 29, 1, 8), (32, -11, 1, 8), (32, -1, 1, 8), (32, 19, 1, 8), (32, 29, 1, 8), (48, -1, 1, 8),
				(48, 9, 1, 8), (48, 19, 1, 8)]),
		],
	};

	// (2026-12-15, o pedido 393) Procurar a casa dos pes sem varrer a cidade a cada quadro. Ruas e recuos ficam de fora.
	private static readonly Dictionary<string, Dictionary<int, CidadeProcedural.Casa>> Lotes = Indexar();

	private static Dictionary<string, Dictionary<int, CidadeProcedural.Casa>> Indexar()
	{
		var indice = new Dictionary<string, Dictionary<int, CidadeProcedural.Casa>>(StringComparer.OrdinalIgnoreCase);
		foreach (var (zona, bairros) in Plantas)
		{
			var celulas = new Dictionary<int, CidadeProcedural.Casa>();
			foreach (var b in bairros)
				foreach (var c in b.Casas)
					for (int y = c.Y; y < c.Y + c.Altura; y++)
						for (int x = c.X; x < c.X + c.Largura; x++)
							if (c.Contem(x, y)) celulas.Add(y * 500 + x, c);
			indice.Add(zona, celulas);
		}
		return indice;
	}

	public static CidadeProcedural.Casa? CasaEm(string zona, int x, int y) =>
		x >= 0 && y >= 0 && x < 500 && y < 500 && Lotes.TryGetValue(zona, out var mapa) && mapa.TryGetValue(y * 500 + x, out var casa)
			? casa : null;

	public static IEnumerable<PortaDoMapa> Portas(string zona)
	{
		foreach (var bairro in De(zona))
			foreach (var c in bairro.Casas)
				yield return Porta(bairro, c);
	}

	// (2026-12-20, o pedido 459) O cliente materializa uma porta de cada vez, na mesma soleira do servidor.
	public static PortaDoMapa Porta(CidadeProcedural bairro, CidadeProcedural.Casa c)
	{
		string porta = bairro.Fachadas![c.Material].Porta.Atlas;
		string pasta = porta == "Door4" ? "DU/Map" : "Turfs/Objects";
		return new PortaDoMapa(c.Porta.X, c.Porta.Y, $"res://Assets/Sprites/{pasta}/{porta}.tres");
	}

	// (2026-12-15, o pedido 393) Piso opaco sob os moveis. A cor acompanha a fachada de cada planeta.
	public static TileVisual Piso(CidadeProcedural.Casa c)
	{
		bool claro = c.Material is 0 or 3;
		return c.Tema switch
		{
			"Vegeta" => claro ? new("Tiles", "Tile54") : new("metaltiles1", "metalfloorb"),
			"Icer" => new("Tiles", claro ? "Tile34" : "Tile32"),
			"Arlia" => claro ? new("Tiles", "Tile35") : new("Natural", "Wood8"),
			"Makyo_Star" => claro ? new("Tiles", "Tile41") : new("Natural", "Stone4"),
			_ => claro ? new("Natural", "Wood1") : new("Tiles", "Tile36"),
		};
	}

	// (2026-12-15, o pedido 393) Cada peca ocupa uma celula inteira, inclusive a cama. A coluna da porta fica livre.
	public static TileVisual? Movel(CidadeProcedural.Casa c, int x, int y)
	{
		if (x == c.PortaX || !c.Interior(x, y)) return null;

		// Da parede lateral para dentro, comecando no fundo. Se faltar a ala toda, usa a ponta oposta
		// do outro lado. Assim a mesa e a cama ficam separadas mesmo num quarto com uma unica lateral.
		(int X, int Y) Canto(int lado)
		{
			for (int i = 1; i < c.Largura - 1; i++)
			{
				int coluna = c.PortaX + lado * (c.Largura / 2 - i);
				if (coluna == c.PortaX) continue;
				for (int j = 1; j < c.Altura - 1; j++)
				{
					int linha = i < c.Largura / 2 ? c.Y + j : c.Porta.Y - j;
					if (c.Interior(coluna, linha)) return (coluna, linha);
				}
			}
			return c.Porta;
		}

		int casa = c.PortaX / 8 + c.Porta.Y / 10 + c.Material;
		int sentido = casa % 2 == 0 ? 1 : -1;
		// (2026-12-18, o pedido 445) Quarto do lado da torre, mesa em frente. Sem torre os lados ainda alternam.
		if (c.Cupula445 is 1 or >= 5 and <= 12) sentido = -1;
		if (c.Cupula445 is 3 or >= 21) sentido = 1;
		var cama = Canto(sentido);
		var mesa = Canto(-sentido);
		bool oficina = c.Tema is "Vegeta" or "Icer";
		if ((x, y) == cama) return new("Turfs 5", "bed");
		if ((x, y) == mesa)
			return c.Tema switch
			{
				"Vegeta" => new("Space", casa % 3 == 0 ? "console" : "terminal"),
				"Icer" => new("Lab2", "ConsoleTypeC-On"),
				"Arlia" => new("Turf 52", "small table"),
				"Makyo_Star" => new("Turf 52", "round table"),
				_ => new("Turfs 5", "table1"),
			};
		// (2026-12-18, o pedido 445) Banco e estante acompanham a curva interna, sem ocupar a passagem.
		if (c.Cupula445 != 0 && y == mesa.Y + 1)
		{
			if (x == c.PortaX - sentido) return new("Turf 52", "stool");
			if (x == c.PortaX + sentido) return new("Turfs 5", casa % 3 == 0 ? "shelves" : "bookcase");
		}
		if (x == mesa.X && y == mesa.Y + 1) return oficina ? new("Space", "chair") : new("Turf 52", "stool");
		if (x == cama.X && y == c.Porta.Y - 1) return new("Turfs 5", casa % 3 == 0 ? "shelves" : "bookcase");

		// Nas casas largas cabe mais uma peca ao lado da cama.
		if (y != cama.Y || Math.Abs(x - cama.X) != 1) return null;
		return c.Tema switch
		{
			"Vegeta" => new("Lab2", "ControlTypeA"),
			"Icer" => new("Turfs 5", "radiator"),
			"Arlia" => new("Turf 52", casa % 3 == 0 ? "fruit" : "water pot"),
			"Makyo_Star" => new("Turf 52", "lamp"),
			_ => new("!!!  house furniture", casa % 3 == 0 ? "flowers" : "flowers4"),
		};
	}

	public static IReadOnlyList<CidadeProcedural> De(string zona) =>
		Plantas.TryGetValue(zona, out var bairros) ? bairros : Array.Empty<CidadeProcedural>();

	private static CidadeProcedural Quadra(string tema, CidadeProcedural.Estilo[] fachadas, int x, int y, int lotes, int estilo,
		(int Coluna, int Linha, int Lotes)[] fileiras, (int X, int Y, int W, int H)[] ligacoes)
	{
		var casas = new List<CidadeProcedural.Casa>();
		var ruas = new HashSet<int>();
		int meio = lotes / 2 * 8;
		void Rua(int i, int j) => ruas.Add((y + j) * 500 + x + i);
		for (int linha = 0; linha < 2; linha++)
		{
			int via = 7 + 10 * linha;
			for (int i = 0; i <= 8 * lotes; i++)
			{
				Rua(i, via);
				Rua(i, via + 1);
			}
			for (int lote = 0; lote < lotes; lote++)
			{
				int porta = lote * 8 + 4;
				if (linha == 1 && lote == lotes / 2 && lotes >= 4)
				{
					for (int j = 9; j < 17; j++)
					{
						Rua(porta + 3, j);
						if (j == 12 || j == 13) for (int i = meio; i < porta + 3; i++) Rua(i, j);
					}
					continue;
				}
				int raio = (lote + linha + estilo) % 2 + 2;
				const int altura = 5;   // (2026-12-15, o pedido 393) Cabe o comodo sem mover a soleira.
				casas.Add(new(x + porta - raio, y + via - altura, raio * 2 + 1, altura, x + porta));
			}
		}
		for (int i = 0; i <= 8 * lotes; i += 8)
			for (int j = 7; j <= 18; j++) Rua(i, j);
		// (2026-12-15, o pedido 393) As extensoes de Vegeta alcancam as ruas da cidade velha, sem tocar nas portas originais.
		if (x == 97 && y == 130) for (int j = 19; j <= 34; j++) Rua(20, j);
		if (x == 49 && y == 123)
		{
			for (int j = 19; j <= 41; j++) Rua(26, j);
			for (int i = 41; i <= 48; i++) Rua(i, 14);
		}
		if (x == 34 && y == 179) for (int i = 25; i <= 30; i++) Rua(i, 7);
		// (2026-12-15, o pedido 393) A partir da praca, uma fileira indica o inicio e o comprimento do quarteirao.
		// Os intervalos preservam arvores, lagos, rochas, construcoes e acessos existentes. Cada porta sai numa avenida.
		foreach (var (coluna, linha, quantos) in fileiras)
		{
			int via = 7 + linha * 10;
			for (int i = 8 * coluna; i <= 8 * (coluna + quantos); i++)
			{
				Rua(i, via);
				Rua(i, via + 1);
			}
			for (int i = coluna; i < coluna + quantos; i++)
			{
				int porta = i * 8 + 4;
				int variante = (7 * i + 3 * linha + estilo + 512) % 11;
				int raio = variante < 6 ? 2 : 3;
				const int altura = 5;   // (2026-12-15, o pedido 393) Reservar tres fileiras livres por dentro.
				casas.Add(new(x + porta - raio, y + via - altura, raio * 2 + 1, altura, x + porta));
			}
		}
		foreach (var (cx, cy, w, h) in ligacoes)
			for (int j = cy; j < cy + h; j++)
				for (int i = cx; i < cx + w; i++) Rua(i, j);

		// (2026-12-15, o pedido 393) Uma sequencia por rua. Os lotes vizinhos trocam de material e planta.
		// Coordenadas fixas: o servidor e o cliente montam a mesma casa, mesmo apos outra cair.
		for (int i = 0; i < casas.Count; i++)
		{
			var c = casas[i];
			int rua = c.Porta.Y / 10;
			int lote = c.PortaX / 8;
			int passo = 1 + (rua + estilo) % 4;
			casas[i] = c with
			{
				Tema = tema,
				// (2026-12-18, o pedido 445) Onze e coprimo com 28. Cada bairro percorre a folha inteira antes de repetir.
				Cupula445 = tema == "Earth" ? 1 + (i * 11 + x + estilo) % 28 : 0,
				Formato = Formatos[(lote * 3 + rua * 2 + x + estilo) % Formatos.Length],
				Material = (lote * passo + rua * 3 + y) % fachadas.Length,
			};
		}

		return new CidadeProcedural
		{
			Fachadas = fachadas,
			Casas = casas, Estradas = ruas, CentroX = x + meio, CentroY = y + 12, Desenho = CidadeProcedural.Estilos[estilo],
			Largura = 500, LigadaAoPouso = false,
		};
	}
}
