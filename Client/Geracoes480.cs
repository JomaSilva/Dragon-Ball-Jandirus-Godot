using System.Runtime.InteropServices;
using System.Text.Json;
using Godot;
using Jandirus.Core.Appearance;

namespace Jandirus.Client;

// (2026-12-21, o pedido 480) As chaves da ficha continuam sendo as da arte do jogo. Uma folha por idade, compartilhada entre todos.
// (2026-12-22, o pedido 481) A arte mora inteira em Assets/Sprites/Generations: Corpos, Roupas e Cabelos. Todo PNG e CINZA (cinza e alfa) e
// guarda uma chave por tom. A cor sai das tabelas na hora de montar a folha (`PaletaCorpo481`, `PaletaRoupa470`, cabelos.json), e o mapa das
// familias sai da mesma chave. O PNG e importado como IMAGEM, e nao como textura: assim ele existe no jogo exportado e uma thread o le.
//
// A FOLHA NASCE PRONTA FORA DA THREAD PRINCIPAL quando alguem a pede antes (`Adiantar`): ler, pintar, criar a textura e os quadros. Quem veste
// so recolhe. O que ninguem adiantou e montado na hora, e a espera entra na conta da `FolhasPresas.EsperaDeTeste`, como toda folha do jogo.
internal static class Geracoes480
{
	internal const string Pasta = "res://Assets/Sprites/Generations/";

	/// <summary>A prova dos ciclos originais das capas usa o atlas que tem esses ciclos (`RoboDaCapa`). Falso em jogo, sempre.</summary>
	internal static bool OriginaisDaBancada;

	internal static T Ler<T>(string nome) => JsonSerializer.Deserialize<T>(Godot.FileAccess.GetFileAsString(Pasta + nome + ".json"))!;

	/// <summary>Nome da pose -> pares (quadro, duracao). Os 193 quadros sao os mesmos em toda folha nova.</summary>
	internal static readonly Dictionary<string, double[][]> Poses = Ler<Dictionary<string, double[][]>>("poses");

	// ============================ OS CHEFES DE SAGA DO FREEZA ============================
	// O jogador Frost conserva a arte antiga, que o Generations nao tem. So o corpo que o servidor marca como do chefe troca de folha.
	private const string Chefe = "res://Assets/Sprites/Generations/Corpos/Adulto/";
	internal static string DoChefe(string caminho) => caminho.GetFile().GetBaseName() switch
	{
		"Changling - Form 1" or "Changeling Frieza 2" => Chefe + "Freeza forma 1.png",
		"Changling - Form 2" => Chefe + "Freeza forma 2.png",
		"Changling - Form 3" => Chefe + "Freeza forma 3.png",
		"Changeling Form 4" or "Changeling Frieza 100% 3" => Chefe + "Freeza forma final.png",
		_ => caminho
	};

	// ============================ A CAUDA DO SAIYAJIN ============================
	// O corpo tem 16 colunas e a cauda original tem 5. Um mesmo quadro de treino pode mostrar duas fases da cauda. A tabela guarda o encaixe na
	// cintura, os quadros em que o corpo passa na frente da raiz e os que espelham a cauda.
	private sealed record Cintura(Dictionary<int, int[]>[] Encaixe, HashSet<int> Atras, HashSet<int> Espelho);
	private static readonly Cintura Adulta, Jovem;

	static Geracoes480()
	{
		using var cauda = JsonDocument.Parse(Godot.FileAccess.GetFileAsString(Pasta + "cauda.json"));
		Cintura De(string idade) => new(
			cauda.RootElement.GetProperty("encaixe_" + idade).Deserialize<Dictionary<int, int[]>[]>()!,
			cauda.RootElement.GetProperty("atras_" + idade).Deserialize<HashSet<int>>()!,
			cauda.RootElement.GetProperty("espelho_" + idade).Deserialize<HashSet<int>>()!);
		(Adulta, Jovem) = (De("A"), De("J"));
	}

	private static Cintura Da(bool jovem) => jovem ? Jovem : Adulta;
	internal static bool EspelharCauda(bool jovem, int quadro) => Da(jovem).Espelho.Contains(quadro);

	// A pose do corpo determina a vista real. Os indices sao do PNG original da cauda. O treino tem duas fases, ambas regidas pelos tempos de
	// Tail.tres.
	private static readonly string[] AnimacoesDaCauda =
	[
		"walk_south", "walk_north", "walk_east", "walk_west", "meditate",
		"flight_mov_south", "flight_mov_north", "flight_mov_east", "flight_mov_west",
		"kb", "kb", "kb", "kb",
		"train_south", "train_north", "train_east", "train_west",
		"train_south", "train_north", "train_east", "train_west", "ko"
	];

	internal static string? CaudaDaPose(string? pose, bool jovem) =>
		pose != null && Poses.TryGetValue(pose, out var pares) ? AnimacoesDaCauda[Da(jovem).Encaixe[(int)pares[0][0]].Keys.First()] : null;

	internal static Vector2 CinturaFrontal(bool jovem)
	{
		var xy = Da(jovem).Encaixe[0].Values.First();
		return new Vector2(xy[0], xy[1]);
	}

