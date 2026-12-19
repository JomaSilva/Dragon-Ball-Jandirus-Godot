using System;
using Godot;
using Jandirus.Core.World;

namespace Jandirus.Client;

/// <summary>
/// UM PLANETA DESENHADO A MAO -- a Terra, Namek, Vegeta, o Inferno.
///
/// O chao dele foi convertido do `.dmm` do jogo antigo. Esta classe nao GERA nada; ela existe pra
/// carregar a ficha do lugar (nome, gravidade, tipo) junto do mapa e pra ALIMENTAR o tilemap com
/// os pedacos de cenario que a camera alcanca.
///
/// ============================ O CHAO NAO VEM MAIS DENTRO DO .tscn ============================
/// Vinha, e custava caro: 9,6 MB de celulas em texto na Terra, 659 ms de parse e 708 ms montando o
/// desenho no primeiro quadro. As camadas agora nascem VAZIAS na cena e as celulas moram num
/// `.pedacos` ao lado, em blocos de 64x64 (ver <see cref="PedacosDoMapa"/>). Quem os entrega ao
/// tilemap, conforme a camera anda, e o <see cref="PintorDePedacos"/>.
/// =============================================================================================
///
/// POR QUE UMA SUBCLASSE, e nao so o bool `Procedural = false`: porque as duas coisas divergem no
/// que precisam guardar e no que sabem fazer. Um pre-feito le pedaco de arquivo; um procedural
/// pinta do terreno que ele mesmo gerou. Deixar tudo na mesma classe daria um node com metade dos
/// campos sempre vazios no inspetor -- e campo vazio no inspetor e convite pra alguem preencher e
/// esperar que funcione.
/// </summary>
[GlobalClass]
public partial class PlanetaPreFeito : Planeta
{
	private PintorDePedacos? _pintor;

	// (2026-12-18, o pedido 447) Uma faixa de cada lado da costura recebe um pouco da textura vizinha.
	// A mascara usa o mesmo perfil irregular da previa. A coordenada do terreno mantem cada grao no lugar durante a caminhada.
	private const string Mistura447 = """
		shader_type canvas_item;
		uniform vec2 planeta;
		uniform bool vertical;
		varying vec2 lugar;
		void vertex() {
			lugar = (MODEL_MATRIX * vec4(VERTEX, 0.0, 1.0)).xy;
		}
		void fragment() {
			vec2 p = mod(floor(lugar), planeta);
			float linha = mod(vertical ? p.x : p.y, 256.0);
			float j = vertical ? p.y : p.x;
			float lado = vertical ? planeta.y : planeta.x;
			float distancia = j < lado * 0.5 ? j : j - lado;
			float f = PI * linha / 64.0;
			float curva = 7.0*sin(f) + 6.0*sin(2.5*f+1.3) + 3.0*cos(6.0*f) + 1.6*sin(14.0*f);
			float t = smoothstep(-13.0, 13.0, distancia - curva);
			float ruido = fract(sin(linha*81.72 + (distancia+32.0)*731.57) * 39148.13);
			t += t*(1.0-t)*(ruido-0.5)*1.3;
			COLOR.a *= distancia < 0.0 ? t : 1.0-t;
		}
		""";

	private void InstalarEmenda447(TileMapLayer chao, Vector2I tamanho)
	{
		var programa = new Shader { Code = Mistura447 };
		foreach (bool vertical in new[] { false, true })
		{
			var material = new ShaderMaterial { Shader = programa };
			material.SetShaderParameter("planeta", (Vector2)(tamanho * ZoneCollision.TileSize));
			material.SetShaderParameter("vertical", vertical);
			var pano = new Node2D { Name = vertical ? "BordaY447" : "BordaX447", Material = material, TextureFilter = TextureFilterEnum.Nearest };
			pano.Draw += () => DesenharEmenda447(pano, chao, tamanho, vertical);
			chao.AddChild(pano);
			_pintor!.Margem447 += pano.QueueRedraw;
			_pintor.Pintou += _ => { if (_pintor.Repeticao447 != Vector2.Zero) pano.QueueRedraw(); };
		}
	}

