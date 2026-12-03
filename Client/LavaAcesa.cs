using Godot;
using Jandirus.Core.World;

namespace Jandirus.Client;

/// <summary>
/// ============================ A LAVA COM LUZ PROPRIA (o pedido 273, 2026-11-30) ============================
/// O dono: *"faca o sprite de lava/magma ter luz propria pois sinto q em planetas vulcanicos eles estao mt escuros"*.
///
/// A LAVA NAO ESCURECE. Ela era chao comum debaixo do `CanvasModulate` do dia (`Iluminacao`): a meia-noite a lava dos Vulcanicos
/// gerados caia de luminancia 0,68 (a arte) pra ~0,09 na lua nova e ~0,17 na cheia (medido na tela: 0,158, com a lua minguante gibosa,
/// em 2026-12-01) -- um quarto do que ela e, ou menos. Agora todo tile de lava leva um `CanvasItemMaterial`
/// `unshaded`, o mesmo jeito de todo efeito de ki do projeto (`FeixeDeKi.gdshader`): de dia e de noite ela sai com a cor da arte, e o
/// chao em volta continua seguindo o dia, a noite e o clima. Este material NAO CLAREIA O ENTORNO: quem clareia e a `LuzDaLava` (o pedido 275, 2026-12-01).
///
/// UM MATERIAL POR TILE, NO TILESET COMPARTILHADO, o molde do `VentoNaVegetacao`. A lava dos pre-feitos esta misturada na camada `Chao`
/// dos `.pedacos` (o Inferno tem 84.427 celulas dela) e a dos gerados divide a camada com a praia e a planicie: um material na CAMADA
/// acenderia o chao inteiro. No tile (`TileData.Material`) ele vale so pra lava, em todo lugar, sem camada nova e sem custo por celula.
/// O `PlanetaProcedural` evita mudar o tileset por conteudo que depende da ZONA (a tinta); a lava acesa e igual em todo lugar.
///
/// QUAIS TILES, PELO NOME (o `tiles.json`, pelo `CatalogoDeTiles`: o id de fonte muda a cada reconversao):
///   * as folhas `Lava2017` e `Lava2017__anim` INTEIRAS -- so tem lava (115 e 11 tiles no `tileset.tres` de 2026-11-30): a dos pre-feitos;
///   * a linha do estado "7" na tira `Waters__anim` -- a lava dos Vulcanicos gerados: a paleta deles pinta a tira (o quadro parado do "7",
///     na `Waters`, ninguem pinta mais, e fica como esta). O resto da tira e AGUA. Estado que o indice nao conhece nao acende nada.
/// O material vai na coordenada BASE de cada tile: os quadros de uma animacao sao o mesmo tile (`animation_frame_N` e propriedade dele), e
/// nenhum destes atlas tem tile alternativo (contados no `tileset.tres` de 2026-11-30: zero).
///
/// O TILESET MUDA UMA VEZ SO, na entrada (`World._Ready`), no objeto que o `World._tilesetVivo` segura pelo processo inteiro: toda carga
/// do `tileset.tres` depois dela (a cena pre-feita pelo `ext_resource`, o `PlanetaProcedural`, as rebrotas) cai no cache e recebe o
/// MESMO objeto, ja aceso. Quem prova isso em jogo e a `--diaglava` (a camada desenhada usa o tileset que foi aceso).
/// ================================================================================================================
/// </summary>
public static class LavaAcesa
{
	/// <summary>As folhas que sao lava de ponta a ponta: todo tile delas acende.</summary>
	public static readonly string[] FolhasDeLava = ["Lava2017", "Lava2017__anim"];

	/// <summary>Os estados de lava dentro de folhas de agua: so o tile deles acende.</summary>
	public static readonly (string Atlas, string Estado)[] EstadosDeLava = [("Waters__anim", "7")];

	private static CanvasItemMaterial? _material;

	/// <summary>
	/// O MATERIAL DE TODO TILE DE LAVA: um so, do processo -- estatico tambem pra segurar o shader que o motor gera pra ele (e a pipeline
	/// que o `Aquecimento` monta), e pra a chave de teste (<see cref="ApagadaDeTeste"/>) valer em todo tile de uma vez.
	/// </summary>
	public static CanvasItemMaterial Material => _material ??= new CanvasItemMaterial { LightMode = CanvasItemMaterial.LightModeEnum.Unshaded };

	/// <summary>O tileset que recebeu o material. Pro robo: a camada desenhada tem de usar este mesmo objeto.</summary>
	public static TileSet? Preparado { get; private set; }