	internal static bool EncaixeDaCauda(AnimatedSprite2D corpo, AnimatedSprite2D rabo, bool jovem, out Vector2 pos,
		ShaderMaterial? material = null)
	{
		pos = Vector2.Zero;
		if (corpo.SpriteFrames.GetFrameTexture(corpo.Animation, corpo.Frame) is not AtlasTexture c ||
			rabo.SpriteFrames.GetFrameTexture(rabo.Animation, rabo.Frame) is not AtlasTexture r) return false;
		static int Indice(Rect2 regiao, int colunas) =>
			(int)regiao.Position.X / 32 + (int)regiao.Position.Y / 32 * colunas;
		var cintura = Da(jovem);
		int i = Indice(c.Region, 16);
		if ((uint)i >= cintura.Encaixe.Length || !cintura.Encaixe[i].TryGetValue(Indice(r.Region, 5), out var xy)) return false;
		pos = new Vector2(xy[0], xy[1]);
		if (material != null)
		{
			rabo.FlipH = cintura.Espelho.Contains(i);
			OcluirRaiz(material, cintura.Atras.Contains(i) ? c : null, r, pos, rabo.FlipH);
		}
		return true;
	}

	// Somente nas vistas de frente ou com o braco na frente da raiz. A roupa
	// continua em sua camada. Nenhuma textura e redesenhada ou copiada por quadro.
	internal static void OcluirRaiz(ShaderMaterial material, AtlasTexture? corpo, AtlasTexture? rabo, Vector2 pos, bool espelho = false)
	{
		if (corpo == null || rabo == null)
		{
			material.SetShaderParameter("recorte_cauda", Vector4.Zero);
			material.SetShaderParameter("frente_cauda", default(Variant));
			return;
		}
		var canto = corpo.Region.Position;
		var deslocamento = pos - rabo.Region.Position;
		if (espelho) deslocamento.X = pos.X + 31 + rabo.Region.Position.X;
		material.SetShaderParameter("frente_cauda", corpo.Atlas);
		// Origem do corpo + 1 para distinguir a primeira celula do recorte desligado.
		material.SetShaderParameter("recorte_cauda", new Vector4((canto.X + 1) * (espelho ? -1 : 1), canto.Y, deslocamento.X, deslocamento.Y));
	}

	internal static void CopiarRecorte(ShaderMaterial origem, ShaderMaterial destino)
	{
		if (origem.GetShaderParameter("recorte_cauda") is { VariantType: Variant.Type.Vector4 } recorte && recorte.AsVector4().X != 0)
		{
			destino.SetShaderParameter("recorte_cauda", recorte);
			destino.SetShaderParameter("frente_cauda", origem.GetShaderParameter("frente_cauda"));
		}
	}

	// ============================ QUE DESENHO CADA CAMINHO DO JOGO VESTE ============================
	/// <summary>A chave da silhueta no painel de luta (silhuetas437.json): o caminho do corpo, ou o id da folha jovem, que tem contorno proprio.</summary>
	internal static string ParaPainel(string caminho, bool jovem) =>
		jovem && PaletaCorpo481.Da(caminho, true) is { } f && f.Id[0] == 'J' ? f.Id : caminho;

	// As tres peles usam os mesmos bracos, com a paleta da ficha em cada idade.
	private static string? Musculoso(string caminho, bool jovem) => (jovem ? "JMusculo" : "AMusculo") + caminho switch
	{
		CorposDeForma.MusculosoClaro => "",
		CorposDeForma.MusculosoMoreno => "43",
		CorposDeForma.MusculosoNegro => "39",
		_ => "?"
	} is var id && id.EndsWith('?') ? null : id;

	/// <summary>A folha nova que este caminho veste, ou nulo quando ele conserva a arte antiga.</summary>
	internal static PaletaCorpo481.Folha481? CorpoDe(string caminho, bool jovem) => OriginaisDaBancada ? null
		: PaletaCorpo481.DoId(Musculoso(caminho, jovem)) ?? PaletaCorpo481.Da(caminho, jovem);

	/// <summary>O numero do corpo no pacote (41 e o Homem claro), ou -1. O Cell Jr e o 304, na faixa dos corpos pequenos.</summary>
	internal static int Numero(string caminho) => PaletaCorpo481.Da(caminho) is { } f && (f.Id[0] == 'A' || f.Id[0] == 'V' && !VilaoSemNumeroDeTeste)
		&& int.TryParse(f.Id.AsSpan(1), out int n) ? n : -1;

	/// <summary>
	/// DEFEITOS INJETADOS (--geracoes480): o Cell Jr volta a usar o mapa de membros do adulto; e a cor "Olhos" do Bio-Androide deixa de pintar a
	/// iris. Falsos em jogo, sempre.
	/// </summary>
	internal static bool VilaoSemNumeroDeTeste, OlhoDoBioSemMapaDeTeste;

