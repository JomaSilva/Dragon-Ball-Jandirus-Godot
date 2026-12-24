using Godot;
using Jandirus.Core.World;

namespace Jandirus.Client;

/// <summary>
/// UM PLANETA GERADO -- a terceira filha de <see cref="Planeta"/>, ao lado do
/// <see cref="PlanetaPreFeito"/>.
///
/// ============================ O QUE ELA FAZ, EM UMA FRASE ============================
/// Recebe a seed do servidor, pede o terreno ao Core, e PINTA o resultado em TileMapLayer --
/// sem baixar um unico byte de mapa.
/// =====================================================================================
///
/// POR QUE NAO HA .tscn: um pre-feito e um arquivo (o `.dmm` convertido); um gerado nao tem
/// arquivo nenhum. Toda a cena dele nasce aqui, em codigo, a partir de um numero -- e por isso o
/// carregador de zona INSTANCIA esta classe em vez de carregar um `PackedScene` (ver o gancho do
/// `World.CarregarZona` no relatorio).
///
/// A ORDEM IMPORTA, e ela e o motivo de o desenho e a geometria estarem separados aqui:
///   1. GERAR e sincrono e acontece dentro do `Entrar()`. A COLISAO nao pode esperar: no quadro
///      seguinte o corpo ja vai andar, e andar sem mapa e atravessar montanha e brigar com o
///      servidor (aquele "tremer na parede" que ja custou caro neste projeto);
///   2. PINTAR e fatiado ao longo de alguns quadros. Ver <see cref="OrcamentoDePinturaUs"/>.
///
/// CUSTO MEDIDO (Godot 4.7.1 headless, com o `tileset.tres` e o `tiles.json` de verdade -- a
/// bancada gera, monta as camadas e pinta exatamente como este arquivo):
///
///     lado      celulas    gerar    pintar (SetCell)   camadas
///     256x256    65.536    14 ms        16 ms           3 a 5
///     352x352   123.904   ~27 ms       ~31 ms           3 a 6
///     448x448   200.704    43 ms        49 ms           6
///
/// ou seja ~0,25 us por celula pintada, estavel em qualquer tamanho e em qualquer bioma. A bancada
/// tambem conferiu que NADA se perde no caminho: as celulas com tile batem exatamente com
/// chao + cobertura em todos os seis biomas (72.019 de 72.019 no Jardim, 206.338 de 206.338 no
/// Deserto de 448). Um `SetCell` que cai num tile inexistente nao desenha e nao reclama -- por isso
/// a contagem importa mais que a foto.
///
/// ============================ O `SetCell` NUNCA FOI O CUSTO ============================
/// Estes 0,25 us por celula sao so a CHAMADA. O caro vem depois e nao aparece aqui: o
/// `TileMapLayer` monta a estrutura de desenho quando o renderizador a pede, no primeiro quadro, e
/// ali sao ~2,7 us por celula -- dez vezes mais, e fora de qualquer medicao que comece e termine
/// dentro da pintura (o modo headless, onde esta tabela foi levantada, nem desenha). Um mundo de
/// 352 pintado inteiro paga isso por 124 mil celulas.
///
/// Por isso o planeta gerado deixou de pintar o mundo todo e passou a usar o MESMO
/// <see cref="PintorDePedacos"/> dos mapas pre-feitos: so os blocos de 64x64 que a camera alcanca
/// entram no tilemap, e os que ficam pra tras saem. Andar deixa de crescer a conta.
/// =======================================================================================
///
/// GERAR NAO DA PRA FATIAR (a colisao precisa existir inteira antes do primeiro passo), PINTAR DA.
/// E e por isso que o teto de tamanho foi escolhido pela geracao e nao pela pintura -- ver
/// `MundoProcedural.DaSeed`.
/// </summary>
[GlobalClass]
public partial class PlanetaProcedural : Planeta
{
	/// <summary>
	/// O TileSet compartilhado, o MESMO das cenas pre-feitas (`MapConverter.EscreverTileSet`).
	/// Um planeta gerado nao tem paleta propria: ele desenha com os mesmos turfs do jogo.
	/// </summary>
	private const string CaminhoDoTileSet = "res://Assets/Maps/tileset.tres";

	/// <summary>O terreno pronto. Nulo antes do <see cref="Planeta.Entrar"/>.</summary>
	public TerrenoGerado? Terreno { get; private set; }

	/// <summary>
	/// A colisao -- a MESMA que o servidor gerou, a partir da mesma seed. E o que o
	/// <see cref="LocalPlayer"/> usa pra colidir e o que impede a briga cliente-servidor.
	/// </summary>
	public ZoneCollision? Colisao => _colisaoDaVisita ?? Terreno?.Colisao;