	// (2026-12-18, o pedido 447) Somente os pisos secos da folha original. Agua, paredes, estradas e decoracao conservam o recorte.
	private void DesenharEmenda447(Node2D pano, TileMapLayer chao, Vector2I tamanho, bool vertical)
	{
		Vector2 repete = _pintor!.Repeticao447;
		if ((vertical ? repete.Y : repete.X) <= 0 || World.Instancia?.Mapa447 is not { } mapa) return;
		const int T = ZoneCollision.TileSize;
		var folhas = new Dictionary<int, Texture2D?>();
		Texture2D? Textura(int fonte)
		{
			if (folhas.TryGetValue(fonte, out var ja)) return ja;
			if (chao.TileSet.GetSource(fonte) is not TileSetAtlasSource atlas) return null;
			var png = atlas.Texture;
			string nome = System.IO.Path.GetFileNameWithoutExtension(png.ResourcePath);
			return folhas[fonte] = nome is "Ground" or "Grass" or "BigGrass" or "BigDirtTurf2" or "BigDirtTurfs" or "BigSandTurf"
				or "BigIceTurf2" or "BigSnowandRockTurf" or "BigSnowTurf" or "BigIceTurf" or "BigIceTurf3" ? png : null;
		}

		int n = vertical ? tamanho.X : tamanho.Y;
		for (int i = 0; i < n; i++)
		{
			var a = vertical ? new Vector2I(i, tamanho.Y - 1) : new Vector2I(tamanho.X - 1, i);
			var b = vertical ? new Vector2I(i, 0) : new Vector2I(0, i);
			int fa = chao.GetCellSourceId(a), fb = chao.GetCellSourceId(b);
			if (fa < 0 || fb < 0 || mapa.BlockedCell(a.X, a.Y) || mapa.BlockedCell(b.X, b.Y) || mapa.EhAgua(a.X, a.Y) || mapa.EhAgua(b.X, b.Y)) continue;
			if (Textura(fa) is not { } ta || Textura(fb) is not { } tb) continue;
			Vector2I ia = chao.GetCellAtlasCoords(a), ib = chao.GetCellAtlasCoords(b);
			if (fa == fb && (ia == ib || System.IO.Path.GetFileNameWithoutExtension(ta.ResourcePath) is not ("Ground" or "Grass"))) continue;
			var aa = (TileSetAtlasSource)chao.TileSet.GetSource(fa);
			var ab = (TileSetAtlasSource)chao.TileSet.GetSource(fb);
			if (aa.GetTileAnimationFramesCount(ia) > 1 || ab.GetTileAnimationFramesCount(ib) > 1) continue;
			var ra = aa.GetTileTextureRegion(ia);
			var rb = ab.GetTileTextureRegion(ib);
			if (ra.Size != Vector2I.One * T || rb.Size != ra.Size) continue;
			pano.DrawTextureRectRegion(tb, new Rect2((Vector2)(a * T), Vector2.One * T), (Rect2)rb);
			pano.DrawTextureRectRegion(ta, new Rect2((Vector2)(b * T), Vector2.One * T), (Rect2)ra);
		}
	}

	// (2026-12-15, o pedido 393) A fachada e o interior ocupam os mesmos tiles. So a casa do olho troca de desenho.
	private TileMapLayer? _bairros, _moveisDosBairros;
	private Vector2I? _celulaVisitada;
	private string _zonaDosBairros = "";
	internal CidadeProcedural.Casa? CasaRevelada { get; private set; }

	// (2026-12-18, o pedido 445) O mesmo lote serve para a rua e para a sala. A porta e a chave entre os dois.
	private readonly Dictionary<(int X, int Y), Sprite2D> _cupulas445 = [];
	private ShaderMaterial? _corte445;

	internal Sprite2D? Cupula445(CidadeProcedural.Casa c) => _cupulas445.GetValueOrDefault(c.Porta);
	internal bool EmCorte445(CidadeProcedural.Casa c) => CasaRevelada == c && _corte445 != null && _bairros?.Material == _corte445;

	// (2026-12-18, o pedido 446) O PNG ja traz sombra pintada com alfa 144. So a parte opaca faz sombra no chao.
	// Ler a folha uma vez e guardar os vertices de cada regiao. A mesma soleira, escala e recorte do Sprite2D.
	internal readonly record struct Perfil446(CidadeProcedural.Casa Lote, Vector2[] Pontos, Rect2 Area);
	internal readonly Dictionary<(int X, int Y), Perfil446> Perfis446 = [];
	internal ShaderMaterial? Corte446 => CasaRevelada is { } c && EmCorte445(c) ? _corte445 : null;

	private void MedirCupulas446(Texture2D folha)
	{
		using var imagem = folha.GetImage();
		if (imagem == null) return;
		if (imagem.IsCompressed() && imagem.Decompress() != Error.Ok) return;
		var desenhos = new Dictionary<int, Vector2[]>();
		using var mascara = new Godot.Bitmap();
		foreach (var (porta, casa) in _cupulas445)
		{
			if (Bairros.CasaEm(_zonaDosBairros, porta.X, porta.Y) is not { } c) continue;
			if (!desenhos.TryGetValue(c.Cupula445, out var linha))
			{
				using var quadro = imagem.GetRegion((Rect2I)casa.RegionRect);
				mascara.CreateFromImageAlpha(quadro, 0.9f);
				var contornos = mascara.OpaqueToPolygons(new Rect2I(Vector2I.Zero, quadro.GetSize()), 0.85f);
				if (contornos.Count == 0) continue;
				linha = contornos.MaxBy(p => p.Length)!;
				desenhos.Add(c.Cupula445, linha);
			}
			var pontos = new Vector2[linha.Length];
			Rect2 area = new(casa.Position, Vector2.Zero);
			for (int i = 0; i < linha.Length; i++)
			{
				pontos[i] = casa.Position + (linha[i] + casa.Offset) * casa.Scale;
				area = area.Expand(pontos[i]);
			}
			Perfis446.Add(porta, new(c, pontos, area));
		}
	}