	// (2026-12-22, o pedido 481) De que membro e cada ponto das 193 poses e o que esta atras dele, por idade (tres bytes por ponto). Ver
	// `membros` no Personagem.gdshader. O primeiro byte e o membro vezes 40, mais 10 nos pontos da cintura pra baixo.
	// (2026-12-23) A folha que ja traz rabo ou asa no desenho (Freeza, Bio, Janemba, Bills) tem o mapa dela, com esses pontos em (0, 0, 0).
	private static readonly Dictionary<string, (byte[] Pontos, ImageTexture Textura)> _membros = new(StringComparer.Ordinal);
	private static readonly Dictionary<string, bool> _temMapa = new(StringComparer.Ordinal);
	internal static (byte[] Pontos, ImageTexture Textura) Membros(bool jovem, SpriteFrames? corpo = null)
	{
		string chave = jovem ? "Jovem" : "Adulto";
		if (corpo != null && !RaboCaiComOMembroDeTeste && PaletaCorpo481.DoId(corpo.GetMeta("g480", "").AsString()) is { } f)
		{
			string dela = f.Png.GetFile();
			if (!_temMapa.TryGetValue(dela, out bool tem)) tem = _temMapa[dela] = ResourceLoader.Exists(Pasta + "Membros/" + dela + ".png");
			if (tem) chave = dela;
		}
		if (_membros.TryGetValue(chave, out var pronto)) return pronto;
		var img = ResourceLoader.Load<Image>(Pasta + "Membros/" + chave + ".png");
		if (img.GetFormat() != Image.Format.Rgb8) { img = (Image)img.Duplicate(); img.Convert(Image.Format.Rgb8); }
		var par = (img.GetData(), NaPlaca(img));
		_membros[chave] = par;
		return par;
	}

	/// <summary>DEFEITO INJETADO (bancada --geracoes480): o rabo desenhado na folha volta a cair com o braco e a perna. Falso em jogo, sempre.</summary>
	internal static bool RaboCaiComOMembroDeTeste;

	/// <summary>Os arquivos desses mapas, pro lobby trazer: sem isto o primeiro ferimento de cada corpo esperava o disco no meio da luta.</summary>
	internal static IEnumerable<string> ArquivosDosMembros() =>
		ResourceLoader.ListDirectory(Pasta + "Membros").Where(a => a.EndsWith(".png", StringComparison.Ordinal)).Select(a => Pasta + "Membros/" + a);

	private const string PastaDasRoupas = "res://Assets/Sprites/Clothes/";
	internal const string Pelagem = PastaDasRoupas + "SSj4_Body.tres", Aureola = PastaDasRoupas + "Halo.tres";
	internal const string Regata = PastaDasRoupas + "Clothes_TankTopandPants.tres";
	internal static bool EhBrinco(string caminho) =>
		caminho is PastaDasRoupas + "Potara-Equipped.tres" or PastaDasRoupas + "potara.tres" or PastaDasRoupas + "potaraleft.tres"
			or PastaDasRoupas + "potararight.tres";

	/// <summary>Toda peca com familias de cor tem o corte da base nova, e so ela.</summary>
	internal static bool TemPeca(string caminho) => PaletaRoupa470.Canais(caminho) > 0;

	// So ha variante onde os ombros, luvas ou pulsos mudam de posicao.
	private static readonly HashSet<string> PecasDoBulk = new(StringComparer.Ordinal)
	{
		"Black Goku Suit Fixed", "Chained Arms", "Clothes Arm Pads", "Clothes Armbands", "Clothes, Demon Arm", "Clothes, Saiyan Gloves", "ClothesSaiyanGloves",
			"Clothes_ArmBands",
		"Clothes_Gloves", "Clothes_Pants", "Clothes_SaiyanSuit", "Clothes_TurtleSuit", "Clothes_WarriorPants", "Clothes_Wristband", "Fusion clothes",
		"PredatorWristBracerR", "VVGauntletBlack", "Wristbands"
	};
	private static string NomeDaPeca(string caminho) =>
		(caminho.StartsWith(PastaDasRoupas, StringComparison.Ordinal) ? caminho[PastaDasRoupas.Length..] : caminho.GetFile()).GetBaseName();
	internal static bool PecaDoBulk(string caminho, bool jovem = false) => TemPeca(caminho) && PecasDoBulk.Contains(NomeDaPeca(caminho).GetFile());