	/// <summary>
	/// A COPIA DESTA VISITA, quando o terreno e uma PLANTA do Core (<see cref="TerrenoPronto"/>: a nave, a mente, o
	/// interior do Majin). A planta e UMA SO no processo -- de todas as naves, de todas as visitas, e do SERVIDOR
	/// quando este cliente hospeda -- e o `World` escreve no mapa da zona (a celula que cai, a porta, a maquina).
	/// Escrevendo na planta, o buraco da nave em que estive ontem valia na de hoje ate o retrato do servidor chegar.
	/// Cada visita tira a copia dela (`ZoneCollision.Instanciar`); o mundo sorteado ja gera o terreno dele a cada
	/// entrada, e nao precisa. A regra e a do servidor: ver `GameServer.Interiores.cs`.
	/// </summary>
	private ZoneCollision? _colisaoDaVisita;

	/// <summary>
	/// O QUE ESCONDE, que nao e o mesmo que o que BLOQUEIA -- a mesma separacao que o
	/// `MapConverter` faz entre o `.col` e o `.vis` dos planetas pre-feitos: la, cenario solto
	/// (arvore, pedra, poste) PARA o corpo mas nao corta a linha de visao. Aqui vale igual: so a
	/// montanha cega. Sem este segundo mapa, ou a arvore viraria muro visual (uma floresta deixaria
	/// o jogador cego) ou nada esconderia nada.
	///
	/// A DERIVACAO E DO CORE (<see cref="TerrenoGerado.QueEsconde"/>) e nao daqui: o servidor le a
	/// mesma coisa pra decidir se ha parede entre duas vozes.
	/// </summary>
	public ZoneCollision? Sombra { get; private set; }

	/// <summary>
	/// ONDE O CORPO VAI CAIR, em pixels de mundo -- posto antes do <see cref="Planeta.Entrar"/>.
	///
	/// A camera so chega la depois, e o chao tem que estar montado ANTES: sem isto o jogador passa
	/// o primeiro quadro em pe sobre o vazio.
	/// </summary>
	public Vector2? CentroInicial { get; set; }

	/// <summary>
	/// UM TERRENO JA PRONTO, posto ANTES do <see cref="Planeta.Entrar"/>. Nulo = o caminho normal
	/// (perguntar a seed e gerar).
	///
	/// ============================ QUEM USA, E POR QUE NAO NASCEU UMA CLASSE NOVA ============================
	/// O interior da Capital Ship (`Core.Tech.NaveGrande.Planta`). Ele nao vem de uma seed -- e uma
	/// planta fixa, uma sala com casco e uma ponte --, mas dali pra frente ele e IDENTICO a um
	/// planeta gerado: grade de chao, grade de cobertura, colisao em memoria e um
	/// <see cref="PaletaDeBioma"/> dizendo com que tile cada classe se desenha.
	///
	/// Uma `InteriorDeNaveDesenhado : Planeta` teria que copiar as duzentas linhas que vem depois
	/// daqui -- montar camadas por tinta, resolver os nove pinceis contra o `tileset.tres`, criar o
	/// `PintorDePedacos` e ceder orcamento por quadro. Duzentas linhas duplicadas e a receita
	/// conhecida de duas coisas que divergem: a primeira a ficar pra tras seria a entrega por
	/// pedaco, e o sintoma seria a nave engasgando na entrada enquanto o planeta nao.
	/// ====================================================================================================
	/// </summary>
	public TerrenoGerado? TerrenoPronto { get; set; }

	/// <summary>Quantos pedacos estao montados. So pro diagnostico provar que nao cresce.</summary>
	public int PedacosVivos => _pintor?.PedacosVivos ?? 0;

	/// <summary>Um pincel pronto: em que camada, com que fonte do TileSet e que quadro do atlas.</summary>
	private struct Pincel
	{
		public TileMapLayer? Camada;
		public int Fonte;
		public Vector2I Quadro;
		public readonly bool Vale => Camada != null;
	}

	// indexados pelo valor de ClasseDeTerreno (0-4) e CoberturaDeTerreno (0-5; o 4 esta vago)
	private readonly Pincel[] _chao = new Pincel[5];
	private readonly Pincel[] _cobertura = new Pincel[6];

	// as camadas ja criadas, por (cobertura?, tinta). Ver MontarCamadas pra o porque da chave.
	private readonly Dictionary<string, TileMapLayer> _camadas = [];

	private PintorDePedacos? _pintor;
	private ulong _usDeGeracao;

	/// <summary>
	/// O QUE ESCREVER NO LOG sobre este mundo. Dois caminhos escrevem nele (a seed e a planta
	/// injetada) e so um deles tem uma `MundoProcedural` pra pedir a descricao -- guardar o TEXTO em
	/// vez da ficha e o que permite a linha final ser uma so.
	/// </summary>
	private string _descricao = "";

	public override void _Ready()
	{
		Procedural = true;   // e o que ele E; nao da pra desmarcar no inspetor e virar outra coisa
		base._Ready();
	}