	/// <summary>Quantos tiles de lava levam o material. Pro robo e pro log.</summary>
	public static int TilesAcesos { get; private set; }

	/// <summary>Quantas vezes o tileset foi de fato percorrido. Pro robo: chamar de novo com o mesmo tileset nao refaz nada.</summary>
	public static int VezesQueAcendeu { get; private set; }

	/// <summary>
	/// DEFEITO INJETADO (robo `--diaglava`): a lava segue o dia, como o chao -- o jogo de antes. Troca o MODO do material unico (`Normal`,
	/// o modo de quem nao tem material) em vez de tirar o material de cada tile: mexer no `TileData` com o jogo rodando nao tem precedente
	/// no projeto, e faria a camada remontar o desenho (o Inferno tem 84 mil celulas de lava). Que a troca chega a tela sem remontar nada e o
	/// que a regua D da `--diaglava` mede: a lava cai e volta na mesma corrida. Falso em jogo.
	/// </summary>
	public static bool ApagadaDeTeste
	{
		get => Material.LightMode != CanvasItemMaterial.LightModeEnum.Unshaded;
		set => Material.LightMode = value ? CanvasItemMaterial.LightModeEnum.Normal : CanvasItemMaterial.LightModeEnum.Unshaded;
	}

	/// <summary>
	/// Poe o material em todo tile de lava deste tileset, achado pelo nome no <paramref name="indice"/>. Uma vez por tileset: chamar de novo
	/// com o mesmo objeto nao faz nada (o `World._Ready` roda de novo a cada relog, e o tileset e o mesmo). Sem tileset ou sem indice
	/// tambem nao faz nada -- e a regua H da `--diaglava` acusa (nenhum tile aceso).
	/// </summary>
	public static void Preparar(TileSet? ts, CatalogoDeTiles? indice)
	{
		if (ts == null || indice == null || ReferenceEquals(ts, Preparado)) return;
		Preparado = ts;
		VezesQueAcendeu++;
		TilesAcesos = 0;

		var folhas = new HashSet<int>();
		foreach (string nome in FolhasDeLava)
			if (indice.Atlas(nome) is { } folha) folhas.Add(folha.Fonte);
		var estados = new List<(int Fonte, Vector2I Quadro)>();
		foreach ((string nomeDoAtlas, string estado) in EstadosDeLava)
			if (indice.Achar(nomeDoAtlas, estado) is { } c) estados.Add((c.Fonte, new Vector2I(c.X, c.Y)));

		for (int i = 0; i < ts.GetSourceCount(); i++)
		{
			int id = ts.GetSourceId(i);
			if (ts.GetSource(id) is not TileSetAtlasSource atlas) continue;
			if (folhas.Contains(id))
				for (int t = 0; t < atlas.GetTilesCount(); t++) Acender(atlas, atlas.GetTileId(t));
			foreach ((int fonte, Vector2I quadro) in estados)
				if (fonte == id && atlas.HasTile(quadro)) Acender(atlas, quadro);
		}
		GD.Print($"[lava] {TilesAcesos} tile(s) de lava com luz propria");
	}

	private static void Acender(TileSetAtlasSource atlas, Vector2I quadro)
	{
		if (atlas.GetTileData(quadro, 0) is not { } dado) return;
		dado.Material = LavaAcesa.Material;
		TilesAcesos++;
	}

	/// <summary>O lado do quadro do ensaio, em px: o de um tile do mapa.</summary>
	private const float LadoDoEnsaio = 32f;

	/// <summary>
	/// (2026-11-30, o pedido 273) O ENSAIO DA LAVA ACESA, pro `Aquecimento`: um sprite do tamanho de um tile com o material da lava. O shader
	/// que o motor gera pra um `CanvasItemMaterial` `unshaded` de mistura comum nao era desenhado por ato nenhum (os de ki sao `unshaded` e
	/// SOMAM: outro shader), e a pipeline dele nascia no quadro em que a primeira lava do processo entrava na tela. UM QUADRO RECORTADO DA
	/// RADIAL DAS LUZES, como o do vento: a pipeline e do shader e do jeito de desenhar, e nao da textura. Morre com o palco do aquecimento.
	/// </summary>
	public static void Ensaiar(Node2D pai, Vector2 onde)
	{
		pai.AddChild(new Sprite2D
		{
			Name = "LavaDoEnsaio",
			Texture = new AtlasTexture { Atlas = Fogo.Radial(LuzDeKi.RaioDaTextura), Region = new Rect2(64, 64, LadoDoEnsaio, LadoDoEnsaio) },
			Material = LavaAcesa.Material,
			Position = onde,
		});
	}
}