	// (2026-12-23, o pedido 481) NO SUPER SAIYAJIN 4 A ROUPA ACIMA DA CINTURA SOME -- o dono: *"no ssj4 a roupa acima da cintura deve sempre sumir,
	// todas, ao sair da forma elas voltam"*. Destas aqui fica o que esta da cintura pra baixo: a calca, a bota, a faixa, a saia do manto. As outras so
	// existem em cima, ou estao penduradas la (a capa, o casaco aberto, a aba da armadura), e somem inteiras.
	private static readonly HashSet<string> PecasDeBaixo = new(StringComparer.Ordinal)
	{
		"Abdominal_Machinegun", "Android17 Suit", "Armadura Bardock 3", "Armor 8", "Armor, Azure", "Armour", "Beerus Inspired Suit (DU)", "Black Goku Suit Fixed",
		"Blue suit", "BrolyWaistrobe", "Clothes Arm Pads", "Clothes Daimaou", "Clothes Elder Kaio", "Clothes Guardian", "Clothes Tuxedo", "Clothes, Kimono",
		"Clothes, Saiyan Shoes", "ClothesAssassin", "ClothesAssassinHoodless", "ClothesFemaleShorts", "ClothesFullYardrat", "ClothesGiFemale", "ClothesKimono",
		"ClothesNaraku", "ClothesSaiyanShoes", "ClothesSaiyanSuit", "ClothesTsurusennin", "ClothesTuxedo", "ClothesUnderwear", "Clothes_ArmorTorsoandBoots",
		"Clothes_Belt", "Clothes_BeltBuckle", "Clothes_Boots", "Clothes_CelesRobe", "Clothes_CloudSOLDIER", "Clothes_GiBottom", "Clothes_GiCustom", "Clothes_GiTop",
		"Clothes_GohanGi", "Clothes_GokuDBSSuit", "Clothes_GokuJacketandPants", "Clothes_Heros_Tunic", "Clothes_Hit", "Clothes_HoodedCloak", "Clothes_HoodlessCloak",
		"Clothes_Jotaro", "Clothes_KaioSuit", "Clothes_Pants", "Clothes_Ronin", "Clothes_RoshiSuit", "Clothes_SaiyanSuit", "Clothes_Sash", "Clothes_Shoes",
		"Clothes_TankTopandPants", "Clothes_TimePatrolCoat", "Clothes_TurtleSuit", "Clothes_VegetaDBSArmor", "Clothes_VegetaSaiyanSagaArmor", "Clothes_WaistRobe",
		"Clothes_WarriorPants", "DragonAkatsukiOutfit", "El Hermano Suit", "Fusion clothes", "Golden Armor", "Gray suit", "Guild Armor Gold",
		"Jiraya Chill Clothe black + blue", "Jumpsuit", "Leather pants white strips", "Phoenix Full", "Phoenix Full (Makyo)", "Phoenix Full (Moonlight)",
		"Phoenix Full (Negative Makyo)", "Phoenix Full (Negative)", "PhoenixFull", "PhoenixFullMakyo", "PhoenixFullMoonlight", "PhoenixFullNegative",
		"PhoenixFullNegativeMakyo", "Pride Trooper Suit", "Red cool Custom Suit(edited)", "Suraya Gi Two Piece", "Tien Clothes", "TuffleTux",
		"Uncoloured Armour Plating", "UncolouredArmourPlating", "Yellow suit", "Zangya Boots", "spacesuit"
	};
	/// <summary>O brinco, a aureola e o scouter nao sao roupa: ficam.</summary>
	internal static bool PerdeACima(string caminho) => TemPeca(caminho) && !EhBrinco(caminho)
		&& caminho is not (Aureola or Jandirus.Core.Items.EquipamentoNoCorpo.FolhaDoScouter);
	internal static bool SobraEmbaixo(string caminho) => PecasDeBaixo.Contains(NomeDaPeca(caminho).GetFile());

	/// <summary>
	/// (2026-12-23, o pedido 481) O corpo que tem pontos por cima da roupa, ou nulo. De costas, o rabo do Bills nasce na frente da calca: a peca que ele
	/// veste sai furada ali, e o corpo aparece. A do jogador, que e a mesma, fica inteira.
	/// </summary>
	internal static string? FrenteDe(string? corpo) =>
		!RoupaPorCimaDoRaboDeTeste && !OriginaisDaBancada && PaletaCorpo481.Da(corpo) is { Frente.Length: > 0 } f ? f.Id : null;
	/// <summary>DEFEITO INJETADO (`--geracoes480`): a roupa tapa a raiz do rabo do Bills. Falso em jogo, sempre.</summary>
	internal static bool RoupaPorCimaDoRaboDeTeste;

	private static string? PngDaPeca(string caminho, bool jovem, bool feminina, bool bulk) => !TemPeca(caminho) ? null
		: (jovem ? "Roupas/Jovem" : "Roupas/Adulto") + (bulk && PecaDoBulk(caminho) ? " musculoso/" : "/") + NomeDaPeca(caminho)
		+ (feminina && !jovem && caminho == Regata ? " feminina" : "");

	// ============================ DO CINZA PARA A TELA ============================
	internal static (byte[] Dados, int Largura, int Altura) Cinza(string png)
	{
		string arquivo = Pasta + png + ".png";
		Image? im = ResourceLoader.Exists(arquivo) ? ResourceLoader.Load<Image>(arquivo, "Image", ResourceLoader.CacheMode.Ignore) : null;
		if (im == null)
		{
			// a bancada tambem roda antes da primeira importacao
			im = new Image();
			if (im.LoadPngFromBuffer(Godot.FileAccess.GetFileAsBytes(arquivo)) != Error.Ok) throw new System.IO.InvalidDataException(arquivo);
		}
		using (im)
		{
			if (im.GetFormat() != Image.Format.La8) throw new System.IO.InvalidDataException(arquivo + " nao esta em cinza e alfa");
			return (im.GetData(), im.GetWidth(), im.GetHeight());
		}
	}

	internal static uint Tinta(Rgb c) => c.R | (uint)c.G << 8 | (uint)c.B << 16 | 0xFF000000;

	/// <summary>A folha colorida: cada chave vira a cor da tabela e o alfa do desenho fica. Chave sem cor na tabela (0) nao pertence a esta camada.
	/// Com o mapa dos membros, so entra o que esta da cintura pra baixo. Com o corpo da frente, ficam de fora os pontos dele que cobrem a roupa.</summary>
	internal static Image Colorir(string png, uint[] cores, byte[]? cintura = null, string? frente = null)
	{
		(byte[] cinza, int w, int h) = Cinza(png);
		if (frente != null && PaletaCorpo481.DoId(frente) is { } corpo)
		{
			byte[] dele = Cinza("Corpos/" + corpo.Png).Dados;
			for (int i = 0; i < cinza.Length; i += 2)
				if (dele[i + 1] > 0 && Array.IndexOf(corpo.Frente, dele[i]) >= 0) cinza[i + 1] = 0;
		}
		var px = new byte[w * h * 4];
		var de = MemoryMarshal.Cast<byte, ushort>(cinza.AsSpan());
		var para = MemoryMarshal.Cast<byte, uint>(px.AsSpan());
		for (int i = 0; i < de.Length; i++)
			if (de[i] > 255 && cores[de[i] & 255] is var cor && cor != 0 && (cintura == null || cintura[i * 3] % 40 != 0))
				para[i] = cor & 0x00FFFFFF | (uint)(de[i] >> 8) << 24;
		return Image.CreateFromData(w, h, false, Image.Format.Rgba8, px);
	}