	/// <summary>
	/// NASCER: pedir o chao ao Core e comecar a pintar.
	///
	/// Tudo que entra na geracao sai da SEED (ver <see cref="Jandirus.Core.World.MundoProcedural"/>) --
	/// nome, bioma, tamanho e gravidade. E o que garante que este planeta e IDENTICO ao que o
	/// servidor gerou: se um so desses numeros divergisse, o jogador veria montanha onde o servidor
	/// ve campo.
	/// </summary>
	protected override void Nascer()
	{
		if (NomeDoPlaneta.Length == 0) NomeDoPlaneta = Name;

		// RENASCER TEM QUE APAGAR O MUNDO ANTERIOR. Hoje o carregador de zona joga o node fora e
		// cria outro, entao isto nunca roda -- mas `Entrar()` e publico e aceita uma seed nova, e
		// sem esta limpeza o planeta novo herdaria as camadas do velho (com as celulas do velho
		// dentro delas, porque `_camadas` devolveria a camada ja existente pela mesma tinta).
		foreach (TileMapLayer velha in _camadas.Values) velha.QueueFree();
		_camadas.Clear();
		Array.Clear(_chao);
		Array.Clear(_cobertura);
		_pintor = null;

		// ORDENAR POR Y a partir daqui. Sem isto as camadas de cobertura viram um bloco fechado e
		// o personagem passa SEMPRE na frente (ou sempre atras) das arvores -- o Godot so funde a
		// ordenacao quando ela e continua de pai pra filho, e o World ja ordena acima.
		YSortEnabled = true;

		// TERRENO INJETADO: nao ha seed pra perguntar nem ruido pra rodar -- ver `TerrenoPronto`. A
		// gravidade fica em 1 (uma nave nao puxa) e o "bioma" e so o rotulo que a planta trouxe.
		if (TerrenoPronto is { } feito)
		{
			ulong tp = Time.GetTicksUsec();
			Terreno = feito;
			_colisaoDaVisita = feito.Colisao.Instanciar();   // a planta e de todos: esta visita escreve na copia dela
			Gravidade = 1;
			Tipo = TipoDoBioma(feito.Bioma);
			Largura = feito.Largura;
			Altura = feito.Altura;
			_usDeGeracao = Time.GetTicksUsec() - tp;
			_descricao = $"planta fixa {feito.Largura}x{feito.Altura}";
		}
		else
		{
			// QUALIFICADO DE PROPOSITO: a ficha de um mundo gerado e regra de SERVIDOR (ele e quem
			// decide o que uma zona e), e o cliente aqui esta perguntando, nao decidindo. O caminho
			// Client -> Server ja existe no projeto (Boot.cs, PauseMenu.cs). O lugar definitivo dela e
			// o Core, em `PlanetaNoEspaco` -- ver o relatorio.
			Jandirus.Core.World.MundoProcedural ficha = Jandirus.Core.World.MundoProcedural.DaSeed(Seed, NomeDoPlaneta);
			Gravidade = ficha.Gravidade;
			Tipo = TipoDoBioma(ficha.Bioma);
			Largura = ficha.Lado;
			Altura = ficha.Lado;

			ulong t0 = Time.GetTicksUsec();
			Terreno = GeradorDeTerreno.Gerar(ficha.Parametros());
			_usDeGeracao = Time.GetTicksUsec() - t0;
			_descricao = ficha.Descricao();
		}

		PontoDeChegada = new Vector2(Terreno.Spawn.X, Terreno.Spawn.Y);
		Sombra = TerrenoPronto != null ? Terreno.QueEsconde.Instanciar() : Terreno.QueEsconde;

		MontarCamadas(Terreno);


		// O CHAO EM VOLTA DO POUSO, AGORA. O resto chega conforme a camera anda -- e o mesmo pintor
		// dos mapas pre-feitos, pelo mesmo motivo: o custo de um tilemap e por celula MONTADA, e um
		// mundo inteiro montado de uma vez engasga a entrada e nunca mais devolve a memoria.
		var fonteDoTerreno = new FonteDoTerreno(Terreno, _chao, _cobertura);
		var fonte = PrepararCidade459(Terreno, fonteDoTerreno);
		// (2026-12-18, o pedido 447) Nave, mente e bolso usam planta injetada. A volta e so para os planetas da seed.
		_pintor = new PintorDePedacos(this, fonte, TerrenoPronto == null ? new Vector2I(Largura, Altura) : default);
		int lado = fonteDoTerreno.Lado;
		_pintor.Pintou += p => AvisarPedaco(p, lado);
		_pintor.Urgente(CentroInicial ?? PontoDeChegada);
		SetProcess(true);

		// A ASSINATURA NO LOG existe pra uma coisa so: conferir contra a que o servidor imprimiu.
		// Dois numeros iguais provam que as duas pontas geraram o mesmo mundo; e o unico teste de
		// determinismo que da pra fazer com o jogo rodando.
		GD.Print($"[planeta] {NomeDoPlaneta}: {_descricao} gerado em {_usDeGeracao / 1000.0:0.0} ms "
				 + $"| assinatura {Terreno.Assinatura():X16}"
				 + (Terreno.ClareiraEscavada ? " | CLAREIRA ESCAVADA" : ""));
	}