	private void ErguerCupula445(CidadeProcedural.Casa c, Texture2D folha)
	{
		// (2026-12-18, o pedido 445) Soleira medida na folha original. As tres alturas incluem o ultimo pixel do degrau.
		int id = c.Cupula445, i = id - 1;
		int pe = id is 1 or 2 ? 167 : id == 4 || id is >= 13 and <= 20 ? 170 : 169;
		var casa = new Sprite2D
		{
			Name = $"Cupula445_{c.PortaX}_{c.Porta.Y}",
			Texture = folha, TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
			Centered = false, RegionEnabled = true, RegionFilterClipEnabled = true,
			RegionRect = new Rect2(i % 5 * 224, i / 5 * 192, 224, 192),
			Offset = new Vector2(-112, -pe),
			Position = new Vector2((c.PortaX + 0.5f) * ZoneCollision.TileSize, c.Soleira.Y * ZoneCollision.TileSize),
			Scale = Vector2.One * (c.Largura == 5 ? 1.0625f : 1.21875f),
		};
		_cupulas445.Add(c.Porta, casa);
		AddChild(casa);
	}

	// (2026-12-18, o pedido 445) Recorte so durante a visita. Os dois raios seguem as fileiras andaveis da planta.
	// A textura de cada superficie vem do proprio atlas do mapa. A faixa da porta vai ate a calcada.
	private const string Curva445 = """
		shader_type canvas_item;
		uniform vec2 inicio;
		uniform vec2 centro;
		uniform vec2 raio;
		uniform vec2 externo;
		uniform sampler2D piso : source_color, filter_nearest, repeat_disable;
		uniform sampler2D parede : source_color, filter_nearest, repeat_disable;
		uniform vec2 piso_uv;
		uniform vec2 parede_uv;
		varying vec2 no_lote;
		void vertex() {
			no_lote = (MODEL_MATRIX * vec4(VERTEX, 0.0, 1.0)).xy - inicio;
		}
		void fragment() {
			vec2 p = floor(no_lote) + vec2(0.5);
			if (p.x >= 0.0 && p.x < 2.0*centro.x && p.y >= 0.0 && p.y < 160.0) {
				vec2 d = p - centro;
				float fora = length(d / externo);
				float sala = length(d / raio);
				float entrada = abs(d.x);
				if (d.y > 0.0) {
					fora = min(fora, entrada / 23.0);
					sala = min(sala, entrada / 16.0);
				}
				if (fora > 1.0) discard;
				vec2 uv = mod(p, vec2(32.0));
				if (sala <= 1.0) {
					COLOR = texture(piso, (piso_uv + uv) / vec2(textureSize(piso, 0)));
					COLOR.rgb *= 1.0 - 0.24 * smoothstep(0.82, 1.0, sala);
				} else {
					COLOR = texture(parede, (parede_uv + uv) / vec2(textureSize(parede, 0)));
					float luz = 0.88 - 0.18 * d.y / centro.y;
					if (fora > 0.97 || sala < 1.05) luz = 0.45;
					else if (fora > 0.92 || sala < 1.11) luz = 1.17;
					COLOR.rgb *= luz;
				}
			}
		}
		""";

	private void Recortar445(CidadeProcedural.Casa c, TileVisual piso, TileVisual parede)
	{
		if (_bairros?.TileSet is not { } conjunto) return;
		_corte445 ??= new ShaderMaterial { Shader = new Shader { Code = Curva445 } };
		bool Usar(string nome, TileVisual tile)
		{
			if (!PlanetaProcedural.Resolver(tile, out int fonte, out var quadro) || conjunto.GetSource(fonte) is not TileSetAtlasSource atlas) return false;
			_corte445.SetShaderParameter(nome, atlas.Texture);
			_corte445.SetShaderParameter(nome + "_uv", (Vector2)atlas.GetTileTextureRegion(quadro).Position);
			return true;
		}
		if (!Usar("piso", piso) || !Usar("parede", parede)) return;
		bool pequena = c.Largura == 5;
		_corte445.SetShaderParameter("inicio", new Vector2(c.X, c.Y) * ZoneCollision.TileSize);
		_corte445.SetShaderParameter("centro", pequena ? new Vector2(80, 69) : new Vector2(112, 80));
		_corte445.SetShaderParameter("raio", pequena ? new Vector2(49, 46) : new Vector2(80, 48));
		// (2026-12-18, o pedido 445) O aro termina antes do centro dos recuos livres nos dois perfis.
		_corte445.SetShaderParameter("externo", pequena ? new Vector2(79, 68) : new Vector2(104, 79));
		_bairros.Material = _corte445;
	}