	/// <summary>Um mapa de dois canais do mesmo desenho (a luz e a familia, ou a sobrancelha): cada chave vira o par da tabela.</summary>
	internal static Image Mapear(string png, ushort[] pares, Image.Format formato = Image.Format.La8)
	{
		(byte[] cinza, int w, int h) = Cinza(png);
		var px = MemoryMarshal.Cast<byte, ushort>(cinza.AsSpan());
		for (int i = 0; i < px.Length; i++) px[i] = px[i] > 255 ? pares[px[i] & 255] : (ushort)0;
		return Image.CreateFromData(w, h, false, formato, cinza);
	}

	// O alfa do mapa diz a familia em oito degraus: o shader a le com round(a * 8). Zero e o ponto que nao recebe tinta.
	private static ushort Par(int luz, int casa) => (ushort)(casa < 0 ? 0 : luz | (((casa + 1) * 255 + 4) / 8) << 8);

	internal static SpriteFrames Quadros(Texture2D atlas, string caminho, Dictionary<string, double[][]> poses, int colunas, int altura)
	{
		var f = new SpriteFrames();
		f.SetPathCache(caminho);
		f.RemoveAnimation("default");
		var quadros = new Dictionary<int, AtlasTexture>();
		foreach (var (nome, pares) in poses)
		{
			using var anim = new StringName(nome);
			f.AddAnimation(anim);
			f.SetAnimationSpeed(anim, 10);
			foreach (var par in pares)
			{
				int i = (int)par[0];
				if (!quadros.TryGetValue(i, out var q))
					quadros[i] = q = new AtlasTexture { Atlas = atlas, FilterClip = true, Region = new Rect2(i % colunas * 32, i / colunas * altura, 32, altura) };
				f.AddFrame(anim, q, (float)Math.Max(0.1, par[1]));
			}
		}
		return f;
	}

	private static SpriteFrames MontarCorpo(string id, string caminho, bool iris)
	{
		var folha = PaletaCorpo481.DoId(id)!;
		var cores = new uint[256];
		// (2026-12-23) A camada da iris so aparece com uma cor escolhida, e essa cor SOMA ao desenho: ele e preto, pra ela sair exata.
		foreach (var t in folha.Tons)
			if (!iris || t.Casa == PaletaCorpo481.Iris) cores[t.Cinza] = Tinta(iris ? new Rgb(0, 0, 0) : t.Cor);
		using var img = Colorir("Corpos/" + folha.Png, cores);
		var tex = NaPlaca(img);
		tex.SetPathCache(iris ? "res://Assets/Sprites/Clothes/Eyes_Black.png" : Pasta + "Corpos/" + folha.Png + ".png");
		tex.SetMeta("g480", true);
		var f = Quadros(tex, caminho, Poses, 16, 32);
		f.SetMeta("g480", iris ? id + "-iris" : id);
		return f;
	}

	private static SpriteFrames MontarPeca(string png, string caminho, byte[]? cintura, string? frente)
	{
		var cores = new uint[256];
		if (cintura == null || SobraEmbaixo(caminho))
			foreach (var t in PaletaRoupa470.Tons(caminho)) cores[t.Cinza] = Tinta(t.Cor);
		using var img = Colorir(png, cores, cintura, frente);
		var tex = NaPlaca(img);
		tex.SetPathCache(Pasta + png + ".png");
		tex.SetMeta("g480", true);
		var f = Quadros(tex, caminho, Poses, 16, 32);
		f.SetMeta("g480", png);
		return f;
	}

	// ============================ A PRATELEIRA ============================
	// Cada folha nova tem 193 quadros e ocupa perto de 1 MB na placa. Guardar todas (mais de 900) nao cabe num computador simples: acima do teto
	// saem as menos usadas que nenhum boneco esta vestindo. A folha feita aqui nao passa pelo cache do ResourceLoader, entao solta-la nao cai no
	// defeito que a `FolhasPresas` descreve.
	private sealed class Guardada(RefCounted oque) { internal readonly RefCounted Oque = oque; internal ulong Uso; }
	private static readonly Dictionary<string, Guardada> Prateleira = new(StringComparer.Ordinal);
	private static readonly Dictionary<string, Task<RefCounted>> NoAr = new(StringComparer.Ordinal);
	private static ulong _relogio;
	internal const int TetoDaPrateleira = 260;
	internal static int NaPrateleira => Prateleira.Count;

	/// <summary>Pede uma folha (ou um mapa) a outra thread. Quem a veste depois so recolhe. So a thread principal chama.</summary>
	internal static void Encomendar(string chave, Func<RefCounted> montar)
	{
		if (Prateleira.ContainsKey(chave)) return;
		if (NoAr.TryGetValue(chave, out var andando)) { Juntando?.Add(andando); return; }
		// quem pediu e foi embora sem vestir deixaria a folha presa aqui: a que ja ficou pronta passa pra prateleira, que tem teto
		if (NoAr.Count >= 64)
			foreach (string pronta in NoAr.Where(p => p.Value.IsCompletedSuccessfully).Select(p => p.Key).ToArray())
				if (NoAr.Remove(pronta, out var t)) Guardar(pronta, t.Result);
		var nova = NoAr[chave] = Task.Run(montar);   // fora do `?.`: com a lista nula ele nem chamaria o Task.Run, e a troca de forma nao pedia nada
		Juntando?.Add(nova);
	}