	/// <summary>
	/// O CHAO ACOMPANHANDO A CAMERA. Ver <see cref="PintorDePedacos"/> pro orcamento e pra folga.
	/// </summary>
	public override void _Process(double delta)
	{
		// ZONA GUARDADA NAO STREAMA -- ver a mesma guarda no `PlanetaPreFeito`.
		if (!Visible) return;
		_pintor?.Passo();
	}

	// =====================================================================
	// AS CAMADAS
	// =====================================================================
	/// <summary>
	/// Cria as camadas e resolve os pinceis -- UMA vez, no nascimento.
	///
	/// POR QUE MAIS DE DUAS CAMADAS. O pedido natural e "uma pro chao, uma pra cobertura", como o
	/// `MapConverter` faz. So que as paletas do Core trazem TINTA por classe de terreno (a agua do
	/// Deserto e turquesa, a colina e ocre, a montanha e areia queimada -- sao os `tint` do DM), e
	/// o TileMapLayer nao tem cor POR CELULA: `Modulate` e da camada inteira. Entao o agrupamento e
	/// por TINTA, nao por classe -- e a bancada mostrou que isso custa pouco: no pior bioma
	/// (Deserto) sao 5 tintas de chao, e a cobertura nunca tem nenhuma, ou seja 6 camadas no maximo
	/// e 2 no melhor (Jardim/Vulcanico tem 2 tintas de chao).
	///
	/// A alternativa seria criar tiles ALTERNATIVOS coloridos no TileSet em runtime
	/// (`TileSetAtlasSource.CreateAlternativeTile` + `TileData.Modulate`). Isso MUTA um recurso
	/// compartilhado com as cenas pre-feitas -- o preco de uma camada extra e muito menor que o de
	/// um tileset que muda de conteudo dependendo de onde o jogador esteve.
	/// </summary>
	private void MontarCamadas(TerrenoGerado t)
	{
		var conjunto = ResourceLoader.Exists(CaminhoDoTileSet)
			? ResourceLoader.Load<TileSet>(CaminhoDoTileSet)
			: null;

		if (conjunto == null)
		{
			// SEM TILESET NAO HA DESENHO, mas o planeta continua existindo: colisao, sombra e
			// ponto de chegada ja estao prontos. Andar num mundo invisivel e ruim; cair fora da
			// zona porque o cenario nao carregou e pior.
			GD.PushWarning($"[planeta] sem '{CaminhoDoTileSet}' -- rode o Tools/AssetPipeline. "
						   + "O chao gerado NAO vai aparecer.");
			return;
		}

		PaletaDeBioma p = t.Paleta;

		// O CHAO PERGUNTA AO TERRENO, e nao a paleta direto: `VisualDaClasse` e a mesma resposta que a
		// bancada `procedural` confere pixel a pixel contra a arte do DM (a montanha ja foi pintada com a
		// janela das casas -- ver `GeradorDeTerreno.Rocha`). Duas leituras da paleta seriam uma tela
		// e uma bancada que podem discordar.
		foreach (ClasseDeTerreno classe in Enum.GetValues<ClasseDeTerreno>())
			Armar(ref _chao[(int)classe], conjunto, t.VisualDaClasse(classe), cobre: false);

		Armar(ref _cobertura[(int)CoberturaDeTerreno.Arvore], conjunto, p.Arvore, cobre: true);
		Armar(ref _cobertura[(int)CoberturaDeTerreno.ArvoreAcento], conjunto, p.ArvoreAcento, cobre: true);
		Armar(ref _cobertura[(int)CoberturaDeTerreno.Planta], conjunto, p.Planta, cobre: true);
		// A ROCHA GRANDE TEM CAMADA PROPRIA, descida: ver <see cref="Camada"/>. (O minerio parado que era
		// armado aqui saiu do gerador -- a rocha de minerio e do servidor, e quem a pinta e o `RochasNaTela`.)
		Armar(ref _cobertura[(int)CoberturaDeTerreno.RochaGrande], conjunto, p.RochaGrande, cobre: true,
			  rochaGrande: p.RochaGrande.Atlas == RochaGrande.Atlas);
	}

	/// <summary>Resolve UM visual do Core em pincel, criando a camada da tinta dele se preciso.</summary>
	private void Armar(ref Pincel pincel, TileSet conjunto, TileVisual visual, bool cobre, bool rochaGrande = false)
	{
		if (!Resolver(visual, out int fonte, out Vector2I quadro))
		{
			// TILE QUE NAO EXISTE NA PALETA. Nao e fatal: a celula fica vazia e o resto do planeta
			// desenha. Fatal seria o quadro 0 silencioso -- a armadilha que ja fez as casas dos
			// mapas pre-feitos aparecerem com parede de Namekuseijin (ver MapConverter).
			GD.PushWarning($"[planeta] o TileSet nao tem '{visual.Atlas}' estado '{visual.Estado}' "
						   + "-- estas celulas ficarao vazias");
			return;
		}

		pincel.Fonte = fonte;
		pincel.Quadro = quadro;
		pincel.Camada = Camada(conjunto, cobre, visual.Tinta, rochaGrande);
	}