	private void AbrirCupula445(CidadeProcedural.Casa c, Sprite2D casa, TileVisual piso, TileVisual parede, bool dentro)
	{
		if (_bairros == null || _moveisDosBairros == null) return;
		casa.Visible = !dentro;
		if (dentro) Recortar445(c, piso, parede);
		else _bairros.Material = null;
		for (int y = c.Y; y < c.Y + c.Altura; y++)
			for (int x = c.X; x < c.X + c.Largura; x++)
			{
				var xy = new Vector2I(x, y);
				if (!dentro)
				{
					_bairros.EraseCell(xy);
					_moveisDosBairros.EraseCell(xy);
					continue;
				}
				bool sala = c.Interior(x, y);
				PintarNoBairro(_bairros, xy, sala || c.Porta == (x, y) ? piso : parede);
				if (sala && Bairros.Movel(c, x, y) is { } m) PintarNoBairro(_moveisDosBairros, xy, m);
			}
	}

	// (2026-12-18, o pedido 445) Ao primeiro estrago, trocar o desenho inteiro pelas pecas destrutiveis uma unica vez.
	// A partir daqui AplicarEstrago apaga cada peca. Sair da casa ou repintar o mapa nao reconstroi o telhado.
	internal CidadeProcedural.Casa? DerrubarCupula445(int x, int y)
	{
		if (_bairros == null || _cupulas445.Count == 0 || Bairros.CasaEm(_zonaDosBairros, x, y) is not { } c
			|| !_cupulas445.Remove(c.Porta, out var casa)) return null;
		// (2026-12-18, o pedido 446) A mesma queda que remove o sprite devolve a sombra aos pedacos restantes.
		Perfis446.Remove(c.Porta);
		var bairro = Bairros.De(_zonaDosBairros).First(b => b.Casas.Contains(c));
		if (CasaRevelada == c) AbrirCupula445(c, casa, Bairros.Piso(c), bairro.Fachadas![c.Material].Parede, false);
		casa.Visible = false;
		casa.QueueFree();
		for (int j = c.Y; j < c.Y + c.Altura; j++)
			for (int i = c.X; i < c.X + c.Largura; i++)
				if (c.Contem(i, j) && bairro.TileEm(i, j) is { } parte)
					PintarNoBairro(_bairros, new Vector2I(i, j), c.Porta == (i, j) ? Bairros.Piso(c) : parte);
		if (CasaRevelada == c) DesenharCasa(c, true);
		return c;
	}

	private static void PintarNoBairro(TileMapLayer camada, Vector2I celula, TileVisual tile)
	{
		if (PlanetaProcedural.Resolver(tile, out int fonte, out Vector2I quadro))
			camada.SetCell(celula, fonte, quadro);
	}

	internal bool VisitarCasa(Vector2I? pes)
	{
		if (_bairros == null || _celulaVisitada == pes) return false;
		_celulaVisitada = pes;
		CidadeProcedural.Casa? nova = null;
		if (pes is { } p && Bairros.CasaEm(_zonaDosBairros, p.X, p.Y) is { } c && (c.Porta == (p.X, p.Y) || c.Interior(p.X, p.Y)))
			nova = c;
		if (nova == CasaRevelada) return false;
		if (CasaRevelada is { } anterior) DesenharCasa(anterior, dentro: false);
		CasaRevelada = nova;
		if (nova is { } atual) DesenharCasa(atual, dentro: true);
		return true;
	}

	private void DesenharCasa(CidadeProcedural.Casa c, bool dentro)
	{
		if (_bairros == null || _moveisDosBairros == null) return;
		var bairro = Bairros.De(_zonaDosBairros).First(b => b.Casas.Contains(c));
		var parede = bairro.Fachadas![c.Material].Parede;
		var piso = Bairros.Piso(c);
		// (2026-12-18, o pedido 445) O recorte acompanha a casa visitada, inclusive ao mudar de espectador.
		if (Cupula445(c) is { } casa)
		{
			AbrirCupula445(c, casa, piso, parede, dentro);
			return;
		}
		for (int y = c.Y; y < c.Y + c.Altura; y++)
			for (int x = c.X; x < c.X + c.Largura; x++)
			{
				// A frente de cada ala, inclusive o piso do vao da porta, continua no lugar.
				if (!c.Contem(x, y) || !c.Contem(x, y + 1)) continue;
				var celula = new Vector2I(x, y);
				// AplicarEstrago apaga as duas camadas. Nem a saida para o cache pode repor o que ja caiu.
				if (_bairros.GetCellSourceId(celula) < 0) continue;
				if (!dentro)
				{
					_moveisDosBairros.EraseCell(celula);
					if (bairro.TileEm(x, y) is { } telha) PintarNoBairro(_bairros, celula, telha);
					continue;
				}
				bool livre = c.Interior(x, y);
				PintarNoBairro(_bairros, celula, livre ? piso : parede);
				if (livre && Bairros.Movel(c, x, y) is { } movel) PintarNoBairro(_moveisDosBairros, celula, movel);
			}
	}

	/// <summary>
	/// AS CELULAS DESTE MAPA, como o `.pedacos` as trouxe -- ja lidas, e imutaveis. Quem as le alem do pintor
	/// e o mapa da aba World (`MapasDosLugares`), numa thread de trabalho: sem isto ele releria 2,5 MB do
	/// disco pra ter o mesmo objeto. Nulo antes do <see cref="Semear"/>.
	/// </summary>
	public PedacosDoMapa? Pedacos { get; private set; }