	/// <summary>As folhas pedidas por um corpo so, enquanto o `CharacterVisual.Adiantar` dele roda: a fila de nascimento espera por elas.</summary>
	internal static List<Task>? Juntando;

	private static void Guardar(string chave, RefCounted pronta)
	{
		if (Prateleira.Count >= TetoDaPrateleira) Desocupar();
		Prateleira[chave] = new Guardada(pronta) { Uso = ++_relogio };
	}

	/// <summary>Quantos KiB de folha nova ja foram pra placa neste processo. So pra bancada: isso cresce uma vez por FOLHA, e nao por corpo.</summary>
	internal static long KiBNaPlacaDeTeste => Interlocked.Read(ref _kib);
	private static long _kib;
	internal static ImageTexture NaPlaca(Image img)
	{
		Interlocked.Add(ref _kib, img.GetDataSize() / 1024);
		return ImageTexture.CreateFromImage(img);
	}

	internal static T? Pegar<T>(string chave, Func<RefCounted> montar) where T : RefCounted
	{
		if (Prateleira.TryGetValue(chave, out var g)) { g.Uso = ++_relogio; return g.Oque as T; }
		ulong t0 = Time.GetTicksUsec();
		RefCounted pronta;
		bool pedida = NoAr.Remove(chave, out var tarefa);
		try { pronta = pedida ? tarefa!.GetAwaiter().GetResult() : montar(); }
		catch (Exception e)
		{
			GD.PushError($"[generations] {chave}: {e.Message}");
			return null;   // quem pediu cai na arte antiga
		}
		FolhasPresas.SomarEspera((Time.GetTicksUsec() - t0) / 1000.0, chave);
		Guardar(chave, pronta);
		return pronta as T;
	}

	// Referencia unica = so a prateleira segura: nenhum node, material ou retrato a esta usando.
	private static void Desocupar()
	{
		foreach (var (chave, _) in Prateleira.OrderBy(p => p.Value.Uso).Where(p => p.Value.Oque.GetReferenceCount() <= 1).Take(TetoDaPrateleira / 8).ToArray())
			Prateleira.Remove(chave);
	}

	internal static void LiberarAmostras()
	{
		Prateleira.Clear();
		NoAr.Clear();
		Retratos.Clear();
	}

	// ============================ OS ICONES ============================
	// O botao da criacao, o item na mochila e a peca no chao mostram um quadro so. A folha inteira ocupa 1 MB na placa e as grades tem perto de
	// trezentos botoes: o icone e uma textura do tamanho do quadro, montada noutra thread desde o aquecimento.
	private sealed class Icone(Image arte, Image? familias) { internal readonly Image Arte = arte; internal readonly Image? Familias = familias;
	internal Texture2D? Textura, Mapa; }
	private static readonly Dictionary<string, Task<Icone>> Retratos = new(StringComparer.Ordinal);

	private static Func<Icone>? Recorte(string caminho)
	{
		if (OriginaisDaBancada) return null;
		string fio = Cabelos480.Encaixar(caminho, corpoNovo: true, jovem: false);
		if (Cabelos480.CoresDaArte(fio) is { } tons) return () => Recortar(Cabelos480.Png(fio), tons, null, 40);
		var cores = new uint[256];
		if (CorpoDe(caminho, false) is { } folha)
		{
			foreach (var t in folha.Tons) cores[t.Cinza] = Tinta(t.Cor);
			return () => Recortar("Corpos/" + folha.Png, cores, null, 32);
		}
		if (PngDaPeca(caminho, false, false, false) is not { } png) return null;
		var pares = new ushort[256];
		foreach (var t in PaletaRoupa470.Tons(caminho)) (cores[t.Cinza], pares[t.Cinza]) = (Tinta(t.Cor), Par(t.Luz, t.Canal));
		return () => Recortar(png, cores, pares, 32);
	}

	private static Icone Recortar(string png, uint[] cores, ushort[]? pares, int altura)
	{
		(byte[] dados, int w, _) = Cinza(png);
		int Ponto(int quadro, int i) => ((i / 32 * w) + quadro * 32 + i % 32) * 2;
		int Tamanho(int quadro) => Enumerable.Range(0, 32 * altura).Count(i => dados[Ponto(quadro, i) + 1] > 0 && cores[dados[Ponto(quadro, i)]] != 0);
		// de frente; o que quase nao aparece de frente (a mochila, o casco) vai na direcao em que mais aparece
		int q = Tamanho(0) >= 12 ? 0 : Enumerable.Range(0, 4).MaxBy(Tamanho);
		var arte = new byte[32 * altura * 4];
		var mapa = pares == null ? null : new byte[32 * altura * 2];
		for (int i = 0; i < 32 * altura; i++)
		{
			int de = Ponto(q, i);
			if (dados[de + 1] == 0 || cores[dados[de]] is not (> 0 and var cor)) continue;
			(arte[i * 4], arte[i * 4 + 1], arte[i * 4 + 2], arte[i * 4 + 3]) = ((byte)cor, (byte)(cor >> 8), (byte)(cor >> 16), dados[de + 1]);
			if (mapa != null) (mapa[i * 2], mapa[i * 2 + 1]) = ((byte)pares![dados[de]], (byte)(pares[dados[de]] >> 8));
		}
		return new Icone(Image.CreateFromData(32, altura, false, Image.Format.Rgba8, arte),
			mapa == null ? null : Image.CreateFromData(32, altura, false, Image.Format.La8, mapa));
	}

