using Jandirus.Core.World;

namespace Jandirus.Server;

/// <summary>
/// AS PORTAS DE PALCO DO ROBO `--diagcorposderaca` (2026-10-18): filas de figurantes pra fotografar os corpos de raca e os Frost Demons do
/// torneio. O figurante e o do palco da v0.2.1 (`FigurantePalcoV21`); o que se mede e o catalogo de corpos (a fila das racas, com a aparencia
/// de nascenca -- o primeiro corpo da lista) e a porta de aparencia dos NPCs (`AparenciaDeNpc`, com o molde do torneio).
/// </summary>
public sealed partial class GameServer
{
	/// <summary>
	/// Uma fila de figurantes, um por raca, cada um na sua CASA (em tiles a partir do jogador: quem chama escolhe, e o robo escolhe casas fora
	/// dos paineis da tela).
	/// </summary>
	internal List<int> PalcoCorpos_Fila(int id, string[] racas, (float X, float Y)[] casas)
	{
		if (!_players.TryGetValue(id, out ServerPlayer? pl)) return [];
		float t = ZoneCollision.TileSize;
		var ids = new List<int>();
		for (int i = 0; i < racas.Length && i < casas.Length; i++)
			ids.Add(FigurantePalcoV21(pl, racas[i], racas[i], new Vec2(casas[i].X * t, casas[i].Y * t), 5_000_000).Id);
		return ids;
	}

	/// <summary>
	/// Um Frost Demon por CASA (em tiles a partir do jogador), vestido pela porta dos NPCs (`AparenciaDeNpc`) com o molde do torneio -- cada
	/// um com a sua semente, como o `NascerLutador` faz.
	/// </summary>
	internal List<int> PalcoCorpos_FrostDoTorneio(int id, (float X, float Y)[] casas)
	{
		if (!_players.TryGetValue(id, out ServerPlayer? pl) || _moldes?.Get(_torneioCfg.MoldeDoNpc) is not { } molde) return [];
		float t = ZoneCollision.TileSize;
		var ids = new List<int>();
		for (int i = 0; i < casas.Length; i++)
		{
			ServerPlayer f = FigurantePalcoV21(pl, $"Frost {i + 1}", "Frost Demon", new Vec2(casas[i].X * t, casas[i].Y * t), 5_000_000);
			f.Visual = AparenciaDeNpc(molde, "Frost Demon", "Male", (ulong)(5_000 + 131 * i));
			TrocarAparencias(f);
			ids.Add(f.Id);
		}
		return ids;
	}

	/// <summary>
	/// (2026-10-24) OS ANDROIDES 17 E 18, um em cada CASA, vestidos pela porta dos NPCs (`AparenciaDeNpc`) com os moldes deles -- a arte que
	/// o dono trouxe. Devolve os dois ids, o 17 primeiro.
	/// </summary>
	internal List<int> PalcoCorpos_Androides(int id, (float X, float Y)[] casas)
	{
		if (!_players.TryGetValue(id, out ServerPlayer? pl) || _moldes == null || casas.Length < 2) return [];
		float t = ZoneCollision.TileSize;
		var ids = new List<int>();
		foreach ((string molde, string genero, int i) in new[] { ("androide_17", "Male", 0), ("androide_18", "Female", 1) })
		{
			if (_moldes.Get(molde) is not { } m) continue;
			ServerPlayer f = FigurantePalcoV21(pl, m.Nome, "Human", new Vec2(casas[i].X * t, casas[i].Y * t), 5_000_000);
			f.Genero = genero;
			f.Visual = AparenciaDeNpc(m, "Human", genero, (ulong)(7_000 + i));
			TrocarAparencias(f);
			ids.Add(f.Id);
		}
		return ids;
	}

	/// <summary>O primeiro corpo masculino que o catalogo do servidor da a esta raca -- o de repouso de quem nasce dela.</summary>
	internal string PalcoCorpos_PrimeiroCorpo(string raca) => _visual?.CorposDe(raca).Para("Male").FirstOrDefault() ?? "";

	/// <summary>Tira os figurantes do palco, avisando a zona (`PalcoV21_TirarOFigurante`).</summary>
	internal void PalcoCorpos_Tirar(IEnumerable<int> ids)
	{
		foreach (int i in ids.ToList()) PalcoV21_TirarOFigurante(i);
	}

	// =====================================================================
	// O DESFILE DAS FOLHAS DE CORPO DE FORA DO CATALOGO (`--diagestouro --avulsos`, o pedido 239)
	// =====================================================================

