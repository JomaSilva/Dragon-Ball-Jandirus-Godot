namespace Jandirus.Core.World;

// (2026-12-17, o pedido 422) A nave leva ao mesmo duelo quem luta e quem observa.
// A zona e de sessao. Ela nao pertence ao atlas de viagens nem cria cidades ou habitantes.
public static class Arenas422
{
	private const string Pui = "Planeta de Pui Pui", Yakon = "Planeta de Yakon";
	private const int Lado = 45, Meio = Lado / 2;
	private const ulong Duelo = 422;
	private static readonly Lazy<TerrenoGerado> Deserto = new(() => Montar(false)), Escuridao = new(() => Montar(true));

	public static ZoneKey Zona(bool yakon) => Instancia(yakon, Duelo);
	public static ZoneKey Instancia(bool yakon, ulong id) => ZoneKey.Interior(yakon ? Yakon : Pui, id);
	public static bool Eh(ZoneKey z) => z.Kind == ZoneKey.KindInterior && z.Name is Pui or Yakon;
	public static bool Escura(ZoneKey z) => z.Kind == ZoneKey.KindInterior && z.Name == Yakon;
	public static Vec2 Centro(bool yakon) => Planta(Zona(yakon)).Spawn;
	public static TerrenoGerado Planta(ZoneKey z) => Escura(z) ? Escuridao.Value : Deserto.Value;

	// (2026-12-17, o pedido 422) Estrias de areia no vale de Pui Pui. No outro mundo, pedra fria com manchas de cinza.
	// Os paredoes recortam o perimetro sem fechar o centro ou encobrir quem assiste.
	private static TerrenoGerado Montar(bool yakon)
	{
		ulong seed = yakon ? 42202UL : 42201UL;
		var (relevo, detalhe) = GeradorDeTerreno.CamadasDeRelevo(seed);
		var paleta = GeradorDeTerreno.Paleta(yakon ? BiomaDeTerreno.Morto : BiomaDeTerreno.Deserto);
		var chao = new byte[Lado * Lado];
		var rocha = new byte[(chao.Length + 7) / 8];
		var duro = new byte[rocha.Length];
		for (int y = 0; y < Lado; y++)
		for (int x = 0; x < Lado; x++)
		{
			int i = x + y * Lado, dx = x - Meio, dy = y - Meio;
			double h = relevo.Em(x / 8.0, y / 7.0), veio = detalhe.Em(x / 3.0, y / 3.0);
			double distancia = Math.Sqrt(dx * dx + dy * dy);
			bool borda = Math.Max(Math.Abs(dx), Math.Abs(dy)) >= Meio - 1 || distancia >= 14 + h * 9 + veio * 2;
			double faixa = yakon ? h * 0.58 + veio * 0.42
				: 0.5 + Math.Sin(y * 0.73 + dx * 0.19 + h * 5) * 0.19 + (veio - 0.5) * 0.4;
			chao[i] = (byte)(borda ? ClasseDeTerreno.Montanha : faixa < 0.37 ? ClasseDeTerreno.Praia :
				faixa > 0.64 ? ClasseDeTerreno.Colina : ClasseDeTerreno.Planicie);
			duro[i >> 3] |= (byte)(1 << (i & 7));
			if (borda) rocha[i >> 3] |= (byte)(1 << (i & 7));
		}

		byte[] jcol = GeradorDeTerreno.MontarJcol(Lado, Lado, rocha);
		var mapa = ZoneCollision.Load(jcol)!;
		mapa.DefinirDuro(duro);
		mapa.ParedeBarraQuemVoa = true;
		return new TerrenoGerado
		{
			Largura = Lado, Altura = Lado, Seed = seed, Bioma = paleta.Bioma, Paleta = paleta,
			Chao = chao, Cobertura = new byte[chao.Length], BytesDeAgua = new byte[rocha.Length],
			BytesDeColisao = jcol, Colisao = mapa, SpawnCelX = Meio, SpawnCelY = Meio, ClareiraEscavada = false,
		};
	}
}