	private static Icone? DoIcone(string caminho)
	{
		if (OriginaisDaBancada) return null;
		if (!Retratos.TryGetValue(caminho, out var tarefa))
		{
			if (Recorte(caminho) is not { } recorte) return null;
			Retratos[caminho] = tarefa = Task.Run(recorte);
		}
		try { return tarefa.GetAwaiter().GetResult(); }
		catch (Exception e) { GD.PushError($"[generations] icone de {caminho}: {e.Message}"); return null; }
	}

	/// <summary>Comeca a montar os icones destes caminhos. O que conserva a arte antiga fica de fora.</summary>
	internal static void AdiantarRetratos(IEnumerable<string> caminhos)
	{
		foreach (string c in caminhos)
			if (!Retratos.ContainsKey(c) && Recorte(c) is { } recorte) Retratos[c] = Task.Run(recorte);
	}

	/// <summary>O quadro de frente deste corpo, corte de cabelo ou peca, sozinho numa textura. Nulo = ele conserva a arte antiga.</summary>
	internal static Texture2D? Retrato(string caminho)
	{
		if (DoIcone(caminho) is not { } i) return null;
		if (i.Textura != null) return i.Textura;
		i.Textura = ImageTexture.CreateFromImage(i.Arte);
		i.Textura.SetMeta("retrato481", caminho);
		return i.Textura;
	}

	/// <summary>O mapa das familias do mesmo quadro, pra peca que o jogador pintou.</summary>
	internal static Texture2D? FamiliasDoRetrato(string caminho) =>
		DoIcone(caminho) is { Familias: { } img } i ? i.Mapa ??= ImageTexture.CreateFromImage(img) : null;

	// ============================ OS PEDIDOS ============================
	internal const string FolhaDosOlhos = PastaDasRoupas + "Eyes_Black.tres";
	private static (string Chave, Func<RefCounted> Montar)? Pedido(string caminho, bool jovem, string? iris, bool feminina, bool bulk, bool semCima,
		string? frente)
	{
		if (OriginaisDaBancada || caminho == CharacterVisual.SpriteDoRabo) return null;   // a cauda usa Tail.tres, inclusive seus tempos e quadros
		if (iris != null) return PaletaCorpo481.DoId(iris) is null ? null : ("iris " + iris, () => MontarCorpo(iris, FolhaDosOlhos, true));
		if (CorpoDe(caminho, jovem) is { } folha) return ("corpo " + folha.Id, () => MontarCorpo(folha.Id, caminho, false));
		if (PngDaPeca(caminho, jovem, feminina, bulk) is not { } png) return null;
		// o mapa e lido aqui, na thread principal
		byte[]? cintura = semCima && PerdeACima(caminho) ? Membros(jovem).Pontos : null;
		if (!PerdeACima(caminho)) frente = null;   // brinco, aureola e scouter nao sao roupa
		return ((cintura == null ? "peca " : "de baixo ") + (frente == null ? "" : "atras de " + frente + " ") + png,
			() => MontarPeca(png, caminho, cintura, frente));
	}

	/// <summary>A folha nova deste caminho, ou nulo quando ele continua com a arte antiga.</summary>
	internal static SpriteFrames? Obter(string caminho, bool jovem, string? iris = null, bool feminina = false, bool bulk = false, bool semCima = false,
		string? frente = null) =>
		Pedido(caminho, jovem, iris, feminina, bulk, semCima, frente) is { } p ? Pegar<SpriteFrames>(p.Chave, p.Montar) : null;

	/// <summary>Pede a folha antes da hora. Falso = o caminho nao tem folha nova, e quem adianta e a `FolhasPresas`.</summary>
	internal static bool Adiantar(string caminho, bool jovem, string? iris = null, bool feminina = false, bool bulk = false, bool semCima = false,
		string? frente = null)
	{
		if (Pedido(caminho, jovem, iris, feminina, bulk, semCima, frente) is not { } p) return false;
		Encomendar(p.Chave, p.Montar);
		// (2026-12-23, o pedido 481) a sobrancelha vai junto: todo corpo a veste ao nascer, mesmo na base
		if (iris == null && !SobrancelhaForaDoPedidoDeTeste && CorpoDe(caminho, jovem) is { } corpo && PedidoDaSobrancelha(corpo.Id) is { } s)
			Encomendar(s.Chave, s.Montar);
		return true;
	}

	/// <summary>O caminho que o atlas de um corpo novo diz ter.</summary>
	internal static string PngDoCorpo(string id) => Pasta + "Corpos/" + PaletaCorpo481.DoId(id)?.Png + ".png";

	/// <summary>O mapa das familias do corpo: a luz no cinza e a casa no alfa. Nulo = o corpo conserva a arte antiga.</summary>
	internal static Texture2D? Mascara(string caminho, bool jovem) => PedidoDoMapa(caminho, jovem) is { } p ? Pegar<ImageTexture>(p.Chave, p.Montar) : null;