	/// <summary>
	/// O FIGURINO de um figurante do desfile: a folha que ele tem de vestir na tela de quem o ve, a raca e o genero do corpo, e o que da
	/// ficha escolhe a folha -- o indice do corpo (`Appearance.Corpo`), a forma de Frost do primeiro degrau, ou uma das duas marcas que so
	/// o servidor escreve no pacote (o recem-nascido, o Neo Tuffle no proprio corpo).
	/// </summary>
	private readonly record struct Figurino(string Folha, string Raca, string Genero = "Male", int Corpo = 0, string Frost = "",
											bool Bebe = false, bool Tuffle = false);

	/// <summary>Quantas formas de Frost desfilam de cada vez: o catalogo delas (54) sai em tres levas.</summary>
	private const int FrostPorLeva = 18;

	/// <summary>
	/// (2026-11-20, o pedido 239) OS GRUPOS DO DESFILE, na ordem em que a bancada os chama: o nome de cada um e o elenco dele.
	///
	/// SAO AS FOLHAS QUE O `VisualCatalog.CorpoSprite` DEVOLVE E QUE NAO MORAM NO `visual.json` -- o corpo de quem tem folha propria: a
	/// tropa do Freeza, o Cui e as Forcas Ginyu, os capangas do Babidi, os degraus do bio-androide e o Cell Jr, o Majin da saga e o Kid
	/// Boo, o Patriarca, a 18, o Bills, o Whis, o Interceptador, os dois bebes, o Neo Tuffle e as formas do Frost. Cada linha sai do
	/// simbolo do Core que o `CorpoSprite` consulta, e nao de um nome de arquivo escrito aqui. (A folha de bicho tem o palco dela, o
	/// `ZooDeTeste`.)
	///
	/// O PRIMEIRO GRUPO E O CONTROLE: dois humanos de corpo de catalogo. O que ele faz e gastar antes da medida a leitura das folhas de
	/// catalogo que todo figurante humano puxa (o corpo padrao e os olhos), se a zona ainda nao as tinha lido -- nas rodadas de
	/// 2026-11-20 ele esperou 0,0 ms em todas menos uma (2,5 ms).
	/// </summary>
	private (string Nome, Figurino[] Elenco)[] GruposDoDesfile()
	{
		const string H = "Human", Bio = "BioAndroid", Frost = "Frost Demon";
		string De(string raca, string genero) =>
			_visual?.CorposDe(raca).Para(genero).FirstOrDefault()
			?? (genero == "Female" ? Jandirus.Core.Appearance.VisualCatalog.CorpoPadraoF : Jandirus.Core.Appearance.VisualCatalog.CorpoPadraoM);

		var grupos = new List<(string, Figurino[])>
		{
			("o CONTROLE (dois humanos de corpo de catalogo)", [new(De(H, "Male"), H), new(De(H, "Female"), H, "Female")]),
			("a TROPA do Freeza",
			 [.. Jandirus.Core.Npc.FolhasDaTropa.Folhas.Select((f, i) => new Figurino(f, H, Corpo: Jandirus.Core.Npc.FolhasDaTropa.PrimeiroCorpo + i))]),
			("o Cui e as Forcas Ginyu",
			 [.. Jandirus.Core.Npc.CapangasDoFreeza.Folhas.Select((f, i) => new Figurino(f, H, Corpo: Jandirus.Core.Npc.CapangasDoFreeza.PrimeiroCorpo + i))]),
			("o Pui Pui, o Dabura, o Babidi e o Yakon",
			 [.. Jandirus.Core.Npc.CapangasDoBabidi.Folhas.Select((f, i) => new Figurino(f, H, Corpo: Jandirus.Core.Npc.CapangasDoBabidi.PrimeiroCorpo + i))]),
			("os degraus do bio-androide e o Cell Jr",
			 [.. Jandirus.Core.Races.BioAndroids.Corpos.Select((f, i) => new Figurino(f, Bio, Corpo: i)),
			  new(Jandirus.Core.Npc.TorneioDoCell.FolhaDoCellJr, Bio, Corpo: Jandirus.Core.Npc.TorneioDoCell.CorpoDoCellJr)]),
			// (2026-12-16, o pedido 403) As folhas reservadas tambem passam pelo desfile.
			("as tres evolucoes do Demon",
			 [.. Jandirus.Core.Races.EvolucaoDemonio.Corpos.Select((f, i) =>
				new Figurino(f, "Demon", Corpo: Jandirus.Core.Races.EvolucaoDemonio.PrimeiroCorpo + i))]),
			("o Majin da saga e o Kid Boo",
			 [.. Jandirus.Core.Races.SagaDoMajin.Corpos.Select((f, i) => new Figurino(f, H, Corpo: Jandirus.Core.Races.SagaDoMajin.PrimeiroCorpo + i)),
			  new(Jandirus.Core.Races.SagaDoMajin.FolhaDaFormaPura, H, Corpo: Jandirus.Core.Npc.SagaDoBuu.CorpoDoKidBoo)]),
			("o Patriarca, a 18, o Bills, o Whis, o Interceptador, os dois bebes e o Neo Tuffle",
			 [new(Jandirus.Core.Npc.Patriarca.Folha, H, Corpo: Jandirus.Core.Npc.Patriarca.Corpo),
			  new(Jandirus.Core.Npc.Androides.FolhaDa18, H, "Female", Corpo: Jandirus.Core.Npc.Androides.CorpoDa18),
			  new(Jandirus.Core.Npc.BillsEWhis.FolhaDoCorpo(Jandirus.Core.Npc.BillsEWhis.RacaDoBills) ?? "", Jandirus.Core.Npc.BillsEWhis.RacaDoBills),
			  new(Jandirus.Core.Npc.BillsEWhis.FolhaDoCorpo(Jandirus.Core.Npc.BillsEWhis.RacaDoWhis) ?? "", Jandirus.Core.Npc.BillsEWhis.RacaDoWhis),
			  new(Jandirus.Core.Tech.Companheiros.FolhaDoCorpo(Jandirus.Core.Tech.Companheiros.RacaDoInterceptador) ?? "",
				  Jandirus.Core.Tech.Companheiros.RacaDoInterceptador),
			  new(Jandirus.Core.Appearance.VisualCatalog.CorpoDeBebeM, H, Bebe: true),
			  new(Jandirus.Core.Appearance.VisualCatalog.CorpoDeBebeF, H, "Female", Bebe: true),
			  new(Jandirus.Core.Appearance.VisualCatalog.CorpoDoNeoTuffle, RacaDoTuffle, Tuffle: true)]),
		};

		string[] formas = Jandirus.Core.Races.FormasDeFrost.Catalogo;
		for (int de = 0; de < formas.Length; de += FrostPorLeva)
		{
			int ate = Math.Min(formas.Length, de + FrostPorLeva);
			grupos.Add(($"as formas do Frost, da {de + 1} a {ate} de {formas.Length}",
						[.. formas[de..ate].Select(n => new Figurino(Jandirus.Core.Races.FormasDeFrost.Caminho(n), Frost, Frost: n))]));
		}
		return [.. grupos];
	}