	/// <summary>
	/// DEFEITO INJETADO (bancada `--diagrochas --rochagrandeantiga`): a rocha grande volta pra camada comum da
	/// cobertura -- o desenho sobe dois tiles e a ordem volta a ser a da celula da ancora. E a tela de antes do
	/// conserto: a pedra desenhada duas fileiras acima da celula que a carrega, com a pegada barrando no chao
	/// vazio embaixo dela. Falso em jogo, sempre.
	/// </summary>
	public static bool RochaGrandeNaCamadaComumDeTeste;

	/// <summary>A camada de uma (cobertura?, tinta, rocha grande?). Cria na primeira vez que alguem pede.</summary>
	private TileMapLayer Camada(TileSet conjunto, bool cobre, string? tinta, bool rochaGrande = false)
	{
		rochaGrande &= !RochaGrandeNaCamadaComumDeTeste;
		string chave = (cobre ? "cob:" : "chao:") + (rochaGrande ? "rocha:" : "") + (tinta ?? "");
		if (_camadas.TryGetValue(chave, out TileMapLayer? achada)) return achada;

		var camada = new TileMapLayer
		{
			Name = cobre ? $"Cobertura{_camadas.Count}" : $"Chao{_camadas.Count}",
			TileSet = conjunto,
		};

		if (cobre)
		{
			// COBERTURA ORDENA POR Y: e o que poe o personagem ATRAS da arvore quando ele esta
			// acima dela e NA FRENTE quando esta abaixo. `z_index` fixo mataria isso -- dentro de
			// um mesmo z quem decide e o Y; entre z diferentes quem decide e sempre o z.
			camada.YSortEnabled = true;

			// ============================ A ROCHA GRANDE DESCE DOIS TILES, E ORDENA PELA BASE ============================
			// O atlas dela tem 65 px vazios embaixo, e o tileset poe o PE DO ATLAS no pe da celula: a pedra
			// ficava duas fileiras acima da celula que a carrega, ordenada por uma linha que nao era a base
			// dela. A camada inteira desce (`Position`) e a ordem sobe de volta ate a linha de cima da
			// fileira da ancora (`YSortOrigin`): e ai que a pegada do Core comeca a deixar o corpo parar,
			// entao quem esta na frente da pedra aparece na frente e quem passa por tras some atras.
			//
			// E NA CAMADA, e nao no `texture_origin` do tile: o `tileset.tres` e gerado pelo conversor de
			// mapas e compartilhado com os planetas desenhados a mao. Os dois numeros sao do Core
			// (`RochaGrande`), ao lado da pegada que depende deles.
			// ============================================================================================================
			if (rochaGrande)
			{
				camada.Position = new Vector2(0, RochaGrande.DescidaPx);
				camada.YSortOrigin = RochaGrande.OrdemPx;
			}
		}
		else
		{
			// O CHAO NUNCA ORDENA e fica sempre embaixo: e chao. Ordenar 200 mil tiles de grama
			// contra os personagens seria caro e nao mudaria nada -- ninguem passa atras da grama.
			camada.ZIndex = -1;
		}

		// A TINTA E DO DM. `Modulate` multiplica a textura, que e exatamente o que o `color` de um
		// turf faz no BYOND -- a areia do Deserto e a MESMA arte do chao da Terra, pintada.
		if (tinta is { Length: > 0 }) camada.Modulate = new Color(tinta);

		AddChild(camada);
		_camadas[chave] = camada;
		return camada;
	}

	internal void CentrarParaTeste459(Vector2? centro) => _pintor?.Urgente(centro);

	// (2026-12-20, o pedido 459) Uma camada estavel para o cenario. O pintor poe e tira so as celulas da vizinhanca.
	private PintorDePedacos.IFonte PrepararCidade459(TerrenoGerado t, PintorDePedacos.IFonte terreno)
	{
		if (t.Cidade is not { } cidade) return terreno;
		if ((ResourceLoader.Exists(CaminhoDoTileSet) ? ResourceLoader.Load<TileSet>(CaminhoDoTileSet) : null) is not { } conjunto) return terreno;
		var camada = new TileMapLayer { Name = "Cidade", TileSet = conjunto, ZIndex = -1 };
		AddChild(camada);
		_camadas["Cidade"] = camada;
		var faltam = new HashSet<TileVisual>();
		void Pintar(Vector2I xy, TileVisual tile)
		{
			if (Resolver(tile, out int fonte, out Vector2I quadro)) camada.SetCell(xy, fonte, quadro);
			else if (faltam.Add(tile)) GD.PushWarning($"[planeta] a cidade de {NomeDoPlaneta} tem tile ausente no catalogo {tile}");
		}
		void Rua(CidadeProcedural b, Vector2I xy, bool montar)
		{
			if (montar) Pintar(xy, b.Desenho.Estrada);
			else camada.EraseCell(xy);
		}
		void Lote(CidadeProcedural b, CidadeProcedural.Casa c, Rect2I area, bool montar)
		{
			var parte = area.Intersection(new Rect2I(c.X, c.Y, c.Largura, c.Altura));
			for (int y = parte.Position.Y; y < parte.End.Y; y++)
				for (int x = parte.Position.X; x < parte.End.X; x++)
				{
					if (!c.Contem(x, y)) continue;
					var xy = new Vector2I(x, y);
					if (!montar) camada.EraseCell(xy);
					else if (b.TileEm(x, y) is { } tile) Pintar(xy, tile);
				}
		}
		return new CidadesPorPedaco(terreno, [cidade], Rua, Lote);
	}