	private static (string Chave, Func<RefCounted> Montar)? PedidoDoMapa(string caminho, bool jovem)
	{
		if (OriginaisDaBancada || CorpoDe(caminho, jovem) is not { } folha) return null;
		// (2026-12-23) O olho do Bio-Androide e uma familia da paleta dele, e nao a iris da ficha: sem isto a cor "Olhos" nao pintava nada.
		int olhos = OlhoDoBioSemMapaDeTeste ? -1 : PaletaCorpo481.OlhosDoBio(folha.Id);
		return ("familias " + folha.Id + (OlhoDoBioSemMapaDeTeste ? " sem olho" : ""), () =>
		{
			var pares = new ushort[256];
			foreach (var t in folha.Tons) pares[t.Cinza] = t.Casa == PaletaCorpo481.Iris && olhos >= 0 ? Par(192, olhos) : Par(t.Luz, t.Casa);
			using var img = Mapear("Corpos/" + folha.Png, pares);
			return NaPlaca(img);
		});
	}

	/// <summary>A sobrancelha do Homem e da Mulher, com o mesmo sentido da mascara da `Sobrancelhas`: R e o traco, G o que some no Super Saiyajin 3.</summary>
	internal static Texture2D? Sobrancelha(string id) => PedidoDaSobrancelha(id) is { } p ? Pegar<ImageTexture>(p.Chave, p.Montar) : null;

	private static (string Chave, Func<RefCounted> Montar)? PedidoDaSobrancelha(string id)
	{
		if (PaletaCorpo481.DoId(id) is not { } folha || !Array.Exists(folha.Tons, t => t.Casa == PaletaCorpo481.Sobrancelha)) return null;
		return ("sobrancelha " + folha.Png, () =>
		{
			var pares = new ushort[256];
			foreach (var t in folha.Tons) if (t.Casa == PaletaCorpo481.Sobrancelha) pares[t.Cinza] = 0xFFFF;
			using var img = Mapear("Corpos/" + folha.Png, pares, Image.Format.Rg8);
			return NaPlaca(img);
		});
	}

	/// <summary>A sobrancelha deste corpo ja foi pedida ou esta pronta? So pra bancada.</summary>
	internal static bool SobrancelhaPedidaDeTeste(string id) => PedidoDaSobrancelha(id) is { } p && (Prateleira.ContainsKey(p.Chave) || NoAr.ContainsKey(p.Chave));

	/// <summary>DEFEITO INJETADO (`--atlas480`): o corpo e pedido sem a sobrancelha, que volta a ser montada no quadro em que ele aparece.</summary>
	internal static bool SobrancelhaForaDoPedidoDeTeste;

	/// <summary>O mapa das familias de uma peca de roupa no corte que o corpo novo veste.</summary>
	internal static Texture2D? MascaraDaPeca(string caminho, bool jovem, bool feminina, bool bulk) =>
		PedidoDoMapaDaPeca(caminho, jovem, feminina, bulk) is { } p ? Pegar<ImageTexture>(p.Chave, p.Montar) : null;

	private static (string Chave, Func<RefCounted> Montar)? PedidoDoMapaDaPeca(string caminho, bool jovem, bool feminina, bool bulk) =>
		PngDaPeca(caminho, jovem, feminina, bulk) is not { } png ? null : ("familias " + png, () =>
		{
			var pares = new ushort[256];
			foreach (var t in PaletaRoupa470.Tons(caminho)) pares[t.Cinza] = Par(t.Luz, t.Canal);
			using var img = Mapear(png, pares);
			return NaPlaca(img);
		});

	/// <summary>
	/// (2026-12-23, o pedido 481) O MAPA DE COR VAI NO PEDIDO de quem tem cor escolhida. Sem isto ele era montado na thread principal, no quadro em
	/// que o corpo aparecia: uns 3,4 ms por mapa, um do corpo e um de cada peca pintada.
	/// </summary>
	internal static void AdiantarMapa(string corpo, bool jovem) { if (!MapaForaDoPedidoDeTeste && PedidoDoMapa(corpo, jovem) is { } p) Encomendar(p.Chave, p.Montar); }

	internal static void AdiantarMapaDaPeca(string caminho, bool jovem, bool feminina, bool bulk)
	{
		if (!MapaForaDoPedidoDeTeste && PedidoDoMapaDaPeca(caminho, jovem, feminina, bulk) is { } p) Encomendar(p.Chave, p.Montar);
	}

	/// <summary>DEFEITO INJETADO (`--atlas480`): os mapas de cor voltam a ser montados na hora em que o corpo aparece. Falso em jogo, sempre.</summary>
	internal static bool MapaForaDoPedidoDeTeste;

	/// <summary>Esta folha ja foi pedida ou esta pronta? So pra bancada.</summary>
	internal static bool PedidaDeTeste(string chave) => Prateleira.ContainsKey(chave) || NoAr.ContainsKey(chave);

	/// <summary>O mapa de cor deste corpo ja foi pedido ou esta pronto? So pra bancada.</summary>
	internal static bool MapaPedidoDeTeste(string corpo, bool jovem) =>
		PedidoDoMapa(corpo, jovem) is { } p && (Prateleira.ContainsKey(p.Chave) || NoAr.ContainsKey(p.Chave));
}