	/// <summary>Os nomes dos grupos do desfile, na ordem. O indice de cada um e o que o <see cref="PalcoCorpos_Desfile"/> recebe.</summary>
	internal string[] PalcoCorpos_GruposDoDesfile() => [.. GruposDoDesfile().Select(g => g.Nome)];

	/// <summary>
	/// (2026-11-20, o pedido 239) UM GRUPO DO DESFILE EM VOLTA DE UM JOGADOR: um figurante de bancada por figurino, em duas fileiras (dois
	/// tiles ao norte e dois ao sul dele, de um tile e meio em um tile e meio), cada um vestido da folha dele pelo caminho de todo corpo --
	/// a ficha de aparencia no pacote de sempre (`TrocarAparencias`), e o `CorpoSprite` do lado de quem ve. Devolve o id e a folha que
	/// cada um tem de estar vestindo. Sem mente e sem tela: ficam parados ate o <see cref="PalcoCorpos_Tirar"/>.
	/// </summary>
	internal List<(int Id, string Folha)> PalcoCorpos_Desfile(int id, int grupo)
	{
		var saida = new List<(int, string)>();
		(string Nome, Figurino[] Elenco)[] grupos = GruposDoDesfile();
		if (!_players.TryGetValue(id, out ServerPlayer? pl) || grupo < 0 || grupo >= grupos.Length) return saida;

		const int PorFileira = 9;
		float t = ZoneCollision.TileSize;
		Figurino[] elenco = grupos[grupo].Elenco;
		for (int i = 0; i < elenco.Length; i++)
		{
			Figurino f = elenco[i];
			var casa = new Vec2((i % PorFileira - (PorFileira - 1) / 2f) * 1.5f * t, (i / PorFileira == 0 ? -2 : 2) * t);
			ServerPlayer c = FigurantePalcoV21(pl, $"Desfile {grupo}.{i + 1}", f.Raca, casa, 5_000_000);
			c.Genero = f.Genero;
			c.Visual.Corpo = f.Corpo;
			if (f.Frost.Length > 0) c.Visual.FormasDeFrost = [f.Frost];
			if (f.Bebe) c.BebeRestanteS = Jandirus.Core.Races.Filhos.SegundosDeBebe;
			if (f.Tuffle) c.Ficha.NeoTuffle = true;
			TrocarAparencias(c);
			saida.Add((c.Id, f.Folha));
		}
		return saida;
	}
}