	/// <summary>
	/// NOME DE ATLAS -> ID DE FONTE NO TILESET.
	///
	/// O Core devolve `("Grass", "Grass1")` de proposito e NAO um numero: o id da fonte e atribuido
	/// por ordem de descoberta na conversao dos mapas (`MapConverter.Garantir`, `proxId++`), entao
	/// ele muda quando alguem reconverte. Quem traduz e a cena, uma vez, no carregamento -- e a
	/// tabela que faz a traducao e o <see cref="CatalogoDeTiles"/>, publicado pelo mesmo passo do
	/// pipeline que escreve o `tileset.tres` (`Tools/AssetPipeline/TileIndex`).
	/// </summary>
	internal static bool Resolver(TileVisual visual, out int fonte, out Vector2I quadro)
	{
		if (Catalogo?.Achar(visual) is { } achado)
		{
			fonte = achado.Fonte;
			quadro = new Vector2I(achado.X, achado.Y);
			return true;
		}

		fonte = -1;
		quadro = Vector2I.Zero;
		return false;
	}

	/// <summary>
	/// O indice de tiles, lido UMA vez pro processo inteiro.
	///
	/// Estatico porque ele nao depende do planeta: sao ~125 folhas e alguns milhares de estados,
	/// os mesmos pra qualquer mundo. Reler o json a cada pouso seria I/O e parse repetidos por
	/// nada -- e o cache de terreno do servidor existe pela mesma razao.
	///
	/// O Core nao le `res://` (ele nao conhece o Godot): quem abre o arquivo e o cliente, e o Core
	/// so recebe o texto. Arquivo ausente devolve catalogo VAZIO, nao explosao -- o planeta nasce
	/// sem desenho, com colisao e ponto de chegada intactos, e o aviso diz o que rodar.
	/// </summary>
	private static CatalogoDeTiles? Catalogo => _catalogo ??= LerCatalogo();

	private static CatalogoDeTiles? _catalogo;

	private const string CaminhoDoIndice = "res://Assets/Data/tiles.json";

	private static CatalogoDeTiles LerCatalogo()
	{
		if (!Godot.FileAccess.FileExists(CaminhoDoIndice))
		{
			GD.PushWarning($"[planeta] sem '{CaminhoDoIndice}' -- rode o Tools/AssetPipeline. "
						   + "Nenhum planeta gerado vai aparecer.");
			return CatalogoDeTiles.Parse("");
		}

		CatalogoDeTiles c = CatalogoDeTiles.Parse(Godot.FileAccess.GetFileAsString(CaminhoDoIndice));
		GD.Print($"[planeta] indice de tiles: {c.Total} atlas, {c.TotalDeEstados} estados");
		return c;
	}