	public override void _Ready()
	{
		Procedural = false;   // e o que ele E; nao da pra marcar no inspetor e virar outra coisa
		base._Ready();
	}

	/// <summary>
	/// Um pre-feito nao nasce -- ele ja estava la. O ponto de chegada e o que o servidor mandar,
	/// entao aqui nao ha o que fazer, e isso e um comportamento, nao um esquecimento.
	/// </summary>
	protected override void Nascer() { }

	/// <summary>
	/// LIGA O CENARIO. Le o `.pedacos` da zona e monta na hora o que a camera ja alcanca.
	///
	/// Chamado pelo carregador de zona logo depois do `AddChild`, por baixo da tela de
	/// carregamento -- e por isso a primeira leva vai sem orcamento (ver `PintorDePedacos.Urgente`):
	/// o jogador nao pode aparecer sobre o vazio, e nada disso esta na tela ainda.
	///
	/// Idempotente: reentrar numa zona que ficou no cache so repovoa o que a camera quer agora.
	/// </summary>
	public void Semear(string arquivo, Vector2? centro = null, Vector2I? vazioEmVoltaDe = null, string zona = "", Vector2I volta447 = default)
	{
		if (_pintor == null)
		{
			if (arquivo.Length == 0 || !Godot.FileAccess.FileExists(arquivo))
			{
				GD.PushWarning($"[planeta] {Name}: sem '{arquivo}' -- rode o Tools/AssetPipeline. "
							   + "O cenario NAO vai aparecer.");
				return;
			}

			PedacosDoMapa? dados = PedacosDoMapa.Ler(Godot.FileAccess.GetFileAsBytes(arquivo));
			if (dados == null)
			{
				GD.PushWarning($"[planeta] {Name}: '{arquivo}' nao e um .pedacos valido -- reconverta os mapas.");
				return;
			}

			Pedacos = dados;

			// (2026-12-15, o pedido 393) Uma camada pequena fora da paginacao. O estrago da zona apaga a casa para quem chegar depois tambem.
			if (Bairros.De(zona) is { Count: > 0 } bairros && GetNodeOrNull<TileMapLayer>("Chao")?.TileSet is { } conjunto)
			{
				_zonaDosBairros = zona;
				_bairros = new TileMapLayer { Name = "Bairros", TileSet = conjunto, ZIndex = -1, CollisionEnabled = false };
				_moveisDosBairros = new TileMapLayer { Name = "MoveisDosBairros", TileSet = conjunto, ZIndex = -1, CollisionEnabled = false };
				// (2026-12-18, o pedido 445) Uma textura compartilhada, com uma regiao por lote. As ruas continuam no mapa.
				var folha445 = bairros.Any(b => b.Casas.Any(c => c.Cupula445 > 0)) ? GD.Load<Texture2D>("res://Assets/Sprites/Casas445.png") : null;
				foreach (var bairro in bairros)
				{
					// (2026-12-15, o pedido 393) A porta animada fica por cima do piso, sem uma porta fechada pintada por baixo.
					var vaos = bairro.Casas.ToDictionary(c => c.Porta, c => Bairros.Piso(c));
					if (folha445 != null)
						foreach (var c in bairro.Casas)
							if (c.Cupula445 > 0) ErguerCupula445(c, folha445);
					foreach (var (x, y, tile) in bairro.Celulas())
						if (folha445 == null || Bairros.CasaEm(zona, x, y) is not { Cupula445: > 0 })
							PintarNoBairro(_bairros, new Vector2I(x, y), vaos.GetValueOrDefault((x, y), tile));
				}
				// (2026-12-18, o pedido 446) A sombra pertence a cena em cache, assim como a folha.
				if (folha445 != null) MedirCupulas446(folha445);
				AddChild(_bairros);
				AddChild(_moveisDosBairros);
			}
			var doArquivo = new FonteDoArquivo(dados, this, zona == Alem.ZonaDoOutroMundo);

			// O VAZIO SO EXISTE ONDE ALGUEM PEDIU. Toda outra zona continua com a fonte de sempre,
			// e sem pagar um `if` por celula por causa de um lugar so.
			PintorDePedacos.IFonte fonte = vazioEmVoltaDe is { } tam
				? FonteComVazio.Montar(doArquivo, dados, this, tam)
				: doArquivo;

			_pintor = new PintorDePedacos(this, fonte, volta447);
			if (volta447 != default && GetNodeOrNull<TileMapLayer>("Chao") is { } base447) InstalarEmenda447(base447, volta447);
			int lado = fonte.Lado;
			_pintor.Pintou += p => AvisarPedaco(p, lado);
		}

		_pintor.Urgente(centro);
		SetProcess(true);
	}

	/// <summary>Quantos pedacos estao montados. So pro diagnostico provar que nao cresce.</summary>
	public int PedacosVivos => _pintor?.PedacosVivos ?? 0;

