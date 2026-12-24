using Godot;
using GameServer = Jandirus.Server.GameServer;
using Jandirus.Core.World;
using Jandirus.Net;

namespace Jandirus.Client;

/// <summary>
/// A CENA DO MUNDO. Junta rede, personagens e iluminacao.
///
/// ILUMINACAO: no BYOND a "sombra" era tile preto por cima do chao e nao havia luz de
/// verdade (o render e do cliente e nao ha como intervir). Aqui usamos o sistema 2D nativo:
/// um <see cref="CanvasModulate"/> escurece a cena inteira (o ambiente/noite) e cada fonte
/// de luz e um <see cref="PointLight2D"/> que RECUPERA o brilho onde alcanca. Parede vira
/// <see cref="LightOccluder2D"/> e projeta sombra sozinha.
/// </summary>
public partial class World : Node2D
{
	/// <summary>O mundo vivo. O menu de pause precisa dele pra mexer no zoom.</summary>
	public static World? Instancia { get; private set; }

	/// <summary>
	/// `--menteantiga`: a metade CLIENTE da chave do "mundo de antes" -- ver
	/// `GameServer.Mente.MenteAntiga`, que e onde a decisao inteira esta escrita.
	///
	/// Lida uma vez e guardada: ela decide um ramo que roda a cada troca de zona, e reler a linha de
	/// comando ali seria pagar por quadro por uma resposta que nao muda.
	/// </summary>
	public static readonly bool MenteAntiga =
		Array.IndexOf(OS.GetCmdlineArgs(), "--menteantiga") >= 0;

	/// <summary>A hora LOCAL deste planeta (0 = meia-noite, 1 = meia-noite de novo).</summary>
	public double? Hora => _luzDoMundo?.Fase;

	/// <summary>O ceu daqui, agora: hora, fase da lua e altura dela. Nulo antes de montar.</summary>
	public Jandirus.Core.World.EstadoDoCeu? Ceu => _luzDoMundo?.Estado;

	/// <summary>A ficha de ceu do planeta atual: rotacao, dia/noite e lua.</summary>
	public Jandirus.Core.World.RelogioDoPlaneta RelogioDoLugar =>
		_luzDoMundo?.Relogio ?? Jandirus.Core.World.RelogioDoPlaneta.Padrao;

	/// <summary>O que pode cair do ceu neste planeta -- o `allowedWeatherTypes` do DM.</summary>
	public Jandirus.Core.World.ClimaDoPlaneta ClimaDoLugar =>
		_luzDoMundo?.ClimaDaqui ?? Jandirus.Core.World.ClimaDoPlaneta.Nenhum;

	/// <summary>O clima de agora. Nulo antes de montar a cena.</summary>
	public Jandirus.Core.World.EstadoDoClima? TempoQueFaz => _luzDoMundo?.TempoQueFaz;

	/// <summary>A hora do UNIVERSO em segundos -- a mesma pra todo planeta. Quem manda e o servidor.</summary>
	public double TempoDoMundo => _luzDoMundo?.Tempo ?? 0;

	private Camera2D? _camera;

	private const string Manifesto = "res://Assets/Maps/manifest.json";

	private Jandirus.Core.Appearance.VisualCatalog? _visual;
	// a aparencia de cada um chega UMA vez, e pode chegar ANTES do boneco existir
	private readonly Dictionary<int, (string Raca, string Genero, Jandirus.Core.Appearance.Appearance Ap)> _looks = [];

	/// <summary>
	/// ============================ A APARENCIA QUE CHEGOU NO MEIO DE UMA CINEMATICA ============================
	/// O dono, com foto: *"o bio androide ta MUDANDO O CORPO ANTES DA CINEMATICA ACABAR ai ta ficando
	/// BUGADO"* -- duas aparencias na mesma tela, pedacos sobrepostos. E a MESMA familia da queixa
	/// anterior (*"tem transformacao q estao criando a CRATERA NO MEIO da cinematica"*): efeito que
	/// pertence ao FIM acontecendo no COMECO.
	///
	/// ============================ QUEM ESPERA E O CLIENTE, E ESTA ESCRITO AQUI ============================
	/// Ha DUAS ordens no jogo: a do SERVIDOR (quando o estado muda) e a do CLIENTE (quando o desenho
	/// muda), e o corpo meio trocado da foto era as duas discordando. A decisao e que elas nao precisam
	/// concordar: o servidor e AUTORIDADE e escreve o estado novo na hora (o `bio_stage`, o BP, o marco
	/// -- a escada inteira, que esta medida e verde); **quem espera e o desenho**. O pacote chega no
	/// meio da cena, e o pixel so muda na VIRADA (`Transformacao.NaVirada`).
	///
	/// ISTO NAO E REGRA DE BIO, e nao ha `if` de bio em lugar nenhum: a regra e "aparencia que chega
	/// durante uma cinematica espera a cinematica virar", e ela vale pra QUALQUER pacote de aparencia
	/// de QUALQUER corpo. O bio e o unico que a exercita hoje porque ele e o unico cuja forma muda o
	/// `Appearance.Corpo` (as outras -- SSJ4, Oozaru, USSJ, Frost Demon, Super Perfeito -- trocam o
	/// corpo pelo `FormaDef.Corpo`, que o `Transformacao.Assumir` ja veste no fim). Uma forma nova que
	/// amanha mexa na ficha herda a ordem certa de graca.
	///
	/// O NOME NAO ESPERA -- ver <see cref="AoReceberAparencia"/>: ele nao e pixel do corpo, e quem o le
	/// sao rotulos (o balao de fala nem o usa: acha o corpo pelo id da boca, ver <see cref="AoFalar"/>).
	/// ======================================================================================================
	/// </summary>
	private readonly Dictionary<int, (string Raca, string Genero, Jandirus.Core.Appearance.Appearance Ap)> _pendentes = [];

	/// <summary>
	/// EM QUE FORMA (e em que fera) CADA CORPO DA ZONA ESTA -- a memoria que faltava.
	///
	/// ============================ POR QUE GUARDAR, SE O PACOTE JA CHEGA ============================
	/// Pela mesma razao do `_looks` logo acima, e o servidor acabou de criar o caso: quando eu entro
	/// numa zona ele me manda o estado de forma de todos que ja estao la (`GameServer.SincronizarFormas`)
	/// -- e nesse instante nenhum daqueles bonecos existe ainda. Quem CRIA `RemotePlayer` e o snapshot,
	/// que vem por outro canal e chega depois. Sem esta memoria o `AoMudarForma` acharia `Corpo(id)`
	/// nulo, sairia calado, e a sincronia inteira do servidor morreria a um metro da tela.
	///
	/// Guarda sempre, aplica se o boneco existir, e o nascimento do boneco consulta o que ficou guardado
	/// (`VestirCorpoInteiro`). Sao as mesmas tres regras do `_looks` e das feridas.
	/// ============================================================================================
	///
	/// GUARDA O ID DE REDE e nao o `FormaDef`: e o que vem no fio, e resolver a entrada do catalogo na
	/// hora de aplicar mantem uma so conversao (a do `AoMudarForma`).
	/// </summary>
	private readonly Dictionary<int, int> _formaDaZona = [];

	/// <summary>
	/// QUEM DA ZONA DOMINOU (100% de maestria) A FORMA EM QUE ESTA. Gemeo do <see cref="_formaDaZona"/>
	/// logo acima e guardado pelas MESMAS tres razoes: o pacote pode chegar antes do boneco existir,
	/// aplica-se quando ele existir, e o nascimento do boneco consulta o que ficou guardado.
	///
	/// SO O SUPER SAIYAJIN USA ISTO hoje -- e o Grade 4, que troca a folha de cabelo (ver
	/// `Catalogo.SufixoDoCabeloDe`). E um HashSet e nao um bool por corpo porque a pergunta e sobre a
	/// forma ATUAL: quem sai da forma sai do conjunto no mesmo pacote que o tirou dela.
	/// </summary>
	private readonly HashSet<int> _dominouDaZona = [];

	/// <summary>
	/// QUEM DA ZONA E UMA FUSAO agora, **e de que tipo**. Gemeo do <see cref="_dominouDaZona"/> logo
	/// acima e guardado pelas MESMAS tres razoes: o pacote (`S2C.PeerLook`) pode chegar antes de o
	/// boneco existir, aplica-se quando ele existir, e o nascimento do boneco consulta o que ficou
	/// guardado (`VestirAFormaSemCena`).
	///
	/// SO O CABELO DE SSJ4 USA ISTO, e por uma regra do dono que nao se deduz de mais nada: *"o ssj4 (e
	/// suas variantes) quando esta na fusao potara, o cabelo nao fica vermelho e sim na cor normal de
	/// cabelo q seria se n fosse uma fusao, so a fusao metamoro/danca q muda a cor do cabelo no ssj4"*. A
	/// fusao que nao virou Vegito veste o penteado de quem convidou, entao a aparencia sozinha nao
	/// responde -- e o nome nao serve pra pergunta nenhuma, porque nome e texto livre.
	///
	/// **ERA UM `HashSet<int>`**, quando a regra era "TODA fusao pinta" e bastava saber se o corpo era
	/// fusao. Virou mapa quando Danca e Potara passaram a divergir: a pergunta deixou de ser "e fusao?" e
	/// virou "e QUAL fusao?".
	///
	/// **UM MAPA E NAO UM CAMPO POR CORPO** pelo mesmo motivo do vizinho: quem deixa de ser fusao sai do
	/// mapa no mesmo pacote que o desfundiu.
	/// </summary>
	private readonly Dictionary<int, Jandirus.Core.Social.TipoDeFusao> _fusaoDaZona = [];

	/// <summary>De que tipo de fusao este corpo da zona e, ou nulo se ele nao e fusao nenhuma.</summary>
	private Jandirus.Core.Social.TipoDeFusao? FusaoDaZona(int id) =>
		_fusaoDaZona.TryGetValue(id, out Jandirus.Core.Social.TipoDeFusao t) ? t : null;

	/// <summary>
	/// QUEM DA ZONA ESTA SENDO DIRIGIDO PELO SERVIDOR agora (a furia lendaria, o Oozaru sem controle).
	/// Gemeo do <see cref="_dominouDaZona"/> logo acima e guardado pelas MESMAS tres razoes -- o fato
	/// pode chegar antes do boneco existir, aplica-se quando ele existir, e o nascimento do boneco
	/// consulta o que ficou guardado (`VestirAFormaSemCena`).
	///
	/// ============================ NAO HA CANAL NOVO AQUI ============================
	/// Isto e alimentado pelo `EntityState.SemRedeas` do SNAPSHOT -- o bit `flags2 &amp; 0x20` que o
	/// Oozaru ja abriu e que ja viaja pra todo mundo que ve o corpo. Um `S2C` proprio pra "a pupila
	/// mudou de cor" seria um segundo caminho pra manter em dia, e o unico jeito de ele discordar do
	/// primeiro seria calado.
	///
	/// O SNAPSHOT E A FONTE CERTA e nao um pacote de evento por outro motivo: a posse tambem MUDA por
	/// eventos que nao sao dela (o corpo cai, a forma se desfaz por Ki zerado). O snapshot diz o
	/// ESTADO todo tique, entao nao ha combinacao de eventos que o deixe velho.
	/// ==========================================================================
	/// </summary>
	private readonly HashSet<int> _semRedeasDaZona = [];

	private readonly Dictionary<int, Jandirus.Core.Forms.FormaOozaru> _feraDaZona = [];
	private LocalPlayer? _local;
	private readonly Dictionary<int, RemotePlayer> _remotos = [];

	/// <summary>
	/// OS ATAQUES DE KI NA TELA, por id. Eles NAO sao atores: nao tem aparencia, nao tem forma, nao
	/// tem nome e nao entram em nenhuma das tabelas de corpo -- so nascem, deslizam e somem.
	/// </summary>
	private readonly Dictionary<int, ProjetilDesenhado> _tiros = [];
	private Iluminacao _luzDoMundo = null!;

	/// <summary>
	/// O QUE ESTA SOB TETO NESTA ZONA, AGORA -- a area `Inside` do DM, menos o que caiu. Um dono so, e
	/// dois lugares que escrevem: a carga da zona e o `AplicarEstrago`. Ver <see cref="TetoDaZona"/>.
	/// </summary>
	private readonly TetoDaZona _teto = new();

	/// <summary>O teto desta zona, pra quem desenha por celula (o clima, a luz, o veu de visao).</summary>
	public TetoDaZona Teto => _teto;

	/// <summary>Esta celula esta sob teto agora? O plano do mapa, ja descontado o que caiu.</summary>
	public bool CelulaSobTeto(int cx, int cy) => _teto.SobTeto(cx, cy);

	// (2026-12-18, o pedido 429) A recepcao aberta do Enma nao e um comodo privado. Estando na frente da
	// mesa o jogador ve o juiz e a porta. A parede, o teto para o clima e a luz, e a cegueira continuam valendo.
	private bool InteriorParaVisao429(int x, int y) =>
		CelulaSobTeto(x, y) && !(x is >= 172 and <= 179 && y is >= 363 and <= 367
			&& _zonaDoAtual.Kind == ZoneKey.KindPremade && _zonaDoAtual.Name == Alem.ZonaDoOutroMundo);

	/// <summary>
	/// O CORPO LOCAL ESTA SOB TETO AGORA? A celula e a dos PES, a mesma que o servidor pergunta
	/// (`CelulaInterna.CelulaDoCorpo`): quem esta na soleira nao pode estar dentro pra um e fora pro outro.
	/// </summary>
	public bool EuEstouSobTeto
	{
		get
		{
			if (PosicaoLocal is not { } p) return false;
			(int cx, int cy) = Jandirus.Core.World.CelulaInterna.CelulaDoCorpo(new Jandirus.Core.World.Vec2(p.X, p.Y));
			return _teto.SobTeto(cx, cy);
		}
	}

	/// <summary>
	/// REMONTA O TETO do plano e do estrago (bancada). E como um defeito ligado no Core no meio da
	/// rodada passa a valer no desenho -- em jogo o teto so e montado na carga da zona.
	/// </summary>
	public void RemontarOTetoDeTeste()
	{
		_teto.Montar(_colisao);
		if (GameClient.Instance is { } cli && ORetratoEDesteChao())
			foreach ((int cx, int cy) in cli.CenarioCaido) _teto.Destelhar(cx, cy);
		_teto.Assentar();
	}

	private ZoneCatalog? _catalogo;
	private ZoneCollision? _colisao;
	// (2026-12-18, o pedido 447) O protocolo e os saves ficam no retangulo. Cada corpo tem uma unica imagem perto da camera.
	private bool _planeta447;
	public ZoneCollision? Mapa447 => _planeta447 ? _colisao : null;

	/// <summary>(2026-12-23, o pedido 481) Quem esta neste ponto tem os pes na agua? A mesma pergunta do servidor (`GameServer.SobreAgua`).</summary>
	internal bool NaAgua481(Vec2 ponto) => _colisao is { } mapa && MoveRules.NaAgua(mapa, ponto, _planeta447);
	internal Vector2 Perto447(Vector2 de, Vector2 ponto)
	{
		if (Mapa447 is not { } mapa) return ponto;
		Vec2 p = MoveRules.Perto447(mapa, new Vec2(de.X, de.Y), new Vec2(ponto.X, ponto.Y));
		return new Vector2(p.X, p.Y);
	}

	internal void Cruzou447()
	{
		_camera?.ForceUpdateScroll();
		_veu.QueueRedraw();
		if (PosicaoLocal is not { } p) return;
		foreach (RemotePlayer r in _remotos.Values)
			if (IsInstanceValid(r)) r.Position = Perto447(p, r.Position);
		foreach (Node n in GetTree().GetNodesInGroup(RastroDeCorrida.GrupoDoRastro))
			if (n is Node2D foto && IsAncestorOf(foto)) foto.GlobalPosition = Perto447(p, foto.GlobalPosition);
	}

	// (2026-12-18, o pedido 447) As camadas dinamicas sao irmas do planeta. Repetir somente quando a janela alcanca outra margem.
	private Vector2 _periodo447;
	private void Camadas447()
	{
		Vector2 tamanho = Vector2.Zero;
		if (Mapa447 is { } m && _camera != null)
		{
			Vector2 centro = _camera.GetScreenCenterPosition();
			Vector2 alcance = GetViewportRect().Size / _camera.Zoom * 0.5f + Vector2.One * 256f;
			int w = m.Width * ZoneCollision.TileSize, h = m.Height * ZoneCollision.TileSize;
			if (centro.X < alcance.X || centro.X >= w - alcance.X) tamanho.X = w;
			if (centro.Y < alcance.Y || centro.Y >= h - alcance.Y) tamanho.Y = h;
		}
		if (tamanho == _periodo447) return;
		_periodo447 = tamanho;
		foreach (CanvasItem item in new CanvasItem[] { _portas, _blocosTiles, GetNode<RochasNaTela>("RochasDeMinerio"), GetNode<RebrotasNaTela>("Rebrotas") })
			RenderingServer.CanvasSetItemRepeat(item.GetCanvasItem(), tamanho, tamanho == Vector2.Zero ? 0 : 2);
	}

	private Node2D? _zonaAtual;

	/// <summary>Que zona o <see cref="_zonaAtual"/> representa -- a chave do cache ao sair dela.</summary>
	private ZoneKey _zonaDoAtual;

	// (2026-12-17, o pedido 422) E a cena que esta na tela. A plateia ve o mesmo escuro de quem luta.
	internal static bool NoBreu422 => Instancia is { } w && Arenas422.Escura(w._zonaDoAtual);
	internal static bool NaArena422 => Instancia is { } w && Arenas422.Eh(w._zonaDoAtual);

	/// <summary>
	/// PLANETAS AINDA VIVOS, fora da arvore. E a resposta ao pedido do dono: "planetas q vc acabou
	/// de sair e ainda esta na memoria terem um load praticamente instantaneo".
	///
	/// ============================ POR QUE ISTO E RAPIDO ============================
	/// Medido: entrar num planeta custava 1049 ms, dos quais 943 ms eram o PARSE do .tscn (10 MB
	/// de texto) e 55 ms o `Instantiate` -- reconstruir o mapa de 250 mil celulas do TileMapLayer.
	/// Guardar o `PackedScene` mata o parse; guardar a INSTANCIA mata os dois. Reentrar vira um
	/// `AddChild`.
	///
	/// A CHAVE E A `ZoneKey` INTEIRA, com a seed. Cachear planeta gerado so pelo nome devolveria o
	/// mundo de OUTRA seed -- e o chao que o servidor calculou deixaria de bater com o desenhado.
	///
	/// TETO DE DOIS, e o numero tem motivo: uma zona pre-feita instanciada custa dezenas de MB (sao
	/// 253 mil celulas em 3 camadas), entao guardar as 40 seria mais de um giga. Dois cobrem o caso
	/// real -- onde estou e de onde acabei de sair, que e atravessar uma porta e voltar.
	/// ==============================================================================
	/// </summary>
	private readonly Dictionary<ZoneKey, Node2D> _zonasVivas = [];
	private readonly List<ZoneKey> _ordemDoCache = [];
	private const int TetoDoCache = 2;

	/// <summary>
	/// As cenas ja lidas do disco. Segurar a referencia e o que MANTEM o recurso no cache do
	/// Godot: ele solta no instante em que a ultima referencia morre, e a versao anterior guardava
	/// a cena numa variavel LOCAL -- ou seja, relia e reprocessava o arquivo inteiro toda vez.
	/// </summary>
	private readonly Dictionary<string, PackedScene> _cenas = [];

	/// <summary>Os mapas de colisao e de visao, que nunca mudam. 312 KB por zona.</summary>
	private readonly Dictionary<string, ZoneCollision?> _mapas = [];

	/// <summary>
	/// O TILESET, SEGURADO PELO PROCESSO INTEIRO.
	///
	/// ============================ O PASSAGEIRO ESCONDIDO ============================
	/// Dentro dos ~940 ms que carregar um planeta custava, ~274 ms eram ESTE arquivo -- e ele nao
	/// melhora em binario (medido: 274 ms em texto contra 275 em binario). Nao e parse: e montar
	/// 125 fontes de atlas e ~7.800 tiles.
	///
	/// Quem o mantinha vivo eram os TileMapLayer da zona carregada. Ou seja Terra -> Espaco ->
	/// Terra: o espaco nao tem cena, a ultima referencia morria, e voltar pra um planeta pagava os
	/// 274 ms de novo. Uma referencia estatica custa o mesmo tanto de memoria que ja se pagava
	/// enquanto havia um planeta na tela, e elimina o caso.
	///
	/// `static` de proposito: o custo e do PROCESSO, nao da cena do mundo -- relogar nao deve
	/// remonta-lo.
	/// ===============================================================================
	/// </summary>
	private static TileSet? _tilesetVivo;
	private CamposDeGravidadeNaTela _campos = null!;

	/// <summary>O node que pinta os campos de gravidade. So pra bancada (`--diagmaquinas`).</summary>
	public CamposDeGravidadeNaTela CamposDeTeste => _campos;

	private Node2D _atores = null!;

	/// <summary>
	/// AS PORTAS DA ZONA ATUAL, por celula. Vivem fora da cena do planeta de proposito.
	///
	/// A cena fica CACHEADA entre visitas (ver <see cref="_zonasVivas"/>), e porta tem ESTADO --
	/// pendura-la la dentro faria o estado da visita passada voltar junto com o cenario. Aqui elas
	/// nascem e morrem com a entrada na zona, e quem diz o estado e sempre o servidor.
	/// </summary>
	private Node2D _portas = null!;
	private readonly Dictionary<(int X, int Y), Porta> _portasPorCelula = [];

	// (2026-12-15, o pedido 393) O olho e o mesmo da visao, inclusive para o espectador. O chao continua na zona de origem.
	public (int X, int Y)? CasaAbertaDeTeste => (_zonaAtual as PlanetaPreFeito)?.CasaRevelada?.Porta;

	// (2026-12-18, o pedido 445) A porta da folha cobre o mesmo vao. A porta real continua recebendo os pacotes.
	internal Sprite2D? CupulaDeTeste445(CidadeProcedural.Casa c) => (_zonaAtual as PlanetaPreFeito)?.Cupula445(c);
	internal bool CorteDeTeste445(CidadeProcedural.Casa c) => (_zonaAtual as PlanetaPreFeito)?.EmCorte445(c) == true;

	private void MostrarPorta445(PlanetaPreFeito pre, CidadeProcedural.Casa? c)
	{
		if (c is { Cupula445: > 0 } casa && _portasPorCelula.TryGetValue(casa.Porta, out var porta))
			porta.Visible = pre.Cupula445(casa)?.Visible != true;
	}

	private void VerACasaDoBairro()
	{
		if (_zonaAtual is not PlanetaPreFeito pre || _colisao == null) return;
		Vector2I? visitar = null;
		if (_veu.CelulaDoOlho is { } p && _colisao.CasaDoBairro(p.X, p.Y) && !_colisao.Coberta(p.X, p.Y)
			&& !(ORetratoEDesteChao() && GameClient.Instance!.CenarioCaido.Contains((p.X, p.Y))))
			visitar = p;
		var anterior = pre.CasaRevelada;
		if (pre.VisitarCasa(visitar))
		{
			MostrarPorta445(pre, anterior);
			MostrarPorta445(pre, pre.CasaRevelada);
			_veu.InvalidarOComodo();
		}
	}

	private Visao _veu = null!;
	private FiltroDoTempoParado _tempoParado = null!;

	/// <summary>
	/// AS CAMADAS DO CENARIO DA ZONA (Chao, Decor, Objetos...), na ordem de desenho. Quem as usa e o
	/// ESTRAGO: apagar e repor a celula que caiu, e a cor da poeira pela camada mais alta. O veu nao
	/// as le mais -- a parede clara e um FURO na sombra, nao um tile repintado por cima (ver `Visao`).
	/// </summary>
	private TileMapLayer[] _camadas = [];
	private CeuDoEspaco _ceu = null!;
	private Node2D _orbes = null!;
	// quem e quem: o nome chega junto com a aparencia, UMA vez, e a aba People precisa dele
	private readonly Dictionary<int, string> _nomes = [];

	public override void _Ready()
	{
		Instancia = this;

		// A FAIXA DA PRIMEIRA LUTA E A DO PRIMEIRO ESC COMECAM A SER LIDAS AQUI, numa thread de carga, enquanto o
		// resto deste metodo monta o mundo. O mp3 era lido pela thread principal no quadro do primeiro golpe e no
		// quadro em que o menu de pause abria -- ver `AudioDirector.Adiantar`.
		AudioDirector.Instance?.Adiantar(AudioDirector.Camada.Combate);
		AudioDirector.Instance?.Adiantar(AudioDirector.Camada.Menu);
		// (2026-10-16) ...e a PRIMEIRA DA MUSICA DOS PLANETAS, que entra no ar na chegada a primeira zona (ver `MusicaDoLugar`)
		AudioDirector.Instance?.Adiantar(AudioDirector.Camada.Lugar);

		const string dados = "res://Assets/Data/visual.json";
		if (Godot.FileAccess.FileExists(dados))
			_visual = Jandirus.Core.Appearance.VisualCatalog.Parse(Godot.FileAccess.GetFileAsString(dados));
		else GD.PushWarning("[world] sem visual.json -- rode o AssetPipeline (comando 'visual')");

		// ORDENAR POR Y, do mundo inteiro. E o que poe o personagem ATRAS da arvore quando ele
		// esta acima dela e NA FRENTE quando esta abaixo. O Godot so funde a ordenacao quando
		// ela e CONTINUA de pai pra filho: se `Atores` ou a cena do planeta nao ordenassem, cada
		// um viraria um bloco fechado e os dois nunca se intercalariam.
		YSortEnabled = true;

		// SEGURA O TILESET antes de qualquer zona -- ver o campo _tilesetVivo. Feito uma vez por
		// processo; sem ele, toda volta do espaco re-paga ~274 ms de montagem de atlas.
		_tilesetVivo ??= ResourceLoader.Load<TileSet>("res://Assets/Maps/tileset.tres");
		// (2026-11-02, o pedido 226) ...e poe o vento nas copas dele, uma vez por processo: cada quadro de arvore ganha o material que
		// verga a copa e deixa o tronco parado. Antes de qualquer zona, pra nenhuma camada ter de se redesenhar. Ver `VentoNaVegetacao`.
		VentoNaVegetacao.Preparar(_tilesetVivo);
		// (2026-11-30, o pedido 273) ...e acende a lava dele, pela mesma razao e no mesmo instante: todo tile de lava (as folhas `Lava2017`
		// dos pre-feitos e a tira do "7" dos Vulcanicos gerados) ganha o material que a noite nao escurece. O indice de tiles e lido
		// aqui, e nao so na primeira zona: e ele que diz, pelo nome, onde a lava mora no tileset. Ver `LavaAcesa`.
		CarregarIndiceDeTiles();
		LavaAcesa.Preparar(_tilesetVivo, _indice);

		MontarCenario();

		// OS BLOCOS ERGUIDOS, logo depois do cenario na arvore e na mesma altura do `Decor` (-1): o Godot
		// desempata por ordem de arvore, entao eles saem POR CIMA do chao e da decoracao do mapa e POR
		// BAIXO dos objetos e dos corpos (z 0) -- o lugar do turf no BYOND. Ver `_blocosTiles`.
		_blocosTiles = new TileMapLayer
		{
			Name = "Blocos",
			TileSet = BlocosNoCliente.Tiles,
			ZIndex = -1,
			CollisionEnabled = false,
			NavigationEnabled = false,
		};
		AddChild(_blocosTiles);

		// OS CAMPOS DE GRAVIDADE: um filtro vermelho POR CIMA do chao, da mobilia e dos corpos -- o
		// `Gravity Field.dmi` do original, que mora no plano de cima dos mobs. Ver `CamposDeGravidadeNaTela`.
		_campos = new CamposDeGravidadeNaTela { Name = "CamposDeGravidade", ZIndex = CamposDeGravidadeNaTela.Plano };
		AddChild(_campos);

		_atores = new Node2D { Name = "Atores", YSortEnabled = true };
		AddChild(_atores);

		// AS PORTAS ORDENAM POR Y como todo o resto: elas sao parede, e quem passa por baixo tem
		// que aparecer na frente. Fora de `Atores` porque a lista delas e trocada inteira a cada
		// zona, e varrer os atores procurando porta seria trabalho pra nada.
		_portas = new Node2D { Name = "Portas", YSortEnabled = true };
		AddChild(_portas);

		// AS ROCHAS DE MINERIO: uma camada so, que ordena por Y com os corpos e se resolve sozinha (lista do
		// servidor, colisao e troca de chao). Ver `RochasNaTela`.
		AddChild(new RochasNaTela { Name = "RochasDeMinerio" });

		// AS ARVORES QUE REBROTARAM: outra camada que ordena por Y e se resolve sozinha, pelo mesmo molde. A
		// que caiu e estrago da cena (`AplicarEstrago`); a que volta e desenhada aqui. Ver `RebrotasNaTela`.
		AddChild(new RebrotasNaTela { Name = "Rebrotas" });

		_veu = new Visao { Name = "Visao" };
		AddChild(_veu);
		// (2026-11-05, o pedido 230) O MUNDO MARROM DO TEMPO PARADO DO GULDO: nasce aqui, com o mundo, e so liga e desliga -- criado na hora, a camada
		// dele entraria por cima do HUD. Ver `FiltroDoTempoParado`.
		_tempoParado = new FiltroDoTempoParado { Name = "TempoParado" };
		AddChild(_tempoParado);
		// O INTERIOR QUE NAO SE VE E BREU (ver o cabecalho do `Visao`): o veu pergunta ao teto da zona, e
		// refaz o leque quando ele muda -- outra zona, ou uma celula interna que caiu. Zona sem teto
		// nenhum entrega nulo, que e "nao ha o que esconder".
		_teto.Mudou += () => _veu.SobTeto = _teto.Largura > 0 ? InteriorParaVisao429 : null;
		// (2026-12-15, o pedido 393) A porta aberta da rua nao revela o interior inteiro. O olho entra no vao para ve-lo.
		_veu.NaCasaRevelada = (x, y) => _zonaAtual is PlanetaPreFeito { CasaRevelada: { } casa } && casa.Contem(x, y);
		// (2026-12-18, o pedido 446) Consultar a zona ativa a cada redesenho, inclusive no retorno do cache.
		_veu.Planeta446 = () => _zonaAtual as PlanetaPreFeito;
		MontarDecalques();

		// ============================ A VOZ VIVE E MORRE COM O MUNDO ============================
		// Os dois sao filhos DAQUI e nao autoloads, e essa e a terceira forma de desligar o microfone
		// (as outras duas sao a opcao e a tecla): sair pra tela de login libera este no, o `Microfone`
		// fecha o dispositivo no `_ExitTree` e as vozes penduradas somem junto. Um autoload teria
		// deixado o microfone aberto na tela de titulo.
		AddChild(new Microfone { Name = "Microfone" });
		AddChild(new VozOuvida { Name = "VozOuvida" });
		// O RADIO DO SCOUTER vive e morre com o mundo pelo mesmo motivo. O nome de quem fala sai dos `_nomes`
		// daqui (o `PeerLook` de todo corpo da zona, perto ou longe). Ver `RadioOuvido`.
		AddChild(new RadioOuvido { Name = "RadioOuvido", QuemE = NomeDe });
		AddChild(new CenaViva412 { Name = "Universo412", Visual = VisualDe, ZIndex = 32 });

		_ceu = new CeuDoEspaco { Name = "Ceu", Visible = false };
		AddChild(_ceu);
		_orbes = new Node2D { Name = "Planetas" };
		AddChild(_orbes);

		// AS PEDRAS DA AGONIA. Nascem com o mundo e ficam QUIETAS enquanto nenhum planeta estiver
		// morrendo (o `_Process` de la sai na primeira linha com uma comparacao de `double`).
		//
		// **DONO PROPRIO, E NAO A CINEMATICA**: o chao solto do `Transformacao` mora num node que vive
		// de 4,6 a 143 s e morre; pendurar um efeito de 310 s ali dentro faria ele herdar o prazo da
		// cena, que solta o jogador na marra ao vencer. Ver o cabecalho de `PedrasDaAgonia`, onde a
		// diferenca de SORTEIO (que e a razao de fundo) esta escrita.
		_pedras = new PedrasDaAgonia { Name = "PedrasDaAgonia" };
		AddChild(_pedras);

		if (GameClient.Instance is { } cli)
		{
			cli.Joined += AoEntrar;
			cli.SnapshotReceived += AoReceberSnapshot;
			cli.PeerLeft += AoSair;
			cli.PeerLooked += AoReceberAparencia;
			cli.FalouPelaBoca += AoFalar;
			cli.VozRecebida += AoOuvirVoz;
			cli.Golpe += AoGolpe;
			cli.FimDoCombate += FimDoCombateDoServidor;   // (2026-12-12, o pedido 367) o servidor tirou a minha tag
			cli.GestoDoCorpo += AoGesto;
			cli.GodKiDespertou += AoDespertarDivino;   // o som e o anel de luz -- ver `World.KiDivino.cs`
			cli.DandoPoder += AoDarPoder;   // (2026-10-19) a corrente de poder do DU -- ver `World.CorrenteDePoder.cs`
			cli.OlharCravado += AoCravarOlhar;
			cli.FormaMudou += AoMudarForma;
			cli.OozaruMudou += AoVirarOozaru;
			// METODO NOMEADO, como os vizinhos: ver a nota logo abaixo sobre as lambdas orfas.
			cli.FuriaIrrompeu += AoIrromperFuria;
			cli.CenaDoDemonMudou += AoMudarCenaDoDemon;
			cli.CenaDoBioComecou += AoComecarCenaDoBio;
			cli.ChefeChegou += AoChegarOChefe;               // (v0.3.0) a cena da chegada de um chefe de saga
			cli.CenaDoChefeComecou += AoComecarCenaDoChefe;   // (v0.3.0) a cena do degrau de um chefe de saga
			cli.CenaDoMajinComecou += AoComecarCenaDoMajin;   // (2026-10-16) um degrau da saga do Corrupted Majin
			cli.LoucuraMudou += AoMudarALoucura;               // (2026-10-16) a sanidade do meu Majin -- a tela da loucura
			cli.CenaDeFusaoComecou += AoComecarCenaDeFusao;
			cli.VizinhancaMudou += DesenharPlanetas;
			cli.ObrasMudaram += DesenharObras;
			// AS ESFERAS SEGUEM AS CONSTRUCOES: mesmo evento, mesma camada, mesmo Y-sort.
			cli.EsferasMudaram += DesenharEsferas;
			cli.ChaoMudou += DesenharOChao;   // ...e o que esta largado no chao: mesma camada, mesmo Y-sort
			cli.SupersMudaram += DesenharSupers;   // ...e as SUPER, no espaco: ver `World.SuperEsferas.cs`
			cli.EfeitoCaiu += AoCairEfeito;
			cli.Piscou += AoPiscar;
			cli.ClashBaque += AoBaqueDeEmbate;
			cli.CasaDeBillsMudou += AoSaberDaCasaDeBills;   // (2026-10-16) a musica da casa do Bills -- ver `MusicaDoLugar`

			// OS ATAQUES DE KI: dois eventos (nasceu/morreu) e a lista de posicoes por snapshot.
			// Metodos nomeados, como todo o resto daqui -- ver a nota das lambdas orfas abaixo.
			cli.TiroNasceu += AoNascerTiro;
			cli.TiroMorreu += AoMorrerTiro;
			ProjetilDesenhado.OndeEstaOCorpo = OndeEstaONo;
			ChoqueDeKi.ChaoSoltoEm = ChaoSoltoEm;
			cli.TiroCortado += AoCortarTiro;
			cli.TirosNoAr += AoMoverTiros;

			// O MEU CORPO SOME TAMBEM. O bit `Oculto` do snapshot esconde os OUTROS -- o corpo local
			// nao vem por snapshot, entao ele continuava na tela se teleportando a cada meio segundo
			// no meio de uma cena que promete "ninguem consegue ver os dois". A foto da bancada
			// mostrou exatamente isso: o boneco parado no centro, sob as raias de velocidade.
			//
			// Nao mexe na invisibilidade da TECNICA (ali o dono continua se vendo, que e o certo pra
			// quem escolheu sumir e precisa se localizar): isto vale so pelo embate.
			// ============================ NENHUMA LAMBDA DAQUI PRA BAIXO ============================
			// Estas sete assinaturas eram lambdas anonimas e por isso NAO TINHAM COMO ser canceladas
			// no `_ExitTree` -- `-=` exige o mesmo delegate, e lambda nova nunca e igual a anterior.
			//
			// O `GameClient` sobrevive ao logout (o `VoltarAoLogin` derruba os filhos do Boot, e ele
			// nao e um deles), entao o World MORTO continuava assinado. A pior delas era o
			// `ZoneChanged`: na sessao seguinte, trocar de mapa fazia o World velho tambem carregar
			// zona, mexendo em `_zonaAtual` -- um `PlanetaPreFeito` ja liberado. E como esse caminho
			// passa pelo `TelaDeCarregamento.Cobrir`, que e `async void`, a excecao escapava sem
			// ninguem pegar.
			// =======================================================================================
			cli.ClashComecou += AoComecarEmbate;
			cli.ClashAcabou += AoAcabarEmbate;
			cli.ClashVislumbre += AoVislumbre;
			cli.ClimaMudou += AoMudarClima;
			cli.RaioCaiu += AoCairRaio;
			_luzDoMundo.Forcado = cli.ClimaForcado;

			cli.PortasMudaram += AoMudarPortas;
			cli.CenarioCaiu += AoCairCenario;
			cli.CenarioChegou += AoChegarCenario;
			cli.CenarioRefeito += AoRefazerCenario;
			cli.BlocosChegaram += ReaplicarBlocos;
			cli.BlocoMudou += AoMudarBloco;
			cli.BlocoSaiu += AoSairBloco;
			cli.FeridasMudaram += AoMudarFeridas;
			cli.AureolaMudou += AoMudarAureola;
			// O Boot instancia o World DENTRO do callback de Joined, ou seja, este _Ready
			// roda DEPOIS do evento. Assinar nao basta: se ja entramos, aplica agora.
			if (cli.LocalId != 0) AoEntrar(cli.LocalId, cli.Zone, cli.LocalSpawn, cli.LocalName);

			cli.ZoneChanged += AoMudarZona;
		}
	}

	public override void _ExitTree()
	{
		// OS PLANETAS GUARDADOS TEM QUE MORRER AQUI, e isto nao e opcional.
		//
		// Um node fora da arvore e sem pai e ORFAO: nada o coleta. O GC do C# tambem nao -- pra um
		// `Node` comum o Dispose so solta o involucro gerenciado, o objeto nativo fica. Sem esta
		// varredura, cada volta ao menu (ou cada relog) abandonaria dezenas de MB por zona
		// cacheada, e o vazamento so apareceria depois de horas jogando.
		foreach (Node2D no in _zonasVivas.Values)
			if (GodotObject.IsInstanceValid(no)) { SoltarDaArvore(no); no.Free(); }
		_zonasVivas.Clear();
		_ordemDoCache.Clear();

		if (Instancia == this) Instancia = null;
		if (GameClient.Instance is { } cli)
		{
			cli.Joined -= AoEntrar;
			cli.SnapshotReceived -= AoReceberSnapshot;
			cli.PeerLeft -= AoSair;
			cli.PeerLooked -= AoReceberAparencia;
			cli.FalouPelaBoca -= AoFalar;
			cli.VozRecebida -= AoOuvirVoz;
			cli.Golpe -= AoGolpe;
			cli.FimDoCombate -= FimDoCombateDoServidor;   // (2026-12-12, o pedido 367)
			cli.GestoDoCorpo -= AoGesto;
			cli.GodKiDespertou -= AoDespertarDivino;
			cli.DandoPoder -= AoDarPoder;
			cli.OlharCravado -= AoCravarOlhar;
			cli.FormaMudou -= AoMudarForma;
			// METODO NOMEADO E `-=`, e nao lambda: ver a nota do `_Ready`. O `GameClient` sobrevive
			// ao logout, entao assinatura que nao se cancela vira ouvinte orfao na sessao seguinte.
			cli.OozaruMudou -= AoVirarOozaru;
			cli.FuriaIrrompeu -= AoIrromperFuria;
			cli.CenaDoDemonMudou -= AoMudarCenaDoDemon;
			cli.CenaDoBioComecou -= AoComecarCenaDoBio;
			cli.ChefeChegou -= AoChegarOChefe;
			cli.CenaDoChefeComecou -= AoComecarCenaDoChefe;
			cli.CenaDoMajinComecou -= AoComecarCenaDoMajin;
			cli.LoucuraMudou -= AoMudarALoucura;
			cli.CenaDeFusaoComecou -= AoComecarCenaDeFusao;
			cli.VizinhancaMudou -= DesenharPlanetas;
			cli.CasaDeBillsMudou -= AoSaberDaCasaDeBills;
			cli.ObrasMudaram -= DesenharObras;
			cli.EsferasMudaram -= DesenharEsferas;
			cli.ChaoMudou -= DesenharOChao;
			cli.SupersMudaram -= DesenharSupers;
			cli.EfeitoCaiu -= AoCairEfeito;
			cli.Piscou -= AoPiscar;
			cli.TiroNasceu -= AoNascerTiro;
			cli.TiroMorreu -= AoMorrerTiro;
			if (ProjetilDesenhado.OndeEstaOCorpo == OndeEstaONo) ProjetilDesenhado.OndeEstaOCorpo = null;
			if (ChoqueDeKi.ChaoSoltoEm == ChaoSoltoEm) ChoqueDeKi.ChaoSoltoEm = null;
			cli.TiroCortado -= AoCortarTiro;
			cli.TirosNoAr -= AoMoverTiros;
			cli.PortasMudaram -= AoMudarPortas;
			cli.CenarioCaiu -= AoCairCenario;
			cli.CenarioChegou -= AoChegarCenario;
			cli.CenarioRefeito -= AoRefazerCenario;
			cli.BlocosChegaram -= ReaplicarBlocos;
			cli.BlocoMudou -= AoMudarBloco;
			cli.BlocoSaiu -= AoSairBloco;
			cli.FeridasMudaram -= AoMudarFeridas;
			cli.AureolaMudou -= AoMudarAureola;
			// Os sete que faltavam -- ver a nota no `_Ready`. O `ZoneChanged` e o mais grave: um
			// World morto ainda assinado carrega zona por cima da sessao nova.
			cli.ClashComecou -= AoComecarEmbate;
			cli.ClashAcabou -= AoAcabarEmbate;
			cli.ClashVislumbre -= AoVislumbre;
			cli.ClashBaque -= AoBaqueDeEmbate;
			cli.ClimaMudou -= AoMudarClima;
			cli.RaioCaiu -= AoCairRaio;
			cli.ZoneChanged -= AoMudarZona;
		}

		// ============================ O TRIGESIMO SEGUNDO, QUE MORAVA NOUTRO ARQUIVO ============================
		// `SoltarDecalques` (em `World.Decalques.cs`) existia desde o dia em que o canal nasceu -- e
		// ninguem o chamava. A lista acima cancela 31 assinaturas; a do `DecalqueCaiu` ficava viva num
		// World LIBERADO. Custou a trilha do arremesso e a cratera SO PRO DONO, e o motivo de ser so ele e
		// o que vale guardar: quem hospeda volta ao lobby e entra de novo NO MESMO PROCESSO (o
		// `GameClient` e autoload e sobrevive), entao o World morto continuava assinado ANTES do vivo, o
		// `Plantar` dele estourava `ObjectDisposedException` num node liberado, e um delegate multicast
		// PARA na primeira excecao -- o World vivo nunca era chamado. No log do dono (2026-09-04) eram 438
		// "pacote invalido: Cannot access a disposed object 'Decalques'". Os clientes remotos, que entram
		// uma vez e fecham o jogo, nunca viram nada de errado.
		//
		// A bancada `--diagdecalque` agora volta ao lobby pelo botao e conta os orfaos por reflexao
		// (`GameClient.OuvintesOrfaos`): zero, ou vermelho com o nome de quem esqueceu o `-=`.
		// ================================================================================================
		if (!NaoSoltarDecalquesDeTeste) SoltarDecalques();
	}

	/// <summary>
	/// DEFEITO INJETADO (`--diagdecalque --decalinjetar`): pula o `SoltarDecalques` do `_ExitTree` e
	/// devolve o World morto assinado no `DecalqueCaiu` -- a bancada tem que ficar vermelha contando
	/// exatamente UM orfao com este nome. Se ficar verde, ela nao esta olhando o que diz olhar.
	/// </summary>
	internal static bool NaoSoltarDecalquesDeTeste;

	// =====================================================================
	// OS AVISOS DO SERVIDOR QUE ERAM LAMBDA
	// =====================================================================
	/// <summary>
	/// O EMBATE COMECOU: no ZanzoClash o meu corpo SOME (os dois ficam invisiveis, e quem assiste ve
	/// so o estrago). Na colisao de ki NAO -- ali os dois estao de pe, plantados, empurrando o feixe:
	/// sumir seria apagar justamente a imagem que o embate existe pra mostrar.
	///
	/// Foi o byte de <see cref="Protocol.TipoDeEmbate"/> que tornou esta distincao possivel sem uma
	/// segunda conversa no fio.
	/// </summary>
	private void AoComecarEmbate(Protocol.TipoDeEmbate tipo, int _, int __, int ___, float ____, float _____)
	{
		if (tipo == Protocol.TipoDeEmbate.Velocidade && _local != null) _local.Visible = false;
	}

	private void AoAcabarEmbate(int _, int __)
	{
		if (_local != null) _local.Visible = true;
	}

	/// <summary>
	/// O VISLUMBRE: por um quinto de segundo o meu proprio corpo volta a tela, ja no meio de um
	/// golpe. Pros OUTROS isto chega sozinho pelo snapshot (bit `Oculto` + pose Atacando); so o
	/// corpo local precisa de aviso, porque e o unico que nao vem por snapshot.
	/// </summary>
	private void AoVislumbre(bool aparece, Jandirus.Core.World.Facing olhar)
	{
		if (_local == null) return;
		_local.Visible = aparece;
		// PELO DONO DA POSE, e nao escrevendo no visual direto. O corpo local reescreve o
		// proprio estado a cada quadro (`LocalPlayer.LerAcoes`), entao uma pose posta por
		// fora durava um quadro so -- e o vislumbre mostrava o OUTRO socando e eu parado.
		//
		// A DIRECAO VEM DO SERVIDOR: no embate quem decide quem encara quem e ele, e o
		// teclado do jogador nao opina. Sem isto os dois socavam pra lados diferentes.
		if (aparece) _local.PosarDeGolpe(Jandirus.Net.Protocol.AttackPoseMs / 1000.0, olhar);
	}

	/// <summary>
	/// O CLIMA FORCADO: so ele vem do servidor. O natural as duas pontas calculam do mesmo tempo
	/// do mundo -- ver `S2C.Clima`.
	/// </summary>
	private void AoMudarClima()
	{
		if (_luzDoMundo != null && GameClient.Instance is { } cli) _luzDoMundo.Forcado = cli.ClimaForcado;
	}

	/// <summary>
	/// O RAIO CAI NUM PONTO DO MAPA, e o servidor conta pra zona inteira: quem esta olhando pra la
	/// ve o risco, quem nao esta ve o clarao e ouve o trovao atrasado.
	/// </summary>
	private void AoCairRaio(Vec2 onde, float semente) =>
		_luzDoMundo?.Raio(new Vector2(onde.X, onde.Y), semente);

	private void AoMudarZona(ZoneKey z, Vec2 spawn)
	{
		// GUARDA ANTES DE TROCAR: a posicao de agora ainda e a da zona VELHA. Se ela era o
		// espaco, e ali que a nave ficou. Ver `UltimaNoEspaco`.
		if (Jandirus.Core.World.Espaco.EhEspaco(_zonaDoAtual) && PosicaoLocal is { } antes)
			UltimaNoEspaco = antes;

		// ============================ OS CORPOS DA ZONA VELHA NAO VEM JUNTO ============================
		// Todo `RemotePlayer` na tela e de quem estava na zona ANTERIOR -- o corte de
		// interesse do servidor so manda snapshot de quem divide a zona comigo. Ao trocar,
		// aqueles bonecos deixam de receber pacote e ficam parados no lugar onde estavam,
		// agora sobre o cenario do planeta novo.
		//
		// Limpar aqui e o certo e nao custa nada: quem estiver na zona nova chega no
		// primeiro snapshot, que vem no tique seguinte.
		// ================================================================================================
		EsvaziarRemotos();
		// (2026-10-17) E O MEU CORPO SECO PELA EXECUCAO DO BIO: ele viaja pro Outro Mundo inteiro (`IrProAlem`), e nao meio seco.
		_local?.GetNodeOrNull<CorpoSecando>(CorpoSecando.NomeDoNode)?.Sumir();

		// A TELA DE CARREGAMENTO ENTRA ANTES DO TRABALHO. Ver `TelaDeCarregamento`: a
		// montagem do tilemap bloqueia a thread principal por quase um segundo, e sem uma
		// tela no ar isso e indistinguivel de o jogo ter travado.
		//
		// O `Teleportar` vai DENTRO do mesmo bloco: mover o corpo antes da zona carregar o
		// poria por um quadro nas coordenadas novas sobre o cenario velho.
		void Trocar()
		{
			CarregarZona(z, new Vector2(spawn.X, spawn.Y));
			_local?.Teleportar(spawn);
		}

		if (TelaDeCarregamento.Instancia is { } tela) tela.Cobrir(NomeDaZona(z), Trocar);
		else Trocar();
	}

	/// <summary>
	/// UM EFEITO CAIU (ou saiu) DE MIM -- e este metodo existe porque o canal estava ORFAO.
	///
	/// ============================ A API QUE NINGUEM CHAMAVA ============================
	/// O servidor mandava `carga_inicio`, `carregando`, `aura_carga` e `aura_ki` desde o comeco. O
	/// unico assinante do canal tratava so `cegueira`; todo o resto chegava pela rede e caia no
	/// chao. Enquanto isso o cliente acendia a aura DA TECLA, ignorando a recusa do servidor -- que
	/// e como o dono acabou vendo luz e som sem ter Ki Unlocked.
	///
	/// E o mesmo defeito que este projeto ja cometeu no sigilo do BP e nas flags de nivel: a regra
	/// escrita de um lado e ninguem do outro. **Escrever a regra e ligar a regra sao dois
	/// trabalhos.**
	/// ==================================================================================
	///
	/// SO O CORPO LOCAL PASSA POR AQUI. Os outros da zona ja vem resolvidos no snapshot (que
	/// carrega os mesmos dois bits) -- o corpo local e que fica de fora dele, porque ele se desenha
	/// sozinho.
	/// </summary>
	/// <remarks>
	/// INTERNAL pelo mesmo motivo do <see cref="AoMudarForma"/>: e por aqui que o `aura_ki` chega, e
	/// e a sobrecarga que decide se o contorno aparece. Uma bancada que escrevesse `_sobrecarregados` na
	/// mao estaria testando o campo, nao o canal.
	/// </remarks>
	internal void AoCairEfeito(string efeito, long ms)
	{
		if (EfeitoDoYakon421(efeito, ms)) return;
		bool ligado = ms != 0;

		switch (efeito)
		{
			// A CEGUEIRA E O CAMPO DE VISAO INDO A ZERO -- ver Visao.CegoAte.
			// (2026-11-05, o pedido 230) O TEMPO PARADO DO GULDO: o mundo puxado pro marrom, por baixo da UI -- ver `FiltroDoTempoParado`
			case Jandirus.Net.Protocol.EfeitoDoTempoParado:
				_tempoParado.Ligado = ligado;
				GD.Print($"[world] o tempo parado {(ligado ? "ligou" : "desligou")} o marrom do mundo");
				break;

			case "cegueira":
				_veu.CegoAte = ms <= 0 ? 0 : Time.GetTicksMsec() + (ulong)ms;
				break;

			// O ZUMBIDO segue o ESTADO da carga, e nao a aura -- e a divisao do proprio DM: o
			// `poweruprunning`, que liga o laco do `aurapowered.wav`, fica FORA do gate do
			// `canPower` (Meditate.dm:193). Quem so tem Ki Unlocked ouve a energia subindo mesmo
			// sem aura nenhuma, e e o unico retorno que ele tem de que a tecla fez alguma coisa.
			case "carregando":
				if (_local?.GetNodeOrNull<CargaVisual>("Carga") is { } som) som.Som(ligado);
				if (GameClient.Instance is { } eu481 && VisualDe(eu481.LocalId) is { } meu481) meu481.Reunindo = ligado;   // (2026-12-22, o pedido 481) a pose do C
				break;

			// ============================ O VOO TINHA FICADO MUDO ============================
			// O original toca `buku.wav` ao sair do chao e `buku_land.wav` nos DOIS jeitos de
			// descer (pousar de proposito, flying.dm:91, e cair de exausto, Stats.dm:422). Os dois
			// arquivos ja estavam convertidos e ninguem os chamava.
			//
			// EU TINHA POSTO UM ZUMBIDO EM LACO por cima disso, argumentando que um estado caro e
			// silencioso e um estado que o jogador esquece ligado. O dono cortou -- "enquanto ta
			// voando n deveria ter som nenhum" --, e ele esta certo por dois motivos: o original
			// tambem e mudo no ar, e um zumbido que dura minutos vira ruido, nao aviso. Quem lembra
			// que o voo esta ligado e a barra de Ki descendo.
			// ================================================================================
			case "voo":
				if (ligado && _local != null) AudioDirector.EfeitoNoLugar(_local, Trilha.Decolagem, 0.8f);
				break;

			case "pouso":
				if (_local != null) AudioDirector.EfeitoNoLugar(_local, Trilha.Pouso, 0.8f);
				break;

			// ============================ O `Quake()` DO PLANETA MORRENDO ============================
			// `M.Quake()` (`Area_Death.dm:86, :100`) -- o chao inteiro sacudindo. Aqui e a camera, e
			// e a MESMA `Sacudir` da cinematica de transformacao: um segundo tremor proprio teria
			// duas curvas de queda pro mesmo fenomeno.
			//
			// A QUEDA E A LENTA (a da cinematica, 8/s) e nao a do soco (40/s): o tremor de um
			// planeta se partindo dura segundos, nao um solavanco seco. O `ms` que vem do servidor
			// e quanto o abalo deve durar, e a forca sai dele -- `forca = queda * duracao`.
			// ==================================================================================
			case "terremoto":
			{
				float dura = Mathf.Clamp((float)ms / 1000f, 0.2f, 3f);
				Sacudir(dura * Jandirus.Core.Forms.Cinematicas.QuedaDoTremor, 1f,
						Jandirus.Core.Forms.Cinematicas.QuedaDoTremor,
						Jandirus.Core.Forms.Cinematicas.CadenciaDoTremor);
				break;
			}

			// A AURA DO POWER-UP: essa sim pede controle de ki de verdade
			// (`canPower && stamina > 1`, o gate do Meditate.dm:181).
			case "aura_carga":
				_auraDaCarga = ligado;
				AplicarChamaDaCargaLocal();
				break;

			// PASSOU DOS 110% DE KI. Independente da tecla: quem esta sobrecarregado continua
			// aceso depois de soltar o C, e so apaga quando o Ki volta pro lugar.
			//
			// ENTRA PELO MESMO FUNIL DO CORPO ALHEIO (`MarcarSobrecarga`), e nao num campo proprio:
			// este canal e o meu Ki, o bit `EntityState.Sobrecarregado` e o Ki dos outros, e os dois
			// dizem A MESMA COISA. Enquanto eram dois estados separados o contorno tinha duas regras
			// (Ki no meu corpo, FORMA no dos outros) -- e era a errada que os outros viam.
			case "aura_ki":
				MarcarSobrecarga(GameClient.Instance?.LocalId ?? 0, ligado);
				break;

			// ============================ A GOTA: A TELA ONDULA E SO ENTAO SE VIAJA ============================
			// A entrada no transe e a volta por VITORIA sobre o reflexo. Ver `GotaNaTela`.
			//
			// A DURACAO VEM NO PACOTE e nao de uma constante daqui, e essa e a linha que garante o
			// pedido: quem segura a viagem e o SERVIDOR (`GameServer.ComecarAOnda`), pelo mesmo
			// `DimensaoMental.MsDaOnda` que ele poe neste `ms`. Um numero local aqui poderia ficar mais
			// curto que o do servidor, e ai o jogador veria o fim da onda com o mundo velho ainda no
			// lugar -- ou mais longo, e veria o DESTINO ondulando, que e o defeito irmao que o dono
			// acabou de relatar.
			//
			// `ms == 0` E O CORTE, e ele chega do mesmo canal: viagem cancelada, onda morre. Nao ha bit
			// pra apagar em lugar nenhum -- ver o cabecalho de `GotaNaTela`.
			// ================================================================================================
			case "ondulacao":
				if (_gota == null && ligado)
				{
					_gota = new GotaNaTela { Name = "GotaNaTela" };
					AddChild(_gota);
				}
				if (ligado) _gota?.Cair(Math.Max(0.1, ms / 1000.0));
				else _gota?.Parar();
				break;

			// ============================ A EXPLOSAO QUE NINGUEM DESENHAVA ============================
			// Este `case` e o conserto de um canal ORFAO -- exatamente a familia que o cabecalho deste
			// metodo nomeia, e que ele mesmo ja tinha consertado pra quatro outros nomes.
			// `MandarEfeito(pl, "explosao_final", ms)` era mandado de QUATRO lugares do servidor:
			//
			//   * `GameServer.Destruicao` -- no tremor dos cinco minutos E no commit (a mega explosao);
			//   * `GameServer.Disciplinas` (duas vezes) -- a Aura da Destruicao;
			//   * `GameServer.Tecnicas.G3` -- a **Final Explosion**, o suicidio do jogo.
			//
			// Nenhum deles desenhava nada. O `switch` nao tem `default`, entao os quatro chegavam pela
			// rede e caiam no chao em silencio perfeito -- inclusive a tecnica que MATA UM PLANETA.
			// Ligar o desenho aqui conserta os quatro de uma vez, que e a razao de ser um `case` deste
			// canal e nao um efeito proprio da destruicao.
			//
			// ============================ E O DESENHO E O MESMO DO ESPACO ============================
			// O quad usa `EstouroDePlaneta.gdshader`, o MESMO que o planeta visto de orbita usa quando
			// morre. Um efeito escrito so pro chao seria um segundo jeito de dizer "estourou", e as
			// duas versoes divergiriam na primeira vez que alguem afinasse uma delas.
			//
			// A ESCALA SAI DO `ms`, e e ele que separa os quatro emissores: 300-800 ms viram um estouro
			// de 225-400 px (uma explosao PERTO, que e o `spawnExplosion(..., raio 5)` do tremor), e os
			// 2200 ms do commit viram 890 px -- o mundo inteiro se abrindo debaixo dos pes. Nenhum
			// numero novo por emissor: quem decide o tamanho e quem ja decidia a duracao.
			// =====================================================================================
			case "explosao_final":
				if (ligado && _local != null) EstouroNoMundo(_local.GlobalPosition, Math.Abs(ms));
				break;

			// O SERVIDOR DERRUBOU O TREINO OU A MEDITACAO: quem responde e o corpo (`LocalPlayer.OnAtividadeCaiu`,
			// pela mesma `EfeitoCaiu`). Aqui nao ha o que desenhar -- o `case` existe pra o id nao cair no "sem
			// desenho" logo abaixo, que e divida e este nao e.
			case Jandirus.Core.Stats.TreinoEMeditacao.EfeitoDeQueCaiu:
				break;

			// ============================ O ID SEM DESENHO NAO PODE SER MUDO ============================
			// O canal aceita qualquer id, e o que nao tinha `case` aqui caia no chao em silencio perfeito
			// -- foi assim que a Final Explosion ficou meses sem estouro (o `case` logo acima). Hoje os
			// ids do lote G11 (`expand`, `majin`, `kaikai`, `devilbringer`, `transmissao`, `timefreeze`,
			// `dando_poder`, `zanzoken`, `carga_final`, `paralisia`, `invisivel`) chegam, entram em
			// `GameClient.EfeitosAtivos` e NAO sao desenhados -- divida NOMEADA em `PROXIMOS-SISTEMAS.md`,
			// secao 6 ("efeitos que chegam sem desenho"). Ate alguem desenha-los, cada id novo e dito UMA
			// vez no console: o silencio e o que se proibe aqui, nao a falta de arte.
			// ==========================================================================================
			default:
				if (_efeitosSemDesenho.Add(efeito))
					GD.Print($"[efeito] '{efeito}' chegou ({ms} ms) e este cliente nao o desenha -- divida nomeada em PROXIMOS-SISTEMAS.md");
				break;
		}
	}

	/// <summary>Os ids de efeito que ja chegaram sem `case` -- pra dizer cada um UMA vez. Ver o `default` acima.</summary>
	private readonly HashSet<string> _efeitosSemDesenho = new(StringComparer.Ordinal);

	/// <summary>
	/// UM ESTOURO ANCORADO NO MUNDO -- o quad do <c>EstouroDePlaneta.gdshader</c>, mais o tremor e o som.
	///
	/// ANCORADO NO LUGAR E NAO NA TELA, pela regra que o `Transformacao.Clarao` ja documentou: um
	/// clarao de tela cheia teria como modo de falha *"a tela de alguem no espaco ficando branca por
	/// causa de um SSJ3 num planeta qualquer"*. No mundo, quem esta longe ve pequeno e quem esta em
	/// cima toma a tela -- sem uma regra de distancia escrita em lugar nenhum.
	///
	/// A SEMENTE SAI DO LUGAR e do relogio: dois estouros seguidos no mesmo ponto com os mesmos raios
	/// e os mesmos estilhacos denunciariam o efeito como desenho gerado. Mesma regra da semente por
	/// corpo dos ferimentos procedurais.
	/// </summary>
	private void EstouroNoMundo(Vector2 onde, long ms)
	{
		double dura = Mathf.Clamp((float)ms / 1000f, 0.25f, 3f);
		float raio = Mathf.Clamp(120f + (float)ms * 0.35f, 150f, 1100f);

		var mat = new ShaderMaterial
		{
			Shader = ResourceLoader.Load<Shader>("res://Assets/Shaders/EstouroDePlaneta.gdshader"),
		};
		mat.SetShaderParameter("t", 0f);
		mat.SetShaderParameter("semente", Mathf.Abs(onde.X * 0.017f + onde.Y * 0.031f) % 997f * 0.37f);

		float lado = raio * 2f;
		var quad = new ColorRect
		{
			Name = "Estouro",
			Size = new Vector2(lado, lado),
			Position = onde - new Vector2(raio, raio),
			Color = Colors.White,
			Material = mat,
			// NA FRENTE DOS CORPOS: e uma explosao, ela tapa quem esta dentro dela.
			ZIndex = 40,
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		_atores.AddChild(quad);

		Tween t = quad.CreateTween();
		t.TweenMethod(Callable.From<float>(v => mat.SetShaderParameter("t", v)), 0f, 1f, dura);
		t.TweenCallback(Callable.From(quad.QueueFree));

		// O TREMOR PELA PORTA DE SEMPRE (a `Sacudir` da cinematica), e nao por uma curva propria --
		// mesma razao do `case "terremoto"` logo acima.
		Sacudir((float)dura * Jandirus.Core.Forms.Cinematicas.QuedaDoTremor, 1f,
				Jandirus.Core.Forms.Cinematicas.QuedaDoTremor,
				Jandirus.Core.Forms.Cinematicas.CadenciaDoTremor);

		if (_local != null) AudioDirector.EfeitoNoLugar(_local, Trilha.Explosao, 0.9f, raio * 2f);
	}

	/// <summary>
	/// A ONDULACAO DE TELA CHEIA. Nasce na primeira gota e fica quieta depois -- o mesmo desenho
	/// preguicoso da <see cref="_nevoa"/>, e pelo mesmo motivo: quem nunca medita profundamente nao
	/// paga um `ColorRect` de tela cheia na arvore.
	/// </summary>
	private GotaNaTela? _gota;

	/// <summary>Que fase da gota esta na tela AGORA (0 = impacto, 1 = acabou). So pras bancadas.</summary>
	public float GotaDeTeste => _gota?.FaseNaTela ?? 0f;

	/// <summary>A tela esta ondulando? So pras bancadas.</summary>
	public bool OndulandoDeTeste => _gota?.Ondulando ?? false;

	/// <summary>O relato do golpe chegou com investida: o `AoPiscar` do mesmo gesto nao toca som.</summary>
	private bool _investiuAgora;

	/// <summary>
	/// UM CORPO SALTOU. `de` e a posicao de ONDE ele saiu, que veio no pacote justamente porque
	/// quando ele chega o corpo ja esta no destino.
	///
	/// ============================ SAO DUAS CAMADAS, E SO UMA DELAS E TECNICA ============================
	/// O dono: *"npcs quando usam DASH n ficam com o EFEITO DE BLUR igual os jogadores"*.
	///
	///   * O **BORRAO** e do DESLOCAMENTO. Todo corpo que salta ganha, sem skill e sem `if` de tipo --
	///     e o corpo ter passado por ali. Era ele que faltava no NPC, e faltava porque o unico borrao
	///     que existia era o de CORRER, ligado pelo bit `Correndo` que o cerebro so pede na fuga.
	///   * A **MIRAGEM** (o vulto parado) e a Afterimage, e so vem quando `vulto` esta ligado.
	///
	/// **NAO HA RAMO DE NPC AQUI, E ISSO E O CONSERTO.** `Corpo(quem)` devolve o corpo local, o remoto
	/// de outro jogador e o de um NPC pela mesma linha; o corpo POSSUIDO (a fera do Oozaru, a furia
	/// lendaria) e um desses tres, nunca um quarto. Quem separa os casos aqui e a POSICAO DE PARTIDA,
	/// nao o tipo de quem saltou -- e essa separacao ja existia por causa do relogio, nao do dono.
	/// ================================================================================================
	/// </summary>
	internal bool SaltoEmCubos(int quem, Vec2 de, Vec2 ate)
	{
		if (Corpo(quem) is not { } corpo || !CubosDoDemonio.Elegivel(corpo)) return false;
		var origem = new Vector2(de.X, de.Y);
		if (GameClient.Instance?.LocalId == quem && _local != null) origem = _local.OrigemDoSalto(origem);
		if (!CubosDoDemonio.Iniciar(corpo, origem, new Vector2(ate.X, ate.Y), esquiva: false)) return false;
		AudioDirector.EfeitoNoLugar(corpo, Trilha.Teleporte, 0.7f);
		_investiuAgora = false;
		return true;
	}

	// (2026-12-16, o pedido 406) Na esquiva a recomposicao e no proprio corpo. Os rotulos continuam independentes.
	internal bool EsquivarEmCubos(Node2D corpo) =>
		CubosDoDemonio.Iniciar(corpo, corpo.GlobalPosition, corpo.GlobalPosition, esquiva: true);

	private void AoPiscar(int quem, Vec2 de, bool vulto, bool longa)
	{
		Node2D? corpo = Corpo(quem);
		if (corpo == null) return;

		// ============================ A ORIGEM DO CORPO LOCAL E A QUE ELE GUARDOU ============================
		// Pro corpo LOCAL, quem sabe de onde ele saiu e o proprio cliente -- ele guardou a posicao no
		// instante do gesto. A posicao que vem no pacote e do SERVIDOR: esta atrasada e chega por outro
		// canal, sem ordem garantida com a correcao que move o corpo. Ver `LocalPlayer.DeixarVulto`.
		//
		// O BORRAO HERDA A MESMA ESCOLHA, e nao por simetria decorativa: ele desenha o TRAJETO, entao
		// uma origem atrasada faria o rastro do proprio jogador comecar alguns pixels atras de onde ele
		// estava -- o mesmo defeito que a miragem ja teve, num efeito que ocupa a linha inteira em vez
		// de um ponto.
		// ==================================================================================================
		var origem = new Vector2(de.X, de.Y);
		if (GameClient.Instance?.LocalId == quem && _local != null)
		{
			// A ORIGEM DO PACOTE VAI JUNTO e nao e redundante: o corpo local so usa a que ELE guardou
			// pro salto que ELE pediu (o soco, a piscada). Um corpo POSSUIDO (Oozaru, furia lendaria)
			// nao guardou nada, e o salto de tecnica -- as miragens da Zanzoken Afterimage, os saltos
			// do Rush -- nao veio de gesto nenhum que guarde. Ver `LocalPlayer.OrigemDoSalto`.
			//
			// UMA PERGUNTA POR SALTO, e a resposta serve aos dois: a marca do gesto vale pra um salto
			// so, e perguntar duas vezes daria ao borrao a marca e ao vulto a origem do pacote.
			Vector2 deOnde = _local.OrigemDoSalto(origem);
			_local.BorrarArranque(deOnde);
			if (vulto) _local.DeixarVulto(deOnde, longa);
		}
		else
		{
			if (corpo.GetNodeOrNull<RastroDeCorrida>("Rastro") is { } rastro) rastro.Arranque(origem);
			if (vulto) Zanzoken.Deixar(_atores, corpo, origem, longa: longa);
		}

		// O SOM DE TELEPORTE SO NO TELEPORTE. Desde que o dash passou a anunciar pelo mesmo pacote,
		// um shift+espaco de quem tem Afterimage tocava DOIS sons -- o rasgo da investida (por
		// `h.Investiu`) e este. Sao gestos diferentes: investir e correr pra cima do outro, piscar e
		// sumir de um lugar e aparecer noutro.
		//
		// E AGORA HA UM TERCEIRO CASO: o arranque de quem NAO tem Afterimage, que passou a anunciar
		// por aqui so pra ganhar o borrao. Esse nao e teleporte nenhum -- o `vulto` e o que separa
		// "sumi daqui e apareci ali" de "atravessei o vao correndo", e so o primeiro tem som.
		if (vulto && !_investiuAgora) AudioDirector.EfeitoNoLugar(corpo, Trilha.Teleporte, 0.7f);
		_investiuAgora = false;
	}

	/// <summary>
	/// O BAQUE INVISIVEL DO ZANZO CLASH: os dois corpos se cruzaram AQUI.
	///
	/// ============================ POR QUE E SO ISTO QUE SE VE ============================
	/// Os dois estao invisiveis, e o dono foi explicito sobre os teleportes: "esses teleporte n sao
	/// zanzoken entao n tem after image". Entao nao ha corpo nem vulto pra desenhar -- o que a
	/// vista pega e o ESTRAGO, e e o estrago que faz o encontro parecer rapido demais pra ser
	/// visto, em vez de dois bonecos piscando pela tela.
	/// ====================================================================================
	///
	/// Reusa o vocabulario de impacto que ja existe (faisca, anel, poeira, tremor, som), sem
	/// inventar um efeito proprio: um encontro de dois lutadores tem que soar como os golpes que o
	/// jogo ja da, so que sem quem os deu.
	/// </summary>
	// =====================================================================
	// OS ATAQUES DE KI
	// =====================================================================
	/// <summary>
	/// NASCEU UM TIRO. A COR SAI DO DONO -- ela nao viaja no pacote, porque o cliente ja recebeu a
	/// aura de cada um pelo `PeerLook` e ja a usa na chama e na carga. Mandar a cor junto criaria a
	/// segunda resposta pra "de que cor e o ki deste sujeito" (ver o cabecalho de `Client/Aura.cs`).
	/// </summary>
	private void AoNascerTiro(NascimentoDeProjetil n)
	{
		if (_tiros.ContainsKey(n.Id)) return;

		var p = new Vector2(n.Pos.X, n.Pos.Y);
		var no = new ProjetilDesenhado
		{
			Name = $"Tiro{n.Id}",
			Tipo = (Jandirus.Core.Combat.TipoDeProjetil)n.Tipo,
			// (2026-10-19) o raio do Shattering the Limit e VERMELHO -- a cor (a da luz e do estouro) e os tons do desenho, que trocam os da
			// arte (`ProjetilDesenhado.DoLimite`). Ver `NascimentoDeProjetil.DoLimite`.
			Cor = n.DoLimite ? CorDoLimite : CorDoKiDe(n.Dono),
			DoLimite = n.DoLimite,
			// O RAIO SAI DA MAO DE QUEM ATIROU: e pelo dono que o desenho acha a mao (`ProjetilDesenhado.AMao`).
			Dono = n.Dono,
			Position = p,
			// A ALTURA SO LEVANTA O DESENHO -- a `Position` continua sendo a do servidor, que e o que
			// a agua, o Y-sort e o efeito de morte leem. E a mesma disciplina do corpo, que deixa o
			// node no chao e sobe os FILHOS (`SubirComOVoo`). Ver `ProjetilDesenhado.Altitude`.
			Altitude = n.Altitude,
		};

		// A ARTE VEM DO PACOTE DE NASCIMENTO e e resolvida UMA VEZ. A `Cor` e o `Tipo` tem que estar
		// escritos ANTES: e deles que saem as tres cores e o shader dentro do `Vestir` -- ver la.
		no.Vestir((Jandirus.Core.Combat.ArteDeKi)n.Arte, n.Escala);
		// A LAMINA DE AR DO KIAI nasce invisivel (`Kiai.dm:40`) e so aparece pra quem enxerga o
		// invisivel -- decidido AQUI, por quem olha, porque o pacote e um so pra zona inteira.
		no.Invisivel = n.Invisivel;
		no.MostrarPara(VejoOInvisivel());
		// (v0.3.1) A BOLA QUE NASCE NA MAO (a Genkidama se formando) comeca parada nela: o snapshot e quem diz quando ela sai.
		no.Inerte = n.NaMao;
		no.Mirar(p, p);
		_atores.AddChild(no);
		_tiros[n.Id] = no;

		// ============================ O SOM E O DO DM, POR TECNICA (dono, 2026-10-13) ============================
		// *"o som ao soltar ataques de ki ta errado (veja no DM qual era o som) e tb tem o som do ataque andando em
		// si q tb tem no DM"*. Aqui tocava o baque de SOCO (`Trilha.Acerto(1)`), pra qualquer tiro. O arquivo certo
		// vem no pacote (`SomDeKi`, decidido no servidor pela tecnica) e sai de dois lugares:
		//   * o do RAIO fica preso NA CABECA dele e anda com ela -- e o "som do ataque andando": `kamehameha_fire`
		//     dura o voo inteiro e acaba com o raio (filho do node, recolhido junto);
		//   * o estalo da BOLA fica em QUEM ATIROU: preso na bola, um tiro que acerta a meio tile cortaria o som no
		//     primeiro decimo de segundo.
		// O SOM NAO SAI DA CAMERA: ouvir de onde veio e metade da leitura de uma luta a distancia.
		// ======================================================================================================
		var som = (Jandirus.Core.Combat.SomDeKi)n.Som;
		// (v0.3.1) A BOLA QUE NASCE NA MAO AINDA NAO SAIU: o som da saida espera ela sair (`AoMoverTiros`), e o corpo nao faz o
		// gesto de tiro -- o dono, 2026-10-16: *"sempre q a genkidama aumenta o personagem faz animaçao de soco oq n deveria
		// ser"* (cada pulso dela renasce a bola, e cada nascimento recomecava a pose).
		if (n.NaMao) { no.SomDaSaida = som; return; }
		TocarASaida(no, som);

		// A POSE DE TIRO RECOMECA DO PRIMEIRO QUADRO (o `flick`), encaixada no tempo que o servidor a segura. So a
		// bola: quem solta um raio ja esta na pose pelo canal, e reiniciar ali cortaria o desenho no meio.
		if (no.Tipo != Jandirus.Core.Combat.TipoDeProjetil.Beam && !n.Invisivel)
			VisualDe(n.Dono)?.RestartState("blast", 0.3);
	}

	/// <summary>
	/// O SOM COM QUE UM TIRO SAI -- no nascimento de todo tiro, e no instante em que a bola que nasceu na mao SAI dela
	/// (`AoMoverTiros`). Qual arquivo e de onde ele toca: o bloco "O SOM E O DO DM, POR TECNICA" do `AoNascerTiro`.
	/// </summary>
	private void TocarASaida(ProjetilDesenhado no, Jandirus.Core.Combat.SomDeKi som)
	{
		string arquivo = Trilha.DoKi(som);
		if (arquivo.Length == 0) return;
		bool anda = Jandirus.Core.Combat.SonsDeKi.AndaComOAtaque(som);
		Node2D fonte = anda ? no : Corpo(no.Dono) ?? no;
		AudioDirector.EfeitoNoLugar(fonte, arquivo, anda ? 0.7f : 0.6f, anda ? 720f : 480f);
	}

	/// <summary>
	/// ACABOU. O MOTIVO ESCOLHE O EFEITO, e por isso ele viaja: um tiro que estoura numa cara, um
	/// que lasca numa parede e um que simplesmente se apaga no ar sao tres coisas diferentes, e sem
	/// o motivo o cliente teria que adivinhar pela ultima posicao -- que e o tipo de deducao que ja
	/// errou neste projeto (ver o rastro de corrida no `EntityState`).
	/// </summary>
	private void AoMorrerTiro(int id, byte fim, Vec2 onde)
	{
		var ponto = new Vector2(onde.X, onde.Y);

		// (v0.3.1) A BOLA NASCIDA NA MAO QUE MORRE DE VERDADE SAIU DELA, mesmo sem o snapshot ter dito: a Genkidama lancada contra
		// um muro estoura no tique do lancamento, e o tiro morto nao viaja no snapshot (`GameServer.TirosDaZona`). O som da saida
		// que ela guardava toca, e a energia que chega para. O renascer de cada pulso a mata com `Nenhum`, calado: esse nao e saida.
		if (_tiros.TryGetValue(id, out ProjetilDesenhado? naMao) && naMao.Inerte
			&& (Jandirus.Core.Combat.FimDeProjetil)fim != Jandirus.Core.Combat.FimDeProjetil.Nenhum)
		{
			if (naMao.SomDaSaida != Jandirus.Core.Combat.SomDeKi.Nenhum) TocarASaida(naMao, naMao.SomDaSaida);
			naMao.SomDaSaida = Jandirus.Core.Combat.SomDeKi.Nenhum;
			naMao.Inerte = false;
		}

		// ============================ A BOLA CHEGA ANTES DE ESTOURAR (2026-10-08) ============================
		// O ponto que vem aqui e o do SERVIDOR, e o node desenhado ainda esta atras dele: pelo atraso do
		// `Lerp` MAIS o ultimo tique inteiro, porque o tiro morto nem viaja no snapshot do tique em que morre.
		// Recolhida na chegada do pacote, a bola comum sumia um tile antes de onde o estouro nascia (medido na
		// `--diagraio`, cena F: 31,6 px). Entao ela voa o ultimo trecho (`ProjetilDesenhado.VoarAteOFim`) e so
		// e recolhida quando chega -- o `TickDosTirosNoFim` solta o efeito no MESMO ponto de sempre.
		//
		// SO A BOLA E O TELEGUIADO. O raio morre de outro jeito (a cabeca PARA e o rastro e engolido antes de
		// o pacote sair), e raio morto desenhado a mais ja foi defeito: o que perde a disputa ficava no encontro
		// com a cabeca do vencedor passando por cima dele (ver `GameServer.TirosDaZona`).
		//
		// E O RAIO QUE ESTOUROU NUM CORPO, que acaba como bola (o Death Beam; `Projetil.EstouraComoBola`). Ele some
		// NO TIQUE do impacto, sem esvaziar, e a 66 tiles por segundo a cabeca desenhada ainda esta a tiles do alvo
		// quando o pacote chega: recolhido ali, o fio pararia no meio do caminho e o estouro nasceria longe da ponta
		// dele. Quem o separa dos outros raios e o motivo: um raio comum nunca morre de `Acertou` (ele fica plantado
		// em quem acerta) -- a nao ser no EMPATE de uma disputa (`GameServer.Empatar`), e la a cabeca ja esta parada
		// no ponto do encontro: voar ate ele nao anda nada.
		//
		// O RELATO DO GOLPE NAO ESPERA, e fica dito: o clarao e a faisca em quem apanha saem do `AoGolpe`, na
		// chegada do pacote DELE -- o mesmo tique da morte. Com a bola voando o ultimo trecho, eles passam a vir
		// 1 / Suavizacao (45 ms) ANTES do estouro. Amarrar um ao outro pede saber de QUAL tiro e cada relato, e
		// o relato nao leva o id do tiro.
		// ======================================================================================================
		if (!ProjetilDesenhado.AnuncioSemEsperaDeTeste
			&& _tiros.TryGetValue(id, out ProjetilDesenhado? voando)
			&& (voando.Tipo != Jandirus.Core.Combat.TipoDeProjetil.Beam
				|| (Jandirus.Core.Combat.FimDeProjetil)fim == Jandirus.Core.Combat.FimDeProjetil.Acertou))
		{
			voando.VoarAteOFim(ponto);
			if (!voando.ChegouAoFim) { _tirosNoFim.Add((id, fim, ponto)); return; }
		}

		RecolherTiro(id, fim, ponto);
	}

	/// <summary>
	/// AS BOLAS QUE O SERVIDOR JA DEU POR ACABADAS e que ainda voam o ultimo trecho na tela: o id, o motivo e o
	/// ponto da morte, guardados ate o node chegar la. Ver <see cref="AoMorrerTiro"/>.
	///
	/// O NODE CONTINUA NO <see cref="_tiros"/> ENQUANTO ISSO, de proposito: ele ainda esta DESENHADO, e quem
	/// pergunta pelos tiros na tela (a onda da agua, as bancadas) tem que continuar achando.
	/// </summary>
	private readonly List<(int Id, byte Fim, Vector2 Onde)> _tirosNoFim = [];

	/// <summary>RECOLHE AS BOLAS QUE CHEGARAM ao ponto em que acabaram, na ordem em que morreram.</summary>
	private void TickDosTirosNoFim()
	{
		for (int i = 0; i < _tirosNoFim.Count;)
		{
			(int id, byte fim, Vector2 onde) = _tirosNoFim[i];
			// SEM NODE NAO HA O QUE ESPERAR (uma bancada o tirou da zona): o efeito sai agora.
			if (_tiros.TryGetValue(id, out ProjetilDesenhado? no) && !no.ChegouAoFim) { i++; continue; }

			_tirosNoFim.RemoveAt(i);
			RecolherTiro(id, fim, onde);
		}
	}

	/// <summary>
	/// TIRA O NODE DA TELA E SOLTA O EFEITO DA MORTE, no ponto que o servidor mandou. O raio passa por aqui na
	/// chegada do pacote; a bola, na chegada do DESENHO (<see cref="AoMorrerTiro"/>).
	/// </summary>
	private void RecolherTiro(int id, byte fim, Vector2 onde)
	{
		Color cor = Aura.CorDoKiCru;
		float altitude = 0f;
		// O ESTOURO E DO TAMANHO E DA COR DO QUE ESTOUROU -- lidos do node ANTES de ele ser recolhido. Sem
		// node (o tiro morreu antes de este cliente ve-lo nascer) vale um tiro comum: 12 px, ki cru.
		float raioDoEstouro = 12f;
		Color corDoEstouro = Aura.CorDoKiCru;
		if (_tiros.Remove(id, out ProjetilDesenhado? no))
		{
			cor = no.Cor;
			altitude = no.Altitude;
			raioDoEstouro = no.RaioDoEstouro;
			corDoEstouro = no.CorDoManto;
			no.QueueFree();
		}
		SoltarChoqueDe(id);

		// NA ALTURA EM QUE O TIRO ERA DESENHADO (2026-09-23): o `onde` vem no chao, e o tiro de quem voa e
		// desenhado subido (`ProjetilDesenhado.SubidaNaTela`) -- o estouro saia no chao, debaixo dele.
		var p = new Vector2(onde.X, onde.Y - altitude * Voo.EscalaNaTela);
		switch ((Jandirus.Core.Combat.FimDeProjetil)fim)
		{
			// ============================ O ESTOURO DEIXOU DE SER A FAISCA DE SOCO (2026-10-07) ============================
			// Aqui estava `CombatFx.Impacto(p, 1.3f)` -- a folha `attackspark`, num tamanho so, fosse um tiro de
			// dedo ou uma Genkidama. Com os ataques desenhados por shader no tamanho de verdade, quem estoura e
			// o `EstouroDeKi`, do tamanho e da cor do que acertou. O anel e a poeira continuam os de sempre.
			// ==================================================================================================================
			case Jandirus.Core.Combat.FimDeProjetil.Acertou:
				EstouroDeKi.Soltar(_atores, p, raioDoEstouro, corDoEstouro);
				CombatFx.Onda(_atores, p, Mathf.Max(84f, raioDoEstouro * 2.4f), cor, 0.26);
				PoeiraDeEstrago.Soltar(_atores, p);
				break;

			// ============================ A BOLA QUE ESTOUROU SEM ACERTAR NINGUEM (dono, 2026-10-13) ============================
			// *"quando uma esfera de ki se afasta muito ela so some e n explode"*. O mesmo estouro de um acerto, do
			// tamanho do tiro, com o estalo de explosao do DM (`scouterexplode.ogg`, `explosions.dm:158`) -- o acerto
			// num corpo nao precisa dele: la quem soa e o relato do golpe. A cratera pequena vem do servidor.
			// =====================================================================================================================
			case Jandirus.Core.Combat.FimDeProjetil.Estourou:
				EstouroDeKi.Soltar(_atores, p, raioDoEstouro, corDoEstouro);
				CombatFx.Onda(_atores, p, Mathf.Max(84f, raioDoEstouro * 2.4f), cor, 0.26);
				if (!Jandirus.Core.World.Espaco.EhEspaco(_zonaDoAtual)) PoeiraDeEstrago.Soltar(_atores, p);
				SomNoPonto(p, Trilha.EstaloDeKi, 0.45f);
				break;

			// NA PAREDE o tiro se gasta: o mesmo estouro, a dois tercos do tamanho.
			case Jandirus.Core.Combat.FimDeProjetil.Cenario:
				EstouroDeKi.Soltar(_atores, p, raioDoEstouro * 0.68f, corDoEstouro);
				PoeiraDeEstrago.Soltar(_atores, p);
				SomNoPonto(p, Trilha.EstaloDeKi, 0.4f);
				break;

			// ============================ O TIRO QUE ENCOSTOU NUM PLANETA ============================
			// Mesma regra do `Cenario` (o tiro acabou ali), OUTRA escala. Um disco de planeta tem 220
			// a 440 px de diametro; o estouro de 0,9 do muro se perde em cima dele e o jogador que
			// bombardeia um mundo nao ve a tela responder.
			//
			// AS PECAS SAO AS QUE JA EXISTEM, e nao um efeito proprio: o estouro do tiro (quase o dobro do
			// de um acerto comum) e a `Onda` do anel de choque, que e procedural justamente pra escalar de
			// 32 a 512 px sem serrilhar (`CombatFx`). Duas ondas em cadencia diferente pra o clarao ter
			// frente e cauda -- e a mesma receita do estouro do embate de feixes.
			//
			// **SEM POEIRA**: `PoeiraDeEstrago` desenha cascalho e nuvem de chao quebrado, e o dono ja
			// reprovou por escrito esse efeito quando ele aparecia onde nao havia chao ("uns quadrados
			// marrons caindo ... TIRE esse efeito"). No vacuo, sobre um planeta a milhares de
			// quilometros, ele seria exatamente aquilo.
			// ====================================================================================
			case Jandirus.Core.Combat.FimDeProjetil.Mundo:
				EstouroDeKi.Soltar(_atores, p, raioDoEstouro * 1.85f, corDoEstouro);
				CombatFx.Onda(_atores, p, 150, cor, 0.34);
				CombatFx.Onda(_atores, p, 260, cor, 0.55);
				break;

			case Jandirus.Core.Combat.FimDeProjetil.Defletido:
				CombatFx.Onda(_atores, p, 60, cor, 0.2);
				break;

			// ============================ O ESTOURO DO FIM DO ALCANCE (dono, 2026-10-12) ============================
			// *"todo ataque de ki como esfera grande e beam explodem ao chegarem na distancia Maxima"*. E o fim do
			// ataque inteiro, e por isso e maior que o estouro de um acerto: o clarao do tiro em dobro e duas ondas
			// em cadencia diferente (a receita do `Mundo`, logo acima). A cratera grande vem do servidor, como
			// decalque. A poeira so onde ha chao -- no vacuo ela ja foi reprovada pelo dono.
			// =========================================================================================================
			case Jandirus.Core.Combat.FimDeProjetil.Explodiu:
				EstouroDeKi.Soltar(_atores, p, raioDoEstouro * 2.2f, corDoEstouro);
				CombatFx.Onda(_atores, p, Mathf.Max(130f, raioDoEstouro * 4f), cor, 0.34);
				CombatFx.Onda(_atores, p, Mathf.Max(230f, raioDoEstouro * 7f), cor, 0.55);
				if (!Jandirus.Core.World.Espaco.EhEspaco(_zonaDoAtual)) PoeiraDeEstrago.Soltar(_atores, p);
				// (2026-10-13) E A EXPLOSAO SE OUVE, de longe: `kiplosion.wav`, o estrondo de ki do DM (`Ki Attacks.dm:20`).
				SomNoPonto(p, Trilha.ExplosaoDeKi, 0.95f, 1100f);
				break;

			// APAGOU e CESSOU nao estouram: e o que nunca chegou a ser um ataque (o alvo de treino, a lamina que
			// ninguem ve) e o raio que a mao soltou no ar, sem ninguem na ponta.
			default:
				break;
		}
	}

	/// <summary>
	/// UM SOM NUM PONTO DO MUNDO, sem corpo nenhum pra carrega-lo: o estouro acontece onde o tiro acabou, e o tiro
	/// ja foi recolhido. O ponto e um node proprio, que some quando o som acaba.
	/// </summary>
	private void SomNoPonto(Vector2 onde, string caminho, float volume, float alcance = 480f)
	{
		var ponto = new Node2D { Name = "SomDeEstouro", Position = onde };
		_atores.AddChild(ponto);
		AudioDirector.EfeitoNoLugar(ponto, caminho, volume, alcance);
		// O PONTO VAI EMBORA COM O SOM: o player e filho dele e se solta ao acabar. (Arquivo ausente = sem filho.)
		if (ponto.GetChildCount() > 0 && ponto.GetChild(0) is AudioStreamPlayer2D tocando) tocando.Finished += ponto.QueueFree;
		else ponto.QueueFree();
	}

	/// <summary>
	/// ONDE OS TIROS ESTAO AGORA -- a lista inteira, por snapshot.
	///
	/// QUEM NAO ESTA NA LISTA NAO MORRE AQUI. A morte vem pelo canal confiavel (com o motivo, que e
	/// o que escolhe o efeito); sumir da lista so quer dizer "este pacote nao o trouxe", e pacote de
	/// snapshot se perde por design. Apagar por ausencia faria todo tiro piscar em rede ruim.
	/// </summary>
	/// <summary>
	/// UM RAIO FOI CORTADO (alguem encostou no tronco). Os dois pontos que chegam aqui NAO se
	/// interpolam: a cabeca nova do feixe de ca e a cauda do feixe de la sao onde o corte aconteceu, e
	/// deslizar ate la seria desenhar um corte que demora um quarto de segundo pra existir.
	/// </summary>
	private void AoCortarTiro(int id, Vec2 cabeca, int deLa, Vec2 caudaDeLa)
	{
		if (_tiros.TryGetValue(id, out ProjetilDesenhado? deCa)) deCa.Cravar(new Vector2(cabeca.X, cabeca.Y), null);
		if (deLa != 0 && _tiros.TryGetValue(deLa, out ProjetilDesenhado? novo)) novo.Cravar(null, new Vector2(caudaDeLa.X, caudaDeLa.Y));
	}

	private void AoMoverTiros(IReadOnlyList<Jandirus.Net.ProjetilState> tiros)
	{
		foreach (Jandirus.Net.ProjetilState t in tiros)
			if (_tiros.TryGetValue(t.Id, out ProjetilDesenhado? no))
			{
				no.Mirar(new Vector2(t.Pos.X, t.Pos.Y), new Vector2(t.Cauda.X, t.Cauda.Y));
				no.Solto = t.Solto;
				no.ArrastaId = t.Arrasta;
				no.Prensado = t.Prensado;
				no.EscalaDoServidor = t.Escala;
				// (v0.3.1) A BOLA QUE NASCEU NA MAO SAIU DELA (o snapshot desligou o `Inerte`): e AGORA que ela sai, e o som da saida
				// que ela guardava toca -- a Genkidama lancada (`SpiritBomb.dm:173`).
				if (no.Inerte && !t.Inerte && no.SomDaSaida != Jandirus.Core.Combat.SomDeKi.Nenhum)
				{
					TocarASaida(no, no.SomDaSaida);
					no.SomDaSaida = Jandirus.Core.Combat.SomDeKi.Nenhum;
				}
				no.Inerte = t.Inerte;
			}
	}

	/// <summary>
	/// ONDE O NO DO CORPO `id` ESTA AGORA (sem a subida do voo: o tiro sobe pela propria altura). E a ancora da
	/// cabeca que leva alguem -- ver `ProjetilDesenhado.ArrastaId`.
	/// </summary>
	private Vector2? OndeEstaONo(int id) => Corpo(id)?.Position;

	/// <summary>
	/// BANCADA: poe (ou move) um tiro na zona pelos MESMOS dois caminhos do servidor -- o anuncio de
	/// nascimento e o snapshot.
	///
	/// Montar um `ProjetilDesenhado` na mao mediria o boneco da bancada. O que interessa e o node que
	/// o `S2C.Projetil` cria e que o `AoMoverTiros` alimenta, porque e ele que entra no
	/// `TickDaAguaDosTiros` e e dele que sai o rumo da onda.
	/// </summary>
	public void TiroDeTeste(int id, Vector2 cabeca, Vector2 cauda,
							Jandirus.Core.Combat.TipoDeProjetil tipo,
							Jandirus.Core.Combat.ArteDeKi arte = Jandirus.Core.Combat.ArteDeKi.Nenhuma,
							float escala = 1f, float altitude = 0f)
	{
		if (!_tiros.ContainsKey(id))
			AoNascerTiro(new Jandirus.Net.NascimentoDeProjetil(
				id, GameClient.Instance?.LocalId ?? 0, (byte)tipo, (ushort)arte, escala, altitude,
				new Vec2(cabeca.X, cabeca.Y), Invisivel: false));

		AoMoverTiros([new Jandirus.Net.ProjetilState
		{
			Id = id, Tipo = (byte)tipo,
			Pos = new Vec2(cabeca.X, cabeca.Y), Cauda = new Vec2(cauda.X, cauda.Y),
		}]);

		// A POSICAO DO NODE SO ANDA NO `_Process` (ele interpola), e a onda le `Position`. Sem esta
		// linha a bancada mediria a onda no lugar onde o tiro NASCEU, um quadro atras.
		if (_tiros.TryGetValue(id, out ProjetilDesenhado? no)) no.Position = cabeca;
	}

	/// <summary>BANCADA: tira o tiro forjado da zona.</summary>
	public void TirarTiroDeTeste(int id)
	{
		if (_tiros.Remove(id, out ProjetilDesenhado? no)) no.QueueFree();
	}

	/// <summary>
	/// BANCADA: OS TIROS QUE ESTAO DESENHADOS AGORA -- o que o node recebeu, e nao o que o servidor
	/// achou que mandou.
	///
	/// A `Arte` que sai daqui e a que o <see cref="AoNascerTiro"/> vestiu a partir do PACOTE DE
	/// NASCIMENTO, e a `Onde` e a `Position` do node depois da interpolacao do `_Process`. As duas
	/// coisas sao de proposito o lado do cliente: a bancada da variedade compara a foto com isto, e
	/// perguntar ao servidor "que arte eu mandei" fecharia o circulo sem atravessar o fio -- que e
	/// exatamente o buraco por onde os 35 atlas escritos e nunca importados passaram.
	/// </summary>
	public IEnumerable<(int Id, Jandirus.Core.Combat.ArteDeKi Arte,
						Jandirus.Core.Combat.TipoDeProjetil Tipo, Vector2 Onde, float Escala)>
		TirosDesenhados()
	{
		foreach ((int id, ProjetilDesenhado no) in _tiros)
			if (IsInstanceValid(no))
				yield return (id, no.Arte, no.Tipo, no.Position, no.Escala);
	}

	/// <summary>O NODE de um tiro desenhado, pelo id do servidor (nulo se nao ha). SO PRA BANCADA (`--diagv030`, GK).</summary>
	public ProjetilDesenhado? TiroDesenhadoDeTeste(int id) =>
		_tiros.TryGetValue(id, out ProjetilDesenhado? no) && IsInstanceValid(no) ? no : null;

	/// <summary>
	/// A COR DO TIRO DE UM CORPO DA ZONA -- o `blastR/G/B` do original, e **nao** a cor da chama.
	///
	/// ============================ ELA MUDOU DE FONTE, E O MOTIVO E MEDIDO ============================
	/// Este metodo lia `Aura.CorPessoal` -- a cor da CHAMA. Estava certo enquanto o tiro era um
	/// circulo pintado; deixou de estar no dia em que ele virou uma folha cinza com a cor SOMADA por
	/// cima, porque a `CorAura` deste port carrega um `200 +` que existe pra o shader da aura (que
	/// MULTIPLICA) e satura qualquer soma. Medido: com ela, todo canal de todo tiro estoura em 255 --
	/// o jogo inteiro atirando branco.
	///
	/// A fonte certa e a que o DM sempre teve: o SEGUNDO sorteio, `Appearance.CorKi`. Ver o
	/// cabecalho daquele campo -- ele explica por que sao duas perguntas e nao duas respostas.
	///
	/// E ELA SAI DO `_looks`, e nao de um mapa novo: `_looks` e a ficha visual de cada pessoa da
	/// zona, escrita pelo mesmo `PeerLook` que traz cabelo e roupa. Um `id -> cor do tiro` a parte
	/// seria um segundo registro pra envelhecer sozinho -- o argumento e literalmente o mesmo que o
	/// `VestirCorpoInteiro` ja usa pra a chama.
	/// ============================================================================================
	///
	/// Sem ficha (fora da zona, ou antes de o `PeerLook` chegar) vale o ki cru, o mesmo padrao de
	/// sempre.
	/// </summary>
	/// <remarks>
	/// PUBLICA desde 2026-09-15: a mesa de tecnicas (`TelaDeTecnicas`) le daqui a cor do PROPRIO jogador
	/// -- a previa e as miniaturas sao tingidas com ela, e e por aqui que a cor nova volta depois do
	/// `ca_cor` (o `PeerLook` reapresentado escreve o `_looks`). Uma segunda leitura da ficha na tela
	/// seria a "quarta resposta" que o `Aura.cs` inteiro existe pra evitar.
	/// </remarks>
	public Color CorDoKiDe(int id) =>
		_looks.TryGetValue(id, out var l) && l.Ap.CorKi is { } c
			? new Color(c.R / 255f, c.G / 255f, c.B / 255f)
			: Aura.CorDoKiCru;

	// (2026-12-20, o pedido 466) Copia da ultima ficha aceita. O hospedeiro de uma fusao nao edita o corpo combinado.
	internal (string Raca, string Genero, Jandirus.Core.Appearance.Appearance Ap)? MeuFrost466()
	{
		if (GameClient.Instance is not { Connected: true } cli || !Jandirus.Core.Races.FormasDeFrost.EhFrost(cli.Atributos.Raca)
			|| FusaoDaZona(cli.LocalId) != null || !_looks.TryGetValue(cli.LocalId, out var visto)
			|| !Jandirus.Core.Races.FormasDeFrost.EhFrost(visto.Raca) || _nomes.GetValueOrDefault(cli.LocalId) != cli.LocalName
			|| visto.Ap.FormasDeFrost.Count is not (3 or Jandirus.Core.Races.FormasDeFrost.Total)) return null;
		return (visto.Raca, visto.Genero, visto.Ap.Copiar());
	}

	// (2026-12-18, o pedido 448) Previa baseada na ultima aparencia aceita na zona, inclusive depois do parto. Editar uma copia.
	internal (string Raca, string Genero, Jandirus.Core.Appearance.Appearance Ap)? MeuBio448()
	{
		if (GameClient.Instance is not { } cli || !Jandirus.Core.Races.BioAndroids.EhBio(cli.Atributos.Raca)
			|| FusaoDaZona(cli.LocalId) != null || !_looks.TryGetValue(cli.LocalId, out var visto)
			|| !Jandirus.Core.Races.BioAndroids.EhBio(visto.Raca) || _nomes.GetValueOrDefault(cli.LocalId) != cli.LocalName) return null;
		return (visto.Raca, visto.Genero, visto.Ap.Copiar());
	}

	/// <summary>
	/// (2026-10-19) A COR DO SHATTERING THE LIMIT -- a do raio que sai 2x e a da carga dele, no lugar da cor do ki do dono (pedido do dono:
	/// a tecnica sai vermelha). A mesma pra todo mundo; ver `Passivas.CorDoLimite`.
	/// </summary>
	private static readonly Color CorDoLimite = new(Jandirus.Core.Races.Passivas.CorDoLimite.R / 255f,
		Jandirus.Core.Races.Passivas.CorDoLimite.G / 255f, Jandirus.Core.Races.Passivas.CorDoLimite.B / 255f);

	/// <summary>
	/// TODO TIRO SOME AO TROCAR DE ZONA. Eles sao da zona que ficou pra tras, e o servidor nao vai
	/// anunciar a morte deles pra quem nao esta mais la -- sem esta linha, um raio congelado no meio
	/// da tela viajaria de planeta junto com o jogador.
	/// </summary>
	private void EsvaziarTiros()
	{
		foreach (ProjetilDesenhado no in _tiros.Values) no.QueueFree();
		_tiros.Clear();
		// E AS QUE VOAVAM O ULTIMO TRECHO NAO ESTOURAM NO PLANETA NOVO: o efeito da morte delas ficou la atras.
		_tirosNoFim.Clear();

		// AS BOLAS DE EMBATE VAO JUNTO, e de uma vez (sem o apagar suave): sao da zona que ficou pra tras.
		foreach (ChoqueDeKi c in _choques.Values) if (IsInstanceValid(c)) c.QueueFree();
		_choques.Clear();
	}

	// =====================================================================
	// A ESTRELA DO EMBATE DE KI
	// =====================================================================
	/// <summary>As estrelas de embate vivas, pela chave do feixe que as carrega (o de MENOR id do par). Ver <see cref="TickDosChoquesDeKi"/>.</summary>
	private readonly Dictionary<int, ChoqueDeKi> _choques = [];

	/// <summary>Os feixes prensados deste quadro. Campo, e nao local, pra a lista nao nascer de novo 60 vezes por segundo.</summary>
	private readonly List<ProjetilDesenhado> _prensados = [];
	private readonly List<int> _choquesSemDono = [];

	/// <summary>
	/// A que distancia duas pontas prensadas ainda sao "o mesmo encontro", em px. No servidor elas ficam
	/// no MESMO ponto (`MoverOEncontro`); o que as separa na tela e a interpolacao de cada feixe, que a
	/// bancada da foto ja mediu em ate um pacote de atraso. Meio tile cobre isso com folga e ainda e
	/// menor que a distancia entre duas disputas vizinhas.
	/// </summary>
	private const float AlcanceDoPar = Jandirus.Core.World.ZoneCollision.TileSize * 0.75f;

	/// <summary>
	/// ============================ ONDE HA PONTA PRENSADA, HA UMA ESTRELA ============================
	/// O servidor nao manda "ha um embate em tal lugar" pra zona -- manda um BIT em cada feixe que esta
	/// numa disputa (`ProjetilState.Prensado`). Este tique le os feixes desenhados e mantem uma estrela
	/// (<see cref="ChoqueDeKi"/>) em cada encontro:
	///
	///   * DUAS pontas prensadas que se tocam sao feixe contra feixe: UMA estrela no meio, metade da
	///     cor de cada um;
	///   * UMA ponta prensada sozinha e feixe contra a guarda de alguem (ou contra quem e forte demais pra ele): a
	///     estrela e so a METADE do lado do ataque (`ChoqueDeKi.SoUmLado`) -- nao ha feixe vindo do outro lado.
	///
	/// A estrela mora na chave do feixe de MENOR id do par -- quem a carrega nao importa, importa que os
	/// dois quadros seguintes cheguem a mesma resposta, senao ela morre e renasce a cada quadro.
	///
	/// E ELA SEGUE O DESENHO, NAO O PACOTE: a posicao e a ponta DESENHADA dos feixes, lida todo quadro.
	/// Quando um lado empurra o outro a estrela anda junto, na mesma interpolacao deles, e nunca fica um
	/// pacote atras nem a frente do que esta na tela.
	/// ============================================================================================
	/// </summary>
	private void TickDosChoquesDeKi()
	{
		_prensados.Clear();
		foreach (ProjetilDesenhado no in _tiros.Values)
			if (no.Prensado && no.Tipo == Jandirus.Core.Combat.TipoDeProjetil.Beam && IsInstanceValid(no))
				_prensados.Add(no);

		// quem tinha bola e nao esta mais na lista perde a bola no fim
		_choquesSemDono.Clear();
		_choquesSemDono.AddRange(_choques.Keys);

		for (int i = 0; i < _prensados.Count; i++)
		{
			ProjetilDesenhado a = _prensados[i];
			int idA = IdDoTiro(a);
			if (idA == 0) continue;

			// O PAR: a outra ponta prensada mais perto desta, vindo de frente.
			ProjetilDesenhado? b = null;
			float melhor = AlcanceDoPar;
			foreach (ProjetilDesenhado outro in _prensados)
			{
				if (outro == a || outro.Rumo.Dot(a.Rumo) > 0f) continue;
				float d = outro.PontaDesenhada.DistanceTo(a.PontaDesenhada);
				if (d < melhor) { melhor = d; b = outro; }
			}

			int idB = b != null ? IdDoTiro(b) : 0;
			if (b != null && idB < idA) continue;   // a bola deste par e do outro (o de menor id)

			Vector2 ponto = b != null ? (a.PontaDesenhada + b.PontaDesenhada) * 0.5f : a.PontaDesenhada;
			// O CORPO DA ESTRELA E UMA LENTE atravessada no eixo dos feixes. De traves ela tem pouco mais
			// que o dobro da cabeca do feixe mais largo (`ChoqueDeKi.CorpoPara`); ao longo do eixo, as duas
			// cabecas e um quarto. E o que tapa a emenda entre os dois desenhos.
			float raio = Mathf.Max(ChoqueDeKi.CorpoPara(a.Medidas), b != null ? ChoqueDeKi.CorpoPara(b.Medidas) : 0f);
			float noEixo = Mathf.Max(a.Medidas.Cabeca, b?.Medidas.Cabeca ?? 0f) * 1.25f + 2f;
			// AS PEDRAS SO SOBEM DE UM EMBATE RENTE AO CHAO: pairando ainda e cena de chao (`Voo.AlturaDePairar`),
			// la em cima nao ha de onde arrancar pedra.
			float altura = b != null ? (a.Altitude + b.Altitude) * 0.5f : a.Altitude;

			if (!_choques.TryGetValue(idA, out ChoqueDeKi? bola) || !IsInstanceValid(bola) || bola.SaindoDeTeste)
			{
				// DEFINIDA ANTES DE ENTRAR NA ARVORE: o `_Ready` dela pendura a luz, e a luz e da cor que
				// a bola tiver naquele instante -- definida depois, todo embate acenderia o chao de branco.
				bola = new ChoqueDeKi { Name = $"Choque{idA}" };
				bola.Definir(ponto, a.Rumo, raio, noEixo, a.CorNoChoque, (b ?? a).CorNoChoque);
				_choques[idA] = bola;
				_atores.AddChild(bola);
			}
			else bola.Definir(ponto, a.Rumo, raio, noEixo, a.CorNoChoque, (b ?? a).CorNoChoque);
			bola.NoChao = altura <= Voo.AlturaDePairar;
			// UM ATAQUE SO: a estrela existe so do lado dele. Com o par (feixe contra feixe), inteira.
			bola.SoUmLado = b == null;
			_choquesSemDono.Remove(idA);
		}

		foreach (int id in _choquesSemDono) SoltarChoqueDe(id);
	}

	/// <summary>O id com que o `World` conhece este node de tiro (0 = nao e um tiro da zona).</summary>
	private int IdDoTiro(ProjetilDesenhado no)
	{
		foreach ((int id, ProjetilDesenhado n) in _tiros)
			if (n == no) return id;
		return 0;
	}

	/// <summary>
	/// O CHAO SOLTO DESTE PONTO, pela cor dele -- a pergunta das pedras do embate (`ChoqueDeKi.ChaoSoltoEm`).
	/// Nulo = daqui nao sai pedra.
	///
	/// Tres recusas: sem mapa carregado; no ESPACO (nao ha chao, e o dono ja reprovou cascalho no vacuo); e
	/// celula que e parede ou agua -- pedra nao sai de dentro de muro nem do meio do mar.
	///
	/// A cor e a do `CorDoEstrago`, a mesma que tinge a poeira de uma celula derrubada: uma leitura por
	/// TIPO de tile por sessao, e zero dali em diante. Sem cor legivel (tile sem textura) a pedra sai da
	/// cor de terra, como a poeira sairia.
	/// </summary>
	private Color? ChaoSoltoEm(Vector2 ponto)
	{
		if (_colisao == null || Jandirus.Core.World.Espaco.EhEspaco(_zonaDoAtual)) return null;

		const int t = Jandirus.Core.World.ZoneCollision.TileSize;
		var celula = new Vector2I(Mathf.FloorToInt(ponto.X / t), Mathf.FloorToInt(ponto.Y / t));
		if (_colisao.BlockedCell(celula.X, celula.Y) || EhAgua(celula)) return null;
		return CorDoEstrago(celula) ?? CorDeTerra;
	}

	/// <summary>A cor de chao de quem nao tem tile de que tirar cor. A mesma terra batida da `PoeiraDeEstrago`.</summary>
	private static readonly Color CorDeTerra = new(0.46f, 0.36f, 0.26f);

	/// <summary>O embate deste feixe acabou (ou o feixe morreu): a bola apaga sozinha. Ver `ChoqueDeKi.Soltar`.</summary>
	private void SoltarChoqueDe(int id)
	{
		if (_choques.Remove(id, out ChoqueDeKi? bola) && IsInstanceValid(bola)) bola.Soltar();
	}

	/// <summary>
	/// BANCADA: OS RAIOS QUE ESTAO DESENHADOS AGORA, pelo que o desenho FAZ com eles -- onde a ponta de
	/// cada um e posta (a mesma conta do `_Draw`), quanto ela avanca, e se esta prensada. O irmao do
	/// <see cref="TirosDesenhados"/>, que diz onde esta o NODE.
	/// </summary>
	public IEnumerable<(int Id, Vector2 Ponta, float Frente, bool Prensado)> RaiosDesenhadosDeTeste()
	{
		foreach ((int id, ProjetilDesenhado no) in _tiros)
			if (IsInstanceValid(no) && no.Tipo == Jandirus.Core.Combat.TipoDeProjetil.Beam)
				yield return (id, no.PontaDesenhada, no.Medidas.Frente, no.Prensado);
	}

	/// <summary>
	/// BANCADA: OS ESTOUROS DE KI QUE ESTAO NA TELA AGORA, pelo NODE que o `EstouroDeKi.Soltar` pos e onde ele
	/// o pos -- a `--diagraio` (cena F) confere que a bola foi desenhada ATE ali antes de ele nascer.
	/// </summary>
	public IEnumerable<(ulong No, Vector2 Onde)> EstourosDeKiDesenhados()
	{
		foreach (Node n in _atores.GetChildren())
			if (n is EstouroDeKi e && IsInstanceValid(e))
				yield return (e.GetInstanceId(), e.Position);
	}

	/// <summary>BANCADA: quantas estrelas de embate estao acesas agora (as que ja estao apagando nao contam).</summary>
	public int ChoquesDeKiDeTeste => _choques.Count;

	/// <summary>BANCADA: onde esta e de que tamanho e cada estrela de embate acesa.</summary>
	public IEnumerable<(Vector2 Onde, float Raio)> ChoquesDeKiDesenhados()
	{
		foreach (ChoqueDeKi c in _choques.Values)
			if (IsInstanceValid(c))
				yield return (c.Position, c.RaioDeTeste);
	}

	private void AoBaqueDeEmbate(Vec2 onde, float altitude)
	{
		// SUBIDO PELA ALTURA DO ENCONTRO (2026-09-23): as cabecas de quem disputa no ar sao desenhadas no ar.
		var p = new Vector2(onde.X, onde.Y - altitude * Voo.EscalaNaTela);

		// HA UMA ESTRELA DE EMBATE DE KI AQUI? O baque vem com o ponto do servidor e a estrela mora no
		// ponto DESENHADO; a mais proxima dentro de dois tiles e a deste embate.
		ChoqueDeKi? perto = null;
		float dist = Jandirus.Core.World.ZoneCollision.TileSize * 2f;
		foreach (ChoqueDeKi c in _choques.Values)
		{
			if (!IsInstanceValid(c)) continue;
			float d = c.Position.DistanceTo(p);
			if (d < dist) { dist = d; perto = c; }
		}

		if (perto != null)
		{
			// NUM EMBATE DE KI QUEM MARCA O COMPASSO E A ESTRELA: ela incha num soco (`Tranco`). A faisca
			// laranja e os dois aneis de baixo nasceram quando nao havia NADA desenhado no encontro; por
			// cima da estrela eram um borrao amarelo no meio de um desenho azul e rosa, e um circulo que
			// nenhuma das duas imagens do dono tem.
			perto.Tranco();
		}
		else
		{
			// O ZANZOCLASH (nao ha feixe nenhum): O MESMO VOCABULARIO DO CRITICO, que e o golpe mais forte
			// que o jogo desenha -- faisca quente grande, anel dourado largo e um anel de gelo por cima (o
			// encontro e de velocidade, nao de forca bruta). Sem os dois aneis o cruzamento sumia no meio
			// do cenario.
			CombatFx.Impacto(_atores, p, 1.6f, Quente);
			CombatFx.Onda(_atores, p, 96, Dourado, 0.28);
			CombatFx.Onda(_atores, p, 150, Gelo, 0.34);
		}
		PoeiraDeEstrago.Soltar(_atores, p);

		// SO TREME PRA QUEM ESTA NO EMBATE. Um cruzamento a cada meio segundo sacudiria a tela de
		// quem so passava por perto seis a nove vezes seguidas -- e a regra do `Tremer` ja diz que
		// tremor e de quem esta na briga.
		if (GameClient.Instance?.EmClash == true) Sacudir(7f);

		// SOM NO PONTO, e nao no corpo: nao ha corpo visivel ali. Um marcador vive o tempo do
		// efeito e se apaga sozinho.
		var eco = new Node2D { Position = p };
		_atores.AddChild(eco);
		AudioDirector.EfeitoNoLugar(eco, Trilha.Teleporte, 0.85f);
		AudioDirector.EfeitoNoLugar(eco, Trilha.Acerto(3), 0.7f);
		GetTree().CreateTimer(2.0).Timeout += () => { if (IsInstanceValid(eco)) eco.QueueFree(); };
	}

	/// <summary>Segurando o C. So do meu corpo -- nos outros isso e o bit `EntityState.Carregando`.</summary>
	private bool _auraDaCarga;

	/// <summary>
	/// QUEM ESTA ACIMA DOS 100% DE KI, por id -- e o MEU id entra aqui como qualquer outro.
	///
	/// ============================ UM CONJUNTO, E NAO UM BOOL MEU MAIS UM BIT DELES ============================
	/// Este campo era um `bool _sobrecarga` que so falava do dono da tela, e a consequencia estava
	/// escrita com todas as letras no `AcenderFormaNoCorpo`: *"o cliente nao sabe o Ki dos OUTROS"*.
	/// Nao sabia MESMO, quando aquilo foi escrito -- hoje sabe: `EntityState.Sobrecarregado` viaja no
	/// snapshot 30x/s por corpo (`Protocol.cs:1104`, escrito em `GameServer.cs:2384`) e ja era
	/// consumido aqui, so que entregue exclusivamente a `CargaVisual`.
	///
	/// Enquanto a verdade do meu Ki morava num campo e a dos outros num bit, o contorno tinha DUAS
	/// regras pro mesmo pixel -- Ki no meu corpo, FORMA no corpo alheio -- e quem se transformava
	/// ficava contornado pra sempre na tela dos outros. Um conjunto por id fecha a divergencia por
	/// construcao: nao ha "o meu caso" pra alguem esquecer de atualizar.
	/// =====================================================================================================
	/// </summary>
	private readonly HashSet<int> _sobrecarregados = [];

	/// <summary>O MEU Ki passou dos 100%? Derivado do mesmo conjunto que serve os corpos remotos.</summary>
	private bool SobrecargaLocal =>
		GameClient.Instance is { } c && _sobrecarregados.Contains(c.LocalId);

	// ============================ OS FILHOS QUE O SNAPSHOT PROCURA EM CADA CORPO, 30x/s ============================
	// Os bits do snapshot abaixo "so trabalham quando viram" -- mas pra saber se viraram cada um procura o
	// node filho pelo NOME, por corpo, por pacote. E uma `string` entregue ao `GetNodeOrNull` fabrica um
	// `NodePath` a cada chamada, que e lixo do mesmo tipo do `StringName` (tabela de descartaveis + finalizador;
	// ver o compasso do `CharacterVisual`). Medido em 2026-10-08, 40 corpos na tela: 8 mil `NodePath` por
	// segundo, 0,69 MB/s. Com o caminho guardado a busca e a mesma e nao sobra nada pro coletor.
	// ================================================================================================================
	private static readonly NodePath
		CaminhoDaAura = "Aura", CaminhoDaCarga = "Carga",
		CaminhoDaNave = NaveDesenhada.NomeDoNode, CaminhoDaCargaDeRaio = CargaDeRaioVisual.NomeDoNode;

	/// <summary>
	/// O KI DE ALGUEM PASSOU (ou voltou) DOS 100% -- o FUNIL UNICO dos dois caminhos.
	///
	/// Entram por aqui o canal de efeito do meu corpo (`aura_ki`, que o servidor manda so pra mim) e o
	/// bit do snapshot de todos os outros. Sai daqui o contorno, pelo mesmo `AplicarContorno` nos dois
	/// casos -- e a chama da carga, que so o meu corpo desenha a partir deste lado (nos outros ela ja
	/// vem resolvida no proprio snapshot).
	///
	/// SO TRABALHA NA MUDANCA: o bit chega por tique, por corpo, e reescrever os uniformes de todas as
	/// camadas de todo mundo 30x/s pra dizer a mesma coisa e trabalho puro. O `Add`/`Remove` do
	/// conjunto ja responde "mudou?" sem um campo a mais pra manter em dia.
	/// </summary>
	private void MarcarSobrecarga(int id, bool ligado)
	{
		// ZERO E "NINGUEM" NESTE ARQUIVO INTEIRO (ver `Corpo`), e sem esta linha ele entraria no
		// conjunto e ficaria la pra sempre -- ninguem sai da zona com id 0 pra apaga-lo.
		if (id == 0) return;
		if (!(ligado ? _sobrecarregados.Add(id) : _sobrecarregados.Remove(id))) return;
		AplicarContorno(id);
		// A CHAMA DA CARGA DO MEU CORPO TAMBEM DEPENDE DISTO: quem passa dos 100% continua com a chama
		// acesa depois de soltar o C (ver `CargaVisual.Definir`). Nos corpos remotos essa mesma linha
		// e escrita pelo snapshot, com os dois bits que vem nele.
		if (GameClient.Instance is { } c && id == c.LocalId) AplicarChamaDaCargaLocal();
	}

	/// <summary>
	/// DEFEITO INJETADO (bancada `--diagvizinho`): o zumbido do corpo alheio volta a seguir o bit da AURA
	/// (`EntityState.Carregando`) -- o estado de antes de 2026-10-10, em que quem carregava sem `canPower` era
	/// mudo pra quem estava do lado. Lido pela propria linha do som, em <see cref="AoReceberSnapshot"/>.
	/// </summary>
	public static bool ZumbidoSegueAAuraDeTeste;

	/// <summary>
	/// O CHAO TREME EM VOLTA DE ALGUEM (OU PAROU) -- o bit `EntityState.CargaAlta`, que o servidor acende em
	/// quem segura o C com o Ki acima de 120% (`CargaDeKi.TremeOChao`).
	///
	/// O estado mora no proprio node (a <see cref="CargaVisual"/> do corpo), pelo motivo do
	/// <see cref="MarcarKaioken"/> logo abaixo: nao ha tabela pra limpar quando o corpo sai de vista -- o node
	/// morre e o tremor cai sozinho. Vale pro meu corpo e pro dos outros pela MESMA linha: quem carrega tambem
	/// sente o chao.
	/// </summary>
	private void MarcarCargaAlta(int id, bool ligada)
	{
		if (id == 0 || Corpo(id) is not { } corpo) return;
		corpo.GetNodeOrNull<CargaVisual>(CaminhoDaCarga)?.TremerOChao(ligada);
	}

	/// <summary>
	/// O RONCO DE UMA CARGA ALTA, visto DAQUI: sacode a camera pela distancia entre o meu corpo e
	/// <paramref name="onde"/> (o chao de quem carrega). Chamado a cada quadro pela <see cref="CargaVisual"/>
	/// de cada corpo com o estado ligado. Reacender por quadro e o que faz o tremor ser continuo -- o
	/// `LevantarTremor` so SOBE, entao varios corpos carregando nao se somam (vence o mais forte) --, e parar
	/// de chamar e o que o deixa cair pela `CargaDeKi.QuedaDoTremor`.
	///
	/// A CAMERA E A DO MEU CORPO, e por isso a distancia sai dele: tremor e de quem olha, nao do mundo (ver
	/// <see cref="Sacudir"/>).
	/// </summary>
	internal void TremerPelaCarga(Vector2 onde)
	{
		if (_local == null) return;
		float peso = Jandirus.Core.Combat.CargaDeKi.PesoDoTremor(_local.GlobalPosition.DistanceTo(onde));
		if (peso <= 0f) return;
		Sacudir(Jandirus.Core.Combat.CargaDeKi.ForcaDoTremor, peso,
				Jandirus.Core.Combat.CargaDeKi.QuedaDoTremor, Jandirus.Core.Combat.CargaDeKi.CadenciaDoTremor);
	}

	/// <summary>
	/// O KAIO-KEN DE ALGUEM ACENDEU (OU APAGOU) -- outro bit do snapshot que so trabalha quando VIRA.
	///
	/// O estado mora no proprio node (<see cref="Aura.NoKaioken"/>), pelo motivo que o
	/// <see cref="MarcarNaNave"/> logo abaixo explica: nao ha tabela pra limpar quando o corpo sai de
	/// vista. Vale pro meu corpo e pro dos outros pela MESMA linha -- o Kaio-ken nao tem "caso local".
	///
	/// OS DOIS DESENHISTAS RECEBEM (a chama da forma e a chama do C), e o estouro toca uma vez, na
	/// subida: `emit_Sound('kaioken.wav')` (`kaioken.dm:175`).
	///
	/// (2026-12-01, o pedido 279) E O BONECO RECEBE: o personagem inteiro avermelha enquanto o bit dura -- ver `CharacterVisual.Kaioken`.
	/// </summary>
	private void MarcarKaioken(int id, bool ligado)
	{
		if (id == 0 || Corpo(id) is not { } corpo) return;
		if (corpo.GetNodeOrNull<Aura>(CaminhoDaAura) is not { } aura || aura.NoKaioken == ligado) return;

		aura.Kaioken(ligado);
		corpo.GetNodeOrNull<CharacterVisual>("Visual")?.Kaioken(ligado);
		corpo.GetNodeOrNull<CargaVisual>("Carga")?.Kaioken(ligado);
		if (ligado) Som(corpo, Trilha.Kaioken);
	}

	/// <summary>
	/// O MAJIN DESFEITO EM PEDACOS (dono, 2026-10-15) -- irmao do <see cref="MarcarNaNave"/>: o ESTADO E O PROPRIO NODE
	/// (<see cref="PedacosDoMajin"/>, filho do corpo) e o trabalho so acontece na virada. Desfeito: nascem os pedacos e o
	/// corpo some; refeito: os pedacos voltam, a reconstrucao toca e o corpo reaparece. Vale pro meu corpo e pro dos outros
	/// pela MESMA linha.
	/// </summary>
	/// <summary>
	/// (v0.3.0) A SUPERNOVA DO CHEFE -- irma do <see cref="MarcarDesfeito"/>, com uma diferenca de casa: o sol NAO e filho do
	/// corpo, porque ele sobrevive ao chefe (o servidor tira o chefe do mundo no instante da explosao, e o sol ainda esta
	/// caindo). Ele mora nos atores e segue o corpo pela pergunta `Onde`; quem o conduz ate o estouro e ele mesmo (ver
	/// <see cref="SupernovaDesenhada"/>). O estado acabando com o sol ainda na mao e o servidor desistindo: ele se apaga.
	/// </summary>
	private void MarcarSupernova(int id, Jandirus.Core.World.Ocupacao ocupacao)
	{
		// (2026-10-17) AS DUAS ESFERAS DO ULTIMATO: o sol (Vegeta) e a Death Ball (Namek), o mesmo desenho com a folha de cada uma.
		bool concentrando = Jandirus.Core.World.CorpoOcupado.NoUltimato(ocupacao);
		if (SupernovaDesenhada.SolIgnoradoDeTeste) concentrando = false;
		if (_supernovas.TryGetValue(id, out SupernovaDesenhada? ja) && !IsInstanceValid(ja))
		{
			_supernovas.Remove(id);
			ja = null;
		}
		if (!concentrando)
		{
			ja?.Cancelar();
			return;
		}
		if (ja != null) return;
		var sol = new SupernovaDesenhada
		{
			Name = $"Supernova{id}",
			Ataque = ocupacao == Jandirus.Core.World.Ocupacao.DeathBallDoUltimato
				? Jandirus.Core.Npc.AtaqueDoUltimato.DeathBall
				// (2026-11-01, o pedido 218) a esfera rosa do Kid Boo -- a Death Ball, pintada
				: ocupacao == Jandirus.Core.World.Ocupacao.EsferaRosaDoUltimato
					? Jandirus.Core.Npc.AtaqueDoUltimato.EsferaRosa : Jandirus.Core.Npc.AtaqueDoUltimato.Supernova,
			Onde = () => Corpo(id) is { } c ? Desenhado(c) : null,
			Estourar = EstouroNoMundo,
		};
		_supernovas[id] = sol;
		_atores.AddChild(sol);
	}

	/// <summary>Os sois no ar, por corpo de quem os ergueu -- o corpo pode sair do mundo antes do sol.</summary>
	private readonly Dictionary<int, SupernovaDesenhada> _supernovas = [];

	/// <summary>O sol que este corpo ergueu, se ainda esta na tela (bancada `--diagv030`).</summary>
	internal SupernovaDesenhada? SupernovaDeTeste(int id) =>
		_supernovas.TryGetValue(id, out SupernovaDesenhada? s) && IsInstanceValid(s) ? s : null;

	/// <summary>
	/// (v0.4.0) A ESFERA VERDE DO DEMONIC SAIYAN, enquanto a carga parada dura (`Ocupacao.CargaDemoniaca`). O molde do Kaio-ken: estado
	/// do corpo no snapshot, desenho no node dele -- o dono e quem esta em volta a veem, e quem chega no meio da carga tambem.
	/// </summary>
	private void MarcarEsferaDemoniaca(int id, Jandirus.Core.World.Ocupacao ocupacao)
	{
		if (id == 0 || Corpo(id) is not { } corpo) return;
		// (2026-10-17) DUAS COISAS ACENDEM A ESFERA: a carga do Demonic e o GRITO DO DESABAFO do Lendario -- este, furioso.
		bool grito = ocupacao == Jandirus.Core.World.Ocupacao.GritoDoDesabafo;
		bool carregando = grito || ocupacao == Jandirus.Core.World.Ocupacao.CargaDemoniaca;
		if (EsferaDemoniacaApagadaDeTeste) carregando = false;
		EsferaDemoniaca? ja = corpo.GetNodeOrNull<EsferaDemoniaca>(EsferaDemoniaca.NomeDoNode);
		if (!carregando)
		{
			ja?.Apagar();
			return;
		}
		// O GRITO SOA: o `powerup.wav` que o DM toca nas racas (o desabafo nao tem arquivo de grito no DM) -- uma vez, quando ele comeca.
		if (grito && ja is not { Apagando: false, Furiosa: true }) Som(corpo, Trilha.PowerUp);
		if (ja is { Apagando: false })
		{
			ja.Furiosa = grito;
			return;
		}
		if (ja != null)
		{
			// RECOMECOU NO MEIO DO APAGAR: a velha sai da arvore JA -- o nome e o mesmo (o tombo que o `MarcarDesfeito` ja conta).
			corpo.RemoveChild(ja);
			ja.QueueFree();
		}
		corpo.AddChild(new EsferaDemoniaca { Name = EsferaDemoniaca.NomeDoNode, Furiosa = grito });
	}

	/// <summary>DEFEITO INJETADO (bancada `--diagesfera`): a tela ignora a carga do Demonic Saiyan -- a esfera nunca acende. Falso em jogo.</summary>
	internal static bool EsferaDemoniacaApagadaDeTeste;

	/// <summary>
	/// (2026-10-17) A VITIMA DA EXECUCAO DO BIO-ANDROIDE SECANDO (`Ocupacao.Secando`) -- o molde da esfera do Demonic: estado do corpo no
	/// snapshot, desenho no node dele (<see cref="CorpoSecando"/>). Ligou: o corpo comeca a secar e o `absorb.wav` do DM toca nele; desligou:
	/// a cor volta (e o corpo ja seco espera um pouco, porque ele esta pra sumir -- ver `CorpoSecando.Desfazer`).
	/// </summary>
	private void MarcarSecando(int id, bool secando)
	{
		if (id == 0 || Corpo(id) is not { } corpo) return;
		if (SecandoIgnoradoDeTeste) secando = false;
		CorpoSecando? ja = corpo.GetNodeOrNull<CorpoSecando>(CorpoSecando.NomeDoNode);
		if (!secando)
		{
			ja?.Desfazer();
			return;
		}
		if (ja is { Voltando: false }) return;
		if (ja != null)
		{
			// UMA EXECUCAO NOVA COM A COR AINDA VOLTANDO: a velha sai da arvore JA -- o nome e o mesmo (o tombo que o `MarcarDesfeito` ja conta).
			corpo.RemoveChild(ja);
			ja.QueueFree();
		}
		corpo.AddChild(new CorpoSecando { Name = CorpoSecando.NomeDoNode });
		Som(corpo, Trilha.Absorcao);
	}

	/// <summary>DEFEITO INJETADO (bancada `--diagbio`): a tela ignora a vitima secando -- o corpo fica inteiro ate sumir. Falso em jogo.</summary>
	internal static bool SecandoIgnoradoDeTeste;

	/// <summary>
	/// (2026-10-18) O SLEEP DO MAJIN (`Ocupacao.Dormindo`): o "z" subindo sobre o corpo que dorme (<see cref="SonoDesenhado"/>) -- o molde do
	/// <see cref="MarcarSecando"/>, estado do corpo no snapshot. (2026-10-19) Quem dorme dorme EM PE (o sono nao mexe na pose, nem na minha
	/// tela nem na dos outros), entao o "z" e o sono inteiro na tela.
	/// </summary>
	private void MarcarDormindo(int id, bool dormindo)
	{
		if (id == 0 || Corpo(id) is not { } corpo) return;
		if (SonoIgnoradoDeTeste) dormindo = false;
		SonoDesenhado? ja = corpo.GetNodeOrNull<SonoDesenhado>(SonoDesenhado.NomeDoNode);
		if (!dormindo)
		{
			// SAI DA ARVORE JA: o nome e o mesmo, e um sono novo no tique seguinte renomearia o node novo (o tombo que o `MarcarDesfeito` conta).
			if (ja != null) { corpo.RemoveChild(ja); ja.QueueFree(); }
			return;
		}
		if (ja == null) corpo.AddChild(new SonoDesenhado { Name = SonoDesenhado.NomeDoNode });
	}

	/// <summary>DEFEITO INJETADO (robo `--diagsono`): a tela ignora o sono -- o corpo dorme sem "z" nenhum. Falso em jogo, sempre.</summary>
	internal static bool SonoIgnoradoDeTeste;

	/// <summary>
	/// (2026-11-01, o pedido 219) ESTE CORPO E A GOSMA DE UM MAJIN -- irmao do <see cref="MarcarDesfeito"/>: pelo `Ocupacao.Gosma` do snapshot,
	/// o boneco da lugar a gosma (<see cref="GosmaDesenhada"/>), filha do corpo -- morre com ele. Trabalho so quando o bit vira.
	/// </summary>
	private void MarcarGosma(int id, bool gosma)
	{
		if (id == 0 || Corpo(id) is not { } corpo) return;
		GosmaDesenhada? ja = corpo.GetNodeOrNull<GosmaDesenhada>(GosmaDesenhada.NomeDoNode);
		if (gosma == (ja != null)) return;
		if (ja != null)
		{
			corpo.RemoveChild(ja);
			ja.QueueFree();
			return;
		}
		corpo.AddChild(new GosmaDesenhada { Name = GosmaDesenhada.NomeDoNode });
	}

	private void MarcarDesfeito(int id, bool desfeito)
	{
		if (id == 0 || Corpo(id) is not { } corpo) return;
		if (PedacosDoMajin.CorpoInteiroNaTelaDeTeste) desfeito = false;
		PedacosDoMajin? ja = corpo.GetNodeOrNull<PedacosDoMajin>(PedacosDoMajin.NomeDoNode);
		if (!desfeito)
		{
			ja?.Recompor();
			return;
		}
		if (ja != null && !ja.Recompondo) return;
		if (ja != null)
		{
			// SE DESFEZ DE NOVO NO MEIO DA VOLTA: a volta velha sai da arvore JA -- o nome e o mesmo, e com a velha ainda
			// pendurada o motor renomearia a nova (o tombo que o `DesenharOChao` ja levou).
			corpo.RemoveChild(ja);
			ja.QueueFree();
		}
		var pele = corpo.GetNodeOrNull<CharacterVisual>("Visual")?.CorpoParaOsPedacos();
		corpo.AddChild(new PedacosDoMajin
		{
			Name = PedacosDoMajin.NomeDoNode,
			Semente = id,
			FolhaDoCorpo = pele?.Folha,
			Tinta = pele?.Tinta,
			Pele = pele?.Pele ?? Colors.White,
		});
	}

	/// <summary>
	/// ALGUEM ENTROU (OU SAIU) DE UMA NAVE -- irmao do <see cref="MarcarSobrecarga"/> logo acima, e
	/// escrito no mesmo molde: um bit do snapshot, e trabalho SO quando ele vira.
	///
	/// ============================ O ESTADO E O PROPRIO NODE, E NAO UM CONJUNTO ============================
	/// Os outros bits deste arquivo guardam um `HashSet&lt;int&gt;` porque o que eles decidem (um uniform
	/// de shader, a cor da pupila) nao vive em node nenhum -- nao ha objeto pra perguntar. Aqui ha: a
	/// nave E um node filho do corpo.
	///
	/// Isso mata a classe de bug que os conjuntos daqui pagam com linhas de limpeza (ver
	/// `EsvaziarRemotos` e `AoSair`, que apagam quatro tabelas a cada troca de planeta): um filho morre
	/// com o pai, entao o corpo que sai de vista leva a nave junto, sem ninguem lembrar de apagar nada.
	/// Uma segunda verdade sobre "quem esta pilotando" so poderia divergir da primeira.
	/// ==================================================================================================
	/// </summary>
	internal void MarcarNaNave(int id, bool dentro, bool grande = false)
	{
		if (id == 0) return;
		if (Corpo(id) is not { } corpo) return;

		Node? ja = corpo.GetNodeOrNull(CaminhoDaNave);

		// TROCAR DE NAVE TAMBEM E UMA VIRADA. O atalho antigo era `dentro == (ja != null)`, e ele
		// bastava enquanto so havia um desenho possivel. Com dois, um jogador que saisse de um pod e
		// assumisse o leme de uma Capital Ship continuaria com a capsula pequena colada nele -- o
		// node existe, o bit continua ligado, e nada pediria pra redesenhar.
		bool jaEhGrande = ja is NaveDesenhada nd && nd.Grande;
		if (dentro == (ja != null) && (!dentro || jaEhGrande == grande)) return;

		ja?.QueueFree();
		if (dentro) corpo.AddChild(new NaveDesenhada { Name = NaveDesenhada.NomeDoNode, Grande = grande });
	}

	/// <summary>
	/// ALGUEM COMECOU (OU PAROU DE) REUNIR ENERGIA PRA UM RAIO -- irmao do <see cref="MarcarNaNave"/>
	/// logo acima, e escrito no mesmo molde de proposito: o ESTADO E O PROPRIO NODE, e nao um
	/// `HashSet` a parte.
	///
	/// O argumento e o mesmo que esta escrito la, e aqui ele vale mais ainda: um filho morre com o
	/// pai, entao o corpo que sai da zona (ou desconecta, ou muda de planeta) leva o brilho junto sem
	/// nenhuma linha de limpeza. Um conjunto `id -> esta carregando` seria a quinta tabela pra
	/// esvaziar no `EsvaziarRemotos` -- e a que ninguem lembraria.
	///
	/// ============================ SO A FASE DE CARGA ACENDE ============================
	/// `while(charging) sleep(1)` (`mobhandler.dm:29`): o overlay do DM vive enquanto `charging`, e
	/// `charging` vira 0 na MESMA linha em que `beaming` vira 1 (`beams.dm:280-282`). Ou seja o brilho
	/// morre no instante em que o feixe nasce -- os dois nunca aparecem juntos, e e por isso que o
	/// `CanalAtirando` entra aqui como uma NEGACAO e nao como um segundo desenho.
	///
	/// (O DM tem um `sleep(10)` antes do laco, ou seja um piso de 1 s de brilho mesmo em carga curta.
	/// Nao foi portado: e artefato do `spawn` de la -- o jeito que o BYOND tem de nao ficar checando
	/// a variavel toda hora --, e reproduzi-lo deixaria o brilho pendurado por meio segundo depois do
	/// feixe sair, que e visualmente o oposto do que ele diz.)
	/// ================================================================================
	/// </summary>
	private void MarcarCargaDeRaio(int id, EntityState e, Facing dir)
	{
		// ZERO E "NINGUEM" NESTE ARQUIVO INTEIRO -- ver `MarcarSobrecarga`.
		if (id == 0) return;
		if (Corpo(id) is not { } corpo) return;

		bool acesa = e.Pose == Protocol.Pose.Canalizando && !e.CanalAtirando;
		var ja = corpo.GetNodeOrNull<CargaDeRaioVisual>(CaminhoDaCargaDeRaio);

		if (!acesa) { ja?.QueueFree(); return; }

		// JA ESTA ACESA: so atualiza. O `Definir` e quem decide se ha trabalho a fazer -- reescrever
		// a animacao a 30 Hz congelaria o brilho no primeiro quadro (ver o comentario de la).
		if (ja != null) { ja.Definir(e.CargaDoCanal, dir); return; }

		corpo.AddChild(new CargaDeRaioVisual
		{
			Name = CargaDeRaioVisual.NomeDoNode,
			Estado = e.CargaDoCanal,
			Direcao = dir,
			// `I.icon += rgb(blastR,blastG,blastB)` (`mobhandler.dm:8`) -- a cor de KI do dono, a mesma
			// que o tiro dele vai usar, e nao a cor da chama. Ver `CorDoKiDe`. (2026-10-19) A carga do Shattering the Limit
			// e vermelha, como o raio dela -- ver `EntityState.CanalDoLimite`.
			Cor = e.CanalDoLimite ? CorDoLimite : CorDoKiDe(id),
		});
	}

	/// <summary>
	/// ============================ QUEM ESTA DIRIGINDO ESTE CORPO MUDOU ============================
	/// Gemeo do <see cref="MarcarSobrecarga"/> logo acima, e escrito no mesmo molde de proposito: um
	/// bit do snapshot, um conjunto por zona, e trabalho SO quando ele vira. A 30 Hz, repintar o olho
	/// todo tique seria escrever o mesmo uniform de shader trinta vezes por segundo pra cada corpo em
	/// campo -- e a virada e o unico instante que interessa.
	///
	/// ============================ POR QUE SO O OLHO, E NAO UM REVESTIR INTEIRO ============================
	/// Porque revestir a forma atual DESTRUIRIA O OOZARU: quem virou macaco tem a escada na BASE (o
	/// `Apeshit` reverte antes de chamar a fera), entao um `VestirAFormaSemCena` disparado pela virada
	/// da posse arrancaria o corpo do macaco exatamente no instante em que ele perde o controle -- o
	/// unico instante em que ela acontece. Ver `CharacterVisual._formaVestida`, que e quem sabe qual
	/// forma esta no corpo e repinta so o que a posse muda.
	/// ================================================================================================
	///
	/// `internal` pelo mesmo motivo do <see cref="AoMudarForma"/>: e por aqui que o bit do fio vira
	/// pixel, e a bancada precisa exercitar ESTE caminho e nao o `MarcarSemRedeas` na mao -- provar que
	/// o metodo funciona sem provar que alguem o chama e o defeito que a fase inteira veio consertar.
	/// </summary>
	internal void AoMudarPosse(int id, bool semRedeas)
	{
		// ZERO E "NINGUEM" NESTE ARQUIVO INTEIRO, e o conjunto guarda quem SAI da zona pela mesma
		// porta que o `_sobrecarregados`: pelo bit chegando `false`.
		if (id == 0) return;
		if (!(semRedeas ? _semRedeasDaZona.Add(id) : _semRedeasDaZona.Remove(id))) return;

		if (Corpo(id)?.GetNodeOrNull<CharacterVisual>("Visual") is { } vis)
			vis.MarcarSemRedeas(semRedeas);
	}

	/// <summary>
	/// A CHAMA DE CARGA DO MEU CORPO. Nulo antes de entrar no mundo.
	///
	/// So o corpo LOCAL passa por aqui, e a razao nao mudou: os outros vem resolvidos no snapshot, que
	/// carrega os mesmos dois bits (`World.AoReceberSnapshot`); o corpo local e que fica de fora dele.
	/// </summary>
	private void AplicarChamaDaCargaLocal()
	{
		// OS BITS CRUS, e nao o `||`: a regra "C ou excesso acende" mora em `CargaVisual.Definir`, uma so
		// pros dois corpos. Era aqui que ela vivia duplicada -- e a copia do corpo alheio lia so o C.
		if (_local?.GetNodeOrNull<CargaVisual>("Carga") is { } cg)
			cg.Definir(_auraDaCarga, SobrecargaLocal);
	}

	// ---------------------------------------------------------------------
	// cenario de teste + iluminacao
	// ---------------------------------------------------------------------
	private void MontarCenario()
	{
		// chao de reserva: so aparece se a zona nao tiver cena (planeta procedural ainda sem
		// mapa, ou manifesto faltando). Com a cena carregada ele fica atras e nao se ve.
		var chao = new ColorRect
		{
			Color = new Color("2f3b2a"),
			Size = new Vector2(1600, 1200),
			Position = new Vector2(-200, -200),
			ZIndex = -100,
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		AddChild(chao);

		// A LUZ DO MUNDO mora numa classe propria: ciclo do dia, fontes de cenario e a visao
		// do personagem. Ver Iluminacao.cs -- inclusive pra entender por que o dia nao e
		// branco puro (sem margem entre luz e sombra, parede nao esconde nada).
		_luzDoMundo = new Iluminacao { Name = "Iluminacao" };
		AddChild(_luzDoMundo);

		// O TETO E DO MUNDO, e quem desenha o clima precisa dele: chuva, neve e a massa da nevoa nao
		// caem sobre celula sob teto (a area `Inside` do DM). Depois do `AddChild`, porque o
		// `ClimaNaTela` que o recebe so existe quando a iluminacao entra na arvore.
		_luzDoMundo.UsarTeto(_teto);
	}

	// ---------------------------------------------------------------------
	// rede -> cena
	// ---------------------------------------------------------------------
	/// <summary>
	/// O SOM DO LUGAR EM QUE O CORPO ACABOU DE CHEGAR: o ambiente (vento, mar, cidade -- ou nada) e a MUSICA do
	/// lugar: o tema proprio dele ou, pra quase todos, a musica dos planetas em rodizio (ver <see cref="MusicaDoLugar"/>).
	///
	/// ============================ TODO RAMO DO `CarregarZona` PASSA POR AQUI ============================
	/// O pedido de tema era escrito so no fim do ramo do planeta PRE-FEITO. Os outros quatro -- o espaco, o
	/// interior da nave, a mente e o planeta gerado -- saem antes, e so calavam o ambiente: o pedido da camada
	/// `Lugar` ficava como a zona anterior o deixou. Quem mergulhava na propria mente no Inferno levava o
	/// `Demon World` la pra dentro (e pro espaco, e pra nave), em laco, e a `--diagtrilha --raca Demon`
	/// reprovava por isso desde que a mente ganhou ramo proprio.
	///
	/// "O lugar novo NAO tem tema" tambem e um pedido, e precisa ser escrito: sem tema, o pedido e a musica dos
	/// planetas (ver `AudioDirector.MusicaDoLugar`). Um funil so, pra o proximo ramo novo nao esquecer metade do som --
	/// foi um ramo esquecido que gerou o defeito do `ReaplicarEstrago` contado la embaixo.
	/// ================================================================================================
	/// </summary>
	/// <param name="chave">A zona inteira, e nao so o nome: a casa do Bills e um mundo GERADO, e se reconhece pela semente.</param>
	private static void SomDoLugar(string? ambiente, string zona, ZoneKey chave)
	{
		AudioDirector.Instance?.Ambiente(ambiente);
		MusicaDoLugar(zona, chave);
	}

	/// <summary>
	/// (2026-10-16) A MUSICA DO LUGAR -- o dono: *"o inferno pode manter a musica atual, o resto vai usar o planet ambience
	/// music, a nao ser as excessoes q comentei"* (o Lookout, o Ceu e o planeta onde o Bills mora). A tabela e da `Trilha`
	/// (`MusicaDe`), e o laco/rodizio e do `AudioDirector` (`MusicaDoLugar`). Separada do ambiente porque tem um segundo
	/// chamador: o endereco do Bills chegando DEPOIS da zona (<see cref="AoSaberDaCasaDeBills"/>).
	/// </summary>
	private static void MusicaDoLugar(string zona, ZoneKey chave) =>
		AudioDirector.Instance?.MusicaDoLugar(Trilha.MusicaDe(zona, MenuJogo.CasaDeBills(chave)), $"cheguei em `{zona}`");

	/// <summary>
	/// (2026-10-16) O ENDERECO DA CASA DO BILLS CHEGOU OU MUDOU (`S2C.CasaDeBills`). Ele vem num tique do servidor, e nao junto
	/// da zona: quem entra no jogo ja no planeta deles recebe a zona ANTES -- e ouviria a musica dos planetas ate sair e voltar.
	/// So a musica e reavaliada, e so fora de mapa pre-feito: a casa e sempre um mundo gerado.
	/// </summary>
	private void AoSaberDaCasaDeBills()
	{
		if (_zonaDoAtual.Kind != ZoneKey.KindPremade) MusicaDoLugar(_zonaDoAtual.Name, _zonaDoAtual);
	}

	/// <summary>
	/// DEFEITO INJETADO (bancada): o cliente nao conhece o interior de um Majin -- o estado de antes do port
	/// da absorcao. A zona cai no chao provisorio (sem cenario, sem parede), e as reguas do lugar da
	/// `--diagmajin` tem de reprovar. Lida pela propria linha do ramo, no <see cref="CarregarZona"/>.
	/// </summary>
	public static bool InteriorDoMajinSemPlantaDeTeste;

	/// <summary>
	/// Instancia a cena do planeta (decisao do dono: cada pre-feito e uma cena propria).
	/// Trocar de zona descarrega a anterior -- e o que impede carregar Namek pra quem esta
	/// na Terra, do mesmo jeito que o corte de interesse impede receber os pacotes de la.
	/// </summary>
	/// <param name="centro">
	/// ONDE O CORPO VAI APARECER, em pixels de mundo. O cenario e montado em volta DELE e nao da
	/// camera: quando esta funcao roda, a camera ainda esta no mapa ANTERIOR (quem a move e o
	/// `Teleportar`, que so acontece depois), e montar em volta dela poria o chao do outro lado do
	/// planeta. Nulo = nao sei, use a camera (o caminho do recarregamento por admin, em que
	/// ninguem saiu do lugar).
	/// </param>
	private void CarregarZona(ZoneKey zona, Vector2? centro = null)
	{
		GuardarZonaAtual();
		_planeta447 = Espaco.EhPlaneta(zona);
		_veu.Planeta447 = _planeta447;

		// O CEU DO LUGAR, ANTES DE QUALQUER SAIDA. Cada planeta tem a propria rotacao, a propria
		// defasagem, a propria lua e os proprios climas (ver `Core.World.Ceu` e `Core.World.Clima`),
		// e esta funcao tem cinco caminhos que terminam em `return` -- espaco, gerado, sem cena,
		// pre-feita, erro. Pendurar isto num deles deixaria os outros quatro com o ceu do planeta
		// ANTERIOR: chuva de sangue de Vegeta caindo na Terra.
		// `--menteantiga` DESFAZ A LUZ JUNTO, e tem que desfazer: a chave existe pra reproduzir o
		// estado em que o dono achou o jogo, e naquele estado a mente era um interior generico --
		// `Ceu.SemCeu`, crepusculo parado. Sem esta linha a foto do "antes" sairia com a luz de HOJE
		// por cima do mapa de ONTEM, que e um lugar que nunca existiu.
		// (2026-10-21) E O CEU E O DO LUGAR, e nao so o da zona: a caverna e o Lookout tem o do planeta deles, e o castelo do Rei Vegeta,
		// no canto do Lookout, o de Vegeta -- por isso o ponto de chegada vai junto. Ver `World.SubZonas.cs`.
		AcertarCeuDoLugar(zona, centro);

		// O TETO TAMBEM E DO LUGAR, e zera aqui pelo mesmo motivo do ceu: dos cinco caminhos desta
		// funcao so o do mapa pre-feito tem plano, e os outros quatro ficariam com o do planeta
		// ANTERIOR -- um retangulo sem chuva no meio do espaco. O ramo pre-feito o remonta la embaixo.
		_teto.Montar(null);

		// (2026-12-01, o pedido 275) A LUZ DA LAVA TAMBEM E DO LUGAR, e sai aqui pelo motivo do teto: so o ramo pre-feito e o do mundo
		// sorteado a acendem de novo, e os outros ficariam com a lava da zona ANTERIOR acesa nas mesmas coordenadas. Ver `LuzDaLava`.
		LuzDaLava.Apagar();

		// OS BLOCOS ERGUIDOS TAMBEM SAO DO LUGAR, e saem aqui pelo mesmo motivo: o desenho deles nao mora
		// na cena da zona, e as camadas que eles escreveram no mapa de colisao (que e CACHEADO por sessao)
		// voltariam junto na proxima visita. Quem os repoe e o `ReaplicarBlocos`, no fim de cada ramo.
		LimparBlocosDaCena();

		// AS PORTAS DO MAPA TAMBEM SAO DO LUGAR. Quem as poe e o `MontarPortas`, e ele so roda no ramo pre-feito:
		// enquanto a leva velha so saia la dentro, os outros caminhos (o espaco, a nave, a mente, o Majin, o mundo
		// gerado) ficavam com as portas do mapa ANTERIOR desenhadas nas mesmas celulas. O dono achou as da casa da
		// Terra espalhadas por um mundo sorteado (2026-10-20) e as tomou pela porta da Sala do Tempo -- nenhuma
		// abria, porque o servidor nao tem porta nenhuma ali.
		if (!PortasDoMapaFicamDeTeste) TirarAsPortasDoMapa();

		_catalogo ??= Godot.FileAccess.FileExists(Manifesto)
			? ZoneCatalog.Parse(Godot.FileAccess.GetFileAsString(Manifesto))
			: null;

		// O ESPACO NAO TEM CENA. Nao ha .dmm nem tileset: o que se ve e gerado por chunk (ver
		// CeuDoEspaco) e os planetas chegam do servidor. Sem colisao e sem veu, tambem -- no
		// vazio nao ha parede pra bater nem pra esconder nada.
		bool espaco = Jandirus.Core.World.Espaco.EhEspaco(zona);

		// ============================ O SILENCIO DO VACUO, ANTES DE QUALQUER SAIDA ============================
		// Mesma razao -- escrita com todas as letras -- do bloco do ceu la em cima: esta funcao tem
		// CINCO caminhos que terminam em `return`, e o ramo do espaco e justamente um deles. Pendurar
		// isto la dentro deixaria o vacuo LIGADO ao sair pra qualquer outro lugar, porque nenhum dos
		// outros quatro caminhos passaria por uma linha que o desligasse: o jogador pousaria num
		// planeta e continuaria sem ouvir soco nenhum, para sempre, e nada apontaria pro espaco.
		//
		// A pergunta e do Core (`Espaco.EhEspaco`) e e a MESMA que decide o ramo logo abaixo -- uma
		// resposta so pra "estou no vacuo?", que e o que impede o som e o cenario de discordarem.
		// Ver `AudioDirector.Vacuo`, onde o desenho inteiro esta explicado.
		AudioDirector.Instance?.Vacuo(espaco);

		_ceu.Visible = espaco;
		_ceu.Seed = GameClient.Instance?.SeedDoUniverso ?? 0;
		// AS SUPER ESFERAS SO EXISTEM NO ESPACO: chegando la, as da lista aparecem; saindo, somem. Antes do
		// `if` pelo motivo do vacuo ali em cima -- os outros caminhos desta funcao nao passariam por aqui.
		DesenharSupers();
		if (espaco)
		{
			_colisao = null;
			_veu.Mapa = null;
			_veu.Colisao = null;
			_camadas = [];
			LimparMarcasDoChao();   // marca da Terra nao vai pra Namek
			if (_local != null) _local.Mapa = null;
			_zonaDoAtual = zona;   // ver o comentario no ramo pre-feito
			DesenharPlanetas();
			SomDoLugar("", zona.Name, zona);
			GD.Print("[world] zona: ESPACO (gerado por chunk)");
			Chat.Sistema("voce esta no espaco. Encoste num planeta pra pousar.");
			return;
		}
		foreach (Node n in _orbes.GetChildren()) n.QueueFree();

		// ============================ O INTERIOR DE UMA NAVE ============================
		// Tambem nao tem cena, e pelo mesmo motivo do planeta gerado: ele nao e um arquivo, e uma
		// PLANTA -- funcao pura no Core, a mesma de que o servidor tira a colisao (ver
		// `Core.Tech.NaveGrande`). Zero byte de mapa na rede.
		//
		// ELE REUSA O `PlanetaProcedural` INTEIRO, so trocando de onde vem o terreno (ver
		// `TerrenoPronto`): montagem de camadas por tinta, resolucao dos pinceis contra o
		// `tileset.tres` e entrega por PEDACO (regra 0.6) sao os mesmos. Uma classe propria copiaria
		// duzentas linhas pra desenhar uma sala.
		//
		// ANTES DA CONSULTA AO CATALOGO, como o ramo do gerado: o nome da zona e "Nave", e o
		// manifesto nao tem entrada nenhuma com esse nome -- ela cairia no "chao provisorio", que e
		// uma zona sem colisao. Numa nave isso seria sair andando pelo casco.
		if (Jandirus.Core.Tech.NaveGrande.EhInterior(zona, out int idDaNave))
		{
			var interior = new PlanetaProcedural
			{
				Name = "InteriorDeNave",
				TerrenoPronto = Jandirus.Core.Tech.NaveGrande.Planta(),
				NomeDoPlaneta = "Nave",
			};
			_zonaAtual = interior;
			_zonaDoAtual = zona;
			AddChild(interior);
			MoveChild(interior, 0);

			interior.CentroInicial = centro;
			interior.Entrar(zona.Seed);   // a seed aqui e o ID DA NAVE: identidade, nao geracao

			_colisao = interior.Colisao;
			_veu.Mapa = interior.Sombra ?? interior.Colisao;
			_veu.Colisao = interior.Colisao;
			_camadas = CamadasDoCenario(interior);
			// ============================ O GANCHO DO PEDACO ENTRA DEPOIS DAS CAMADAS ============================
			// Ele era assinado ANTES do `Entrar`/`Semear`, e a montagem inicial pinta pedacos na hora
			// (`Urgente`): cada `PedacoPintado` reaplicava o estrago com `_camadas` e `_colisao`
			// ainda apontando pra zona ANTERIOR -- abria buracos e colisao nas coordenadas da zona nova
			// dentro do mapa velho, que fica cacheado. Os pedacos da chegada sao cobertos pelo
			// `ReaplicarEstrago()` do fim do ramo; o gancho so precisa dos pedacos que entram DEPOIS.
			// ====================================================================================================
			interior.PedacoPintado -= ReaplicarEstragoNoPedaco;
			interior.PedacoPintado += ReaplicarEstragoNoPedaco;
			if (_local != null) _local.Mapa = _colisao;
			DesenharObras();
			DesenharEsferas();
			ReaplicarEstrago();
			ReaplicarBlocos();
			SomDoLugar("", zona.Name, zona);
			GD.Print($"[world] zona: INTERIOR da nave #{idDaNave} "
					 + $"({Jandirus.Core.Tech.NaveGrande.Lado}x{Jandirus.Core.Tech.NaveGrande.Lado})");
			Chat.Sistema("você está dentro da nave. A ponte fica no canto superior esquerdo; "
					   + "a plataforma de saída, no centro.");
			return;
		}

		// ============================ A DIMENSAO MENTAL ============================
		// O MESMO ramo do interior de nave, e pela mesma razao -- a mente tambem nao e arquivo, e uma
		// PLANTA (`Core.World.DimensaoMental.Planta`). Aqui isso e uma CORRECAO e nao uma economia: sem
		// este ramo a zona caia na consulta ao catalogo, que resolve pelo NOME, e "Interdimension"
		// casava com `z24_Interdimension` -- o mapa REAL do BYOND, mosaico azul-petroleo de um lado e
		// nebulosa roxa com estrelas do outro. Era o que o dono estava vendo, e ele disse o que era pra
		// ser: *"a DIMENSAO BRANCA assim como era no byond"*.
		//
		// ANTES DA CONSULTA AO CATALOGO por isso mesmo: o nome CASA la, e uma entrada que casa vence.
		//
		// `--menteantiga` DESLIGA ESTE RAMO, e a chave TEM que existir aqui tambem: ela e a foto do
		// "antes" (ver `GameServer.Mente.MenteAntiga`). Ligada so no servidor, o corpo esbarraria na
		// colisao do z24 e a tela desenharia o quarto branco -- a foto sairia mentindo.
		if (Jandirus.Core.World.DimensaoMental.EhAMente(zona) && !MenteAntiga)
		{
			var mente = new PlanetaProcedural
			{
				Name = "DimensaoMental",
				TerrenoPronto = Jandirus.Core.World.DimensaoMental.Planta(),
				NomeDoPlaneta = "Interdimension",
			};
			_zonaAtual = mente;
			_zonaDoAtual = zona;
			AddChild(mente);
			MoveChild(mente, 0);

			mente.CentroInicial = centro;
			mente.Entrar(zona.Seed);   // a seed aqui e o ID DO DONO DA MENTE: identidade, nao geracao

			_colisao = mente.Colisao;
			_veu.Mapa = mente.Sombra ?? mente.Colisao;
			_veu.Colisao = mente.Colisao;
			_camadas = CamadasDoCenario(mente);
			// ============================ O GANCHO DO PEDACO ENTRA DEPOIS DAS CAMADAS ============================
			// Ele era assinado ANTES do `Entrar`/`Semear`, e a montagem inicial pinta pedacos na hora
			// (`Urgente`): cada `PedacoPintado` reaplicava o estrago com `_camadas` e `_colisao`
			// ainda apontando pra zona ANTERIOR -- abria buracos e colisao nas coordenadas da zona nova
			// dentro do mapa velho, que fica cacheado. Os pedacos da chegada sao cobertos pelo
			// `ReaplicarEstrago()` do fim do ramo; o gancho so precisa dos pedacos que entram DEPOIS.
			// ====================================================================================================
			mente.PedacoPintado -= ReaplicarEstragoNoPedaco;
			mente.PedacoPintado += ReaplicarEstragoNoPedaco;
			if (_local != null) _local.Mapa = _colisao;
			DesenharObras();
			DesenharEsferas();
			ReaplicarEstrago();
			ReaplicarBlocos();
			SomDoLugar("", zona.Name, zona);
			// A CHAPA E SO A ORIGEM: dali pra fora o branco continua pra sempre, pintado por pedaco
			// pelo modo sem beirada da `FonteDoTerreno`. O log conta os dois numeros de proposito --
			// "100x100" sozinho voltaria a soar como o tamanho do lugar, que e o que ele deixou de ser.
			GD.Print($"[world] zona: MENTE de #{zona.Seed} (branco INFINITO; chapa de "
					 + $"{Jandirus.Core.World.DimensaoMental.Lado}x{Jandirus.Core.World.DimensaoMental.Lado} na origem)");
			Chat.Sistema("tudo é branco aqui dentro, e não acaba em lugar nenhum. "
					   + "Só existe o que a sua mente puser aqui.");
			return;
		}

		// ============================ O INTERIOR DE UM MAJIN ============================
		// O TERCEIRO do mesmo ramo (a nave, a mente), e pela mesma razao: nao e arquivo, e uma PLANTA do
		// Core (`InteriorDoMajin.Planta`, o `build_majin_pocket` do DM) -- a mesma de que o servidor tira a
		// colisao. Antes da consulta ao catalogo, que nao tem entrada com este nome: sem este ramo o
		// absorvido cairia no chao provisorio, sem parede e sem desenho.
		// (2026-12-16, o pedido 412) O mesmo pintor dos interiores recebe a planta da equipe.
		bool aventura412 = Jandirus.Core.World.AtlasDeAventura412.Eh(zona);
		bool arena422 = Arenas422.Eh(zona);
		if (arena422) _luzDoMundo.CarregarLuzes(null);
		if (arena422 || aventura412 || (!InteriorDoMajinSemPlantaDeTeste && Jandirus.Core.World.InteriorDoMajin.EhOInterior(zona)))
		{
			var bolsao = new PlanetaProcedural
			{
				Name = arena422 ? "ArenaBabidi" : aventura412 ? "Aventura" : "InteriorDoMajin",
				TerrenoPronto = arena422 ? Arenas422.Planta(zona)
					: aventura412 ? Jandirus.Core.World.AtlasDeAventura412.Planta(zona) : Jandirus.Core.World.InteriorDoMajin.Planta(),
				NomeDoPlaneta = zona.Name,
			};
			_zonaAtual = bolsao;
			_zonaDoAtual = zona;
			AddChild(bolsao);
			MoveChild(bolsao, 0);

			bolsao.CentroInicial = centro;
			bolsao.Entrar(zona.Seed);   // a seed aqui e o ID DO MAJIN: identidade, nao geracao

			_colisao = bolsao.Colisao;
			_veu.Mapa = bolsao.Sombra ?? bolsao.Colisao;
			_veu.Colisao = bolsao.Colisao;
			_camadas = CamadasDoCenario(bolsao);
			// O GANCHO DO PEDACO ENTRA DEPOIS DAS CAMADAS -- ver o mesmo par no ramo da nave.
			bolsao.PedacoPintado -= ReaplicarEstragoNoPedaco;
			bolsao.PedacoPintado += ReaplicarEstragoNoPedaco;
			if (_local != null) _local.Mapa = _colisao;
			DesenharObras();
			DesenharEsferas();
			ReaplicarEstrago();
			ReaplicarBlocos();
			SomDoLugar("", zona.Name, zona);
			if (arena422 || aventura412) return;
			GD.Print($"[world] zona: INTERIOR do Majin #{zona.Seed} "
					 + $"({Jandirus.Core.World.InteriorDoMajin.Lado}x{Jandirus.Core.World.InteriorDoMajin.Lado})");
			Chat.Sistema("você está DENTRO de quem te absorveu. Vença a imagem dele pra sair.");
			return;
		}

		// PLANETA GERADO: nao ha cena no catalogo, e nem deveria haver -- ele nasce da seed.
		// Este ramo tem que vir ANTES da consulta ao catalogo, senao a zona cai no aviso de
		// "sem cena" e o jogador pousa num chao provisorio em vez do planeta dele.
		if (zona.Kind == Jandirus.Core.World.ZoneKey.KindProcedural)
		{
			// O NOME DA FICHA E O QUE SE MOSTRA (o batizado, se houver): sem ele a linha de chegada dizia
			// "Planeta" pra todo mundo gerado.
			var gerado = new PlanetaProcedural
			{
				Name = "Planeta",
				NomeDoPlaneta = GameClient.Instance?.NomeDaZona(zona) ?? zona.Name,
			};
			// MESMO LUGAR DA CENA PRE-FEITA (`_zonaAtual`): e o que garante que a proxima troca de
			// zona derrube o planeta gerado junto, pelo caminho que ja existe. Pendurar num no
			// paralelo deixaria o mundo antigo desenhado por baixo do novo.
			_zonaAtual = gerado;
			_zonaDoAtual = zona;   // a chave do cache: ver o comentario no ramo pre-feito
			AddChild(gerado);
			MoveChild(gerado, 0);   // atras dos atores, como a cena pre-feita

			// ONDE MONTAR O CHAO, antes de gerar: o planeta so pinta o que a camera alcanca, e a
			// camera ainda esta no mapa de onde o jogador saiu (ver o parametro `centro`).
			gerado.CentroInicial = centro;
			gerado.Entrar(zona.Seed);   // e a seed do SERVIDOR que decide o mundo

			_colisao = gerado.Colisao;
			_veu.Mapa = gerado.Sombra ?? gerado.Colisao;
			_veu.Colisao = gerado.Colisao;
			_camadas = CamadasDoCenario(gerado);
			// ============================ O GANCHO DO PEDACO ENTRA DEPOIS DAS CAMADAS ============================
			// Ele era assinado ANTES do `Entrar`/`Semear`, e a montagem inicial pinta pedacos na hora
			// (`Urgente`): cada `PedacoPintado` reaplicava o estrago com `_camadas` e `_colisao`
			// ainda apontando pra zona ANTERIOR -- abria buracos e colisao nas coordenadas da zona nova
			// dentro do mapa velho, que fica cacheado. Os pedacos da chegada sao cobertos pelo
			// `ReaplicarEstrago()` do fim do ramo; o gancho so precisa dos pedacos que entram DEPOIS.
			// ====================================================================================================
			gerado.PedacoPintado -= ReaplicarEstragoNoPedaco;
			gerado.PedacoPintado += ReaplicarEstragoNoPedaco;
			if (_local != null) _local.Mapa = _colisao;
			DesenharObras();
			DesenharEsferas();
			ReaplicarEstrago();
			ReaplicarBlocos();
			// (2026-12-01, o pedido 275) a lava do Vulcanico ilumina em volta: uma luz por bloco de 64 celulas com lava ao alcance, com a
			// mascara do terreno. Ver `LuzDaLava`.
			LuzDaLava.Acender(_luzDoMundo, gerado.Terreno);
			SomDoLugar("", zona.Name, zona);
			GD.Print($"[world] zona GERADA: {gerado.Ficha()}");
			Chat.Sistema(gerado.Ficha());
			return;
		}

		ZoneEntry? e = _catalogo?.Get(zona);
		if (e == null || !ResourceLoader.Exists(e.Cena))
		{
			GD.PushWarning($"[world] sem cena pra zona '{zona}' -- usando o chao provisorio");
			_colisao = null;
			if (_local != null) _local.Mapa = null;
			_zonaDoAtual = zona;   // a quarta saida: ver o comentario no ramo pre-feito
			return;
		}

		ulong tLoad = Time.GetTicksUsec();

		// AINDA VIVO? Entao nao ha o que ler nem instanciar -- so recolocar na arvore.
		bool jaNaArvore = false;
		if (_zonasVivas.Remove(zona, out Node2D? guardado) && GodotObject.IsInstanceValid(guardado))
		{
			_ordemDoCache.Remove(zona);
			_zonaAtual = guardado;

			// ELA NUNCA SAIU DA ARVORE (ver `GuardarZonaAtual`): voltar e so reacender. Sem isto o
			// `AddChild` la embaixo reclamaria de um node que ja tem pai.
			jaNaArvore = guardado.GetParent() == this;
			if (jaNaArvore)
			{
				guardado.Visible = true;
				guardado.ProcessMode = ProcessModeEnum.Inherit;
			}

			GD.Print($"[perf] {e.Zona}: DA MEMORIA em {(Time.GetTicksUsec() - tLoad) / 1000.0:0.0} ms");
		}
		else
		{
			if (!_cenas.TryGetValue(e.Cena, out PackedScene? cena))
			{
				cena = ResourceLoader.Load<PackedScene>(e.Cena);
				_cenas[e.Cena] = cena;   // segura a referencia: e isto que mantem o recurso cacheado
			}
			ulong tInst = Time.GetTicksUsec();
			_zonaAtual = cena.Instantiate<Node2D>();
			GD.Print($"[perf] {e.Zona}: load {(tInst - tLoad) / 1000.0:0.0} ms"
					 + $" | instantiate {(Time.GetTicksUsec() - tInst) / 1000.0:0.0} ms");
		}

		// SEM z_index PROPRIO. Um z fixo separaria a cena dos atores em duas camadas estanques
		// e a arvore voltaria a ficar sempre na frente (ou sempre atras) do personagem. Quem
		// decide e o Y, e pra isso os dois precisam viver no MESMO z.
		//
		// O MoveChild(_, 0) NAO E ENFEITE: o AddChild poe no FIM da lista, e com YSortEnabled o
		// indice do filho e o desempate quando o Y empata -- sem ele o cenario inteiro desenha na
		// frente dos personagens. Vale igual pro caminho do cache.
		if (!jaNaArvore) AddChild(_zonaAtual);

		// O `MoveChild(_, 0)` VALE PROS DOIS CAMINHOS. Com `YSortEnabled`, o indice do filho e o
		// desempate quando o Y empata -- e as zonas escondidas no cache continuam na lista, entao
		// a que volta precisa ser reposta na frente ou o cenario desenha por cima dos corpos.
		MoveChild(_zonaAtual, 0);

		_zonaDoAtual = zona;

		// ============================ O CENARIO ENTRA AGORA, E SO O PEDACO DAQUI ============================
		// As camadas da cena vem VAZIAS: as celulas moram no `.pedacos` e chegam em blocos de 64x64
		// conforme a camera anda (ver `PlanetaPreFeito.Semear` e `PintorDePedacos`). Era isto ou
		// continuar pagando 708 ms de montagem no primeiro quadro toda vez que alguem troca de mapa.
		//
		// REASSINAR TODA VEZ, tirando antes: uma zona que volta do cache passa por aqui de novo, e
		// sem o `-=` o estrago seria reaplicado uma vez por visita acumulada.
		ulong tPed = Time.GetTicksUsec();
		if (_zonaAtual is PlanetaPreFeito pre)
		{
			// O VAZIO EM VOLTA -- so a Sala do Tempo. Fora do retangulo do mapa o pintor repete o
			// chao branco ate onde a camera for (ver `PlanetaPreFeito.FonteComVazio`), e quem diz
			// que este lugar nao tem beirada e o MESMO `SalaDoTempo` que a colisao pergunta logo
			// abaixo -- se os dois discordassem, o chao apareceria onde o corpo nao pode andar.
			pre.Semear(e.Pedacos, centro,
					   Jandirus.Core.World.SalaDoTempo.SemBorda(e.Zona) ? new Vector2I(e.W, e.H) : null, e.Zona,
					   Jandirus.Core.World.Espaco.EhPlaneta(zona) ? new Vector2I(e.W, e.H) : default);
			GD.Print($"[perf] {e.Zona}: {pre.PedacosVivos} pedaco(s) montado(s) na chegada");
		}

		ulong tCol = Time.GetTicksUsec();

		// A MESMA colisao que o servidor usa. Sem ela o cliente atravessa parede, o servidor
		// recusa e devolve correcao -- e e ESSA briga que faz o personagem tremer no muro.
		_colisao = MapaCacheado(e.Colisao, e.Zona, e.CaminhoDaAgua, e.CaminhoDaNuvem, e.CaminhoDoDentro);
		// (2026-12-18, o pedido 429) No retorno do cache, esconder o palco ate o retrato confirmar a existencia neste wipe.
		if (zona.Equals(ArenaCell429.Terra) && !ORetratoEDesteChao()) AplicarArenaCell429(0);
		if (_colisao == null) GD.PushWarning($"[world] zona '{zona}' sem colisao: da pra atravessar parede");
		LacrarPassagens(e, _colisao);
		if (_local != null) _local.Mapa = _colisao;

		// O TETO DESTA ZONA, do plano que acabou de ser lido. ANTES do `ReaplicarEstrago` la embaixo:
		// e ele que desconta, celula a celula, o que ja tinha caido.
		_teto.Montar(_colisao);

		// O QUE CEGA e outro mapa: parede e porta cegam, arvore e cerca nao (ver MapConverter).
		_veu.Mapa = MapaCacheado(e.Visao, e.Zona);
		_veu.Colisao = _colisao;
		_camadas = CamadasDoCenario(_zonaAtual);
		if (_veu.Mapa == null) GD.PushWarning($"[world] zona '{zona}' sem mapa de visao: parede nao esconde nada");

		// O GANCHO DO PEDACO ENTRA DEPOIS DAS CAMADAS -- ver a nota nos outros tres ramos. E REASSINADO
		// toda vez, tirando antes: uma zona que volta do cache passa por aqui de novo, e sem o `-=` o
		// estrago seria reaplicado uma vez por visita acumulada.
		if (_zonaAtual is PlanetaPreFeito preMontado)
		{
			preMontado.PedacoPintado -= ReaplicarEstragoNoPedaco;
			preMontado.PedacoPintado += ReaplicarEstragoNoPedaco;
		}

		MontarPortas(e);

		// AS CONSTRUCOES TAMBEM, e isto CONSERTA UM DEFEITO ANTIGO: `DesenharObras` so rodava no
		// evento `ObrasMudaram`, e no login o pacote de construcoes chega ANTES de o `World`
		// existir (o servidor manda antes do `JoinAccepted`, de proposito). Ou seja: quem entrava
		// num planeta com construcoes de pe nao via NENHUMA delas ate alguem erguer ou aparafusar
		// outra. Passou despercebido enquanto elas eram so desenho; agora que elas viram parede,
		// seria o cliente atravessando o que o servidor barra.
		DesenharObras();

		// ...E AS ESFERAS, PELO MESMO MOTIVO ESCRITO ACIMA: o pacote delas tambem chega antes de o
		// `World` existir, entao sem esta linha quem entra num planeta com as sete espalhadas nao ve
		// nenhuma ate alguem pegar ou largar uma. Vale nos QUATRO ramos de zona, e por isso ela esta
		// nos quatro -- foi exatamente um ramo esquecido que gerou o defeito do `ReaplicarEstrago`
		// descrito logo abaixo.
		DesenharEsferas();

		// E O ESTRAGO QUE JA ESTAVA FEITO. Este ramo -- o do planeta PRE-FEITO, que e onde se joga
		// -- era o unico dos quatro que NAO reaplicava. O metodo existe justamente porque a versao
		// anterior disto era um `foreach` solto que caiu no ramo errado; ele foi extraido, ganhou o
		// comentario explicando o tombo... e continuou sendo chamado so no ramo do planeta gerado.
		//
		// O sintoma e o desync de mapa que o dono fotografou: o servidor tem buraco onde o cliente
		// desenha parede, os dois discordam sobre onde da pra andar, e o corpo treme no muro.
		ReaplicarEstrago();
		ReaplicarBlocos();
		// A CENA QUE VOLTA DO CACHE JA ESTA PINTADA e nao dispara `PedacoPintado`: os tiles altos dela sao
		// anotados aqui, de uma vez (so as celulas que o mapa trouxe sob teto sao visitadas).
		AnotarAltosSobTeto(null);
		VerACasaDoBairro();

		GD.Print($"[world] zona carregada: {e.Zona} (z{e.Z}, {e.W}x{e.H})"
				 + (_colisao != null ? " com colisao" : " SEM colisao"));
		Chat.Sistema($"voce esta em {GameClient.Instance?.NomeDaZona(zona) ?? e.Zona}.");

		// o som do LUGAR: vento, mar, cidade, e o tema da zona. Troca junto com o planeta -- ver `SomDoLugar`.
		SomDoLugar(Trilha.AmbienteDe(e.Zona), e.Zona, zona);

		ulong tLuz = Time.GetTicksUsec();
		// fogueiras e tochas do planeta novo, as do `.luz` (as do anterior somem junto com ele); a lava acende logo abaixo, pela `LuzDaLava`
		_luzDoMundo.CarregarLuzes(e.Luzes);

		// E O INDICE DE TILES, que a destruicao de cenario precisa. Aqui, e nao na primeira celula
		// que cai: la ele cairia no meio do quadro do primeiro golpe pesado da partida.
		CarregarIndiceDeTiles();
		// (2026-12-01, o pedido 275) E A LAVA DO MAPA ILUMINA EM VOLTA: uma luz por bloco de 64 celulas com lava ao alcance, com a mascara
		// das celulas de lava do `.pedacos` que a cena ja leu. Depois do indice, que diz pelo nome quais fontes sao lava; o tamanho do mapa
		// decide a resolucao e corta os blocos na borda; o custo entra no "luzes" da linha abaixo.
		LuzDaLava.Acender(_luzDoMundo, (_zonaAtual as PlanetaPreFeito)?.Pedacos, _indice, e.W, e.H);
		GD.Print($"[perf] {e.Zona}: pedacos {(tCol - tPed) / 1000.0:0.0} ms"
				 + $" | mapas {(tLuz - tCol) / 1000.0:0.0} ms | luzes {(Time.GetTicksUsec() - tLuz) / 1000.0:0.0} ms"
				 + $" | TOTAL {(Time.GetTicksUsec() - tLoad) / 1000.0:0.0} ms");

		// E AGORA O QUE VEM DEPOIS. Ver `_fimDaCarga`: o desenho do tilemap so e montado no
		// primeiro quadro, e e ali que a janela congela.
		_fimDaCarga = Time.GetTicksUsec();
		_zonaMedida = e.Zona;
	}

	/// <summary>
	/// DEFEITO INJETADO (bancada): a zona que sai SOBRESCREVE no cache a que ja estava sob a mesma chave,
	/// sem libera-la -- o estado de antes de 2026-10-09. Cada segunda saida da MESMA zona gerada (nave,
	/// mente, interior do Majin, planeta sorteado) abandona um `PlanetaProcedural` escondido na arvore, e
	/// a conta de orfaos da `--diagcachezona` tem de crescer um por volta. Lida pela propria linha do
	/// conserto, no <see cref="GuardarZonaAtual"/>.
	/// </summary>
	public static bool ZonaRepetidaSemSoltarDeTeste;

	/// <summary>
	/// SAI DA ZONA ATUAL guardando-a viva, se couber no cache.
	///
	/// `RemoveChild` e nao `QueueFree`: fora da arvore o node nao processa nada (a SceneTree so
	/// chama `_Process` em quem esta nela) e o TileMapLayer solta sozinho, no `EXIT_TREE`, os
	/// canvas items de render e os occluders. Ou seja, guardar custa RAM e nao custa CPU nem GPU.
	///
	/// QUEM SAI DO CACHE E LIBERADO NA HORA, com `Free()` e nao `QueueFree()`: um node sem pai e
	/// sem arvore e ORFAO -- nada o coleta, e o GC do C# tambem nao (pra um node comum o Dispose
	/// so solta o involucro gerenciado). Esquecer isso e vazar dezenas de MB por troca de zona.
	/// </summary>
	private void GuardarZonaAtual()
	{
		// OS TILES ALTOS QUE O BREU ESCONDEU VOLTAM ANTES DE A CENA IR PRO CACHE: ela e a MESMA instancia
		// que volta na proxima visita, e guardada com a cama apagada voltaria sem a cama.
		SoltarAltosSobTeto();
		// (2026-12-15, o pedido 393) A cena volta para o cache com todas as fachadas, mesmo se o morador saiu pelo teleporte.
		if (_zonaAtual is PlanetaPreFeito pre)
		{
			pre.VisitarCasa(null);
			pre.SoltarImagem459();
			pre.Porta459 -= AoMudarPorta459;
			pre.PerfisMudaram459 -= _veu.Invalidar;
			pre.PedacoPintado -= ReaplicarEstragoNoPedaco;
		}

		if (_zonaAtual == null) return;

		ulong tSai = Time.GetTicksUsec();

		Node2D saindo = _zonaAtual;
		ZoneKey chave = _zonaDoAtual;
		_zonaAtual = null;

		// zona sem chave util (o mundo ainda nao entrou em nenhuma): nao da pra cachear
		if (chave.Hash == 0) { RemoveChild(saindo); saindo.Free(); return; }

		// ============================ SAIR DA ARVORE CUSTA CARO, E NAO PRECISAVA ============================
		// `RemoveChild` dispara `EXIT_TREE` no planeta inteiro, e um `TileMapLayer` de 500x500 solta
		// ali TODOS os canvas items de render e os occluders -- centenas de milhares deles. Voltar
		// pra zona reconstroi tudo de novo. Era o custo que nao aparecia em medicao nenhuma: os
		// marcos de `CarregarZona` comecam DEPOIS desta funcao, e o modo headless nem desenha.
		//
		// O cache ja aceitava o preco de manter a zona VIVA em memoria. Manter tambem NA ARVORE, so
		// que invisivel e sem processar, custa a mesma RAM e economiza os dois lados da conta: nao
		// desmonta ao sair, nao remonta ao voltar.
		//
		// INVISIVEL NAO DESENHA E NAO OCLUI: a visibilidade do Godot desce pela arvore inteira, e
		// occluder de node escondido nao entra no calculo de luz.
		// ====================================================================================================
		saindo.Visible = false;
		saindo.ProcessMode = ProcessModeEnum.Disabled;

		// ============================ A CHAVE JA TINHA UM NODE? ELE SAI AGORA ============================
		// So o ramo da cena PRE-FEITA tira o guardado do dicionario ao entrar -- ele o REUSA. Os quatro ramos
		// que montam um `PlanetaProcedural` (nave, mente, interior do Majin, mundo sorteado) criam um node
		// NOVO a cada entrada e deixam o guardado da visita anterior onde estava. Na segunda saida da mesma
		// zona a linha de baixo trocava a referencia, e o antigo perdia o unico dono que tinha: seguia filho
		// do `World`, escondido e sem processar, ate o mundo inteiro morrer -- fora da fila do teto, da
		// varredura do `_ExitTree` e do cenario refeito, que so alcancam o que esta no dicionario.
		//
		// MEDIDO (`--diagcachezona`, 2026-10-09): cinco idas e voltas a mente deixavam os `PlanetaProcedural`
		// filhos do World em 1, 2, 3, 4, 5 -- quatro orfaos, 6,0 MB de memoria nativa cada um -- e cada
		// pouso repetido no mesmo mundo sorteado deixava mais um (7,2 MB com janela, num mundo de 223x223).
		// Com esta linha a conta fica parada em 1 e a memoria tambem (+0,3 MB em quatro voltas). O PRECO e
		// soltar o node velho na saida seguinte: 6 a 10 ms, por baixo da tela de carregamento.
		//
		// AQUI, E NAO NOS QUATRO RAMOS: esta e a unica linha por onde TODA zona passa ao sair, entao o quinto
		// ramo gerado que nascer ja esta coberto -- foi um ramo esquecido que fez o defeito do
		// `ReaplicarEstrago`. A outra saida era os ramos gerados REUSAREM o guardado, e ela e a mudanca
		// maior: o `PlanetaProcedural` le o `SemBorda` e o `CentroInicial` no nascimento, e um node
		// reaproveitado voltaria com os pedacos pintados em volta do ponto da visita anterior.
		//
		// A CENA PRE-FEITA NAO MUDA: a chave dela sai do dicionario na ENTRADA (`CarregarZona`), entao aqui
		// nao ha nada sob ela -- e, se houvesse, seria o MESMO node, que o `!= saindo` poupa.
		// ====================================================================================================
		if (!ZonaRepetidaSemSoltarDeTeste
			&& _zonasVivas.TryGetValue(chave, out Node2D? repetida) && repetida != saindo
			&& GodotObject.IsInstanceValid(repetida))
		{
			SoltarDaArvore(repetida);
			repetida.Free();
		}

		_zonasVivas[chave] = saindo;
		_ordemDoCache.Remove(chave);
		_ordemDoCache.Add(chave);

		while (_ordemDoCache.Count > TetoDoCache)
		{
			ZoneKey velha = _ordemDoCache[0];
			_ordemDoCache.RemoveAt(0);
			if (_zonasVivas.Remove(velha, out Node2D? no) && GodotObject.IsInstanceValid(no))
			{
				// SO QUEM SAI DO CACHE PAGA O DESMONTE -- e ai ele e inevitavel, porque a zona vai
				// mesmo embora. Uma vez a cada `TetoDoCache` trocas, em vez de a cada troca.
				SoltarDaArvore(no);
				no.Free();
			}
		}

		double ms = (Time.GetTicksUsec() - tSai) / 1000.0;
		if (ms > 5) GD.Print($"[perf] saindo de {chave.Name}: {ms:0.0} ms");
	}

	/// <summary>
	/// TIRA A ZONA DA ARVORE antes de liberar.
	///
	/// Desde que o cache passou a guardar as zonas DENTRO da arvore (escondidas), todo `Free()`
	/// precisa saber que pode haver um pai. O Godot desliga sozinho, mas fazer isso explicitamente
	/// e o que impede o proximo leitor de achar que zona guardada esta fora da arvore -- que era
	/// verdade ate aqui e deixou de ser.
	/// </summary>
	private void SoltarDaArvore(Node no)
	{
		if (no.GetParent() == this) RemoveChild(no);
	}

	/// <summary>
	/// O `.col` e o `.vis` de uma zona -- lidos UMA vez por sessao.
	///
	/// Sao 312 KB por zona que nunca mudam em runtime, e o caminho antigo relia os dois do disco a
	/// cada entrada. Custa pouco (0,3 ms medidos) e nao ha razao nenhuma pra pagar de novo; as 40
	/// zonas juntas dao ~12 MB.
	/// </summary>
	/// <param name="agua">
	/// O `.agua` desta zona -- a TERCEIRA classe de celula (ver `ClasseDeAgua`). Vazio pro mapa de
	/// VISAO, e nao por esquecimento: agua nao cega (nenhum turf de agua do DM declara `opacity`),
	/// entao carrega-la no `.vis` poria leque preto de muro em cada lago.
	///
	/// E ELE ENTRA AQUI, junto da leitura, pelo MESMO motivo que o `SemBorda`: o mapa e cacheado
	/// por sessao, e um caminho que carregasse sem a agua deixaria a copia seca guardada pra
	/// sempre -- com o cliente deixando andar sobre o lago e o servidor puxando de volta.
	/// </param>
	/// <summary>
	/// AS BOCAS DAS PASSAGENS FICAM LACRADAS TAMBEM AQUI, pela mesma lista que o servidor le.
	///
	/// O corpo previsto pelo cliente para na borda da boca exatamente onde o servidor para; sem
	/// isto ele entraria no desenho da caverna (que fica na fileira da parede) e levaria correcao a
	/// cada tique ate a viagem. Idempotente de proposito: o mapa e cacheado por arquivo e a zona
	/// passa por aqui a cada visita. Ver `ZoneCollision.Selar` e `GameServer.CarregarPassagens`.
	/// </summary>
	private static void LacrarPassagens(ZoneEntry e, ZoneCollision? mapa)
	{
		if (mapa == null || e.PassagensArq.Length == 0) return;
		if (e.Passagens.Count == 0 && Godot.FileAccess.FileExists(e.PassagensArq))
			e.Passagens = Passagem.Parse(Godot.FileAccess.GetFileAsString(e.PassagensArq));
		foreach (Passagem p in e.Passagens) mapa.Selar(p.X, p.Y);
	}

	private ZoneCollision? MapaCacheado(string caminho, string zona = "", string agua = "",
										string nuvem = "", string dentro = "")
	{
		if (_mapas.TryGetValue(caminho, out ZoneCollision? m)) return m;
		m = Godot.FileAccess.FileExists(caminho)
			? ZoneCollision.Load(Godot.FileAccess.GetFileAsBytes(caminho))
			: null;

		// zona sem `.agua` e zona SECA -- e isso e a verdade em boa parte dos andares
		if (m != null && agua.Length > 0 && Godot.FileAccess.FileExists(agua))
			m.CarregarAgua(Godot.FileAccess.GetFileAsBytes(agua));

		// ZONA SEM `.nuvem` E ZONA SEM CEU -- e isso e a verdade em 35 dos 40 andares.
		//
		// ENTRA AQUI PELO MESMO MOTIVO QUE A AGUA E O `SemBorda`: o mapa e cacheado por sessao, e um
		// caminho que carregasse sem a nuvem deixaria a copia errada guardada pra sempre. O sintoma
		// seria o classico -- o cliente deixando andar por cima do ceu do Templo e o servidor
		// puxando de volta, o corpo tremendo na costura.
		//
		// O NOME DA ZONA VAI JUNTO e nao um `bool`: quem decide se esta nuvem derruba ou barra e o
		// `ClasseDeNuvem`, num lugar so. O servidor faz a MESMA chamada em `CarregarZonas` -- as duas
		// pontas leem o mesmo arquivo e derivam a mesma regra, que e a unica forma de nao discordarem.
		if (m != null && nuvem.Length > 0 && Godot.FileAccess.FileExists(nuvem))
			m.CarregarNuvem(Godot.FileAccess.GetFileAsBytes(nuvem), zona);

		// ZONA SEM `.dentro` E ZONA SEM INTERIOR -- a verdade em metade dos andares. E o que nasce
		// SOB TETO (a area `Inside` do DM), e entra aqui pelo motivo da agua e da nuvem: o mapa e
		// cacheado por sessao, e uma copia lida sem o plano ficaria guardada sem ele pra sempre. O
		// servidor le o MESMO arquivo em `CarregarZonas` pra regra (a lua, o raio); aqui ele serve o
		// desenho -- ver `TetoDaZona`.
		if (m != null && dentro.Length > 0 && Godot.FileAccess.FileExists(dentro))
			m.CarregarDentro(Godot.FileAccess.GetFileAsBytes(dentro));

		// ZONA SEM BEIRADA: fora do bitset e chao, e nao o fim do mundo (ver `ZoneCollision.SemBorda`).
		// O bit e ligado AQUI, junto da leitura, e nao no chamador -- o mapa e cacheado por sessao,
		// e um caminho que carregasse sem ligar o bit deixaria a copia errada guardada pra sempre.
		//
		// AS DUAS PONTAS PERGUNTAM AO MESMO `SalaDoTempo`: o servidor faz o mesmo em `CarregarZonas`.
		// Se so uma ligasse, o cliente andaria pelo vazio e o servidor puxaria de volta -- o corpo
		// tremendo na costura, que e o modo de falha classico de regra de colisao duplicada.
		if (m != null && Jandirus.Core.World.SalaDoTempo.SemBorda(zona)) m.SemBorda = true;
		// (2026-10-26) E O OUTRO MUNDO, onde a parede barra quem voa alto -- a MESMA pergunta do servidor (`Alem.ParedeBarraQuemVoa`), senao
		// o cliente passaria voando por cima do muro e o servidor puxaria de volta.
		if (m != null && Jandirus.Core.World.Alem.ParedeBarraQuemVoa(zona)) m.ParedeBarraQuemVoa = true;

		m?.CarimbarBairros(zona);
		_mapas[caminho] = m;
		return m;
	}

	/// <summary>
	/// NENHUMA PORTA DE MAPA NA CENA: a leva da zona anterior sai inteira. Chamado no comeco do `CarregarZona`,
	/// antes de qualquer ramo -- a porta mora fora da cena da zona (`_portas`), e nao sai com ela.
	/// </summary>
	private void TirarAsPortasDoMapa()
	{
		foreach (Porta p in _portasPorCelula.Values)
			if (GodotObject.IsInstanceValid(p)) p.QueueFree();
		_portasPorCelula.Clear();
	}

	/// <summary>
	/// AS PORTAS DA ZONA: uma leva de nodes, trocada inteira a cada entrada (a de antes ja saiu no
	/// comeco do `CarregarZona`, em <see cref="TirarAsPortasDoMapa"/>).
	///
	/// TODAS NASCEM FECHADAS, e o `.col`/`.vis` da zona volta ao estado de arquivo. E o que impede
	/// a porta de ficar aberta pra sempre: os dois mapas sao CACHEADOS por sessao, entao sem este
	/// `FecharTudo` a abertura da visita passada sobreviveria a viagem ao outro planeta. Logo depois
	/// o servidor manda a lista do que esta aberto AGORA (ver `GameServer.MandarPortas`).
	/// </summary>
	private void MontarPortas(ZoneEntry e)
	{
		_colisao?.FecharTudo();
		_veu.Mapa?.FecharTudo();
		_veu.InvalidarOComodo();

		// (2026-12-15, o pedido 393) Portas do arquivo e dos bairros usam os mesmos nodes e os mesmos pacotes.
		List<PortaDoMapa> portas = e.Portas.Length > 0 && Godot.FileAccess.FileExists(e.Portas)
			? PortasDaZona.Parse(Godot.FileAccess.GetFileAsString(e.Portas)) : [];
		foreach (PortaDoMapa d in portas)
		{
			if (!ResourceLoader.Exists(d.Arte)) continue;
			Porta p = Porta.Criar(d);
			_portas.AddChild(p);
			_portasPorCelula[(d.X, d.Y)] = p;
			// (2026-12-18, o pedido 445) Vale tambem para o retorno a um planeta em cache.
			if (_zonaAtual is PlanetaPreFeito pre445) MostrarPorta445(pre445, Bairros.CasaEm(e.Zona, d.X, d.Y));
		}

		// (2026-12-20, o pedido 459) O primeiro enquadramento ja saiu no Urgente. Acompanhar os seguintes.
		if (_zonaAtual is PlanetaPreFeito pre && Bairros.De(e.Zona).Count > 0)
		{
			pre.Porta459 -= AoMudarPorta459;
			pre.Porta459 += AoMudarPorta459;
			pre.PerfisMudaram459 -= _veu.Invalidar;
			pre.PerfisMudaram459 += _veu.Invalidar;
			foreach (var porta in pre.PortasVivas459.Values) AoMudarPorta459(porta, true);
		}

		// (2026-12-15, o pedido 393) A zona pode ter terminado de carregar depois do retrato. O estrago ainda vem por cima.
		if (GameClient.Instance is { } cli && cli.Zone.Name == e.Zona && Bairros.De(e.Zona).Count > 0)
			foreach (var (x, y) in cli.PortasAbertasNoMapa)
				if (Bairros.CasaEm(e.Zona, x, y)?.Porta == (x, y))
				{
					_colisao?.Abrir(x, y);
					_veu.Mapa?.Abrir(x, y);
				}
	}

	// (2026-12-20, o pedido 459) A passagem e a visao continuam sincronizadas mesmo sem o no da porta.
	private void AoMudarPorta459(PortaDoMapa d, bool montar)
	{
		var xy = (d.X, d.Y);
		if (!montar)
		{
			if (_portasPorCelula.Remove(xy, out var velha) && IsInstanceValid(velha))
			{
				velha.Visible = false;
				velha.QueueFree();
			}
			return;
		}
		if (_zonaAtual is not PlanetaPreFeito pre || _portasPorCelula.ContainsKey(xy) || !ResourceLoader.Exists(d.Arte)) return;
		if (ORetratoEDesteChao() && GameClient.Instance!.CenarioCaido.Contains(xy)) return;
		var porta = Porta.Criar(d);
		_portas.AddChild(porta);
		_portasPorCelula[xy] = porta;
		if (GameClient.Instance is { } cli && cli.Zone.Name == _zonaDoAtual.Name && cli.PortasAbertasNoMapa.Contains(xy))
			porta.Definir(aberta: true, animar: false);
		MostrarPorta445(pre, Bairros.CasaEm(_zonaDoAtual.Name, d.X, d.Y));
	}

	/// <summary>
	/// O SERVIDOR DISSE que porta abriu ou fechou. Com <paramref name="completo"/>, a lista e o
	/// estado INTEIRO da zona -- tudo que nao estiver nela esta fechado.
	///
	/// ABRIR MEXE NOS DOIS MAPAS, e por dois motivos diferentes: o `.col` porque a porta deixa de
	/// barrar o corpo, e o `.vis` porque ela deixa de barrar a vista. Esquecer o segundo daria uma
	/// porta que se atravessa mas que continua projetando sombra de muro.
	/// </summary>
	private void AoMudarPortas(bool completo, List<(int X, int Y, bool Aberta)> portas)
	{
		if (completo)
		{
			_colisao?.FecharTudo();
			_veu.Mapa?.FecharTudo();
			foreach (Porta p in _portasPorCelula.Values) p.Definir(aberta: false, animar: false);
		}

		foreach ((int x, int y, bool aberta) in portas)
		{
			// A PORTA DERRUBADA NAO SE FECHA: a celula dela esta aberta pelo estrago, na mesma camada.
			if (aberta) { _colisao?.Abrir(x, y); _veu.Mapa?.Abrir(x, y); }
			else if (GameClient.Instance?.CenarioCaido.Contains((x, y)) != true) { _colisao?.Fechar(x, y); _veu.Mapa?.Fechar(x, y); }

			// SEM ANIMACAO no pacote completo: uma porta que ja estava aberta antes de eu chegar
			// nao deve abrir de novo na minha frente.
			if (_portasPorCelula.TryGetValue((x, y), out Porta? porta) && GodotObject.IsInstanceValid(porta))
				porta.Definir(aberta, animar: !completo);
		}

		// A SOMBRA E DO MAPA, E O MAPA ACABOU DE MUDAR. O leque so e refeito quando o olho ou a tela se
		// mexem, entao quem estava PARADO olhando pra dentro de uma casa continuava com o cone de luz
		// aceso depois de a porta fechar -- ate dar um passo. Com o interior virando breu, esse resto de
		// leque era uma janela aberta pra dentro. (O cenario que cai ja fazia isto: `AplicarEstrago`.)
		//
		// E O COMODO DO OLHO VAI JUNTO: a porta aberta liga dois comodos, e a que fecha os separa.
		_veu.InvalidarOComodo();
	}

	/// <summary>
	/// UMA CELULA DO CENARIO CAIU -- o corpo arremessado derrubou a parede.
	///
	/// No original o turf destruido e SUBSTITUIDO por `/turf/Ground/Ground8` (chao liso): destruir
	/// nao abre buraco, aplaina. Aqui e o mesmo: a celula some das camadas de DECOR e OBJETOS (que
	/// e onde muro, arvore e cerca moram) e o chao que ja estava embaixo aparece.
	///
	/// A CENA E CACHEADA entre visitas, entao apagar celula nela sobrevive a saida do planeta -- e
	/// aqui isso e o COMPORTAMENTO CERTO, nao um vazamento: o que caiu ficou caido. O servidor
	/// guarda a mesma lista e a reenvia a quem chega (`MandarCenario`), entao quem entra depois ve
	/// o mesmo estrago. O mapa so volta ao normal quando o servidor reinicia, como no BYOND.
	/// </summary>
	/// <summary>
	/// O TILE QUE FICA NO LUGAR do que foi destruido: `/turf/Ground/Ground8`, o mesmo do DM.
	///
	/// Sai do `tiles.json` -- o indice que o conversor de mapa ja publica com a fonte e a
	/// coordenada de cada estado. Procurar pelo NOME em vez de fixar numeros e o que faz isto
	/// sobreviver a proxima reconversao: os ids de fonte sao atribuidos por ordem de descoberta e
	/// mudam quando um mapa muda.
	/// </summary>
	private (int Fonte, Vector2I Coord)? ChaoDestruido()
	{
		if (_chaoDestruido.HasValue) return _chaoDestruido;
		CarregarIndiceDeTiles();
		if (_indice!.Achar("Ground", "Ground8") is not { } t) return null;
		_chaoDestruido = (t.Fonte, new Vector2I(t.X, t.Y));
		return _chaoDestruido;
	}

	/// <summary>
	/// LE O INDICE DE TILES, uma vez por sessao.
	///
	/// ============================ FORA DO QUADRO DA BRIGA ============================
	/// Sao 87 KB de JSON. Ele era lido PREGUICOSAMENTE, na primeira celula de cenario destruida da
	/// sessao -- ou seja, dentro do mesmo quadro em que a poeira, a faisca e o tremor estao sendo
	/// criados, no primeiro golpe pesado da partida. Um engasgo unico, mas exatamente no pior
	/// instante possivel.
	///
	/// Agora sai junto com a zona, onde ja se paga o carregamento de tudo o mais.
	/// ================================================================================
	/// </summary>
	private void CarregarIndiceDeTiles()
	{
		const string indice = "res://Assets/Data/tiles.json";
		_indice ??= Jandirus.Core.World.CatalogoDeTiles.Parse(
			Godot.FileAccess.FileExists(indice) ? Godot.FileAccess.GetFileAsString(indice) : "");
	}

	private Jandirus.Core.World.CatalogoDeTiles? _indice;

	private (int Fonte, Vector2I Coord)? _chaoDestruido;

	private void AoCairCenario(int cx, int cy)
	{
		// SO SE O CHAO EM QUE ELA CAIU E O QUE ESTA MONTADO. Na troca de mapa o `ZoneChanged` chega
		// e a montagem e diferida pela tela de carregamento; uma celula que caia nesse intervalo e
		// da zona NOVA, e aplica-la agora furaria as camadas da zona VELHA (que fica cacheada, com
		// o buraco). Ela ja esta na lista: a montagem a reaplica.
		if (!ORetratoEDesteChao()) return;
		AplicarEstrago(cx, cy, poeira: true, invalidar: true);
	}

	/// <summary>
	/// O RETRATO DA ZONA CHEGOU. Se o chao dele ja esta montado, aplica agora -- sem poeira, e o
	/// leque de visao se refaz uma vez. Se nao, a montagem aplica (`CarregarZona` chama
	/// <see cref="ReaplicarEstrago()"/> no fim de cada ramo).
	/// </summary>
	private void AoChegarCenario() => ReaplicarEstrago();

	/// <summary>A lista de estrago do cliente e do chao que esta montado aqui?</summary>
	private bool ORetratoEDesteChao() =>
		GameClient.Instance is { } cli && !string.IsNullOrEmpty(_zonaDoAtual.Name)
		&& cli.CenarioDaZona == _zonaDoAtual.Hash;

	/// <summary>
	/// UM ADMIN REFEZ O CENARIO DESTA ZONA.
	///
	/// ============================ POR QUE NAO DA PRA DESFAZER CELULA A CELULA ============================
	/// <see cref="AplicarEstrago"/> APAGA as camadas do tilemap e escreve terra batida por cima. O
	/// que estava ali antes -- qual tile, de qual atlas, em qual das cinco camadas -- nao fica
	/// guardado em lugar nenhum: quem sabe disso e o arquivo da cena, no disco.
	///
	/// Entao restaurar e jogar a cena fora e instanciar de novo. E caro (~50 ms, ver o `[perf]` da
	/// carga de zona) e e um verb de admin: acontece uma vez, quando alguem quis o cenario de volta.
	///
	/// A COLISAO E OUTRA HISTORIA e nao precisa de recarga: a queda nunca escreveu no dado do disco,
	/// so pos a celula numa camada por cima (`ZoneCollision.Abrir`). Um `Fechar` por celula desfaz.
	/// Precisa acontecer ANTES do `CenarioCaido.Clear()` do cliente -- por isso o evento sai com a
	/// lista ainda cheia, e quem a esvazia pro chao que esta montado e este metodo, antes de recarregar.
	/// ====================================================================================================
	/// </summary>
	private void AoRefazerCenario(ulong zonaLimpa)
	{
		if (GameClient.Instance is not { } cli) return;

		// NAO E A ZONA EM QUE ESTOU? Entao o unico problema e a cena SUJA guardada no cache: eu vi
		// as paredes cairem ali, viajei, e a instancia foi pro `_zonasVivas` com os tiles apagados.
		// Voltar pra la reusaria essa copia e o buraco reapareceria so pra mim. Jogar fora resolve
		// -- a proxima entrada le do disco.
		if (zonaLimpa != _zonaDoAtual.Hash)
		{
			ZoneKey alvo = _zonasVivas.Keys.FirstOrDefault(z => z.Hash == zonaLimpa);
			if (alvo.Hash != 0 && _zonasVivas.Remove(alvo, out Node2D? velha))
			{
				// A ZONA GUARDADA CONTINUA NA ARVORE, so escondida (ver `GuardarZonaAtual`) -- tirar
				// antes de liberar deixa explicito de onde ela sai.
				if (GodotObject.IsInstanceValid(velha)) { SoltarDaArvore(velha); velha.Free(); }
				_ordemDoCache.Remove(alvo);
			}
			return;
		}

		foreach ((int cx, int cy) in cli.CenarioCaido)
		{
			_colisao?.Fechar(cx, cy);
			_veu.Mapa?.Fechar(cx, cy);
		}

		// ============================ E A LISTA ESVAZIA AQUI, ANTES DA RECARGA ============================
		// O `GameClient` so a esvazia DEPOIS deste evento (ele sai com a lista cheia pra o laco de cima
		// saber o que refechar), e a recarga la embaixo termina em `ReaplicarEstrago()`. Com a lista
		// ainda cheia, ele refazia celula por celula o estrago que o admin tinha acabado de consertar:
		// apagava os tiles da cena recem-lida, reabria a colisao e a vista que o laco de cima fechou e
		// destelhava a celula de novo. So pra quem estava NA zona -- quem chegava depois recebia o
		// retrato vazio do servidor e via o cenario inteiro.
		//
		// A bancada do admin conferia que a lista ZERAVA, e depois do evento ela zera. Quem olhou o
		// chao foi a `--diagteto` (2026-10-08): com o piso do Banco "refeito" o cliente seguia com
		// terra batida no lugar, sem teto, e nevando em cima (625 px de floco nas 8 celulas).
		// ==================================================================================================
		cli.CenarioCaido.Clear();

		// A CENA CACHEADA TAMBEM ESTA SUJA. Ela e a MESMA instancia que vai voltar quando alguem
		// reentrar na zona -- guardar sem limpar seria refazer o cenario pra quem esta aqui e
		// devolver o buraco pra quem chegar depois.
		ZoneKey zona = _zonaDoAtual;
		if (_zonaAtual != null)
		{
			RemoveChild(_zonaAtual);
			_zonaAtual.Free();
			_zonaAtual = null;
		}
		if (_zonasVivas.Remove(zona, out Node2D? guardado) && GodotObject.IsInstanceValid(guardado))
		{
			SoltarDaArvore(guardado);
			guardado.Free();
		}
		_ordemDoCache.Remove(zona);

		// A TERRA REVIRADA DO ESTRAGO ANTIGO SAI JUNTO: ela e permanente e nao e da cena, entao
		// recarregar a cena nao a levaria. Cenario refeito e chao liso.
		LimparMarcasDoChao();
		_zonaDoAtual = default;   // senao o `GuardarZonaAtual` de dentro do CarregarZona reempilha o nada
		CarregarZona(zona, _local?.Position);
		Chat.Sistema("o cenario desta zona foi refeito.");
	}

	/// <summary>
	/// REPOE O ESTRAGO que ja estava feito quando esta zona carregou.
	///
	/// ============================ POR QUE UM METODO E NAO DUAS LINHAS ============================
	/// A primeira versao disto era um `foreach` solto colado depois de `DesenharObras()` -- e caiu no
	/// ramo ERRADO. `CarregarZona` tem tres saidas (espaco, planeta gerado, planeta pre-feito) e a
	/// chamada foi parar na do gerado, que termina em `return` -- o planeta PRE-FEITO, que e onde o
	/// dono estava jogando, nunca reaplicava nada. O desync de mapa que eu disse ter consertado
	/// continuou inteiro.
	///
	/// Virando metodo, cada ramo chama uma linha e da pra ver de longe qual deles esqueceu.
	/// ==============================================================================================
	/// </summary>
	private void ReaplicarEstrago() => ReaplicarEstrago(null);

	/// <summary>UM PEDACO ACABOU DE SER PINTADO: so o estrago DENTRO dele e reaplicado.</summary>
	private void ReaplicarEstragoNoPedaco(Rect2I pedaco)
	{
		ReaplicarEstrago(pedaco);
		AnotarAltosSobTeto(pedaco);
	}

	/// <summary>
	/// ============================ POR PEDACO, SEM POEIRA, E UMA VEZ CADA COISA ============================
	/// O pintor entrega o mapa em blocos de 64x64 conforme a camera anda, e cada bloco que entra traz
	/// a parede INTEIRA de novo -- o estrago precisa ser reaplicado nele. A versao anterior disto
	/// reaplicava a LISTA INTEIRA a cada bloco pronto: apagava e reescrevia todas as celulas caidas
	/// do mapa, e replantava a terra revirada de todas elas, N vezes por entrada na zona. Com um
	/// mapa muito destruido, era isto que fazia "o loading aumentar consideravelmente".
	///
	/// Agora: (1) so as celulas dentro do bloco pintado; (2) o leque de visao se refaz UMA vez no
	/// fim, e nao uma por celula; (3) a terra revirada de cada celula nasce uma vez por visita
	/// (`ChaoDanificadoEmVolta` lembra o que ja plantou); (4) nada de poeira -- estrago velho e
	/// estado, nao acontecimento; (5) e so se a lista e DESTE chao (`CenarioDaZona`): entre o
	/// `ZoneChanged` e o retrato da zona nova, ela nao e de zona nenhuma.
	/// =====================================================================================================
	/// </summary>
	private void ReaplicarEstrago(Rect2I? pedaco)
	{
		if (GameClient.Instance is not { } cli || !ORetratoEDesteChao()) return;
		// (2026-12-18, o pedido 441) Tambem limpar a vegetacao quando o trecho do mapa acaba de chegar.
		if (_zonaDoAtual.Equals(ArenaCell429.Terra) && _zonaAtual is PlanetaPreFeito terra441)
		{
			if (pedaco == null) AplicarArenaCell429(cli.ClareiraDoCell429);
			if (ArenaCell429.Terreno(cli.ClareiraDoCell429) is { } area) VegetacaoDoPalco441(terra441, area, pedaco);
		}
		int feitas = 0;
		foreach ((int cx, int cy) in cli.CenarioCaido)
		{
			if (pedaco is { } r && !r.HasPoint(new Vector2I(cx, cy))) continue;
			AplicarEstrago(cx, cy, poeira: false, invalidar: false);
			feitas++;
		}
		if (feitas > 0) _veu.Invalidar();
		_teto.Assentar();
		ReaplicacoesDeTeste++;
		UltimaReaplicacaoDeTeste = feitas;
	}

	/// <summary>Quantas vezes o estrago foi reaplicado, e quantas celulas a ultima vez tocou -- so pras bancadas.</summary>
	public int ReaplicacoesDeTeste { get; private set; }
	public int UltimaReaplicacaoDeTeste { get; private set; }

	/// <summary>Reaplica o estrago inteiro (bancada): o mesmo caminho da montagem da zona.</summary>
	public void ReaplicarEstragoDeTeste() => ReaplicarEstrago(null);

	/// <summary>Reaplica so o estrago dentro de um retangulo de celulas (bancada): o mesmo caminho do pedaco pintado.</summary>
	public void ReaplicarEstragoNoPedacoDeTeste(Rect2I pedaco) => ReaplicarEstrago(pedaco);

	/// <summary>O tile que fica no lugar do que caiu (bancada). Ver <see cref="ChaoDestruido"/>.</summary>
	public (int Fonte, Vector2I Coord)? ChaoDestruidoDeTeste => ChaoDestruido();

	/// <summary>A zona cujo chao esta montado agora (0 = nenhuma) -- so pras bancadas.</summary>
	public ulong ZonaMontadaDeTeste => string.IsNullOrEmpty(_zonaDoAtual.Name) ? 0 : _zonaDoAtual.Hash;

	/// <summary>A construcao desenhada nesta celula, se ha uma -- so pras bancadas. Ver `DesenharObras`.</summary>
	public ObraDesenhada? ObraDeTeste(int cx, int cy)
	{
		const int t = ZoneCollision.TileSize;
		var base_ = new Vector2(cx * t, (cy + 1) * t);
		foreach (Node n in _atores.GetChildren())
			if (n is ObraDesenhada o && o.Position.DistanceTo(base_) < 0.5f) return o;
		return null;
	}

	/// <summary>
	/// DEFEITO INJETADO (bancada): a porta do mapa derrubada continua desenhada, fechada, em cima da
	/// terra batida. E o mundo de antes do conserto. Falso em jogo, sempre.
	/// </summary>
	public static bool PortaCaidaFicaDesenhadaDeTeste;

	/// <summary>A porta do mapa desenhada nesta celula, se ha uma -- so pras bancadas.</summary>
	public Porta? PortaDoMapaDeTeste(int cx, int cy) =>
		_portasPorCelula.TryGetValue((cx, cy), out Porta? p) && IsInstanceValid(p) ? p : null;

	/// <summary>
	/// DEFEITO INJETADO (bancada --diagsalas): a troca de zona nao tira as portas do mapa anterior -- o jogo de antes
	/// de 2026-10-20, em que as portas da Terra apareciam num mundo sorteado. Lido pela propria linha do conserto, no
	/// comeco do `CarregarZona`. Falso em jogo, sempre.
	/// </summary>
	public static bool PortasDoMapaFicamDeTeste;

	/// <summary>
	/// Quantas portas DE MAPA estao de pe na cena: os nodes do `_portas`, menos as portas erguidas (que moram no
	/// mesmo no) e as que ja vao sair no fim do quadro -- so pras bancadas. O indice por celula (<see cref="Portas"/>)
	/// sozinho nao basta: o que se ve e o node.
	/// </summary>
	public int PortasDoMapaDesenhadasDeTeste() =>
		_portas.GetChildren().Count(n => n is Porta p && !p.IsQueuedForDeletion() && !_portasErguidas.ContainsValue(p));

	// =====================================================================
	// OS BLOCOS ERGUIDOS (parede, piso, porta) -- ver `GameServer.Blocos.cs`
	// =====================================================================
	/// <summary>
	/// A CAMADA DOS BLOCOS: os tiles que os jogadores ergueram nesta zona.
	///
	/// ============================ POR QUE ELA NAO MORA NA CENA DA ZONA ============================
	/// A cena e CACHEADA entre visitas e pintada aos pedacos de 64x64 conforme a camera anda: um tile
	/// escrito nela teria de ser reescrito a cada pedaco repintado, e sobreviveria a saida do planeta.
	/// O bloco tem dono, senha e estado, e quem diz o que esta de pe e sempre o servidor -- como a
	/// porta, que mora fora da cena pelo mesmo motivo (`_portas`). Esta camada e limpa a cada entrada
	/// em zona e refeita da lista que o servidor mandou.
	/// ================================================================================================
	///
	/// A PORTA ERGUIDA nao e tile: e o mesmo node `Porta` das portas do mapa, numa lista a parte.
	/// </summary>
	private TileMapLayer _blocosTiles = null!;
	private readonly Dictionary<(int X, int Y), Porta> _portasErguidas = [];

	/// <summary>As celulas com porta erguida nesta zona -- o menu da tecla E procura alvo aqui.</summary>
	public IReadOnlyCollection<(int X, int Y)> PortasErguidas => _portasErguidas.Keys;

	/// <summary>O tile de bloco desenhado nesta celula (fonte e coordenada), ou nulo -- so pras bancadas.</summary>
	public (int Fonte, Vector2I Coord)? BlocoDesenhadoDeTeste(int cx, int cy)
	{
		var c = new Vector2I(cx, cy);
		int fonte = _blocosTiles.GetCellSourceId(c);
		return fonte < 0 ? null : (fonte, _blocosTiles.GetCellAtlasCoords(c));
	}

	/// <summary>A porta erguida desenhada nesta celula, se ha uma -- so pras bancadas.</summary>
	public Porta? PortaErguidaDeTeste(int cx, int cy) =>
		_portasErguidas.TryGetValue((cx, cy), out Porta? p) && IsInstanceValid(p) ? p : null;

	/// <summary>
	/// DEFEITO INJETADO (bancada): a parede erguida e so desenho -- nao entra no mapa de colisao nem no de
	/// visao do cliente. O corpo preveria o passo pra dentro dela e levaria correcao do servidor, e a
	/// sombra passaria por ela. Falso em jogo, sempre.
	/// </summary>
	public static bool BlocoSoDesenhaDeTeste;

	/// <summary>A lista de blocos do cliente e do chao que esta montado aqui? Irma do <see cref="ORetratoEDesteChao"/>.</summary>
	private bool OsBlocosSaoDesteChao() =>
		GameClient.Instance is { } cli && !string.IsNullOrEmpty(_zonaDoAtual.Name)
		&& cli.BlocosDaZona == _zonaDoAtual.Hash;

	/// <summary>O CENARIO desta celula caiu? So pesa onde o mapa a trouxe sob teto -- e so ali se pergunta.</summary>
	private bool OCenarioCaiuEm(int cx, int cy) =>
		_colisao?.NasceuDentro(cx, cy) == true && GameClient.Instance?.CenarioCaido.Contains((cx, cy)) == true;

	/// <summary>
	/// NENHUM BLOCO NA CENA: os tiles, as portas e as tres camadas que eles escrevem nos dois mapas
	/// (erguida e coberta no de colisao, erguida no de visao). Nao mexe no teto -- quem chama no meio
	/// de uma zona montada reconta (<see cref="ReaplicarBlocos"/>).
	/// </summary>
	private void LimparBlocosDaCena()
	{
		_blocosTiles.Clear();
		foreach (Porta p in _portasErguidas.Values)
			if (IsInstanceValid(p)) p.QueueFree();
		_portasErguidas.Clear();

		_colisao?.BaixarTudo();
		_colisao?.DescobrirTudo();
		_veu.Mapa?.BaixarTudo();
	}

	/// <summary>
	/// REPOE OS BLOCOS DESTA ZONA, da lista que o servidor mandou. Dois chamadores: o fim de cada ramo do
	/// `CarregarZona` (o chao acabou de montar) e o retrato que chega com o chao ja montado. So aplica
	/// se a lista e DESTE chao -- entre o `ZoneChanged` e o retrato da zona nova ela nao e de zona nenhuma.
	/// </summary>
	private void ReaplicarBlocos()
	{
		// O QUE ESTAVA COBERTO PRECISA SER RECONTADO depois da limpeza, senao o teto guardaria a base de
		// antes (o retrato pode chegar com a zona montada e blocos ja aplicados).
		List<(int X, int Y)>? cobertas = null;
		_colisao?.ParaCadaCelulaCoberta((x, y) => (cobertas ??= []).Add((x, y)));
		LimparBlocosDaCena();
		if (cobertas != null)
			foreach ((int x, int y) in cobertas) _teto.Recontar(x, y, OCenarioCaiuEm(x, y));

		if (GameClient.Instance is { } cli && OsBlocosSaoDesteChao())
			foreach (((int x, int y), GameClient.BlocoInfo b) in cli.Blocos)
				AssentarBloco(x, y, b, animar: false);

		_teto.Assentar();
		_veu.InvalidarOComodo();
	}

	/// <summary>
	/// UM BLOCO NA CENA: as camadas dos dois mapas, o teto e o desenho. E o funil do cliente -- o retrato,
	/// o bloco que sobe e a porta que abre passam todos por aqui, pra colisao, vista, teto e desenho nao
	/// poderem discordar da mesma celula.
	/// </summary>
	private void AssentarBloco(int cx, int cy, GameClient.BlocoInfo b, bool animar)
	{
		if (BlocosNoCliente.Catalogo.PorNumero(b.Numero) is not { } def) return;

		bool porta = def.Classe == ClasseDeBloco.Porta;
		bool barra = (def.Classe == ClasseDeBloco.Parede || (porta && !b.Aberto)) && !BlocoSoDesenhaDeTeste;

		_colisao?.Cobrir(cx, cy);
		if (barra) { _colisao?.Erguer(cx, cy); _veu.Mapa?.Erguer(cx, cy); }
		else { _colisao?.Baixar(cx, cy); _veu.Mapa?.Baixar(cx, cy); }
		_teto.Recontar(cx, cy, caiu: false);

		var celula = new Vector2I(cx, cy);
		if (!porta)
		{
			if (_portasErguidas.Remove((cx, cy), out Porta? trocada) && IsInstanceValid(trocada)) trocada.QueueFree();
			if (BlocosNoCliente.TileDe(def) is { } t) _blocosTiles.SetCell(celula, t.Fonte, t.Coord);
			return;
		}

		_blocosTiles.EraseCell(celula);
		if (!_portasErguidas.TryGetValue((cx, cy), out Porta? no) || !IsInstanceValid(no) || no.Arte != def.Arte)
		{
			if (no != null && IsInstanceValid(no)) no.QueueFree();
			no = Porta.Criar(new PortaDoMapa(cx, cy, def.Arte));
			_portas.AddChild(no);
			_portasErguidas[(cx, cy)] = no;
		}
		no.Definir(b.Aberto, animar);
	}

	/// <summary>O servidor disse que um bloco subiu, trocou, ou que uma porta erguida mudou.</summary>
	private void AoMudarBloco(int cx, int cy, bool ePorta)
	{
		if (GameClient.Instance is not { } cli || !OsBlocosSaoDesteChao()) return;   // a montagem aplica
		if (!cli.Blocos.TryGetValue((cx, cy), out GameClient.BlocoInfo b)) return;

		AssentarBloco(cx, cy, b, animar: ePorta);
		_teto.Assentar();
		// PAREDE NOVA SEPARA COMODOS, PORTA ABERTA OS LIGA: o comodo do olho e a sombra se refazem.
		_veu.InvalidarOComodo();
	}

	/// <summary>
	/// O servidor disse que um bloco saiu. O chao do mapa que estava embaixo reaparece sozinho (ele nunca
	/// foi apagado); se o bloco foi DERRUBADO, a poeira e a terra batida chegam logo atras, pelo pacote
	/// de cenario (`AplicarEstrago`).
	/// </summary>
	private void AoSairBloco(int cx, int cy, bool derrubado)
	{
		if (!OsBlocosSaoDesteChao()) return;

		_colisao?.Descobrir(cx, cy);
		_colisao?.Baixar(cx, cy);
		_veu.Mapa?.Baixar(cx, cy);
		_teto.Recontar(cx, cy, OCenarioCaiuEm(cx, cy));
		_teto.Assentar();

		_blocosTiles.EraseCell(new Vector2I(cx, cy));
		if (_portasErguidas.Remove((cx, cy), out Porta? p) && IsInstanceValid(p)) p.QueueFree();
		_veu.InvalidarOComodo();
	}

	/// <param name="poeira">Falso ao REAPLICAR o que ja tinha caido: o estrago e velho, o efeito nao.</param>
	/// <param name="invalidar">Refaz o leque de visao agora. Falso no lote: quem chama refaz uma vez no fim.</param>
	private void AplicarEstrago(int cx, int cy, bool poeira, bool invalidar)
	{
		// ============================ A TERRA REVIRADA VALE SEMPRE ============================
		// Eu tinha posto `if (poeira)` aqui, copiando a regra da POEIRA -- e estava errado. Poeira e
		// um ACONTECIMENTO: ela so faz sentido pra quem viu a parede cair, e por isso nao sai na
		// lista do que ja estava caido quando o jogador chegou. Terra revirada e o contrario: e
		// ESTADO do mapa, tao permanente quanto o buraco que ela cerca.
		//
		// Com o `if`, quem entrasse no planeta depois via os buracos sem marca nenhuma em volta, e
		// dois jogadores no mesmo lugar viam chaos diferentes. O dono notou: "o damaged ground n e
		// sincronizado com jogadores q entraram dps no planeta".
		//
		// SINCRONIZA SEM MANDAR UM BYTE porque o sorteio dos vizinhos e funcao pura da celula (ver
		// `Embaralhar`): quem chega depois recalcula exatamente as mesmas marcas.
		// =====================================================================================
		ChaoDanificadoEmVolta(cx, cy);

		_colisao?.Abrir(cx, cy);
		_veu.Mapa?.Abrir(cx, cy);
		// A CELULA DEIXOU DE CEGAR -- e o leque de visao precisa saber AGORA. Ele so se refaz
		// quando o olho ou a tela se mexem, entao sem isto a sombra da parede derrubada ficava
		// projetada no chao ate o jogador dar um passo. Ver `Visao.Invalidar`.
		if (invalidar) _veu.Invalidar();

		// E A CELULA PERDEU O TETO, se tinha um: no DM o turf destruido volta pra area de fora
		// (`NewTurfs.dm:13-17`), e a chuva passa a cair no buraco. No lote (`invalidar` falso) quem
		// fecha a conta e o `ReaplicarEstrago`, uma vez so -- ver `TetoDaZona.Destelhar`.
		_teto.Destelhar(cx, cy);
		if (invalidar) _teto.Assentar();

		// E SE ERA UMA PORTA DO MAPA, ELA ACABA: o desenho sai com a celula. A porta e um node, e nao um
		// tile -- o `EraseCell` la embaixo nao a alcanca, e ela ficava fechada na tela em cima da terra
		// batida. Vale pra queda ao vivo e pra reaplicacao (o `MontarPortas` roda antes do estrago).
		if (!PortaCaidaFicaDesenhadaDeTeste && _portasPorCelula.Remove((cx, cy), out Porta? portaCaida)
			&& IsInstanceValid(portaCaida))
			portaCaida.QueueFree();

		var celula = new Vector2I(cx, cy);

		// (2026-12-18, o pedido 445) Repor as pecas antes de colher a cor e apagar o tile atingido.
		if (_zonaAtual is PlanetaPreFeito pre445 && pre445.DerrubarCupula445(cx, cy) is { } atingida)
			MostrarPorta445(pre445, atingida);

		// A COR DO QUE VAI CAIR, LIDA ANTES DE CAIR. Depois do `EraseCell` a celula esta vazia e nao
		// ha mais de que tirar cor -- e poeira de pedra cinza saindo marrom entrega que o efeito e
		// generico. Ver `CorDoEstrago`.
		Color? corDoTile = poeira ? CorDoEstrago(celula) : null;

		// O TILE ALTO DESTA CELULA SAI DA LISTA DO BREU: ele caiu, e nao pode ser reposto quando o olho entrar.
		_altosSobTeto.Remove(celula);
		_altosEscondidos.Remove(celula);

		// TODAS AS CAMADAS SAEM, E O CHAO E REPOSTO.
		//
		// A primeira versao pulava a camada 0 ("e o chao, apagar abriria buraco") e isso estava
		// errado: um muro que e o UNICO turf da celula mora justamente na camada 0 -- o conversor
		// poe o primeiro turf em `Chao` e so o empilhado em `Decor`. Ou seja, exatamente as paredes
		// que o dono tentou derrubar eram as que nao sumiam.
		//
		// O original nao "apaga" turf nenhum: ele SUBSTITUI por `/turf/Ground/Ground8`
		// (`NewTurfs.dm`). Aqui e o mesmo -- apaga tudo e escreve o Ground8 no chao, entao a celula
		// destruida fica com terra batida em vez de vazio.
		for (int i = 0; i < _camadas.Length; i++)
			if (IsInstanceValid(_camadas[i])) _camadas[i].EraseCell(celula);

		if (_camadas.Length > 0 && IsInstanceValid(_camadas[0]) && ChaoDestruido() is { } g)
			_camadas[0].SetCell(celula, g.Fonte, g.Coord);

		// POEIRA E CASCALHO. O `createDust` do original -- sem ele o tile simplesmente TROCA, e uma
		// parede que some sem nada no lugar nao le como "caiu", le como falha de desenho.
		const int t = ZoneCollision.TileSize;
		var centro = new Vector2(cx * t + t / 2f, cy * t + t / 2f);
		Vector2 rumo = PosicaoLocal is { } eu ? (centro - eu).Normalized() : Vector2.Zero;
		if (!poeira) return;
		PoeiraDeEstrago.Soltar(_atores, centro, rumo, corDoTile);
		// A FAISCA TAMBEM CLAREIA A COR DO TILE, em vez do bege fixo: e a mesma materia saltando.
		CombatFx.Impacto(_atores, centro, 1.2f,
			(corDoTile ?? new Color(0.55f, 0.45f, 0.34f)).Lerp(Colors.White, 0.45f));
	}

	/// <summary>
	/// A COR MEDIA DO QUE ESTA DESENHADO NUMA CELULA -- pra poeira sair da cor do que quebrou.
	///
	/// ============================ POR QUE LER PIXEL, E POR QUE SO UMA VEZ ============================
	/// Uma leitura de imagem e um retorno da GPU pra memoria: caro o bastante pra nao caber num
	/// quadro de briga, e uma rajada derruba de tres a dez celulas de uma vez.
	///
	/// Mas o que se le nao e a CELULA, e o TIPO DE TILE -- e sao poucos tipos num mapa inteiro. Com
	/// cache por `(fonte, atlas)`, o custo e uma vez por tipo por sessao e zero dali em diante; a
	/// imagem da folha tambem fica guardada, entao dois tiles do mesmo atlas custam uma leitura so.
	///
	/// LE DE CIMA PRA BAIXO: a camada mais alta e a que o jogador ve, e portanto a que ele espera
	/// que vire poeira. Um muro sobre grama tem que soltar pedra, nao capim.
	/// ================================================================================================
	/// </summary>
	private Color? CorDoEstrago(Vector2I celula)
	{
		for (int i = _camadas.Length - 1; i >= 0; i--)
		{
			TileMapLayer camada = _camadas[i];
			if (!IsInstanceValid(camada) || camada.TileSet is not { } ts) continue;

			int fonte = camada.GetCellSourceId(celula);
			if (fonte < 0) continue;                       // camada vazia aqui
			Vector2I atlas = camada.GetCellAtlasCoords(celula);
			if (CorDoTile(ts, fonte, atlas) is { } c) return c;
		}
		return null;
	}

	private readonly Dictionary<(int Fonte, Vector2I Atlas), Color?> _corPorTile = [];
	private readonly Dictionary<int, Image?> _folhaPorFonte = [];

	private Color? CorDoTile(TileSet ts, int fonte, Vector2I atlas)
	{
		if (_corPorTile.TryGetValue((fonte, atlas), out Color? pronta)) return pronta;

		Color? achada = null;
		try
		{
			if (ts.GetSource(fonte) is TileSetAtlasSource fonteAtlas && fonteAtlas.Texture != null)
			{
				if (!_folhaPorFonte.TryGetValue(fonte, out Image? folha))
					_folhaPorFonte[fonte] = folha = fonteAtlas.Texture.GetImage();

				if (folha != null)
				{
					Rect2I r = fonteAtlas.GetTileTextureRegion(atlas);
					achada = MediaDaRegiao(folha, r);
				}
			}
		}
		catch (Exception e)
		{
			// FALHA ALTO, MAS UMA VEZ SO: textura comprimida sem leitura de CPU e o caso real aqui,
			// e insistir a cada celula derrubada seria trocar um efeito por um travamento.
			GD.PushWarning($"[poeira] nao consegui ler a cor do tile {fonte}/{atlas}: {e.Message}");
		}

		_corPorTile[(fonte, atlas)] = achada;
		return achada;
	}

	/// <summary>
	/// A media dos pixels OPACOS de um recorte. Amostra de 4 em 4 px: um tile de 32 tem 64 amostras,
	/// e a media de cor nao melhora com mais que isso.
	///
	/// PIXEL TRANSPARENTE FICA DE FORA. Muita arte de cenario e uma silhueta com fundo vazio, e
	/// incluir o vazio puxaria toda cor pro preto -- a poeira de qualquer coisa sairia escura.
	/// </summary>
	private static Color? MediaDaRegiao(Image folha, Rect2I r)
	{
		double sr = 0, sg = 0, sb = 0;
		int n = 0;
		int x1 = Math.Min(r.Position.X + r.Size.X, folha.GetWidth());
		int y1 = Math.Min(r.Position.Y + r.Size.Y, folha.GetHeight());

		for (int y = Math.Max(r.Position.Y, 0); y < y1; y += 4)
			for (int x = Math.Max(r.Position.X, 0); x < x1; x += 4)
			{
				Color p = folha.GetPixel(x, y);
				if (p.A < 0.35f) continue;
				sr += p.R; sg += p.G; sb += p.B;
				n++;
			}

		return n == 0 ? null : new Color((float)(sr / n), (float)(sg / n), (float)(sb / n));
	}

	/// <summary>
	/// As TileMapLayer da cena da zona, na ORDEM em que sao desenhadas.
	///
	/// E o que o estrago precisa: apagar e repor celulas onde algo caiu (ver `_camadas`).
	/// Funciona igual em planeta pre-feito e em gerado, porque os dois chegam aqui como
	/// `_zonaAtual` -- a busca e por tipo, nao por nome de node.
	/// </summary>
	private static TileMapLayer[] CamadasDoCenario(Node? raiz)
	{
		if (raiz == null) return [];
		var achadas = new List<TileMapLayer>();
		Varrer(raiz);
		return [.. achadas];

		void Varrer(Node n)
		{
			foreach (Node f in n.GetChildren())
			{
				if (f is TileMapLayer c) achadas.Add(c);
				Varrer(f);
			}
		}
	}

	/// <summary>Zoom novo vindo do menu de pause, sem recarregar nada.</summary>
	public void AplicarZoom(int z)
	{
		if (_camera != null) _camera.Zoom = new Vector2(z, z);
		// (2026-10-31, o pedido 194) E O QUADRO SEGUINTE REAPLICA A REGRA INTEIRA (a altura e a camera do lock-on, `EfeitosDaAltura`): sem
		// esquecer o ultimo zoom escrito, um lock-on afastado em 2x ficaria no 4x da roda -- o degrau dele nao mudou, e quem escreve so
		// escreve quando o degrau muda.
		_zoomAgora = 0;
	}

	/// <summary>
	/// DEFEITO INJETADO (bancada `--diagv021`): a roda do mouse volta a nao mexer no zoom -- a v0.2.0, em que so a
	/// pausa o mudava. Lido pela propria <see cref="RodarOZoom"/>. Falso em jogo, sempre.
	/// </summary>
	public static bool ScrollNaoMudaOZoomDeTeste;

	/// <summary>
	/// UM DENTE DA RODA DO MOUSE: o zoom anda um passo, entre `Settings.ZoomMin` e `Settings.ZoomMax`, e a
	/// preferencia e GRAVADA (e a mesma do controle da pausa -- uma so resposta pra "qual e o zoom desta maquina").
	/// Devolve se o zoom mudou; no limite, a roda nao faz nada.
	/// </summary>
	internal bool RodarOZoom(int passo)
	{
		if (ScrollNaoMudaOZoomDeTeste || _camera == null || Foco.Digitando) return false;
		Settings cfg = Boot.Config;
		int novo = Math.Clamp(cfg.Zoom + passo, Settings.ZoomMin, Settings.ZoomMax);
		if (novo == cfg.Zoom) return false;
		cfg.Zoom = novo;
		cfg.Gravar();
		AplicarZoom(novo);
		return true;
	}

	/// <summary>
	/// DEFEITO INJETADO (bancada `--diagv021`): a roda volta a mexer no zoom com o mouse EM CIMA de um menu -- o jogo de
	/// antes do conserto, em que so a lista que rolava segurava a roda. Lido pelo `_UnhandledInput`. Falso em jogo, sempre.
	/// </summary>
	public static bool RodaSobreMenuMexeNoZoomDeTeste;

	/// <summary>
	/// O MOUSE ESTA EM CIMA DE UMA PECA DESENHADA DA INTERFACE -- uma janela, um painel, um botao, o veu da pausa?
	/// Entao a roda e de la e nao do mundo, role ela alguma coisa ou nao.
	///
	/// A PERGUNTA E "HA ALGO DESENHADO AQUI", E NAO "HA UM CONTROLE AQUI": a tela tem ARMACAO invisivel de ponta a
	/// ponta (a raiz da mochila e um `Control` do tamanho da tela; os `CenterContainer` e as caixas que so arrumam os
	/// filhos), e com a pergunta larga a roda morreria na tela inteira com a mochila aberta -- o dono pediu o zoom de
	/// volta *"com o mouse fora da area do menu"*. Armacao e o `Control` cru e o conteiner que nao pinta fundo; todo o
	/// resto (painel, veu, botao, lista, peca desenhada a mao) e interface. Sobe-se do controle sob o mouse ate a
	/// camada: basta um ancestral desenhado.
	/// </summary>
	internal static bool MouseNumaPecaDaInterface(Viewport tela)
	{
		for (Node? n = tela.GuiGetHoveredControl(); n is Control c; n = c.GetParent())
		{
			bool armacao = c.GetType() == typeof(Control) || c is Container and not (PanelContainer or TabContainer);
			if (!armacao) return true;
		}
		return false;
	}

	/// <summary>
	/// A GRADE EM QUE TODA ARTE DE PIXEL E DESENHADA -- quantos pontos por pixel de MUNDO.
	///
	/// ============================ POR QUE ELA E O ZOOM, E POR QUE MORA AQUI ============================
	/// A camera magnifica o mundo pelo zoom, entao um pixel de mundo vale `zoom` pixels de TELA. O
	/// pixel de tela e o menor deslocamento que um monitor sabe mostrar -- desenhar numa grade mais
	/// GROSSA que ele (que e o que o `Floor` em pixel de mundo fazia) obriga o cenario a rolar de
	/// `zoom` em `zoom` px de tela quando o passo real e 2,3, e isso e o tremor que o dono relatou.
	/// Desenhar mais FINO que ele nao mostra nada de novo e so borra a arte.
	///
	/// **E ELA E UMA SO PRA TODO MUNDO.** Corpo local, corpos remotos e NPCs tem que assentar na
	/// MESMA grade: se cada um arredondasse do seu jeito, dois bonecos lado a lado andariam com
	/// passos diferentes. Por isso a resposta mora no `World` (que e quem tem a camera) e nao em
	/// cada no.
	///
	/// SEM CAMERA VALE 1 -- o corpo existe por alguns quadros antes de a camera ser pendurada nele,
	/// e nesses quadros a resposta certa e a antiga: pixel de mundo inteiro.
	/// ==========================================================================================
	/// </summary>
	public static float GradeDeDesenho
	{
		get
		{
			Camera2D? c = Instancia?._camera;
			if (c == null || !IsInstanceValid(c)) return 1f;
			float z = c.Zoom.X;
			return z > 1f ? MathF.Round(z) : 1f;
		}
	}

	/// <summary>
	/// A CAMERA DO JOGADOR, num lugar so.
	///
	/// Ela e fabricada aqui, e nao escrita na mao onde e usada, porque a bancada da rolagem
	/// (`--diagrolagem`) precisa medir ESTA camera. Uma camera de laboratorio montada a mao mediria
	/// as escolhas do teste -- e o defeito que o dono relatou vive exatamente nas tres propriedades
	/// abaixo, que sao as que o teste tem que exercitar.
	///
	/// ZOOM INTEIRO e SEM suavizacao. Em arte de pixel um zoom quebrado (2,5x) mapeia texel em pixel
	/// de tela de forma irregular e a imagem CINTILA andando; e a suavizacao deixa a camera atrasada
	/// em relacao ao corpo, o que faz o cenario inteiro parecer tremer em volta do personagem.
	///
	/// E ELA E FILHA DO CORPO (ver quem chama): e por isso que a grade em que o corpo e desenhado
	/// vira a grade em que o MUNDO INTEIRO rola -- ver `LocalPlayer.NoPontoDaGrade`.
	/// </summary>
	public static Camera2D NovaCamera(int zoom)
		=> new() { Enabled = true, PositionSmoothingEnabled = false, Zoom = new Vector2(zoom, zoom) };

	private void AoEntrar(int id, ZoneKey zona, Vec2 spawn, string nome)
	{
		CarregarZona(zona, new Vector2(spawn.X, spawn.Y));
		if (_local != null) return;

		var corpo = new LocalPlayer { Name = "LocalPlayer", Position = new Vector2(spawn.X, spawn.Y), Mapa = _colisao };
		// A AURA ENTRA ANTES DO CORPO. Com o `ZIndex = 0` do `SpriteDeAura` quem decide
		// quem fica atras e a ORDEM DE IRMAO -- e o irmao mais novo desenha por cima.
		// Trocar o z sem trocar esta ordem inverteria o defeito: a aura taparia o rosto.
		corpo.AddChild(new Aura { Name = "Aura" });
		corpo.AddChild(new CargaVisual { Name = "Carga" });
		corpo.AddChild(NovoVisual());
		// ============================ E A NEBULOSA ENTRA DEPOIS DO CORPO ============================
		// Ela era o irmao MAIS VELHO (a primeira linha deste bloco) justamente pra desenhar por tras, e
		// o dono corrigiu: "o efeito deveria ficar sobre o corpo e nao atras". Aqui a correcao e UMA
		// LINHA DE LUGAR -- pela mesma regra escrita logo acima, o irmao mais novo desenha por cima.
		//
		// NAO SE RESOLVE COM `ZIndex`: z vence Y-sort, entao a nuvem passaria por cima das arvores e
		// paredes do cenario (o tombo que o `_cabelo` ja levou aqui). Ela fica em z 0 como todo o resto
		// do corpo e continua entrando na profundidade da cena junto com ele.
		//
		// Quem impede que ela TAPE o boneco e o alfa, e nao a ordem: ver `veu_no_corpo` no shader.
		// ==========================================================================================
		corpo.AddChild(new NebulosaDaForma { Name = "Nebulosa" });
		corpo.AddChild(new RaiosDaForma { Name = "Raios" });
		corpo.AddChild(new RastroDeCorrida { Name = "Rastro" });
		// SO O SEU personagem tem campo de visao -- e o que VOCE enxerga, nao algo que os outros
		// veem. Por isso o veu mora no mundo e apenas SEGUE o corpo.
		_veu.Alvo = corpo;

		// A CAMERA E FILHA DO CORPO, e o porque das tres propriedades dela mora na `NovaCamera`.
		var cam = NovaCamera(Boot.Config.Zoom);
		corpo.AddChild(cam);
		_camera = cam;

		// O BALAO E DO CORPO LOCAL TAMBEM. Nao e enfeite: quando VOCE fala, a frase aparece onde
		// os outros a veem aparecer -- sem isso nao ha como saber se o balao esta alto demais, se
		// o texto quebrou ou se a fala saiu, a nao ser perguntando pra outra pessoa.
		corpo.AddChild(new BalaoDeFala { Name = "Balao" });
		// O SINAL DE VOZ NO CORPO LOCAL TAMBEM, e pelo mesmo motivo do balao: quem fala precisa VER que
		// esta transmitindo. Num sistema de microfone, "eu nao sabia que estava aberto" e a queixa que
		// importa -- e aqui ele nao le a rede, le o proprio microfone (`Meu = true`).
		corpo.AddChild(new SinalDeVoz { Name = "SinalDeVoz", Id = id, Meu = true });
		_atores.AddChild(corpo);
		_local = corpo;
#if DEBUG
		// (2026-12-18, o pedido 447) Somente o host local de teste usa o robo.
		if (GameServer.Instance != null && Array.IndexOf(OS.GetCmdlineArgs(), "--travessia447") >= 0)
			AddChild(new ProvaDeTravessia447());
#endif

		// (2026-10-27) A CABECA NA TELA (o pedido 119): a visao turva da cabeca ferida e o desmaio pela cabeca (a tela preta, o corpo por
		// cima do veu). So do dono do corpo. Ver `CabecaNaTela`.
		_cabeca = new CabecaNaTela { Name = "CabecaNaTela", Veu = _veu, Corpo = corpo };
		AddChild(_cabeca);

		// OS VERBS FIXOS entram agora. As skills registram os DELAS quando sao aprendidas
		// (`Habilidades`); estes existem pra todo personagem, entao nascem com o corpo.
		VerbosDoJogo.Registrar();
		VestirCorpoInteiro(id, corpo);
		GD.Print($"[world] {nome} pronto em {zona}");
		Chat.Sistema($"bem-vindo, {nome}.");
	}

	/// <remarks>
	/// ============================ `internal` PELO MESMO MOTIVO DO <see cref="AoMudarForma"/> ============================
	/// Este e o unico lugar do jogo que FAZ NASCER um corpo remoto -- e o nascimento e metade da regra
	/// da sincronia de forma: o pacote de estado chega quando nenhum destes bonecos existe, e quem o
	/// transforma em pixel e o `VestirCorpoInteiro` daqui de dentro. Com o metodo privado, a bancada so
	/// poderia chamar `VestirCorpoInteiro` na mao, ou seja provar que a funcao funciona sem provar que
	/// alguem a chama -- que e exatamente o defeito que a fase inteira veio consertar.
	/// ================================================================================================================
	/// </remarks>
	internal void AoReceberSnapshot(List<EntityState> estados)
	{
		ulong agora = Time.GetTicksMsec();
		// A HORA DO SERVIDOR NESTE SNAPSHOT (ver `GameClient.ServidorMsDoSnapshot`): cada corpo
		// remoto recebe `servidorMs - e.IdadeMs` como a hora da amostra.
		long servidorMs = GameClient.Instance?.ServidorMsDoSnapshot ?? 0;
		RetratosDeTeste++;
		// (2026-11-23, o pedido 242) A FILA DE NASCIMENTO -- ver `World.FilaDeNascimento.cs`. O laco de sempre mora logo abaixo, no
		// `TratarEstados`; o que este metodo decide e se os corpos sem boneco deste retrato nascem nele (poucos: como sempre) ou esperam a
		// vez (muitos, ou a fila ja andando) -- e ele da a vez a fila antes de sair.
		TratarEstados(estados, servidorMs, pelaFila: VaoPelaFila(estados));
		NascerDaFila();
		DizerOsNascidos();

		EsconderObrasNoBreu();
		EsconderAltosNoBreu();
	}

	/// <summary>
	/// O LACO DO RETRATO, corpo a corpo -- o que o <see cref="AoReceberSnapshot"/> sempre fez. Separado dele em 2026-11-23 (o pedido 242) pra
	/// ter DUAS portas de entrada com o mesmo miolo: o retrato do servidor, e a fila de nascimento, que entrega um estado de cada vez com a
	/// hora do retrato de onde ele veio (<see cref="NascerDaFila"/>). Com <paramref name="pelaFila"/> o corpo que ainda nao tem boneco NAO
	/// nasce aqui: o estado dele fica guardado, e a cauda do laco nao roda pra ele.
	/// </summary>
	private void TratarEstados(List<EntityState> estados, long servidorMs, bool pelaFila)
	{
		foreach (EntityState e in estados)
		{
			if (GameClient.Instance != null && e.Id == GameClient.Instance.LocalId)
			{
				// EU ME DESENHO SOZINHO -- mas nem tudo do meu corpo e meu.
				//
				// A posicao eu prevejo e o servidor confere; a ALTURA nao: quem sobe, desce, cobra o
				// Ki e derruba por exaustao e o `TickDoVoo`, no servidor. O corpo local nao tinha por
				// onde saber a propria altitude, porque este laco descartava o proprio estado inteiro
				// -- e sem ela o cliente nao sabe nem se pode atravessar parede.
				//
				// Entao o pacote nao e ignorado: os campos que o servidor DECIDE sao entregues, e o
				// resto (posicao, direcao) continua sendo previsao local.
				//
				// ============================ E QUANDO O CORPO NAO E MEU? ============================
				// Quando a fera toma as redeas (ou qualquer outra possessao), posicao, direcao e
				// "esta andando" PASSAM A SER campos que o servidor decide -- e esta lista era o
				// unico lugar do jogo que nao tinha sido avisado. Por isso o macaco andava animado na
				// tela dos outros e deslizava na do dono: la o corpo e um `RemotePlayer`, que sempre
				// consumiu `Moving`/`Facing`; aqui o corpo escolhia a pose pelo passo do TECLADO, que
				// durante a possessao e sempre zero.
				//
				// Entrega SEMPRE, com ou sem posse: quem decide obedecer e o `LocalPlayer` (o bit
				// `SemRedeas` vem junto), e mandar so as vezes criaria um segundo caminho pra manter
				// em dia. Sem posse, ele guarda e ignora.
				// ====================================================================================
				_local?.ReceberAltura(e.Voando, e.Altitude);
				_local?.ReceberPosse(e.SemRedeas, e.Pos, (Facing)e.Facing, e.Moving, e.Pose);
				// ============================ O RAIO NA MAO E DO SERVIDOR, INCLUSIVE PRO MEU CORPO ============================
				// Irmao exato do `ReceberAltura` da linha de cima, e pelo mesmo motivo: quem decide se o
				// canal existe, quando a carga fecha e quando ele cai (o Ki no fim, um golpe, um nocaute)
				// e o `TickDosCanaisDeKi`, no servidor. O corpo local nao tem como saber nada disso
				// sozinho, e um espelho otimista da tecla acertaria no caso comum e mentiria exatamente
				// nos tres casos que o dono citou.
				//
				// E SEM ESTA LINHA NASCERIA A ASSIMETRIA QUE ESTE PORT JA PAGOU DUAS VEZES -- o servidor
				// mandando a pose e o corpo local ignorando. Foi assim com o voo (*"quem voava se via
				// andando no ar enquanto todo mundo o via em pose de voo"*) e com o nado, os dois
				// anotados dentro do `PorAPoseDoCorpo`. A terceira nao precisa acontecer pra ser prevista.
				// ==========================================================================================================
				_local?.ReceberCanalDeKi(e.Pose == Protocol.Pose.Canalizando, e.CanalAtirando, e.CanalSoDePose);
				// E A CARGA VISIVEL TAMBEM: sem isto o unico jogador que nao veria a propria mao
				// brilhando seria o dono dela -- a mesma frase que a nave e a pupila ja dizem aqui.
				MarcarCargaDeRaio(e.Id, e, (Facing)e.Facing);
				// A NAVE VALE PRO MEU CORPO TAMBEM: quem embarca precisa VER que embarcou. Sem esta
				// linha o unico jogador que nao veria a propria nave seria o piloto dela.
				MarcarNaNave(e.Id, e.Pilotando, e.NaveGrande);
				// E O KAIO-KEN, pela mesma frase: a aura vermelha e do corpo, e o dono dela tem que ve-la.
				MarcarKaioken(e.Id, e.Kaioken);
				// E O MAJIN EM PEDACOS, pela mesma frase: o dono do corpo desfeito ve os pedacos dele -- ver `MarcarDesfeito`.
				MarcarDesfeito(e.Id, e.Ocupacao == Jandirus.Core.World.Ocupacao.Desfeito);
				// (2026-11-01, o pedido 219) E ENGOLIDO POR UMA GOSMA: o meu corpo some na minha tela, e ela me leva (o `LevadoPor` logo abaixo).
				_local?.ReceberGosma(e.Ocupacao == Jandirus.Core.World.Ocupacao.NaGosma);
				// (v0.3.0) E A SUPERNOVA, pela mesma frase (um corpo de jogador nunca a ergue, mas a regra e uma so) -- ver `MarcarSupernova`.
				MarcarSupernova(e.Id, e.Ocupacao);
				// (v0.4.0) E A ESFERA VERDE DO DEMONIC SAIYAN, pela mesma frase: quem carrega ve a propria carga -- ver `MarcarEsferaDemoniaca`.
				// (2026-10-17) ...e quem grita o desabafo ve o proprio grito.
				MarcarEsferaDemoniaca(e.Id, e.Ocupacao);
				// (2026-10-17) E O MEU CORPO SECANDO, pela mesma frase: a vitima da execucao do bio ve o proprio corpo secar -- ver `MarcarSecando`.
				MarcarSecando(e.Id, e.Ocupacao == Jandirus.Core.World.Ocupacao.Secando);
				// (2026-10-18) E O MEU SONO, pela mesma frase: quem dorme o Sleep ve o proprio "z".
				MarcarDormindo(e.Id, e.Ocupacao == Jandirus.Core.World.Ocupacao.Dormindo);
				// E O CHAO TREMENDO: quem segura o C acima de 120% sente o proprio tremor pela MESMA linha
				// que o faz tremer pros outros -- nao ha um "tremor local" escrito a parte.
				MarcarCargaAlta(e.Id, e.CargaAlta);
				// A PUPILA E DO CORPO E NAO DO CONTROLE, entao ela vale pro meu tambem: quem perde as
				// redeas em furia lendaria PRECISA ver o proprio olho apagar, senao a unica pessoa que
				// nao sabe o que aconteceu com aquele corpo e a dona dele.
				AoMudarPosse(e.Id, e.SemRedeas);
				// NO COLO DE ALGUEM, o MEU corpo e desenhado onde quem me leva e desenhado -- ver `EntityState.LevadoPor`.
				_local?.ReceberCarregador(e.LevadoPor != 0 ? Corpo(e.LevadoPor) : null);
				continue;
			}

			if (!_remotos.TryGetValue(e.Id, out RemotePlayer? r))
			{
				// (2026-11-23, o pedido 242) O CORPO DE UM GRUPO GRANDE ESPERA A VEZ: o estado dele fica guardado (sempre o mais novo) e ele
				// nasce daqui a pouco, por esta mesma porta -- ver `World.FilaDeNascimento.cs`.
				if (pelaFila) { _aNascer[e.Id] = (e, servidorMs); continue; }
				r = new RemotePlayer { Name = $"Remoto{e.Id}", Position = new Vector2(e.Pos.X, e.Pos.Y) };
				// A AURA ENTRA ANTES DO CORPO. Com o `ZIndex = 0` do `SpriteDeAura` quem decide
				// quem fica atras e a ORDEM DE IRMAO -- e o irmao mais novo desenha por cima.
				// Trocar o z sem trocar esta ordem inverteria o defeito: a aura taparia o rosto.
				r.AddChild(new Aura { Name = "Aura" });
				r.AddChild(new CargaVisual { Name = "Carga" });
				r.AddChild(NovoVisual());
				// A NEBULOSA DESENHA POR CIMA DO BONECO -- ver o irmao deste bloco no `AoEntrar`, que
				// explica por que e ordem de irmao e nao `ZIndex`. AS DUAS LISTAS TEM QUE ANDAR JUNTAS:
				// a nuvem do vizinho por tras e a sua por cima seria o mesmo efeito com duas leituras.
				r.AddChild(new NebulosaDaForma { Name = "Nebulosa" });
				r.AddChild(new RaiosDaForma { Name = "Raios" });
				r.AddChild(new RastroDeCorrida { Name = "Rastro" });
				r.AddChild(new BalaoDeFala { Name = "Balao" });
				r.AddChild(new SinalDeVoz { Name = "SinalDeVoz", Id = e.Id });
				_atores.AddChild(r);
				_remotos[e.Id] = r;
				VestirCorpoInteiro(e.Id, r);
				AnotarNascimento(e.Id);
			}

			// `e.Voando` ENTRA AGORA, e ele era o unico campo do `EntityState` que o corpo remoto nao
			// consumia: a ALTURA vinha (a sombra e o deslocamento do desenho dependem dela), o ESTADO
			// de voo nao -- e por isso decolar e pousar eram mudos pra quem estava do lado. Ver
			// `RemotePlayer.OuvirODecolar`.
			// `e.Ocupacao` ENTRA AGORA, e ele nao e desenho: e o que este corpo esta FAZENDO, pra que o
			// passo do corpo local pare nele quando ele esta batendo (ou guardando, carregando...) em
			// vez de atravessa-lo voando. Ver `RemotePlayer.Ocupacao` e `MontarGradeDeCorpos`.
			r.Receive(servidorMs, e.IdadeMs, e.Pos, (Facing)e.Facing, e.Moving, e.Deitado, e.Pose, e.Correndo,
					  e.Rabo, e.Altitude, e.Voando, e.CanalAtirando, e.Ocupacao);
			// QUEM O LEVA NO COLO (2026-10-13): o corpo carregado e desenhado colado em quem o carrega -- ver
			// `EntityState.LevadoPor` e `RemotePlayer.Carregador`. O carregador pode ser o MEU corpo.
			r.Carregador = e.LevadoPor != 0 ? Corpo(e.LevadoPor) : null;

			// ============================ QUEM VOA ALTO SOME DE VISTA -- SO PRA BAIXO ============================
			// "Se a pessoa estiver voando muito alto, as pessoas que estao no chao nem conseguem ver
			// elas -- so se voar alto tambem." A regra e ASSIMETRICA (ver `Voo.Enxerga`): de cima se
			// enxerga TUDO o que esta abaixo, e pra cima ha um andar de folga -- quem paira rasante
			// continua visivel pra quem esta no chao, e tem que continuar, porque ele pode bater neles
			// (`Voo.PodeAcertar(1, 0)`); levar soco de alguem invisivel seria pior que injusto, seria
			// incompreensivel.
			//
			// A ORDEM DOS ARGUMENTOS E A REGRA INTEIRA, e por isso eles vao NOMEADOS: trocar os dois
			// compila e inverte o jogo. Quem pergunta e sempre o corpo LOCAL.
			//
			// FILTRAR AQUI E NAO NO SERVIDOR e a mesma escolha do `Oculto` (ver EntityState): o
			// snapshot de uma zona e UM buffer compartilhado, e recortar por destinatario custaria um
			// buffer por jogador. Fica anotado o que e: quem mexer no cliente ve quem voa alto.
			// E e o que faz esta correcao NAO custar banda: o de cima ja RECEBIA quem estava embaixo
			// -- ele so estava apagando o node. Nao ha pacote novo, nao ha filtro por destinatario.
			// ==================================================================================================

			// ============================ O KI DELE ACIMA DOS 100% -- E ISSO NAO E SO DA CHAMA ============================
			// O bit `Sobrecarregado` ja viajava e ja era consumido AQUI, so que entregue exclusivamente a
			// `CargaVisual`. O contorno do corpo alheio, que e a outra coisa que ele decide, foi escrito
			// pela FORMA por todo esse tempo -- e era o "quem se transforma fica sempre com a outline
			// mesmo sem ativar a aura" que o dono viu.
			//
			// FORA DO `if` DA CARGA de proposito: o contorno nao depende do node `Carga` existir, e
			// pendurar a segunda regra dentro da guarda da primeira e literalmente como esta se perdeu.
			// Ver `MarcarSobrecarga`, que so trabalha quando o bit MUDA.
			// =========================================================================================================
			MarcarSobrecarga(e.Id, e.Sobrecarregado);
			MarcarKaioken(e.Id, e.Kaioken);
			MarcarDesfeito(e.Id, e.Ocupacao == Jandirus.Core.World.Ocupacao.Desfeito);
			// (2026-11-01, o pedido 219) ...E A GOSMA DO MAJIN: o boneco da lugar a gosma -- ver `MarcarGosma`.
			MarcarGosma(e.Id, e.Ocupacao == Jandirus.Core.World.Ocupacao.Gosma);
			// (v0.3.0) ...E O SOL DO ULTIMATO SOBRE O CHEFE -- ver `MarcarSupernova`.
			MarcarSupernova(e.Id, e.Ocupacao);
			// (v0.4.0) ...E A ESFERA VERDE DE QUEM CARREGA O DEMONIC SAIYAN (e, 2026-10-17, de quem grita o desabafo) -- ver `MarcarEsferaDemoniaca`.
			MarcarEsferaDemoniaca(e.Id, e.Ocupacao);
			// (2026-10-17) ...E A VITIMA DA EXECUCAO DO BIO SECANDO -- ver `MarcarSecando`.
			MarcarSecando(e.Id, e.Ocupacao == Jandirus.Core.World.Ocupacao.Secando);
			// (2026-10-18) ...E QUEM DORME O SLEEP DO MAJIN -- ver `MarcarDormindo`.
			MarcarDormindo(e.Id, e.Ocupacao == Jandirus.Core.World.Ocupacao.Dormindo);
			// ...E O CHAO TREMENDO EM VOLTA DELE. Mesmo molde: bit do snapshot, estado no node do corpo.
			MarcarCargaAlta(e.Id, e.CargaAlta);

			// ============================ E QUEM ESTA DIRIGINDO AQUELE CORPO ============================
			// Irmao exato da linha acima -- outro bit do snapshot que so trabalha quando MUDA, e que
			// decide um pixel do desenho. Aqui ele decide a PUPILA: branca enquanto a furia lendaria
			// dirige, verde quando o dono retoma (`Catalogo.CorDoOlho(d, semRedeas)`).
			//
			// ISTO E INFORMACAO DE JOGO E NAO ENFEITE, e por isso ela nao podia ficar so na tela do
			// dono: quem esta lutando contra um Legendary precisa saber se o que vem em cima dele e uma
			// pessoa decidindo ou um corpo largado -- as duas coisas se enfrentam de jeitos diferentes.
			// =======================================================================================
			AoMudarPosse(e.Id, e.SemRedeas);

			// ...E SE AQUELE CORPO ESTA DENTRO DE UMA NAVE. Mesmo molde dos dois de cima: bit do
			// snapshot, trabalho so na virada. Ver `MarcarNaNave`.
			MarcarNaNave(e.Id, e.Pilotando, e.NaveGrande);

			// A CARGA DO RAIO DELE. Mesmo molde ainda: estado do snapshot, node filho, trabalho so
			// quando ele vira. Quem esta lutando precisa ver o adversario REUNINDO o feixe -- e o
			// aviso de "sai da frente" que o original da, e sem ele a unica pista de que um raio vem
			// vindo seria o raio. Ver `MarcarCargaDeRaio`.
			MarcarCargaDeRaio(e.Id, e, (Facing)e.Facing);

			// A AURA DE POWER-UP DO OUTRO. Vem no snapshot justamente pra isto (ver
			// EntityState.Carregando): quem esta lutando precisa ver o adversario juntando poder.
			// OS DOIS BITS, CRUS: e a `CargaVisual` quem decide que "C ou excesso" acende -- a mesma
			// decisao do corpo local. Ver a nota em `CargaVisual.Definir` (o relato de 2026-09-04).
			if (r.GetNodeOrNull<CargaVisual>(CaminhoDaCarga) is { } cg)
			{
				cg.Definir(e.Carregando, e.Sobrecarregado);
				// ...E O SOM TAMBEM, E ELE SEGUE O **ESTADO** DA CARGA, NAO A AURA. Quem esta do lado ouve o
				// zumbido de quem junta energia, como ouve o soco -- e ele e posicional (um
				// `AudioStreamPlayer2D` pendurado no corpo), entao o volume cai com a distancia sem mais nada.
				//
				// ============================ ERA O BIT DA AURA (item 5a do playtest de 2026-10-10) ============================
				// Esta linha lia `e.Carregando`, que o servidor preenche com o VISUAL (`pl.AuraDaCarga`: so
				// quem tem `canPower`, e so parado). O zumbido do PROPRIO corpo segue outra coisa -- o efeito
				// `carregando`, que e o estado da tecla --, entao quem so tinha Ki Unlocked se ouvia
				// carregando e era mudo pra todo mundo em volta: *"os sons de carregar ki so tocam para o
				// proprio jogador"*. Agora as duas pontas seguem o MESMO campo do servidor (`pl.Carregando`):
				// la pelo efeito, aqui pelo bit `EntityState.Reunindo`. E e o que o original faz -- o laco do
				// `aurapowered.wav` toca pra quem tem a vista QUALQUER mob com `poweruprunning`
				// (`Sound.dm:72-73`).
				// ==============================================================================================================
				// `retrato`: isto e o estado lido no snapshot, nao uma transicao vista -- quem ja estava
				// carregando quando eu entrei nao "comecou" agora (ver `CargaVisual.Som`).
				cg.Som(ZumbidoSegueAAuraDeTeste ? e.Carregando : e.Reunindo, retrato: true);
			}
			if (VisualDe(e.Id) is { } quemCarrega481) quemCarrega481.Reunindo = e.Reunindo;   // (2026-12-22, o pedido 481) a pose do C

			// INVISIVEL: some, mas o no CONTINUA VIVO e recebendo posicao. Apagar o corpo faria
			// ele reaparecer no lugar errado quando voltasse (o cliente teria perdido a
			// interpolacao inteira) -- e reaparecer teleportando entrega quem estava escondido.
			//
			// ============================ UMA ATRIBUICAO SO, E ISTO ERA UM DEFEITO DE PE ============================
			// A regra do voo alto (o bloco comentado la em cima) era escrita numa linha propria e
			// APAGADA aqui, vinte linhas depois, por um `r.Visible = !e.Oculto` que nao olhava altura
			// nenhuma -- a ultima escrita vence sempre. Ou seja: quem voava alto continuava desenhado
			// na tela de quem estava no chao, e o comentario descrevia uma regra que nao existia.
			// Achado pela bancada do balao de fala (`--diagbalao`), que perguntou se o texto some
			// junto com o dono.
			// ==================================================================================================
			bool escondidoPelaAltura = !Jandirus.Core.World.Voo.Enxerga(
							andarDeQuemOlha: Jandirus.Core.World.Voo.Andar(_local?.Altitude ?? 0f),
							andarDeQuemEVisto: Jandirus.Core.World.Voo.Andar(e.Altitude));
			// E QUEM ESTA NUM INTERIOR QUE EU NAO VEJO NAO E DESENHADO (2026-10-08) -- ver `Visao.Esconde`.
			// Pelos PES, e pela posicao do NO (a desenhada, que anda atras do retrato): quem atravessa a
			// porta some e aparece junto com o sprite, e nao um passo antes dele. E a mesma escolha do
			// `Oculto` logo acima, pelo mesmo motivo: o no continua vivo e recebendo posicao.
			bool noBreu = _veu.Esconde(r.GlobalPosition + new Vector2(0, Jandirus.Core.World.MoveRules.FeetOffsetY));
			r.Visible = !e.Oculto && !escondidoPelaAltura && !noBreu;
			// QUEM SOME POR ALTURA DEIXA A SOMBRA NO CHAO (dono, 2026-09-07). O node inteiro fica escondido
			// (e o que a bancada da vista mede, e o que esconde o balao junto), entao a sombra e um node a
			// PARTE, do mundo, que segue o chao dele enquanto ele estiver alto demais pra ser visto. Quem
			// some por INVISIBILIDADE (a tecnica, `Oculto`) nao ganha sombra -- sumir e o ponto dela.
			SombraDeQuemVoaAlto(e.Id, r, mostrar: !e.Oculto && escondidoPelaAltura);
		}
	}

	// =====================================================================
	// O TILE ALTO NO BREU -- a cama que aparecia por cima da parede
	// =====================================================================
	/// <summary>
	/// DEFEITO INJETADO (bancada): o tile alto de um interior que nao se ve continua pintado -- a metade de
	/// cima da cama aparece por cima da parede, vista de fora. E o mundo de antes do conserto. Falso em
	/// jogo, sempre.
	/// </summary>
	public static bool AltoNoBreuFicaDeTeste;

	/// <summary>
	/// OS TILES ALTOS (mais de um tile de altura) DA CAMADA DE OBJETOS QUE ESTAO SOB TETO, por celula: em
	/// que camada, e qual tile -- o bastante pra apagar e repor.
	///
	/// ============================ A FATIA DE CAMA POR CIMA DA PAREDE ============================
	/// O dono (2026-10-09): *"principalmente na cidade do planeta vegeta onde tem as casas, la tem varios
	/// icones cortados"*. Um deles nao era do conversor: a cama e a estante das casas tem 32x64, e a
	/// metade de cima do desenho invade a celula de CIMA -- que, encostada na parede, e a parede. De
	/// dentro isso e o certo (a cabeceira na frente da parede). De fora, a parede e clara (e um furo no
	/// veu, ver `Visao`) e o interior e breu: sobrava a metade da cama pintada em cima da fachada.
	///
	/// No BYOND o objeto mora num turf, e turf que o olho nao ve nao e desenhado -- com tudo o que esta
	/// nele. E a regra que o corpo e a maquina ja seguem aqui (`Visao.Esconde`, logo acima); faltava o
	/// TILE. Ele nao e node: some apagando a celula, e volta sendo reescrito -- por isso a lista guarda
	/// qual tile era.
	/// ==============================================================================================
	///
	/// A LISTA E DE QUEM ESTA PINTADO: o cenario chega aos pedacos de 64x64, e cada pedaco pintado anota
	/// os dele (<see cref="AnotarAltosSobTeto"/>). Sao dezenas -- as casas tem duas camas e duas estantes.
	/// </summary>
	private readonly Dictionary<Vector2I, (TileMapLayer Camada, int Fonte, Vector2I Atlas)> _altosSobTeto = [];
	private readonly HashSet<Vector2I> _altosEscondidos = [];

	/// <param name="pedaco">O pedaco que acabou de ser pintado; nulo = a zona inteira (a cena que voltou do cache ja pintada).</param>
	private void AnotarAltosSobTeto(Rect2I? pedaco)
	{
		if (_teto.Largura == 0) return;   // zona sem interior: nao ha o que esconder

		foreach (TileMapLayer camada in _camadas)
		{
			// SO A CAMADA DE OBJETOS (a que ordena por Y): chao e decoracao sao tiles de um tile so.
			if (!IsInstanceValid(camada) || !camada.YSortEnabled || camada.TileSet is not { } ts) continue;

			if (pedaco is { } r)
			{
				for (int y = r.Position.Y; y < r.End.Y; y++)
					for (int x = r.Position.X; x < r.End.X; x++)
						AnotarAlto(camada, ts, x, y);
			}
			else _colisao?.ParaCadaCelulaQueNasceuDentro((x, y) => AnotarAlto(camada, ts, x, y));
		}
	}

	private void AnotarAlto(TileMapLayer camada, TileSet ts, int x, int y)
	{
		if (!CelulaSobTeto(x, y)) return;
		var c = new Vector2I(x, y);
		int fonte = camada.GetCellSourceId(c);
		if (fonte < 0 || ts.GetSource(fonte) is not TileSetAtlasSource atlas
			|| atlas.TextureRegionSize.Y <= ZoneCollision.TileSize) return;

		// O TILE ESTA PINTADO AGORA (o pedaco acabou de chegar, ou a cena voltou inteira do cache).
		_altosSobTeto[c] = (camada, fonte, camada.GetCellAtlasCoords(c));
		_altosEscondidos.Remove(c);
	}

	/// <summary>No ritmo do retrato, como o corpo e a maquina: apaga o tile alto que entrou no breu e repoe o que saiu.</summary>
	private void EsconderAltosNoBreu()
	{
		if (_altosSobTeto.Count == 0) return;

		const int t = ZoneCollision.TileSize;
		foreach ((Vector2I c, (TileMapLayer camada, int fonte, Vector2I atlas)) in _altosSobTeto)
		{
			bool esconder = !AltoNoBreuFicaDeTeste && _veu.Esconde(new Vector2((c.X + 0.5f) * t, (c.Y + 0.5f) * t));
			if (esconder == _altosEscondidos.Contains(c) || !IsInstanceValid(camada)) continue;

			if (esconder) { camada.EraseCell(c); _altosEscondidos.Add(c); }
			else { camada.SetCell(c, fonte, atlas); _altosEscondidos.Remove(c); }
		}
	}

	/// <summary>Repoe tudo o que o breu apagou e esquece a lista: a cena vai pro cache, ou vai embora.</summary>
	private void SoltarAltosSobTeto()
	{
		foreach (Vector2I c in _altosEscondidos)
			if (_altosSobTeto.TryGetValue(c, out (TileMapLayer Camada, int Fonte, Vector2I Atlas) a) && IsInstanceValid(a.Camada))
				a.Camada.SetCell(c, a.Fonte, a.Atlas);
		_altosEscondidos.Clear();
		_altosSobTeto.Clear();
	}

	/// <summary>Quantos tiles altos sob teto estao anotados, e se o desta celula esta apagado pelo breu -- so pras bancadas.</summary>
	public int AltosSobTetoDeTeste => _altosSobTeto.Count;
	public bool AltoEscondidoDeTeste(int cx, int cy) => _altosEscondidos.Contains(new Vector2I(cx, cy));

	/// <summary>
	/// A MAQUINA QUE ESTA NUM INTERIOR QUE EU NAO VEJO NAO E DESENHADA -- a mesma regra do corpo, logo
	/// acima, e no mesmo ritmo (o do retrato). O veu ja cobre a celula dela; o que ele nao cobre e o
	/// que SOBRA da celula: a bancada de pesquisa tem 96 px de largura e 64 de altura, e encostada na
	/// parede ela aparecia pelo furo da fachada.
	///
	/// A lista e a que o <see cref="DesenharObras"/> acabou de plantar -- sem varrer os atores a cada
	/// retrato atras de construcao.
	/// </summary>
	private void EsconderObrasNoBreu()
	{
		const int t = ZoneCollision.TileSize;
		foreach (ObraDesenhada o in _obrasNaCena)
			if (IsInstanceValid(o))
				// o no fica na BASE da celula (canto de baixo, a esquerda); o meio dela e meio tile pra dentro
				o.Visible = !_veu.Esconde(o.GlobalPosition + new Vector2(t / 2, -t / 2));
	}

	/// <summary>As construcoes plantadas na cena agora. Ver <see cref="EsconderObrasNoBreu"/>.</summary>
	private readonly List<ObraDesenhada> _obrasNaCena = [];

	/// <summary>
	/// BANCADA: das construcoes que estao SOB TETO nesta cena, quantas ha e quantas o veu escondeu.
	/// (`--diagsombra` -- o balcao do Banco visto de fora.)
	/// </summary>
	public (int SobTeto, int Escondidas) ObrasNoBreuDeTeste
	{
		get
		{
			const int t = ZoneCollision.TileSize;
			int n = 0, escondidas = 0;
			foreach (ObraDesenhada o in _obrasNaCena)
			{
				if (!IsInstanceValid(o)) continue;
				Vector2 meio = o.GlobalPosition + new Vector2(t / 2, -t / 2);
				if (!CelulaSobTeto((int)MathF.Floor(meio.X / t), (int)MathF.Floor(meio.Y / t))) continue;
				n++;
				if (!o.Visible) escondidas++;
			}
			return (n, escondidas);
		}
	}

	/// <summary>
	/// O NOME DO LUGAR, pra tela de carregamento. O espaco nao tem entrada no catalogo.
	/// </summary>
	private string NomeDaZona(ZoneKey z)
	{
		if (Jandirus.Core.World.Espaco.EhEspaco(z)) return "Espaço";
		return _catalogo?.Get(z)?.Zona.Replace('_', ' ') is { Length: > 0 } n ? n : z.Name.Replace('_', ' ');
	}

	/// <summary>
	/// APAGA TODOS OS CORPOS REMOTOS. Chamado ao trocar de zona -- ver o `ZoneChanged`.
	///
	/// A APARENCIA CONTINUA GUARDADA de proposito: `_looks` e a ficha visual de cada pessoa, e ela
	/// chega UMA vez por sessao (`PeerLook`). Jogar fora aqui faria quem voltasse pro mesmo planeta
	/// aparecer com o corpo padrao ate o servidor reenviar -- e ele so reenvia em troca de zona,
	/// entao seria um boneco errado a cada ida e volta.
	/// </summary>
	private void EsvaziarRemotos()
	{
		// ============================ A FORMA DELES VAI JUNTO, E AQUI ELA DIVERGE DO `_looks` ============================
		// A aparencia de ficha fica de proposito (o paragrafo acima). O estado de forma NAO pode ficar:
		// eu acabei de sair da zona daquela gente, e o servidor so vai voltar a falar deles quando eu
		// pisar de novo onde eles estao -- e ele so manda pacote de QUEM TEM O QUE DIZER
		// (`GameServer.MandarEstadoDeForma` cala sobre quem esta na base). Guardando, um Super Saiyajin
		// que voltou ao normal enquanto eu estava em Namek renasceria dourado na minha tela quando eu
		// voltasse, e a memoria velha nunca mais seria contestada.
		//
		// SO OS REMOTOS. O meu id nao esta em `_remotos` e o meu boneco nao e destruido aqui: apagar a
		// minha propria linha deixaria o `VestirCorpoInteiro` do proximo corpo local sem o que vestir.
		// (2026-11-23, o pedido 242) ...E OS QUE ESPERAVAM A VEZ DE NASCER (`_aNascer`): a forma chega por pacote proprio, antes do boneco, e
		// quem ainda estava na fila ja pode ter a dele escrita aqui. Varrendo so o `_remotos` essa memoria ficava de pe, e o mesmo id
		// reaparecendo noutro planeta, ja na base, nasceria transformado.
		foreach (int id in _remotos.Keys.Concat(_aNascer.Keys))
		{
			_formaDaZona.Remove(id);
			_feraDaZona.Remove(id);
			// E O QUE A FORMA E O KI DELES DEIXARAM ESCRITO. As duas tabelas sao DERIVADAS das de
			// cima (a receita do contorno vem da forma; a sobrecarga vem do snapshot, que so chega
			// de quem divide a zona comigo), entao elas tem que morrer na mesma linha -- senao o
			// mesmo id reaparecendo noutro planeta herda o contorno de uma forma que ja acabou.
			_contornoDaForma.Remove(id);
			_sobrecarregados.Remove(id);
		}

		foreach (RemotePlayer r in _remotos.Values) r.QueueFree();
		_remotos.Clear();
		// (2026-11-23, o pedido 242) E A FILA DE NASCIMENTO VAI JUNTO: quem esperava a vez e da zona que ficou pra tras -- nasceria no
		// planeta novo, no lugar em que estava no velho. Ver `World.FilaDeNascimento.cs`. E AS VAGAS DESTE QUADRO TAMBEM: quem saiu da tela
		// saiu da zona de antes, e a vaga dele nao e pros corpos do primeiro retrato da zona nova (a morte em massa que me leva junto).
		_aNascer.Clear();
		_folhasNoAr.Clear();
		_saidasNoQuadro = 0;

		// OS TIROS SAEM COM OS CORPOS, e pelo mesmo motivo: eles sao da zona que ficou pra tras.
		EsvaziarTiros();

		if (GameClient.Instance is { } c && c.AlvoId != 0)
		{
			_marca = null;
			c.SendAlvo(0);
		}
	}

	/// <remarks>
	/// `internal` pelo mesmo motivo do <see cref="AoReceberSnapshot"/>: e o par dele. A memoria de forma
	/// que aquele metodo consome e ESTE que apaga, e "apagar" e uma regra com consequencia visivel (um
	/// Super Saiyajin que voltou ao normal fora do meu campo de visao nao pode renascer dourado na minha
	/// tela). Provar isso exige as duas pontas na mesma bancada.
	/// </remarks>
	internal void AoSair(int id)
	{
		// (2026-10-17) O CORPO JA SECO PELA EXECUCAO DO BIO NAO SOME A SECO: ele se desfaz em PO no lugar -- ver `CorpoSecando`.
		if (_remotos.TryGetValue(id, out RemotePlayer? seco) && seco.GetNodeOrNull<CorpoSecando>(CorpoSecando.NomeDoNode) is { } s
			&& s.Quanto >= CorpoSecando.SecoOBastante)
			PoeiraDeEstrago.Soltar(_atores, seco.Position, default, CorpoSecando.DoPo);
		// (2026-11-23, o pedido 242) O CORPO QUE SAI DA TELA ABRE UMA VAGA de nascimento neste quadro (`AnotarSaida`): e por ela que o
		// cadaver entra no mesmo quadro em que o vivo sai, mesmo numa morte em massa -- ver `World.FilaDeNascimento.cs`.
		if (_remotos.Remove(id, out RemotePlayer? r)) { r.QueueFree(); AnotarSaida(); }
		// E QUEM SAIU ANTES DE NASCER sai da fila de nascimento: sem esta linha o corpo de quem ja foi embora nasceria daqui a alguns
		// quadros, parado onde o retrato o mostrou por ultimo, e ficaria ali ate a troca de zona.
		_aNascer.Remove(id);
		_folhasNoAr.Remove(id);
		SombraDeQuemVoaAlto(id, null, mostrar: false);
		_looks.Remove(id);
		// E A QUE ESTAVA ESPERANDO A VIRADA, NA MESMA LINHA DO `_looks`. Quem SAIU nao tem aparencia
		// nenhuma pra vestir mais tarde -- e a cena que ficou pendurada nele vai virar assim mesmo
		// (o corpo sumiu, ver `Transformacao.Soltar`), achando a fila vazia, que e o certo.
		_pendentes.Remove(id);
		_nomes.Remove(id);

		// A FORMA MORRE COM A PESSOA, e aqui ela DIVERGE do `_looks` (que fica de proposito). A
		// aparencia de ficha e permanente e chega uma vez por sessao; a forma e volatil -- quem saiu de
		// vista pode voltar em outra forma, ou na base. Guardar seria vestir o boneco que renasce com um
		// estado que o servidor nao afirma mais. E ele afirma de novo na entrada: `SincronizarFormas`.
		_formaDaZona.Remove(id);
		_feraDaZona.Remove(id);
		// E as duas tabelas que DERIVAM delas -- ver o irmao deste bloco no `EsvaziarRemotos`.
		_contornoDaForma.Remove(id);
		_sobrecarregados.Remove(id);

		// A FUSAO SAI JUNTO COM A FORMA, e nao junto com o `_looks`. Ela e do lado VOLATIL da divisa que
		// o bloco acima descreve: a aparencia de ficha e permanente, mas uma fusao dura 15 ou 30 minutos
		// e pode acabar longe dos meus olhos. Guardar o bit faria o boneco renascer com cabelo vermelho
		// de SSJ4 depois de a fusao ter se desfeito -- um estado que o servidor nao afirma mais.
		//
		// E ele afirma de novo na entrada, pelo mesmo caminho da forma: `TrocarAparencias` reapresenta
		// TODO mundo da zona a quem chega (e quem chega a todo mundo), e o bit vem no pacote.
		_fusaoDaZona.Remove(id);

		// O ALVO SAIU DE CENA. A marca morre junto com o corpo dela (e filha), mas a referencia
		// ficaria pendurada -- e o servidor tambem solta o alvo do lado dele (ver Marcado()).
		if (GameClient.Instance is { } c && c.AlvoId == id)
		{
			_marca = null;
			c.SendAlvo(0);
		}
	}

	// =====================================================================
	// O GOLPE CHEGOU
	// =====================================================================
	/// <summary>
	/// Segundos sem golpe ate a musica de luta sair do ar.
	///
	/// ERA 12, E O DONO SENTIU: "o tempo de combate ta mt curto, mt menor do q era no byond". Ele
	/// esta certo e o numero do original e explicito -- `combat_tag_duration = 900` decisegundos,
	/// com o comentario "(900 = 1 min 30 s)" (`UpdateFightingList.dm:8`). Doze segundos faziam a
	/// musica cair no meio de qualquer briga que tivesse uma pausa pra recuperar folego, que e
	/// justamente o ritmo deste combate.
	///
	/// E O MESMO NUMERO do <c>CombatKnobs.TagDeCombate</c> de proposito: a musica e a tag sao a
	/// MESMA coisa vista de dois lados. Deixar duas constantes livres foi o que permitiu elas
	/// divergirem em 7,5x sem ninguem notar.
	/// </summary>
	/// ( e nao  porque a do Core e um campo ajustavel de balanceamento --
	/// e ler o valor VIVO e justamente o que garante que as duas nao voltem a divergir.)
	private static double SegundosDeLuta => Jandirus.Core.Combat.CombatKnobs.TagDeCombate;
	private double _lutaAte;

	/// <summary>
	/// A TAG DE COMBATE DESTE CLIENTE esta de pe? -- o MESMO relogio que segura a musica de luta.
	///
	/// ============================ ELE E UM AVISO, E NUNCA UMA REGRA ============================
	/// Quem le isto e a <see cref="TelaDeMeditacao"/>, pra escrever *"voce esta em combate"* ao lado
	/// da meditacao profunda. E so isso: **nao apaga botao nenhum**, porque nem o servidor nem o DM
	/// recusam quem esta brigando (ver `DimensaoMental.PorQueNaoMergulhar`), e um cliente que
	/// recusasse por conta propria estaria inventando uma regra que a autoridade nao tem.
	///
	/// E um ESPELHO local, alimentado pelos golpes que me envolvem (`AoGolpe`) -- o mesmo espelho
	/// que a trilha ja usava, com o mesmo numero do Core. Ele pode discordar do servidor por um
	/// golpe que eu nao vi; um aviso que erra pra menos e um aviso a menos, e um botao apagado por
	/// engano seria um caminho fechado.
	/// ====================================================================================
	/// </summary>
	public bool NaLuta => _lutaAte > 0;

	/// <summary>
	/// BANCADA: adianta a QUEDA da tag de combate deste cliente, deixando <paramref name="faltando"/> segundos.
	/// Devolve falso se ela nao estava de pe.
	///
	/// So o relogio anda: quem derruba a tag continua sendo o `_Process`, com o `PararCamada` e o motivo de
	/// sempre. E a irma da `AudioDirector.AdiantarParaOFimDeTeste`, e pelo mesmo motivo -- a tag dura 90 s, e a
	/// `--diagestouro` precisa de tres LUTAS no mesmo processo (o primeiro golpe de cada uma sorteia e poe no ar
	/// uma faixa nova).
	/// </summary>
	public bool AdiantarAQuedaDaTagDeTeste(double faltando = 0.2)
	{
		if (_lutaAte <= 0) return false;
		_lutaAte = Math.Min(_lutaAte, faltando);
		return true;
	}

	/// <summary>
	/// (2026-12-12, o pedido 367) O SERVIDOR TIROU A MINHA TAG (`S2C.FimDoCombate`): eu matei quem estava em combate comigo. O espelho cai
	/// na hora e a musica de luta para -- o mesmo `PararCamada` da queda pelo relogio (no `_Process`), assinado com outro motivo, e o
	/// mesmo respeito ao perigo do chao, que segura a trilha de combate. A regra mora no servidor (`GameServer.SairDoCombateAoMatar`) e
	/// aqui so se obedece: o pacote vem pelo canal ordenado do `S2C.Hit`, no tique seguinte ao abate, entao o golpe fatal que acabou de
	/// rearmar o espelho ja passou por aqui. Com a tag no chao nao ha o que parar, nem o que escrever no diario.
	/// </summary>
	private void FimDoCombateDoServidor()
	{
		if (_lutaAte <= 0 || RoboDeTrilha.FimDoCombateSurdoDeTeste) return;   // a contraprova do robo (`--fimdecombatesurdo`): falsa em jogo
		_lutaAte = 0;   // o espelho da tag, no chao
		if (!CombateSeguradoPeloPerigo)
			AudioDirector.Instance?.PararCamada(AudioDirector.Camada.Combate, "o servidor tirou a tag: o alvo morreu");
	}

	/// <summary>
	/// O relato de um golpe, vindo do servidor. Aqui NAO se calcula nada -- o resultado ja
	/// veio decidido. O que este metodo faz e traduzir o desfecho no que o jogador sente:
	/// piscada, som e a musica de combate entrando.
	///
	/// O DANO so vem quando eu sou um dos dois envolvidos. De espectador o evento chega sem
	/// numero -- da pra ver a briga, nao pra ler a ficha alheia.
	/// </summary>
	/// <summary>
	/// EU ENXERGO O QUE NASCE INVISIVEL? O `see_invisible` de quem olha, pela raca e linhagem do MEU
	/// personagem (`Core.Combat.VisaoDoInvisivel`). E funcao do que o servidor me mandou na ficha de
	/// atributos -- nao ha estado novo aqui.
	/// </summary>
	private static bool VejoOInvisivel() =>
		GameClient.Instance is { } c
		&& Jandirus.Core.Combat.VisaoDoInvisivel.Enxerga(c.Atributos.Raca, c.Atributos.Classe);

	/// <summary>
	/// UM GESTO DE UM CORPO (`S2C.Gesto`). Hoje so o sopro: o corpo recomeca a pose de tiro do quadro
	/// zero (a pose em si o snapshot ja segura por meio segundo -- ver `ServerPlayer.GestoAte`) e a
	/// zona ouve o `scouterexplode.ogg` (`Kiai.dm:53`); a lamina saindo acrescenta o `fire_kiblast`
	/// (`:37`). Vale pro MEU corpo tambem: o `LocalPlayer` le a pose do canal pelo snapshot.
	/// </summary>
	private void AoGesto(int quem, byte gesto)
	{
		Node2D? corpo = Corpo(quem);
		if (corpo == null) return;

		// A TECLA X (2026-10-13): so o `descend.wav` -- este gesto nao veste pose. Ver `GestoDoCorpo.Descer`.
		if (gesto == (byte)Protocol.GestoDoCorpo.Descer)
		{
			AudioDirector.EfeitoNoLugar(corpo, Trilha.Descer, 0.8f);
			return;
		}

		// (v0.3.1) A GENKIDAMA SE ERGUE: so o som (`spiritbomb.wav`, `SpiritBomb.dm:41`) -- a bola nasce na mao, sem o gesto de tiro.
		if (gesto == (byte)Protocol.GestoDoCorpo.ErgueAGenkidama)
		{
			AudioDirector.EfeitoNoLugar(corpo, Trilha.KiGenkidamaErguida, 0.6f, 480f);
			return;
		}

		// (v0.3.2) A DEATH BALL SE ERGUE (`deathball_charge`, `DeathBall.dm:39`) E CRESCE (`chargeincrease.ogg`, `:83`): so o som -- ela
		// nasce e renasce na mao, sem o gesto de tiro.
		if (gesto is (byte)Protocol.GestoDoCorpo.ErgueADeathBall or (byte)Protocol.GestoDoCorpo.CresceADeathBall)
		{
			AudioDirector.EfeitoNoLugar(corpo, gesto == (byte)Protocol.GestoDoCorpo.ErgueADeathBall
				? Trilha.KiDeathBallErguida : Trilha.KiDeathBallCresce, 0.6f, 480f);
			return;
		}

		// (v0.3.0) O SPIN ATTACK DA A VOLTA INTEIRA: o desenho do corpo passa pelas quatro direcoes (`CharacterVisual.Girar`), na
		// tela de todo mundo -- e o MEU corpo, que nao recebe pose por snapshot, segura a pose de golpe pelo relogio dele.
		if (gesto == (byte)Protocol.GestoDoCorpo.Giro)
		{
			double volta = Protocol.GiroMs / 1000.0;
			VisualDe(quem)?.Girar(volta);
			if (_local != null && GameClient.Instance?.LocalId == quem) _local.PosarDeGolpe(volta);
			return;
		}

		// (2026-12-23, o pedido 481) O GOLPE SEM RELATO (o vislumbre do embate, o saco de pancada): todas as telas desenham o mesmo, sem som.
		if (gesto - (byte)Protocol.GestoDoCorpo.Golpe is >= 0 and < 4 and var golpe481)
		{
			VisualDe(quem)?.RestartState("attack", Protocol.AttackPoseMs / 1000.0, golpe481);
			return;
		}

		VisualDe(quem)?.RestartState("blast");
		AudioDirector.EfeitoNoLugar(corpo, Trilha.Kiai, 0.8f);
		if (gesto == (byte)Protocol.GestoDoCorpo.KiaiComLamina)
			AudioDirector.EfeitoNoLugar(corpo, Trilha.LaminaDeAr, 0.7f);
	}

	/// <summary>O servidor virou o MEU corpo (`S2C.Olhar`): o ataque de ki em alguem marcado. Ver `LocalPlayer.ReceberOlhar`.</summary>
	private void AoCravarOlhar(Jandirus.Core.World.Facing olhar) => _local?.ReceberOlhar(olhar);

	private void AoGolpe(Protocol.HitEvent h)
	{
		Node2D? quemBate = Corpo(h.Atacante);
		Node2D? quemLeva = Corpo(h.Alvo);

		// CADA GOLPE E UM `flick("Attack")`: a animacao de quem bateu recomeca do primeiro quadro, no
		// meu corpo e nos remotos. Antes so a ENTRADA na pose `Atacando` reiniciava (`LocalPlayer` e
		// `RemotePlayer`); numa sequencia de socos a pose nao sai de `Atacando`, entao o segundo golpe
		// em diante nao animava -- e, agora que o soco toca uma vez e devolve o corpo ao parado
		// (`CharacterVisual`), sem esta linha os socos seguintes nem apareceriam. O relato sai pra todo
		// golpe, acertando ou nao (`AnunciarSocoNoAr`), que e exatamente quando o `flick` toca no DM.
		// SO NO GOLPE DE CORPO (2026-09-23). Um relato com ponto de impacto e um TIRO acertando: o atirador esta
		// segurando o raio (ou ja soltou a bola), e reiniciar o `attack` dele a cada moida de 0,2 s o fazia
		// tremer na pose. O `flick` do DM e do soco.
		if (!h.TemPonto) VisualDe(h.Atacante)?.RestartState("attack", Protocol.AttackPoseMs / 1000.0, h.Golpe);
		// (2026-10-15) E O GOLPE QUE O SERVIDOR DEU POR MIM (a tecnica que soca sozinha -- o Lariat, o Zanzoken Rush): o corpo
		// LOCAL nao recebe pose por snapshot, e o `RestartState` de cima durava um quadro (o `LerAcoes` passa por cima). Ver
		// `LocalPlayer.GolpeDoServidor`, que nao encurta o soco do teclado.
		if (!h.TemPonto && _local != null && quemLeva != null && GameClient.Instance is { } euSou && h.Atacante == euSou.LocalId)
			_local.GolpeDoServidor(quemLeva.Position);

		bool souEu = GameClient.Instance is { } c && (h.Atacante == c.LocalId || h.Alvo == c.LocalId);

		// A IMAGEM REMANESCENTE, agora pra TODOS -- inclusive pra mim.
		//
		// Antes o meu vulto saia na tecla, sem esperar a rede, "pro controle nao ter atraso". So que
		// o cliente nao sabe se a investida aconteceu (alvo, Ki, parede) e ficava deixando miragem
		// parado. Quem sabe e o servidor, e ele responde no relato -- pro meu corpo o vulto sai na
		// posicao GUARDADA de antes do golpe (ver LocalPlayer._deOndeSai), entao o atraso da rede
		// nao muda onde ele aparece.
		// O RASGO DA INVESTIDA sai quando o servidor CONFIRMA que houve arranque.
		//
		// Ele saia na tecla, e o dono pegou: "ao ficar parado e bater segurando o shift ele faz o
		// som de corrida". Segurar SHIFT e apertar espaco parado nao investe em nada -- nao ha
		// alvo, o `Aproximar` desiste na primeira linha -- mas o cliente ja tinha tocado o som.
		// Quem sabe se houve deslocamento e quem o executa.
		if (h.Investiu && quemBate != null)
		{
			AudioDirector.EfeitoNoLugar(quemBate, Trilha.Dash, 0.7f);
			_investiuAgora = true;   // o `AoPiscar` deste mesmo gesto nao repete som
		}

		// A MIRAGEM DO DASH NAO NASCE MAIS AQUI.
		//
		// Ela nascia, e pro corpo REMOTO nascia no lugar errado: este relato nao carrega posicao, e
		// a chamada caia em `corpo.GlobalPosition` -- o vulto aparecia onde o corpo JA tinha
		// chegado, em vez de onde ele saiu. Agora o servidor anuncia a piscada pelo `S2C.Zanzo`,
		// que leva o ponto de PARTIDA, e o `AoPiscar` desenha os dois casos pelo mesmo caminho.
		//
		// (O corpo LOCAL continua usando a posicao que ELE guardou no instante do gesto -- ver
		// `LocalPlayer.DeixarVulto`. O `AoPiscar` ja trata isso.)

		// ============================ O ATACANTE CHEGA JUNTO COM O SOCO ============================
		// O arranque e um teleporte de servidor de ate 128 px que acontece no MESMO instante em que
		// este relato e emitido -- mas a posicao nova so viria no snapshot do proximo tique, e o
		// corpo remoto ainda interpolaria ate la. Enquanto isso a faisca, que nasce no MEIO dos dois
		// corpos DESENHADOS, estourava no chao vazio.
		//
		// O relato agora traz a coordenada (ver `HitEvent.PosAtacante`), e aqui ela e CRAVADA. So
		// pro corpo remoto: o proprio atacante ja recebeu a correcao no mesmo canal confiavel, e o
		// `LocalPlayer` ja aplica sem suavizar.
		// E O ATACANTE SO E CRAVADO NO SOCO: quem atirou de longe nao deu arranque nenhum, e cravar o corpo dele a
		// cada acerto (cinco por segundo num raio) o puxava pra fora da propria linha do tempo.
		if (h.Alvo != 0 && !h.TemPonto && quemBate is RemotePlayer atacante)
			atacante.Cravar(new Vector2(h.PosAtacante.X, h.PosAtacante.Y));

		var desfecho = (Jandirus.Core.Combat.Desfecho)h.Desfecho;
		// ============================ A FAISCA NASCE NO DESENHO, NAO NO NO ============================
		// Voando, o corpo e desenhado ate 160 px acima do no. Tirar o meio das POSICOES DOS NOS punha
		// o clarao no chao enquanto os dois se socavam no ceu -- o mesmo defeito que o rastro de
		// corrida tinha, e a mesma familia da queixa antiga de "a hitbox pega MUITO longe": efeito
		// desenhado longe de onde a acao se ve.
		//
		// Repare que a POSICAO DE VERDADE (a que decide alcance e dano) continua sendo a do no. O que
		// muda aqui e so onde o EFEITO aparece, e ele tem que aparecer onde os corpos estao na tela.
		// =============================================================================================
		Vector2 pa = Desenhado(quemBate), pv = Desenhado(quemLeva);
		Vector2 meio = quemBate != null && quemLeva != null
			? (pa + pv) * 0.5f
			: quemLeva != null ? pv : quemBate != null ? pa : Vector2.Zero;

		// ============================ O TIRO DIZ ONDE ENCOSTOU (dono, 2026-09-23) ============================
		// *"o efeito de hit tem q ser na cabeca do beam e nao no meio dele"*. O meio dos dois corpos e o
		// lugar certo pro soco; pro tiro e o meio do RAIO. O servidor manda o ponto do impacto (a frente da
		// cabeca, na beirada de quem apanhou) RELATIVO ao corpo dele, e ele e somado ao corpo DESENHADO -- que
		// ja carrega a subida do voo e o atraso da linha do tempo. Ver `HitEvent.Ponto`.
		// =============================================================================================
		if (h.TemPonto && quemLeva != null)
			meio = pv + new Vector2(h.Ponto.X, h.Ponto.Y);
		UltimaFaiscaDeTeste = (meio, h.Alvo);
		Vector2 rumo = quemBate != null && quemLeva != null
			? (pv - pa).Normalized()
			: Vector2.Zero;

		switch (desfecho)
		{
			case Jandirus.Core.Combat.Desfecho.Acertou:
			case Jandirus.Core.Combat.Desfecho.Critico:
			{
				bool crit = desfecho == Jandirus.Core.Combat.Desfecho.Critico;
				float forca = h.Nivel switch { >= 3 => 1.35f, 2 => 1.0f, _ => 0.8f };
				if (crit) forca = 1.6f;

				// ============================ CENARIO SO FAZ BARULHO ============================
				// Um acerto SEM alvo e um soco em parede, arvore ou bancada (ver
				// `GameServer.SocarCenario`) -- corpo nenhum, entao `Alvo` vem zero. O relato e o
				// mesmo de propósito, pra o som e o nivel do baque nao precisarem de um segundo
				// canal, mas o DESENHO nao pode ser o mesmo.
				//
				// A faisca nasce no meio dos dois corpos, e sem o segundo corpo esse meio vira a
				// posicao de quem bateu: o clarao estourava EM CIMA do personagem, ao lado da
				// parede, como se ele tivesse acertado a si mesmo. Quem desenha o estrago de
				// cenario e a poeira da celula que cai (`PoeiraDeEstrago`), que ja acontece no
				// lugar certo e so quando algo realmente cede.
				// ===============================================================================
				bool emCorpo = quemLeva != null;

				if (emCorpo)
				{
					Piscar(quemLeva, Quente, crit ? Dourado : Laranja, rumo, crit ? 0.22 : 0.15);
					CombatFx.Impacto(_atores, meio, forca, crit ? Dourado : Colors.White);
					if (crit) CombatFx.Onda(_atores, meio, 96, Dourado);
					Tremer(souEu, crit ? 8f : h.Nivel switch { >= 3 => 5f, 2 => 3f, _ => 1.5f });
				}

				// DOIS sons por golpe, como no original: o assobio sai de quem BATE e o baque
				// de quem APANHA. Separar os dois e o que da direcao ao impacto -- um som so,
				// no meio, soa como se ninguem tivesse acertado ninguem.
				Som(quemBate, Trilha.Assobio, 0.6f);
				Som(quemLeva ?? quemBate, Trilha.Acerto(h.Nivel));
				break;
			}

			case Jandirus.Core.Combat.Desfecho.Aparou:
				Piscar(quemLeva, Gelo, Gelo, rumo, 0.12);
				CombatFx.Impacto(_atores, meio, 0.6f, Gelo);
				// O bloqueio NAO e mudo no original: ele passa pelo mesmo `Damage()` e toca o
				// baque de impacto. Aqui sai abafado, com o "tin" da aparada por cima -- o
				// golpe chegou, so nao chegou inteiro, e o som precisa dizer as duas coisas.
				Som(quemLeva ?? quemBate, Trilha.Acerto(h.Nivel), 0.55f);
				Som(quemLeva ?? quemBate, Trilha.Aparou);
				break;

			case Jandirus.Core.Combat.Desfecho.Contra:
				// O PARRY EM QUEM DEFENDEU (o escudo, o brilho e os dois sons) e o baque em quem bateu: o
				// contra-ataque devolve o golpe, e quem apanha agora e quem BATEU.
				EfeitoDeParry(quemLeva);
				Piscar(quemBate, Quente, Gelo, -rumo, 0.2);
				CombatFx.Impacto(_atores, meio, 1.1f, Gelo);
				Tremer(souEu, 6f);
				Som(quemBate, Trilha.Acerto(2));
				break;

			// O KI QUE O PARRY MANDOU EMBORA (dono, 2026-09-25): a bola voltou pro atirador ou o raio desviou
			// pro lado. So o parry, em quem defendeu -- ninguem apanhou, e o atirador esta longe (quem mostra o
			// resto e o proprio tiro, que muda de rumo na tela). A faisca gelo sai onde o ki encostou.
			case Jandirus.Core.Combat.Desfecho.Rebateu:
				EfeitoDeParry(quemLeva);
				CombatFx.Impacto(_atores, meio, 0.9f, Gelo);
				Tremer(souEu, 3f);
				break;

			// ============================ A ESQUIVA, INTEIRA, COMO O ORIGINAL DESENHAVA ============================
			// O ramo `if(0)//dodge` do DM (`CombatMovement.dm:269-289`) e QUASE tao alto quanto um
			// acerto, e de proposito: quem esquiva precisa SABER que esquivou. Sao tres coisas, e
			// aqui estao as tres, na mesma ordem e nos mesmos donos:
			//
			//   1. `flick('Zanzoken.dmi', M)`      (:286) -- o corpo do DEFENSOR TROCADO por tres quadros
			//   2. `updateOverlay(.../attack)`     (:282) -- faisca em QUEM BATEU, no vazio
			//   3. `emit_Sound` x2                 (:284-285) -- os dois sons, de quem bateu
			//
			// ============================ O ANEL SAIU, E E DIVERGENCIA DELIBERADA DO DM ============================
			// O `createShockwavemisc(M.loc,1)` (:283) EXISTE no original e desenhava um anel de 128 px
			// nos pes do defensor. Ele foi tirado A PEDIDO DO DONO, que viu a tela e disse: *"o CIRCULO
			// em volta da onda de choque nem deveria ter"*. Nao e simplificacao nem esquecimento -- e o
			// unico item desta lista em que este porte escolhe NAO seguir o DM, e fica escrito aqui pra
			// que ninguem o "conserte" de volta lendo o `CombatMovement.dm`.
			//
			// O `CombatFx.Onda` continua vivo e nao perdeu nada: ele serve o critico, a queda e as
			// cinematicas de transformacao. Quem saiu foi a chamada da esquiva, so ela.
			// =======================================================================================================
			//
			// O QUE NAO E COPIADO, E POR QUE: o DM emite os sons com `view(src)` (`Ambiance.dm:26`),
			// ou seja a tela inteira ouve no mesmo volume; aqui eles saem POSICIONADOS no atacante
			// (`AudioDirector.EfeitoNoLugar`, 480 px de alcance), como todos os outros golpes deste
			// porte -- quem esta perto ouve, quem esta longe nao. E o texto branco "[M] dodges [src]!"
			// que o DM manda pra `view` inteira vai so pros DOIS envolvidos, que e a convencao do HUD
			// daqui pra todos os desfechos (quem so assiste recebe o relato sem numero).
			//
			// E O SOM E O DO DM, NAO O DO IMPACTO: `meleeflash` + `meleemiss1/2/3` sao ar cortado.
			// Nenhum deles e o baque do `Trilha.Acerto` -- esquivar nao pode soar como apanhar.
			// =======================================================================================================
			case Jandirus.Core.Combat.Desfecho.Esquivou:
				// O VULTO DO CORPO (a foto das quatro camadas) e o luxo da esquiva ATIVA de quem tem
				// Afterimage -- e o `if(haszanzo) flick(...)` do combo dodge (`:298`), o unico lugar
				// onde o DM condiciona alguma coisa da esquiva a skill. O servidor decide
				// (`h.ZanzoEsquiva`), e por isso ele nao nasce em cada soco desviado de uma troca.
				bool emCubos = h.ZanzoEsquiva && quemLeva != null && EsquivarEmCubos(quemLeva);
				if (!emCubos && h.ZanzoEsquiva && quemLeva != null)
					Zanzoken.Deixar(_atores, quemLeva, null, EstiloDeVulto.Simples);

				// 1. O CORPO VIRA AS LISTRAS. `flick()` no BYOND nao sobrepoe: ele TROCA o icone do
				// mob e devolve. Por isso nao ha nada a desenhar na camada de atores aqui -- o efeito
				// e filho do PROPRIO corpo, que e quem ele esconde e devolve. Ver `EsquivaZanzoken`,
				// que tambem explica por que ele nao precisa de `pv`: sendo filho do corpo, a altura
				// de voo ja chega nele pelo `SubirComOVoo`.
				if (!emCubos) EsquivaZanzoken.Trocar(quemLeva);
				// 2. A FAISCA EM QUEM BATEU. No DM ela e um overlay NO ATACANTE (`pixel_x/y = -18`,
				// `EffectLayer.dm:82-97`) -- o punho passando em falso, e nao um impacto entre os
				// dois. Por isso `pa`, e nao o `meio` que os acertos usam. Ela NAO e o "circulo" da
				// queixa: nasce no outro corpo, tem 0,45 de escala e e a estrela do `attackspark`.
				//
				// O TIRO DE RASPAO E A EXCECAO (2026-09-25): quem "bateu" esta la longe, segurando o raio ou vendo a
				// bola ir, e a faisca e os sons no corpo DELE apareceriam do outro lado da tela. No tiro (o relato
				// traz o ponto do impacto) a faisca sai onde o ki passou, e o ar cortado sai de quem desviou.
				if (quemBate != null) CombatFx.Impacto(_atores, h.TemPonto ? meio : pa, 0.45f, Gelo);
				// 3. OS DOIS SONS, e os dois saem de QUEM BATEU (`src.emit_Sound`).
				Node2D? doSom = h.TemPonto ? quemLeva : quemBate;
				Som(doSom, Trilha.Assobio, 0.5f);
				Som(doSom, Trilha.SocoNoAr(), 0.7f);
				break;

			case Jandirus.Core.Combat.Desfecho.Errou:
				// SOCO NO VAZIO -- nao havia ninguem na frente (`AnunciarSocoNoAr`, `Alvo = 0`).
				// Errar EM ALGUEM nao passa mais por aqui: aquilo e esquiva, e sempre foi (o
				// `hit = 0` de `CombatMovement.dm:192`).
				Som(quemBate, Trilha.SocoNoAr(), 0.7f);   // o corte do soco passando em falso
				break;
		}

		if (h.Decepou || h.Rabo)
		{
			Som(quemLeva, Trilha.Decepou);
			// ============================ O JATO SAI NO MOMENTO, E O MOMENTO E ESTE ============================
			// O `LopLimb` do original solta o `bloodspray` como overlay do corpo
			// (`mobparts_logic.dm:119-121`), e o bit `Decepou` deste pacote e literalmente o relato
			// daquela chamada. Nenhum byte novo foi preciso: o bit ja viajava, e ja chegava tambem pra
			// quem so ASSISTE -- o campo que a plateia nao recebe e o `Membro`, nao o desfecho.
			//
			// A PECA NO CHAO NAO VEM DAQUI: ela precisa saber QUAL membro caiu, e vem pelo
			// `S2C.Decalque` logo ANTES deste relato (ver `GameServer.SoltarPecas`: o `SpawnLop` do DM
			// sai antes do jato, e e o `LopLimb` de dentro do resolvedor quem a emite). Sao dois
			// canais porque sao duas exigencias diferentes -- meio segundo de sangue pode se perder no
			// fio, uma peca de 600 s no chao nao pode (e quem chega depois a recebe pelo `S2C.Pecas`).
			// ==================================================================================================
			// (2026-10-13) MENOS NO MAJIN: ele perde o membro e nao sangra -- ver `Feridas.NaoSangra`.
			if (quemLeva != null && !NaoSangraNaTela(h.Alvo)) CombatFx.JatoDeSangue(_atores, quemLeva);
		}
		if (h.Morreu || h.Nocauteou)
		{
			Som(quemLeva, Trilha.Queda);
			CombatFx.Onda(_atores, meio, 224, Sangue, 0.35);
			Tremer(souEu, 14f);
		}
		if (h.Morreu || h.Nocauteou || h.Decepou) Piscar(quemLeva, Sangue, Sangue, rumo, 0.4);

		// MUSICA DE LUTA: entra no primeiro golpe que me envolve e PARA quando a tag cai (ver o
		// `PararCamada` do `_Process`). Enquanto a tag esta de pe o pedido da camada `Combate`
		// existe, e faixa que acaba puxa OUTRA de combate -- quem encadeia e o `AudioDirector`,
		// que e o unico que sabe que uma faixa acabou. Aqui so se levanta e se derruba a tag.
		//
		// SOCO NO AR NAO E LUTA. Sem esta guarda, treinar sozinho num canto do mapa poria a
		// trilha de batalha no ar -- e o jogador ficaria ouvindo tema de briga socando o vento.
		if (!souEu || h.Alvo == 0) return;
		// uma faixa DIFERENTE a cada briga, e ela ja esta na memoria: o `AudioDirector` le a proxima do saco numa
		// thread de carga antes de a luta comecar (`AudioDirector.Adiantar`), em vez de aqui, no quadro do golpe
		// (2026-10-21) ...menos se o PERIGO DO CHAO ja pos a trilha de combate no ar (`World.SubZonas.cs`): a briga entra na faixa que esta
		// tocando, e nao sorteia outra no meio dela.
		if (_lutaAte <= 0 && !_perigoTocando) AudioDirector.Instance?.Musica(Trilha.Combate(), AudioDirector.Camada.Combate,
														 "1o golpe que me envolve: tag de combate SUBIU");
		_lutaAte = SegundosDeLuta;

		// ============================ E O GOLPE NAO VIRA TEXTO -- DIVERGENCIA DECLARADA (dono, 2026-09-25) ============================
		// Aqui o golpe era narrado no meio da tela e no chat ("acertou 12,3 em Braco", "aparado com Perna", "voce
		// esquivou"). O DM narra tudo -- `GenerateAttackFlavorText` (`CombatMovement.dm:215/257/277`,
		// `AttackFlavor.dm`) --, e o dono pediu o contrario: *"a unica coisa que os jogadores usariam pra saber e
		// efeito de hit, knockback, ferimentos"*. Tudo o que o relato dizia esta desenhado acima: a esquiva pela troca
		// de sprite, o acerto pelo clarao e a faisca, o bloqueio pelo gelo, o parry pelo escudo, o membro perdido pelo
		// sangue e pela peca no chao, e o dano acumulado pelas feridas e pelo boneco do HUD.
		// ======================================================================================================================
	}

	/// <summary>
	/// QUANDO A CARGA DA ZONA TERMINOU -- pra medir o QUADRO SEGUINTE. Zero = nada pendente.
	///
	/// ============================ O CUSTO NAO ESTA NA CARGA ============================
	/// `CarregarZona` mede 130 ms de ponta a ponta, com janela e tudo -- e o dono ve tres segundos
	/// de tela congelada. Os dois numeros sao verdadeiros: o que a funcao faz e barato, e o que
	/// vem DEPOIS dela nao.
	///
	/// Um `TileMapLayer` de 500x500 nao monta a estrutura de desenho ao entrar na arvore; ele a
	/// monta quando o renderizador precisa dela, no primeiro quadro. Esse trabalho acontece fora de
	/// qualquer medicao que comece e termine dentro da carga -- e o modo headless, que usa um
	/// renderizador de mentira, nunca o faz.
	///
	/// Este marco fecha o buraco: ele conta do fim da carga ate o proximo `_Process`, que so roda
	/// depois de o quadro ter sido desenhado.
	/// ===================================================================================
	/// </summary>
	private ulong _fimDaCarga;
	private string _zonaMedida = "";

	public override void _Process(double delta)
	{
		if (_fimDaCarga != 0)
		{
			double ms = (Time.GetTicksUsec() - _fimDaCarga) / 1000.0;
			_fimDaCarga = 0;
			// O NOME DESTE CONTADOR ESTAVA VELHO, e nome errado num contador e como uma sessao
			// inteira olha pro lugar errado. Quando o formato `.pedacos` entrou, a montagem do
			// tilemap deixou de dominar este quadro (o log diz "4 pedaco(s) montado(s) na chegada",
			// nao 266 mil celulas). O que sobrou aqui, medido com `--verbose`, sao 135 recursos e 5
			// compilacoes de shader: corpo, aura, HUD com as chapas do boneco, as telas do jogo e a
			// rajada de aparencias dos NPCs do primeiro snapshot.
			if (ms > 5) GD.Print($"[perf] {_zonaMedida}: PRIMEIRO QUADRO {ms:0.0} ms (sprite + shader + telas)");
		}

		// (2026-11-23, o pedido 242) A FILA DE NASCIMENTO ANDA AQUI, quadro a quadro -- ver `World.FilaDeNascimento.cs`. Depois da medida do
		// primeiro quadro da zona (o bloco de cima), que nao e pra pagar corpo novo nenhum.
		NascerDaFila();
		DizerOsNascidos();

		Camadas447();
		TickDoEspectador(delta);
		VerACasaDoBairro();
		AtualizarNaveObservada();   // (2026-10-18) o casco desenhado no olho de quem observa uma nave sem piloto
		TickDoTremor(delta);
		TickDaAgonia();
		SincronizarSombrasDosAltos();

		EfeitosDaAltura();
		TickDosDecalques(delta);
		TickDosTirosNoFim();
		TickDosChoquesDeKi();
		TickDoCeuDoLugar();       // (2026-10-21) quem cruza a fronteira do castelo dentro do Lookout troca de ceu -- ver `World.SubZonas.cs`
		TickDaTrilhaDoPerigo();   // (2026-10-21) o planeta explodindo ou com chefe de saga toca a trilha de combate -- idem

		if (_lutaAte <= 0) return;
		_lutaAte -= delta;
		// (2026-10-21) A TAG CAINDO NAO CALA O PERIGO: com o chao em perigo a trilha de combate segue, e quem a solta e o fim do perigo.
		if (_lutaAte <= 0 && !CombateSeguradoPeloPerigo)
			AudioDirector.Instance?.PararCamada(AudioDirector.Camada.Combate, "a tag de combate CAIU");
	}

	/// <summary>As pedras que sobem de um planeta morrendo. Ver <see cref="PedrasDaAgonia"/>.</summary>
	private PedrasDaAgonia? _pedras;

	/// <summary>
	/// Quantas pedras estao levitando AGORA. Pra bancada -- ver `RoboDoChaoQueMorre`.
	///
	/// Ela existe porque o custo do A4 e a unica coisa deste efeito que precisa ser dita em NUMERO
	/// antes do beta (*"pedras levitando pelo mapa TODO"* interpretado ao pe da letra sao ~40 mil
	/// sprites na Terra), e o robo que mede quadros por segundo precisa dizer com quantas pedras na
	/// tela ele mediu -- senao o numero dele nao e comparavel com nada.
	/// </summary>
	public int PedrasVivasDeTeste => _pedras?.PedrasVivasDeTeste ?? 0;

	/// <summary>
	/// ============================ A AGONIA DO CHAO EM QUE EU ESTOU ============================
	/// Uma leitura por quadro do MESMO numero que o servidor usa (`MortePlanetaria.Intensidade`, no
	/// Core) -- e ela e entregue pras pedras e mais nada. O tremor, o ceu e o chao caindo ja chegam
	/// prontos do servidor pelos canais deles; o que o cliente precisa decidir sozinho e a densidade
	/// do que ele DESENHA, porque isso depende da camera dele.
	///
	/// **VALE SO PRA PLANETA**, e o crivo e o unico do jogo (`ChaveDePlaneta.Da`, que delega ao
	/// `Espaco.EhPlaneta`): a Sala do Tempo, o Inferno e o interior de uma nave nao agonizam, mesmo
	/// que o mundo la fora esteja acabando.
	/// ========================================================================================
	/// </summary>
	private void TickDaAgonia()
	{
		if (_pedras == null) return;
		if (GameClient.Instance is not { } cli) { _pedras.Agonia = 0; return; }

		_pedras.Seed = cli.SeedDoUniverso ^ cli.Zone.Hash;
		// (2026-10-21) O PLANETA DO CHAO EM QUE EU PISO: a caverna e o Lookout agonizam com o planeta deles (`World.SubZonas.cs`).
		_pedras.Agonia = Jandirus.Core.World.ChaveDePlaneta.Da(PlanetaDoMeuChao(cli)) is { } chave
			? cli.IntensidadeDaAgonia(chave)
			: 0;
	}

	/// <summary>A nevoa de altitude. Nasce junto com o mundo e fica quieta enquanto ninguem sobe.</summary>
	private NevoaDeAltitude? _nevoa;

	/// <summary>O ultimo zoom aplicado, pra nao reescrever a camera todo quadro.</summary>
	private int _zoomAgora;

	/// <summary>Abaixo disto o personagem deixa de ser legivel na tela. Ver `EfeitosDaAltura`.</summary>
	private const int PisoDoZoom = 2;

	/// <summary>
	/// O QUE A ALTURA FAZ NA TELA: afasta a camera, abre o veu e turva o mundo.
	///
	/// ============================ O ZOOM E INTEIRO, E TEM QUE SER ============================
	/// A tentacao e interpolar o zoom continuamente com a altura -- fica macio e esta ERRADO. A
	/// camera deste jogo nasceu com `Zoom` inteiro e sem suavizacao por um motivo escrito no proprio
	/// codigo que a cria: em arte de pixel um zoom quebrado (2,5x) mapeia texel em pixel de tela de
	/// forma irregular, e a imagem CINTILA quando o mundo se move. Foi uma queixa real ("tremendo").
	///
	/// Entao a camera afasta em DEGRAUS -- 3x, 2x, 1x --, cada um num terco da subida. O degrau
	/// aparece, e e o preco certo: um salto de zoom uma vez a cada sete tiles incomoda muito menos
	/// que o cenario inteiro cintilando o tempo todo.
	/// ========================================================================================
	/// </summary>
	private void EfeitosDaAltura()
	{
		if (_local == null) return;

		float f = Jandirus.Core.World.Voo.Fracao(_local.Altitude);

		// A NEVOA. Ela mesma suaviza o numero (ver NevoaDeAltitude), entao aqui vai o valor cru.
		if (_nevoa == null && f > 0f)
		{
			_nevoa = new NevoaDeAltitude { Name = "NevoaDeAltitude" };
			AddChild(_nevoa);
		}
		if (_nevoa != null) _nevoa.Fracao = f;

		// O VEU. Ele desenha a sombra que as PAREDES fazem -- e quem esta por cima das paredes nao
		// tem sombra nenhuma pra receber. Some junto com a colisao, no MESMO limiar, porque as duas
		// respondem a mesma pergunta: "este corpo ainda esta no meio do cenario?".
		//
		// MENOS O INTERIOR QUE NAO SE VE (2026-10-08): a altura abre a sombra COMUM, e o comodo fechado
		// continua breu la de cima. Por isso o numero vai pro veu como abertura, e nao mais como o
		// `Modulate` do no -- que multiplicava a malha inteira, e bastava pairar do lado de fora pra ver
		// dentro de qualquer casa. Ver o cabecalho do `Visao`.
		_veu.Abertura = _local.Altitude / Jandirus.Core.World.Voo.AlturaQueAtravessa;

		// ============================ A CAMERA AFASTA UM DEGRAU, E SO UM ============================
		// A primeira versao descia dois (3x -> 2x -> 1x, ou 2x -> 1x -> 1x). O dono: "voando alto
		// assim fica com um zoom out MUITO grande, nem da pra ver o personagem" -- e na foto ele
		// tinha razao, o boneco virou tres pixels.
		//
		// O PISO E O QUE CONSERTA, e ele nao e arbitrario: abaixo de 2x um sprite de 32 px ocupa
		// 32 px de tela num monitor de 1920, e o personagem deixa de ser legivel. Afastar a camera
		// pra "mostrar mais mundo" nao vale perder de vista o corpo -- pra mostrar mais mundo ja
		// existe o veu, que abre com a altura sem mexer em escala nenhuma.
		//
		// Quem joga em 2x (o padrao) nao ve mudanca de zoom; quem joga em 3x ganha um degrau.
		// ============================================================================================
		if (_camera == null) return;
		int cheio = Math.Max(1, Boot.Config.Zoom);
		int z = f < 0.5f ? cheio : Math.Max(PisoDoZoom, cheio - 1);
		if (z > cheio) z = cheio;
		// (2026-10-31, o pedido 194) A CAMERA DO LOCK-ON afasta mais, se os dois nao cabem -- o degrau que o `CameraDoLockOn` escolheu,
		// nunca abaixo do piso do jogador. Escrito AQUI porque este e o unico lugar que escreve o zoom da camera a cada quadro.
		if (_zoomDoLockOn is int zl && zl < z) z = zl;
		// (2026-11-16, o pedido 236) A CUTSCENE DA PRIMEIRA TRANSFORMACAO manda no zoom enquanto dura -- o enquadre do plano dela, e o UNICO
		// caso deste metodo que pode FECHAR alem do zoom do jogador (a altura e o lock-on so afastam). Inteiro, como todo zoom daqui.
		if (CameraNaCena) z = _zoomDaCena;
		if (z == _zoomAgora) return;
		_zoomAgora = z;
		_camera.Zoom = new Vector2(z, z);
	}

	/// <summary>Largura do mapa de colisao, em CELULAS. So pras bancadas.</summary>
	public int LarguraDoMapaDeTeste => _colisao?.Width ?? 0;

	/// <summary>A altura do meu corpo agora, em pixels. So pras bancadas.</summary>
	public float AlturaDeTeste => _local?.Altitude ?? 0f;

	/// <summary>
	/// O MEU CORPO ESTA DENTRO DE UMA CELULA BLOQUEADA AGORA? So pras bancadas.
	///
	/// ============================ POR QUE ESTA PERGUNTA, E NAO "cruzou a reta?" ============================
	/// A bancada media "quantas paredes ha na reta entre onde comecei e onde parei". Anda bem pra
	/// quem voa (voando o caminho E a reta), e MENTE pra quem anda: o `MoveRules.Advance` DESLIZA
	/// nas quinas, entao um corpo barrado contorna o obstaculo e termina num ponto cuja reta ate a
	/// origem passa ao LADO da parede. O teste dizia "cruzou 0" nos dois casos e nao separava nada.
	///
	/// "Estou dentro de parede?" nao tem esse problema, e e exatamente a diferenca que se quer
	/// provar: andando isso e IMPOSSIVEL (a colisao recusa o passo), voando e o estado normal de
	/// quem esta por cima de um muro.
	/// ======================================================================================================
	/// </summary>
	public bool DentroDeParedeDeTeste
	{
		get
		{
			if (_colisao == null || PosicaoLocal is not { } p) return false;
			return Jandirus.Core.World.MoveRules.Occupied(_colisao, new Jandirus.Core.World.Vec2(p.X, p.Y), planeta: _planeta447);
		}
	}

	/// <summary>
	/// ONDE CADA CORPO REMOTO ESTA, ja em PONTOS DA GRADE DE DESENHO. So pras bancadas.
	///
	/// ============================ POR QUE ISTO SUBSTITUIU UMA CONTAGEM QUE NAO SABIA FICAR VERMELHA ============================
	/// Aqui havia um `RemotosForaDaGradeDeTeste`, que contava quantos remotos NAO caiam num ponto da
	/// grade. Ele perguntava "a posicao vezes a grade da um inteiro?" -- e essa pergunta so sabe pegar
	/// UM dos dois defeitos possiveis. Um corpo desenhado em pixel de MUNDO (a grade grossa, o defeito
	/// que o dono relatou) tem posicao inteira, e inteiro vezes 2 continua inteiro: ele passava.
	///
	/// Medido: a bancada da rolagem imprimiu "corpos remotos na grade: 36800/36800" na build
	/// CONSERTADA e os MESMOS 36800/36800 na build com o defeito injetado de proposito. Um numero que
	/// nao muda entre o certo e o errado nao e uma prova, e ocupava o lugar de uma.
	///
	/// Devolvendo a posicao em PONTOS DA GRADE, quem pergunta pode responder as duas coisas com a
	/// mesma conta que ja usa pro corpo local: se os valores nao forem inteiros, ha subpixel; se o
	/// divisor comum deles for 2, a grade e a grossa. Ver `RoboDeRolagem.Quantum`.
	/// ==========================================================================================
	/// </summary>
	public List<(int Id, Vector2 NaGrade)> RemotosNaGradeDeTeste()
	{
		float g = GradeDeDesenho;
		var saida = new List<(int, Vector2)>();
		foreach ((int id, RemotePlayer r) in _remotos)
			if (IsInstanceValid(r)) saida.Add((id, r.Position * g));
		return saida;
	}

	/// <summary>Que animacao o MEU corpo esta tocando. So pras bancadas.</summary>
	public string AnimacaoLocalDeTeste => _local?.GetNodeOrNull<CharacterVisual>("Visual")?.AnimacaoDeTeste ?? "";

	/// <summary>Quanto a nevoa esta mostrando AGORA, de 0 a 1. So pras bancadas.</summary>
	public float NevoaDeTeste => _nevoa?.FracaoNaTela ?? 0f;

	/// <summary>O zoom que a altura escolheu. So pras bancadas.</summary>
	public int ZoomDeTeste => _zoomAgora;

	/// <summary>
	/// As camadas de cenario da zona carregada. So pras bancadas -- e a `RoboDeNebulosa` que precisa
	/// dela: pra provar que um efeito de forma some ATRAS de uma arvore, alguem tem que primeiro
	/// ACHAR uma arvore, e o cenario e tile e nao node (nao ha o que procurar com `FindChild`).
	/// </summary>
	public TileMapLayer[] CamadasDoCenarioDeTeste => CamadasDoCenario(_zonaAtual);

	/// <summary>
	/// QUANTOS PEDACOS DE CENARIO ESTAO VIVOS NA ZONA ATUAL. So pras bancadas (`--diagmergulho`).
	///
	/// ============================ ELA EXISTE PORQUE PERGUNTAR PELO NOME DO NODE MENTE ============================
	/// A bancada do mergulho lia `GetNodeOrNull&lt;PlanetaProcedural&gt;("DimensaoMental")`, e a leitura
	/// ficou CONSTANTE em 6 -- inclusive com o descarte de pedacos INJETADO como defeito (folga de 64
	/// pra 4000, zero descarte no log e a familia verde do mesmo jeito).
	///
	/// A causa e o cache de zona: quem sai continua NA ARVORE, invisivel e sem processar (ver
	/// <see cref="GuardarZonaAtual"/>), e uma bancada que entra e sai da mente meia duzia de vezes
	/// acaba com mais de um node com esse nome -- `GetNodeOrNull` devolve o PRIMEIRO, que e justamente
	/// o congelado. A medida vinha de um pintor parado.
	///
	/// `_zonaAtual` e a unica resposta que nao tem esse problema: e o node em que o jogador esta.
	/// ========================================================================================================
	/// </summary>
	public int PedacosVivosDeTeste => _zonaAtual switch
	{
		PlanetaProcedural p => p.PedacosVivos,
		PlanetaPreFeito pf => pf.PedacosVivos,
		_ => 0,
	};

	/// <summary>
	/// O CENSO DAS ZONAS DESTE MUNDO. So pras bancadas (`--diagcachezona`).
	///
	/// ============================ O QUE ELE CONTA, E POR QUE NODE A NODE ============================
	/// Todo node de zona e filho DIRETO do `World` e e um <see cref="Planeta"/>: a cena pre-feita traz o
	/// `PlanetaPreFeito` na raiz, e a nave, a mente, o interior do Majin e o planeta sorteado sao
	/// `PlanetaProcedural`. Dos que estao na arvore, so dois tem dono: o ATUAL (<see cref="_zonaAtual"/>)
	/// e os GUARDADOS (<see cref="_zonasVivas"/>). Qualquer outro e ORFAO -- escondido, sem processar e
	/// fora de todo `Free()` deste arquivo ate o mundo inteiro morrer.
	///
	/// A orfandade e perguntada NODE A NODE e nao por subtracao (`na arvore - guardados - atual`): a
	/// subtracao fecharia igual, por acidente, no dia em que o dicionario guardasse a referencia de um
	/// node ja liberado -- o guardado que nao esta na arvore pagaria pelo orfao que esta.
	///
	/// `Zona` e a que este MUNDO ja montou, e nao a da rede: o `ZoneChanged` chega dois quadros antes de o
	/// `CarregarZona` rodar (a tela de carregamento sobe primeiro -- ver <see cref="AoMudarZona"/>), e uma
	/// bancada que contasse nesse vao contaria a zona anterior.
	///
	/// `Atual` e a IDENTIDADE do node da zona atual (0 = nenhuma, como no espaco). E o que deixa a bancada
	/// cobrar a outra metade do cache: a cena PRE-FEITA tem de voltar como o MESMO node, reacendido, e
	/// nao como uma copia relida do disco.
	/// ================================================================================================
	/// </summary>
	public (ZoneKey Zona, ulong Atual, int NaArvore, int Geradas, int Guardadas, int Orfas, int Teto) CensoDeZonasDeTeste()
	{
		int naArvore = 0, geradas = 0, orfas = 0;
		foreach (Node filho in GetChildren())
		{
			if (filho is not Planeta zona) continue;
			naArvore++;
			if (zona is PlanetaProcedural) geradas++;
			if (zona != _zonaAtual && !_zonasVivas.ContainsValue(zona)) orfas++;
		}
		return (_zonaDoAtual, _zonaAtual?.GetInstanceId() ?? 0, naArvore, geradas, _zonasVivas.Count, orfas, TetoDoCache);
	}

	/// <summary>
	/// ESTA CELULA DESENHA ALGUMA COISA? So pras bancadas -- e e a pergunta do dono, na letra.
	///
	/// ============================ POR QUE ELA MORA NO CLIENTE ============================
	/// Porque so aqui existe a resposta. O servidor nao le `.pedacos` (ele nao desenha nada), o
	/// pipeline le o disco mas nao o que o Godot MONTOU, e o `.col` fala de colisao e nao de tinta.
	/// Quem sabe se ha tile numa celula e o tilemap de pe -- que e a MESMA fonte de onde sai o pixel
	/// que o jogador olha. Qualquer outra ponta responderia por procuracao.
	///
	/// TODAS as camadas, e nao a de chao: a queixa e "tem colisao e nao tem sprite NENHUM", entao
	/// basta uma camada ter tile pra a celula nao ser muda.
	/// ====================================================================================
	/// </summary>
	/// <summary>
	/// PoE O CORPO LOCAL NUM PONTO, pelo <see cref="LocalPlayer.Teleportar"/> de producao. So pras bancadas.
	///
	/// ============================ POR QUE UMA BANCADA PRECISA DISTO ============================
	/// Porque **ha duas copias do corpo**: a do servidor (a autoridade) e a do cliente (que prediz o
	/// passo). Uma bancada que so escreve `pl.Pos` no servidor move METADE do corpo -- o cliente
	/// continua andando a partir do lugar antigo e o servidor o corrige de volta, e o resultado e um
	/// corpo que "anda 0 px" com o comando dado. Foi exatamente esse o sintoma que trouxe esta funcao.
	///
	/// O `Teleportar` e o mesmo que a possessao e a viagem pelo espaco usam, e ele ja sabe o que essa
	/// operacao exige (o `_pos`, o alvo da posse e desligar o piloto).
	/// ==========================================================================================
	/// </summary>
	public void TeleportarLocalDeTeste(Jandirus.Core.World.Vec2 p) => _local?.Teleportar(p);

	/// <summary>
	/// A CELULA BLOQUEIA **NA COPIA DO CLIENTE**? So pras bancadas.
	///
	/// Existe porque quem da o primeiro passo e o cliente (ele prediz e o servidor confere), entao
	/// "o servidor abriu a celula" nao basta pra o corpo andar: se o pacote de "esta celula caiu" nao
	/// chegou aqui, o corpo para numa parede que o servidor ja nao tem. As duas respostas divergirem
	/// e um sintoma, e sem esta funcao a bancada so via o silencio dele.
	/// </summary>
	public bool CelulaBloqueiaDeTeste(int cx, int cy) => _colisao?.BlockedCell(cx, cy) ?? false;

	public bool CelulaDesenhaDeTeste(int cx, int cy)
	{
		var onde = new Vector2I(cx, cy);
		foreach (TileMapLayer c in CamadasDoCenarioDeTeste)
			if (c.GetCellSourceId(onde) >= 0) return true;
		return false;
	}

	/// <summary>
	/// ANDA NUMA DIRECAO, pelo caminho de sempre. So pras bancadas.
	///
	/// Usa o PILOTO AUTOMATICO (o nav system), e nao um atalho: o passo continua passando pelo
	/// `MoveRules` e sendo conferido pelo servidor. Uma bancada que teleporta o corpo pra beirada
	/// testaria o teleporte, e o que se quer testar e CHEGAR la andando.
	/// </summary>
	public void AndarDeTeste(Vector2 rumo)
	{
		if (_local == null || PosicaoLocal is not { } p) return;
		Vector2 longe = p + rumo.Normalized() * 100_000f;
		_local.Destino = new Jandirus.Core.World.Vec2(longe.X, longe.Y);
	}

	/// <summary>Solta o piloto automatico: o corpo para. So pras bancadas.</summary>
	public void PararDeTeste() { if (_local != null) _local.Destino = null; }

	/// <summary>
	/// MANDA O CORPO A UM PONTO EXATO, pelo mesmo piloto automatico. So pras bancadas.
	///
	/// ============================ POR QUE O `AndarDeTeste` NAO BASTAVA ============================
	/// Ele monta o destino como "daqui, cem mil pixels naquele rumo" -- ou seja, ele carrega junto o
	/// DESLOCAMENTO LATERAL que o corpo ja tinha dentro da celula. Pra andar "pro norte" isso da na
	/// mesma; pra atravessar UMA CELULA de 32 px, nao: a bancada da parede muda viu o corpo sair da
	/// coluna 383 e chegar na 384 sem nunca pisar na celula que tinha acabado de derrubar, e a prova
	/// falhava por um tile de esguelha.
	///
	/// Com um alvo absoluto o rumo se corrige sozinho a cada quadro (o piloto recalcula do `_pos`
	/// atual), e a linha reta passa por onde tem que passar.
	/// ============================================================================================
	/// </summary>
	public void IrAteDeTeste(Jandirus.Core.World.Vec2 alvo) { if (_local != null) _local.Destino = alvo; }

	/// <summary>
	/// O CENTRO DA PAREDE MAIS PROXIMA, em busca por aneis. So pras bancadas.
	///
	/// ============================ POR QUE A BANCADA PRECISA MIRAR ============================
	/// A primeira versao do teste de voo andava pra LESTE e conferia se o caminho tinha cruzado
	/// parede. Na Terra, do ponto de nascimento pro leste, nao ha nenhuma em 290 px -- entao ele
	/// dizia "0 celulas de parede" e reprovava um voo que estava certo.
	///
	/// Um teste que depende de o mapa ter um obstaculo por acaso nao testa nada: se o mapa mudar,
	/// ele passa a mentir nos dois sentidos. Mirar resolve na raiz.
	/// ========================================================================================
	/// </summary>
	/// <param name="sobTeto">
	/// QUE PAREDE: nulo = qualquer uma; falso = so o muro SOLTO (o que se voa por cima); verdadeiro = so
	/// a parede de PREDIO (a que barra quem voa, `ClasseDePredio`). A bancada do voo precisa das duas, e
	/// "a mais proxima" do berco da Terra e a do Banco.
	/// </param>
	public Vector2? ParedeMaisPertoDeTeste(Vector2 de, int raioEmCelulas = 40, bool? sobTeto = null)
	{
		if (_colisao == null) return null;
		int t = Jandirus.Core.World.ZoneCollision.TileSize;
		int cx = (int)MathF.Floor(de.X / t), cy = (int)MathF.Floor(de.Y / t);

		for (int r = 2; r <= raioEmCelulas; r++)
			for (int dx = -r; dx <= r; dx++)
			for (int dy = -r; dy <= r; dy++)
			{
				if (Math.Abs(dx) != r && Math.Abs(dy) != r) continue;   // so a casca do anel
				int x = cx + dx, y = cy + dy;
				if (x < 0 || y < 0 || x >= _colisao.Width || y >= _colisao.Height) continue;
				// A BORDA DO MUNDO NAO SERVE: ela e indestrutivel E da a volta no planeta, entao
				// voar contra ela testaria o `DarAVolta` e nao a colisao.
				if (_colisao.NaBorda(x, y, 4)) continue;
				if (!_colisao.BlockedCell(x, y)) continue;
				if (sobTeto is { } quer && CelulaSobTeto(x, y) != quer) continue;
				return new Vector2((x + 0.5f) * t, (y + 0.5f) * t);
			}
		return null;
	}

	/// <summary>
	/// QUANTAS CELULAS DE PAREDE HA NA RETA entre dois pontos. So pras bancadas.
	///
	/// E o unico jeito de provar que voar atravessa cenario sem depender de conhecer o mapa: se o
	/// corpo saiu de A, chegou em B, e a reta AB cruza parede, entao ele passou por cima. No chao a
	/// mesma reta nao existiria -- o corpo teria parado na primeira.
	/// </summary>
	public int ParedesNaRetaDeTeste(Vector2 a, Vector2 b)
	{
		if (_colisao == null) return 0;
		int t = Jandirus.Core.World.ZoneCollision.TileSize;
		int passos = Math.Max(1, (int)(a.DistanceTo(b) / (t * 0.5f)));
		var vistas = new HashSet<int>();
		int n = 0;
		for (int i = 0; i <= passos; i++)
		{
			Vector2 p = a.Lerp(b, i / (float)passos);
			int cx = (int)MathF.Floor(p.X / t), cy = (int)MathF.Floor(p.Y / t);
			if (!vistas.Add(cy * _colisao.Width + cx)) continue;
			if (_colisao.BlockedCell(cx, cy)) n++;
		}
		return n;
	}

	/// <summary>
	/// ONDE UM CORPO ESTA DESENHADO agora. So pras bancadas.
	///
	/// A pergunta importa porque a posicao DESENHADA e a posicao do SERVIDOR sao coisas
	/// diferentes -- e foi a diferenca entre as duas que produziu a queixa da "hitbox que pega
	/// longe". Sem uma leitura do que esta na tela, nenhum numero prova o conserto.
	/// </summary>
	public Vector2? PosicaoDesenhadaDe(int id) => Corpo(id) is { } c ? Desenhado(c) : null;

	/// <summary>
	/// O CORPO NOCAUTEADO MAIS PERTO de <paramref name="eu"/>, dentro da caixa de <paramref name="alcance"/> --
	/// o alvo do SAQUE na tecla E (`MenuDeInteracao`). Sai do que o snapshot ja diz de cada corpo
	/// (`EntityState.Ocupacao`): nao ha pacote novo pra "tem alguem caido aqui".
	///
	/// <paramref name="menosEste"/> e o cadaver que o servidor apontou: morto no chao tambem viaja como
	/// "nocauteado" na ocupacao, e o cadaver tem o menu dele (enterrar). Quem confere se o corpo esta mesmo
	/// nocauteado e VIVO e o servidor, na hora do verbo -- isto so decide se a dica aparece.
	/// </summary>
	public (int Id, string Nome, Vector2 Onde)? CaidoPerto(Vector2 eu, float alcance, int menosEste)
	{
		(int, string, Vector2)? melhor = null;
		float melhorDist = float.MaxValue;
		foreach ((int id, RemotePlayer r) in _remotos)
		{
			if (id == menosEste || !r.Visible || r.Ocupacao != Jandirus.Core.World.Ocupacao.Nocauteado) continue;
			Vector2 onde = Desenhado(r);
			if (Math.Abs(onde.X - eu.X) > alcance || Math.Abs(onde.Y - eu.Y) > alcance) continue;

			float d = eu.DistanceSquaredTo(onde);
			if (d >= melhorDist) continue;
			melhorDist = d;
			melhor = (id, _nomes.GetValueOrDefault(id, "alguém"), onde);
		}
		return melhor;
	}

	/// <summary>
	/// ONDE A ULTIMA FAISCA DE GOLPE FOI ESTOURADA, em coordenada do mundo desenhado, e EM QUEM -- a porta da
	/// `--diagraio` (cena C): ela confere que a faisca de um tiro nasce na CABECA do raio, e nao no meio dele.
	/// O alvo vem junto porque o mundo da bancada e o de verdade: um cidadao apanhando ali perto tambem estoura
	/// faisca, e a regua so vale pra do corpo que a cena levou.
	/// </summary>
	public (Vector2 Onde, int Alvo)? UltimaFaiscaDeTeste { get; private set; }

	/// <summary>
	/// ONDE UM CORPO ESTA DESENHADO: a posicao do no MAIS o deslocamento de altura do visual.
	///
	/// Os dois so coincidem no chao. Quem voa tem o no na posicao real (que e o que a colisao, o
	/// alcance do soco e o Y-sort usam) e o desenho ate 160 px acima -- ver `LocalPlayer.AplicarAltura`.
	/// Todo EFEITO que quer nascer "onde o corpo esta" tem que perguntar aqui, e nao ao no.
	/// </summary>
	private static Vector2 Desenhado(Node2D? corpo)
		=> corpo == null ? Vector2.Zero
		   : corpo.Position + (corpo.GetNodeOrNull<CharacterVisual>("Visual")?.Position ?? Vector2.Zero);

	private Node2D? Corpo(int id)
	{
		if (id == 0) return null;
		if (GameClient.Instance is { } c && id == c.LocalId) return _local;
		return _remotos.TryGetValue(id, out RemotePlayer? r) ? r : null;
	}

	// =====================================================================
	// (2026-10-18) O OLHO DE QUEM OBSERVA UMA NAVE DE FORA
	// =====================================================================
	/// <summary>
	/// O CORPO DE QUEM PILOTA A NAVE QUE EU OBSERVO, ja na tela -- e nele que a nave e desenhada, entao o olho fica onde ele esta (ver
	/// `LocalPlayer.SeguirANaveObservada`). Nulo sem piloto, ou com o corpo dele ainda fora da vista.
	/// </summary>
	public Node2D? CorpoDoPilotoObservado() =>
		GameClient.Instance is { Observador: true } c && c.Observando.Piloto != 0
		&& _remotos.TryGetValue(c.Observando.Piloto, out RemotePlayer? r) && IsInstanceValid(r) ? r : null;

	/// <summary>
	/// (2026-10-18) O CORPO DO NEO TUFFLE QUE POSSUI O MEU, ja na tela -- e nele que eu assisto (ver `LocalPlayer.SeguirOPossessor`). Nulo
	/// sem posse, ou com o corpo dele ainda fora da vista.
	/// </summary>
	public Node2D? CorpoDoPossessor() =>
		GameClient.Instance is { PossuidoPor: > 0 } c
		&& _remotos.TryGetValue(c.PossuidoPor, out RemotePlayer? r) && IsInstanceValid(r) ? r : null;

	/// <summary>O nome do casco desenhado no olho. Uma casa so: quem cria e quem destroi procuram por ele.</summary>
	private const string NomeDaNaveObservada = "NaveObservada";

	/// <summary>A construcao (a nave parada) que o olho esconde agora, pra devolve-la quando ele deixar de carrega-la.</summary>
	private ObraDesenhada? _obraEscondidaPeloOlho;

	/// <summary>
	/// O CASCO NO OLHO, quando a nave observada nao tem piloto (parada, a deriva, seguindo sozinha pelo nav system): ela so existe no
	/// pacote de construcoes, que nao sai por tique (a que segue sozinha atualiza uma vez por segundo, `TickDasNaves`) -- e o olho a veria
	/// andar aos saltos. Entao o olho a CARREGA, como o corpo do piloto carrega a dele (`NaveDesenhada`), e a copia parada sai da tela
	/// enquanto isso. Com piloto, nada disto: o olho fica no corpo dele, e a nave ja esta desenhada la.
	/// </summary>
	private void AtualizarNaveObservada()
	{
		if (_local == null || !IsInstanceValid(_local)) return;
		GameClient? cli = GameClient.Instance;
		bool carrega = cli is { Observador: true } && cli.Observando.Piloto == 0;

		NaveDesenhada? noOlho = _local.GetNodeOrNull<NaveDesenhada>(NomeDaNaveObservada);
		if (carrega && noOlho == null)
			_local.AddChild(new NaveDesenhada { Name = NomeDaNaveObservada, Grande = cli!.Observando.Tipo == Jandirus.Core.Tech.NaveGrande.Tipo });
		else if (!carrega && noOlho != null)
		{
			_local.RemoveChild(noOlho);
			noOlho.QueueFree();
		}

		// A COPIA PARADA: a nave parada viaja no pacote de construcoes com o id `-nave` (`MandarObras`), e o pacote refaz os nodes inteiros
		// -- por isso a busca e por quadro, e nao uma vez. PELO ID, e nao pelo nome do node: o node novo nasce no mesmo quadro em que o velho
		// e liberado, e o Godot da a ele um nome sorteado (a primeira versao procurava "Obra-N" e deixava a copia na tela -- duas naves, uma
		// atras da outra, na foto do `--diagcapital`).
		ObraDesenhada? parada = null;
		if (carrega && !CopiaParadaNaTelaDeTeste)
		{
			int id = -cli!.Observando.Nave;
			foreach (ObraDesenhada o in _obrasNaCena)
				if (IsInstanceValid(o) && o.Id == id) { parada = o; break; }
		}
		if (parada != null && parada.Visible) parada.Visible = false;
		if (_obraEscondidaPeloOlho != null && _obraEscondidaPeloOlho != parada && IsInstanceValid(_obraEscondidaPeloOlho))
			_obraEscondidaPeloOlho.Visible = true;
		_obraEscondidaPeloOlho = parada;
	}

	/// <summary>
	/// DEFEITO INJETADO (`--diagcapital`, C10): a copia parada da nave observada fica na tela -- duas naves, a que o olho carrega e a do pacote
	/// de construcoes, parada um segundo atras. Lido pela propria busca da copia. Falso em jogo, sempre.
	/// </summary>
	public static bool CopiaParadaNaTelaDeTeste;

	/// <summary>O casco desenhado no olho agora (so pras bancadas): nulo se o olho nao carrega nave.</summary>
	public Node2D? NaveNoOlhoDeTeste => _local?.GetNodeOrNull<NaveDesenhada>(NomeDaNaveObservada);

	/// <summary>A copia parada da nave <paramref name="nave"/> (a do pacote de construcoes) esta desenhada? So pras bancadas.</summary>
	public bool CopiaParadaVisivelDeTeste(int nave)
	{
		foreach (ObraDesenhada o in _obrasNaCena)
			if (IsInstanceValid(o) && o.Id == -nave && o.Visible) return true;
		return false;
	}

	/// <summary>
	/// ============================ ONDE ESTAO OS OUTROS CORPOS -- pra o passo local nao atravessar ninguem ============================
	/// Enche a grade que o <see cref="LocalPlayer"/> passa pro <c>MoveRules.Advance</c>. O `World` e quem
	/// responde porque `_remotos` e dele -- e a mesma razao por que e ele quem entrega o `Mapa`.
	///
	/// **A POSICAO E A DESENHADA, nao a do ultimo pacote.** O corpo remoto persegue o alvo do snapshot
	/// (ver `RemotePlayer._Process`); usar o alvo faria a colisao acontecer num lugar onde o boneco ainda
	/// nao esta, e o jogador esbarraria no ar a alguns pixels do sprite. A pergunta certa e "cabe um corpo
	/// onde eu ESTOU VENDO aquele corpo".
	///
	/// **QUEM ESTA INVISIVEL NAO BARRA.** Se ele nao esta na tela, esbarrar nele seria uma parede sem
	/// causa -- e o `Visible` ja e onde moram as duas razoes de sumir: o andar alto demais
	/// (`Voo.Enxerga`) e o `Oculto`. (No SERVIDOR o corpo oculto continua barrando o NPC, e isso esta
	/// certo: la nao ha tela em que faltar explicacao.)
	///
	/// ============================ E ELA E REFEITA POR QUADRO, DE PROPOSITO ============================
	/// Nao no snapshot. O `Recomecar` e O(1) e a insercao e O(n) sobre quem esta em VISTA -- alguns
	/// corpos, nao a zona inteira --, e uma grade montada a 30 Hz e lida a 144 descreveria um quadro que
	/// ja passou justamente durante a aproximacao, que e quando a colisao importa.
	/// ================================================================================================================================
	/// </summary>
	public void MontarGradeDeCorpos(Jandirus.Core.World.GradeDeCorpos grade)
	{
		grade.Recomecar();
		foreach ((int id, RemotePlayer r) in _remotos)
		{
			if (!IsInstanceValid(r) || !r.Visible) continue;
			// A OCUPACAO VEM DO FIO, JA RESOLVIDA pelo servidor (`GameServer.OcupacaoDe`) -- nao ha uma
			// segunda lista aqui deduzindo "ocupado" da pose. E o que faz o corpo do jogador PARAR em
			// quem esta batendo em vez de atravessa-lo voando; ver `ClasseDeCorpo.Bloqueia`.
			grade.Por(id,
					  Jandirus.Core.World.ClasseDeCorpo.Pes(new Jandirus.Core.World.Vec2(r.Position.X, r.Position.Y)),
					  Jandirus.Core.World.Voo.Andar(r.AlturaDeTeste),
					  r.Ocupacao);
		}
	}

	/// <summary>
	/// O corpo de um id, pela MESMA busca que o jogo usa. So pras bancadas.
	///
	/// Achar o boneco por nome de node (`FindChild("Remoto42")`) daria o mesmo objeto por outro
	/// caminho -- e passaria mesmo se ele nunca tivesse entrado no `_remotos`, que e o mapa de
	/// onde a fala, o alvo e a forma tiram o corpo de alguem.
	/// </summary>
	public Node2D? CorpoDeTeste(int id) => Corpo(id);

	/// <summary>
	/// O CAMPO DE VISAO DESTE CLIENTE -- com o `.vis` que ele carregou pra desenhar a sombra. So bancada.
	///
	/// ============================ POR QUE ELE PRECISA SAIR DAQUI ============================
	/// A `--vozdupla` afirma que *"a parede que a voz enxerga e a mesma que a VISTA enxerga"*, e o defeito
	/// que essa afirmacao persegue e alguem escrever um SEGUNDO tracador de raios no servidor: dois
	/// tracadores leem igual e respondem diferente. A unica pergunta que separa os dois e a que a bancada
	/// faz ao mapa **do desenho** -- este -- e compara com o bit que veio carimbado no pacote de voz.
	///
	/// Carregar o `.vis` na bancada pelo `MapaCacheado` daria o mesmo arquivo por outro caminho, e
	/// passaria mesmo no dia em que o `_veu` deixasse de recebe-lo -- ou seja, provaria o arquivo e nao
	/// a vista.
	/// ==================================================================================
	/// </summary>
	public Visao VeuDeTeste => _veu;

	/// <summary>
	/// UM RELATO DE GOLPE ENTREGUE NA MAO, pelo MESMO metodo que a rede chama.
	///
	/// ============================ POR QUE ELE PRECISA EXISTIR ============================
	/// Duas afirmacoes desta rodada moram no <see cref="AoGolpe"/> e em nenhum outro lugar:
	///
	///   * o ANEL saiu da esquiva -- e continua saindo no impacto e na queda (a divergencia
	///     deliberada do `createShockwavemisc(M.loc,1)`, `CombatMovement.dm:283`);
	///   * so a esquiva TROCA o corpo -- acerto, aparada, contra e soco no vazio nao escondem
	///     ninguem.
	///
	/// As duas sao sobre o `switch` de desfechos, e um desfecho e escolha do SERVIDOR. Numa briga
	/// de verdade a bancada espera o desfecho que quiser aparecer e mede o que calhar de acontecer
	/// -- foi o que a `--diagdesvio` fez, e ela nunca conseguiu provar o CONTRA-EXEMPLO (que o anel
	/// continua vivo no impacto), porque nao da pra encomendar um critico. Aqui os seis desfechos
	/// entram um a um, na ordem, pelo caminho verdadeiro.
	///
	/// NAO E UM ATALHO NO DESENHO: o que entra e o mesmo `HitEvent` que o `GameClient.Golpe`
	/// entrega, e o que roda e o metodo inteiro. Reimplementar o `switch` na bancada provaria a
	/// copia -- e a copia envelheceria calada, que e como esta casa ja perdeu quatro defeitos.
	/// ====================================================================================
	/// </summary>
	internal void GolpeDeTeste(Protocol.HitEvent h) => AoGolpe(h);

	// A PALETA DO IMPACTO, num lugar so. Sao as cores que o jogador aprende a ler sem pensar:
	// quente = acertou, dourado = critico, gelo = defendeu, sangue = alguem caiu.
	private static readonly Color Quente = new(1.0f, 0.95f, 0.90f);
	private static readonly Color Dourado = new(1.0f, 0.85f, 0.35f);
	private static readonly Color Laranja = new(1.0f, 0.70f, 0.30f);
	private static readonly Color Gelo = new(0.55f, 0.80f, 1.00f);
	private static readonly Color Sangue = new(1.0f, 0.35f, 0.30f);

	private static void Piscar(Node2D? quem, Color cor, Color contorno, Vector2 rumo, double segundos = 0.15)
		=> quem?.GetNodeOrNull<CharacterVisual>("Visual")?.Impacto(cor, contorno, rumo, segundos);

	/// <summary>
	/// O AZUL DO PARRY -- o `blueglow` do DM (`EffectLayer.dm:102-108`: o proprio sprite tingido de
	/// `rgb(0,0,115)`), clareado o bastante pra ler por cima da arte escura dos personagens.
	/// </summary>
	private static readonly Color AzulDoParry = new(0.35f, 0.55f, 1.0f);

	/// <summary>
	/// ============================ O PARRY, EM QUEM ACERTOU O TEMPO DA GUARDA ============================
	/// O ramo `if(1)//counter` do DM (`CombatMovement.dm:255-260`) poe TRES coisas no DEFENSOR, e sao estas:
	/// o `perfectshield` (<see cref="CombatFx.Escudo"/>), o `blueglow` (o corpo inteiro acende em azul) e os
	/// dois sons, `perfectsoundeffect` e `parry`. O bloqueio comum e so uma faisca gelo pequena entre os dois
	/// -- sem o escudo, o parry e o bloqueio eram a mesma leitura na tela, e o dono pediu que o parry fosse
	/// visivel (2026-09-25). Serve ao soco (`Contra`) e ao ki (`Rebateu`), porque e o mesmo gesto.
	/// ==================================================================================================
	/// </summary>
	private void EfeitoDeParry(Node2D? defensor)
	{
		if (defensor == null) return;
		CombatFx.Escudo(_atores, Desenhado(defensor), AzulDoParry);
		Piscar(defensor, AzulDoParry, AzulDoParry, Vector2.Zero, 0.3);
		Som(defensor, Trilha.ContraAtaque);
		Som(defensor, Trilha.ContraAtaqueParry, 0.8f);
	}

	/// <summary>
	/// O SOLAVANCO DA CAMERA. So pra quem esta NA briga -- tremer a tela de quem so passava
	/// por perto e o caminho mais rapido pra enjoar o jogador.
	///
	/// Mexe no `Offset`, nao na `Position`: a camera e FILHA do personagem, e escrever na
	/// posicao brigaria com o movimento a cada quadro.
	/// </summary>
	private void Tremer(bool souEu, float forca)
	{
		if (souEu) LevantarTremor(forca, QuedaDoImpacto, CadenciaDoImpacto);
	}

	/// <summary>
	/// Sacode a camera de fora (a cinematica de transformacao usa). O tremor vale so pra
	/// QUEM esta olhando -- e camera, nao mundo.
	/// </summary>
	/// <param name="forca">Amplitude em pixels de camera.</param>
	/// <param name="peso">Fracao da amplitude, pra quem quer o mesmo tremor mais fraco.</param>
	/// <param name="queda">
	/// Quanta forca some por segundo -- e portanto quanto o solavanco DURA (`forca / queda`). O
	/// padrao e o do combate; a cinematica passa o
	/// <see cref="Jandirus.Core.Forms.Cinematicas.QuedaDoTremor"/>, que e cinco vezes mais lento.
	/// </param>
	/// <param name="cadencia">
	/// Segundos que a camera segura cada rumo -- e portanto a VELOCIDADE do tremor. O padrao e o do
	/// combate; a cinematica passa o <see cref="Jandirus.Core.Forms.Cinematicas.CadenciaDoTremor"/>.
	/// </param>
	public void Sacudir(float forca, float peso = 1f,
						float queda = QuedaDoImpacto, float cadencia = CadenciaDoImpacto)
		=> LevantarTremor(forca * Mathf.Clamp(peso, 0f, 1f), queda, cadencia);

	/// <summary>
	/// COMO O TREMOR DE IMPACTO CAI E TROCA DE RUMO -- soco, critico, embate de clash.
	///
	/// A queda de 40/s e a de sempre: um critico de forca 8 sacode por 0,2 s e um soco leve de 1,5
	/// por 0,04 s. E o solavanco SECO que o combate quer, e ele nao entrou na queixa do dono.
	///
	/// A cadencia de 1/60 s reproduz o que o codigo antigo fazia por acidente -- um rumo novo a cada
	/// `_Process`. A diferenca e que agora e um NUMERO e nao a taxa de quadros: quem jogava a 144 fps
	/// tinha um tremor duas vezes e meia mais rapido que quem jogava a 60, na mesma cena.
	/// </summary>
	private const float QuedaDoImpacto = 40f, CadenciaDoImpacto = 1f / 60f;

	/// <summary>
	/// LEVANTA O TREMOR -- e quem levanta manda no JEITO dele.
	///
	/// A amplitude e uma so pra tela inteira e vence a maior (era assim antes e continua). O que
	/// mudou e que ela nao viaja mais sozinha: a queda e a cadencia vem junto, porque um soco e uma
	/// transformacao nao tremem igual. Sem isso, deixar a cinematica mais lenta e mais longa deixaria
	/// TODO impacto do jogo mais lento e mais longo junto.
	/// </summary>
	private void LevantarTremor(float forca, float queda, float cadencia)
	{
		if (forca <= _tremor) return;

		// TREMIDA NOVA COMECA NO CENTRO. Saltar direto pro primeiro rumo sorteado seria um tranco de
		// um quadro -- exatamente o que a cadencia existe pra tirar. Nao vale pra tremida que apenas
		// se RENOVA (o rumor continuo da cinematica reacende a cada quadro): ali o rumo tem que
		// continuar de onde estava, senao a camera nunca sairia do centro.
		if (_tremor <= 0)
		{
			_tremorRelogio = 0;
			_tremorDe = Vector2.Zero;
			_tremorPara = RumoDoTremor();
		}

		_tremor = forca;
		_tremorQueda = queda;
		// CADENCIA ZERO TRAVARIA O `while` DO TICK. Nenhum caminho de hoje chega a zero, mas o preco
		// do piso e uma comparacao e o preco do descuido e o cliente congelado.
		_tremorCadencia = Mathf.Max(cadencia, 0.001f);
	}

	/// <summary>
	/// O TREMOR, QUADRO A QUADRO: a amplitude cai e o rumo passeia.
	///
	/// ============================ A FREQUENCIA ERA A TAXA DE QUADROS ============================
	/// Isto sorteava um `Offset` novo a CADA `_Process`. Ou seja: a velocidade do tremor nao era um
	/// numero deste jogo, era o fps da maquina -- 60 pulos por segundo num PC, 144 em outro, e menos
	/// ainda quando o quadro engasga. E dai que vinha o "rapido demais" das cinematicas: 60 pulos por
	/// segundo nao leem como chao tremendo, leem como zumbido.
	///
	/// Agora o rumo tem RELOGIO PROPRIO (<see cref="_tremorCadencia"/>) e a camera CAMINHA de um pro
	/// outro. Duas consequencias: da pra pedir um tremor lento sem baixar o fps, e o tremor passou a
	/// ser o mesmo em qualquer maquina.
	/// ========================================================================================
	///
	/// A CAMERA SO E CONSULTADA NA HORA DE ESCREVER. Antes a guarda era `_tremor > 0 && _camera !=
	/// null`, o que deixava a amplitude PRESA la em cima enquanto nao houvesse camera -- e ela
	/// descarregaria de uma vez no instante em que uma aparecesse.
	/// </summary>
	private void TickDoTremor(double delta)
	{
		if (_tremor <= 0) return;

		_tremor = Mathf.MoveToward(_tremor, 0, (float)delta * _tremorQueda);
		if (_tremor <= 0)
		{
			if (_camera != null) _camera.Offset = BaseDaCamera();
			return;
		}

		_tremorRelogio += (float)delta;
		while (_tremorRelogio >= _tremorCadencia)
		{
			_tremorRelogio -= _tremorCadencia;
			_tremorDe = _tremorPara;
			_tremorPara = RumoDoTremor();
		}

		// A CAMERA CAMINHA ENTRE OS RUMOS, nao salta. Sem o `Lerp` a cadencia lenta viraria um
		// estrobo de doze posicoes por segundo -- mais devagar que antes, sim, mas tambem mais duro.
		if (_camera != null)
			_camera.Offset = BaseDaCamera() + _tremorDe.Lerp(_tremorPara, _tremorRelogio / _tremorCadencia) * _tremor;
	}

	// =====================================================================
	// A CAMERA DO ESPECTADOR DO TORNEIO (dono, 2026-09-07)
	// =====================================================================
	/// <summary>
	/// "ASSISTIR TORNEIO": a camera vai pro meio dos dois que lutam agora (ou pro centro da arena, sem
	/// luta) e volta quando se desliga. E o `client.eye = fighter` do `Assistir_Torneio` do DM
	/// (`Tournament.dm:597-608`) sem o `input()` de escolher lutador.
	///
	/// POR DESLOCAMENTO, E NAO MOVENDO A CAMERA: a `Camera2D` e filha do corpo local e continua sendo;
	/// o que muda e o `Offset`, somado ao tremor -- as duas coisas escrevem o mesmo campo, entao vivem
	/// na mesma conta (ver `TickDoTremor`). Suave nos dois sentidos: ligar leva a camera ate la, e
	/// desligar a traz de volta, sem corte.
	/// </summary>
	private bool _assistindo;
	private ChaveNaTela? _torneioNaTela;
	private Vector2 _deslocDoEspectador;

	public bool Assistindo => _assistindo;
	public bool AssistindoDeTeste => _assistindo;

	/// <summary>
	/// BANCADA: um foco de camera imposto (nulo = o de sempre). Vai pelo MESMO caminho do espectador do
	/// torneio -- o deslocamento somado ao tremor e o olho do veu emprestado ao centro da camera -- e existe
	/// porque as fotos da `--diagembateki` montam a cena a tiles de quem assiste: com o zoom do jogo ela caia
	/// na beirada da tela, debaixo do chat, e o veu (o olho ainda nos olhos de quem assiste, dentro de uma
	/// casa desde que o berco virou o do BYOND) a escurecia. A diferenca do torneio e uma so, e declarada: a
	/// bancada CRAVA o deslocamento, sem o `Lerp` -- uma foto nao pode sair no meio da viagem da camera.
	/// </summary>
	public Vector2? FocoDeTeste { get; set; }
	public Vector2 DeslocamentoDaCameraDeTeste => _camera?.Offset ?? Vector2.Zero;

	public void AssistirTorneio(bool ligar)
	{
		if (ligar && _torneioNaTela == null) { Chat.Sistema("nao ha luta de torneio pra assistir agora."); return; }
		_assistindo = ligar;
		Chat.Sistema(ligar ? "assistindo ao torneio (aperte de novo pra voltar)." : "a camera volta pra voce.");
	}

	/// <summary>O retrato do torneio chegou (`S2C.Chave`): quem luta agora e onde e a arena.</summary>
	internal void AoReceberChave(ChaveNaTela c)
	{
		if (c.Aviso == 2) { _torneioNaTela = null; _assistindo = false; return; }
		_torneioNaTela = c;
		// SE EU SOU UM DOS QUE LUTAM AGORA, a camera e minha: parar de assistir sozinho.
		if (GameClient.Instance is { } cli && cli.LocalId != 0 && (c.CorpoA == cli.LocalId || c.CorpoB == cli.LocalId)) _assistindo = false;
	}

	private void TickDoEspectador(double delta)
	{
		Vector2 alvo = Vector2.Zero;
		bool cravar = false;
		_zoomDoLockOn = null;
		if (FocoDeTeste is { } fixo && _local != null && IsInstanceValid(_local))
		{
			alvo = fixo - _local.GlobalPosition;
			cravar = true;
			_olhoDoLockOn = false;
		}
		else if (CameraNaCena && !LockOnPorBaixoDaCutsceneDeTeste)
		{
			// (2026-11-16, o pedido 236) A CUTSCENE E DONA DA CAMERA ENQUANTO DURA: o torneio e o lock-on esperam -- o deslocamento deles
			// volta a zero, e o dela entra por fora, como parcela propria (`BaseDaCamera`). Sem isto o plano fechado enquadraria o chao
			// vazio entre quem vira e o alvo travado.
			_olhoDoLockOn = false;
			_zoomDoLockOnAnterior = null;
		}
		else if (_assistindo && _local != null && IsInstanceValid(_local) && _torneioNaTela is { } t)
		{
			Node2D? a = Corpo(t.CorpoA), b = Corpo(t.CorpoB);
			Vector2 foco = a != null && b != null ? (a.GlobalPosition + b.GlobalPosition) / 2f
						 : a?.GlobalPosition ?? b?.GlobalPosition ?? new Vector2(t.Centro.X, t.Centro.Y);
			alvo = foco - _local.GlobalPosition;
			_olhoDoLockOn = false;
		}
		else if (CameraDoLockOn() is { } meio)
		{
			// (2026-10-31, o pedido 194) o meio de mim e do alvo travado -- e o zoom que o `CameraDoLockOn` escolheu (`EfeitosDaAltura`)
			alvo = meio;
			_olhoDoLockOn = true;
		}
		else _zoomDoLockOnAnterior = null;
		_deslocDoEspectador = cravar ? alvo : _deslocDoEspectador.Lerp(alvo, Mathf.Clamp((float)delta * 4f, 0f, 1f));
		if (_camera != null && _tremor <= 0) _camera.Offset = BaseDaCamera();
		// O OLHO DO VEU VAI COM A CAMERA -- o `EYE_PERSPECTIVE` do DM (ver `Visao.OlhoEmprestado`). Menos no lock-on (e na volta dele): quem
		// trava um alvo continua no proprio corpo, e o corpo nunca sai da tela.
		_veu.OlhoEmprestado = _olhoDoLockOn && !OlhoNaCameraDoLockOnDeTeste ? null : OlhoDoEspectador();
	}

	// =====================================================================
	// A CAMERA DA CUTSCENE DA PRIMEIRA TRANSFORMACAO (dono, 2026-11-16, o pedido 236)
	// =====================================================================
	/// <summary>(a cena que esta com a camera -- nulo = ninguem --, o zoom inteiro que ela pede e o deslocamento dela, em px do mundo)</summary>
	private Node? _donoDaCameraDaCena;
	private int _zoomDaCena;
	private Vector2 _deslocDaCena;

	/// <summary>DEFEITO INJETADO (`--diagcutscene`): a camera ignora a cutscene -- o jogo de antes do pedido 236. Falso em jogo.</summary>
	public static bool CameraDaCutsceneDesligadaDeTeste;

	/// <summary>DEFEITO INJETADO (`--diagcutscene`): o lock-on e o torneio continuam puxando a camera por baixo da cutscene. Falso em jogo.</summary>
	public static bool LockOnPorBaixoDaCutsceneDeTeste;

	/// <summary>
	/// O dono: *"melhore as cinematicas das transformaçoes quando se transforma pela primeira vez, com jogos de cameras, efeitos de
	/// proximidade [...]"* -- e, perguntado, *"Cortes secos, em degraus"* e *"Só de quem transforma"*. A cena de estreia de quem joga PEDE o
	/// enquadre deste quadro: um zoom INTEIRO (o plano dela -- perto, rosto, colado, aberto) e um deslocamento ja na grade da tela. Quem
	/// DEVOLVE e a saida da cena (<see cref="SoltarACameraDaCena"/>, chamada do `Transformacao.Soltar`, que roda em todo fim dela --
	/// inclusive quando o node sai da arvore na marra).
	///
	/// QUEM ESCREVE NA CAMERA CONTINUA SENDO ESTE ARQUIVO: o zoom pelo <see cref="EfeitosDaAltura"/> (o unico que o escreve a cada quadro)
	/// e o deslocamento como parcela da base do `Offset` (<see cref="BaseDaCamera"/>), ao lado do espectador -- a cena treme por cima do enquadre.
	/// </summary>
	internal void EnquadrarACena(Node dono, int zoom, Vector2 desloc)
	{
		_donoDaCameraDaCena = dono;
		_zoomDaCena = Math.Max(1, zoom);
		_deslocDaCena = desloc;
	}

	/// <summary>A cena devolve a camera -- em todo caminho de saida dela. So devolve quem esta com ela: a cena velha nao tira a camera da nova.</summary>
	internal void SoltarACameraDaCena(Node dono)
	{
		if (!ReferenceEquals(_donoDaCameraDaCena, dono)) return;
		_donoDaCameraDaCena = null;
		_zoomDaCena = 0;
		_deslocDaCena = Vector2.Zero;
	}

	/// <summary>A cutscene esta com a camera agora?</summary>
	private bool CameraNaCena => _donoDaCameraDaCena != null && !CameraDaCutsceneDesligadaDeTeste;

	/// <summary>
	/// A BASE DO `Offset` DA CAMERA, sem o tremor: o deslocamento do espectador (o torneio, o lock-on) mais o do plano da cutscene, quando ela
	/// esta com a camera. Uma conta so, lida pelos tres pontos que escrevem o `Offset` (o espectador, o tremor andando e o tremor acabando).
	/// </summary>
	private Vector2 BaseDaCamera() => CameraNaCena ? _deslocDoEspectador + _deslocDaCena : _deslocDoEspectador;

	/// <summary>A cutscene esta com a camera agora, e o que ela pede (o zoom e o deslocamento). So bancada.</summary>
	public (bool Ligada, int Zoom, Vector2 Desloc) CameraDaCenaDeTeste => (CameraNaCena, _zoomDaCena, _deslocDaCena);

	// =====================================================================
	// A CAMERA DO LOCK-ON (dono, 2026-10-31, o pedido 194)
	// =====================================================================
	/// <summary>(o zoom que o lock-on pede neste quadro -- nulo sem lock-on -- e o do quadro anterior, pro degrau nao piscar na beirada)</summary>
	private int? _zoomDoLockOn, _zoomDoLockOnAnterior;

	/// <summary>(o deslocamento da camera e do lock-on, inclusive na volta dela pro corpo: o olho do veu fica o do jogador)</summary>
	private bool _olhoDoLockOn;

	/// <summary>A FOLGA ENTRE OS CORPOS E A BEIRADA DA TELA, em px do mundo: dois tiles pros lados, um e meio em cima e embaixo.</summary>
	private const float FolgaDoLockOnX = 2 * Jandirus.Core.World.ZoneCollision.TileSize, FolgaDoLockOnY = 1.5f * Jandirus.Core.World.ZoneCollision.TileSize;

	/// <summary>Pra VOLTAR um degrau de zoom os dois precisam caber com mais um tile de folga -- sem isso, na beirada, o zoom piscaria.</summary>
	private const float FolgaPraVoltarODegrau = Jandirus.Core.World.ZoneCollision.TileSize;

	/// <summary>DEFEITO INJETADO (`--diagcameratrava`): a camera ignora o lock-on -- o jogo de antes do pedido 194. Falso em jogo.</summary>
	public static bool CameraDoLockOnDesligadaDeTeste;

	/// <summary>DEFEITO INJETADO (`--diagcameratrava`): o lock-on empresta o olho do veu ao centro da camera, como o torneio. Falso em jogo.</summary>
	public static bool OlhoNaCameraDoLockOnDeTeste;

	/// <summary>
	/// O dono: *"quando vc tiver com lock in em alguem, a camera vai sempre ficar centralizada em vc e no inimigo, afastando o zoom se os
	/// personagens se afastarem etc (mesma coisa de observar torneio) , e faca isso ser uma opção no menu de pausa (esc) podendo ativar ou
	/// nao"*. Com um alvo marcado (a tecla de travar, <see cref="TravarNoMaisPerto"/>, ou o duplo clique -- a mesma marca) e a caixa do menu
	/// de pausa ligada (`Settings.CameraDoLockOn`), a camera vai pro MEIO dos dois pelo mesmo deslocamento do espectador do torneio, e o zoom
	/// desce em DEGRAUS INTEIROS (o zoom quebrado cintila -- ver <see cref="EfeitosDaAltura"/>) ate os dois caberem na tela com folga.
	///
	/// O PISO E O DO JOGADOR (`Settings.ZoomMin`), e nao 1x: ver mais longe que o outro numa luta em rede e vantagem, e e por isso que o menu
	/// nao deixa ninguem passar dele -- o lock-on nao abre a porta que o menu fecha. Se nem no piso os dois cabem, a camera se inclina pro
	/// alvo o quanto pode SEM o jogador sair da tela.
	///
	/// Devolve o deslocamento da camera (o meio, ja inclinado) e escreve o zoom pedido (<see cref="_zoomDoLockOn"/>); nulo sem lock-on.
	/// </summary>
	private Vector2? CameraDoLockOn()
	{
		if (!Boot.Config.CameraDoLockOn || CameraDoLockOnDesligadaDeTeste) return null;
		if (GameClient.Instance is not { AlvoId: > 0 } cli || _local == null || !IsInstanceValid(_local)) return null;
		if (!_remotos.TryGetValue(cli.AlvoId, out RemotePlayer? r) || !IsInstanceValid(r)) return null;

		Vector2 d = Perto447(_local.GlobalPosition, r.GlobalPosition) - _local.GlobalPosition;
		Vector2 tela = GetViewport().GetVisibleRect().Size;
		int cheio = Math.Max(1, Boot.Config.Zoom);
		int piso = Math.Min(cheio, Settings.ZoomMin);
		int anterior = _zoomDoLockOnAnterior ?? cheio;
		int z = cheio;
		while (z > piso && !Cabem(d, tela, z, z > anterior ? FolgaPraVoltarODegrau : 0)) z--;
		_zoomDoLockOn = _zoomDoLockOnAnterior = z;

		// O MEIO, inclinado ate onde o jogador ainda fica na tela (com a folga)
		Vector2 meio = d / 2f;
		Vector2 teto = new(Math.Max(0f, tela.X / z / 2f - FolgaDoLockOnX), Math.Max(0f, tela.Y / z / 2f - FolgaDoLockOnY));
		return new Vector2(Math.Clamp(meio.X, -teto.X, teto.X), Math.Clamp(meio.Y, -teto.Y, teto.Y));
	}

	/// <summary>Os dois corpos, a <paramref name="d"/> um do outro, cabem na tela neste zoom com a folga (e mais <paramref name="extra"/> de cada lado)?</summary>
	private static bool Cabem(Vector2 d, Vector2 tela, int z, float extra) =>
		Math.Abs(d.X) + 2 * (FolgaDoLockOnX + extra) <= tela.X / z && Math.Abs(d.Y) + 2 * (FolgaDoLockOnY + extra) <= tela.Y / z;

	/// <summary>O olho do veu emprestado agora (nulo = o do proprio corpo). Só bancada.</summary>
	public Vector2? OlhoDoVeuDeTeste => _veu.OlhoEmprestado;

	/// <summary>
	/// DE ONDE O ESPECTADOR ENXERGA: do centro da camera, enquanto ela estiver longe do corpo -- e so
	/// se ali nao for parede (a camera pode parar em cima de um pilar entre os dois lutadores; ai o
	/// olho vai pros pes de um deles). Nulo = a camera esta em cima do corpo: o olho e o de sempre.
	///
	/// POR QUE O CENTRO DA CAMERA E NAO O FOCO: o foco e onde a camera vai CHEGAR; ela leva um
	/// instante indo e voltando (o `Lerp`), e um olho fora da tela e exatamente a dobra do leque que
	/// o dono fotografou ("fica uma sombra na tela quando vai assistir"). O centro da camera esta
	/// dentro da tela por definicao. E e o que o BYOND faz com `perspective = EYE_PERSPECTIVE`
	/// (`Tournament.dm:824`): enxerga-se de onde o olho esta, nao de onde o corpo ficou. A diferenca
	/// declarada: la o olho e UM lutador; aqui e a camera, que mira o meio dos dois.
	/// </summary>
	private Vector2? OlhoDoEspectador()
	{
		if (_camera == null || _local == null || !IsInstanceValid(_local) || _deslocDoEspectador.LengthSquared() < 64f) return null;
		Vector2 centro = _camera.GetScreenCenterPosition();
		if (Livre(centro)) return centro;
		if (_torneioNaTela is { } t)
			foreach (int id in new[] { t.CorpoA, t.CorpoB })
				if (Corpo(id) is { } c)
				{
					Vector2 pes = c.GlobalPosition + new Vector2(0, MoveRules.FeetOffsetY);
					if (Livre(pes)) return pes;
				}
		return null;

		bool Livre(Vector2 p) => _colisao?.BlockedAt(new Vec2(p.X, p.Y)) != true;
	}

	public Vector2 CentroDaCameraDeTeste => _camera?.GetScreenCenterPosition() ?? Vector2.Zero;
	public int CorposRemotosDeTeste => _remotos.Count;

	/// <summary>Quantos retratos este mundo ja tratou. Pra bancada: a linha `entrou no meu campo de visao` sai uma vez por leva de nascimentos -- ver o `DizerOsNascidos`.</summary>
	public int RetratosDeTeste { get; private set; }

	// =====================================================================
	// A SOMBRA DE QUEM VOA ALTO DEMAIS PRA SER VISTO (dono, 2026-09-07)
	// =====================================================================
	private readonly Dictionary<int, SombraDeVoo> _sombrasDosAltos = [];

	/// <summary>A sombra "de fora" de um corpo escondido pela altura esta na tela? So bancada.</summary>
	public bool SombraDoAltoVisivelDeTeste(int id)
		=> _sombrasDosAltos.TryGetValue(id, out SombraDeVoo? s) && IsInstanceValid(s) && s.IsVisibleInTree();

	private void SombraDeQuemVoaAlto(int id, RemotePlayer? r, bool mostrar)
	{
		if (!mostrar || r == null)
		{
			if (_sombrasDosAltos.Remove(id, out SombraDeVoo? velha) && IsInstanceValid(velha)) velha.QueueFree();
			return;
		}
		if (!_sombrasDosAltos.TryGetValue(id, out SombraDeVoo? sombra) || !IsInstanceValid(sombra))
		{
			sombra = new SombraDeVoo { Name = $"SombraDoAlto{id}" };
			_atores.AddChild(sombra);
			_sombrasDosAltos[id] = sombra;
		}
		sombra.Position = r.Position;
		sombra.Altura = r.AlturaDeTeste;
	}

	/// <summary>A sombra segue o CHAO dele quadro a quadro (o corpo escondido continua interpolando).</summary>
	private void SincronizarSombrasDosAltos()
	{
		if (_sombrasDosAltos.Count == 0) return;
		foreach ((int id, SombraDeVoo s) in _sombrasDosAltos.ToList())
		{
			if (!_remotos.TryGetValue(id, out RemotePlayer? r) || !IsInstanceValid(r) || !IsInstanceValid(s))
			{
				_sombrasDosAltos.Remove(id);
				if (IsInstanceValid(s)) s.QueueFree();
				continue;
			}
			s.Position = r.Position;
			s.Altura = r.AlturaDeTeste;
		}
	}

	/// <summary>Um ponto qualquer do quadrado [-1,1]. O contador e como a bancada mede a cadencia.</summary>
	private static Vector2 RumoDoTremor()
	{
		RumosDoTremorDeTeste++;
		return new Vector2(Sorte.Randf() * 2 - 1, Sorte.Randf() * 2 - 1);
	}

	/// <summary>
	/// Quantos rumos o tremor ja sorteou desde que o cliente subiu. So a bancada le: contar rumos e
	/// o unico jeito de medir a CADENCIA de fora sem depender do fps em que a medicao rodou.
	/// </summary>
	public static int RumosDoTremorDeTeste;

	/// <summary>Roda um quadro do tremor com o `delta` que a bancada quiser. Ver <see cref="TickDoTremor"/>.</summary>
	public void TickDoTremorDeTeste(double delta) => TickDoTremor(delta);

	/// <summary>A amplitude do tremor agora. So a bancada le.</summary>
	public float TremorDeTeste => _tremor;

	private float _tremor;
	private float _tremorQueda = QuedaDoImpacto, _tremorCadencia = CadenciaDoImpacto, _tremorRelogio;
	private Vector2 _tremorDe, _tremorPara;
	private static readonly RandomNumberGenerator Sorte = new();

	/// <summary>
	/// ESTE CORPO NAO SANGRA NA TELA? O de um corpo da zona, pela ficha visual dele (`_looks`): a raca (o Majin) ou a marca que
	/// o servidor manda (`Appearance.SemSangue`, o bio com sangue Majin -- a raca com sangue de um corpo alheio so o servidor
	/// monta). O meu, pela minha ficha com o sangue (`AtributosState.Sangue`).
	/// </summary>
	private bool NaoSangraNaTela(int id) =>
		_looks.TryGetValue(id, out var visto)
			? visto.Ap.SemSangue || Jandirus.Core.Combat.Feridas.NaoSangra(visto.Raca)
			: GameClient.Instance is { } c && c.LocalId == id
			  && Jandirus.Core.Combat.Feridas.NaoSangra(Jandirus.Core.Races.SangueDoBio.RacaComSangue(c.Atributos.Raca ?? "", c.Atributos.Sangue ?? ""));

	private static void Som(Node2D? onde, string caminho, float volume = 1f)
	{
		if (onde != null && caminho.Length > 0) AudioDirector.EfeitoNoLugar(onde, caminho, volume);
	}

	private static CharacterVisual NovoVisual() => new() { Name = "Visual" };

	/// <summary>
	/// A aparencia de alguem. Pode chegar ANTES do boneco existir (o snapshot e quem cria
	/// o RemotePlayer, e ele vem por outro canal) -- entao guarda sempre, e veste se ja der.
	///
	/// ============================ E "VESTIR" AQUI E O CORPO INTEIRO, NAO SO A FICHA ============================
	/// Este metodo chamava `CharacterVisual.Vestir` direto, e era o GEMEO POBRE do nascimento: a ficha
	/// entrava e a FORMA nao. `Vestir` remonta as camadas do zero -- ele reescreve `_cabeloBase`
	/// (`CharacterVisual.cs:678`), nao repoe as coladas e nao repoe o contorno --, entao um `PeerLook`
	/// que chegasse depois do boneco DESPIA quem estava transformado: pelagem certa (essa o `Vestir`
	/// preserva, linha 716), cabelo base de volta, sem contorno, sem raios, sem nebulosa.
	///
	/// E chegar depois e metade dos casos: o `PeerLook` vem no canal CONFIAVEL e o boneco nasce do
	/// SNAPSHOT, canal NAO-confiavel -- nao ha ordem garantida entre canais diferentes. Ver
	/// <see cref="VestirCorpoInteiro"/>, que e o funil unico dos dois caminhos.
	/// ======================================================================================================
	/// </summary>
	/// <remarks>
	/// `internal` PELO MESMO MOTIVO DO <see cref="AoFalar"/>: este e o UNICO lugar do jogo que
	/// escreve o mapa id -> nome (`_nomes`), e a bancada do balao precisa dele pra por em campo o que
	/// o nome nao separa -- dois HOMONIMOS, a fusao que se apresenta com outro nome. E com eles que ela
	/// prova que a fala acha o corpo pelo id da boca, e nao pelo nome (ver `AoFalar`).
	/// </remarks>
	/// <param name="fusao">
	/// DE QUE TIPO DE FUSAO ESTE CORPO E (nulo = nao e fusao). Ver <see cref="_fusaoDaZona"/> pra o que
	/// ele decide e por que ele nao mora dentro da <paramref name="ap"/>.
	///
	/// PADRAO NULO porque as nove chamadas de bancada montam aparencia na mao e nenhuma delas funde --
	/// dar o valor aqui e o que deixa aquelas nove como estavam, e nao um `null` copiado nove vezes.
	/// </param>
	internal void AoReceberAparencia(int id, string nome, string raca, string genero,
									Jandirus.Core.Appearance.Appearance ap,
									Jandirus.Core.Social.TipoDeFusao? fusao = null)
	{
		// ANTES DE QUALQUER `return` DESTE METODO, inclusive o da cinematica: o tipo e um fato do corpo e
		// nao um pixel dele, e segura-lo ate a virada da cena faria a fusao que se transforma DURANTE a
		// propria cinematica de fusao aparecer com o cabelo errado exatamente no quadro em que o
		// jogador esta olhando pra ela.
		if (fusao is { } tf) _fusaoDaZona[id] = tf; else _fusaoDaZona.Remove(id);

		// O NOME NAO ESPERA CENA NENHUMA: ele nao e pixel do corpo (quem o le sao rotulos -- a fala da
		// cinematica no chat, o radio do scouter, a marca de alvo: `NomeDe`), e segura-lo por 28 s
		// deixaria esses rotulos sem nome no meio da propria cena.
		_nomes[id] = nome;

		// A MEMORIA DA ABA PEOPLE: o que eu vi por ultimo de cada pessoa (`VistosDeGente`). O cadaver
		// ("corpo de Fulano") fica de fora -- a foto e de quem esta vivo na frente de mim, nao do que
		// sobrou dele; o `QuemJazEm` so devolve outro nome quando o nome e o de um cadaver.
		if (Jandirus.Core.World.Cadaver.QuemJazEm(nome) == nome)
			VistosDeGente.Anotar(nome, raca, genero, ap);

		// ============================ APARENCIA NO MEIO DE CINEMATICA ESPERA A VIRADA ============================
		// Ver `_pendentes` pro porque. `Vestir` (que e o que o `VestirCorpoInteiro` faz) REMONTA as
		// camadas do zero -- ou seja ele troca o CORPO --, e faze-lo durante a cena e exatamente o que o
		// dono fotografou: a silhueta de luz da cena pendurada sobre um corpo que ja e o novo, duas
		// silhuetas de tamanhos diferentes empilhadas.
		//
		// GUARDA MAS NAO PENDURA DUAS VEZES: um segundo pacote durante a mesma cena so atualiza o valor
		// -- o gancho ja esta armado, e armar outro faria a virada vestir duas vezes.
		if (!VestirNaHoraDeTeste && CenaEmCurso(id) is { } cena)
		{
			bool primeira = !_pendentes.ContainsKey(id);
			_pendentes[id] = (raca, genero, ap);
			if (primeira) cena.NaVirada(() => VestirAAparenciaPendente(id));
			return;
		}

		_looks[id] = (raca, genero, ap);
		if (_visual == null) return;
		// (2026-12-22, o pedido 481) as folhas novas comecam a ser montadas ja, e a fila de nascimento espera por elas
		if (CharacterVisual.Adiantar(_visual, ap, raca, genero) is { } folhas) _folhasNoAr[id] = folhas; else _folhasNoAr.Remove(id);
		// PELO MESMO `Corpo(id)` que a forma, a fala e o alvo usam: eram dois ramos escritos a mao
		// aqui (um pro `_local`, outro pro `_remotos`), e essa era a terceira copia daquela busca.
		if (Corpo(id) is { } corpo) VestirCorpoInteiro(id, corpo);
	}

	/// <summary>
	/// A CINEMATICA QUE ESTA RODANDO NO CORPO DE <paramref name="id"/>, ou nulo.
	///
	/// ============================ PERGUNTA AOS NODES EM VEZ DE MANTER UM MAPA ============================
	/// A alternativa era um `Dictionary&lt;int, Transformacao&gt;` escrito nos pontos que chamam
	/// `Transformacao.Rodar` (a forma, a furia, o Oozaru, o bio e -- desde a cinematica de fusao -- a
	/// FUSAO) -- um lugar pra lembrar de escrever e outro pra lembrar de apagar, por cena. Um mapa
	/// desses envelhece calado no dia em que nascer a proxima, e o sintoma seria o defeito de volta:
	/// a aparencia trocando no meio.
	///
	/// **E a quinta ja nasceu, e ela e a prova de que a escolha se pagou**: a cena da fusao entrou sem
	/// que este metodo mudasse uma letra -- e e por ele que a roupa e o cabelo da fusao esperam a
	/// virada em vez de aparecerem no instante zero.
	///
	/// As cenas sao filhas de `_atores` e sao poucas (uma por corpo virando); o `PeerLook` e um pacote
	/// RARO -- ele so sai quando a ficha de alguem muda. Nao ha varredura por quadro aqui.
	/// ================================================================================================
	/// </summary>
	/// <summary>
	/// ============================ A ESPERA DESLIGADA -- **SO PRA BANCADA**, E ELA E O DEFEITO DE ANTES ============================
	/// Com isto ligado, o <see cref="AoReceberAparencia"/> volta a ser letra por letra o codigo de
	/// antes do conserto: a aparencia entra NO INSTANTE em que o pacote chega, no meio da cena, e o
	/// corpo do bio troca no segundo 0,0 de uma cinematica de 28,0 s -- a foto do dono.
	///
	/// ============================ POR QUE UM CAMPO, E NAO UMA CHAMADA DIRETA DA BANCADA ============================
	/// O caminho que o defeito percorre e o que esta sendo medido: `S2C.PeerLook` -> `AoReceberAparencia`
	/// -> `VestirCorpoInteiro` -> `Vestir`. Uma bancada que chamasse `Vestir` na mao provaria que
	/// vestir troca o sprite (ninguem duvida disso) e deixaria de exercitar a UNICA linha que decide --
	/// a pergunta pela cena em curso. Injetar no proprio `if` e o que faz a rodada vermelha significar
	/// alguma coisa.
	///
	/// E o mesmo estatuto (e o mesmo cuidado) do <see cref="CharacterVisual.OlhosForcadosDeTeste"/>, que
	/// e como o `--diagolhar` injeta o defeito dos olhos da larva. Quem escreve isto e o
	/// <see cref="RoboDeFilmeDoBio"/>, e ele **devolve o valor no fim da propria medida**: um campo
	/// estatico que ficasse ligado contaminaria todo corpo que trocasse de ficha dali pra frente.
	/// ==========================================================================================================================
	/// </summary>
	internal static bool VestirNaHoraDeTeste;

	private Transformacao? CenaEmCurso(int id)
	{
		if (Corpo(id) is not { } corpo) return null;

		// ============================ (2026-10-16) DUAS CENAS NO MESMO CORPO: A DA VIRADA MAIS LONGE ============================
		// A morte de um amigo acende a FURIA e o DEGRAU 2 da saga do Corrupted Majin no mesmo instante (`Death.dm:80-81`: o
		// `Do_Anger_Stuff(1)` e o `majin_advance_form(2)`, um do lado do outro), e esta funcao devolvia a PRIMEIRA cena do corpo -- a
		// furia, que vira em segundos. O corpo da forma 2 pendurava na virada dela e entrava ANTES da metamorfose, que e o defeito
		// "o corpo troca antes da cinematica acabar" que o dono ja cobrou do bio. A `--diagsagamajin` fotografou.
		//
		// QUEM GUARDA A APARENCIA E A CENA QUE AINDA VAI VIRAR POR ULTIMO -- e a regra serve nos dois sentidos: uma furia no meio de
		// uma transformacao longa tambem nao adianta o corpo da transformacao.
		// =====================================================================================================================
		Transformacao? escolhida = null;
		foreach (Node n in _atores.GetChildren())
			if (n is Transformacao t && t.Rodando && t.AlvoDaCena == corpo
				&& (escolhida == null || t.FaltaPraVirada > escolhida.FaltaPraVirada))
				escolhida = t;
		return escolhida;
	}

	/// <summary>
	/// A VIRADA CHEGOU -- veste a aparencia que estava esperando. Ver <see cref="_pendentes"/>.
	///
	/// ============================ ELE RODA EM TODO FIM, E NAO SO NO BOM ============================
	/// O `Transformacao.Virar` dispara no beat `Assumir` **e** em todo caminho de saida da cena. Os
	/// caminhos sao QUATRO, e vale saber quais: o teto (`FolgaDoTeto`), o alvo deixar de EXISTIR, o `_ExitTree` (troca de zona,
	/// logout) e, desde o pedido 267, a FORMA do corpo trocada pelo servidor no meio de uma cena de forma
	/// (`Transformacao.AcabarSeViraDepois`; as cenas sem forma, como a do bio medida abaixo, nao tem essa saida).
	/// Uma cena de 28 s cortada aos 3 s por qualquer um
	/// deles entrega a aparencia nova aos 3 s -- adiantada, nunca "nunca". **Ninguem fica com a
	/// aparencia velha pra sempre**, que era a outra metade do risco de segurar o pacote.
	///
	/// ============================ E O NOCAUTE **NAO** E UM DELES -- ESTA FRASE JA ESTEVE ERRADA AQUI ============================
	/// A versao anterior deste bloco dava o nocaute como exemplo de cena cortada. Ele nao corta: um corpo
	/// nocauteado continua existindo, entao a cena segue ate a virada e o corpo novo entra la, com o
	/// boneco ja no chao. Nao ha defeito nisso -- o servidor prende o corpo pelo mesmo prazo
	/// (`CenaSegundos`) de qualquer jeito --, mas a frase prometia um comportamento que o codigo nao
	/// tem, e disso a proxima pessoa tiraria conclusao errada.
	///
	/// Quem derrubou a frase foi a medida, e ela esta escrita: `--diagfilme`, bloco `OVereditoDoNocaute`
	/// no `RoboDeFilmeDoBio` -- o corpo K leva o golpe aos 14,0 s de uma cena de 28,0 s e o filme mostra
	/// a cena viva e o corpo velho no quadro do golpe.
	/// ==========================================================================================================================
	///
	/// O CORPO PODE TER SUMIDO NO MEIO, e ai o `_looks` e o que sobra -- e ele basta: e dele que o
	/// `VestirCorpoInteiro` veste o boneco quando ele renascer (o servidor nao reenvia `PeerLook` sem
	/// troca de zona). Por isso a escrita no mapa vem ANTES da pergunta pelo corpo.
	/// ==========================================================================================
	/// </summary>
	private void VestirAAparenciaPendente(int id)
	{
		if (!_pendentes.Remove(id, out var l)) return;
		_looks[id] = l;

		// O `World` PODE TER MORRIDO ANTES DA CENA: trocar de zona destroi e refaz este node, e uma
		// cinematica de 28 s sobrevive a isso com folga -- e a saida dela (`_ExitTree`) chama a virada.
		// Tocar node liberado derruba o cliente com `ObjectDisposedException`; a linha de cima ja
		// guardou o que importava, e o proximo `World` veste a partir dela.
		if (!IsInstanceValid(this) || _visual == null) return;
		if (Corpo(id) is { } corpo) VestirCorpoInteiro(id, corpo);
	}

	// =====================================================================
	// FALA SOBRE A CABECA
	// =====================================================================
	/// <summary>
	/// ALGUEM FALOU E EU OUVI: acha o corpo e poe a frase sobre a cabeca dele.
	///
	/// ============================ O PACOTE TRAZ O ID DA BOCA (2026-10-19) ============================
	/// O corpo e o de id <paramref name="boca"/>, que o servidor poe no fim do `S2C.Chat`: ele e quem
	/// sabe de que corpo a fala saiu. Aqui havia uma busca REVERSA pelo nome do autor no mapa id -> nome
	/// (`_nomes`), com a nota "a colisao de nomes e teorica; se um dia deixar de ser, o conserto e por o
	/// id no pacote e apagar esta busca". Deixou de ser, e era o *"as vezes o balao nao aparece sobre
	/// eles mesmo eles falando"* do dono: habitantes homonimos aos montes, todo bicho com o nome da
	/// especie, a fusao que se apresenta com outro nome, nome acima de 24 letras chegando vazio no
	/// `PeerLook`. A busca pegava o PRIMEIRO dono do nome -- quase sempre outro corpo da zona, longe da
	/// tela. O inventario inteiro esta no parametro `boca` do `GameServer.Mandar`.
	/// ====================================================================================
	///
	/// O portao de canal e do <see cref="BalaoDeFala.EhDeCorpo"/> -- OOC e LOOC sao do jogador e
	/// nao do personagem, Sistema nem autor tem, e o sussurro de longe chega sem texto.
	/// </summary>
	/// <remarks>
	/// `internal` PELO MESMO MOTIVO DO <see cref="AoMudarForma"/>: quem chama isto em jogo e o
	/// evento `GameClient.FalouPelaBoca`, e evento nao se dispara de fora da classe que o declara. Com o
	/// metodo privado a bancada so poderia chamar `BalaoDeFala.Dizer` na mao -- ou seja, provar que
	/// o balao desenha sem provar que a FALA chega nele, que e justamente onde moram as duas regras
	/// que importam (o portao de canal e a busca do corpo).
	/// </remarks>
	internal void AoFalar(Protocol.Fala canal, string autor, string texto, int boca)
	{
		if (!BalaoDeFala.EhDeCorpo(canal, texto)) return;
		int quem = BalaoPeloNomeDeTeste ? (autor.Length > 0 ? IdPeloNome(autor) : 0) : boca;
		if (Corpo(quem) is not { } corpo) return;
		corpo.GetNodeOrNull<BalaoDeFala>("Balao")?.Dizer(canal, texto);
	}

	/// <summary>
	/// DEFEITO INJETADO (bancada `--diagbalao`): o <see cref="AoFalar"/> volta a achar o corpo pelo NOME do
	/// autor (`IdPeloNome`), e nao pelo id da boca -- o codigo de antes de 2026-10-19, letra por letra. Quem
	/// liga e o `RoboDeBalao`, dentro de um `try/finally`. Falso em jogo, sempre.
	/// </summary>
	internal static bool BalaoPeloNomeDeTeste;

	/// <summary>
	/// CHEGOU UM QUADRO DE VOZ. Este metodo faz UMA coisa: achar o corpo de quem fala e entregar tudo
	/// ao <see cref="VozOuvida"/>.
	///
	/// ============================ POR QUE O ROTEAMENTO MORA AQUI E NAO LA ============================
	/// Porque quem sabe onde estao os corpos e o `World` (o `_remotos` e o `_local` sao dele), e essa e
	/// exatamente a mesma razao pela qual o <see cref="AoFalar"/> mora aqui em vez de dentro do balao.
	/// O `VozOuvida` fica sabendo de audio e de nada mais -- e por isso ele nao precisa saber o que e
	/// uma zona, o que e um remoto ou como se acha um id.
	///
	/// **O CORPO PODE SER NULO E ISSO NAO E ERRO**: quem voa alto some da minha tela (`Voo.Enxerga`) e
	/// eu continuo com direito de ouvir. O `VozOuvida` trata os dois casos -- ver o bloco "DE ONDE O
	/// SOM SAI" la dentro.
	/// ============================================================================================
	/// </summary>
	/// <remarks>
	/// `internal` PELO MESMO MOTIVO DO <see cref="AoFalar"/>: quem chama isto em jogo e o evento
	/// `GameClient.VozRecebida`, e evento nao se dispara de fora da classe que o declara. Com o metodo
	/// privado, a bancada so poderia chamar `VozOuvida.Receber` na mao -- ou seja, provar que o audio
	/// toca sem provar que a VOZ chega nele, que e onde mora a busca do corpo.
	/// </remarks>
	internal void AoOuvirVoz(int id, ushort seq, byte distancia, bool parede, byte[] dados, int n)
	{
		if (VozOuvida.Instancia is not { } voz) return;
		// DE ONDE EU OUCO: a posicao do meu proprio corpo. E o ponto de queda pra voz sem corpo -- ver
		// o bloco "DE ONDE O SOM SAI" em `VozOuvida.Receber`.
		Vector2 ouvinte = _local != null && IsInstanceValid(_local) ? _local.GlobalPosition : Vector2.Zero;
		voz.Receber(id, seq, distancia, parede, dados, n, Corpo(id), ouvinte);
	}

	/// <summary>
	/// O id de quem se chama assim, ou 0. O proprio jogador vem primeiro porque o `LocalName` e a
	/// unica leitura que nao depende de o `PeerLook` ja ter chegado.
	/// </summary>
	/// <remarks>
	/// `internal` PRA AS BANCADAS DE DOIS PROCESSOS ESCOLHEREM O ADVERSARIO. O robo de soco marcava
	/// "o primeiro corpo que aparecer no snapshot", e num berco povoado o primeiro e um NPC -- a
	/// primeira rodada da bancada do desvio terminou com o socador nocauteado pelo Krillin e UM
	/// unico golpe no alvo que ela existia pra medir. O nome e a unica identidade que a linha de
	/// comando conhece antes de o servidor sortear os ids.
	/// </remarks>
	internal int IdPeloNome(string nome)
	{
		if (GameClient.Instance is { } cli && cli.LocalName == nome) return cli.LocalId;
		foreach ((int id, string n) in _nomes)
			if (n == nome) return id;
		return 0;
	}

	/// <summary>
	/// Como se chama este id, ou "". O `_nomes` chega pelo `PeerLook`; o proprio jogador tem o
	/// atalho porque o nome dele existe desde o login, antes de qualquer pacote de aparencia.
	/// </summary>
	private string NomeDe(int id)
	{
		if (GameClient.Instance is { } cli && id == cli.LocalId) return cli.LocalName;
		return _nomes.TryGetValue(id, out string? n) ? n : "";
	}

	// =====================================================================
	// TRANSFORMACAO
	// =====================================================================
	/// <summary>
	/// Alguem mudou de forma. Vale pra QUALQUER um da zona, nao so pra mim: ver o adversario
	/// virar Super Saiyajin na sua frente e metade da graca.
	/// </summary>
	/// <remarks>
	/// ============================ `internal` E NAO `private`, E O MOTIVO E A BANCADA ============================
	/// Quem chama isto em jogo e o evento `GameClient.FormaMudou`, e evento nao se dispara de fora da
	/// classe que o declara. Com o metodo privado a unica bancada possivel era remontar as duas linhas
	/// que ele faz (`NoDegrau` + `Transformacao.Rodar`) dentro do robo -- ou seja, testar uma COPIA da
	/// regra. Este projeto ja deu verde tres vezes assim, com o jogo quebrado.
	///
	/// Aberto pra o `--diagforma` chamar O METODO, os tres degraus de maestria sao medidos onde eles
	/// acontecem de verdade: se alguem trocar o `NoDegrau` daqui por um `if (primeira)`, a bancada
	/// reprova. O que continua de fora e so o decodificador do byte (mora no `switch` do
	/// `GameClient`) -- anotado la na bancada como buraco conhecido.
	/// ========================================================================================================
	/// </remarks>
	internal void AoMudarForma(int id, int de, int para, Jandirus.Core.Forms.DegrauDeCena degrau,
							   bool dominada = false)
	{
		// ANTES DO `return` DO CORPO NULO, e a ordem e a regra inteira: o pacote de sincronia da
		// entrada na zona chega justamente quando os bonecos ainda nao nasceram. Registrando so depois
		// de achar o corpo, a memoria guardaria exatamente os casos que ja funcionavam e perderia os
		// que ela existe pra cobrir. Ver `_formaDaZona`.
		_formaDaZona[id] = para;

		// O DOMINIO JUNTO E NO MESMO GESTO -- ver `_dominouDaZona`. Guardar num lugar e ler no outro
		// e como o `_looks` e as feridas ja envelheceram bem; separar os dois registros seria criar a
		// chance de um corpo com forma guardada e dominio esquecido.
		if (dominada) _dominouDaZona.Add(id); else _dominouDaZona.Remove(id);

		Node2D? corpo = Corpo(id);
		if (corpo == null) return;

		Jandirus.Core.Forms.FormaDef? def = Jandirus.Core.Forms.Catalogo.PorRede((ushort)para);
		if (def is { Id: "base" }) def = null;   // a base existe como entrada, mas nao acende nada

		// ============================ (2026-11-29, o pedido 267) A CENA DE OUTRA FORMA NAO VESTE MAIS A DELA ============================
		// O servidor trocou a forma deste corpo. A cena de transformacao que ainda corre nele contando OUTRA forma, e que so fosse virar
		// depois de a forma nova estar vestida, acaba AGORA, sem vestir a dela -- ver `Transformacao.AcabarSeViraDepois`, que tem a
		// medida do jogo de antes. A forma nova fica vestida daqui a `SegundosAteAVirada` do roteiro dela, ou ja, quando entra sem cena.
		// AQUI, e a posicao e regra: DEPOIS de a forma nova ser anotada la em cima (a saida da cena entrega a aparencia que esperava a
		// virada, e ela veste o corpo pela forma anotada) e ANTES de tudo o que a forma nova escreve logo abaixo -- a saida da cena
		// velha devolve o cabelo ao lado certo da piscada, apaga a camada e o banho que acendeu e solta as trancas, e devolvido depois
		// passaria por cima do que acabou de ser vestido.
		// ==============================================================================================================================
		Jandirus.Core.Forms.Cinematica? cenaNova = def == null
			? null
			: Jandirus.Core.Forms.Cinematicas.NoDegrau(def, degrau, GameClient.Instance?.FrostInstavel(id) == true);
		foreach (Node n in _atores.GetChildren())
			if (n is Transformacao velha && velha.AlvoDaCena == corpo) velha.AcabarSeViraDepois(def, cenaNova?.SegundosAteAVirada ?? 0);

		// (2026-10-19) O DESCONTROLE DO MUTANTE ANTES DA CENA: a aura vermelha e estado do corpo e vale nos dois caminhos de baixo.
		// Ver `World.FrostMutante.cs`.
		MarcarODescontrole(id, corpo);

		PrepararAuraDaForma(corpo, def);

		// ============================ O CONTORNO LOCAL SE GUARDA EM TODO CAMINHO ============================
		// Isto morava LA EMBAIXO, depois do `return` da cinematica -- e por isso ele nunca rodava quando
		// havia cena. O estrago que o dono viu: "se eu voltar pra base e virar ssj dnv o outline n volta".
		//
		// A conta era esta: voltar pra base passa pelo caminho SEM cena e zera `_forcaDoBrilho`; virar
		// Super Saiyajin de novo (maestria < 50% -> cena CURTA) saia por aquele `return` e nunca mais
		// reescrevia a forca. O `Assumir` da cena pintava o contorno direto no sprite, e o PRIMEIRO
		// pacote de carga que chegasse chamava o aplicador do contorno e o apagava com o valor velho --
		// zero. Dois donos escrevendo o mesmo pixel, e o que sobrevivia era o desatualizado.
		//
		// GUARDAR NAO E ACENDER, e e isso que torna seguro fazer isto ANTES da cena: quem decide se o
		// contorno aparece e a sobrecarga de Ki (`_sobrecarregados`), nao a forma. Um jogador que entra
		// na cena ja passando dos 100% ve a linha durante ela -- e isso e verdade, nao vazamento: desde
		// que o contorno passou a significar "passei do meu limite", ele nao tem por que esperar o fim
		// da transformacao pra dizer isso.
		//
		// E ISTO VALE PRA QUALQUER ID DA ZONA, e nao so pro meu: era `GuardarBrilhoDaForma`, que saia
		// calado quando o corpo nao era o local. Ver `GuardarContornoDaForma`.
		// ================================================================================================
		GuardarContornoDaForma(id, def);

		// ============================ QUANDO HA CINEMATICA, ELA MANDA ============================
		// Enquanto houver cena o cabelo, a aura e os raios NAO sao aplicados aqui: quem os aplica e o
		// beat `Assumir` da cena, la no fim. Aplicar agora deixaria o personagem ja transformado
		// assistindo a propria transformacao -- e o cabelo do SSJ1, que no DM PISCA entre o normal e o
		// dourado durante a cena, nao teria pra onde piscar.
		//
		// A aura de LUZ tambem espera: ela e o clarao do fim.
		//
		// ============================ ISTO ERA `if (primeira)` -- SAO TRES DEGRAUS AGORA ============================
		// O dono: *"ate vc ter 50% de maestria de uma forma, ela ainda vai ter um tempo pra se
		// transformar, menor q a primeira cinematica mas ainda assim vai ser lenda"*. Ou seja o caminho
		// de baixo (transformacao direta, sem cena) deixou de ser "tudo o que nao e estreia" e passou a
		// ser so o terceiro degrau -- quem domina a forma.
		//
		// O DEGRAU VEM DO SERVIDOR e a CENA sai do Core: `NoDegrau` e a mesma funcao que o servidor
		// consultaria se precisasse do prazo. Escolher a cena aqui, no cliente, a partir de um numero
		// que o servidor mandou, e o que garante que os dois nunca discordem sobre quanto tempo o corpo
		// fica preso -- porque so existe uma conta, e ela mora no Core.
		// ====================================================================================================
		// (2026-10-19) O `instavel` E O BIT DO SERVIDOR: o Mutante subindo pra uma forma que nao segura ganha a cena vermelha do DM --
		// a MESMA funcao que deu o prazo do corpo preso la (`GameServer.MarcarCena`). Ver `Cinematicas.NoDegrau`.
		if (def != null && cenaNova is { } cena)
		{
			bool souEu = id == GameClient.Instance?.LocalId;
			// O NOME VAI JUNTO: e com ele que quem ASSISTE le "Zx: AINDA MAIS ALEM!" no chat. O
			// balao sobre a cabeca nao precisa dele (o corpo ja esta em maos), a linha do chat sim.
			// (2026-11-16, o pedido 236) E SE ELA E A DA PRIMEIRA VEZ: a cutscene (as faixas e a camera) so abre nela -- ver `Cutscene.Vale`.
			Transformacao.Rodar(_atores, corpo, def, cena, souEu, NomeDe(id), estreia: Jandirus.Core.Forms.Cutscene.Vale(def, degrau));

			// O `** Nome **` E DA ESTREIA. Ele e o carimbo de acontecimento, irmao da musica que toca
			// uma vez na vida do personagem (`ssj1_music_played`); repeti-lo a cada transformacao o
			// esvaziaria. Quem se transforma de novo ja recebe do servidor o `Nome (x2,5)` de sempre.
			// O NOME PELO FUNIL (`Catalogo.NomeDe`) e nao `def.Nome`: o `dominada` que chegou no pacote e
			// o mesmo bit que decide o cabelo `SSjFP` tres linhas abaixo, e um carimbo de chat que
			// dissesse "Super Saiyajin" sobre um corpo com cabelo de Full Power seria a tela e o texto
			// discordando. (Na estreia ele e sempre falso -- maestria zero --, e e justamente por isso
			// que ele tem que passar por aqui: um dia a condicao muda e ninguem vai lembrar desta linha.)
			if (souEu && degrau == Jandirus.Core.Forms.DegrauDeCena.Estreia)
				Chat.Sistema($"** {Jandirus.Core.Forms.Catalogo.NomeDe(def, dominada, GameClient.Instance?.Atributos.Raca)} **");

			// O SOM PROPRIO DA FORMA NA CENA ENCURTADA (o do Ultra Instinto): toca na chegada, junto com o primeiro beat. Na estreia a
			// regra devolve vazio -- la quem fala e o tema.
			if (de != para) TocarSomDaForma(corpo, def, degrau);
			return;
		}

		VestirAFormaSemCena(id, corpo, def);

		if (def == null)
		{
			if (id == GameClient.Instance?.LocalId) Chat.Sistema("voce volta ao normal.");
			return;
		}

		// ============================ TRANSFORMAR E DIRETO SO PRA QUEM DOMINA A FORMA ============================
		// Este caminho era "tudo o que nao e estreia". Hoje ele e o TERCEIRO degrau e so ele:
		// `DegrauDeCena.Nenhuma`, que o servidor manda quando a maestria da forma alvo passou dos 50%
		// (`Cinematicas.MaestriaQueDispensaCena`). Entre a estreia e o dominio ha a cena encurtada, que
		// sai pelo `return` la de cima.
		//
		// O dono, sobre este degrau: *"apartir de 50% de maestria a transformaçao vira instantanea"*.
		// E o que "instantanea" quer dizer e literalmente estas quatro linhas -- o corpo NAO e preso, os
		// raios e o contorno acendem no mesmo quadro em que o pacote chega.
		// ====================================================================================================
		// Ele ja tinha descrito o defeito que este caminho existe pra evitar: *"vc colocou uma animacao
		// ao se transformar que ele parece que diminui de tamanho, mas era pra ser algo direto que
		// simplesmente ativa os raios e o contorno"*. A onda de choque que causava aquilo saiu do jogo
		// inteiro depois disso (ver `Efeito.Onda`, aposentado no Core).
		//
		// O som fica: ele marca o instante sem tomar a tela.
		//
		// ============================ MAS SO QUANDO HOUVE INSTANTE ============================
		// `de == para` e o pacote de ESTADO que o servidor manda pra quem acaba de entrar na zona
		// (`GameServer.MandarEstadoDeForma`): "ele ESTA em SSJ3", e nao "ele acabou de virar SSJ3".
		// Sem esta condicao, chegar num planeta com tres transformados dispararia tres estalos de
		// transformacoes que aconteceram antes de eu por o pe ali -- a mesma mentira da cinematica,
		// so que no ouvido. E ela nao tira o som de ninguem: "de X pra X" nao e uma mudanca que exista.
		// ====================================================================================
		//
		// ============================ E O SOM E O ESTALO DO C ============================
		// O dono, 2026-10-20: *"o som de transformar instantaneamente quando a maestria e acima de 50% deveria ser o mesmo som inicial
		// q faz ao apertar C"*. Era o swoosh do dash (`Trilha.Dash`, a 0,9) -- o rasgo de quem investe, emprestado pra um gesto que nao
		// atravessa distancia nenhuma. Agora e o estalo de comecar a carga, pela MESMA chamada que o C faz (`CargaVisual.Estalar`):
		// arquivo e volume moram num lugar so, e no dia em que o C mudar de som a instantanea muda junto.
		//
		// E QUANDO A FORMA TEM SOM PROPRIO (o do Ultra Instinto, 2026-10-17), ELE TOMA O LUGAR DO ESTALO -- os dois juntos seriam dois
		// instantes no mesmo instante.
		// ==================================================================================
		if (de != para && !TocarSomDaForma(corpo, def, degrau))
		{
			if (InstantaneaComSwooshDeTeste) AudioDirector.EfeitoNoLugar(corpo, Trilha.Dash, 0.9f);
			else CargaVisual.Estalar(corpo);
		}

		// (2026-10-19) ...E O CORPO DA UM BRILHO BRANCO, pelo mesmo `de != para` do som: chegar numa zona onde alguem ja esta
		// transformado nao e ve-lo virar. DEPOIS do `VestirAFormaSemCena` la de cima, e a ordem e o pedido: o branco cobre a forma JA
		// vestida (inclusive as camadas que ela acabou de criar), entao quando ele escoa o personagem ja esta transformado. Ver
		// `World.BrilhoDaInstantanea.cs`.
		if (de != para) BrilharNaInstantanea(corpo);
	}

	/// <summary>
	/// O SOM PROPRIO DA TRANSFORMACAO, quando a forma tem um (`Cinematicas.SomDoDegrau`: hoje o do Ultra Instinto, fora da estreia).
	/// Devolve se tocou -- na instantanea ele toma o lugar do estalo do C.
	/// </summary>
	private static bool TocarSomDaForma(Node2D corpo, Jandirus.Core.Forms.FormaDef def, Jandirus.Core.Forms.DegrauDeCena degrau)
	{
		string nome = Jandirus.Core.Forms.Cinematicas.SomDoDegrau(def, degrau);
		if (nome.Length == 0 || Transformacao.CaminhoDoSom(nome) is not { } caminho) return false;
		AudioDirector.EfeitoNoLugar(corpo, caminho, 0.9f);
		return true;
	}

	/// <summary>
	/// DEFEITO INJETADO (bancada `--diagsomui`): a instantanea volta ao swoosh do dash, o som de antes de 2026-10-20, no lugar do
	/// estalo do C. Lido pela propria linha do conserto, no fim do <see cref="AoMudarForma"/>. Falso em jogo, sempre.
	/// </summary>
	internal static bool InstantaneaComSwooshDeTeste;

	/// <summary>
	/// A FORMA POSTA NO CORPO DIRETO, sem cena nenhuma: cabelo, corpo proprio, contorno e raios no
	/// mesmo quadro. <c>def == null</c> desfaz tudo e devolve o lutador comum.
	///
	/// ============================ EXTRAIDO PORQUE SAO DOIS DONOS, E ERAM DUAS VERDADES ============================
	/// Estas linhas moravam soltas no <see cref="AoMudarForma"/>, e o <see cref="AoVirarOozaru"/> tinha
	/// uma copia parcial delas pra desfazer a fera -- copia com a ORDEM TROCADA, `AcenderFormaNoCorpo`
	/// antes do `CorpoDaForma`. Era inofensivo so porque aquele caminho sempre passava `null` (sem
	/// camada nova pra nascer sem contorno); no dia em que o macaco precisasse aparecer sem cena --
	/// que e exatamente hoje, pra quem entra numa zona onde a fera ja existe -- a copia estaria errada.
	/// ========================================================================================================
	/// </summary>
	private void VestirAFormaSemCena(int id, Node2D corpo, Jandirus.Core.Forms.FormaDef? def)
	{
		// --- o cabelo: o Saiyajin doura ---
		if (corpo.GetNodeOrNull<CharacterVisual>("Visual") is { } vis)
		{
			// O CORPO PROPRIO DA FORMA (a pelagem do SSJ4, o macaco inteiro). Voltar pra base TEM que
			// tira-lo -- senao o jogador volta ao normal peludo e vermelho, pra sempre.
			vis.CorpoDaForma(def);

			// ANTES DO CABELO, e nao e ordem decorativa: e este fato que decide se o Super Saiyajin
			// pede a folha `SSj` ou a `SSjFP` (o Grade 4). Marcado AQUI e nao no chamador porque este
			// e o funil por onde passam os tres caminhos que vestem sem cena -- a troca de forma, o
			// nascimento do boneco e a saida do Oozaru. Ver `CharacterVisual.MarcarFormaDominada`.
			vis.MarcarFormaDominada(_dominouDaZona.Contains(id));

			// E QUEM DIRIGE O CORPO, NO MESMO GESTO E PELO MESMO MOTIVO. Este e o funil por onde nasce
			// o boneco de quem eu ainda nao tinha visto -- entrar numa zona onde alguem ja esta em furia
			// lendaria tem que me mostrar o olho apagado dele no primeiro quadro, e nao so na proxima
			// vez que a posse virar. Ver `CharacterVisual.MarcarSemRedeas`.
			vis.MarcarSemRedeas(_semRedeasDaZona.Contains(id));

			// E DE QUE FUSAO ESTE CORPO E, NO MESMO GESTO E PELO MESMO MOTIVO DOS DOIS DE CIMA: e um fato
			// do CORPO, ele decide o cabelo, e este e o funil por onde passam os tres caminhos que vestem
			// sem cena. Ver `CharacterVisual.MarcarFusao` -- a regra que ele serve e a do SSJ4 vermelho,
			// que desde a correcao do dono vale so pra DANCA (`Fusao.TintaDoCabeloDaFusao`).
			vis.MarcarFusao(FusaoDaZona(id));

			// UMA CHAMADA PRA TRES DECISOES -- qual sprite, se pinta, e o que o rabo faz. Eram duas
			// linhas aqui e duas iguais no `Transformacao.Vestir`, com um comentario em cada uma
			// explicando a ordem entre elas; hoje a ordem mora dentro do metodo e a regra mora no Core
			// (`Catalogo.ModoDoCabelo`). Ver `CharacterVisual.VestirCabeloDaForma`.
			//
			// DEPOIS DO `CorpoDaForma`, e isso continua sendo regra: quem tem corpo proprio (SSJ4,
			// Oozaru) ja traz o proprio rabo, e o `PintarRabo` la dentro pergunta por essa camada pra
			// nao deixar tinta armada num node escondido.
			vis.VestirCabeloDaForma(def);

			// O OVERLAY COLADO NO CORPO (a fagulha do Legendary, o brilho do ki divino). MESMA REGRA
			// DE ORDEM dos dois de cima: ele cria camada nova, e camada nova nasce com todo uniform no
			// padrao -- o contorno la embaixo tem que vir DEPOIS. Ver `CharacterVisual.ColadasDaForma`.
			// (2026-10-19) O DESCONTROLE DO MUTANTE ANTES, pelo motivo do dominio la em cima: este e o funil por onde nasce o boneco de
			// quem eu ainda nao tinha visto, e a aura vermelha dele tem que estar no primeiro quadro.
			vis.MarcarDescontrole(GameClient.Instance?.FrostDescontrolado(id) == true);
			vis.ColadasDaForma(def);
		}

		// O QUE A CENA TERIA ACENDIDO NO FIM DELA, e que aqui acende agora: os RAIOS e a nebulosa.
		AcenderFormaNoCorpo(corpo, def);

		// E O CONTORNO NO MESMO QUADRO, e nao no seguinte. `CorpoDaForma` CRIA uma camada nova (a
		// pelagem do SSJ4) com material proprio, e todo uniform dela nasce no padrao -- contorno zero.
		// O `_Process` do `CharacterVisual` a acertaria no quadro seguinte (ver `AplicarContorno`), mas
		// um quadro com metade do boneco contornada e visivel numa transformacao instantanea, que e
		// justamente quando este caminho roda.
		//
		// QUEM DECIDE SE ACENDE CONTINUA SENDO O KI: esta chamada so RELE o par (forma, sobrecarga).
		AplicarContorno(id);
	}

	/// <summary>
	/// A COR QUE A AURA VAI TER -- a luz em volta do corpo e a folha que a carga desenha.
	/// <c>def == null</c> apaga.
	///
	/// PREPARA, NAO ACENDE (ver `Aura.Preparar`): a aura so nasce da carga de Ki. Transformar
	/// escolhe a cor; quem acende e a tecla C.
	///
	/// Virou metodo porque o Oozaru precisa exatamente disto e de mais nada -- ele nao tem cabelo
	/// nem corpo proprio pra trocar (ver <see cref="AoVirarOozaru"/>). Copiar o bloco criaria duas
	/// verdades sobre a folha da aura, e a segunda envelheceria calada.
	/// </summary>
	private static void PrepararAuraDaForma(Node2D corpo, Jandirus.Core.Forms.FormaDef? def)
	{
		// --- a aura: e o gancho que ficou esperando desde a Etapa 7b ---
		if (corpo.GetNodeOrNull<Aura>("Aura") is { } aura)
		{
			// ============================ A VOLTA ESCREVE O MESMO QUE A IDA ============================
			// Este ramo era so `aura.Apagar()`, e nisso estava a segunda queixa do dono: "a aura da base
			// ainda ta brilhando, e ela sai DOURADA".
			//
			// `Apagar` desliga a luz e o desenho, mas NAO desfaz as duas coisas que a ida escreveu: a
			// FOLHA (`AuraSSjBig`, que e arte ja dourada e nao se tinge -- ver `SpriteDeAura.SemTinta`) e
			// a COR guardada (`_corAcesa`). O node ficava em base carregando a chama do Super Saiyajin,
			// esperando alguem acende-lo -- e ha quem acenda: o `Efeito.AuraBase` da cena do Oozaru
			// precisou escrever `Folha(Base)` na marra justamente porque nao dava pra confiar no que
			// estava guardado ali. Isso deixa de ser necessario.
			//
			// A COR DA BASE E O `Aura.CorDoKiCru` e nao o `Aura` da entrada `base` do catalogo, que
			// e `ffffff`: branco multiplicando a folha colorivel APAGA a arte (defeito ja pago uma vez,
			// ver `Aura.Acender`). (Aquela constante morava na `CargaVisual` com o nome `CorCarga`,
			// de quando a carga tinha cor propria -- hoje ha uma resposta so e ela mora na `Aura`.)
			//
			// APAGAR VEM PRIMEIRO. `Preparar` num node ACESO troca a cor E acende (ver `Aura.Preparar`);
			// na ordem inversa a base piscaria por um quadro antes de sumir.
			if (def == null) aura.Apagar();

			// A FOLHA ANTES DA COR. "Toda forma usa colorablebigaura MENOS o LSSJ" -- e quem
			// decide isso e o Core (`Catalogo.Folha`), pela LINHA da forma, e nao um campo por
			// forma que alguem esqueceria de preencher num degrau novo. `Folha(null)` ja devolve
			// `Base`, entao a volta cai na folha certa sem precisar de um caso proprio.
			aura.Folha(Jandirus.Core.Forms.Catalogo.Folha(def));
			// O TERCEIRO ARGUMENTO E A GUARDA DA LUZ, e este e um dos dois lugares do jogo que sabem
			// a resposta: `def == null` E estar na base. Sem forma o node `Aura` nao acende nem que o
			// Ki passe dos 100% -- na base quem desenha e a `CargaVisual`, e ela nao ilumina.
			// Ver `Aura.Aplicar`.
			//
			// A COR E A FORCA NAO SAO CALCULADAS AQUI: quem as pergunta e o proprio node, que e
			// quem tem a cor PESSOAL deste corpo em maos (ver `Aura.Preparar`). Este chamador
			// passava o par ja resolvido, e o `Transformacao.Vestir` passava o mesmo par -- duas
			// copias da conta que agora teriam que achar, cada uma por si, de quem e a chama.
			aura.Preparar(def, def != null);
		}

		// A CARGA E O SEGUNDO DESENHO DA MESMA COISA. Sem esta linha, carregar transformado desenhava
		// a folha da BASE tingida de amarelo em vez da `AuraSSjBig`.
		//
		// AQUI TAMBEM SE ESCREVIA `carga.FormaAcesa = def != null`, o bit que suprimia a chama da carga
		// enquanto a forma tivesse aura propria. Ele morreu junto com a supressao (ver o topo de
		// `CargaVisual.Pintar`): quem impede as duas chamas hoje e a `Aura.ChamaDaCarga`, que e a mesma
		// linha que acende a luz -- e nao um bit repetido em tres arquivos.
		corpo.GetNodeOrNull<CargaVisual>("Carga")?.Folha(Jandirus.Core.Forms.Catalogo.Folha(def));
	}

	/// <summary>
	/// ============================ O CONTORNO E DO KI, NAO DA FORMA ============================
	/// Regra do dono: "vamos fazer ele so aparece quando o ki passa de 100% na transformaçao, entao
	/// 100% ou menos = sem contorno brilhoso, >100% = contorno brilhoso" -- e a cor continua sendo
	/// a da forma.
	///
	/// Isso muda o que o contorno SIGNIFICA. Antes ele dizia "estou transformado", e ficava aceso o
	/// tempo todo; agora ele diz "estou passando do meu limite", e so aparece quando o Ki esta
	/// comprimido acima do teto. Um Super Saiyajin parado deixa de brilhar -- ele brilha quando se
	/// esforca, que e quando a imagem tem o que dizer.
	///
	/// A COR e guardada na troca de forma e o ACENDER e do canal de sobrecarga (`aura_ki`), o mesmo
	/// que ja acende a aura. Guardar em vez de acender e o que permite ele sair na cor certa no
	/// instante em que o Ki passa, sem a forma precisar avisar de novo -- e o mesmo desenho do
	/// `Aura.Preparar`, que resolveu este exato problema pra a aura.
	/// ================================================================================
	///
	/// ============================ E ISSO VALE PRA QUALQUER CORPO DA ZONA ============================
	/// Este metodo comecava com `if (corpo != _local) return;`, e o corpo alheio era servido por uma
	/// SEGUNDA regra (a forma, com a conta `0,35 + Intensidade * 0,13`) escrita no
	/// `AcenderFormaNoCorpo` e repetida no `Transformacao.Vestir`. Tres escritas, duas verdades: na
	/// minha tela um Super Saiyajin parado apagava; na tela dos OUTROS ele ficava contornado enquanto
	/// a transformacao durasse, foi o que o dono viu ("quem se transforma fica sempre com a outline
	/// mesmo sem ativar a aura"), e por tabela o SSJ1 saia em 0,48 contra 0,87 do SSJ4 -- a mesma
	/// conta que o corpo local ja tinha aposentado.
	///
	/// A justificativa daquela divisao ("o cliente nao sabe o Ki dos OUTROS -- sigilo do scouter")
	/// CADUCOU: ver `_sobrecarregados`. O que continua sendo sigilo e o NUMERO (BP e Ki alheios); o
	/// bit "ele esta acima do proprio limite" e coisa que se ve de longe, e o servidor ja o publica.
	/// ==========================================================================================
	/// </summary>
	private void GuardarContornoDaForma(int id, Jandirus.Core.Forms.FormaDef? def)
	{
		_contornoDaForma[id] = (
			// A COR DO CONTORNO NAO E A DA AURA -- ver `Catalogo.CorDoContorno`. Era `def.Aura` aqui, e
			// era por isso que ajustar a aura de um degrau mexia no brilho de todos: a escada Saiyajin
			// tem sete tons de dourado, e o contorno herdava cada um deles.
			// (2026-11-14, o pedido 234) ...MENOS NO POTENTIAL UNLEASHED, por ordem do dono: ver `CorDoContornoDe`.
			CorDoContornoDe(id, def),
			// ============================ A FORCA E DO FATO, NAO DA FORMA ============================
			// Era `0.35 + Intensidade * 0.13`, herdado de quando o contorno dizia "sou desta forma" --
			// ali fazia sentido um SSJ4 brilhar mais que um SSJ1.
			//
			// Agora ele diz "passei dos 100%", e esse fato e o MESMO em qualquer forma. Com a conta
			// velha o SSJ1 saia em 0,48 contra 0,87 do SSJ4, e o dono viu exatamente isso: contorno no
			// SSJ4, nenhum no SSJ1 -- 0,48 desaparece atras da propria aura, que e grande e clara.
			//
			// A MESMA FORCA PRA TODAS e QUAL forca sao decisoes do dono e moram no CORE
			// (`Catalogo.ForcaDoContorno`), e nao mais num literal aqui. Foi o segundo pedido dele sobre
			// este numero ("um pouco mais fraco") que mudou o lugar: a bancada precisa medir a faixa que
			// o jogador ve, e um literal escondido num metodo privado do `World` obrigaria a bancada a
			// repetir o valor -- que e como se mede um ciclo que o jogo nao tem.
			//
			// E ISTO E O TOPO DO PULSO, e nao o valor desenhado: o contorno respira daqui pra baixo, ate
			// `Catalogo.PisoDoPulsoDoContorno`. Quem faz a respiracao e o
			// `CharacterVisual.ForcaNaFaseDoPulso`, porque quem tem relogio de quadro e o visual -- este
			// lado so responde "quanto", como ja fazia.
			def == null ? 0f : Jandirus.Core.Forms.Catalogo.ForcaDoContorno,
			// A SEGUNDA COR, quando a forma oscila (so o Beast). Nula = contorno parado -- ver
			// `CharacterVisual.AnimarContorno`. Ela e GUARDADA junto com a primeira pelo mesmo motivo
			// que a primeira e guardada: quem acende e o pacote de sobrecarga, e ele nao sabe a forma.
			ContornoAlterna(def));

		AplicarContorno(id);
	}

	/// <summary>
	/// A cor e a forca que o contorno de CADA CORPO DA ZONA tera quando o Ki dele passar dos 100%.
	///
	/// Por id e nao tres campos soltos: eram `_corDoBrilho`/`_forcaDoBrilho`/`_corAlternaDoBrilho`, do
	/// dono da tela e so dele, e era essa singularidade que obrigava o corpo alheio a ter regra
	/// propria. Some com o corpo -- ver `AoSair` e `EsvaziarRemotos`.
	/// </summary>
	private readonly Dictionary<int, (Color Cor, float Forca, Color? Alterna)> _contornoDaForma = [];

	/// <summary>
	/// A OUTRA PONTA do contorno da forma, ou nulo quando ele nao oscila. Mesmo formato do
	/// <see cref="Jandirus.Core.Forms.Catalogo.CorDoRabo"/>: o Core devolve hexa ou nulo, e quem
	/// converte pra <see cref="Color"/> e o cliente. Existe pra os dois chamadores daqui (o
	/// <see cref="GuardarContornoDaForma"/> e a bancada) nao repetirem o mesmo ternario.
	/// </summary>
	private static Color? ContornoAlterna(Jandirus.Core.Forms.FormaDef? def) =>
		Jandirus.Core.Forms.Catalogo.CorDoContornoAlterna(def) is { } hexa ? new Color(hexa) : null;

	/// <summary>
	/// (2026-11-14, o pedido 234) A COR DO CONTORNO DESTE CORPO NESTA FORMA -- a do catalogo (`Catalogo.CorDoContorno`), menos na forma
	/// cujo contorno sai na cor da AURA DO PERSONAGEM (`Catalogo.ContornoNaCorDaAura`: o Potential Unleashed). O dono: *"Faça o contorno
	/// no personagem da forma potential unleashed ser da mesma cor da aura"*.
	///
	/// A MESMA COR DA AURA E A MESMA CONTA: `Aura.CorDaChamaDe(def, pessoal)`, por onde a chama, a luz e as cenas dessa forma ja passam
	/// (a cor individual, mais viva) -- e nao a `CorDaChama` do node, que pode estar com o vermelho do Kaio-ken ou com uma cor emprestada
	/// por uma cena. A cor pessoal sai do node `Aura` do PROPRIO corpo, como em todo leitor dela.
	///
	/// A COR PESSOAL JA ESTA NO NODE QUANDO ISTO RODA: o `VestirCorpoInteiro` a escreve (`DefinirCorPessoal`) antes de guardar o contorno
	/// da forma, e a ficha que chega depois veste o corpo de novo, nessa mesma ordem; o pacote de forma de um corpo que ainda nao nasceu
	/// nem chega aqui (o `AoMudarForma` sai antes). O ramo do catalogo, nesta forma, so serve ao corpo montado sem o node `Aura`.
	/// </summary>
	private Color CorDoContornoDe(int id, Jandirus.Core.Forms.FormaDef? def) =>
		Jandirus.Core.Forms.Catalogo.ContornoNaCorDaAura(def) && Corpo(id)?.GetNodeOrNull<Aura>(CaminhoDaAura) is { } aura
			? Aura.CorDaChamaDe(def, aura.CorPessoal)
			: new Color(Jandirus.Core.Forms.Catalogo.CorDoContorno(def));

	/// <summary>
	/// ACENDE OU APAGA O CONTORNO DE UM CORPO QUALQUER DA ZONA -- a COR vem da forma
	/// (<see cref="_contornoDaForma"/>), o ACENDER vem do Ki (<see cref="_sobrecarregados"/>).
	///
	/// ============================ ESTE E O FUNIL, E ELE E UM SO PRA OS DOIS CORPOS ============================
	/// Era `AplicarBrilhoLocal`, e so olhava pro `_local`. O corpo alheio tinha regra propria em dois
	/// outros arquivos, e por isso um Super Saiyajin remoto ficava contornado o tempo inteiro na sua
	/// tela enquanto o seu proprio so acendia acima dos 100%. Nao ha "o meu caso" aqui: quem pergunta
	/// passa um id, e a resposta sai do mesmo par de tabelas.
	///
	/// SEM ENTRADA NA TABELA O CONTORNO E ZERO, e nao ha `if` dizendo isso: um corpo de quem nunca se
	/// transformou nao tem linha em `_contornoDaForma`, o `default` da tupla e forca 0, e forca 0 nao
	/// desenha nem anima (ver `CharacterVisual.AnimarContorno`). E o mesmo idioma do
	/// `Catalogo.CorDoContorno`, que devolve branco neutro justamente porque quem chama passa forca 0.
	///
	/// NAO PRECISA CORRER ATRAS DE CAMADA NOVA: a pelagem do SSJ4 nasce com material zerado, mas o
	/// `_Process` do `CharacterVisual` reescreve o contorno em TODAS as camadas de silhueta enquanto
	/// ele estiver aceso (ver `EscreverContorno`) -- entao a camada que nascer depois se acerta no
	/// quadro seguinte, e apagado nao ha o que acertar.
	/// =====================================================================================================
	/// </summary>
	private void AplicarContorno(int id)
	{
		if (Corpo(id)?.GetNodeOrNull<CharacterVisual>("Visual") is not { } vis) return;
		(Color cor, float forca, Color? alterna) = _contornoDaForma.TryGetValue(id, out var g)
			? g : (Colors.White, 0f, (Color?)null);
		vis.AuraDaForma(cor, _sobrecarregados.Contains(id) ? forca : 0f, alterna);
	}

	/// <summary>
	/// O QUE SE VE DE LONGE FORA DA AURA: os RAIOZINHOS e a NEBULOSA.
	///
	/// ============================ O CONTORNO SAIU DAQUI ============================
	/// Ele morava neste metodo, so pro corpo REMOTO e pela FORMA:
	///
	///   corpo REMOTO -> contorno pela FORMA (aceso enquanto a transformacao durar)
	///   corpo LOCAL  -> contorno pelo KI (so acima dos 100%)
	///
	/// Duas verdades sobre o mesmo pixel, e a errada era a que os OUTROS viam. Hoje ha uma
	/// (<see cref="AplicarContorno"/>) e ela vale pros dois corpos -- a divida que justificava a
	/// divisao (*"o cliente nao sabe o Ki dos OUTROS"*) caducou; ver `_sobrecarregados`.
	///
	/// OS RAIOS SAO DOS DOIS, e ja eram: eles sao da FORMA e nao do Ki. Este metodo continua existindo
	/// exatamente por isso -- ha coisa que a forma acende sozinha, e ha coisa que so o Ki acende. O
	/// buraco que fechou quando o contorno saiu da guarda `corpo != _local` foi o corpo LOCAL nunca
	/// receber `RaiosDaForma.Definir`: os raios do dono so eram acesos pela cinematica
	/// (`Transformacao.Assumir`) e NUNCA apagados -- voltar pra base deixava o jogador crepitando
	/// dourado na forma base pra sempre. Era a metade audivel do "a aura da base ainda ta brilhando".
	/// ================================================================================================
	///
	/// CHAMADO SO QUANDO NAO HA CENA. Havendo cinematica, quem acende isto e o `Transformacao.Vestir`,
	/// degrau a degrau.
	/// </summary>
	private void AcenderFormaNoCorpo(Node2D corpo, Jandirus.Core.Forms.FormaDef? def)
	{
		// --- os RAIOZINHOS: o VOLUME e da forma (`FormaDef.Raios`), a COR e da `CorDosRaios` ---
		// Era `def.Aura` nos dois, e por isso a faisca do SSJ2 e do SSJ3 saia dourada.
		//
		// `Raios > 0` E NAO `def != null`: e o mesmo teste que o `Transformacao.Assumir` faz, e sem ele
		// o SSJ1 e o SSJ4 (que tem `Raios = 0`) ligavam o node pra emitir zero raio -- um `_Process`
		// e um sorteio por quadro, por corpo, pra nao desenhar nada.
		if (corpo.GetNodeOrNull<RaiosDaForma>("Raios") is { } raios)
			raios.Definir(def is { Raios: > 0 },
						  new Color(Jandirus.Core.Forms.Catalogo.CorDosRaios(def)), def?.Raios ?? 0);

		// --- A NEBULOSA: quem responde e o Core (`PaletaDaNebulosa`), derivado da forma ---
		// Ela e dos DOIS corpos, como a faisca e ao contrario do contorno: a nuvem e da FORMA e nao
		// do Ki -- ver o cabecalho deste metodo.
		//
		// A PALETA VEM NA MESMA CHAMADA (nulo = apagar): sao duas hoje -- a indigo do Ultra Instinto e a
		// roxa do `ultra_ego` --, e a cor e o unico ponto em que as duas diferem.
		if (corpo.GetNodeOrNull<NebulosaDaForma>("Nebulosa") is { } nebulosa)
			nebulosa.Definir(Jandirus.Core.Forms.Catalogo.PaletaDaNebulosa(def));
	}

	/// <summary>
	/// ALGUEM VIROU (OU DEIXOU DE SER) OOZARU. Irmao do <see cref="AoMudarForma"/>, e pelo mesmo
	/// motivo dele: ver o adversario virar um macaco de dez metros na sua frente e do mundo, nao
	/// ficha pessoal -- por isso vale pra qualquer id da zona e resolve o corpo pelo mesmo
	/// <c>Corpo(id)</c>.
	///
	/// ============================ A CENA DELE E PROPRIA, E POR ISSO ELA E BUSCADA POR ID ============================
	/// `Cinematicas.Para` desvia a LINHA inteira do Oozaru pra cena certa (ver la), e este ponto usa
	/// `Cinematicas.Oozaru` direto porque o estado nao viaja em `S2C.Forma`: nao ha `FormaDef`
	/// chegando pelo fio, so o enum <see cref="Jandirus.Core.Forms.FormaOozaru"/>.
	///
	/// (Historico que explica o cuidado: aquela funcao TINHA fallback por `Ordem` e nunca devolvia
	/// null -- e as ordens do Oozaru colidem com as da escada, 10 = SSJ1 e 20 = SSJ2. Chamar `Para`
	/// aqui poria um macaco de dez metros assistindo, parado, a cinematica de Super Saiyajin. O
	/// fallback foi DELETADO desde entao: hoje `Para` desvia a linha e devolve `null` de proposito
	/// quando nao ha cena, e a bancada acusa o null. O desvio pela linha continua sendo o que protege
	/// este ponto, mas o motivo de nao chamar `Para` aqui virou o outro: nao ha `FormaDef` no fio.)
	/// ==========================================================================================
	///
	/// A CENA TOCA TODA VEZ QUE A FERA NASCE, e nao so na estreia -- ver o comentario de
	/// `Cinematicas.Oozaru`. So o texto no chat e da estreia.
	///
	/// "TODA VEZ QUE ELA NASCE" e nao "todo pacote": desde a sincronia de entrada de zona existe um
	/// pacote que descreve uma fera que nasceu ANTES de eu chegar, e esse vem com
	/// <see cref="Jandirus.Core.Forms.DegrauDeCena.Nenhuma"/>. Ver o bloco da bifurcacao la embaixo.
	/// </summary>
	/// <remarks>
	/// `internal` pelo mesmo motivo do <see cref="AoMudarForma"/>: e por AQUI que se prova que o
	/// macaco NAO segue os tres degraus de maestria. A prova nao e um `if` que se le -- e chamar este
	/// metodo com `primeira: false` (que em qualquer outra forma daria a cena encurtada) e conferir
	/// que a cena que nasce e a CHEIA. Ver `RoboDeForma.AFeraForaDosDegraus`.
	/// </remarks>
	internal void AoVirarOozaru(int id, Jandirus.Core.Forms.FormaOozaru forma, bool primeira,
								Jandirus.Core.Forms.DegrauDeCena degrau)
	{
		_feraDaZona[id] = forma;   // antes do corpo nulo, pelo mesmo motivo do `AoMudarForma`

		Node2D? corpo = Corpo(id);
		if (corpo == null) return;

		// O ESTADO VIRA ENTRADA DE CATALOGO, e nao um `switch` de cores aqui. As duas linhas ja
		// existiam em `Formas.cs` (`oozaru`, castanho; `oozaru_dourado`, dourado com 2 raios) e
		// nada as lia -- campo escrito e nunca lido e exatamente o que este projeto nao deixa ficar.
		Jandirus.Core.Forms.FormaDef? def = forma switch
		{
			Jandirus.Core.Forms.FormaOozaru.Regular => Jandirus.Core.Forms.Catalogo.Def("oozaru"),
			Jandirus.Core.Forms.FormaOozaru.Dourado => Jandirus.Core.Forms.Catalogo.Def("oozaru_dourado"),
			_ => null,
		};

		// ============================ DEIXAR DE SER O MACACO ============================
		// Este bloco nao existia, e a falta dele ficou coberta enquanto o macaco nao tinha corpo:
		// sem `FormaDef.Corpo` nao havia camada pra tirar. Agora ha, e sair sem desfaze-la deixaria o
		// jogador de bicho pra sempre.
		//
		// O CABELO TAMBEM VOLTA. O `oozaru_dourado` tem `SufixoDoCabelo = "SSj"` e o `Assumir` da
		// cena o aplica -- num corpo de criatura ele fica escondido e ninguem ve, mas ele CONTINUA
		// trocado por baixo. Sem esta linha, o instante em que o macaco desfaz devolveria um
		// lutador em forma base com o penteado de Super Saiyajin.
		//
		// E o `S2C.Forma` do SSJ4 chega LOGO DEPOIS deste pacote (canal confiavel e ordenado, ver
		// `GameServer.DesfazerOozaru`), reacendendo por cima o que for dele.
		if (def == null)
		{
			PrepararAuraDaForma(corpo, null);
			GuardarContornoDaForma(id, null);
			VestirAFormaSemCena(id, corpo, null);
			return;
		}

		// A COR E A FOLHA DA FORMA sao escolhidas AGORA, antes da cena -- e a mesma regra do
		// `AoMudarForma`: o beat `Assumir` acende, e ele precisa achar a cor ja guardada. O que NAO
		// vem antes e o `AcenderFormaNoCorpo`: contorno remoto e raios sao o fim da cena, nao o comeco
		// dela (o macaco estrearia ja brilhando, assistindo a propria transformacao).
		//
		// O CACHE DO CONTORNO LOCAL VEM JUNTO, e pelo mesmo motivo do `AoMudarForma`: guardar nao e
		// acender (quem acende e a sobrecarga de Ki), e sem esta linha o dono entraria no macaco
		// carregando a cor da forma anterior -- o mesmo defeito, na segunda das duas portas.
		PrepararAuraDaForma(corpo, def);
		GuardarContornoDaForma(id, def);

		// ============================ A FERA QUE JA ESTAVA LA NAO SE TRANSFORMA DE NOVO ============================
		// `NoDegrau` no lugar do `Cinematicas.Oozaru` cravado: e o MESMO funil do `AoMudarForma`, e ele
		// devolve exatamente a cena do macaco (`Para` desvia pela LINHA -- ver `Cinematicas.Para`).
		// A diferenca e o unico caso em que ele devolve nulo aqui: `DegrauDeCena.Nenhuma`, que o servidor
		// so manda pra quem acaba de ENTRAR na zona.
		//
		// Sem esta bifurcacao, consertar "quem chega nao ve quem ja e macaco" teria criado algo pior:
		// quem chega ficaria PRESO assistindo uma transformacao de dez metros que aconteceu antes de ele
		// existir naquele planeta. A cena do Oozaru dura o roteiro inteiro e o corpo nao anda durante ela.
		//
		// O CHAT SEGUE O MESMO DESTINO. `** Oozaru **` e carimbo de acontecimento; ele exige `primeira`
		// (que a sincronia manda `false`) E a cena. Ver `Protocol.S2C.Oozaru`.
		// ======================================================================================================
		if (Jandirus.Core.Forms.Cinematicas.NoDegrau(def, degrau) is not { } cena)
		{
			VestirAFormaSemCena(id, corpo, def);
			return;
		}

		Transformacao.Rodar(_atores, corpo, def, cena, id == GameClient.Instance?.LocalId, NomeDe(id));

		// PELO FUNIL TAMBEM, com `dominada: false` -- e o `false` aqui e um FATO e nao um chute: o
		// `S2C.Oozaru` e outro pacote e nao carrega o bit, e nao precisa, porque o unico nome que anda
		// com maestria e o do `ssj1` (ver `Catalogo.DominouOSuperSaiyajin`) e nenhuma forma da fera e
		// ele. Passar pelo funil e o que garante que, no dia em que uma segunda forma ganhar nome
		// derivado, o compilador traga alguem ate esta linha em vez de ela mentir calada.
		if (primeira && id == GameClient.Instance?.LocalId)
			Chat.Sistema($"** {Jandirus.Core.Forms.Catalogo.NomeDe(def, dominada: false)} **");
	}

	/// <summary>
	/// A FURIA DE ALGUEM IRROMPEU -- toca a cena de 5,0 s do `AngerCinematic()` (`Murder.dm:136`) por
	/// cima do corpo dele, sem mexer em forma nenhuma.
	///
	/// ============================ TRES LINHAS, E ELAS SAO TRES DECISOES ============================
	///   * `Corpo(id) == null` -> nao ha o que enfeitar. E o mesmo corte do <see cref="AoMudarForma"/>,
	///     e no espaco ele e o que faz o alcance valer sozinho (quem esta a setores de distancia nao
	///     tem o corpo desenhado);
	///   * a cena vai com `forma: null` -- **e este e o ponto**. A furia nao veste ninguem, e o
	///     `Transformacao` sabe o que fazer com o nulo (ver o campo `_forma` la). Passar a `base` do
	///     catalogo, que era a saida obvia, faria a virada da cena DESPIR quem estivesse transformado;
	///   * o nome vai junto pela mesma razao das outras cenas: e com ele que quem assiste le a linha do
	///     chat.
	///
	/// NAO HA GUARDA DE REPETICAO AQUI, e nao ha porque nao pode haver duas verdades sobre isso: a
	/// recarga de 60 s (`rageCinematicCD`, `Murder.dm:139-140`) e do SERVIDOR, e o pacote so sai depois
	/// dela. Uma segunda contagem no cliente ficaria fora de sincronia no primeiro relog e o sintoma
	/// seria uma cena que "as vezes nao toca".
	/// ==========================================================================================
	/// </summary>
	private void AoIrromperFuria(int id)
	{
		if (Corpo(id) is not { } corpo) return;
		Transformacao.Rodar(_atores, corpo, forma: null, Jandirus.Core.Forms.Cinematicas.Furia,
							id == GameClient.Instance?.LocalId, NomeDe(id));
	}

	// (2026-12-16, o pedido 403) A estreia enquadra quem evolui. Quem esta por perto ve a mesma cena sem perder a camera.
	private void AoMudarCenaDoDemon(int id, bool cancelada)
	{
		if (Corpo(id) is not { } corpo) return;
		if (cancelada)
		{
			foreach (Node n in _atores.GetChildren())
				if (n is Transformacao cena && cena.AlvoDaCena == corpo) cena.InterromperEvolucaoDoDemon();
			return;
		}
		Transformacao.Rodar(_atores, corpo, forma: null, Jandirus.Core.Forms.Cinematicas.EvolucaoDoDemon,
							id == GameClient.Instance?.LocalId, NomeDe(id), estreia: true);
	}

	/// <summary>
	/// UMA CENA DO BIO-ANDROIDE COMECOU EM ALGUEM -- as tres do `DNALabs.dm` que este port nao tinha.
	///
	/// ============================ DUAS SAIDAS, E A DIVISAO E DO ORIGINAL ============================
	/// A evolucao de degrau e o SSJ2 pela morte sao CENAS de verdade (28,0 s e 8,0 s de roteiro), e
	/// vao pelo mesmo tocador que todas as outras -- com `forma: null`, como a furia, porque um
	/// `bio_stage` nao e uma entrada do catalogo de formas. (O SSJ2 tem forma, mas ela ja chegou pelo
	/// `S2C.Forma` com `semCena` um instante antes: aqui so falta a cinematica que a acompanha, e no
	/// DM ela e a curta do bio e nao a do Super Saiyajin 2 -- `DNALabs.dm:697`.)
	///
	/// O ROMPIMENTO DA LARVA NAO E CENA, e por isso ele nao passa pelo tocador: no DM sao duas linhas
	/// (`flick('flashtrans.dmi', src)` + `powerup.wav`, `DNALabs.dm:509-510`) e a folha mede 6 quadros
	/// a 10 fps. Ver `Cinematicas.CenaBio.Rompimento`, que explica por que inventar uma cena de 0,6 s
	/// pra ele seria pior que nao ter nenhuma.
	/// ============================================================================================
	/// </summary>
	/// <summary>
	/// (v0.3.0) UM CHEFE DE SAGA CHEGOU -- a cena vai pra tela de quem estiver no mundo, em QUALQUER planeta (o chefe nem
	/// precisa estar nesta zona: o retrato vem no pacote). Uma chegada nova tira a anterior da tela. Ver `CenaDaChegada`.
	/// </summary>
	private void AoChegarOChefe(GameClient.ChegadaDeChefe chegada)
	{
		if (CenaDaChegada.NaTelaDeTeste is { } velha && IsInstanceValid(velha)) velha.QueueFree();
		AddChild(new CenaDaChegada { Name = "CenaDaChegada", Chegada = chegada, Catalogo = _visual });
	}

	/// <summary>
	/// (v0.3.0) A CENA DE UM DEGRAU DE CHEFE DE SAGA -- o Freeza que troca de corpo, o Cell que evolui. Irma da
	/// <see cref="AoComecarCenaDoBio"/>: a cena e do Core (`Cinematicas.DoChefe`), sem forma, e o corpo novo que chega no meio
	/// dela espera a virada (`_pendentes`).
	/// </summary>
	private void AoComecarCenaDoChefe(int id, Jandirus.Core.Forms.Cinematicas.CenaDeChefe qual)
	{
		if (Corpo(id) is not { } corpo || Jandirus.Core.Forms.Cinematicas.DoChefe(qual) is not { } cena) return;
		Transformacao.Rodar(_atores, corpo, forma: null, cena, id == GameClient.Instance?.LocalId, NomeDe(id));
	}

	/// <summary>
	/// (2026-10-16) UM DEGRAU DA SAGA DO CORRUPTED MAJIN -- irma da <see cref="AoComecarCenaDoChefe"/>: a cena e do Core
	/// (`Cinematicas.DoMajin`), sem forma, e o corpo novo que chega no meio dela espera a virada (`_pendentes`). A metamorfose
	/// (`Efeito.Passagem`) toca a folha do corpo VELHO -- que e o que continua vestido ate la.
	/// </summary>
	private void AoComecarCenaDoMajin(int id, Jandirus.Core.Forms.Cinematicas.CenaMajin qual)
	{
		if (Corpo(id) is not { } corpo || Jandirus.Core.Forms.Cinematicas.DoMajin(qual) is not { } cena) return;
		Transformacao.Rodar(_atores, corpo, forma: null, cena, id == GameClient.Instance?.LocalId, NomeDe(id));
	}

	/// <summary>
	/// (2026-10-16) A TELA DA LOUCURA do Corrupted Majin -- nasce no primeiro pacote de quem TEM a barra (quem nunca destravou a
	/// Forma Pura nao paga o node), e fica ate o mundo sair. Ver `LoucuraNaTela`.
	/// </summary>
	private LoucuraNaTela? _loucura;

	/// <inheritdoc cref="_loucura"/>
	private void AoMudarALoucura(byte sanidade, bool insano)
	{
		if (_loucura == null || !IsInstanceValid(_loucura))
		{
			if (sanidade == LoucuraNaTela.SemBarra) return;
			_loucura = new LoucuraNaTela { Name = "LoucuraNaTela" };
			AddChild(_loucura);
		}
		_loucura.Mostrar(sanidade, insano);
	}

	/// <summary>(2026-10-27) A visao turva e o desmaio pela cabeca do meu corpo (o pedido 119). Ver `CabecaNaTela`.</summary>
	private CabecaNaTela? _cabeca;

	/// <summary>A cabeca na tela, ou nula. So o robo de fotos (`--diagcabeca`).</summary>
	internal CabecaNaTela? CabecaDeTeste => _cabeca != null && IsInstanceValid(_cabeca) ? _cabeca : null;

	/// <summary>O z do corpo do jogador agora (o desmaio pela cabeca o sobe acima do veu). So o robo de fotos (`--diagcabeca`).</summary>
	internal int ZDoCorpoLocalDeTeste => _local != null && IsInstanceValid(_local) ? _local.ZIndex : 0;

	/// <summary>A tela da loucura, ou nula. So bancada e o robo de fotos (`--diagsagamajin`).</summary>
	internal LoucuraNaTela? LoucuraDeTeste => _loucura != null && IsInstanceValid(_loucura) ? _loucura : null;

	/// <summary>(v0.3.0) A cena em curso no corpo deste id, ou nula. So bancada (`--diagv030`, CS).</summary>
	internal Transformacao? CenaEmCursoDeTeste(int id) => CenaEmCurso(id);

	private void AoComecarCenaDoBio(int id, Jandirus.Core.Forms.Cinematicas.CenaBio qual)
	{
		if (Corpo(id) is not { } corpo) return;

		if (Jandirus.Core.Forms.Cinematicas.DoBio(qual) is { } cena)
		{
			Transformacao.Rodar(_atores, corpo, forma: null, cena,
								id == GameClient.Instance?.LocalId, NomeDe(id));
			return;
		}

		if (qual == Jandirus.Core.Forms.Cinematicas.CenaBio.Rompimento) RomperACarapaca(corpo);
	}

	/// <summary>
	/// A CINEMATICA DA FUSAO -- **uma cena, dois corpos**. Ver `Protocol.S2C.CenaDeFusao`.
	///
	/// ============================ A CENA NASCE NO CORPO DE QUEM CONVIDOU ============================
	/// E nao no do passageiro, e nao "no meio dos dois": e ali que a fusao vai nascer (quem convidou e
	/// quem controla -- regra do dono), e e o corpo que continua na tela depois da virada. Tudo o que a
	/// cena faz uma vez -- o tremor, o anel, a cratera, o clarao, o branco -- acontece nele.
	///
	/// O SEGUNDO CORPO ENTRA POR UM CAMINHO SO: a luz que o pedido manda por cima dos dois. Ver
	/// `Transformacao._alvoIrmao`, que explica por que nao sao duas cenas.
	///
	/// ============================ E O PASSAGEIRO PODE NAO ESTAR NA TELA ============================
	/// `Corpo(passageiro)` nulo nao cancela nada -- e o caso de quem esta com o boneco ainda por nascer
	/// (o snapshot chega por outro canal) ou fora da vista. A cena roda com UMA luz em vez de duas, que
	/// e degradacao e nao defeito. Cancelar a cena por causa da segunda luz seria deixar a fusao
	/// acontecer sem cinematica nenhuma -- e o servidor vai fundir de todo jeito, porque quem funde
	/// e ele.
	///
	/// **O `souEu` E DOS DOIS**, e essa e a unica coisa deste metodo que nao e obvia: a cena escreve
	/// "Você: ..." no chat de quem ela e, e ela e dos dois. Sem isto, o passageiro -- que esta
	/// igualmente preso, olhando pra propria fusao acontecer -- leria a narracao em terceira pessoa
	/// sobre um corpo que tambem e o dele.
	/// ==========================================================================================
	/// </summary>
	private void AoComecarCenaDeFusao(int dono, int passageiro)
	{
		if (Corpo(dono) is not { } corpo) return;

		int eu = GameClient.Instance?.LocalId ?? 0;
		Transformacao.Rodar(_atores, corpo, forma: null, Jandirus.Core.Forms.Cinematicas.Fusao,
							souEu: eu == dono || eu == passageiro, NomeDe(dono),
							irmao: Corpo(passageiro));
	}

	/// <summary>
	/// O CLARAO COM QUE A CARAPACA LARVAL SE ROMPE -- `flick('flashtrans.dmi', src)` +
	/// `emit_Sound('powerup.wav')` (`dnl_larva_mature()`, `DNALabs.dm:509-510`).
	///
	/// ============================ O `flick` DO BYOND E ISTO, E MAIS NADA ============================
	/// Ele desenha um icone POR CIMA do objeto pela duracao da animacao e devolve o icone original
	/// sozinho. Aqui e a MESMA camada de silhueta que as cinematicas do bio acendem
	/// (<see cref="CharacterVisual.SilhuetaDeCena"/>) -- so que com o relogio da propria folha, e nao
	/// de um roteiro.
	///
	/// O PRAZO SAI DA ARTE E NAO DE UM NUMERO ESCRITO: 6 quadros a 10 fps. Cravar `0.6` aqui seria uma
	/// segunda verdade sobre a folha, e ela envelheceria calada no dia em que alguem reconvertesse o
	/// `.dmi` com outro delay -- o sintoma seria a silhueta sumindo antes do fim (ou sobrando na tela).
	///
	/// E O CORPO NAO FICA PRESO, que e o original: `dnl_larva_mature` nao escreve `move = 0` em lugar
	/// nenhum. Por isso ele nao passa pelo `Transformacao`, que existe justamente pra prender.
	/// ==========================================================================================
	/// </summary>
	private void RomperACarapaca(Node2D corpo)
	{
		if (corpo.GetNodeOrNull<CharacterVisual>("Visual") is not { } vis) return;
		if (SilhuetasDeCena.CaminhoDa(Jandirus.Core.Forms.FolhaDeSilhueta.Rompimento)
				is not { } folha) return;

		var frames = FolhasPresas.Carregar(folha);
		if (frames == null) { GD.PushWarning($"[cena] o clarao da larva nao carregou: {folha}"); return; }

		vis.SilhuetaDeCena(folha);
		AudioDirector.EfeitoNoLugar(corpo, Trilha.PowerUp, 1.0f);

		// O NOME DA ANIMACAO NAO IMPORTA PRO PRAZO -- as quatro direcoes da folha tem os mesmos 6
		// quadros na mesma velocidade (e a `meditate` tambem). Perguntar a primeira e o mesmo que
		// perguntar a que o `Escolher` vai vestir, sem ter que adivinhar a direcao daqui.
		StringName qualquer = frames.GetAnimationNames() is { Length: > 0 } nomes ? nomes[0] : "";
		double prazo = qualquer.ToString().Length > 0 && frames.GetAnimationSpeed(qualquer) > 0
			? frames.GetFrameCount(qualquer) / frames.GetAnimationSpeed(qualquer)
			: 0.6;

		// ============================ E QUEM APAGA CONFERE QUE A CAMADA AINDA E A DELE ============================
		// Um `SceneTreeTimer` sobrevive ao boneco: entre o clarao e o fim dele o jogador pode ter
		// entrado numa evolucao (o degrau seguinte), e apagar a silhueta na marra tiraria a `bioto2`
		// do meio de uma cena de 28 s. A pergunta e pelo CAMINHO, que a propria camada guarda.
		SceneTreeTimer t = GetTree().CreateTimer(prazo);
		t.Timeout += () =>
		{
			if (!IsInstanceValid(vis)) return;
			if (vis.SilhuetaDeCenaDeTeste == folha) vis.SilhuetaDeCena(null);
		};
	}

	// O `Degrau(Forma)` QUE MORAVA AQUI FOI DELETADO. Ele era um switch de cinco casos que dizia o
	// quao exagerada e a cinematica, e era o quarto lugar que uma forma nova precisava tocar -- a
	// consequencia de esquecer era sutil e feia: o SSJ4 estreava com o tranco de um SSJ1. Agora o
	// numero e `FormaDef.Intensidade`, campo da propria entrada do catalogo.

	// =====================================================================
	// ALVO
	// =====================================================================
	/// <summary>
	/// Poe na cena os planetas que o servidor mandou. Chamado quando a CHUNK muda -- andar
	/// dentro da mesma chunk nao muda o que ha em volta.
	/// </summary>
	/// <summary>
	/// PLANTA AS CONSTRUCOES da zona. Refaz a lista inteira em vez de casar id por id: sao
	/// dezenas, nao milhares, e o pacote so chega quando algo muda -- nunca por tick.
	///
	/// VAO DENTRO DE `_atores`, junto dos corpos, e nao numa camada propria: se ficassem numa
	/// camada separada, o Y-sort nao teria como intercalar personagem e bancada, e o jogador
	/// passaria sempre na frente ou sempre atras.
	/// </summary>
	private void DesenharObras()
	{
		foreach (Node n in _atores.GetChildren())
			if (n is ObraDesenhada) n.QueueFree();
		_obrasNaCena.Clear();
		if (GameClient.Instance is not { } cli) return;

		// AS CONSTRUCOES SAO PAREDE, e a lista e refeita inteira -- entao a camada de bloqueio
		// tambem. Sem o `LimparObras`, uma bancada derrubada continuaria barrando o caminho, e o
		// jogador levaria correcao de movimento num lugar onde nao ha nada desenhado.
		_colisao?.LimparObras();

		foreach (GameClient.ObraInfo o in cli.Obras)
		{
			// A ANCORA E A BASE DA CELULA que o servidor bloqueia. Desenhar no ponto solto onde o
			// jogador estava poria o desenho e a parede em lugares diferentes.
			(int cx, int cy) = Jandirus.Core.Tech.CatalogoDeObras.Celula(o.Pos.X, o.Pos.Y);
			const int t = ZoneCollision.TileSize;

			var obra = new ObraDesenhada
			{
				Name = "Obra" + o.Id,
				Id = o.Id,
				Position = new Vector2(cx * t, (cy + 1) * t),
				Tipo = o.Tipo,
				Dono = o.Dono,
				Aparafusada = o.Aparafusada,
				Lab = o.Lab,
				Arte = o.Arte,
				Estado = o.Estado,
				Pixel = o.Pixel,
			};
			_atores.AddChild(obra);
			_obrasNaCena.Add(obra);

			// QUEM DIZ QUE BLOQUEIA E O SERVIDOR, no proprio pacote. O cliente NAO pergunta ao
			// catalogo local: aquele so tem o que ELE pode comprar, e a bancada de outra pessoa tem
			// que barrar do mesmo jeito.
			if (o.Densa) _colisao?.Bloquear(cx, cy);
		}
	}

	/// <summary>
	/// PLANTA AS ESFERAS DO DRAGAO da zona -- as estatuas, as sete no chao e o dragao invocado.
	///
	/// Mesmo desenho da <see cref="DesenharObras"/>: refaz a lista inteira, ancora na BASE da celula,
	/// e entra em `_atores` pra o Y-sort intercalar corpo e esfera. O que ela **nao** faz e bloquear:
	/// esfera nao e parede (`density = 0` no `obj/DB`, `Dragonballs.dm:158`) -- passa-se por cima
	/// dela, que e como se cata uma do chao.
	/// </summary>
	private void DesenharEsferas()
	{
		foreach (Node n in _atores.GetChildren())
			if (n is EsferaDesenhada) n.QueueFree();
		if (GameClient.Instance is not { } cli) return;

		foreach (GameClient.EsferaInfo o in cli.Esferas)
		{
			(int cx, int cy) = Jandirus.Core.Tech.CatalogoDeObras.Celula(o.Pos.X, o.Pos.Y);
			const int t = ZoneCollision.TileSize;

			_atores.AddChild(new EsferaDesenhada
			{
				// O ID JA VEM UNICO DO SERVIDOR (`set*10 + n`): estatua, esferas e dragao de um mesmo
				// set nao colidem, e dois sets nao colidem entre si. Ver `GameServer.MandarEsferas`.
				Name = "Esfera" + o.Id,
				Position = new Vector2(cx * t, (cy + 1) * t),
				Tipo = o.Tipo,
				Numero = o.Numero,
				Folha = o.Folha,
				Inerte = o.Inerte,
			});
		}

		// O CHAO DA ZONA VAI JUNTO, e nao e economia de chamada: as cinco linhas que replantam as esferas quando a
		// zona monta (uma por ramo de zona, em `AoMudarZona`) sao exatamente os cinco lugares em que o que esta
		// largado tambem precisa voltar pra tela -- o pacote dele chega antes de o chao da zona existir. Pendurado
		// aqui, um sexto ramo de zona que nasca amanha herda os dois de graca.
		DesenharOChao();
	}

	/// <summary>
	/// PLANTA O QUE ESTA LARGADO NO CHAO da zona -- itens, zeni e recursos (dono, 2026-10-13). Mesmo desenho da
	/// <see cref="DesenharEsferas"/>: refaz a lista inteira, ancora na BASE da celula e entra em `_atores` pro
	/// Y-sort intercalar corpo e coisa. Nao bloqueia: passa-se por cima, que e como se pega.
	/// </summary>
	private void DesenharOChao()
	{
		// (2026-10-15) FORA DA ARVORE JA, e nao so na fila de liberar: o desenho novo de cada coisa tem o MESMO nome do velho
		// ("Largado" + id), e com o velho ainda pendurado o motor renomeava o novo -- a busca pelo nome achava o que ia morrer.
		foreach (Node n in _atores.GetChildren())
			if (n is LargadoDesenhado)
			{
				_atores.RemoveChild(n);
				n.QueueFree();
			}
		if (GameClient.Instance is not { } cli) return;

		const int t = ZoneCollision.TileSize;
		foreach (GameClient.LargadoInfo l in cli.Largados)
		{
			(int cx, int cy) = Jandirus.Core.Tech.CatalogoDeObras.Celula(l.Pos.X, l.Pos.Y);
			_atores.AddChild(new LargadoDesenhado
			{
				Name = "Largado" + l.Id,
				Position = new Vector2(cx * t, (cy + 1) * t),
				Id = l.Id,
				Tipo = l.Tipo,
				Item = l.Item,
				Quantidade = l.Quantidade,
				Arte = l.Arte,
			});
		}
	}

	/// <summary>As coisas largadas que estao DESENHADAS agora: (id, tem arte). Pra bancada.</summary>
	internal List<(int Id, bool ComArte)> LargadosDesenhadosDeTeste()
	{
		var saida = new List<(int, bool)>();
		foreach (Node n in _atores.GetChildren())
			if (n is LargadoDesenhado l && !l.IsQueuedForDeletion()) saida.Add((l.Id, l.ComArte));
		return saida;
	}

	private void DesenharPlanetas()
	{
		foreach (Node n in _orbes.GetChildren()) n.QueueFree();
		if (GameClient.Instance is not { } cli) return;
		if (!Jandirus.Core.World.Espaco.EhEspaco(cli.Zone)) return;

		_ceu.Seed = cli.SeedDoUniverso;
		foreach (GameClient.PlanetaInfo p in cli.Planetas)
		{
			// ============================ "O PLANETA SOME" ERA FALSO, E ESTA E A METADE QUE FALTAVA ============================
			// O dono pediu *"e assim o planeta some"*, e ate aqui ele NAO sumia: `MandarVizinhanca`
			// serializa `Espaco.PorPerto` sem nenhum filtro de morto e este laco desenhava tudo o que
			// chegava, entao o disco de um mundo destruido continuava no ceu -- com rotulo, com nome, e
			// so recusando pouso. `PlanetaMorto` existia no servidor havia meses e o desenho nunca o
			// consultou: a regra ligada num chamador e esquecida no outro.
			//
			// **O FILTRO MORA AQUI E NAO NO PACOTE**, e de proposito: o `S2C.Vizinhanca` responde "que
			// corpos existem perto de voce", que continua sendo verdade -- o cadaver de um planeta e
			// onde o admin vai pra restaura-lo (`AdminRestaurarPlaneta` usa `Espaco.PlanetaSob`), e
			// tirar o corpo do pacote quebraria isso pra consertar um desenho.
			//
			// A JANELA DO ESTOURO E A EXCECAO: um planeta que acabou de morrer continua desenhado por
			// `SegundosDoEstouro`, porque e o `PlanetaDesenhado` que toca a mega explosao e ele precisa
			// existir pra isso. Ele se mata sozinho quando acaba (ver o `_Process` de la).
			// =============================================================================================================
			var chave = Jandirus.Core.World.ChaveDePlaneta.De(new Jandirus.Core.World.PlanetaNoEspaco
			{
				Nome = p.Nome, Seed = p.Seed, Premade = p.Premade,
			});
			if (cli.Mortos.Morto(chave))
			{
				double? quanto = cli.SegundosAteOEstouro(chave);

				// ============================ E O QUE SOBRA DELE, PRA QUEM CHEGOU DEPOIS ============================
				// *"onde ficava o planeta vao ter uns asteroides/rochas"*. O campo de destrocos dura
				// MUITO mais que o disco (60 s contra 2,2 s), entao ele e montado no ramo do MORTO --
				// ou seja, exatamente onde o planeta deixa de ser desenhado.
				//
				// **ESTA E A PORTA DE QUEM NAO ESTAVA OLHANDO.** A outra e o `PlanetaDesenhado.Estourar`,
				// que serve quem viu o mundo morrer. Esta aqui serve tres casos que aquela nao alcanca:
				// quem chegou na orbita depois, quem cruzou uma fronteira de chunk (o `QueueFree` la em
				// cima apaga o campo, e este laco o remonta identico no mesmo quadro, porque a posicao de
				// cada caco e funcao pura) e quem relogou. Ver `Core.World.DestrocosDeMundo`.
				//
				// E ele nao custa um byte a mais no fio: o unico dado que isto le e o `SegundosAteOEstouro`,
				// que ja vinha do `EstadoDaMorte.Faltam` do `S2C.Mortos`.
				// ==============================================================================================
				if (quanto is { } desde
					&& Jandirus.Core.World.DestrocosDeMundo.DentroDaJanela(-desde))
					DestrocosNoEspaco.Garantir(_orbes, p.Nome, p.Pos, p.Raio, p.Seed, chave);

				if (quanto is not { } falta
					|| falta < -Jandirus.Core.World.MortePlanetaria.SegundosDoEstouro)
					continue;
			}

			_orbes.AddChild(new PlanetaDesenhado
			{
				Name = "P_" + p.Nome,
				Position = p.Pos,
				Nome = p.Nome,
				Raio = p.Raio,
				Seed = p.Seed,
				Premade = p.Premade,
				// O HALO DOURADO de um mundo de atmosfera divina -- ver `PlanetaDesenhado.Divino.cs`.
				Divino = PlanetaDesenhado.TemAtmosferaDivina(p.Premade, p.Seed),
				// O TIPO decide o icone do planeta GERADO (selva, deserto, gelo). Ele nao trafega:
				// as duas pontas derivam da seed pela MESMA funcao do Core, que e o que ja faz o
				// mundo inteiro nascer igual dos dois lados sem mandar um byte de mapa.
				Tipo = p.Premade ? ""
					 : Jandirus.Core.World.MundoProcedural.DaSeed(p.Seed, p.Nome).Bioma.ToString(),
			});
		}

		DesenharEstrelas(cli);
	}

	/// <summary>
	/// AS ESTRELAS DO PEDACO DE UNIVERSO EM QUE ESTOU -- as que QUEIMAM (`Core.World.CalorDaEstrela`).
	///
	/// ============================ ELAS NAO VEM DO SERVIDOR, E ISSO E DE PROPOSITO ============================
	/// O `S2C.Vizinhanca` continua com os mesmos campos de sempre: nao entrou um byte de estrela nele.
	/// A estrela e funcao pura de `(seed do universo, celula)`, e a seed ja chega naquele pacote --
	/// entao o cliente pergunta ao MESMO `Sistemas` que o servidor consulta pra decidir quem queima.
	///
	/// Uma copia pela rede seria um SEGUNDO numero pra mesma coisa, e o dia em que os dois divergissem
	/// o jogador morreria ao lado de um sol que parecia longe. Regra 0.2 da especificacao.
	/// ====================================================================================================
	///
	/// TRES CELULAS BASTAM e a conta e fechada: <c>Sistemas.PorPerto</c> varre o 3x3 em volta, nenhum
	/// sistema passa de 23.000 px de raio e a celula mede 65.536 -- uma estrela de duas celulas de
	/// distancia nao alcanca nem a coroa. Sao 9 hashes por troca de CHUNK (2.048 px), nao por quadro.
	///
	/// A conta continua a mesma depois de a estrela ganhar jitter na celula quase inteira: o que ela
	/// usa e `CelulaPx + margem`, e o `+ margem` so ajuda. Medido na secao "A GRADE" da bancada
	/// `sistemas` -- 50.000 pontos contra o anel de 3 celulas, zero sistemas alcancando de fora.
	///
	/// ============================ E DAS NOVE, QUASE SEMPRE SE DESENHA ZERO OU UMA ============================
	/// O 3x3 e a varredura, nao o desenho. Cada folha de estrela e uma textura de **4096x4096** (~64 MB
	/// em VRAM depois de descomprimida), e as oito estrelas vizinhas estao a pelo menos 23.000 px --
	/// centenas de telas de distancia numa janela de 384x216. Criar as nove carregaria meio giga de
	/// textura pra desenhar oito pontos invisiveis.
	///
	/// O corte e o MESMO do planeta, escrito em pixel em vez de em chunk: entra quem tem a SUPERFICIE
	/// dentro da vizinhanca ativa (`RaioAtivo + 1` chunks = 4.096 px alem da borda). Como dois sistemas
	/// nunca se sobrepoem por construcao (`Sistemas`, a desigualdade `margemA+margemB >= rsysA+rsysB`),
	/// no maximo uma estrela passa por aqui -- o par mais apertado que a bancada mediu ainda guarda
	/// 1.933 px entre as BORDAS dos dois discos.
	/// ====================================================================================================
	/// </summary>
	private void DesenharEstrelas(GameClient cli)
	{
		if (PosicaoLocal is not { } eu) return;

		var perto = new List<Jandirus.Core.World.SistemaSolar>(9);
		Jandirus.Core.World.Sistemas.PorPerto(cli.SeedDoUniverso, new Vec2(eu.X, eu.Y), perto);

		const float folga = Jandirus.Core.World.Espaco.ChunkPx * (Jandirus.Core.World.Espaco.RaioAtivo + 1);
		foreach (Jandirus.Core.World.SistemaSolar s in perto)
		{
			var onde = new Vector2(s.Estrela.Pos.X, s.Estrela.Pos.Y);
			if (eu.DistanceTo(onde) > s.Estrela.Raio + folga) continue;

			_orbes.AddChild(new EstrelaDesenhada
			{
				Name = $"E_{s.Id.Sx}_{s.Id.Sy}",
				Position = onde,
				Ficha = s.Estrela,
				Nome = s.NomeDaEstrela,
			});
		}
	}

	/// <summary>Manda o piloto automatico levar o corpo ate um ponto (o nav system).</summary>
	public void Pilotar(Vector2 destino)
	{
		if (_local == null) return;
		_local.Destino = new Vec2(destino.X, destino.Y);
	}

	/// <summary>
	/// A ULTIMA POSICAO NO ESPACO -- de onde eu desci.
	///
	/// ============================ POR QUE A CARTA PRECISA DISTO ============================
	/// `PosicaoLocal` e a coordenada do CORPO, e ela troca de significado ao pousar: no espaco e
	/// coordenada de GALAXIA, em terra e coordenada de SUPERFICIE. O spawn da Terra, por exemplo,
	/// e (7984, 8016) -- que na galaxia cai a 11 mil px da origem, FORA do raio 220 da propria
	/// Terra. Usar isso no mapa punha o "voce esta aqui" num ponto sem sentido, fazia o
	/// "centralizar em mim" centrar no vazio e calculava o tempo de viagem a partir de uma posicao
	/// falsa.
	///
	/// Guardado no momento em que a zona muda, ou seja no instante ANTES do pouso: e onde a nave
	/// ficou. Pra os sete pre-feitos o mapa prefere a posicao do proprio planeta (que e exata);
	/// isto aqui e o que salva o mundo GERADO, cuja posicao ninguem mais sabe depois da descida.
	/// =======================================================================================
	/// </summary>
	public Vector2? UltimaNoEspaco { get; private set; }

	/// <summary>Pra onde o piloto automatico esta indo, ou nulo. E o que o mapa estelar desenha.</summary>
	public Vec2? DestinoDoPiloto =>
		_local != null && IsInstanceValid(_local) ? _local.Destino ?? LocalPlayer.RumoDepoisDeDecolar : null;   // (v0.2.1) ...ou pra onde ele vai depois de DECOLAR

	/// <summary>Desliga o piloto. O mesmo caminho que encostar numa tecla de movimento usa.</summary>
	public void SoltarPiloto()
	{
		if (_local != null && IsInstanceValid(_local)) _local.Destino = null;
		LocalPlayer.RumoDepoisDeDecolar = null;   // (v0.2.1) o piloto que ainda esta decolando larga junto
	}

	/// <summary>Onde EU estou, em coordenada de mundo. Nulo antes de entrar.</summary>
	public Vector2? PosicaoLocal => _local != null && IsInstanceValid(_local) ? _local.GlobalPosition : null;

	/// <summary>
	/// A minha posicao EXATA (float cru) e a DESENHADA (a do no), no mesmo instante. So pras bancadas.
	///
	/// As duas juntas porque a pergunta e a DIFERENCA entre elas -- ver
	/// <see cref="LocalPlayer.PosicaoExataDeTeste"/>. Pedir uma num quadro e a outra no seguinte
	/// mediria o passo do corpo junto com o erro de arredondamento.
	/// </summary>
	public (Vector2 Exata, Vector2 Desenhada)? PassoLocalDeTeste
		=> _local != null && IsInstanceValid(_local)
		   ? (new Vector2(_local.PosicaoExataDeTeste.X, _local.PosicaoExataDeTeste.Y), _local.Position)
		   : null;

	/// <summary>
	/// O zoom que a CAMERA esta usando agora. So pras bancadas.
	///
	/// Nao e o <see cref="ZoomDeTeste"/>: aquele devolve o campo `_zoomAgora`, que so e escrito pelo
	/// degrau do voo alto e vale 0 antes da primeira decolagem. Este pergunta ao node -- e quem
	/// converte pixel de mundo em pixel de tela e o node, nao o campo.
	/// </summary>
	public float ZoomDaCameraDeTeste => _camera?.Zoom.X ?? 0f;

	/// <summary>
	/// POR QUE O CORPO LOCAL NAO ANDA AGORA -- vazio quando ele anda. So repassa o
	/// <see cref="LocalPlayer.PorQueNaoAnda"/>, que e onde a lista mora; existe aqui porque o corpo
	/// local nao e alcancavel de fora do `World` (o `_local` e privado, e e assim que deve ser).
	/// </summary>
	public string PorQueOCorpoNaoAnda =>
		_local != null && IsInstanceValid(_local) ? _local.PorQueNaoAnda : "sem corpo local";

	/// <summary>
	/// DISTANCIA ATE O CORPO ALHEIO MAIS PERTO, em pixels (`float.MaxValue` se nao ha nenhum). So
	/// bancada.
	///
	/// CORPO E COLISAO (o pedido do dono: *"faca com q personagens N CONSIGAM PASSAR DENTRO DO OUTRO
	/// andando"*), e o passo do cliente e recusado por gente do mesmo jeito que por parede -- mas sem
	/// nenhum empurrao de desencaixe depois (ver `LocalPlayer._Process`). Ou seja, "o corpo nao andou
	/// pra lado nenhum" e "ha alguem em cima de mim" sao a mesma frase vista de dois lados, e nao havia
	/// como distinguir uma da outra de fora.
	/// </summary>
	public float DistanciaDoCorpoMaisPertoDeTeste
	{
		get
		{
			if (_local == null || !IsInstanceValid(_local)) return float.MaxValue;
			float perto = float.MaxValue;
			foreach ((int _, RemotePlayer r) in _remotos)
			{
				if (!IsInstanceValid(r) || !r.Visible) continue;
				perto = Math.Min(perto, _local.GlobalPosition.DistanceTo(r.GlobalPosition));
			}
			return perto;
		}
	}

	/// <summary>
	/// Onde esta quem eu MARQUEI. Nulo se nao ha alvo, ou se ele nao esta na minha zona.
	///
	/// Existe pro corpo local se VIRAR pro alvo ao socar. O servidor ja fazia isso (`Atacar` gira
	/// `a.Facing` pelo marcado), mas o servidor so manda direcao pros OUTROS -- o proprio sprite e
	/// desenhado pelo cliente, com a direcao que ELE calculou do movimento. Resultado: marcar
	/// alguem nas costas e apertar espaco fazia o personagem socar de costas na tela do dono, mesmo
	/// com o golpe saindo certo no servidor.
	/// </summary>
	public Vector2? PosicaoDoAlvo
	{
		get
		{
			int id = GameClient.Instance?.AlvoId ?? 0;
			if (id == 0) return null;
			return _remotos.TryGetValue(id, out RemotePlayer? r) && IsInstanceValid(r) ? r.GlobalPosition : null;
		}
	}

	/// <summary>
	/// As portas da zona atual, por celula. PUBLICO SO PRA BANCADA (`--porta`): e o unico jeito de
	/// um teste sem janela conferir que a porta abriu de verdade -- que a animacao trocou, que o
	/// mapa de colisao soltou a celula e que o de visao parou de cegar.
	/// </summary>
	public IReadOnlyDictionary<(int X, int Y), Porta> Portas => _portasPorCelula;

	/// <summary>O mapa de colisao da zona atual. Ver <see cref="Portas"/>.</summary>
	public ZoneCollision? Colisao => _colisao;

	/// <summary>O mapa do que CEGA na zona atual. Ver <see cref="Portas"/>.</summary>
	public ZoneCollision? Visao => _veu?.Mapa;

	/// <summary>
	/// ESTE PONTO DO MUNDO ESTA VISIVEL DAQUI? So pras bancadas -- e o MESMO juiz que a lista de
	/// "People" usa (<see cref="NomesVisiveis"/>).
	///
	/// A bancada da agua precisa dele pra uma afirmacao que nenhum numero de colisao responde: agua
	/// nao entra no `.vis`, entao quem esta do outro lado do lago tem que ser visto. Perguntar ao
	/// `Visible` do node nao serviria -- o veu esconde por outro caminho, e e ele quem decide.
	/// </summary>
	public bool VeDeTeste(Vector2 ponto) => _veu?.Ve(ponto) ?? true;

	/// <summary>A skill que abre a piscada por duplo clique -- a mesma da imagem remanescente.</summary>
	internal const string PathDoZanzoken = "/datum/skill/ki/Afterimage";

	/// <summary>Quanto perto do clique um personagem precisa estar pra ser o escolhido.</summary>
	private const float RaioDoClique = 22f;

	private MarcaDeAlvo? _marca;

	/// <summary>
	/// DUPLO CLIQUE MARCA O ALVO; duplo clique no vazio solta.
	///
	/// Vale pra qualquer um na tela, mesmo longe: marcar e dizer "e com esse ai", nao e o
	/// golpe. Quem decide se da pra alcancar e o servidor, na hora do soco.
	/// </summary>
	public override void _UnhandledInput(InputEvent e)
	{
		// ============================ O SCROLL MUDA O ZOOM (dono, 2026-10-13) ============================
		// *"adicione a capacidade de dar zoom no jogo sem ter q abrir o menu de pause, so rolando o scroll ja mudaria
		// o zoom"*. Pra cima aproxima, pra baixo afasta, de um em um e dentro dos mesmos limites do controle da pausa
		// (zoom INTEIRO: em arte de pixel um zoom quebrado cintila). NO `_UnhandledInput` de proposito: a roda que
		// uma lista rolou ja foi consumida la.
		//
		// MAS SO ESSA: o motor deixa a roda ATRAVESSAR todo controle que nao a usou (`force_pass_scroll_events`) -- o
		// painel sem lista, a lista que chegou ao fim --, e ela caia aqui com o mouse em cima do menu. O dono, na vespera
		// do lancamento: *"enquanto o mouse esta em cima de qualquer menu (inventario, menu P, pausa ou oq for) o zoom da
		// camera n deveria acontecer, somente se tiver com menu fechado ou o mouse fora da area do menu"*. Entao quem
		// decide e ONDE o mouse esta (`MouseNumaPecaDaInterface`), e nao quem consumiu o evento.
		// =================================================================================================
		if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } roda)
		{
			if (!RodaSobreMenuMexeNoZoomDeTeste && MouseNumaPecaDaInterface(GetViewport())) return;
			if (RodarOZoom(roda.ButtonIndex == MouseButton.WheelUp ? 1 : -1)) GetViewport().SetInputAsHandled();
			return;
		}

		// (2026-10-24) UM CLIQUE NUMA COPIA MINHA DO SPLIT FORM ABRE O MENU DE ORDENS DELA -- ver `CliqueNaCopia`. O primeiro clique de um
		// duplo tambem chega aqui; o segundo (o `DoubleClick`) fecha esse menu antes da interface (`MenuDeInteracao._Input`) e segue o
		// caminho de sempre, logo abaixo. O ponto e o do EVENTO, levado ao mundo como o `GetGlobalMousePosition` leva o do mouse.
		if (e is InputEventMouseButton { Pressed: true, DoubleClick: false, ButtonIndex: MouseButton.Left } um
			&& !Foco.Digitando && GameClient.Instance is { } dono
			&& CliqueNaCopia(GetCanvasTransform().AffineInverse() * um.Position, dono))
		{
			GetViewport().SetInputAsHandled();
			return;
		}

		if (e is not InputEventMouseButton { DoubleClick: true, ButtonIndex: MouseButton.Left }) return;
		if (Foco.Digitando || GameClient.Instance is not { } cli) return;
		DuploClique(GetGlobalMousePosition(), cli);
		GetViewport().SetInputAsHandled();
	}

	/// <summary>O gesto do duplo clique num ponto do mundo, separado do evento pra bancada dar o gesto sem mouse.</summary>
	private void DuploClique(Vector2 alvo, GameClient cli)
	{
		int escolhido = 0;
		float melhor = RaioDoClique * RaioDoClique;

		foreach ((int id, RemotePlayer r) in _remotos)
		{
			if (!IsInstanceValid(r)) continue;
			// O CLIQUE ACERTA O CORPO DESENHADO, e nao o chao dele: quem voa e desenhado acima do ponto
			// do chao (`Voo.EscalaNaTela`), e a hitbox do clique segue o boneco (dono, 2026-09-07).
			float d = (r.PosicaoDesenhada - alvo).LengthSquared();
			if (d >= melhor) continue;
			melhor = d;
			escolhido = id;
		}

		// ============================ EM MIM MESMO: SOLTA O ALVO, COM OU SEM ZANZOKEN ============================
		// O dono (2026-09-05): *"com zanzoken ou nao, ao clicar em si mesmo 2 vezes tiraria qualquer
		// target"*. Antes, quem tinha a skill nao tinha como soltar o alvo pelo mouse: o duplo clique no
		// proprio corpo caia no "vazio" logo abaixo e virava uma piscada de zero pixels. O proprio corpo e
		// o unico ponto da tela que nao e chao nem outro alguem -- e e isso que faz dele o gesto de
		// "ninguem". Outro corpo em cima do meu continua ganhando (o `escolhido` vem primeiro).
		// ==========================================================================================================
		if (escolhido == 0 && _local != null && IsInstanceValid(_local)
			&& (_local.GlobalPosition + new Vector2(0, -_local.Altitude * Jandirus.Core.World.Voo.EscalaNaTela) - alvo).LengthSquared() < RaioDoClique * RaioDoClique)
		{
			cli.SendAlvo(0);
			MarcarNaCena(0);
			return;
		}

		// CLICOU NO VAZIO E TENHO ZANZOKEN: e uma PISCADA, nao um "soltar alvo".
		//
		// O gesto e o mesmo do dono: "ao dar double click no chao ele de o teleporte, deixando a
		// miragem a onde estava". Clicar em CIMA de alguem continua marcando alvo -- as duas coisas
		// nao competem porque uma pede um corpo e a outra pede chao.
		//
		// Quem NAO tem a skill mantem o comportamento antigo (duplo clique no vazio solta o alvo),
		// senao a tecnica roubaria um controle que ja existia.
		if (escolhido == 0 && cli.SkillsAprendidas.Contains(PathDoZanzoken))
		{
			// DE ONDE EU SAIO, gravado AGORA -- no instante do gesto, como o soco ja fazia. Quando
			// o servidor confirmar, a miragem nasce aqui e nao na posicao (atrasada) que ele mandar.
			// Ver `LocalPlayer.DeixarVulto`.
			_local?.MarcarSaida();
			cli.SendZanzoken(new Vec2(alvo.X, alvo.Y));
			ZanzokensPedidosDeTeste++;
			return;
		}

		cli.SendAlvo(escolhido);
		MarcarNaCena(escolhido);
	}

	/// <summary>Só bancada: o gesto do duplo clique num ponto do mundo, sem mouse (`--diagcorpos`).</summary>
	public void DuploCliqueDeTeste(Vector2 alvoNoMundo) { if (GameClient.Instance is { } cli) DuploClique(alvoNoMundo, cli); }

	/// <summary>
	/// (2026-10-24) O CLIQUE NUMA COPIA MINHA DO SPLIT FORM ABRE O MENU DE ORDENS DELA -- o `Click()` do `/mob/npc/Splitform`
	/// (`Split Forms.dm:28-68`). O dono: *"Eu clicava na copia como no DM e nao aparecia nada; nao achei onde dar as ordens"*.
	///
	/// PELA MESMA MIRA DO DUPLO CLIQUE: o corpo DESENHADO mais perto do clique, ate <see cref="RaioDoClique"/> -- e ele tem de ser uma
	/// copia MINHA, que e o servidor quem diz (`GameClient.MinhasCopias`). Outro corpo mais perto ganha, e o clique nao abre nada. De
	/// QUALQUER distancia, como no DM: o menu e o da tecla E (`MenuDeInteracao.AbrirNaCopia`), e a ordem sai com o id desta copia -- so
	/// ela obedece. Devolve se abriu.
	/// </summary>
	private bool CliqueNaCopia(Vector2 alvo, GameClient cli)
	{
		if (cli.MinhasCopias.Count == 0 || MenuDeInteracao.Instancia is not { } menu) return false;
		int escolhido = 0;
		float melhor = RaioDoClique * RaioDoClique;
		foreach ((int id, RemotePlayer r) in _remotos)
		{
			if (!IsInstanceValid(r)) continue;
			float d = (r.PosicaoDesenhada - alvo).LengthSquared();
			if (d >= melhor) continue;
			melhor = d;
			escolhido = id;
		}
		if (escolhido == 0 || !cli.MinhasCopias.Contains(escolhido)) return false;
		menu.AbrirNaCopia(escolhido, NomeDe(escolhido));
		return true;
	}

	// =====================================================================
	// A TRAVA DE ALVO (dono, 2026-10-17)
	// =====================================================================
	/// <summary>
	/// A TECLA DE TRAVAR O ALVO (`travar_alvo`, o L) -- o dono: *"adicione um botao q ao apertar vc da lock in no player ou npc mais
	/// perto de vc, bom pra enfrentar boss q se move mt"*. Marca, pelo MESMO caminho do duplo clique (`SendAlvo` e o anel no chao), o
	/// corpo DE PE mais perto de mim que eu VEJO -- o veu decide (atras da parede nao conta), e caido (nocaute ou cadaver) fica de fora:
	/// quem trava quer o que luta. Marcado, o soco vira pra ele e o ki sai nele, mesmo correndo atras de um chefe que nao para.
	///
	/// APERTAR DE NOVO PASSA PRO SEGUINTE, por distancia, e da a volta -- e o jeito de largar o lacaio da frente e pegar o chefe atras
	/// dele. So enquanto a marca e a que esta tecla pos: quem marcou outro no duplo clique volta pro mais perto no toque seguinte.
	/// Ninguem de pe a vista: nada muda, e o chat diz.
	/// </summary>
	public void TravarNoMaisPerto()
	{
		if (GameClient.Instance is not { } cli || _local == null || !IsInstanceValid(_local)) return;
		Vector2 eu = _local.GlobalPosition;
		_naTrava.Clear();
		foreach ((int id, RemotePlayer r) in _remotos)
		{
			if (!IsInstanceValid(r) || r.Deitado || !_veu.Ve(r.GlobalPosition)) continue;
			_naTrava.Add((id, (r.GlobalPosition - eu).LengthSquared()));
		}
		if (_naTrava.Count == 0) { Chat.Sistema("ninguém de pé à vista pra travar o alvo."); return; }

		_naTrava.Sort(TravaDoMaisLongeDeTeste ? (a, b) => b.Distancia.CompareTo(a.Distancia) : (a, b) => a.Distancia.CompareTo(b.Distancia));
		int atual = cli.AlvoId != 0 && cli.AlvoId == _ultimoDaTrava ? _naTrava.FindIndex(p => p.Id == cli.AlvoId) : -1;
		int escolhido = _naTrava[(atual + 1) % _naTrava.Count].Id;
		_ultimoDaTrava = escolhido;
		cli.SendAlvo(escolhido);
		MarcarNaCena(escolhido);
	}

	/// <summary>
	/// (2026-12-11, o pedido 368) SOLTA O ALVO PELA TECLA: o 2o toque rapido no `travar_alvo` (`LocalPlayer.LerMira`). O mesmo par do
	/// duplo clique em mim mesmo (`DuploClique`): o servidor larga a mira e o anel sai do chao, com o "alvo solto." no chat -- que sai
	/// mesmo sem alvo nenhum, e o jogador le que o gesto pegou. A fila da trava (`_ultimoDaTrava`) fica como esta: sem alvo, o toque
	/// seguinte trava no mais perto de qualquer jeito (o `atual` do <see cref="TravarNoMaisPerto"/> e -1).
	/// </summary>
	public void SoltarOAlvo()
	{
		if (GameClient.Instance is not { } cli) return;
		cli.SendAlvo(0);   // o servidor larga a mira (o `Mirar` com zero)
		MarcarNaCena(0);   // o anel sai do chao, e o chat diz "alvo solto."
	}

	/// <summary>Os candidatos de um toque, reusada -- e a distancia vai AO QUADRADO (so serve pra ordenar).</summary>
	private readonly List<(int Id, float Distancia)> _naTrava = [];

	/// <summary>Quem o ultimo toque da trava marcou: so a partir dele o toque seguinte avanca na fila.</summary>
	private int _ultimoDaTrava;

	/// <summary>DEFEITO INJETADO (`--diagtrava`): a fila da trava em ordem ao contrario -- o primeiro toque pega o MAIS LONGE. Falso em jogo.</summary>
	public static bool TravaDoMaisLongeDeTeste;

	/// <summary>Quantas piscadas (Zanzoken por duplo clique) este cliente ja pediu ao servidor. Só bancada.</summary>
	public int ZanzokensPedidosDeTeste { get; private set; }

	/// <summary>Onde o meu corpo esta desenhado, no mundo. Só bancada.</summary>
	public Vector2? PosicaoLocalDeTeste => _local != null && IsInstanceValid(_local) ? _local.GlobalPosition : null;

	/// <summary>Pra que lado o MEU corpo esta virado na minha tela. Só bancada.</summary>
	public Jandirus.Core.World.Facing OlharLocalDeTeste =>
		_local != null && IsInstanceValid(_local) ? _local.OlharDeTeste : Jandirus.Core.World.Facing.South;

	/// <summary>Poe (ou tira) o anel de mira aos pes de quem foi escolhido.</summary>
	private void MarcarNaCena(int id)
	{
		if (_marca != null) { _marca.QueueFree(); _marca = null; }

		if (id == 0)
		{
			Chat.Sistema("alvo solto.");
			return;
		}
		if (!_remotos.TryGetValue(id, out RemotePlayer? r) || !IsInstanceValid(r)) return;

		_marca = new MarcaDeAlvo { Name = "Alvo", Position = new Vector2(0, 14) };
		r.AddChild(_marca);
		Chat.Sistema($"alvo: {(_nomes.TryGetValue(id, out string? n) && n.Length > 0 ? n : $"#{id}")}");
	}

	/// <summary>
	/// Quem esta na tela AGORA, por nome. E a aba "People" do menu -- o "Known People" do
	/// original.
	///
	/// So entra quem o veu deixa ver: estar na mesma zona nao basta, tem que estar do lado de
	/// ca da parede. E a primeira coisa que <see cref="Visao.Ve"/> passou a servir alem de
	/// desenhar.
	/// </summary>
	public List<string> NomesVisiveis()
	{
		var nomes = new List<string>();
		foreach ((int id, RemotePlayer r) in _remotos)
		{
			if (!IsInstanceValid(r) || !_veu.Ve(r.GlobalPosition)) continue;
			nomes.Add(_nomes.TryGetValue(id, out string? n) && n.Length > 0 ? n : $"desconhecido #{id}");
		}
		nomes.Sort(StringComparer.OrdinalIgnoreCase);
		return nomes;
	}

	/// <summary>
	/// O ESTADO VISUAL INTEIRO DE UM CORPO, escrito de uma vez: ficha, feridas, forma e fera.
	///
	/// ============================ UM SO LUGAR DESCREVE UM CORPO ============================
	/// Isto se chamava `VestirSePuder` e era so o NASCIMENTO. Havia um segundo caminho, o
	/// <see cref="AoReceberAparencia"/>, que chamava `CharacterVisual.Vestir` sozinho quando o
	/// `PeerLook` chegava num corpo que JA existia -- e `Vestir` remonta as camadas do zero: ele
	/// reescreve o penteado base (`CharacterVisual.cs:678`), nao repoe as coladas e nao repoe o
	/// contorno. Ou seja o caminho de aparencia DESPIA a forma de quem estava transformado.
	///
	/// A corrida e real e nao teorica: o `PeerLook` viaja no canal CONFIAVEL
	/// (`GameServer.TrocarAparencias`) e o boneco nasce do SNAPSHOT, canal NAO-confiavel. Nao ha ordem
	/// garantida entre canais diferentes -- ora a ficha chega antes do corpo (e ai o nascimento veste
	/// tudo), ora chega depois (e ai a ficha despia a forma). Foi essa metade que o dono viu como "as
	/// transformacoes nao estao sincronizando com quem acabou de entrar no server".
	///
	/// Os dois caminhos passam a sair daqui. E a mesma razao de existir do `_formaDaZona` e do
	/// `_looks`: descricao parcial nao veste -- ela sobrescreve um pedaco e deixa o resto do estado
	/// anterior no corpo.
	/// ==================================================================================
	/// </summary>
	private void VestirCorpoInteiro(int id, Node corpo)
	{
		var v = corpo.GetNodeOrNull<CharacterVisual>("Visual");
		if (v == null) return;

		if (_visual != null && _looks.TryGetValue(id, out var l)) v.Vestir(_visual, l.Ap, l.Raca, l.Genero);

		// ============================ O BIT DA FUSAO E MARCADO NOS DOIS FUNIS, E ELE PRECISA DOS DOIS ============================
		// O `VestirAFormaSemCena` tambem o marca, e isso NAO e duplicata: aquele funil so roda quando ha
		// FORMA, e uma fusao passa a maior parte da vida na base. Sem esta linha, um corpo fundido que
		// nasce (ou reveste a ficha) sem forma nenhuma ficaria sem o bit -- e a proxima transformacao
		// dele por CINEMATICA nao passa pelo outro funil (quem veste o cabelo la e o beat da
		// `Transformacao`), entao a fusao estrearia o SSJ4 com o cabelo errado exatamente na cena em que
		// o jogador esta olhando.
		//
		// A FONTE E A MESMA nos dois (`_fusaoDaZona`), entao marcar duas vezes escreve o mesmo valor. Ver
		// `CharacterVisual.MarcarFusao`, e ver `_dominouAForma` la pra o porque de isto ser CAMPO do
		// corpo e nao parametro da chamada.
		// ==================================================================================================================
		v.MarcarFusao(FusaoDaZona(id));

		// ============================ A COR DA CHAMA DESTE CORPO, ANTES DA FORMA ============================
		// A ficha traz a cor da aura -- (2026-12-11, o pedido 363) a do KI, pelo funil `CorDeAura.DaFicha` que o `Aura.CorPessoalDe`
		// le; o NPC e os palcos de bancada trazem a deles no `Appearance.CorAura` -- e o node `Aura` e quem a
		// guarda -- ele ja e o dono da resposta pra "de que cor e a chama deste corpo", e a
		// `CargaVisual` e a cinematica leem dele.
		//
		// ANTES dos blocos de forma logo abaixo, e nao depois: `Preparar` resolve a cor NA HORA
		// (`Aura.CorDaChamaDe(d, _corPessoal)`), entao escrever a pessoal depois deixaria a chama do
		// Mistico -- e a da base -- montada com o fallback ate a proxima troca de forma.
		//
		// E O `_looks` E O UNICO LUGAR DE ONDE ISSO PODE SAIR: e a ficha visual de cada pessoa da
		// zona, escrita pelo `PeerLook`, que e o mesmo pacote que ja traz cabelo e roupa. Um mapa
		// proprio `id -> cor da aura` seria um segundo registro pra envelhecer sozinho.
		// ==============================================================================================
		//
		// SEM FICHA NAO SE ESCREVE NADA: o node ja nasce no `Aura.CorDoKiCru`, que e exatamente o
		// que "ainda nao sei de quem e este corpo" quer dizer. Escrever o fallback aqui daria o
		// mesmo valor e ainda faria parecer que a ficha chegou.
		if (corpo.GetNodeOrNull<Aura>("Aura") is { } noda && _looks.TryGetValue(id, out var lk))
			noda.DefinirCorPessoal(Aura.CorPessoalDe(lk.Ap));

		// AS FERIDAS TAMBEM SAO GUARDADAS. Mesma razao do `_looks`: o pacote pode ter chegado antes
		// de este boneco existir -- e um corpo que nasce limpo depois de o servidor ja ter dito que
		// ele esta destrocado e o mesmo desencontro que a aparencia teve.
		if (GameClient.Instance?.Feridas.TryGetValue(id, out var m) == true) v.Ferir(m, id);

		// E A AUREOLA, PELO MESMO MOTIVO E COM O MESMO REMEDIO. O `S2C.Aureola` e reliable e chega
		// quando o servidor quer -- inclusive antes de este boneco existir (quem CRIA o corpo e o
		// snapshot, por outro canal). Sem esta linha, entrar no Outro Mundo desenharia todos os
		// mortos de la sem auréola, e eles so a ganhariam se morressem de novo -- o que nao acontece.
		v.MostrarAureola(GameClient.Instance?.ComAureola.Contains(id) == true);
		v.MostrarDePassagem(GameClient.Instance?.DePassagem.Contains(id) == true);   // (v0.3.2) e a passagem, pelo mesmo pacote

		// ============================ E A FORMA, QUE ERA O TERCEIRO DESENCONTRO ============================
		// O servidor manda o estado de forma de todo mundo assim que eu entro na zona
		// (`GameServer.SincronizarFormas`) -- e naquele instante nenhum destes bonecos existia. Este e o
		// ponto em que o pacote que chegou cedo demais finalmente vira pixel.
		//
		// SEM CENA, sempre: um corpo que acaba de nascer na minha tela nunca esta "se transformando".
		// Por isso o caminho e o `VestirAFormaSemCena` direto, e nao um `AoMudarForma` reencenado.
		// ============================================================================================
		if (corpo is not Node2D n2) return;
		if (_formaDaZona.TryGetValue(id, out int rede)
			&& Jandirus.Core.Forms.Catalogo.PorRede((ushort)rede) is { Id: not "base" } df)
		{
			PrepararAuraDaForma(n2, df);
			GuardarContornoDaForma(id, df);
			VestirAFormaSemCena(id, n2, df);
		}

		// A FERA POR CIMA DA ESCADA, na mesma ordem em que os dois pacotes chegam do servidor: o corpo
		// do macaco substitui o do lutador, nunca o contrario.
		if (_feraDaZona.TryGetValue(id, out Jandirus.Core.Forms.FormaOozaru fera)
			&& Jandirus.Core.Forms.Catalogo.Def(Jandirus.Core.Forms.Oozaru.Id(fera)) is { } dfera)
		{
			PrepararAuraDaForma(n2, dfera);
			GuardarContornoDaForma(id, dfera);
			VestirAFormaSemCena(id, n2, dfera);
		}

		// E O CONTORNO, MESMO SEM FORMA NENHUMA. Os dois blocos acima ja o escrevem quando ha forma; um
		// corpo que nasce (ou reveste a ficha) na BASE tambem tem que ter a resposta escrita, senao ele
		// fica com o que estivesse no material -- e num `Vestir` que remonta camadas isso e zero por
		// acidente, e nao por regra. Ver `AplicarContorno`.
		AplicarContorno(id);
	}

	/// <summary>(2026-10-31) O meu boneco pede a corrida agora? SO PRA BANCADA (`--diagpodtanque`, o shift ao leme). Nulo sem boneco.</summary>
	internal bool? CorrendoLocalDeTeste => _local != null && IsInstanceValid(_local) ? _local.CorrendoDeTeste : null;

	/// <summary>O CharacterVisual do meu proprio boneco. SO PRA BANCADA (`--diagferida`).</summary>
	public CharacterVisual? VisualLocalDeTeste =>
		_local != null && IsInstanceValid(_local) ? _local.GetNodeOrNull<CharacterVisual>("Visual") : null;

	/// <summary>
	/// A FICHA VISUAL GUARDADA DE ALGUEM (raca, genero, aparencia). SO PRA BANCADA -- ver
	/// `--diagforma`, `ORaboEOOlhoSobrevivemAFicha`.
	///
	/// Existe pra a bancada poder DEVOLVER o que achou. Aquele teste manda uma ficha adulterada pelo
	/// <see cref="AoReceberAparencia"/> (o unico canal que existe pra isso) pra provar que a forma nao
	/// e despida por ela -- e uma ficha adulterada no `_looks` do jogador local nao morre com o teste:
	/// todo <see cref="VestirCorpoInteiro"/> seguinte a leria, e as FOTOS que a bancada tira depois
	/// sairiam com o boneco errado. Sem este leitor a bancada so poderia restaurar um palpite
	/// ("Saiyan"/"Male"), que e como um teste passa a mentir sobre o proximo.
	/// </summary>
	internal (string Raca, string Genero, Jandirus.Core.Appearance.Appearance Ap)? LookDeTeste(int id) =>
		_looks.TryGetValue(id, out var l) ? l : null;

	/// <summary>Chegou mascara nova: acha o boneco (meu ou de outro) e repinta.</summary>
	private void AoMudarFeridas(int id)
	{
		if (GameClient.Instance is not { } cli || !cli.Feridas.TryGetValue(id, out var m)) return;
		VisualDe(id)?.Ferir(m, id);
	}

	/// <summary>
	/// ALGUEM MORREU OU VOLTOU A VIDA: acende (ou apaga) a auréola daquele corpo.
	///
	/// **VALE PRO MEU CORPO TAMBEM**, e por isso passa pelo <see cref="VisualDe"/> e nao so pelos
	/// remotos: o servidor manda o pacote pra ZONA INTEIRA, o dono incluso. A ficha pessoal
	/// (`SheetState.Estado`) tambem carrega o bit de morte, e seria a segunda fonte pra a mesma
	/// pergunta -- duas fontes pro mesmo desenho e o defeito que este cliente ja pagou no angulo do
	/// corpo caido, onde uma escrevia por quadro e a outra desfazia.
	/// </summary>
	private void AoMudarAureola(int id)
	{
		VisualDe(id)?.MostrarAureola(GameClient.Instance?.ComAureola.Contains(id) == true);
		VisualDe(id)?.MostrarDePassagem(GameClient.Instance?.DePassagem.Contains(id) == true);   // (v0.3.2) o mesmo pacote
	}

	/// <summary>
	/// O `CharacterVisual` de um id -- o meu ou o de qualquer um da zona.
	///
	/// Nasceu como o corpo do <see cref="AoMudarFeridas"/>; virou funcao quando a auréola precisou
	/// da mesma busca. Duas copias desta escada (local? remoto? ainda existe?) e o comeco de duas
	/// respostas diferentes pra "de quem e este boneco".
	/// </summary>
	internal CharacterVisual? VisualDe(int id)
	{
		if (GameClient.Instance is not { } cli) return null;
		return id == cli.LocalId
			? _local?.GetNodeOrNull<CharacterVisual>("Visual")
			: _remotos.TryGetValue(id, out RemotePlayer? r) && IsInstanceValid(r)
				? r.GetNodeOrNull<CharacterVisual>("Visual")
				: null;
	}
}

#if DEBUG
// (2026-12-18, o pedido 447) Prova isolada da travessia do planeta. A fila usa --travessia447 num host de teste.
internal partial class ProvaDeTravessia447 : Node
{
	private float _larguraDoMapa;
	private int _fase, _passaram, _falharam;
	private double _t, _espera;
	private readonly bool _filmar = Array.IndexOf(OS.GetCmdlineArgs(), "--filmar447") >= 0;
	private ulong _ultimoQuadro;

	// (2026-12-18, o pedido 447) Registrar so a janela do host da prova. Os tempos permitem rever o movimento na cadencia original.
	private void Quadro447()
	{
		if (!_filmar || _fase is not (2 or 3 or 4 or 5 or 6 or 7 or 19 or 20 or 9 or 10 or 11 or 21)) return;
		ulong agora = Time.GetTicksMsec();
		if (agora - _ultimoQuadro < 22) return;
		_ultimoQuadro = agora;
		using var foto = GetViewport().GetTexture().GetImage();
		string trecho = _fase is 9 or 10 or 11 or 21 ? "voo" : "pe";
		foto.SaveJpg($"user://quadro447-{trecho}-{agora:D10}.jpg", .97f);
	}

	private void Conferir(bool ok, string nome)
	{
		if (ok) _passaram++; else _falharam++;
		GD.Print($"[travessia] {(ok ? "ok" : "FALHA")} {nome}");
	}

	// (2026-12-18, o pedido 447) Um mapa retangular mede a caixa antes do centro cruzar e diferencia os dois periodos.
	private void TestarLimites447()
	{
		void Checar(string nome, bool certo, string dado = "") => Conferir(certo, nome + " " + dado);
		const int t = ZoneCollision.TileSize, w = 9, h = 7;
		ZoneCollision m = ZoneCollision.Montar(w, h, new byte[(w * h + 7) / 8]);
		float y = 3.5f * t - MoveRules.FeetOffsetY;
		Vec2 de = new(10, y), parcial = new(3, y), ate = new(w * t - 3, y);
		bool Aceita(Vec2 alvo, ModoDeTravessia modo, out Vec2 chegou)
		{
			float credito = 0;
			return MoveRules.ValidateStep(de, alvo, .1f, 1f, m, ref credito, out chegou, false, modo, planeta: true);
		}
		Vec2 passo = MoveRules.Advance(de, new Vec2(-1, 0), 13f / MoveRules.BaseSpeedPx, 1, m, out bool barrou, planeta: true);
		Checar("P447.5. Previsao e servidor medem o mesmo passo de 13 px para oeste",
			!barrou && passo.Equals(ate) && Aceita(ate, ModoDeTravessia.APe, out Vec2 destino) && destino.Equals(ate), passo.ToString());

		bool aceito = Aceita(new Vec2(w * t - 80, y), ModoDeTravessia.APe, out Vec2 limite);
		Checar("P447.6. A correcao do passo rapido cruza so o credito e sai na margem certa",
			!aceito && limite.X > w * t - t && limite.X < w * t && limite.Y == y, limite.ToString());
		Checar("P447.7. Coordenada fora do retangulo e valor nao finito nao viram passos, mesmo no ar",
			!Aceita(new Vec2(-3, y), ModoDeTravessia.PorCima, out Vec2 fora) && fora.Equals(de)
			&& !Aceita(new Vec2(float.NaN, y), ModoDeTravessia.PorCima, out Vec2 invalida) && invalida.Equals(de));

		var agua = new byte[(w * h + 7) / 8];
		const int bit = 3 * w + w - 1;
		agua[bit >> 3] = (byte)(1 << (bit & 7));
		m.DefinirAgua(agua);
		Checar("P447.8. A quina de um pe molha na margem oposta antes do centro chegar. A pe para, nadando e voando passa",
			MoveRules.NaAgua(m, parcial, planeta: true) && !MoveRules.NaAgua(m, de, planeta: true)
			&& !Aceita(parcial, ModoDeTravessia.APe, out Vec2 parado) && parado.Equals(de)
			&& Aceita(ate, ModoDeTravessia.Nadando, out _) && Aceita(ate, ModoDeTravessia.PorCima, out _));

		m.Erguer(w - 1, 3);
		m.Cobrir(w - 1, 3);
		Vec2 barrado = MoveRules.Advance(de, new Vec2(-1, 0), 13f / MoveRules.BaseSpeedPx, 1, m, out barrou,
			modo: ModoDeTravessia.PorCima, planeta: true);
		Checar("P447.9. A parede coberta da outra margem barra o voo alto nas duas pontas",
			barrou && barrado.Equals(de) && !Aceita(ate, ModoDeTravessia.PorCima, out Vec2 antes) && antes.Equals(de));
	}
	// (2026-12-18, o pedido 447) O host mostra o colega parado do outro lado. Tanto o nascimento como a visibilidade
	// e o desenho passam pelos snapshots de producao. O colega fica duas linhas ao sul, fora da caminhada.
	private int _vizinho447;
	private Vector2 _anterior447;
	private const int T = ZoneCollision.TileSize;

	private void Colega447(World mundo, bool depois)
	{
		var vizinho = mundo.CorpoDeTeste(_vizinho447) as RemotePlayer;
		var esperado = new Vector2((depois ? _larguraDoMapa : 0) - 2 * T, 4.5f * T - MoveRules.FeetOffsetY);
		var ponto = vizinho?.GlobalPosition;
		Conferir(vizinho is { } r && r.IsVisibleInTree() && r.GlobalPosition.DistanceTo(esperado) <= 1f,
			$"V447.REDE.{(depois ? 2 : 1)}. mesmo figurante no lado mais proximo, id {_vizinho447}, visto {ponto}, esperado {esperado}");
	}

	// (2026-12-18, o pedido 447) Duas amostras que cercam a hora do desenho, como na bancada da fluidez.
	// Ler a posicao efetivamente desenhada. Mesmo projetando o destino perto da camera, cravar o corpo em vez de interpolar perde 16 px.
	private void MeioDoPasso447()
	{
		var r = new RemotePlayer { Name = "Colega447" };
		r.AddChild(new CharacterVisual { Name = "Visual" });
		AddChild(r);
		r.SetProcess(false);
		try
		{
			long agora = (long)Math.Round(RemotePlayer.Relogio.AgoraNoServidor() - r.AtrasoDeTeste);
			r.Receive(agora - 32, 0, new Vec2(_larguraDoMapa - 16, 72), Facing.East, true, false, Protocol.Pose.Normal);
			r.Receive(agora + 32, 0, new Vec2(16, 72), Facing.East, true, false, Protocol.Pose.Normal);
			r._Process(0);
			Conferir(Math.Abs(r.GlobalPosition.X) <= 1f && Math.Abs(r.GlobalPosition.Y - 72) <= 1f,
				$"V447.REDE.3. o meio do passo remoto cai na borda, nao no destino nem no meio do planeta, visto {r.GlobalPosition}");
		}
		finally { r.QueueFree(); }
	}

	// (2026-12-18, o pedido 447) No frio da Terra, a neve e o gelo ficam ao sul, a agua ao norte.
	// A medida e feita na tela, com a mascara de visao ligada, nas duas metades da imagem e na quina diagonal.
	private void Foto447(World mundo, string nome, bool quina = false)
	{
		if (DisplayServer.GetName() == "headless") return;
		using var imagem = GetViewport().GetTexture().GetImage();
		var caminho = ProjectSettings.GlobalizePath($"user://volta447-{nome}.png");
		bool salvou = imagem != null && !imagem.IsEmpty() && imagem.SavePng(caminho) == Error.Ok;
		Conferir(salvou, $"V447.FOTO. {nome}, captura da travessia");
		if (!salvou) return;
		GD.Print($"[volta] foto {caminho}");
		var centro = (Vector2)imagem!.GetSize() * 0.5f;
		float zoom = mundo.ZoomDaCameraDeTeste;
		float Luz(float x, float y)
		{
			var p = (Vector2I)(centro + new Vector2(x, y) * zoom).Round();
			if (p.X < 6 || p.Y < 6 || p.X >= imagem.GetWidth()-6 || p.Y >= imagem.GetHeight()-6) return 0;
			float soma = 0;
			for (int j = p.Y-6; j <= p.Y+6; j++)
				for (int i = p.X-6; i <= p.X+6; i++)
				{
					Color cor = imagem.GetPixel(i, j);
					soma += Math.Max(cor.B, Math.Max(cor.R, cor.G));
				}
			return soma / 169f;
		}
		if (GameClient.Instance?.Zone.Kind == ZoneKey.KindProcedural)
		{
			foreach (int x in new[] { -1, 1 })
				foreach (int y in new[] { -1, 1 })
				{
					float luz = 0;
					for (int dy = 42; dy <= 78; dy += 9)
						for (int dx = 60; dx <= 114; dx += 9)
							luz = Math.Max(luz, Luz(dx * x, dy * y));
					Conferir(luz > 0.10f, $"V447.GERADO. o chao continua no quadrante ({x},{y}), luz {luz:F2}");
				}
			return;
		}
		float esquerdo = Luz(-88, quina ? 60 : 9), direito = Luz(88, quina ? 60 : 9);
		Conferir(esquerdo > 0.36f && direito > 0.36f, $"V447.PISO. {nome} neve e gelo dos dois lados, brilho {esquerdo:F2}/{direito:F2}");
		if (!quina) return;
		float aguaE = Luz(-88, -48), aguaD = Luz(88, -48);
		Conferir(aguaE > 0.20f && aguaD > 0.20f, $"V447.PISO. {nome} mar dos dois lados da quina, brilho {aguaE:F2}/{aguaD:F2}");
	}

	// (2026-12-18, o pedido 447) A referencia e o passo anterior em coordenadas da tela, descontando uma largura.
	// Um bloco inteiro de salto ja e mais que o passo do novato a pe no quadro mais longo.
	private void Passagem447(World mundo, Vector2 onde, int sinal)
	{
		float passo = onde.X - _anterior447.X + sinal * _larguraDoMapa;
		Conferir(passo * sinal >= 0 && Math.Abs(passo) < T && Math.Abs(onde.Y - _anterior447.Y) < 1f,
			$"V447.PASSO. sem pular celulas no sentido {sinal}, passo de {passo:F2} px");
		var tela = mundo.CentroDaCameraDeTeste;
		Conferir(tela.DistanceTo(onde) < T, $"V447.CAM. camera no corpo ao cruzar, centro {tela}, corpo {onde}");
	}

	private void Acordo447(GameClient cli, Vector2 onde)
	{
		if (GameServer.Instance is not { } srv) return;
		var pos = srv.PalcoV30_OndeEsta(cli.LocalId).Pos;
		var distancia = onde.DistanceTo(new Vector2(pos.X, pos.Y));
		Conferir(distancia < 2f, $"V447.FIO. cliente e servidor no mesmo ponto ao parar, cliente {onde}, servidor {pos}");
	}
	public override void _Process(double delta)
	{
		if (GameServer.Instance is not { } srv || GameClient.Instance is not { Connected: true } cli
			|| World.Instancia is not { } mundo || mundo.PosicaoLocal is not { } onde) return;
		if (Chat.Instancia is { } chat) chat.Visible = false;
		Quadro447();
		if ((_espera -= delta) > 0) return;
		_t += delta;
		switch (_fase)
		{
			case 0:
				TestarLimites447();
				srv.MoveToZone(cli.LocalId, ZoneKey.Premade("Earth"), new Vec2(6 * T, 2.5f * T - MoveRules.FeetOffsetY));
				_fase = 1;
				_espera = 1.5;
				break;
			case 1:
				_larguraDoMapa = mundo.LarguraDoMapaDeTeste * T;
				Conferir(Math.Abs(onde.X - 192) < 2 && Math.Abs(onde.Y - 72) < 2, $"V447.BASE. costa de gelo {onde}");
				_vizinho447 = srv.PalcoV21_Figurante(cli.LocalId, "Human", "", mundo.LarguraDoMapaDeTeste - 8);
				_fase = 2;
				_espera = 1;
				break;
			case 2:
				if (onde.X >= 1.5f * T && _t < 9) { mundo.AndarDeTeste(Vector2.Left); break; }
				mundo.PararDeTeste();
				_espera = .6;
				_fase = 3;
				break;
			case 3:
				Foto447(mundo, "01-oeste-antes");
				Colega447(mundo, false);
				MeioDoPasso447();
				_fase = 4;
				_t = 0;
				_anterior447 = onde;
				break;
			case 4:
			case 6:
			{
				int dir = _fase == 4 ? -1 : 1;
				if ((onde.X - _larguraDoMapa * .5f) * dir < 0)
				{
					Passagem447(mundo, onde, dir);
					mundo.PararDeTeste();
					_fase++;
					_espera = 1;
				}
				else if (_t >= 6)
				{
					Conferir(false, $"V447.PASSO. travessia incompleta para {dir}, onde {onde}, {mundo.PorQueOCorpoNaoAnda}");
					mundo.PararDeTeste();
					_fase = 7;
				}
				else mundo.AndarDeTeste(new Vector2(dir, 0));
				_anterior447 = onde;
				break;
			}
			case 5:
				Foto447(mundo, "02-oeste-depois");
				Colega447(mundo, true);
				Acordo447(cli, onde);
				_t = 0;
				_anterior447 = onde;
				_fase = 6;
				break;
			case 7:
				Foto447(mundo, "03-leste-retorno");
				Acordo447(cli, onde);
				_fase = 19;
				_t = 0;
				break;
			case 19:
				if (_t < 1.35) { mundo.AndarDeTeste(Vector2.Left); break; }
				mundo.PararDeTeste();
				Conferir(onde.X > _larguraDoMapa - 12 * T && onde.X < _larguraDoMapa - 2 * T,
					$"V447.CONTINUA. anda alem do outro lado sem soltar o comando, corpo {onde}");
				_fase = 20;
				_espera = .45;
				break;
			case 20:
				GameServer.Instance!.PalcoV21_TirarOFigurante(_vizinho447);
				_vizinho447 = 0;
				GameServer.Instance!.CravarDeTeste(cli.LocalId, new Vec2(80, 80 - MoveRules.FeetOffsetY));
				_fase = 8;
				_espera = 0.7;
				break;

			case 8:
				cli.SendHabilidade("voar");
				_fase = 9;
				_espera = 1.5;
				break;

			case 9:
				Conferir(Voo.AtravessaCenario(mundo.AlturaDeTeste), $"V447.VOO. decolou antes da quina, altura {mundo.AlturaDeTeste:F1}");
				Foto447(mundo, "04-voo-partida");
				Input.ActionPress(Teclas.NomeNoMotor("move_left"));
				Input.ActionPress(Teclas.NomeNoMotor("move_up"));
				_fase = 10;
				_t = 0;
				break;

			case 10:
			{
				bool cruzou = onde.X > _larguraDoMapa / 2 && onde.Y > _larguraDoMapa / 2;
				if (!cruzou && _t < 7) break;
				Input.ActionRelease(Teclas.NomeNoMotor("move_left"));
				Input.ActionRelease(Teclas.NomeNoMotor("move_up"));
				Conferir(cruzou && Math.Abs(_larguraDoMapa - onde.X) < T && Math.Abs(_larguraDoMapa - onde.Y - MoveRules.FeetOffsetY) < T,
					$"V447.VOO. os dois eixos atravessam juntos sem saltar nenhuma celula, corpo {onde}");
				_fase = 11;
				_espera = 0.7;
				break;
			}

			case 11:
				Conferir(Voo.AtravessaCenario(mundo.AlturaDeTeste), $"V447.VOO. ficou no ar, altura {mundo.AlturaDeTeste:F1}");
				Acordo447(cli, onde);
				Foto447(mundo, "05-voo-quina", true);
				_fase = 21;
				_t = 0;
				break;
			case 21:
				if (_t < 1) { mundo.AndarDeTeste(new Vector2(-1, -1)); break; }
				mundo.PararDeTeste();
				if (GameServer.Instance!.PousarJuntoDeUmaRochaGrandeDeTeste(cli.LocalId) == null)
				{
					Conferir(false, "V447.GERADO. achar um planeta de dia e gravidade baixa");
					_fase = 16;
					break;
				}
				_t = 0;
				_fase = 12;
				_espera = 1.0;
				break;

			// (2026-12-18, o pedido 447) Conferir tambem a quina sudeste num mapa de outro tamanho gerado pela seed.
			case 12:
				if (cli.Zone.Kind != ZoneKey.KindProcedural || mundo.ZonaMontadaDeTeste != cli.Zone.Hash || mundo.Mapa447 == null)
				{
					if (_t < 12) break;
					Conferir(false, "V447.GERADO. o cliente montou o planeta da seed");
					_fase = 16;
					break;
				}
				GameServer.Instance!.CravarMeioDiaDaVariedade(cli.LocalId);
				GameServer.Instance!.PalcoV21_Ki(cli.LocalId, 1);
				if (!Voo.AtravessaCenario(mundo.AlturaDeTeste)) cli.SendHabilidade("voar");
				_fase = 13;
				_espera = 1.5;
				break;

			case 13:
				_larguraDoMapa = mundo.LarguraDoMapaDeTeste * T;
				Conferir(Voo.AtravessaCenario(mundo.AlturaDeTeste) && _larguraDoMapa > 0 && _larguraDoMapa < 500 * T,
					$"V447.GERADO. voando em {cli.Zone.Name}, largura {_larguraDoMapa}, altura {mundo.AlturaDeTeste:F1}");
				GameServer.Instance!.CravarDeTeste(cli.LocalId, new Vec2(_larguraDoMapa - 48, _larguraDoMapa - 48 - MoveRules.FeetOffsetY));
				_fase = 14;
				_espera = 1.2;
				break;

			case 14:
				Conferir(onde.DistanceTo(new Vector2(_larguraDoMapa - 48, _larguraDoMapa - 48 - MoveRules.FeetOffsetY)) < 2,
					$"V447.GERADO. chegou ao canto sudeste, corpo {onde}");
				Input.ActionPress(Teclas.NomeNoMotor("move_right"));
				Input.ActionPress(Teclas.NomeNoMotor("move_down"));
				_t = 0;
				_fase = 15;
				break;

			case 15:
			{
				bool cruzou = onde.X < _larguraDoMapa / 2 && onde.Y < _larguraDoMapa / 2;
				if (!cruzou && _t < 7) break;
				Input.ActionRelease(Teclas.NomeNoMotor("move_right"));
				Input.ActionRelease(Teclas.NomeNoMotor("move_down"));
				Conferir(cruzou && Math.Abs(onde.X) < T && Math.Abs(onde.Y + MoveRules.FeetOffsetY) < T,
					$"V447.GERADO. atravessou a quina do mapa da seed, corpo {onde}");
				_fase = 17;
				_espera = 0.9;
				break;
			}

			case 17:
			{
				int borda = mundo.LarguraDoMapaDeTeste - 1;
				Conferir(mundo.CelulaDesenhaDeTeste(0, 0) && mundo.CelulaDesenhaDeTeste(0, borda)
					&& mundo.CelulaDesenhaDeTeste(borda, 0) && mundo.CelulaDesenhaDeTeste(borda, borda),
					"V447.GERADO. os quatro cantos carregados ao mesmo tempo");
				Acordo447(cli, onde);
				Foto447(mundo, "06-voo-gerado");
				_fase = 16;
				break;
			}

			case 16:
				GameServer.Instance!.MoveToZone(cli.LocalId, ZoneKey.Premade("Earth"), new Vec2(6 * T, 2.5f * T - MoveRules.FeetOffsetY));
				_fase = 18;
				_espera = 1.0;
				break;

			case 18:
				SetProcess(false);
				GD.Print($"[travessia] ===== {_passaram} OK, {_falharam} FALHA(S) =====");
				break;
		}
	}
}
#endif