	// =====================================================================
	// PINTAR
	// =====================================================================
	/// <summary>
	/// O TERRENO GERADO VISTO COMO PEDACOS DE 64x64.
	///
	/// A diferenca pro mapa pre-feito e so de onde sai a celula: la de um arquivo indexado, aqui
	/// de dois vetores de bytes que ja estao na memoria. O contrato e o mesmo, e por isso os dois
	/// tipos de planeta compartilham o pintor -- e o gerado deixa de ter uma segunda regra de
	/// "quando desenhar o chao" que so ele conhece.
	///
	/// TODO PEDACO TEM CELULA: o gerador pinta chao em toda coordenada do mundo (agua e uma classe
	/// de terreno, nao um buraco). Entao a conta de celulas e a area do pedaco cortada pela borda
	/// do mundo, sem precisar varrer nada pra descobrir.
	///
	/// ============================ E HA UM SEGUNDO MODO: O MUNDO SEM BEIRADA ============================
	/// A dimensao mental deixou de ser um quarto -- *"faca tb o MAPA DA MENTE ser INFINITO SEM BORDAS e
	/// CARREGAR POR CHUNK, tb o FUNDO BRANCO"*. Dali pra fora do retangulo da planta nao ha DADO
	/// nenhum: ha um pincel repetido, pra sempre.
	///
	/// **QUEM DIZ QUE ESTE MUNDO E ASSIM E A PROPRIA COLISAO** (`t.Colisao.SemBorda`), e nao um campo
	/// novo. E o mesmo bit que ja faz "fora do bitset e chao e nao parede" nas duas pontas, e usa-lo
	/// aqui e o que garante que o pintor e a colisao nunca discordem sobre onde o mundo acaba -- se
	/// houvesse dois interruptores, o dia em que um ficasse pra tras daria chao branco onde nao da pra
	/// andar, ou parede onde nao ha desenho.
	///
	/// O MOLDE E O DO `PlanetaPreFeito.FonteComVazio`, que ja faz isto pro vazio em volta da Sala do
	/// Tempo -- **e nao da pra reusar aquela classe**: ela compoe um `.pedacos` LIDO DE ARQUIVO com o
	/// vazio, e aqui a metade de dentro sai de dois vetores de bytes. O que se reusa e o que importa: o
	/// `PintorDePedacos` inteiro, com o orcamento por quadro e o descarte por distancia. **Nao nasceu
	/// carregador nenhum novo.**
	///
	/// AQUI A GEOMETRIA E MAIS SIMPLES QUE A DA `FonteComVazio`, e vale dizer por que: la o pedaco
	/// mistura arquivo e vazio e a contagem tem de saber qual indice e de quem (a aritmetica por linha
	/// do `Vazia`). Aqui as duas metades sao o MESMO laco -- **todo pedaco tem `Lado x Lado` celulas**,
	/// e a unica pergunta por celula e "esta coordenada cai dentro da chapa?".
	/// ================================================================================================
	/// </summary>
	private sealed class FonteDoTerreno(TerrenoGerado t, Pincel[] chao, Pincel[] cobertura)
		: PintorDePedacos.IFonte
	{
		/// <summary>Este mundo continua pra sempre? Ver o cabecalho -- quem responde e a colisao.</summary>
		private readonly bool _semBeirada = t.Colisao.SemBorda;

		/// <summary>
		/// COM QUE CLASSE DE CHAO O INFINITO E PINTADO -- a MODA do chao da chapa.
		///
		/// ============================ POR QUE NAO `ClasseDeTerreno.Planicie` CRAVADO ============================
		/// Porque seria uma segunda declaracao do que a mente e, escrita no cliente. Hoje a planta e
		/// 100% `Planicie` e o numero acertaria; no dia em que alguem desse a ela um chao proprio, o
		/// vazio em volta continuaria pintando o antigo e o sintoma seria uma **mancha quadrada de 100
		/// tiles** no meio do plano, sem erro nenhum no console. E a mesma licao (e a mesma correcao) do
		/// `PlanetaPreFeito.FonteComVazio.Montar`, que descobre o tile do vazio pela moda em vez de
		/// cravar o indice 102 do tileset.
		///
		/// A VARREDURA SO ACONTECE EM MUNDO SEM BEIRADA, e ela e de 10.000 bytes uma vez por entrada na
		/// mente. Num planeta gerado de 1000x1000 isto seria um milhao de passadas por nada -- por isso
		/// o `if` esta na primeira linha, e nao um filtro depois.
		/// ====================================================================================================
		/// </summary>
		private readonly byte _doVazio = ModaDoChao(t);

		private static byte ModaDoChao(TerrenoGerado t)
		{
			if (!t.Colisao.SemBorda) return 0;

			Span<int> conta = stackalloc int[5];   // as cinco `ClasseDeTerreno`
			foreach (byte c in t.Chao)
				if (c < 5) conta[c]++;

			byte melhor = 0;
			for (byte c = 1; c < 5; c++)
				if (conta[c] > conta[melhor]) melhor = c;
			return melhor;
		}

		public int Lado => Jandirus.Core.World.PedacosDoMapa.LadoPadrao;

		/// <summary>
		/// O mundo gerado TEM fim (o lado do planeta) -- **menos o sem beirada, onde ela e NULA**.
		///
		/// Nulo quer dizer "sem limite" pro pintor, e ele entao recorta so pelo que a camera alcanca
		/// (ver `PintorDePedacos.IFonte.Faixa`, inclusive a armadilha de por um retangulo enorme no
		/// lugar). Devolver o retangulo da chapa aqui faria o codigo do vazio existir e nunca rodar:
		/// o pintor nunca pediria um pedaco de fora dela.
		/// </summary>
		public Rect2I? Faixa => _semBeirada
			? null
			: new Rect2I(0, 0, (t.Largura + Lado - 1) / Lado, (t.Altura + Lado - 1) / Lado);

		public int Celulas(int cx, int cy)
		{
			Recorte(cx, cy, out int x0, out int y0, out int x1, out int y1);
			return x1 < x0 || y1 < y0 ? 0 : (x1 - x0 + 1) * (y1 - y0 + 1);
		}

		public int Pintar(int cx, int cy, int feitas, int maximo)
		{
			Recorte(cx, cy, out int x0, out int y0, out int x1, out int y1);
			if (x1 < x0 || y1 < y0) return 0;

			int largura = x1 - x0 + 1;
			int total = largura * (y1 - y0 + 1);
			int fim = Math.Min(total, feitas + maximo);

			// ORDEM POR LINHA dentro do pedaco: o terreno esta em `i = y * Largura + x`, e varrer
			// por coluna pularia a memoria de um mundo inteiro a cada celula.
			for (int n = feitas; n < fim; n++)
			{
				int x = x0 + n % largura;
				int y = y0 + n / largura;
				var celula = new Vector2I(x, y);

				// FORA DA CHAPA: um pincel so e cobertura nenhuma -- nao ha vetor pra consultar aqui,
				// so o infinito. O `_semBeirada` na frente e o que mantem o caminho comum (todo planeta
				// do jogo) pagando um teste de bool por celula em vez de quatro comparacoes.
				if (_semBeirada && Fora(x, y))
				{
					ref Pincel vazio = ref chao[_doVazio];
					if (vazio.Vale) vazio.Camada!.SetCell(celula, vazio.Fonte, vazio.Quadro);
					continue;
				}

				int i = y * t.Largura + x;
				ref Pincel piso = ref chao[t.Chao[i]];
				if (piso.Vale) piso.Camada!.SetCell(celula, piso.Fonte, piso.Quadro);

				byte cob = t.Cobertura[i];
				if (cob == 0) continue;
				ref Pincel acima = ref cobertura[cob];
				if (acima.Vale) acima.Camada!.SetCell(celula, acima.Fonte, acima.Quadro);
			}

			return fim - feitas;
		}

		public void Apagar(int cx, int cy)
		{
			Recorte(cx, cy, out int x0, out int y0, out int x1, out int y1);
			for (int y = y0; y <= y1; y++)
				for (int x = x0; x <= x1; x++)
				{
					var celula = new Vector2I(x, y);

					// O ESPELHO EXATO DO `Pintar`, e ele PRECISA ser exato: apagar pela camada errada
					// deixaria a celula desenhada pra sempre num pedaco que o pintor ja considera
					// descartado -- o vazamento que o `PedacosVivos` conta e nao veria.
					if (_semBeirada && Fora(x, y))
					{
						ref Pincel vazio = ref chao[_doVazio];
						if (vazio.Vale) vazio.Camada!.EraseCell(celula);
						continue;
					}

					int i = y * t.Largura + x;
					ref Pincel piso = ref chao[t.Chao[i]];
					if (piso.Vale) piso.Camada!.EraseCell(celula);

					byte cob = t.Cobertura[i];
					if (cob == 0) continue;
					ref Pincel acima = ref cobertura[cob];
					if (acima.Vale) acima.Camada!.EraseCell(celula);
				}
		}

		/// <summary>Esta celula cai fora da chapa? So faz sentido em mundo sem beirada.</summary>
		private bool Fora(int x, int y) => x < 0 || y < 0 || x >= t.Largura || y >= t.Altura;

		/// <summary>
		/// O pedaco cortado pela borda do mundo -- os das beiradas sao menores.
		///
		/// **SEM BEIRADA NAO HA CORTE**: o pedaco e sempre inteiro, inclusive a mil tiles da chapa, e e
		/// isso que faz a conta de celulas do pintor bater com o que o `Pintar` desenha. Cortar aqui e
		/// pintar o vazio la seria o pintor achando que terminou o pedaco na metade dele.
		/// </summary>
		private void Recorte(int cx, int cy, out int x0, out int y0, out int x1, out int y1)
		{
			x0 = cx * Lado;
			y0 = cy * Lado;
			x1 = x0 + Lado - 1;
			y1 = y0 + Lado - 1;
			if (_semBeirada) return;

			x1 = Math.Min(x1, t.Largura - 1);
			y1 = Math.Min(y1, t.Altura - 1);
			if (x0 < 0) x0 = 0;
			if (y0 < 0) y0 = 0;
		}
	}