	public override void _Process(double delta)
	{
		// ZONA GUARDADA NAO STREAMA. O cache mantem o planeta na arvore, invisivel, justamente pra
		// nao remontar nada ao voltar -- deixar o pintor rodando ali seria pagar por um cenario
		// que ninguem esta vendo, e pior, DESCARTAR pedacos por causa de uma camera que ja esta
		// noutro mundo.
		if (!Visible) return;
		_pintor?.Passo();
	}

	// =====================================================================
	/// <summary>
	/// A ponte entre o arquivo e as tres camadas da cena.
	///
	/// A ORDEM DOS NOMES NO ARQUIVO E A VERDADE, e nao a ordem dos filhos do node: quem escreveu o
	/// `.pedacos` gravou "Chao, Decor, Objetos" junto dos dados (ver `MapConverter`). Procurar por
	/// nome e o que impede um filho a mais na cena (uma luz, um marcador) de deslocar tudo.
	/// </summary>
	private sealed class FonteDoArquivo(PedacosDoMapa dados, Node pai, bool alem) : PintorDePedacos.IFonte
	{
		private readonly TileMapLayer?[] _camadas = Achar(dados, pai);

		private static TileMapLayer?[] Achar(PedacosDoMapa dados, Node pai)
		{
			var achadas = new TileMapLayer?[dados.Camadas.Length];
			for (int i = 0; i < achadas.Length; i++)
			{
				achadas[i] = pai.GetNodeOrNull<TileMapLayer>(dados.Camadas[i]);
				if (achadas[i] == null)
					GD.PushWarning($"[planeta] a cena nao tem a camada '{dados.Camadas[i]}' que o .pedacos espera");
			}
			return achadas;
		}

		public int Lado => dados.Lado;

		/// <summary>A faixa sai do INDICE do arquivo -- este mapa acaba onde acaba o desenho.</summary>
		public Rect2I? Faixa => new Rect2I(dados.Cx0, dados.Cy0,
										   Math.Max(0, dados.Cx1 - dados.Cx0),
										   Math.Max(0, dados.Cy1 - dados.Cy0));

		/// <summary>A camada de CHAO, pra quem compoe este mapa com um vazio em volta.</summary>
		public TileMapLayer? Chao => _camadas.Length > 0 ? _camadas[0] : null;

		public int Celulas(int cx, int cy)
		{
			int n = 0;
			for (int c = 0; c < _camadas.Length; c++)
				if (dados.Achar(cx, cy, c, out int _, out int q)) n += q;
			return n;
		}

		public int Pintar(int cx, int cy, int feitas, int maximo)
		{
			int inicioDaCamada = 0, pintadas = 0;

			for (int c = 0; c < _camadas.Length; c++)
			{
				if (!dados.Achar(cx, cy, c, out int inicio, out int quantas)) continue;

				// ONDE RETOMAR. `feitas + pintadas` e a posicao atual na contagem que atravessa as
				// tres camadas; subtrair o comeco desta camada da o indice dentro dela.
				int i = feitas + pintadas - inicioDaCamada;
				if (i < quantas)
				{
					if (i < 0) i = 0;
					TileMapLayer? camada = _camadas[c];
					for (; i < quantas && pintadas < maximo; i++, pintadas++)
					{
						CelulaDePedaco cel = dados.Celula(inicio, i);
						// (2026-12-18, o pedido 429) A arte nova ja inclui o trono e as quatro partes da mesa do Enma.
						if (alem && ((c == 1 || c == 3) && cel.Y == 367 && cel.X is >= 174 and <= 177
							|| c == 3 && cel.Y == 366 && cel.X == 175)) continue;
						camada?.SetCell(new Vector2I(cel.X, cel.Y), cel.Fonte,
										new Vector2I(cel.Ax, cel.Ay));
					}
				}

				inicioDaCamada += quantas;
				if (pintadas >= maximo) break;
			}

			return pintadas;
		}

		public void Apagar(int cx, int cy)
		{
			for (int c = 0; c < _camadas.Length; c++)
			{
				if (!dados.Achar(cx, cy, c, out int inicio, out int quantas)) continue;
				TileMapLayer? camada = _camadas[c];
				if (camada == null) continue;
				for (int i = 0; i < quantas; i++)
				{
					CelulaDePedaco cel = dados.Celula(inicio, i);
					camada.EraseCell(new Vector2I(cel.X, cel.Y));
				}
			}
		}
	}

