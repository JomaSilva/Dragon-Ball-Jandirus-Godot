namespace Jandirus.Core.World;

// (2026-12-16, o pedido 412) A planta e comum as duas pontas. So a chave completa identifica a incursao do grupo.
public static class AtlasDeAventura412
{
	public const int Lado = 49, Caverna = 5, Expedicoes = 7;
	private static readonly string[] Nomes =
	[
		"Laboratório androide", "Fortaleza imperial", "Nave-mãe", "Templo demoníaco", "Dimensão mental compartilhada",
		"Cavernas de gravidade extrema", "Coliseu", "Nave à deriva", "Laboratório subterrâneo", "Civilização extinta",
		"Templo antigo", "Prisão espacial", "Planeta pré-histórico", "Fenda temporária", "Ruínas tecnológicas"
	];

	private static readonly string[] Cores =
	[
		"#58dfeb", "#dcad4c", "#9e9dfc", "#ed605a", "#d09bff", "#927ade", "#fb9452",
		"#82bed1", "#4ca383", "#c09c75", "#d7d385", "#c87350", "#a7e864", "#de79f2", "#73bbc9"
	];

	public static string Nome(int i) => Nomes[i];
	public static bool Eh(ZoneKey z) => z.Kind == ZoneKey.KindInterior && Array.IndexOf(Nomes, z.Name) >= 0;
	public static ZoneKey De(int i, ulong id) => ZoneKey.Interior(Nomes[i], id);
	public static Vec2 Ponto(int x, int y) => new((x + 0.5f) * ZoneCollision.TileSize, (y + 0.5f) * ZoneCollision.TileSize);
	public static readonly Vec2 Entrada = Ponto(24, 42), Altar = Ponto(24, 9), Oeste = Ponto(7, 25), Leste = Ponto(41, 25), Centro = Ponto(24, 25);
	public static readonly Vec2 Segredo = Ponto(8, 7);
	private static readonly TerrenoGerado?[] Plantas = new TerrenoGerado[Nomes.Length];

	public static TerrenoGerado Planta(ZoneKey zona)
	{
		int indice = Array.IndexOf(Nomes, zona.Name);
		return Plantas[indice] ??= Montar(indice);
	}

	private static TerrenoGerado Montar(int tema)
	{
		const int n = Lado;
		var chao = new byte[n * n];
		var duras = new byte[(n * n + 7) / 8];
		var paredes = new byte[duras.Length];
		bool pedra = tema is 3 or 5 or 6 or 9 or 10 or 12;
		bool mata = tema == 12;
		PaletaDeBioma p = GeradorDeTerreno.Paleta(mata ? BiomaDeTerreno.Jardim : BiomaDeTerreno.Rochoso);
		TileVisual metal = new("Space", "bottom", "#8694a4");
		TileVisual acento = new("Space", "top", Cores[tema]);
		TileVisual piso = mata ? p.Planicie : pedra ? new TileVisual("Ground", "Ground1", "#ad9c91") : metal;
		TileVisual parede = pedra ? p.Montanha : new("Space", "top", "#464657");
		TileVisual trilha = pedra ? new("Ground", "Ground2", Cores[tema]) : new("Space", "bottom", Cores[tema]);

		// (2026-12-16, o pedido 412) Duas galerias laterais e o eixo norte-sul ficam transitaveis em todas as variantes.
		for (int y = 0; y < n; y++)
		for (int x = 0; x < n; x++)
		{
			int i = x + n * y, dx = Math.Abs(x - 24), dy = Math.Abs(y - 25);
			bool muro = x < 2 || y < 2 || x > 46 || y > 46;
			int recuo = tema % 4 + 11;
			muro |= dx + Math.Abs(y - 24) > 39 + tema % 3;
			muro |= dx == recuo && (y < 17 || dy is >= 3 and < 15) && y is not (>= 6 and <= 8);
			muro |= dx is >= 4 and <= 20 && (y == 17 || y == 34) && dx is not (>= 15 and <= 18);
			muro |= (tema % 3) switch
			{
				0 => dx == 8 && (dy == 5 || y == 11 || y == 39),
				1 => dx + dy == 10 && dx > 3 && dy > 3,
				_ => dx is 5 or 6 && y is 6 or 7 or 29 or 30 or 38 or 39,
			};
			int altar = Math.Abs(y - 9) + dx, selo = Math.Abs(dx - 17) + dy;
			int cofre = Math.Abs(x - 8) + Math.Abs(y - 7);
			bool anel = altar is 0 or 3 || selo is 0 or 2 || cofre is 0 or 2 || dx + dy == 3;
			chao[i] = (byte)(muro ? ClasseDeTerreno.Montanha : anel ? ClasseDeTerreno.Colina :
				(dx <= 1 || dy <= 1 || (y == 7 && x <= 15)) ? ClasseDeTerreno.Praia : ClasseDeTerreno.Planicie);
			duras[i >> 3] |= (byte)(1 << (i & 7));
			if (muro) paredes[i >> 3] |= (byte)(1 << (i & 7));
		}

		byte[] jcol = GeradorDeTerreno.MontarJcol(n, n, paredes);
		ZoneCollision colisao = ZoneCollision.Load(jcol)!;
		colisao.DefinirDuro(duras);
		colisao.CarregarDentro(GeradorDeTerreno.MontarJcol(n, n, duras));
		return new TerrenoGerado
		{
			Largura = n, Altura = n, Bioma = p.Bioma, Seed = (ulong)tema,
			Paleta = new PaletaDeBioma
			{
				Bioma = p.Bioma, Agua = piso, Planicie = piso, Praia = trilha, Colina = acento, Montanha = parede,
				Arvore = p.Arvore, ArvoreAcento = p.ArvoreAcento, Planta = p.Planta, RochaGrande = p.RochaGrande,
			},
			Chao = chao, Cobertura = new byte[n * n], Colisao = colisao, BytesDeColisao = jcol, BytesDeAgua = new byte[duras.Length],
			SpawnCelX = 24, SpawnCelY = 42, ClareiraEscavada = false,
		};
	}
}