	// =====================================================================
	// O QUE ESCONDE
	// =====================================================================
	// A DERIVACAO MUDOU DE CASA e este metodo foi DELETADO: ela agora e o
	// `TerrenoGerado.QueEsconde`, no Core. A voz local obrigou -- o SERVIDOR precisa da mesma
	// resposta pra saber se ha parede entre duas pessoas, e duas derivacoes do mesmo mapa sao duas
	// chances de divergir. Ver o cabecalho de `TerrenoGerado.QueEsconde`.

	/// <summary>
	/// Bioma do Core -> tipo da cena. Os seis nomes sao os MESMOS dos dois lados (foi de proposito:
	/// ver o comentario do `BiomaDeTerreno`), entao isto e so a ponte entre dois enums.
	/// </summary>
	private static TipoDePlaneta TipoDoBioma(BiomaDeTerreno b) => b switch
	{
		BiomaDeTerreno.Jardim => TipoDePlaneta.Jardim,
		BiomaDeTerreno.Deserto => TipoDePlaneta.Deserto,
		BiomaDeTerreno.Gelado => TipoDePlaneta.Gelado,
		BiomaDeTerreno.Vulcanico => TipoDePlaneta.Vulcanico,
		BiomaDeTerreno.Morto => TipoDePlaneta.Morto,
		_ => TipoDePlaneta.Rochoso,
	};
}