	// =====================================================================
	/// <summary>
	/// O MAPA DESENHADO NO MEIO DE UM VAZIO QUE NAO ACABA -- a fonte COMPOSTA da Sala do Tempo.
	///
	/// ============================ O QUE ELA E, E O QUE ELA NAO E ============================
	/// Dentro do retangulo do mapa ela **delega** ao `.pedacos`: o quarto desenhado a mao continua
	/// exatamente igual, com as paredes e a passagem de saida. Fora dele ela devolve UM tile, o
	/// mesmo chao branco que a sala ja usa, ate onde a camera for.
	///
	/// Nao ha mapa novo, nem arquivo novo, nem conversao nova -- e esse era o ponto. A sala e o caso
	/// mais facil de terreno gerado que existe: um tile so, sem relevo, sem vegetacao e sem colisao.
	/// Uma funcao constante nao precisa de Perlin, de bioma nem de seed, e nao precisa nem de um
	/// `TerrenoGerado` -- ela precisa de um `SetCell` com o mesmo argumento sempre.
	/// ======================================================================================
	///
	/// ============================ A ARMADILHA DA `Faixa` ============================
	/// O `PedacosDoMapa` guarda `Cx0/Cy0/Cx1/Cy1` DERIVADOS DO INDICE, e a composta **nao pode
	/// reportar essa faixa**: o pintor recorta o que pede por ela, entao devolver o retangulo do
	/// mapa faria o vazio nunca ser pedido -- o codigo todo aqui existiria e nao rodaria uma vez.
	/// Por isso <see cref="Faixa"/> e nula (sem limite), e por isso a `IFonte` precisou aprender o
	/// que e "sem limite" (ver `PintorDePedacos.IFonte.Faixa`).
	/// ==============================================================================
	///
	/// A CONTA DE CELULAS DE UM PEDACO SOMA AS DUAS PARTES, nesta ordem: primeiro as do arquivo,
	/// depois as do vazio. E o contrato do pintor (uma contagem unica por pedaco, retomavel de um
	/// indice); qual metade responde por qual indice e assunto desta classe e de mais ninguem.
	/// </summary>
	private sealed class FonteComVazio : PintorDePedacos.IFonte
	{
		private readonly FonteDoArquivo _mapa;
		private readonly TileMapLayer? _chao;
		private readonly int _w, _h;          // o mapa desenhado, em TILES
		private readonly ushort _fonte, _ax, _ay;

		private FonteComVazio(FonteDoArquivo mapa, TileMapLayer? chao, int w, int h,
							  ushort fonte, ushort ax, ushort ay)
		{
			_mapa = mapa; _chao = chao; _w = w; _h = h;
			_fonte = fonte; _ax = ax; _ay = ay;
		}

		/// <summary>
		/// Monta a composta DESCOBRINDO qual e o tile do vazio -- o mais repetido no chao do mapa.
		///
		/// ============================ POR QUE NAO UM NUMERO CRAVADO ============================
		/// O tile branco da sala e a fonte 102 do tileset, e daria pra escrever 102 aqui. Nao: esse
		/// numero e um indice no `tileset.tres`, gerado pelo pipeline na ordem em que os atlas
		/// apareceram -- a proxima conversao pode renumerar tudo, e o sintoma seria o vazio pintando
		/// PEDRA em volta da sala, sem erro nenhum. A pergunta certa nao e "qual e o tile 102", e sim
		/// "qual chao esta sala usa", e o proprio `.pedacos` responde.
		///
		/// Medido no z13: 248.616 das 249.500 celulas de chao sao o mesmo tile (99,6%), e o segundo
		/// colocado tem 700. Nao ha ambiguidade a resolver -- a moda E o chao da sala.
		/// ====================================================================================
		/// </summary>
		public static PintorDePedacos.IFonte Montar(FonteDoArquivo mapa, PedacosDoMapa dados,
													Node pai, Vector2I tamanhoEmTiles)
		{
			ulong t0 = Time.GetTicksUsec();

			// A MODA DA CAMADA 0 (Chao). Um dicionario de chave empacotada em long: sao 6 tiles
			// distintos no z13, entao ele nunca passa de um punhado de entradas.
			var conta = new Dictionary<long, int>();
			int melhorN = 0;
			long melhor = -1;
			for (int cy = dados.Cy0; cy < dados.Cy1; cy++)
				for (int cx = dados.Cx0; cx < dados.Cx1; cx++)
				{
					if (!dados.Achar(cx, cy, 0, out int inicio, out int quantas)) continue;
					for (int i = 0; i < quantas; i++)
					{
						CelulaDePedaco cel = dados.Celula(inicio, i);
						long chave = ((long)cel.Fonte << 32) | ((long)cel.Ax << 16) | cel.Ay;
						conta.TryGetValue(chave, out int n);
						conta[chave] = ++n;
						if (n > melhorN) { melhorN = n; melhor = chave; }
					}
				}

			if (melhor < 0)
			{
				// FALHAR ALTO. Sem chao no arquivo nao ha o que repetir, e um vazio de tile
				// inexistente seria um mapa que nao desenha e nao reclama.
				GD.PushWarning($"[planeta] {pai.Name}: o .pedacos nao tem chao -- o vazio em volta "
							   + "nao vai ser pintado.");
				return mapa;
			}

			var pronta = new FonteComVazio(mapa, mapa.Chao, tamanhoEmTiles.X, tamanhoEmTiles.Y,
										   (ushort)(melhor >> 32), (ushort)((melhor >> 16) & 0xFFFF),
										   (ushort)(melhor & 0xFFFF));
			GD.Print($"[planeta] {pai.Name}: vazio em volta com o tile {pronta._fonte}"
					 + $"[{pronta._ax},{pronta._ay}] ({melhorN} de {dados.TotalDeCelulas} celulas, "
					 + $"{conta.Count} distintos) -- achado em {(Time.GetTicksUsec() - t0) / 1000.0:0.0} ms");
			return pronta;
		}

		public int Lado => _mapa.Lado;

		/// <summary>SEM LIMITE. Ver a armadilha da `Faixa` no cabecalho da classe.</summary>
		public Rect2I? Faixa => null;

		public int Celulas(int cx, int cy) => DoArquivo(cx, cy) + DoVazio(cx, cy);

		public int Pintar(int cx, int cy, int feitas, int maximo)
		{
			int doArquivo = DoArquivo(cx, cy);
			int pintadas = 0;

			if (feitas < doArquivo)
			{
				pintadas = _mapa.Pintar(cx, cy, feitas, maximo);
				if (pintadas >= maximo) return pintadas;
			}

			// O VAZIO COMECA ONDE O ARQUIVO ACABOU, na contagem unica do pedaco.
			int i = feitas + pintadas - doArquivo;
			int total = DoVazio(cx, cy);
			for (; i < total && pintadas < maximo; i++, pintadas++)
				_chao?.SetCell(Vazia(cx, cy, i), _fonte, new Vector2I(_ax, _ay));

			return pintadas;
		}

		public void Apagar(int cx, int cy)
		{
			if (Encosta(cx, cy)) _mapa.Apagar(cx, cy);
			int total = DoVazio(cx, cy);
			for (int i = 0; i < total; i++) _chao?.EraseCell(Vazia(cx, cy, i));
		}

		// =====================================================================
		// A GEOMETRIA DO VAZIO
		// =====================================================================
		/// <summary>
		/// Quantas celulas deste pedaco o ARQUIVO responde. Pedaco que nao encosta no mapa nem
		/// pergunta -- o `PedacosDoMapa` indexa a chave por `short`, e mandar coordenada de pedaco
		/// muito longe pra ele seria pedir uma chave que nem devia existir.
		/// </summary>
		private int DoArquivo(int cx, int cy) => Encosta(cx, cy) ? _mapa.Celulas(cx, cy) : 0;

		private bool Encosta(int cx, int cy)
		{
			int x0 = cx * Lado, y0 = cy * Lado;
			return x0 < _w && y0 < _h && x0 + Lado > 0 && y0 + Lado > 0;
		}

		/// <summary>
		/// Quantas celulas deste pedaco caem FORA do retangulo do mapa.
		///
		/// A conta e por LINHA e nao por celula: a linha inteira e vazio quando o `y` esta fora, e
		/// senao sobram so as colunas de fora, que sao as mesmas em todas as linhas do pedaco.
		/// </summary>
		private int DoVazio(int cx, int cy)
		{
			int linhasFora = ForaDaFaixa(cy * Lado, _h);
			return linhasFora * Lado + (Lado - linhasFora) * ForaDaFaixa(cx * Lado, _w);
		}

		/// <summary>Quantos dos <see cref="Lado"/> indices a partir de <paramref name="de"/> caem fora de [0, fim).</summary>
		private int ForaDaFaixa(int de, int fim)
		{
			int antes = Math.Clamp(0 - de, 0, Lado);
			int depois = Math.Clamp(de + Lado - fim, 0, Lado);
			return Math.Min(Lado, antes + depois);
		}

		/// <summary>
		/// A i-esima celula de VAZIO do pedaco, em ordem de linha.
		///
		/// Percorre as linhas somando quantas cada uma tem (no maximo <see cref="Lado"/> voltas)
		/// ate achar a que contem `i`. Poderia ser uma formula fechada, mas os pedacos com as duas
		/// metades sao so os da beirada do mapa; o resto e vazio puro e sai na primeira conta. Uma
		/// formula fechada aqui seria dificil de ler pra economizar 64 somas.
		/// </summary>
		private Vector2I Vazia(int cx, int cy, int i)
		{
			int x0 = cx * Lado, y0 = cy * Lado;
			int naLinha = ForaDaFaixa(x0, _w);

			for (int dy = 0; dy < Lado; dy++)
			{
				int y = y0 + dy;
				bool linhaInteira = y < 0 || y >= _h;
				int quantas = linhaInteira ? Lado : naLinha;
				if (i >= quantas) { i -= quantas; continue; }

				if (linhaInteira) return new Vector2I(x0 + i, y);

				// SO AS COLUNAS DE FORA: as de antes do mapa primeiro, as de depois em seguida.
				int antes = Math.Clamp(0 - x0, 0, Lado);
				return i < antes
					? new Vector2I(x0 + i, y)
					: new Vector2I(Math.Max(x0, _w) + (i - antes), y);
			}

			// inalcancavel enquanto `i < DoVazio(cx,cy)`, que e o unico jeito de chamar isto
			return new Vector2I(x0, y0);
		}
	}
}
