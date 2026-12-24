using Godot;
using Jandirus.Core.Appearance;
using Jandirus.Core.World;
using Jandirus.Net;

namespace Jandirus.Client;

/// <summary>
/// O corpo visivel de um personagem: uma PILHA DE CAMADAS que consomem os SpriteFrames que o
/// Tools/AssetPipeline gerou a partir dos .dmi.
///
///     corpo  ->  roupa (ate 4)  ->  cabelo  ->  olhos
///
/// DUAS COISAS QUE PARECEM DETALHE E NAO SAO:
///
/// 1) AS CAMADAS ANDAM TRAVADAS NO MESMO QUADRO. Cada camada tem a folha completa (o .dmi de
///    roupa e de cabelo tem os mesmos estados do corpo), mas deixar cada AnimatedSprite2D
///    tocar sozinha faz elas comecarem em instantes diferentes e SAIREM DE FASE -- a camisa
///    andando fora do passo do corpo. So o CORPO toca; as outras copiam o quadro dele. E o
///    que o BYOND garantia com `VIS_INHERIT_ICON_STATE`.
///
/// 2) COR E SOMADA, NAO MULTIPLICADA. `modulate` multiplica, e os sprites JA VEM COLORIDOS:
///    multiplicar cabelo preto por preto da preto CHAPADO, sem os realces -- o cabelo vira
///    uma silhueta. O jogo usava `ICON_ADD`, que clareia sem apagar o desenho. Aqui isso e um
///    shader de 3 linhas, e cor nula = nao mexe em nada.
///
/// COMO O BYOND ANIMAVA: o estado de nome vazio (aqui "default") tem `movement = 1`, ou seja,
/// ele SO roda enquanto o personagem anda; parado, mostra o primeiro quadro. Os outros
/// estados (meditar, treinar, socar, voar) rodam sozinhos.
/// </summary>
public partial class CharacterVisual : Node2D
{
	/// <summary>
	/// O SHADER DE TODA CAMADA DO PERSONAGEM: a tinta do BYOND, os efeitos de impacto e as
	/// FERIDAS. Um arquivo `.gdshader` de verdade, e nao uma string aqui dentro.
	///
	/// ============================ POR QUE ARQUIVO, E NAO CONSTANTE ============================
	/// Ele era uma `const string` compilada junto. Funcionava -- e cobrava um preco alto pra quem
	/// AJUSTA o efeito: cada meio ponto de intensidade de sangue custava recompilar o C# e reabrir
	/// o jogo. Um efeito procedural nao se acerta lendo codigo, se acerta arrastando o valor e
	/// OLHANDO; foi assim que o dono acertou o do jogo anterior, e ele pediu o mesmo aqui.
	///
	/// Como `.gdshader`, o editor do Godot abre, mostra os uniformes num painel e a previa
	/// atualiza enquanto se arrasta -- exatamente o print que ele mandou de referencia.
	/// ==========================================================================================
	///
	/// CARREGADO UMA VEZ e compartilhado por todas as camadas de todos os personagens; cada
	/// camada tem so o seu `ShaderMaterial`, com os seus valores.
	/// </summary>
	private const string CaminhoDoShader = "res://Assets/Shaders/Personagem.gdshader";

	private static Shader? _shaderTinta;

	private static Shader ShaderTinta => _shaderTinta ??= Carregar();

	private static Shader Carregar()
	{
		if (ResourceLoader.Load<Shader>(CaminhoDoShader) is { } sh) return sh;

		// SEM O ARQUIVO O PERSONAGEM NAO E DESENHADO DIREITO -- a tinta e o que da cor de pele e
		// de cabelo. Um shader vazio deixaria o boneco na cor do arquivo bruto, e sem esta linha
		// ninguem saberia por que.
		GD.PushError($"[visual] nao achei {CaminhoDoShader} -- o personagem vai sair sem tinta nem ferida");
		return new Shader { Code = "shader_type canvas_item;" };
	}

	private readonly List<AnimatedSprite2D> _camadas = [];
	private AnimatedSprite2D? _corpo;

	// ============================ O COMPASSO DE CADA CAMADA ============================
	// O relogio desta classe (ver `_Process`) precisa, por camada, de tres coisas da animacao em que ela
	// esta: se a folha TEM essa animacao, quanto dura o ciclo e quando cada quadro acaba. Ele perguntava
	// tudo isso ao Godot em TODO QUADRO DE TELA, e cada pergunta fabrica lixo do pior tipo:
	//
	//   * ler `sprite.Animation` devolve um `StringName` NOVO a cada leitura;
	//   * entregar uma `string` onde o Godot quer um `StringName` (`HasAnimation`, `GetFrameCount`,
	//     `GetFrameDuration`, `GetAnimationSpeed`, `GetMeta`, `SetShaderParameter`) fabrica outro, por chamada;
	//   * e um `StringName` nao e um objeto so. O GodotSharp registra cada um numa tabela de descartaveis
	//     (um `WeakReference` e um no de dicionario) e ele tem FINALIZADOR: sao tres objetos que SOBREVIVEM
	//     a primeira coleta, porque so morrem depois de a thread de finalizacao rodar.
	//
	// MEDIDO em 2026-10-08 (`--diagcoletor`, 41 corpos na tela): 332 mil `StringName` por segundo, 40 MB/s
	// -- 97% de tudo o que o processo alocava --, e 13 dos 16 MB da geracao 0 sobrevivendo a cada coleta:
	// uma pausa de 38 a 44 ms a cada 0,37 s, mais de 10% do tempo com o jogo parado. E 3,4 dos 5 ms de
	// script de cada quadro.
	//
	// AGORA A RESPOSTA FICA GUARDADA POR CAMADA e so e relida quando o proprio sprite avisa que a animacao
	// ou a folha mudaram (`AnimationChanged` / `SpriteFramesChanged`) -- quem quer que as tenha trocado, por
	// este arquivo ou por fora dele. Os numeros sao os MESMOS do Godot, somados na MESMA ordem: nenhum
	// quadro de nenhuma camada muda.
	//
	// O QUE ELE SUPOE: que ninguem EDITA uma folha depois de vesti-la. Hoje toda `SpriteFrames` do jogo e um
	// `.tres` carregado e nenhuma linha do cliente chama `AddFrame`/`SetAnimationSpeed`; se um dia uma folha
	// for montada em codigo e mexida ja vestida, o sprite nao avisa (quem avisa e o `Changed` do recurso) e o
	// compasso ficaria com os tempos de antes.
	// ====================================================================================
	private sealed class Compasso
	{
		/// <summary>Falso = a animacao ou a folha mudaram desde a ultima leitura: reler antes de usar.</summary>
		public bool EmDia;

		/// <summary>
		/// A animacao em que o sprite esta, como o Godot a entregou na ultima leitura. Fica GUARDADA (e nao so os
		/// numeros dela) porque e com este objeto que se pergunta o resto a folha -- a textura do quadro, por
		/// exemplo -- sem fabricar outro `StringName`. Nula sem folha.
		/// </summary>
		public StringName? Animacao;

		/// <summary>A folha da camada tem a animacao em que o sprite esta.</summary>
		public bool TemAnimacao;

		public int Quadros;

		/// <summary>Duracao total da animacao, em segundos.</summary>
		public double Ciclo;

		/// <summary>O instante em que cada quadro ACABA, contado do comeco do ciclo, em segundos.</summary>
		public double[] Fim = [];

		/// <summary>
		/// Em que quadro a animacao esta no instante <paramref name="t"/>, RESPEITANDO a duracao
		/// de cada quadro.
		///
		/// Nao da pra dividir o ciclo em partes iguais: o estado parado do corpo tem `delay =
		/// 1,1,1,30`, ou seja tres quadros de 0,1s (a piscada) e um segurando 3 segundos (de pe,
		/// olhos abertos). Distribuindo linearmente, cada quadro ganhava 0,82s e a piscada virava
		/// camera lenta -- foi o que o dono viu como "quase 5 segundos por piscada".
		/// </summary>
		public int QuadroEm(double t)
		{
			if (Quadros <= 1) return 0;
			for (int i = 0; i < Quadros; i++)
				if (t < Fim[i]) return i;
			return Quadros - 1;
		}
	}

	private readonly System.Runtime.CompilerServices.ConditionalWeakTable<AnimatedSprite2D, Compasso> _compassos = new();

	/// <summary>
	/// DEFEITO INJETADO (bancada `--diagcoletor --coletordefeito relogio`): o compasso nunca vale. O relogio
	/// volta a perguntar a animacao e os tempos dela ao Godot em todo quadro, por camada, e o `StringName` de
	/// cada pergunta fica pro finalizador -- o custo que o compasso existe pra tirar. A regua da bancada tem
	/// que reprovar a cena.
	/// </summary>
	public static bool CompassoVencidoDeTeste;

	/// <summary>
	/// O compasso desta camada, em dia. Quem o mantem em dia sao os dois sinais do proprio sprite, ligados
	/// aqui na primeira vez que ele e pedido.
	/// </summary>
	private Compasso CompassoDe(AnimatedSprite2D s)
	{
		if (!_compassos.TryGetValue(s, out Compasso? c))
		{
			var novo = new Compasso();
			s.AnimationChanged += () => novo.EmDia = false;
			s.SpriteFramesChanged += () => novo.EmDia = false;
			_compassos.Add(s, novo);
			c = novo;
		}
		if (!c.EmDia || CompassoVencidoDeTeste) Reler(s, c);
		return c;
	}

	/// <summary>
	/// Le do Godot a animacao da camada e os tempos dela. As contas sao as do `SpriteFrames` (duracao do
	/// quadro sobre a velocidade da animacao), acumuladas do primeiro quadro pro ultimo.
	/// </summary>
	private static void Reler(AnimatedSprite2D s, Compasso c)
	{
		c.EmDia = true;
		c.TemAnimacao = false;
		c.Quadros = 0;
		c.Ciclo = 0;

		// O NOME DE ANTES E DEVOLVIDO NA HORA (`Dispose`), em vez de ficar pro finalizador -- o defeito injetado
		// e justamente deixa-lo ficar.
		if (!CompassoVencidoDeTeste) c.Animacao?.Dispose();
		c.Animacao = null;
		if (s.SpriteFrames is not { } f) return;

		// UMA leitura por troca de animacao, e o MESMO objeto serve a todas as perguntas: as de baixo e as de
		// quem pedir o compasso ate a proxima troca (`AtualizarCaixa`).
		StringName anim = s.Animation;
		c.Animacao = anim;
		if (!f.HasAnimation(anim)) return;

		int n = f.GetFrameCount(anim);
		double vel = Math.Max(f.GetAnimationSpeed(anim), 0.01);
		if (c.Fim.Length != n) c.Fim = new double[n];
		double total = 0;
		for (int i = 0; i < n; i++)
		{
			total += f.GetFrameDuration(anim, i) / vel;
			c.Fim[i] = total;
		}
		c.TemAnimacao = true;
		c.Quadros = n;
		c.Ciclo = total;
	}

	// OS NOMES QUE ESTE ARQUIVO ENTREGA AO GODOT POR QUADRO -- o impacto enquanto dura, o contorno da forma
	// enquanto a aura esta acesa, a caixa do quadro a cada troca dele, a meta que o relogio le. Um `StringName`
	// guardado por nome, pelo motivo do compasso: a `string` entregue no lugar fabricaria um a cada chamada.
	private static readonly StringName
		UniFlashCor = "flash_cor", UniContornoCor = "contorno_cor", UniFlash = "flash", UniAchatar = "achatar",
		UniEmpurrao = "empurrao", UniContorno = "contorno", UniAuraCor = "aura_cor", UniAura = "aura",
		UniQuadroMin = "quadro_min", UniQuadroMax = "quadro_max", MetaSync = "sync",
		UniFeridaModo = "ferida_modo", UniAmpSoltoTem = "amp_solto_tem", UniAmpSolto = "amp_solto", MetaSolto = "solto",
		UniKaioken = "kaioken", MetaSemRubro = "sem_rubro";

	/// <summary>
	/// A ANIMACAO QUE ESTA TOCANDO no corpo agora. So pras bancadas.
	///
	/// Existe porque "o personagem trocou pro sprite de voo?" nao se responde por foto: no teto o
	/// boneco tem tres pixels de tela. O nome da animacao responde sem ambiguidade.
	/// </summary>
	public string AnimacaoDeTeste => _corpo?.Animation.ToString() ?? "";
	public int QuadroDeTeste481 => _corpo?.Frame ?? 0;
	private AnimatedSprite2D? _cabelo, _olhos, _rabo;
	private readonly List<AnimatedSprite2D> _roupa = [];

	/// <summary>
	/// O sprite do RABO. E uma folha completa (walk/train/flight/ko nas quatro direcoes),
	/// entao ele anda travado no mesmo quadro do corpo como qualquer outra camada.
	/// </summary>
	public const string SpriteDoRabo = "res://Assets/Sprites/Clothes/Tail.tres";

	/// <summary>Este personagem tem rabo AGORA (o servidor manda; arrancar tira na hora).</summary>
	private bool _temRabo;
	// (2026-12-18, o pedido 437) A base da ficha e o membro vivo, mesmo que uma forma esconda a camada da cauda.
	private string _baseDoPainel = "";
	private bool _jovemDaFicha480;
	public bool Jovem480 => _jovemDaFicha480 && !Pelagem480;
	private bool _pelagemSeparada480;
	private bool Pelagem480 => _pelagemSeparada480 && _simboloDoCorpo == Jandirus.Core.Forms.CorpoDeForma.Ssj4;
	private bool CaudaNaFolha480 => !Pelagem480 && Jandirus.Core.Forms.Catalogo.FolhaTrazORabo(_simboloDoCorpo);
	private bool CaudaDaPelagem480 => Pelagem480 && (_racaDaFicha is "Saiyan" or "Halfbreed" || _temRabo);
	private const string VermelhoDaPelagem480 = "990000";
	// (2026-12-23, o pedido 481) No Super Saiyajin 4 a roupa acima da cintura some, e volta ao sair da forma. Ver `Geracoes480.PecasDeBaixo`.
	private bool SemCima481 => Pelagem480 && Novo480 && !RoupaDeCimaNoSsj4DeTeste;
	/// <summary>DEFEITO INJETADO (`--geracoes480`): a roupa inteira continua no corpo do Super Saiyajin 4. Falso em jogo, sempre.</summary>
	public static bool RoupaDeCimaNoSsj4DeTeste;
	// (2026-12-22, o pedido 481) O golpe da vez: 0 soco, 1 soco de esquerda, 2 chute, 3 chute de esquerda. So muda quando quem golpeia diz qual foi.
	private int _golpe480;
	public int ProximoGolpe() => Protocol.ProximoGolpe(_golpe480, _temFeridas ? _feridas.Amputados : default);
	// (2026-12-21, o pedido 480) Na Forma Pura a silhueta pequena acompanha o Kid Buu. Ao sair, vale de novo o corpo da ficha.
	private string FolhaDoPainel480 => _simboloDoCorpo == Jandirus.Core.Forms.CorpoDeForma.MajinPuro && CorpoDaFormaSubstitui
		? FolhaVestidaNaForma : Geracoes480.ParaPainel(_baseDoPainel, Jovem480);
	internal (string Folha, bool Saiyajin, bool Cauda) BaseDoPainel => (FolhaDoPainel480, _racaDaFicha is "Saiyan" or "Halfbreed", _temRabo || CaudaDaPelagem480);

	private Facing _facing = Facing.South;
	private bool _moving;
	private string _state = "default";

	/// <summary>
	/// A FAMILIA DE POSE do momento. O ciclo de caminhada e um estado SEPARADO do parado --
	/// no .dmi sao dois estados de nome vazio, um marcado com `movement = 1` (a caminhada) e
	/// outro sem (a pose parada, que tem animacao propria: no corpo sao 4 quadros com o
	/// ultimo segurando 30 decimos, uma respiracao). O BYOND trocava entre os dois sozinho
	/// conforme o mob andava, e e o que se faz aqui.
	/// </summary>
	private string Familia()
	{
		if (_emEnrage) return "enrage";
		// O SOCO QUE JA TOCOU volta a ser o corpo parado ou andando -- ver `_flickAcabou`. NO AR, volta ao VOO (ver `EmVoo`).
		string estado = _flickAcabou ? (_emVoo && !SocoVoltaAndandoNoArDeTeste ? "flight" : "default") : _state;
		if (estado == "attack" && PoseNova481)
			return _golpe480 switch { 1 => "lpunch", 2 => "kick", 3 => "lkick", _ => "attack" };
		// (2026-12-23, o pedido 481) A GUARDA NA FOLHA ANTIGA: o corpo segue parado, andando ou voando, como sempre foi. So a do Oozaru tem o quadro, e
		// o jogo nunca o usou. A troca e feita AQUI porque o relogio dos quadros tambem pergunta a familia: com "block" ele prendia as pernas de quem
		// andava defendendo.
		if (estado == "block" && !PoseNova481 && !GuardaPresaDeTeste) estado = _emVoo ? "flight" : "default";
		// (2026-12-22, o pedido 481) A TECLA C -- o dono: *"Ao apertar C use os frames de powerup"*. So de quem esta parado, no chao ou no ar: quem
		// anda ou plana carregando segue no passo. Na cena de forma quem manda na pose e a cena, e a folha antiga nao tem o quadro. E quem um golpe
		// esta levando voa, mesmo com a tecla presa: a carga volta no pouso.
		if (_reunindo481 && !_moving && !_travado && (_rumoDoCorpo481 == null || CargaNoArremessoDeTeste == 1) && PoseNova481
			&& estado is "default" or "flight" && !SemPowerupDeTeste) return "powerup";
		return estado == "default" ? (_moving ? "walk" : "default") : estado;
	}

	public override void _Ready()
	{
		Garantir();
		Aplicar(force: true);
	}

	/// <summary>A camada do corpo tem que existir antes de qualquer coisa ser vestida.</summary>
	private void Garantir() => _corpo ??= NovaCamada(0);

	/// <summary>
	/// O ENSAIO DO LOBBY (ver `Aquecimento.AtosDoCorpo`): um boneco de verdade -- o mesmo node, o mesmo
	/// <see cref="_Ready"/>, a mesma camada com o mesmo material (<see cref="NovaCamada"/>) -- parado num palco fora da
	/// tela, do lado escuro e do lado iluminado dele, pra as DUAS pipelines do `Personagem.gdshader` serem montadas
	/// ALI: a do boneco sem luz, que sem isto nasce no quadro em que o primeiro corpo aparece, e a do boneco COM luz em
	/// cima, que nascia no quadro em que a primeira luz alcancava um corpo -- de noite, a luz de ki do primeiro tiro,
	/// no meio da luta; ou a primeira fogueira, a primeira aura acesa ao lado, o primeiro teto com luz.
	///
	/// MEDIDO em 2026-10-09 pela `--diagestouro`, o desenho do quadro em que a primeira luz alcanca o corpo, com uma
	/// pipeline montada nele: 1,2 ms com o cache de shader do DRIVER de video quente; com ele frio (`--driverfrio
	/// Personagem`), 101 a 106 ms de noite, na primeira bola de ki (seis corridas; o quadro inteiro, 110 a 120), e 101 de
	/// dia, com uma luz acesa em cima do boneco (`--temas --raioscomluz`, uma). DEPOIS: nenhuma pipeline nasce no
	/// quadro, e o desenho dele custa 0,3 a 0,5 ms com o driver quente e com ele frio. (No lobby, o quadro do ato custa
	/// 60 ms com o driver quente e 213 com ele frio.)
	///
	/// COM UMA FOLHA DE MENTIRA, de um quadro branco so (<see cref="FolhaDoEnsaio"/>): a pipeline e do shader e do
	/// jeito de desenhar, e nao da textura -- e a folha de um corpo de verdade ou depende de quem entrou (que e o que
	/// o aquecimento nao sabe) ou esta na segunda fila dele, ainda na thread de carga quando o ensaio roda (e pedir ao
	/// `ResourceLoader` um arquivo que esta no ar e o travamento do cabecalho do `Aquecimento`). Morre com o palco.
	/// </summary>
	public static void Ensaiar(Node2D pai, Vector2 onde) => PorOBonecoDoEnsaio(pai, onde, "BonecoDoEnsaio");

	/// <summary>
	/// O BONECO DO ENSAIO, filho de <paramref name="pai"/> e com o nome que quem chama pedir: o do ato do corpo
	/// (<see cref="Ensaiar"/>), e o que a miragem do Zanzoken fotografa no ato dela (`Zanzoken.Ensaiar`: a miragem e a
	/// foto da pilha de um boneco chamado `Visual`, e por isso o nome vem de fora).
	/// </summary>
	public static void PorOBonecoDoEnsaio(Node pai, Vector2 onde, string nome)
	{
		var boneco = new CharacterVisual { Name = nome, Position = onde };
		pai.AddChild(boneco);   // o `_Ready` de producao: e nele que a camada do corpo nasce, com o material dela
		if (boneco._corpo is not { } corpo) return;
		corpo.SpriteFrames = FolhaDoEnsaio();
		boneco.Aplicar(force: true);
	}

	/// <summary>
	/// A folha do boneco do ensaio: uma animacao so -- a pose parada virada pro sul, que e a que um corpo recem-nascido
	/// escolhe (<see cref="Escolher"/>) -- com um quadro so, branco, do tamanho de um tile. Feita na memoria.
	/// </summary>
	private static SpriteFrames FolhaDoEnsaio()
	{
		const string parado = "default_south";
		Image img = Image.CreateEmpty(Celula, Celula, false, Image.Format.Rgba8);
		img.Fill(Colors.White);
		var folha = new SpriteFrames();
		folha.AddAnimation(parado);
		folha.AddFrame(parado, ImageTexture.CreateFromImage(img));
		return folha;
	}

	/// <summary>
	/// Uma camada nova. <paramref name="ordem"/> e a posicao dela na PILHA do personagem
	/// (corpo 0, forma 1, roupa 2.., cabelo 10, olhos 11, cauda e capa em Reordenar) -- e nao um z_index.
	///
	/// POR QUE NAO E MAIS z_index. O mundo passou a ordenar por Y, e no Godot o z_index vence
	/// a ordenacao por Y sempre: quem esta em z 10 desenha depois de TUDO que esta em z 0,
	/// esteja onde estiver. Com o cabelo em 10 e as arvores em 0, o corpo sumia atras da
	/// arvore e o cabelo continuava aparecendo por cima dela -- o personagem virava um tufo de
	/// cabelo flutuando na copa.
	///
	/// Agora todas as camadas ficam em z 0 e a pilha e a ORDEM NA ARVORE de nodes (ver
	/// <see cref="Reordenar"/>). Assim o personagem inteiro ocupa um unico degrau de z e o Y
	/// decide, que era a intencao desde o comeco.
	///
	/// <paramref name="doPersonagem"/> (2026-12-01, o pedido 279): a camada e o personagem (o corpo, o cabelo, a roupa, o que ele usa) e
	/// avermelha com o Kaio-ken, ou e coisa por cima ou por baixo dele (o efeito da forma, a aureola, o barco) e nao avermelha nunca.
	/// Ver <see cref="Kaioken"/>.
	/// </summary>
	private AnimatedSprite2D NovaCamada(int ordem, bool doPersonagem = true)
	{
		var s = new AnimatedSprite2D
		{
			Centered = true,
			Material = new ShaderMaterial { Shader = ShaderTinta },
		};
		s.SetMeta("ordem", ordem);

		// A CAIXA DO QUADRO TEM QUE ACOMPANHAR A ANIMACAO.
		//
		// O shader de ferida divide o corpo em faixas (cabeca em cima, pernas embaixo) e pra isso
		// precisa do UV DO QUADRO -- mas `UV` cobre a FOLHA inteira, e cada pose mora num
		// retangulo diferente dela. Sem reenviar a caixa a cada troca de quadro, as faixas ficariam
		// travadas no primeiro quadro e a ferida escorreria pelo corpo enquanto o boneco anda.
		//
		// Pelo SINAL, e nao por quadro de render: `FrameChanged` dispara quando a pose troca de
		// verdade (~5-10 Hz), e nao 60 vezes por segundo pra reescrever o mesmo valor.
		//
		// O COMPASSO NASCE ANTES, E A ORDEM E A REGRA: o Godot chama os ouvintes de um sinal na ordem em que
		// foram ligados, e o `AtualizarCaixa` le a animacao do compasso -- entao quem VENCE o compasso (ligado
		// dentro do `CompassoDe`) tem que ouvir o `AnimationChanged` antes de quem o le.
		CompassoDe(s);
		s.FrameChanged += () => AtualizarCaixa(s);
		s.AnimationChanged += () => AtualizarCaixa(s);

		// A CAMADA QUE NASCE DENTRO DE UMA FORMA QUE ESTICA O CORPO ja nasce esticada -- ver `AplicarOPorte`.
		if (!Mathf.IsEqualApprox(_porte, 1f)) PorNoPorte(s);

		// (2026-12-01, o pedido 279) E A QUE NASCE COM O KAIO-KEN ACESO JA NASCE AVERMELHADA (o scouter posto no meio da luta, o rabo
		// que rebrota) -- menos a que nao e do personagem, que nasce marcada pra nunca levar o rubro. Ver `Kaioken`.
		if (!doPersonagem) s.SetMeta(MetaSemRubro, true);
		else if (_noKaioken) Avermelhar(s);

		AddChild(s);
		_camadas.Add(s);
		return s;
	}

	/// <summary>Manda pro shader onde este quadro comeca e acaba dentro da folha.</summary>
	private void AtualizarCaixa(AnimatedSprite2D s)
	{
		if (!IsInstanceValid(s) || s.Material is not ShaderMaterial m) return;
		if (s.SpriteFrames is not { } sf) return;

		// A ANIMACAO VEM DO COMPASSO, e nao de uma leitura nova de `s.Animation`: cada leitura fabrica um
		// `StringName`, e isto roda a cada troca de quadro de cada camada de cada corpo.
		Compasso c = CompassoDe(s);
		int quadro = s.Frame;
		if (!c.TemAnimacao || c.Animacao is not { } anim || quadro < 0 || quadro >= c.Quadros) return;

		Texture2D? tex = sf.GetFrameTexture(anim, quadro);
		(Vector2 min, Vector2 max) = BorraoDirecional.Caixa(tex);
		m.SetShaderParameter(UniQuadroMin, min);
		m.SetShaderParameter(UniQuadroMax, max);
		AtualizarSoltos(s, m, tex);
	}

	/// <summary>
	/// ============================ O PEDACO QUE O CORTE SOLTA SOME JUNTO (dono, 2026-10-19) ============================
	/// O corte de membro do shader e por FAIXA (medida no corpo de gente), e nas folhas de outra proporcao a faixa atravessa
	/// o que nao e o membro: o rabo do Frost Demon passa pela lateral e pelo chao, e perder a perna (ou o braco do lado do
	/// rabo) deixava o resto do rabo FLUTUANDO -- conta de papel nas 49 folhas do Frost: pedaco solto em 21, ate 39 pixels. O
	/// dono escolheu que o pedaco some junto com o membro (e vai desenhar, um dia, a mascara de membro de cada folha).
	///
	/// AQUI, E SO AQUI: este metodo roda a cada troca de quadro e de pose (os sinais da camada) e no fim de toda ferida
	/// aplicada (`AplicarFerida`), que sao as tres coisas de que o pedaco solto depende -- o desenho do quadro, o membro
	/// arrancado e o lado da imagem em que ele cai. A virada troca o lado junto com a animacao (`SetMotion` escreve o
	/// `_facing` antes do `Aplicar`), entao ela passa pelo sinal tambem -- menos nas poses de uma direcao so (`ko`, `kb`,
	/// `meditate`), em que a mascara espera a proxima troca de quadro. A conta e da <see cref="PedacosSoltos"/>.
	///
	/// So escreve no material de quem tem ou TEVE mascara (a marca `MetaSolto`): sem membro arrancado, o metodo custa uma
	/// pergunta por troca de quadro.
	/// ================================================================================================================
	/// </summary>
	private void AtualizarSoltos(AnimatedSprite2D s, ShaderMaterial m, Texture2D? quadro)
	{
		ImageTexture? mascara = null;
		if (!PedacoSoltoFicaDeTeste && quadro != null && _temFeridas && _feridas.Amputados != Jandirus.Core.Combat.MascaraDeFeridas.Membro.Nenhum
			&& m.GetShaderParameter(UniFeridaModo).AsInt32() > 0)
		{
			(Vector2 braco, Vector2 perna) = LadosDaAmputacao();
			bool nova = s.SpriteFrames?.HasMeta("g480") == true && !MembrosPorFaixaDeTeste;
			// DEITADO PELA POSE DO CORPO, e nao pelo `_deitadoEnviado`: o `Aplicar` troca a animacao das camadas (e o sinal
			// chega aqui) ANTES de avisar o shader que o corpo deitou (`AvisarSeDeitado`, no fim dele).
			var dono = (CorpoDaFormaQueSeFere ?? _corpo)?.SpriteFrames;
			mascara = nova ? PedacosSoltos.DaBaseNova(quadro, dono, Geracoes480.Membros(RoupaPequena480, dono).Pontos, _feridas.AmputadosBruto)
				: PedacosSoltos.Mascara(quadro, braco, perna, PoseDeitada(_corpo?.Animation.ToString()));
		}
		bool tinha = s.HasMeta(MetaSolto);
		if (mascara == null && !tinha) return;
		if (mascara == null) s.RemoveMeta(MetaSolto); else s.SetMeta(MetaSolto, true);
		m.SetShaderParameter(UniAmpSoltoTem, mascara != null);
		m.SetShaderParameter(UniAmpSolto, mascara!);   // (nula de proposito: solta a mascara do membro que voltou)
	}

	/// <summary>
	/// DEFEITO INJETADO (robo `--diagferidafrost`): o pedaco que o corte de membro solta do corpo fica na tela, flutuando -- o
	/// jogo de antes. Lido pelo <see cref="AtualizarSoltos"/>. Falso em jogo, sempre.
	/// </summary>
	public static bool PedacoSoltoFicaDeTeste;

	// (2026-12-18, o pedido 442) As folhas cobrem a cabeca inteira nas quatro direcoes.
	// Bone, turbante, oculos e mascaras parciais ficam na ordem original. O penteado continua na ficha e no mesmo node.
	private bool _cabeloCoberto442;
	private const string Pasta442 = "res://Assets/Sprites/Clothes/";
	private static bool Fechada442(string folha) => folha is
		// (2026-12-18, o pedido 444) O chapeu verde e a unica excecao entre os cinco chapeus.
		Pasta442 + "Clothes_Heros_Hat.tres" or
		Pasta442 + "BobaFett.tres" or Pasta442 + "Clothes Helmet.tres" or Pasta442 + "ClothesAssassin.tres"
		or Pasta442 + "ClothesNaraku.tres" or Pasta442 + "Clothes_CelesRobe.tres" or Pasta442 + "Clothes_Hood.tres"
		or Pasta442 + "Clothes_Hooded Cloak 2.tres" or Pasta442 + "Clothes_HoodedCloak.tres"
		or Pasta442 + "Clothes_WhiteandRedMask.tres" or Pasta442 + "Clothing_WhiteandRedMask.tres"
		or Pasta442 + "DarkJango.tres" or Pasta442 + "Mandalorianhelmet.tres" or Pasta442 + "PredatorMask.tres"
		or Pasta442 + "spacesuit.tres" or Pasta442 + "TechHelm(1).tres" or Pasta442 + "Armor/Mandalorian/Boba Fett.tres"
		or Pasta442 + "Armor/Mandalorian/Dark Jango.tres" or Pasta442 + "Armor/Mandalorian/Mandalorian helmet.tres";

	private static bool Chapeu442(string folha) => folha is
		Pasta442 + "ClothesPimpHat.tres" or Pasta442 + "Clothes_Heros_Hat.tres" or Pasta442 + "Clothes_pantsuhat.tres"
		or Pasta442 + "Hat.tres" or Pasta442 + "Marisa Hat.tres";

	/// <summary>
	/// Poe as camadas na arvore na ordem da pilha.
	///
	/// (2026-12-18, o pedido 440) Na pilha do personagem a cauda comum cobre a roupa, mas nao a capa.
	/// A chave preserva os numeros de cada camada e mantem as capas na ordem em que foram vestidas.
	/// O vulto copia esta mesma lista. No SSJ4 a pelagem fica abaixo das roupas e a cauda segue a mesma ordem da base.
	/// </summary>
	private void Reordenar()
	{
		// a lista pode ter camada que ja saiu da arvore numa troca de aparencia
		_camadas.RemoveAll(s => !IsInstanceValid(s));
		bool caudaComum = _rabo != null && !CaudaNaFolha480;
		// O brilho de uma fusão acompanha o contorno. Os efeitos de cena continuam à frente.
		bool haloFusao = _fusao != null && _efeitosDaForma480 > 0 && Novo480;
		(int Camada, int Dentro) Chave(AnimatedSprite2D s)
		{
			int ordem = s.GetMeta("ordem", 0).AsInt32();
			if (haloFusao && ordem == OrdemDaColada)
			{
				int indice = _coladas.IndexOf(s);
				if (indice >= 0 && indice < _efeitosDaForma480) return (-1, indice);
			}
			// Mesmo degrau do cabelo, depois dele. Manter a ordem escolhida dentro do grupo.
			if (ordem is >= 2 and <= 5 && Chapeu442(s.GetMeta("src", "").AsString())) return (10, 1 + ordem);
			if (caudaComum)
			{
				// Depois da faixa (9), antes do cabelo (10). Nao mudar o ZIndex, que tiraria o rabo de tras das arvores.
				if (ReferenceEquals(s, _rabo)) return (9, 1);
				if (EhCapa(s)) return (9, 2 + ordem);
			}
			return (ordem, 0);
		}
		_camadas.Sort((a, b) => Chave(a).CompareTo(Chave(b)));
		for (int i = 0; i < _camadas.Count; i++) MoveChild(_camadas[i], i);
	}

	/// <summary>
	/// Tira a camada de cena AGORA e so depois marca pra liberar.
	///
	/// `QueueFree` sozinho deixa o node na arvore ate o fim do quadro -- e o <see cref="Reordenar"/>
	/// do mesmo quadro contaria com ele nos indices, embaralhando as camadas vivas.
	/// </summary>
	private void Descartar(AnimatedSprite2D s)
	{
		_camadas.Remove(s);
		RemoveChild(s);
		s.QueueFree();
	}

	/// <summary>
	/// ============================ O CABELO, O RABO E OS OLHOS DA FORMA, NUM LUGAR SO ============================
	/// Passar `null` desfaz tudo e devolve o personagem ao que ele era.
	///
	/// (O OLHO ENTROU DEPOIS e o nome do metodo ficou -- ele e o CANAL que a bancada vigia por nome
	/// (`RoboDeForma`, "o `Vestir` continua escrevendo os seis canais"), e no DM ele tambem e uma
	/// coisa so: `AddHair()` e o `ui_apply_eyes()` saem do MESMO `Buff()`, `UltraInstinct.dm:481-482`.)
	///
	/// ============================ POR QUE UMA ENTRADA E NAO TRES CHAMADAS ============================
	/// Vestir a forma no cabelo sao TRES decisoes que tem que concordar -- qual sprite, se pinta, e o
	/// que o rabo faz --, e ate aqui elas viviam soltas em dois chamadores (`World.VestirAFormaSemCena`
	/// e `Transformacao.Vestir`) mais o beat do piscar. Duas delas ja tinham sido escritas na ordem
	/// errada uma vez (o comentario de `Transformacao.Vestir` conta o caso), e a terceira -- a tinta --
	/// nem existia.
	///
	/// Com uma entrada so, quem chama diz **qual forma** e nao **o que fazer**, e a regra
	/// (`Catalogo.ModoDoCabelo`) tem um leitor unico. Acrescentar um modo novo passa a ser uma linha
	/// no Core, e nao uma cacada por chamadores.
	/// ==========================================================================================
	/// </summary>
	public void VestirCabeloDaForma(Jandirus.Core.Forms.FormaDef? d) => VestirCabeloComDominio(d, _dominouAForma);

	// (2026-12-21, o pedido 477) As previas podem mostrar um dominio sem escrever no estado do mundo.
	internal void VestirCabeloComDominio(Jandirus.Core.Forms.FormaDef? d, bool dominada)
	{
		// GUARDA A FORMA ANTES DE QUALQUER COISA -- ver `_formaVestida`. E o que deixa a cor do olho
		// responder a uma virada de POSSE que chegue no meio da forma, sem revestir o corpo inteiro.
		_formaVestida = d;

		// A PELE E O PORTE DA FORMA, ANTES DE QUALQUER `return` deste metodo (o ramo da fusao sai cedo): o Orange
		// pinta o corpo inteiro e o estica -- ver `PintarCorpo` e `AplicarOPorte`. Pra toda outra forma as duas
		// chamadas reescrevem o que ja estava.
		PintarCorpo();
		AplicarOPorte();

		Jandirus.Core.Forms.ModoDoCabelo modo = Jandirus.Core.Forms.Catalogo.ModoDoCabelo(d);

		// O SPRITE PRIMEIRO. A tinta mora no MATERIAL e o `CabeloDaForma` troca so a FOLHA, entao a
		// ordem nao muda o pixel hoje -- mas o `TrocarOuTingir` PERGUNTA se a troca aconteceu, e pra
		// isso ela precisa ja ter acontecido.
		//
		// SUFIXO VAZIO NOS MODOS QUE NAO TROCAM, e nao "nao chamar": o `CabeloDaForma("")` e o que
		// devolve o penteado do jogador (o `RemoveHair()` + `/hairs/hair` do DM). Pular a chamada
		// deixaria o cabelo da forma ANTERIOR na cabeca -- o tombo do `ussj_saved_icon`.
		// (QUAIS modos trocam a folha, e com que sufixo, mora no `SufixoQueAFormaPede`: a cinematica faz a mesma
		// pergunta antes da hora, pra trazer a folha do disco sem parar o quadro em que ela e vestida.)
		//
		// O SUFIXO SAI DO CORE E NAO DO CAMPO CRU, e a diferenca e o Grade 4: o SSJ1 a 100% de
		// maestria pede `SSjFP` em vez de `SSj` (ver `Catalogo.SufixoDoCabeloDe`). Ler `d.SufixoDoCabelo`
		// aqui era o ultimo dos dois lugares onde o pedido do `fp` morria -- o outro era o catalogo,
		// que nunca escreveu esse sufixo em entrada nenhuma.
		string sufixo = SufixoQueAFormaPede(modo, d, dominada);
		bool trocou = CabeloDaForma(sufixo);
		// Mesmo com a cabeça coberta ou sem corte escolhido, a cauda acompanha a forma.
		// (2026-12-23, o pedido 481) Nestas tres ultimas a folha entra como foi desenhada, e em 12 cortes ela ja e do ouro quente: a cauda vai junto.
		_ouroCauda480 = d?.Id is "grade2" or "grade3" or "ssj2" or "ssj3" || d?.Id == "ssj1" && !dominada
			|| trocou && d?.Id is "future_ssj" or "c_type" or "primal_c_type" && Cabelos480.JaVemQuente(FolhaDoCorte480(_cabeloAtual!));

		// A TINTA. No `TrocarOuTingir` ela e ALTERNATIVA e nao acumulo -- ver o enum: quem ganhou a
		// arte propria do Ultra Instinct nao recebe prata por cima dela.
		bool pinta = modo switch
		{
			Jandirus.Core.Forms.ModoDoCabelo.Tingir           => true,
			Jandirus.Core.Forms.ModoDoCabelo.TrocarETingir    => true,
			Jandirus.Core.Forms.ModoDoCabelo.TrocarERecolorir => true,
			Jandirus.Core.Forms.ModoDoCabelo.TrocarOuTingir   => !trocou,
			_ => false,
		};
		// ============================ SOMAR OU SUBSTITUIR DEPENDE DO SPRITE, E NAO DA FORMA ============================
		// Era `modo == TrocarERecolorir` -- so o Beast em MATIZ, todo o resto em soma. Isso partia do
		// pressuposto de que a tinta sempre cai num molde ESCURO, e a soma so funciona nesse caso.
		// Medido: os penteados base sao pretos (`Hair_Goku.png` tem `#000000` como tom dominante) --
		// e ali a soma e mesmo a operacao certa, e e o `ICON_ADD` do DM.
		//
		// Mas quando a forma TROCA o sprite, o que entra e sempre a arte de Super Saiyajin, que ja e
		// DOURADA (`#948c08`, `#c6b508`, `#f7de29`, `#f7ef94` -- os mesmos quatro tons em todas as 57
		// variantes). Somar azul em dourado nao da azul: da BRANCO, e foi o defeito que o dono relatou
		// nos dois lados ao mesmo tempo ("aplicar azul por cima esta dando branco", "o cabelo do Rose
		// esta loiro"). A conta esta escrita em `Catalogo.AzulDoCabeloDivino`.
		//
		// A REGRA DERIVADA, e ela nao precisa de campo novo: **matiz quando a tinta cai num sprite que
		// a FORMA trouxe** (`trocou`), soma quando ela cai no penteado do jogador. Isso pega sozinho o
		// Blue, o Rose e as duas linhas Legendary; deixa de fora o SSG, o Ultra Ego e o Ultra Instinct
		// sem penteado proprio (que pintam a base preta e por isso somam); e o Beast continua em matiz
		// porque ele tambem troca -- o `TrocarERecolorir` deixou de ser a causa e virou consequencia.
		//
		// (A operacao pertence ao SPRITE e nao a forma, e o DM diz o mesmo: `SaiyanObjects.dm:12`
		// ESCURECE o cabelo de SSJ antes de somar, justamente porque somar naquela arte nao bastava.
		// Ver o `<remarks>` de `AzulDoCabeloDivino` pra o porque de portar aquele passo tambem nao
		// resolver -- ele troca branco por ciano.)
		// ==========================================================================================================
		// ============================ A DANCA PINTA O SSJ4 DE VERMELHO, E ELA VEM ANTES DE TUDO ============================
		// Pedido do dono, na segunda versao dele: *"o ssj4 (e suas variantes) quando esta na fusao potara,
		// o cabelo nao fica vermelho e sim na cor normal de cabelo q seria se n fosse uma fusao, so a
		// fusao metamoro/danca q muda a cor do cabelo no ssj4"*. A folha ja foi trocada la em cima
		// (`CabelosDeForma` recebe o tipo da fusao e devolve a do Gogeta pra TODAS elas -- o dono falou de
		// COR, e a cabeca da fusao continua sendo a mesma); o que muda por tipo e a tinta.
		//
		// O SSJ4 da Potara usa a cor natural do cabelo. A cauda vermelha e comum as duas fusoes.
		// ELA NAO PASSA PELO `ModoDoCabelo`, e nao e atalho: aquele enum e derivado da FORMA
		// (`Catalogo.CorDoCabelo(d)`), e a forma aqui e o SSJ4 -- que **nao tinge cabelo de ninguem**
		// ("nenhum Super Saiyajin do jogo ganha tinta", e o `CorDoCabelo` devolve nulo pros seis SSJ4).
		// Quem pinta e o CORPO, e essa e exatamente a diferenca que o `_ehFusao` carrega.
		//
		// **E ELA SOMA, EM VEZ DE MATIZAR** -- a regra derivada do bloco acima (`matiz: trocou`) estaria
		// ERRADA aqui, e o porque esta medido em `Fusao.VermelhoDoCabeloDaFusao`: aquela regra parte de
		// que todo sprite trazido por forma e a arte DOURADA de Super Saiyajin, e a folha do SSJ4 e
		// ESCURA (piso `#080808` em 47% dos pixels). Em matiz o piso sairia a 6,3% da tinta -- preto.
		// ==========================================================================================================
		if (_fusao is { } tipoDaFusao
			&& Jandirus.Core.Social.Fusao.TintaDoCabeloDaFusao(tipoDaFusao, sufixo) is { } cf)
		{
			TingirCabelo(new Color(cf), matiz: false);
			PintarRabo(d);
			TingirOlhos(CorDoOlho481(d) is { } cof ? new Color(cof) : null);
			return;
		}

		// (2026-10-13) O PENTEADO SEM A ARTE DA FORMA GANHA O DOURADO DELA: a forma pediu a folha de Super Saiyajin e
		// este penteado nao tem a variante -- ver `Catalogo.CorDoCabeloSemArte`. SOMA, e nao matiz: a tinta cai no
		// penteado do jogador (a regra derivada do bloco de cima).
		if (_ouro477)
			TingirCabelo(null, matiz: false);
		else if (!trocou && sufixo.Length > 0 && Jandirus.Core.Forms.Catalogo.CorDoCabeloSemArte(d) is { } dourado)
			TingirCabelo(new Color(dourado), matiz: false);
		else
			TingirCabelo(pinta && Jandirus.Core.Forms.Catalogo.CorDoCabelo(d) is { } ch ? new Color(ch) : null,
						 matiz: trocou);

		PintarRabo(d);

		// ============================ OS OLHOS ============================
		// Ver `Catalogo.CorDoOlho` pra a tabela inteira. UMA linha de codigo pra nove cores, e ela nao
		// mudou quando o eixo saiu de "so o Ultra Instinct" pra "quase toda forma": a camada de olhos
		// ja existia, o canal ja existia, e "sem iris" acabou sendo mais uma COR (o branco da
		// esclerotica do corpo) e nao um estado novo -- a conta esta la.
		//
		// E POR ISSO NAO HA `Esconder` AQUI. Some-la seria o caminho obvio pra "olhos brancos, sem
		// iris" e faria o contrario do pedido: a camada e a iris, e o corpo desenha uma iris AZUL
		// embaixo dela. Esconder revelaria uma iris; pintar de `fcfdfd` e o que apaga.
		//
		// O `_semRedeas` ENTRA AQUI e nao numa segunda chamada: o branco sem iris deixou de ser a cor
		// da linha Legendary e virou a cor de um corpo que a FURIA esta dirigindo (ver
		// `Catalogo.CorDoOlho(d, semRedeas)`). Quem chega numa zona onde alguem ja esta possuido veste
		// o olho certo por esta linha, e nao por um remendo depois.
		TingirOlhos(CorDoOlho481(d) is { } co ? new Color(co) : null);
	}

	/// <summary>
	/// O SUFIXO DE PENTEADO QUE ESTA FORMA PEDE A ESTE CORPO -- vazio nos modos que nao trocam a folha (os que so
	/// tingem, e os que nao mexem no cabelo). O dominio da forma entra na conta: ver <see cref="_dominouAForma"/>.
	/// </summary>
	private static string SufixoQueAFormaPede(Jandirus.Core.Forms.ModoDoCabelo modo, Jandirus.Core.Forms.FormaDef? d, bool dominada) =>
		modo is Jandirus.Core.Forms.ModoDoCabelo.Trocar
			 or Jandirus.Core.Forms.ModoDoCabelo.TrocarETingir
			 or Jandirus.Core.Forms.ModoDoCabelo.TrocarOuTingir
			 or Jandirus.Core.Forms.ModoDoCabelo.TrocarERecolorir
			? Jandirus.Core.Forms.Catalogo.SufixoDoCabeloDe(d, dominada) : "";

	/// <summary>
	/// ============================ AS FOLHAS QUE VESTIR ESTA FORMA VAI PEDIR A ESTE CORPO ============================
	/// O corpo proprio, o penteado e as coladas -- na ordem em que o `Transformacao.Vestir` os pede, e pelos MESMOS
	/// tres resolvedores que o <see cref="CorpoDaForma(Jandirus.Core.Forms.CorpoDeForma)"/>, o
	/// <see cref="CabeloDaForma"/> e o <see cref="ColadasDaForma"/> usam na hora de vestir. Quem pergunta e a
	/// cinematica, que conhece a forma segundos antes do beat que a veste e pede as folhas a thread de carga
	/// (`Transformacao.AdiantarAsFolhasDaForma`).
	///
	/// A RESPOSTA E DESTE CORPO, e por isso nao da pra traze-las no lobby: o penteado sai do cabelo da ficha (e do
	/// sexo, e de ser fusao), o corpo musculoso sai da pele, os do Frost Demon saem das escolhas da criacao.
	///
	/// VALE PRO INSTANTE DA PERGUNTA. Uma aparencia que mude no meio da cena faz o beat pedir outra folha, e ai ela e
	/// lida na hora, como sempre foi: adiantar e economia, nao promessa.
	/// ================================================================================================================
	/// </summary>
	public IEnumerable<string> FolhasDaForma(Jandirus.Core.Forms.FormaDef? d)
	{
		if (CaminhoDoCorpoDaForma(MoldeDaForma480(d),
								  Jandirus.Core.Forms.Catalogo.DegrauDoFrost(d)) is { Length: > 0 } corpo)
			yield return corpo;
		if (VarianteDoCabelo(SufixoQueAFormaPede(Jandirus.Core.Forms.Catalogo.ModoDoCabelo(d), d, _dominouAForma), d) is { } cabelo)
			yield return FolhaDoCorte480(cabelo);
		foreach (Jandirus.Core.Forms.Colada colada in Jandirus.Core.Forms.Catalogo.Coladas(d))
			yield return ColadasDeForma.CaminhoDa(colada.Folha);
	}

	/// <summary>
	/// (2026-12-22, o pedido 481) PEDE ANTES DA HORA O QUE VESTIR ESTA FORMA VAI USAR NESTE CORPO. A folha nova e montada noutra thread na
	/// idade, no corte e no tom certos: as mangas largas do corpo musculoso, o traje de adulto do jovem que vira Super Saiyajin 4, o cabelo ja
	/// dourado. As outras continuam pela thread de carga do Godot.
	/// </summary>
	public void AdiantarAForma(Jandirus.Core.Forms.FormaDef? d)
	{
		var molde = MoldeDaForma480(d);
		bool ssj4 = molde == Jandirus.Core.Forms.CorpoDeForma.Ssj4, jovem = _jovemDaFicha480 && !ssj4;
		foreach (string folha in FolhasDaForma(d))
		{
			if (Cabelos480.Novo(folha))
			{
				string sufixo = SufixoQueAFormaPede(Jandirus.Core.Forms.Catalogo.ModoDoCabelo(d), d, _dominouAForma);
				var (ouro, dominado) = TomDaForma481(sufixo, d, folha);
				Cabelos480.Adiantar(folha, ouro ? Cabelos480.Plano.Ouro : dominado ? Cabelos480.Plano.Dominio : Cabelos480.Plano.Arte);
			}
			else if (!Geracoes480.Adiantar(folha, jovem)) FolhasPresas.Adiantar(folha);
			else if (_ficha is { } dono && PintaOCorpo481(dono)) Geracoes480.AdiantarMapa(folha, jovem);
		}
		bool bulk = molde == Jandirus.Core.Forms.CorpoDeForma.Musculoso;
		if (_ficha is { } ap && (bulk || ssj4)) AdiantarTraje481(_baseDoPainel, ap, jovem, bulk, ssj4);
	}

	/// <summary>O que um corpo novo veste de uma vez: a folha dele, a iris, e cada peca no corte dele. Nao faz nada pelo corpo que conserva a arte antiga.</summary>
	private static bool AdiantarTraje481(string baseDoCorpo, Appearance ap, bool jovem, bool bulk = false, bool semCima = false)
	{
		if (!Geracoes480.Adiantar(baseDoCorpo, jovem)) return false;
		int n = Geracoes480.Numero(baseDoCorpo);
		bool pequena = jovem || CorpoPequeno480(n);
		Geracoes480.Adiantar(baseDoCorpo, jovem, Geracoes480.CorpoDe(baseDoCorpo, jovem)!.Id);
		if (PintaOCorpo481(ap)) Geracoes480.AdiantarMapa(baseDoCorpo, jovem);
		foreach (var peca in ap.Roupa)
		{
			bool feminina = !pequena && RegataFeminina(n) && peca.Caminho == Geracoes480.Regata, larga = bulk && Geracoes480.PecaDoBulk(peca.Caminho);
			Geracoes480.Adiantar(peca.Caminho, pequena, null, feminina, larga, semCima, Geracoes480.FrenteDe(baseDoCorpo));
			if (!string.IsNullOrEmpty(peca.Cores470)) Geracoes480.AdiantarMapaDaPeca(peca.Caminho, pequena, feminina, larga);
		}
		// (2026-12-23) O que se usa por cima da roupa vai no mesmo pedido: o retrato do Vegeta parava a tela 5 ms pelo scouter dele.
		foreach (string usa in new[]
		{
			ap.PesosNoCorpo, ap.ScouterNoRosto ? Jandirus.Core.Items.EquipamentoNoCorpo.FolhaDoScouter : "",
			ap.LuvasDeDreno ? Jandirus.Core.Items.EquipamentoNoCorpo.FolhaDasLuvasDeDreno : "",
			ap.BotasDeDreno ? Jandirus.Core.Items.EquipamentoNoCorpo.FolhaDasBotasDeDreno : "",
			ap.CapaceteDoRelogio ? Jandirus.Core.Tech.Teleporte.FolhaDoCapacete : ""
		})
			if (usa.Length > 0)
				Geracoes480.Adiantar(usa, pequena, null, false, bulk && Geracoes480.PecaDoBulk(usa), semCima, Geracoes480.FrenteDe(baseDoCorpo));
		return true;
	}

	/// <summary>A ficha tem alguma cor escolhida pro corpo? Entao o mapa das familias dele vai ser usado ao nascer.</summary>
	private static bool PintaOCorpo481(Appearance ap) => ap.CorPele != null || ap.TemCores481() || ap.TemTintasFrost466();

	/// <summary>
	/// (2026-12-22, o pedido 481) A FICHA CHEGOU PELA REDE, e o corpo dela vai nascer daqui a pouco: as folhas novas que o <see cref="Vestir"/>
	/// vai pedir comecam a ser montadas ja, noutras threads. Devolve a espera por elas, ou nulo quando ja estavam todas prontas.
	/// </summary>
	public static System.Threading.Tasks.Task? Adiantar(VisualCatalog cat, Appearance ap, string raca, string genero)
	{
		var folhas = Geracoes480.Juntando = [];
		try { Pedir481(cat, ap, raca, genero); }
		finally { Geracoes480.Juntando = null; }
		return folhas.Count == 0 ? null : System.Threading.Tasks.Task.WhenAll(folhas);
	}

	/// <summary>
	/// (2026-12-23, o pedido 481) O RETRATO DE UMA TELA: a cena da chegada, a aba People, a lista da mente. As folhas novas que faltam sao montadas
	/// noutras threads, e ele se veste no quadro em que todas estao prontas. Montada na hora, cada uma para a tela por uns 5 ms: 64 ms no retrato da
	/// Androide 18, e uma lista pede dezenas de folhas no mesmo quadro. Com tudo pronto ele se veste ja.
	/// </summary>
	public async void VestirQuandoDer(VisualCatalog cat, Appearance ap, string raca, string genero, Action? vestido = null)
	{
		if (!RetratoNaHoraDeTeste && Adiantar(cat, ap, raca, genero) is { } folhas)
		{
			ProcessMode = ProcessModeEnum.Disabled;   // sem folha nenhuma nao ha o que animar
			try { await folhas; }
			catch (Exception) { }                     // a que falhou cai na arte antiga, no `Geracoes480.Pegar`
			if (!IsInstanceValid(this)) return;
			ProcessMode = ProcessModeEnum.Inherit;
		}
		Vestir(cat, ap, raca, genero);
		vestido?.Invoke();
	}

	/// <summary>DEFEITO INJETADO (`--telas481`): o retrato se veste no quadro em que a tela abre, e ela para ate a ultima folha. Falso em jogo, sempre.</summary>
	public static bool RetratoNaHoraDeTeste;

	private static void Pedir481(VisualCatalog cat, Appearance ap, string raca, string genero)
	{
		string corpo = cat.CorpoSprite(ap, raca, genero);
		if (ap.Freeza480) corpo = Geracoes480.DoChefe(corpo);
		bool jovem = ap.Jovem480 && !ap.Bebe && PaletaCorpo481.TemJovem(corpo);
		bool novo = AdiantarTraje481(corpo, ap, jovem);
		if (!VisualCatalog.TemCabelo(raca) || Jandirus.Core.Races.EvolucaoDemonio.EhCorpoEvoluido(ap.Corpo) || cat.SpriteDoCabelo(ap.Cabelo) is not { } cabelo)
			return;
		string corte = Cabelos480.Encaixar(cabelo, novo, jovem || CorpoPequeno480(Geracoes480.Numero(corpo)));
		Cabelos480.Adiantar(corte);
		// a mesma pergunta do `BaseDaFicha`: so a cor escolhida pelo jogador passa pelo mapa da luz
		if (ap is { CorCabelo: not null, CabeloDoTuffle: false, CabeloDeVelho: false } && !VisualCatalog.CabeloNatural(raca)) Cabelos480.AdiantarMascara(corte);
	}

	/// <summary>
	/// (2026-12-23, o pedido 481) O DOURADO DO SSJ4 NO ROSTO NOVO. O amarelo claro da forma e quase a cor da pele clara, e a iris nova encosta
	/// nela: de frente o SSJ4 saia sem olhos. No corpo da arte antiga a iris fica dentro do branco e continua com a cor de sempre.
	/// </summary>
	internal const string DouradoDoOlhoDoSsj4 = "dc9a10";

	private string? CorDoOlho481(Jandirus.Core.Forms.FormaDef? d) =>
		Jandirus.Core.Forms.Catalogo.CorDoOlho(d, _semRedeas) is not { } cor ? null
		: Novo480 && cor == Jandirus.Core.Forms.Catalogo.AmareloDoOlhoDoSsj4 ? DouradoDoOlhoDoSsj4 : cor;

	/// <summary>
	/// ============================ A TINTA DA FORMA NO OLHO ============================
	/// Gemea da <see cref="TingirCabelo"/>, e pelo mesmo motivo: a cor da FICHA ja e uma tinta neste
	/// material (`Vestir`, na linha do `BaseDaFicha`), entao reverter tem que devolver a cor da ficha e
	/// nao "nenhuma". Sem isso, sair do Ultra Instinct deixaria os olhos de quem escolheu verde pretos
	/// pra sempre -- o mesmo tombo que o cabelo ja pagou uma vez.
	///
	/// A COR BASE E PERGUNTADA A FICHA (<see cref="BaseDaFicha"/>) e nao guardada num registro. Aqui
	/// morava uma captura preguicosa do material, uma das TRES iguais desta classe -- ver o bloco da
	/// `BaseDaFicha` pra o que elas custaram.
	///
	/// E o DM desfaz explicitamente: `ui_restore_eyes()` (`UltraInstinct.dm:310-312`) tira o overlay
	/// prateado e chama `RefreshEyes()`, que reveste o olho da ficha. Passar `null` aqui e isso.
	///
	/// E O REGISTRO PASSOU A VALER PRA QUASE TODO MUNDO. Ele nasceu pra a prata do Ultra Instinct, que
	/// era a unica cor de olho do jogo; com a tabela do dono sao nove cores em vinte e nove formas, e o
	/// "devolver a cor da ficha ao reverter" deixou de ser um caso de canto pra ser o caminho comum --
	/// sair de qualquer Super Saiyajin passa por aqui.
	///
	/// SEMPRE SOMA (`ModoSoma`): o sprite de olho do jogo e preto, como o `Eyes_Black.dmi` do
	/// original -- e o `ICON_ADD` do `ui_eye_icon()` e literalmente esta operacao.
	/// ================================================================================
	/// </summary>
	private void TingirOlhos(Color? cor)
	{
		if (_olhos is not { } ol || !IsInstanceValid(ol) || ol.Material is not ShaderMaterial mo) return;
		(cor is null ? BaseDaFicha(CamadaTingida.Olho) : Tinta.De(cor)).Escrever(mo);
	}

	/// <summary>
	/// A tinta que o olho REALMENTE recebeu, lida do material. Pra bancada -- e o mesmo motivo do
	/// <see cref="ContornoNoMaterialDeTeste"/>: o campo diz o que se PEDIU, isto diz o que chegou.
	/// Nulo quando nao ha camada de olhos.
	/// </summary>
	public Vector3? TintaDoOlhoDeTeste =>
		_olhos != null && IsInstanceValid(_olhos) && _olhos.Material is ShaderMaterial m
		&& m.GetShaderParameter("tinta") is { } v && v.VariantType == Variant.Type.Vector3
			? v.AsVector3()
			: null;

	/// <summary>
	/// ============================ A TINTA DA FORMA NO CABELO ============================
	/// Ela substitui a cor da FICHA em vez de somar-se a ela, e e o que o DM faz: o `EffectStart` de
	/// cada overlay de forma escreve o `icon` do zero e soma so a cor da forma -- a cor escolhida na
	/// criacao nao entra na conta (`SaiyanObjects.dm:9-20`, `HairObject.dm:88-91`).
	///
	/// REVERTER DEVOLVE A COR DA FICHA, e ela e PERGUNTADA a ficha (<see cref="BaseDaFicha"/>) e nao
	/// guardada: o cabelo da ficha JA e uma tinta neste material (`Vestir`, na linha do `CabeloNatural`),
	/// e sem devolve-la sair da forma daria um cabelo sem cor nenhuma -- o loiro de quem escolheu loiro
	/// seria preto pra sempre. Aqui morava uma captura preguicosa do material, uma das TRES iguais desta
	/// classe; o bloco da `BaseDaFicha` conta por que nenhuma delas ficou.
	///
	/// <paramref name="matiz"/> troca a soma pela substituicao de cor com o sombreado preservado. Quem
	/// decide e o chamador, e a regra dele e "a tinta esta caindo num sprite que a FORMA trouxe?" --
	/// ver o bloco no <see cref="VestirCabeloDaForma"/>. **Ele ja foi exclusivo do Beast** e deixou de
	/// ser quando se mediu que a soma tambem nao servia pro Blue, pro Rose e pro Legendary: os tres
	/// tingem a arte DOURADA de Super Saiyajin, e somar cor em dourado da branco.
	/// ================================================================================
	/// </summary>
	private void TingirCabelo(Color? cor, bool matiz)
	{
		if (_cabelo is not { } cb || !IsInstanceValid(cb) || cb.Material is not ShaderMaterial mc)
		{
			PintarSobrancelha();   // (2026-12-06, o pedido 304) o careca tambem: no SSJ3 a sobrancelha dele vira pele, sem cabelo nenhum
			return;
		}
		var tinta = cor is null ? BaseDaFicha(CamadaTingida.Cabelo) : Tinta.De(cor, matiz);
		// O shader dobra a luz. Reserve os dois tons mais claros do cinza para o brilho prateado.
		if (_cinzaFusao480 && matiz && _formaVestida?.Id == "beast")
			tinta = tinta with { Cor = tinta.Cor * .75f };
		tinta.Escrever(mc);
		PintarSobrancelha();   // (2026-12-06, o pedido 304) a sobrancelha segue o cabelo: toda forma passa por aqui, a fusao inclusa
	}

	/// <summary>
	/// ============================ O RABO ACOMPANHA O CABELO ============================
	/// O dono: "o rabo nas transformaçoes q mudam o cabelo (ssj, lssj, blue, rose etc) mudam a
	/// cor do rabo tb". Faz sentido e e o que o BYOND faz: e pelo do MESMO bicho -- um Saiyajin
	/// de cabelo dourado com rabo marrom nao existe em lugar nenhum. Quem decide a cor e o
	/// <see cref="Jandirus.Core.Forms.Catalogo.CorDoRabo"/>, que hoje a DERIVA da tinta do cabelo.
	///
	/// A pelagem do SSJ4 em Generations usa a cauda comum com a paleta vermelha.
	/// As folhas originais de Oozaru mantem a cauda no corpo.
	///
	/// ============================ O CABELO NAO SE PINTA "PRA FINGIR" ============================
	/// O veto do dono continua de pe: *"n coloque efeitos sobre o cabelo, somente no contorno dele"*.
	/// Ele era sobre dourar o penteado NORMAL pra tapar as 42 variantes de SSJ que faltam desenhar --
	/// e nenhuma forma da escada Saiyajin devolve tinta em `Catalogo.CorDoCabelo`, justamente por
	/// isso. O que voltou a existir e a tinta que a PROPRIA FORMA tem no original (o vermelho do SSG,
	/// o azul do Blue, o verde do Legendary), e essas nunca foram remendo de arte faltando.
	/// ================================================================================
	/// </summary>
	private void PintarRabo(Jandirus.Core.Forms.FormaDef? forma)
	{
		// A MESMA PERGUNTA DA `Escondida`, e nao "ha camada de forma": o corpo MUSCULOSO e uma camada
		// de forma que NAO desenha rabo -- escrito do jeito antigo, o rabo do Grade 2 e do Legendary
		// ficava visivel e SEM a tinta que o `Catalogo.CorDoRabo` mandou (dourado no grade, dourado
		// no C-Type), porque este `return` saia antes de pintar.
		if (CaudaNaFolha480) return;
		if (_rabo is not { } rb || rb.Material is not ShaderMaterial mr) return;
		// (2026-12-20, o pedido 475) A luz da forma usa a tinta do catalogo. Os dois brancos conservam o brilho prateado.
		if (_ouroCauda480 && Novo480 && !CaudaDaPelagem480 && forma != null)
		{
			new Tinta(Cabelos449.OuroDaCauda480, ModoCaudaOuro480).Escrever(mr);
			return;
		}
		if ((CaudaDaPelagem480 ? VermelhoDaPelagem480 : Jandirus.Core.Forms.Catalogo.CorDoRabo(forma)) is { } cor)
		{
			int modo = CaudaDaPelagem480 ? ModoCaudaSsj4
				: forma?.Id is "beast" or "ui_perfected" ? ModoCaudaSoma : ModoCaudaForma;
			(Tinta.De(new Color(cor)) with { Modo = modo }).Escrever(mr);
			return;
		}
		var natural = BaseDaFicha(CamadaTingida.Rabo);
		(natural with { Modo = _racaDaFicha == "Saiyan" ? ModoCaudaMarrom : ModoCaudaSoma }).Escrever(mr);
	}

	/// <summary>
	/// ============================ A SOBRANCELHA NA COR DO CABELO (2026-12-06, o pedido 304) ============================
	/// O dono: *"as sobrancelhas deveriam ficar na mesma cor do cabelo do personagem na transformacao q ele ta"*, e no Super Saiyajin 3 *"da
	/// mesma cor da pele"*. A sobrancelha e um traco da folha do CORPO, e quem diz onde ela esta em cada quadro e a mascara da folha
	/// (`Sobrancelhas`): aqui so se escreve no material o que o shader faz com ela --
	///   * 1, A COR DO CABELO, SO NA FORMA QUE MEXE NO CABELO: "na transformacao q ele ta", ao pe da letra -- a forma troca a folha do
	///     cabelo (`SufixoDoCabelo`) ou o tinge (`CorDoCabelo`), ou seja `Catalogo.ModoDoCabelo` diferente de `Base`. Na base (a cor da
	///     ficha, o grisalho da velhice, o cinza do Neo Tuffle) e na forma que nao mexe no cabelo (o Wrathful, o Mistico) fica a da arte.
	///     A cor e o tom mais frequente da arte do cabelo vestido passado pela MESMA tinta que o cabelo tem agora (a cor da forma, a matiz
	///     do Blue) -- a tinta e lida do material do cabelo, e nao recalculada;
	///   * 2, A PELE (o SSJ3, `Catalogo.SemSobrancelha`): o shader poe no lugar o pixel da testa, antes da tinta do corpo. Decidido ANTES
	///     de perguntar pelo cabelo: a pele nao pede cor, e o careca em SSJ3 (sem camada de cabelo) tambem fica sem sobrancelha -- o careca
	///     em SSJ, sem cabelo de onde tirar a cor, fica com a da arte;
	///   * 0, NADA: o resto, e a folha sem mascara (as racas de rosto desenhado de outro jeito) -- como sempre foram.
	/// NAS DUAS CAMADAS DE CORPO. O corpo MUSCULOSO da forma (o USSJ grau 2 e 3, o Lendario) e uma folha inteira e opaca por cima do corpo
	/// (`CorposDeForma.Musculoso`), e a sobrancelha que se ve e a dele: as tres folhas musculosas tem mascara propria. As outras folhas de
	/// forma (a pelagem do SSJ4, o macaco, o Frost Demon) nao tem, e ficam no 0.
	/// Chamado pelo <see cref="TingirCabelo"/> (toda forma -- o corpo da forma e vestido ANTES do cabelo --, a fusao e o careca inclusos) e pelo
	/// <see cref="Vestir"/> (a ficha nova pode trocar as folhas).
	/// ==================================================================================================================
	/// </summary>
	private void PintarSobrancelha()
	{
		int modo = SobrancelhaComoEsta;
		Vector3 cor = Vector3.Zero;
		if (Jandirus.Core.Forms.Catalogo.SemSobrancelha(_formaVestida)) modo = SobrancelhaDaPele;
		else if (_ouro477)
			(modo, cor) = (SobrancelhaDoCabelo, Cabelos449.Sobrancelha477);
		else if (_dominado480)
			(modo, cor) = (SobrancelhaDoCabelo, Cabelos449.SombraPlena480);
		else if (Jandirus.Core.Forms.Catalogo.ModoDoCabelo(_formaVestida) != Jandirus.Core.Forms.ModoDoCabelo.Base
			&& _cabelo is { } cb && IsInstanceValid(cb) && cb.Material is ShaderMaterial mcb
			&& Sobrancelhas.CorDaArte(cb.GetMeta("src", "").AsString()) is { } arte)
			(modo, cor) = (SobrancelhaDoCabelo, Tinta.Do(mcb).NaArte(_cinzaFusao480 ? Vector3.One * (110f/255f) : arte));
		PintarSobrancelhaEm(_corpo, FolhaVestidaNoCorpo, modo, cor);
		PintarSobrancelhaEm(_corpoDaForma, FolhaVestidaNaForma, modo, cor);
	}

	/// <summary>
	/// A SOBRANCELHA NUMA CAMADA DE CORPO: a mascara da folha que ela veste, a cor e o modo -- o 0 quando a folha nao tem mascara (o shader
	/// nao pode ler uma textura que nao foi posta) e quando nao ha o que pintar, que e tambem o que DESFAZ a de uma forma que saiu.
	/// </summary>
	private static void PintarSobrancelhaEm(AnimatedSprite2D? camada, string folha, int modo, Vector3 cor)
	{
		if (camada is null || !IsInstanceValid(camada) || camada.Material is not ShaderMaterial m) return;
		Texture2D? mascara = MascaraDaSobrancelha(camada, folha);
		m.SetShaderParameter(UniSobrancelhaMascara, mascara is null ? default(Variant) : mascara);
		m.SetShaderParameter(UniSobrancelhaCor, cor);
		m.SetShaderParameter(UniSobrancelhaModo, mascara == null ? SobrancelhaComoEsta : modo);
	}

	// A máscara segue os olhos do atlas em uso, inclusive o Bulk e a versão jovem.
	private static Texture2D? MascaraDaSobrancelha(AnimatedSprite2D camada, string folha) =>
		camada.SpriteFrames?.GetMeta("g480", "").AsString() is { Length: > 0 } id ? Geracoes480.Sobrancelha(id) : Sobrancelhas.Mascara(folha);

	/// <summary>As folhas que as duas camadas de corpo vestem agora (o `res://` do `.tres`), as chaves das mascaras. Vazio sem a camada.</summary>
	private string FolhaVestidaNoCorpo => _corpo?.GetMeta("src", "").AsString() ?? "";

	private string FolhaVestidaNaForma => _corpoDaForma?.SpriteFrames?.ResourcePath ?? "";

	/// <summary>Os modos do `sobrancelha_modo` do `Personagem.gdshader` -- ver <see cref="PintarSobrancelha"/>.</summary>
	private const int SobrancelhaComoEsta = 0, SobrancelhaDoCabelo = 1, SobrancelhaDaPele = 2;

	private static readonly StringName
		UniSobrancelhaModo = "sobrancelha_modo", UniSobrancelhaCor = "sobrancelha_cor", UniSobrancelhaMascara = "sobrancelha_mascara";

	/// <summary>
	/// A SOBRANCELHA ARMADA VAI PRA COPIA DA CAMADA que desenha a MESMA folha -- a foto do <see cref="Fotografar(bool)"/>, que a miragem
	/// simples do Zanzoken mostra como esta: o modo, a cor e a mascara. NAO nas copias de outra folha: a passagem (`TocarPassagem`) e a gosma
	/// do Majin (`CorpoParaOsPedacos`) desenham folhas que a mascara do corpo nao mede.
	/// </summary>
	private static void CopiarSobrancelha(ShaderMaterial de, ShaderMaterial para)
	{
		foreach (StringName u in UnisDaSobrancelha) para.SetShaderParameter(u, de.GetShaderParameter(u));
	}

	/// <summary>Os tres uniforms da sobrancelha. Depois dos nomes, de proposito: o inicializador estatico corre na ordem do arquivo.</summary>
	private static readonly StringName[] UnisDaSobrancelha = [UniSobrancelhaModo, UniSobrancelhaCor, UniSobrancelhaMascara];

	/// <summary>As tres camadas que a FORMA pinta por cima da ficha. Ver <see cref="BaseDaFicha"/>.</summary>
	private enum CamadaTingida { Cabelo, Olho, Rabo }

	/// <summary>
	/// ============================ A BASE E DERIVADA, E NAO GUARDADA ============================
	/// "Sair da forma devolve a cor da ficha" era feito por TRES registros iguais -- um por camada --,
	/// cada um com um `bool` de "ja capturei" e uma captura preguicosa do material na primeira pintura.
	/// Tres copias do mesmo mecanismo, e a terceira estava quebrada: `Vestir` religava o do cabelo e o do
	/// olho quando a ficha mudava, e o do RABO ficava pra tras -- capturado uma vez na vida. Dois
	/// religados e um esquecido e o defeito que mais se repete neste port.
	///
	/// O conserto nao e religar o terceiro: e nao ter o que religar. A cor base de cada camada JA E um
	/// dado -- ela mora na ficha (`Appearance`), que e exatamente de onde o <see cref="Vestir"/> a tira
	/// pra escrever. Perguntar a ficha na hora de reverter da a MESMA expressao que a escreveu, sem
	/// campo, sem `bool`, sem ordem de chamada pra acertar. Trocar de penteado ou de cor no guarda-roupa
	/// dentro de uma transformacao passa a ser irrelevante: nao ha registro pra ficar velho.
	///
	/// ============================ O RABO E PELO DO MESMO BICHO: METADE DA COR DO CABELO ============================
	/// Ele entra pela MESMA PORTA, e a base dele tambem sai da ficha: `icon += rgb(HairR/2, HairG/2, HairB/2)`
	/// e a primeira linha do `EffectStart` do `saiyantail` (`SaiyanObjects.dm:99`) -- metade da cor do cabelo,
	/// SOMADA. Esta linha devolvia <see cref="Tinta.Nenhuma"/> ("a ficha nao tem cor de rabo"), e o rabo de
	/// todo mestico saia no marrom do arquivo, fosse o cabelo dele roxo, loiro ou azul: o *"o rabo de saiyajin
	/// tem o mesmo problema"* do item 6 do playtest de 2026-10-10. (No Saiyajin puro nada muda, e nao por
	/// excecao: o cabelo dele e NATURAL, a ficha nao guarda cor, e metade de nada e nada -- que e o
	/// `HairR = 0` do original.)
	///
	/// Por ser DERIVADA, trocar a cor do cabelo no guarda-roupa muda o rabo junto -- quem repinta e o
	/// <see cref="Vestir"/>, na linha logo depois do `MontarRabo`.
	/// ==============================================================================================================
	///
	/// (Sem ficha -- boneco de bancada montado sem `Vestir` -- a base e a arte crua, que e o que um
	/// material recem-criado tem mesmo.)
	/// =========================================================================================
	/// </summary>
	private Tinta BaseDaFicha(CamadaTingida qual) => qual switch
	{
		// O `CabeloNatural` e a mesma pergunta da linha do cabelo no `Vestir`: raca de cabelo natural
		// nao aceita a cor escolhida, e a base dela e o desenho.
		// (2026-10-18) MENOS O CORPO QUE O NEO TUFFLE VESTE: o cabelo dele fica branco-acinzentado em toda raca, o Saiyajin inclusive -- a cor
		// nao e escolha de ninguem, e a marca da posse (`Appearance.CabeloDoTuffle`).
		// (2026-12-02, o pedido 281) E MENOS QUEM PASSOU DO AUGE DA RACA: *"o cabelo dele fica branco"*, de uma vez, o Saiyajin tambem
		// (`Appearance.CabeloDeVelho`, o bit 4 do segundo byte de marcas). Depois do Tuffle (a posse manda) e antes do `CabeloNatural`.
		// O rabo nao muda. (2026-12-06, o pedido 304) Grisalho, e nao mais branco: ver `Appearance.CinzaDaVelhice` e `GrisalhoNaArte`.
		// (2026-12-18, o pedido 450) O dourado e os adornos ja vieram prontos da paleta, inclusive no meio-saiyajin.
		CamadaTingida.Cabelo when _ouro477 || Cabelos449.Dourada(_cabeloAtual) => Tinta.Nenhuma,
		CamadaTingida.Cabelo => _ficha is { CabeloDoTuffle: true } ? Tinta.DaFicha(Appearance.CinzaDoTuffle)
			: _ficha is { CabeloDeVelho: true } ? Tinta.DaFicha(GrisalhoNaArte())
			: _ficha is { CorCabelo: { } cor } && !VisualCatalog.CabeloNatural(_racaDaFicha) ? CabeloDaFicha449(cor) : Tinta.Nenhuma,
		// (2026-12-23, o pedido 481) O PRETO ESCOLHIDO NAO E "SEM COR". Com a tinta zerada o shader mostra a iris do desenho, que na mulher e azul.
		CamadaTingida.Olho => _ficha is { } f2
			? Tinta.DaFicha(f2.CorOlho is { R: 0, G: 0, B: 0 } && !PretoSemCorDeTeste ? new Rgb(1, 1, 1) : f2.CorOlho) : Tinta.Nenhuma,
		// (2026-12-09, o pedido 341) O RABO DO SAIYAJIN PURO E MARROM fora de forma: a matiz `RaboDoSaiyajin` (ver la). Antes do braco
		// geral, que pelo cabelo natural do Saiyajin deixava a arte cinza crua. O meio-Saiyajin (`Halfbreed`) segue no braco geral.
		CamadaTingida.Rabo when _racaDaFicha == "Saiyan" => Tinta.DaFicha(RaboDoSaiyajin, matiz: true),   // (o pedido 341) marrom
		CamadaTingida.Rabo => !RaboSemACorDoCabeloDeTeste && _ficha is { CorCabelo: { } cc }
							  && !VisualCatalog.CabeloNatural(_racaDaFicha)
			? Tinta.DaFicha(new Rgb((byte)(cc.R / 2), (byte)(cc.G / 2), (byte)(cc.B / 2))) : Tinta.Nenhuma,
		_ => Tinta.Nenhuma,
	};

	// (2026-12-18, o pedido 449) So a cor livre usa a mascara. As formas mantem sua tinta sobre a paleta original,
	// inclusive a soma na variante do meio-saiyajin e a tinta de reserva nos penteados sem variante.
	private Tinta CabeloDaFicha449(Rgb cor)
	{
		Tinta t = Tinta.DaFicha(cor);
		if (_cabeloAtual is not { } atual || atual != _cabeloBase
			|| Jandirus.Core.Forms.Catalogo.ModoDoCabelo(_formaVestida) != Jandirus.Core.Forms.ModoDoCabelo.Base) return t;
		return t with { Pele = Cabelos449.Cinza(FolhaDoCorte480(atual)) };
	}

	/// <summary>
	/// (2026-12-06, o pedido 304) O GRISALHO NA TELA, E NAO A TINTA: a tinta de cabelo e SOMADA a arte, e o cinza inteiro
	/// (`Appearance.CinzaDaVelhice`) so da o cinza no penteado de arte preta -- o `Hair_Roxas` (arte 5f5f5f) saia branco (255) e a
	/// `Hair_Raphtalia` (a9aaa9) mais branca ainda. A tinta e o que FALTA ao tom mais frequente da arte do cabelo vestido
	/// (`Sobrancelhas.CorDaArte`) pra chegar ao cinza, canal a canal, e nada no canal que ja passa dele. Folha fora da tabela: o cinza inteiro.
	/// (2026-12-07, a revisao do pedido 304) So o penteado da ficha passa pela conta -- ver a primeira linha do corpo.
	/// </summary>
	private Rgb GrisalhoNaArte()
	{
		Rgb alvo = Appearance.CinzaDaVelhice;
		// SO NO PENTEADO DA FICHA: a forma que troca a folha do cabelo (a escada do Super Saiyajin) fica com o cinza inteiro somado, como
		// ficava com o branco -- descontar a arte dourada dela deixaria o cabelo da forma CINZA, e o velho perderia o dourado sem ninguem pedir
		if (Jandirus.Core.Forms.Catalogo.ModoDoCabelo(_formaVestida) != Jandirus.Core.Forms.ModoDoCabelo.Base) return alvo;
		if (_cabelo is not { } cb || !IsInstanceValid(cb) || Sobrancelhas.CorDaArte(cb.GetMeta("src", "").AsString()) is not { } arte) return alvo;
		return new Rgb(FaltaAoCinza(alvo.R, arte.X), FaltaAoCinza(alvo.G, arte.Y), FaltaAoCinza(alvo.B, arte.Z));
	}

	private static byte FaltaAoCinza(byte alvo, float arte) => (byte)Math.Max(0, alvo - (int)Math.Round(arte * 255));

	/// <summary>
	/// DEFEITO INJETADO (bancada `--diagcorrastro`): o rabo volta a ser o sprite cru, seja qual for a cor do
	/// cabelo -- o estado de antes de 2026-10-10. Lido pela propria linha do rabo, em <see cref="BaseDaFicha"/>.
	/// </summary>
	public static bool RaboSemACorDoCabeloDeTeste;

	/// <summary>
	/// (2026-12-20, o pedido 475) A nova Tail.png tem sombra 122 e luz 192. O marrom de 341 continua dando
	/// #4b280e e #763f16 no pelo. No meio-Saiyajin a soma de metade da cor do cabelo usa os niveis antigos.
	/// </summary>
	private static readonly Rgb RaboDoSaiyajin = new(0xc3, 0x68, 0x24);

	/// <summary>
	/// ============================ A TINTA DO CORPO: A FICHA, O POTENCIAL E A FORMA ============================
	/// Um lugar so escreve os dois canais do corpo (a `tinta` do material e o `SelfModulate`), e ele PERGUNTA em vez
	/// de guardar -- a mesma disciplina do <see cref="BaseDaFicha"/>:
	///
	/// (2026-12-17, o pedido 419) 1. A cor livre do Majin e do Kai na pele neutra e o brilho do tom do Namekuseijin.
	///   2. o POTENCIAL DESPERTO do Namekuseijin (dono, 2026-10-13: *"nameks q tem potential unlocked/mistico ficam
	///      levemente amarelados a cor de pele"*): um pouco de vermelho SOMADO e um pouco de azul tirado -- ver
	///      `Catalogo.AmareladoDoPotencial` e `Catalogo.AzulDoPotencial`. O fato chega na ficha
	///      (`Appearance.PotencialNaPele`, do `S2C.PeerLook`);
	///   3. a FORMA que pinta o corpo inteiro (`Catalogo.PeleDaForma`, hoje so o Orange), em MATIZ -- e ela passa
	///      por cima das duas de cima.
	///
	/// Quem chama: o <see cref="Vestir"/> (a ficha mudou) e o <see cref="VestirCabeloDaForma"/> (a forma mudou).
	/// Sair da forma devolve a pele da ficha por esta mesma conta, sem registro nenhum pra ficar velho.
	/// ===========================================================================================================
	/// </summary>
	private void PintarCorpo()
	{
		if (_corpo is not { } corpo || !IsInstanceValid(corpo)) return;

		if (PintarBio448(corpo, FolhaVestidaNoCorpo)) return;
		if (PintarFrost466(corpo, FolhaVestidaNoCorpo, true)) return;
		if (FolhaVestidaNoCorpo == PeleNeutra419.Janemba)
		{
			corpo.SelfModulate = Colors.White;
			// (2026-12-22, o pedido 481) Na folha nova o roxo e a familia 0 e o vermelho e a 2.
			if (Geracoes480.CorpoDe(PeleNeutra419.Janemba, Jovem480) != null)
				Tingir(corpo, DasFamilias481(PeleNeutra419.Janemba, casa => casa == 0 ? Roxo430 : casa == 2 ? Vermelho430 : null) ?? Tinta.Nenhuma);
			else
				Tingir(corpo, Tinta.DaFicha(Roxo430) with
				{
					Pele = PeleNeutra419.De(PeleNeutra419.Janemba, Jovem480), Segunda = Tinta.DaFicha(Vermelho430).Cor
				});
			return;
		}

		(Rgb? soma, float brilho) = _ficha is { } f && _catalogoDaFicha is { } cat
			? cat.TintaDoCorpo(f, _racaDaFicha) : (null, 1f);
		bool amarelado = _ficha is { PotencialNaPele: true }
						 && _racaDaFicha == Jandirus.Core.Forms.Catalogo.RacaNamekuseijin;

		if (Jandirus.Core.Forms.Catalogo.PeleDaForma(_formaVestida) is { } pele)
		{
			corpo.SelfModulate = new Color(brilho, brilho, brilho);
			Tingir(corpo, Tinta.De(new Color(pele), matiz: true));
			return;
		}

		// (2026-11-05, o pedido 230h) A PELE CRAVADA DO NPC numa raca sem cor livre (o Jeice vermelho), em MATIZ como a forma de cima -- ver
		// `VisualCatalog.PeleEmMatiz`. Uma forma que pinta o corpo passa por cima dela.
		Rgb? cravadaNaFicha = _ficha is { } fp ? _catalogoDaFicha?.PeleEmMatiz(fp, _racaDaFicha) : null;
		if (PintarFamilias481(corpo, FolhaVestidaNoCorpo, cravadaNaFicha ?? soma, brilho, amarelado)) return;
		if (cravadaNaFicha is { } cravada)
		{
			corpo.SelfModulate = new Color(brilho, brilho, brilho);
			Tingir(corpo, Tinta.DaPele(cravada, FolhaVestidaNoCorpo, matiz: true, jovem: Jovem480));
			return;
		}

		corpo.SelfModulate = new Color(brilho, brilho,
									   amarelado ? brilho * Jandirus.Core.Forms.Catalogo.AzulDoPotencial : brilho);
		Tingir(corpo, amarelado ? Tinta.De(new Color(Jandirus.Core.Forms.Catalogo.AmareladoDoPotencial))
								: Tinta.DaPele(soma, FolhaVestidaNoCorpo, jovem: Jovem480));
	}

	// ============================ (2026-12-22, o pedido 481) O CORPO NOVO PINTA POR FAMILIA ============================
	// O dono: *"familias de cores em speites onde regioes separadas compartilham a mesma opção de cor"*. A casa 0 e a pele e as outras sao a
	// calca, os chifres, o colete (`PaletaCorpo481`). A escolha mora na ficha e segue a CASA, nao a folha: a calca continua da cor escolhida
	// quando a forma troca o corpo. Casa sem escolha (ou com a cor original) conserva os tons do desenho.
	private Tinta? DasFamilias481(string folha, Func<int, Rgb?> escolha, float brilho = 1f)
	{
		if (Geracoes480.CorpoDe(folha, Jovem480) is not { } f) return null;
		Vector3[]? tons = null;
		for (int casa = 0; casa < PaletaCorpo481.Casas; casa++)
		{
			if (!f.Tem(casa) || escolha(casa) is not { } cor || cor.Equals(f.Padrao(casa))) continue;
			tons ??= [.. Enumerable.Repeat(-Vector3.One, 8)];
			// O brilho do tom (o verde claro e o escuro) multiplica a folha inteira, e a cor escolhida sai exata mesmo assim.
			tons[casa] = Tinta.DaFicha(cor).Cor / brilho;
		}
		return tons != null && Geracoes480.Mascara(folha, Jovem480) is { } mapa ? Tinta.Nenhuma with { Pele = mapa, Bio = tons } : null;
	}

	private bool PintarFamilias481(AnimatedSprite2D camada, string folha, Rgb? pele, float brilho = 1f, bool amarelado = false)
	{
		if (_ficha is not { } ficha || Geracoes480.CorpoDe(folha, Jovem480) is not { } f
			|| DasFamilias481(folha, casa => casa == 0 ? pele : f.Pinta(casa) ? ficha.CorDoCorpo481(casa) : null, brilho) is not { } tinta) return false;
		camada.SelfModulate = new Color(brilho, brilho, amarelado ? brilho * Jandirus.Core.Forms.Catalogo.AzulDoPotencial : brilho);
		// O amarelado do potencial continua SOMADO: o shader o poe por cima da familia pintada (`pintar_pele`).
		Tingir(camada, amarelado ? tinta with { Cor = Tinta.De(new Color(Jandirus.Core.Forms.Catalogo.AmareladoDoPotencial)).Cor } : tinta);
		return true;
	}

	/// <summary>A tinta que o CORPO realmente recebeu (cor e modo), lida do material. Pra bancada -- irma da <see cref="TintaDoOlhoDeTeste"/>.</summary>
	public (Vector3 Cor, int Modo)? TintaDoCorpoDeTeste =>
		_corpo != null && IsInstanceValid(_corpo) ? TintaDoMaterial(_corpo.Material) : null;

	/// <summary>
	/// (2026-10-16) A TINTA DO CORPO DE FORMA -- a do corpo base quando a folha da forma LEVA A PELE, e nenhuma quando nao.
	///
	/// So a Forma Pura do Corrupted Majin leva hoje: *"if(majin_color) icon += majin_color"* (`MajinSaga.dm:537` e `:566`), a cor
	/// (2026-12-17, o pedido 419) livre agora pinta a pele neutra. A regra e do Core (`Catalogo.CorpoDaFormaLevaAPele`); a conta da
	/// cor e a MESMA do corpo base (`VisualCatalog.TintaDoCorpo`), pela mesma porta (<see cref="Tinta"/>).
	///
	/// O CASO "NAO LEVA" ESCREVE A TINTA NEUTRA, e nao fica quieto: a camada e reciclada entre formas (`_corpoDaForma ??=`), e o
	/// material sobrevive a troca -- sem a linha, o corpo de uma forma seguinte herdaria a cor da anterior (o mesmo cuidado da
	/// <see cref="SilhuetaDeCena"/>).
	/// </summary>
	private void PintarCorpoDaForma()
	{
		if (_corpoDaForma is not { } forma || !IsInstanceValid(forma)) return;
		if (PintarBio448(forma, FolhaVestidaNaForma)) return;
		if (PintarFrost466(forma, FolhaVestidaNaForma, false)) return;
		// (2026-12-22, o pedido 481) A calca do corpo musculoso e a mesma da ficha. A pele continua so na forma que a leva.
		bool levaAPele = Jandirus.Core.Forms.Catalogo.CorpoDaFormaLevaAPele(_simboloDoCorpo);
		if (PintarFamilias481(forma, FolhaVestidaNaForma, levaAPele ? _ficha?.CorPele : null)) return;
		if (!levaAPele)
		{
			forma.SelfModulate = Colors.White;
			Tingir(forma, Tinta.Nenhuma);
			return;
		}

		(Rgb? soma, float brilho) = _ficha is { } f && _catalogoDaFicha is { } cat
			? cat.TintaDoCorpo(f, _racaDaFicha) : (null, 1f);
		forma.SelfModulate = new Color(brilho, brilho, brilho);
		Tingir(forma, Tinta.DaPele(soma, FolhaVestidaNaForma, jovem: Jovem480));
	}

	/// <summary>
	/// (2026-10-16) O CORPO DA FORMA ESTA VESTIDO E SUBSTITUI O DE BAIXO (o Kid Boo da Forma Pura) -- ver
	/// `Catalogo.CorpoDaFormaEscondeOBase`. Lido pela <see cref="Escondida"/> e pelo <see cref="CorpoParaOsPedacos"/>.
	/// </summary>
	private bool CorpoDaFormaSubstitui =>
		_corpoDaForma != null && IsInstanceValid(_corpoDaForma)
		// O Bulk do Generations é um corpo completo. O músculo antigo é apenas uma camada.
		&& (Bulk480 || Jandirus.Core.Forms.Catalogo.CorpoDaFormaEscondeOBase(_simboloDoCorpo));

	/// <summary>
	/// (2026-12-23, o pedido 481) QUEM ESTA A VISTA ESCOLHE A POSE E DA O COMPASSO. A base escondida pode ser de outra arte: com o Frost dourado
	/// (folha nova) por cima de uma base antiga, ela nao tinha tres dos quatro golpes, nem a guarda, nem o quadro do C, e o dourado parava.
	/// </summary>
	private AnimatedSprite2D? CondutorDaPose => CorpoDaFormaSubstitui && !BaseEscondidaMandaDeTeste ? _corpoDaForma : _corpo;

	/// <summary>DEFEITO INJETADO (`--diagsocodelado`): a base escondida volta a escolher a pose. Falso em jogo, sempre.</summary>
	internal static bool BaseEscondidaMandaDeTeste;

	/// <summary>A tinta que o CORPO DE FORMA realmente recebeu, lida do material. Pra bancada -- irma da <see cref="TintaDoCorpoDeTeste"/>.</summary>
	public (Vector3 Cor, int Modo)? TintaDoCorpoDaFormaDeTeste =>
		_corpoDaForma != null && IsInstanceValid(_corpoDaForma) ? TintaDoMaterial(_corpoDaForma.Material) : null;

	/// <summary>
	/// (2026-10-15) A PELE DO CORPO PRA FORA DO BONECO -- os pedacos do Majin desfeito (<see cref="PedacosDoMajin"/>): a
	/// folha da camada do corpo, um material NOVO com o mesmo shader e a mesma tinta (o do corpo carrega tambem a caixa do
	/// quadro e as feridas DELE), e o brilho do `SelfModulate`. Nulo sem corpo montado.
	/// </summary>
	public (SpriteFrames Folha, ShaderMaterial? Tinta, Color Pele)? CorpoParaOsPedacos()
	{
		// (2026-10-16) QUEM SE REFAZ E O CORPO QUE ESTA NA TELA: com o corpo da forma escondendo o de baixo (o Kid Boo da Forma Pura), os
		// pedacos e a reconstrucao saem dele -- e nao do corpo da forma 4, que nem aparece.
		AnimatedSprite2D? fonte = CorpoDaFormaSubstitui ? _corpoDaForma : _corpo;
		if (fonte is not { } corpo || !IsInstanceValid(corpo) || corpo.SpriteFrames is not { } folha) return null;
		ShaderMaterial? tinta = null;
		if (corpo.Material is ShaderMaterial m && m.Shader == ShaderTinta)
		{
			tinta = new ShaderMaterial { Shader = ShaderTinta };
			Tinta.Do(m).Escrever(tinta);
		}
		return (folha, tinta, corpo.SelfModulate);
	}

	// (2026-12-17, o pedido 419) A gosma e os fragmentos usam a Majin1 mesmo quando a reconstrucao usa outra folha.
	internal static Material? TintaDosPedacos(Material? material, string folha = PedacosDoMajin.FolhaDosPedacos)
	{
		if (material is not ShaderMaterial m || m.Shader != ShaderTinta) return material;
		Tinta t = Tinta.Do(m);
		if (t.Pele == null) return material;
		var mascara = PeleNeutra419.Original(folha);
		if (t.Pele == mascara) return material;
		var copia = new ShaderMaterial { Shader = ShaderTinta };
		// (2026-12-22, o pedido 481) No corpo novo a pele e a primeira familia da lista. A folha dos pedacos a recebe pela mascara dela.
		(t.Bio is not { } tons ? t with { Pele = mascara, Segunda = null }
			: mascara != null && tons[0].X >= 0 ? Tinta.Nenhuma with { Cor = tons[0], Pele = mascara } : Tinta.Nenhuma).Escrever(copia);
		return copia;
	}

	/// <summary>
	/// ============================ O PORTE DA FORMA: AS CAMADAS CRESCEM EM TORNO DOS PES ============================
	/// Dono, 2026-10-13, sobre o Orange: *"(e o sprite deles , e os overlays tb) ficam um pouco maiores"*.
	///
	/// POR CAMADA, E NAO NA ESCALA DESTE NODE: a `Scale` da raiz ja tem dois donos de fora -- o crescimento do Oozaru
	/// (<see cref="Crescer"/>) e as telas de previa, que montam o boneco com `Scale = 5` pra caber no painel. Escrever
	/// 1,15 nela encolheria o retrato de quem abrir a aba de formas vestindo o Orange.
	///
	/// PELOS PES: a camada e centrada, entao esticar em torno da origem afundaria os pes no chao. A posicao sobe a
	/// metade do que a celula cresceu, e a base do quadro fica onde estava. Camada que NASCE depois (uma roupa
	/// vestida dentro da forma) pega o porte no <see cref="NovaCamada"/>.
	///
	/// A AURA E OS RAIOS NAO CRESCEM: sao irmaos deste node, e nao camadas dele.
	/// ================================================================================================================
	/// </summary>
	private void AplicarOPorte()
	{
		// (2026-10-15) E A FORMA GIGANTE POR CIMA DA FORMA: o corpo inteiro dobra -- ver `PorteDoGigante`.
		float porte = (float)Jandirus.Core.Forms.Catalogo.PorteDaForma(_formaVestida)
						* (_ficha is { Gigante: true } && !GiganteSoNoServidorDeTeste ? PorteDoGigante : 1f)
						// (2026-11-05, o pedido 230i) E O CORPO 20% MAIOR do molde (o Recoome) -- ver `PorteDoCorpulento`
						* (_ficha is { Corpulento: true } ? PorteDoCorpulento : 1f)
						* EscalaDoTamanho;
		// (2026-12-17, o pedido 425) Os 46 px visiveis passam a 73,6 px, cerca de duas vezes e meia o humano de 29 px.
		if (FolhaVestidaNoCorpo == FolhaDoYakon425) porte *= 1.6f;
		if (Mathf.IsEqualApprox(porte, _porte)) return;
		_porte = porte;
		foreach (AnimatedSprite2D s in _camadas)
			if (IsInstanceValid(s)) PorNoPorte(s);
	}

	/// <summary>
	/// (2026-12-23, o pedido 482) O TAMANHO DO CORPO: *"se for small eles serao levemente menores q um de tamanho medio, e o large levemente maior"*,
	/// e grande na forma de corpo inchado. A folha de crianca ja e menor e nao encolhe outra vez; a crianca de um corpo sem folha propria encolhe a de
	/// adulto. O bebe e o macaco gigante ficam no tamanho da arte deles. A regra e a do servidor: <see cref="Jandirus.Core.Races.Tamanhos"/>.
	/// </summary>
	private float EscalaDoTamanho => _ficha is not { Bebe: false } ficha || _criatura || RoupaPequena480 || TamanhoSoNoServidorDeTeste ? 1f
		: Jandirus.Core.Races.Tamanhos.Escala(Jandirus.Core.Races.Tamanhos.DoCorpo(ficha.Tamanho, ficha.Jovem480, null, _corpoPedido));

	/// <summary>
	/// O corpo que a forma vestida PEDIU, mesmo sem folha pra ele (a mulher num Legendary): o <see cref="_simboloDoCorpo"/> guarda so o desenhado. Lido
	/// daqui, e nao da <see cref="_formaVestida"/>, o tamanho vira junto com o corpo -- o pisca-pisca da cena troca o cabelo varias vezes antes.
	/// </summary>
	private Jandirus.Core.Forms.CorpoDeForma _corpoPedido;

	/// <summary>DEFEITO INJETADO (`--telas481`): o tamanho muda os atributos e o desenho fica igual pra todos. Falso em jogo, sempre.</summary>
	public static bool TamanhoSoNoServidorDeTeste;

	/// <summary>Poe UMA camada no porte de agora. Ver <see cref="AplicarOPorte"/>.</summary>
	private void PorNoPorte(AnimatedSprite2D s)
	{
		s.Scale = Vector2.One * _porte;
		s.Position = new Vector2(0, Celula * 0.5f * (1f - _porte));
	}

	/// <summary>O porte que as camadas estao usando. 1 = o tamanho de sempre.</summary>
	private float _porte = 1f;

	/// <summary>
	/// (2026-10-15) O PORTE DA FORMA GIGANTE -- `animate(container, transform = matrix()*2, time = 5)` (`Giant Form.dm`): o
	/// corpo inteiro dobra, crescendo pelos pes como o Orange (ver <see cref="AplicarOPorte"/>). Chega pela ficha
	/// (`Appearance.Gigante`, o bit 6 das marcas do `S2C.PeerLook`).
	/// </summary>
	public const float PorteDoGigante = 2f;

	/// <summary>
	/// (2026-11-05, o pedido 230i) O PORTE DO CORPO 20% MAIOR -- o Recoome, o dono: *"com escala de tamanho 20% maior q uma pessoa normal"*. Chega
	/// pela ficha (`Appearance.Corpulento`, o bit 3 do segundo byte de marcas do `S2C.PeerLook`) e cresce pelos pes, como o gigante.
	/// </summary>
	public const float PorteDoCorpulento = 1.2f;

	/// <summary>
	/// DEFEITO INJETADO (bancada `--diagv030`): o boneco ignora a Forma Gigante -- o buff liga no servidor e o desenho fica
	/// do tamanho de sempre, o jogo de antes. Lido pelo <see cref="AplicarOPorte"/>. Falso em jogo, sempre.
	/// </summary>
	public static bool GiganteSoNoServidorDeTeste;

	/// <summary>O porte em que o corpo esta desenhado. Pra bancada.</summary>
	public float PorteDeTeste => _corpo != null && IsInstanceValid(_corpo) ? _corpo.Scale.Y : 1f;

	/// <summary>
	/// (2026-10-15) O TAMANHO DO CORPO NA TELA, em corpos de 32 px: a altura do quadro mais alto vestido (a folha do corpo,
	/// ou a arte da forma -- o macaco de 96 da 3), vezes o porte (o gigante 2, o Orange 1,15), vezes a escala deste node (o
	/// crescimento do Oozaru). E o que a chama acompanha (`SpriteDeAura.AcompanharOCorpo`) -- o dono: *"personagens
	/// gigantes como oozaru a aura n muda de tamanho pra ficar proporcional, faça isso pro namek gigante tb e outras
	/// formas gigantes"*.
	///
	/// AS ALTURAS SAO MEDIDAS SO QUANDO A FOLHA TROCA (a referencia e comparada a cada leitura, e medir um quadro so acontece
	/// na virada): a chama le isto a cada quadro, e um quadro novo medido por leitura seria lixo pro coletor.
	/// </summary>
	public float TamanhoDoCorpo
	{
		get
		{
			SpriteFrames? doCorpo = _corpo != null && IsInstanceValid(_corpo) ? _corpo.SpriteFrames : null;
			if (!ReferenceEquals(doCorpo, _folhaDoCorpoMedida))
			{
				_folhaDoCorpoMedida = doCorpo;
				float h = TamanhoDoQuadro(doCorpo).Y;
				_alturaDoCorpo = h > 0 ? h : Celula;
			}
			SpriteFrames? daForma = _corpoDaForma != null && IsInstanceValid(_corpoDaForma) ? _corpoDaForma.SpriteFrames : null;
			if (!ReferenceEquals(daForma, _folhaDaFormaMedida))
			{
				_folhaDaFormaMedida = daForma;
				_alturaDaForma = daForma == null ? 0 : TamanhoDoQuadro(daForma).Y;
			}
			return Math.Max(_alturaDoCorpo, _alturaDaForma) / Celula * _porte * Scale.Y;
		}
	}

	private SpriteFrames? _folhaDoCorpoMedida, _folhaDaFormaMedida;
	private float _alturaDoCorpo = Celula, _alturaDaForma;

	/// <summary>
	/// A ULTIMA FICHA VESTIDA, e a raca com que ela foi lida. So a <see cref="BaseDaFicha"/> usa.
	///
	/// E a referencia viva de proposito: a tela de criacao mexe no proprio objeto e chama o
	/// <see cref="Vestir"/> de novo, entao a base derivada acompanha sem ninguem ter que avisar.
	/// </summary>
	private Appearance? _ficha;
	private string _racaDaFicha = "";
	// (2026-12-16, o pedido 406) A folha que a tela esta vestindo decide tambem para os observadores.
	internal int CorpoParaZanzoken => _racaDaFicha == "Demon" ? _ficha?.Corpo ?? -1 : -1;

	// (2026-12-18, o pedido 430) Mesma paleta para a previa, o corpo definitivo e os cubos.
	internal Rgb Roxo430 => _ficha?.CorJanemba ?? Jandirus.Core.Races.EvolucaoDemonio.CorPrimaria;
	internal Rgb Vermelho430 => _ficha?.CorJanemba2 ?? Jandirus.Core.Races.EvolucaoDemonio.CorSecundaria;

	/// <summary>O catalogo com que a ultima ficha foi vestida -- e ele quem sabe a tinta do corpo de cada raca (<see cref="PintarCorpo"/>).</summary>
	private VisualCatalog? _catalogoDaFicha;

	// =====================================================================
	// FERIDAS
	// =====================================================================
	/// <summary>Quem recebe ferida, e de que tipo. Ver o bloco `ferida_modo` no shader.</summary>
	private const int ModoNada = 0, ModoPele = 1, ModoPano = 2;

	/// <summary>A ultima mascara aplicada -- pra nao reescrever dez uniformes por quadro.</summary>
	private Jandirus.Core.Combat.MascaraDeFeridas _feridas;
	private bool _temFeridas;

	/// <summary>
	/// O SORTEIO DESTE CORPO. Dois lutadores com o mesmo estrago tem manchas em lugares
	/// diferentes -- sem isto, uma briga de dois deixaria os dois com o MESMO respingo, e a
	/// coincidencia denuncia o efeito como desenho gerado.
	/// </summary>
	private float _semente;

	/// <summary>
	/// PINTA (ou rasga) o corpo conforme o estrago que o servidor mandou.
	///
	/// ============================ QUEM RECEBE O QUE ============================
	///   * CORPO -> hematoma e sangue. E a pele: ela fica roxa e depois sangra.
	///   * CORPO DA FORMA -> o mesmo da pele (2026-10-19). Ver <see cref="CorpoDaFormaQueSeFere"/>.
	///   * ROUPA -> rasgo. Pano nao fica roxo, ele abre -- e o buraco mostra a pele ferida que a
	///     camada de baixo ja pintou, que e o encaixe que faz o efeito valer a pena.
	///   * CABELO, OLHOS, RABO -> nada. Foi o que o dono pediu, e faz sentido: cabelo nao
	///     hematoma e olho nao rasga.
	/// ===========================================================================
	///
	/// So mexe nos uniformes quando a mascara MUDA. Ela vem do servidor a 5 Hz e so quando o
	/// corpo muda de cara -- reescrever dez parametros por quadro pra repetir o mesmo valor seria
	/// pagar o efeito inteiro em todo mundo da tela, o tempo todo.
	/// </summary>
	public void Ferir(Jandirus.Core.Combat.MascaraDeFeridas m, int semente)
	{
		if (_temFeridas && _feridas == m) return;
		_feridas = m;
		_temFeridas = true;
		_semente = (semente % 997) * 0.37f;

		var hema = new float[Jandirus.Core.Combat.MascaraDeFeridas.Zonas];
		var sang = new float[Jandirus.Core.Combat.MascaraDeFeridas.Zonas];
		for (int i = 0; i < hema.Length; i++)
		{
			var z = (Jandirus.Core.Combat.ZonaDeFerida)i;
			hema[i] = m.Hematoma(z);
			sang[i] = m.Sangue(z);
		}

		if (_corpo != null) AplicarFerida(_corpo, ModoPele, hema, sang);
		if (CorpoDaFormaQueSeFere is { } forma) AplicarFerida(forma, _criatura ? ModoNada : ModoPele, hema, sang);
		foreach (AnimatedSprite2D r in _roupa) AplicarFerida(r, ModoPano, hema, sang);
	}

	/// <summary>
	/// ============================ O CORPO DA FORMA TAMBEM E PELE (2026-10-19) ============================
	/// A camada de corpo proprio da forma (<see cref="_corpoDaForma"/>: o Frost Demon em TODA forma, o repouso inclusive -- a camada
	/// do degrau de repouso e a mesma folha do corpo --, o Kid Boo da Forma Pura, o Super Perfeito, a pelagem do SSJ4, o corpo
	/// musculoso) e um corpo INTEIRO e opaco desenhado POR CIMA do da base, e no Frost e no Kid Boo o da base ainda some debaixo
	/// dela (`Catalogo.CorpoDaFormaEscondeOBase`). So o `_corpo` recebia a ferida: um Frost Demon nunca mostrava roxo, sangue nem
	/// membro decepado, e o corpo musculoso do Grade 2 (opaco, do tamanho do de baixo) cobria a pele ferida do mesmo jeito. Ela
	/// recebe agora a MESMA mascara da pele, pelas tres portas por onde a pele a recebe: o `Ferir` (a mascara mudou), o
	/// <see cref="SeguirDirecaoNaAmputacao"/> (o boneco virou) e o fim do <see cref="CorpoDaForma(Jandirus.Core.Forms.CorpoDeForma)"/>
	/// (a camada NASCEU -- com material novo, que nao sabe de ferida nenhuma: e o caso de quem entra na zona e ve o Frost ja ferido,
	/// porque o `World.VestirCorpoInteiro` pinta a ferida ANTES de vestir a forma).
	///
	/// O MACACO NAO SE FERE (<see cref="_criatura"/>, modo nada): as faixas do shader (cabeca, tronco, bracos, pernas) foram
	/// medidas no corpo de 32 px de gente, e no Oozaru de 96 a faixa do "braco" cortaria o flanco do bicho. A camada passa pela
	/// porta mesmo assim, pra o modo nada APAGAR a ferida que uma forma anterior deixou no material reciclado (`_corpoDaForma ??=`).
	/// ========================================================================================================
	/// </summary>
	private AnimatedSprite2D? CorpoDaFormaQueSeFere =>
		!FeridaSoNoCorpoDeTeste && _corpoDaForma is { } s && IsInstanceValid(s) ? s : null;

	/// <summary>
	/// DEFEITO INJETADO (robo `--diagferidafrost`): a ferida e a amputacao voltam a ir SO no corpo da base e na roupa, e o corpo da
	/// forma (o do Frost Demon, por cima do da base escondido) fica limpo e inteiro -- o jogo de antes. Lido pelo
	/// <see cref="CorpoDaFormaQueSeFere"/>. Falso em jogo, sempre.
	/// </summary>
	public static bool FeridaSoNoCorpoDeTeste;

	private void AplicarFerida(AnimatedSprite2D s, int modo, float[] hema, float[] sang)
	{
		if (!IsInstanceValid(s) || s.Material is not ShaderMaterial m) return;
		m.SetShaderParameter("ferida_modo", modo);
		m.SetShaderParameter("f_hema", hema);
		m.SetShaderParameter("f_sang", sang);
		m.SetShaderParameter("ferida_semente", _semente);
		AplicarAmputacao(s);
		AtualizarCaixa(s);
	}

	/// <summary>
	/// O LADO DO CORPO NAO E O LADO DA IMAGEM, e a diferenca inverte quando o boneco vira.
	///
	/// De frente (o sprite `south`), o braco ESQUERDO dele aparece a DIREITA de quem olha -- a
	/// mesma inversao de olhar alguem no espelho. De costas (`north`) os lados coincidem; de perfil
	/// so um braco aparece e tanto faz.
	///
	/// Sem esta traducao, arrancar o braco esquerdo apagaria o direito na tela metade das vezes, e
	/// o jogador veria o boneco discordando do paperdoll (que mostra o lado certo).
	/// </summary>
	private void AplicarAmputacao(AnimatedSprite2D s)
	{
		if (!IsInstanceValid(s) || s.Material is not ShaderMaterial m) return;

		(Vector2 braco, Vector2 perna) = LadosDaAmputacao();
		m.SetShaderParameter("amp_braco", braco);
		m.SetShaderParameter("amp_perna", perna);
		PorMembros481(s, m);
	}

	/// <summary>
	/// (2026-12-22, o pedido 481) O MAPA DOS MEMBROS vai junto com a ferida em toda camada de folha nova, e sai dela quando a camada volta a uma
	/// folha antiga. Os dois modelos baixos usam o do jovem, como na roupa.
	/// </summary>
	private void PorMembros481(AnimatedSprite2D s, ShaderMaterial m)
	{
		bool tem = s.SpriteFrames?.HasMeta("g480") == true && !MembrosPorFaixaDeTeste;
		m.SetShaderParameter("membros_tem", tem);
		if (!tem) return;
		m.SetShaderParameter("membros_fundo", !MembroAbreBuracoDeTeste);
		m.SetShaderParameter("membros", Geracoes480.Membros(RoupaPequena480, (CorpoDaFormaQueSeFere ?? _corpo)?.SpriteFrames).Textura);
		m.SetShaderParameter("amp_dele", new Vector4(Falta(Jandirus.Core.Combat.MascaraDeFeridas.Membro.BracoEsq),
			Falta(Jandirus.Core.Combat.MascaraDeFeridas.Membro.BracoDir),
			Falta(Jandirus.Core.Combat.MascaraDeFeridas.Membro.PernaEsq), Falta(Jandirus.Core.Combat.MascaraDeFeridas.Membro.PernaDir)));
		float Falta(Jandirus.Core.Combat.MascaraDeFeridas.Membro membro) => _feridas.Perdeu(membro) ? 1f : 0f;
	}

	/// <summary>DEFEITO INJETADO (bancada --geracoes480): a base nova volta a perder membro pela faixa do corpo em pe. Falso em jogo, sempre.</summary>
	internal static bool MembrosPorFaixaDeTeste;

	/// <summary>DEFEITO INJETADO (bancada --geracoes480): o braco arrancado de lado volta a abrir um buraco no peito. Falso em jogo, sempre.</summary>
	internal static bool MembroAbreBuracoDeTeste;

	/// <summary>
	/// O braco e a perna que faltam, ja no lado da IMAGEM (x = metade esquerda, y = direita) -- a traducao do bloco acima. Um
	/// metodo so porque dois leem: o material (<see cref="AplicarAmputacao"/>) e a mascara do pedaco solto (<see cref="AtualizarSoltos"/>),
	/// e duas copias da troca de lado discordariam na primeira mexida.
	/// </summary>
	private (Vector2 Braco, Vector2 Perna) LadosDaAmputacao()
	{
		bool espelha = _facing is Facing.South;
		Vector2 Lados(bool esq, bool dir) => espelha
			? new Vector2(dir ? 1 : 0, esq ? 1 : 0)
			: new Vector2(esq ? 1 : 0, dir ? 1 : 0);

		return (Lados(_feridas.Perdeu(Jandirus.Core.Combat.MascaraDeFeridas.Membro.BracoEsq),
					  _feridas.Perdeu(Jandirus.Core.Combat.MascaraDeFeridas.Membro.BracoDir)),
				Lados(_feridas.Perdeu(Jandirus.Core.Combat.MascaraDeFeridas.Membro.PernaEsq),
					  _feridas.Perdeu(Jandirus.Core.Combat.MascaraDeFeridas.Membro.PernaDir)));
	}

	/// <summary>
	/// A direcao mudou: os lados do corpo trocam de lado na imagem, entao a amputacao tem que ser
	/// reescrita. So faz trabalho se houver membro faltando.
	/// </summary>
	private void SeguirDirecaoNaAmputacao()
	{
		if (!_temFeridas || _feridas.Amputados == Jandirus.Core.Combat.MascaraDeFeridas.Membro.Nenhum) return;
		if (_corpo != null) AplicarAmputacao(_corpo);
		if (CorpoDaFormaQueSeFere is { } forma) AplicarAmputacao(forma);
		foreach (AnimatedSprite2D r in _roupa) AplicarAmputacao(r);
	}

	/// <summary>
	/// Reaplica a mascara depois de uma troca de roupa.
	///
	/// Camada de roupa NASCE limpa: `Vestir` cria um `AnimatedSprite2D` novo com material novo, e
	/// o material novo nao sabe de ferida nenhuma. Sem esta volta, trocar de camisa no meio de uma
	/// luta curava a roupa -- e trocar de roupa nao fecha ferimento.
	/// </summary>
	/// <summary>
	/// Em que modo cada familia de camada esta. SO PRA BANCADA (`--diagferida`).
	///
	/// Devolve (corpo, quantas roupas em modo pano, quantas OUTRAS camadas fora do modo 0) -- e a
	/// terceira que importa: ela e zero quando cabelo, olhos e rabo ficaram de fora, como o dono
	/// pediu. Sem isto, "so o corpo e a roupa recebem" seria afirmacao minha.
	/// </summary>
	public (int Corpo, int Roupas, int Outras) ModosDeTeste()
	{
		int Modo(AnimatedSprite2D? s) =>
			s != null && IsInstanceValid(s) && s.Material is ShaderMaterial m
				? (int)m.GetShaderParameter("ferida_modo") : -1;

		int roupas = _roupa.Count(r => Modo(r) == ModoPano);
		int outras = 0;
		foreach (AnimatedSprite2D? o in new[] { _cabelo, _olhos, _rabo })
			if (o != null && Modo(o) > 0) outras++;

		return (Modo(_corpo), roupas, outras);
	}

	/// <summary>
	/// A TINTA GRAVADA em cada camada de roupa: a cor e o modo. SO PRA BANCADA.
	///
	/// Nao ha outro jeito de provar que a cor CHEGOU AO DESENHO -- um shader nao devolve nada, e a
	/// alternativa seria olhar uma foto e confiar no olho.
	/// </summary>
	public List<(Vector3 Cor, int Modo)> TintaDaRoupaDeTeste()
	{
		var fora = new List<(Vector3, int)>();
		foreach (AnimatedSprite2D r in _roupa)
			if (IsInstanceValid(r) && r.Material is ShaderMaterial m)
				fora.Add((m.GetShaderParameter("tinta").AsVector3(), (int)m.GetShaderParameter("tinta_modo")));
		return fora;
	}

	/// <summary>
	/// AS FOLHAS DE ROUPA QUE ESTE CORPO ESTA VESTINDO, na ordem das camadas. SO PRA BANCADA.
	///
	/// A <see cref="TintaDaRoupaDeTeste"/> ja diz de que cor cada camada esta; esta diz QUAL peca cada
	/// uma e -- que e a pergunta da fusao ("a Metamoro veste so o colete; a Potara veste o brinco MAIS a
	/// roupa de quem convidou"). Sem ela, uma bancada de roupa so poderia contar camadas.
	/// </summary>
	public List<string> RoupasNoCorpoDeTeste()
	{
		var fora = new List<string>();
		foreach (AnimatedSprite2D r in _roupa)
			if (IsInstanceValid(r) && r.SpriteFrames?.ResourcePath is { Length: > 0 } p)
				fora.Add(p);
		return fora;
	}

	/// <summary>O shader sabe que o desenho esta deitado? SO PRA BANCADA (`--diagferida`).</summary>
	public bool DeitadoDeTeste => _deitadoEnviado;

	/// <summary>A caixa do quadro que o corpo mandou pro shader. SO PRA BANCADA.</summary>
	public (float Min, float Max)? CaixaDeTeste()
	{
		if (_corpo is not { } s || !IsInstanceValid(s) || s.Material is not ShaderMaterial m) return null;
		Vector2 mn = m.GetShaderParameter("quadro_min").AsVector2();
		Vector2 mx = m.GetShaderParameter("quadro_max").AsVector2();
		return (mn.X + mn.Y, mx.X + mx.Y);
	}

	/// <summary>
	/// A FERIDA COMO O SHADER A VE -- lida do MATERIAL da pele, e nao da mascara guardada no campo.
	///
	/// ============================ POR QUE O CAMPO NAO BASTA MAIS ============================
	/// Mesmo motivo do <see cref="ContornoNoMaterialDeTeste"/>, e desde que a vida alheia saiu do
	/// fio (ver `EntityState`) ele pesa mais: o GRAU e a UNICA coisa que o outro cliente recebe
	/// sobre como este corpo esta. "A mascara chegou no dicionario" nao e o fim da cadeia -- entre
	/// o dicionario e o pixel ainda ha o <see cref="Ferir"/>, e um `Ferir` que nao rodasse (ou que
	/// rodasse antes de a camada nascer) deixaria o corpo alheio LIMPO na tela com a mascara certa
	/// guardada na memoria. Ninguem repara: e o defeito mais barato que sobrou nesta via.
	///
	/// OS DOIS PARES DE AMPUTACAO VEM JA TRADUZIDOS pro lado da IMAGEM (ver
	/// <see cref="AplicarAmputacao"/>) porque e isso que esta escrito no material -- devolver o lado
	/// do CORPO aqui obrigaria a bancada a desfazer o espelho, ou seja a repetir a conta que ela
	/// esta conferindo.
	/// ========================================================================================
	/// </summary>
	public (float[] Hema, float[] Sang, Vector2 AmpBraco, Vector2 AmpPerna)? FeridaNoMaterialDeTeste()
	{
		if (_corpo is not { } s || !IsInstanceValid(s) || s.Material is not ShaderMaterial m) return null;
		return (m.GetShaderParameter("f_hema").AsFloat32Array(),
				m.GetShaderParameter("f_sang").AsFloat32Array(),
				m.GetShaderParameter("amp_braco").AsVector2(),
				m.GetShaderParameter("amp_perna").AsVector2());
	}

	private void ReaplicarFeridas()
	{
		if (!_temFeridas) return;
		Jandirus.Core.Combat.MascaraDeFeridas m = _feridas;
		_temFeridas = false;   // forca o `Ferir` a passar pelo caminho inteiro
		Ferir(m, (int)(_semente / 0.37f));
	}

	/// <summary>Soma a cor por cima -- o `ICON_ADD` do BYOND. Corpo, cabelo e olho usam este.</summary>
	private const int ModoSoma = 0;

	/// <summary>
	/// TROCA A COR mantendo o sombreado do desenho. E o modo da ROUPA.
	///
	/// ============================ POR QUE A ROUPA NAO PODE SOMAR ============================
	/// Somar so CLAREIA. Em 8 bits: gi branco (255,255,255) + azul = branco -- nao acontece nada.
	/// Gi vermelho + azul = MAGENTA, nao azul. E o unico resultado alcancavel e sempre mais claro
	/// que o original.
	///
	/// Isso serve pro cabelo (base preta, e o dourado do Super Saiyajin E clareamento) e serve pro
	/// olho (o sprite base do DM e `Eyes_Black`). Nao serve pra um catalogo de roupa que ja vem
	/// PINTADO. O dono pediu "mudar as cores das roupas... pra deixar mais customizavel", e com
	/// soma a maioria das pecas nao mudaria de cor nenhuma.
	///
	/// DIVERGE DO DM DE PROPOSITO: la a tintura de roupa era comprada e assada no icone com `+=`,
	/// que e ICON_ADD -- ou seja, o original tinha exatamente esta limitacao.
	/// ========================================================================================
	/// </summary>
	private const int ModoMatiz = 1;

	// (2026-12-20, o pedido 475) Mesmos valores de pintar_cauda em Pele419.gdshaderinc. Rastro e miragem copiam o modo.
	private const int ModoCaudaMarrom = 2, ModoCaudaForma = 3, ModoCaudaSoma = 4, ModoCaudaSsj4 = 5, ModoCaudaOuro480 = 6;

	// (2026-12-18, o pedido 448) A cor ausente conserva o pixel do desenho. Preto e branco sao escolhas validas.
	private bool PintarBio448(AnimatedSprite2D camada, string folha)
	{
		if (_ficha is not { } f || !Jandirus.Core.Races.BioAndroids.EhBio(_racaDaFicha)) return false;
		int forma = PeleNeutra419.IndiceBio448(folha);
		if (forma < 0) return false;
		Vector3[]? tons = null;
		for (int i = 0; i < Jandirus.Core.Appearance.Appearance.CanaisBio448(forma); i++)
		{
			if (f.CorBio448(forma, i) is not { } cor) continue;
			tons ??= [.. Enumerable.Repeat(-Vector3.One, 8)];
			tons[i] = Tinta.DaFicha(cor).Cor;
		}
		if (tons == null || PeleNeutra419.De(folha, Jovem480) is not { } mascara) return false;
		camada.SelfModulate = Colors.White;
		Tingir(camada, Tinta.Nenhuma with { Pele = mascara, Bio = tons });
		return true;
	}

	/// <summary>
	/// ============================ A TINTA E UM VALOR SO: A COR E A OPERACAO ============================
	/// `tinta` e `tinta_modo` eram DOIS uniformes independentes, escritos de seis lugares -- e um deles
	/// (o rabo) escrevia so a cor. Enquanto forem dois campos livres, o estado "modo MATIZ com a cor que
	/// sobrou" e REPRESENTAVEL, e ele nao e um arranhao: o matiz DESCARTA o RGB da arte e devolve
	/// `tinta x (luminancia x 2)`, entao matiz com tinta zero e PRETO CHAPADO -- mecha clara e mecha
	/// escura viram o mesmo tom e o desenho inteiro vira silhueta sem relevo.
	///
	/// Foi a hipotese numero um do relato *"parece q tem algo pintando o cabelo ... n era tao escuro
	/// assim antes"*, e ela ficou de pe ate a bancada medir que a causa era outra (o shader elevando a
	/// folha AO QUADRADO -- ver o bloco do `COLOR` no `Personagem.gdshader`). Ou seja: a combinacao ruim
	/// nunca chegou a acontecer, mas ela era **digitavel** -- bastava um chamador escrever um dos dois.
	///
	/// Aqui os dois viram UM valor, e nao ha construtor que produza matiz sem cor: <see cref="Nenhuma"/>
	/// e SOMA por definicao, e o <c>De</c> exige a cor pra sequer aceitar o modo. O par so alcanca o
	/// material pelo <see cref="Escrever"/>, que grava os dois uniformes na mesma linha. Escrever um sem
	/// o outro deixou de ser possivel de digitar -- que e o unico conserto que sobrevive ao proximo
	/// chamador.
	///
	/// ============================ E PRETO CONTINUA SENDO TINTA LEGITIMA ============================
	/// O atalho tentador era o shader tratar preto como neutro no matiz. ESTA DESCARTADO, e foi medido e
	/// nao suposto: a cor da roupa sai de um `ColorPicker` livre (`CreationScreen.cs:416`), entao preto e
	/// uma escolha que o jogador PODE fazer, e no matiz "roupa preta" e preto chapado mesmo -- e o que a
	/// peca deve parecer. O que nao pode existir e o MODO SEM COR, e e disso que este tipo cuida.
	/// ==============================================================================================
	/// </summary>
	private readonly record struct Tinta(Vector3 Cor, int Modo, Texture2D? Pele = null, Vector3? Segunda = null, Vector3[]? Bio = null)
	{
		/// <summary>Sem tinta: a arte crua. SOMA com zero e o unico neutro -- ver o bloco acima.</summary>
		public static readonly Tinta Nenhuma = new(Vector3.Zero, ModoSoma);

		/// <summary>A cor da FORMA (ja em `Color` do Godot). Nula = sem tinta, e ai o modo e SOMA.</summary>
		public static Tinta De(Color? cor, bool matiz = false) =>
			cor is { } c ? new Tinta(new Vector3(c.R, c.G, c.B), matiz ? ModoMatiz : ModoSoma) : Nenhuma;

		/// <summary>A cor da FICHA (o `Rgb` de 8 bits do Core). Nula = sem tinta.</summary>
		public static Tinta DaFicha(Rgb? cor, bool matiz = false) =>
			cor is { } c
				? new Tinta(new Vector3(c.R / 255f, c.G / 255f, c.B / 255f), matiz ? ModoMatiz : ModoSoma)
				: Nenhuma;

		// (2026-12-17, o pedido 419) Preto e uma escolha de pele. So a ausencia da cor deixa a folha natural.
		public static Tinta DaPele(Rgb? cor, string folha, bool matiz = false, bool jovem = false) =>
			cor == null ? Nenhuma : DaFicha(cor, matiz) with { Pele = PeleNeutra419.De(folha, jovem) };

		// (2026-12-17, o pedido 419) O mesmo material pode voltar a vestir uma folha sem mascara.
		public void Escrever(ShaderMaterial m)
		{
			m.SetShaderParameter("tinta_modo", Modo);
			m.SetShaderParameter("tinta", Cor);
			PeleNeutra419.Aplicar(m, Pele, Segunda, Bio);
		}

		/// <summary>
		/// A tinta que ESTA num material -- o par inteiro, lido pela mesma porta por onde entrou. E o que a foto
		/// do corpo usa pra levar a cor de cada camada (<see cref="Fotografar(bool)"/>).
		/// </summary>
		public static Tinta Do(ShaderMaterial m) =>
			new(m.GetShaderParameter(NomeDaTinta).AsVector3(), m.GetShaderParameter(NomeDoModo).AsInt32(),
				PeleNeutra419.Ler(m), PeleNeutra419.Secundaria(m), PeleNeutra419.Cores448(m));

		/// <summary>
		/// (2026-12-06, o pedido 304) A COR QUE ESTA TINTA DA A UM PIXEL DA ARTE (0..1): a MESMA conta do `fragment` do `Personagem.gdshader`
		/// -- a matiz pela luminancia x 2, ou a soma, presas em 1. E a cor da sobrancelha (<see cref="PintarSobrancelha"/>).
		/// </summary>
		public Vector3 NaArte(Vector3 arte) => Modo == ModoMatiz
			? (Cor * (arte.Dot(Luminancia) * 2f)).Clamp(Vector3.Zero, Vector3.One)
			: (arte + Cor).Clamp(Vector3.Zero, Vector3.One);

		private static readonly Vector3 Luminancia = new(0.299f, 0.587f, 0.114f);

		// Guardados pelo motivo de sempre: a `string` viraria um `StringName` novo por leitura, e a foto do
		// rastro le uma tinta por camada por foto.
		private static readonly StringName NomeDaTinta = "tinta", NomeDoModo = "tinta_modo";
	}

	/// <summary>
	/// A tinta e o modo que estao no material de uma camada da FOTO DA MIRAGEM, pra `Zanzoken.Deixar` leva-los
	/// ao material que entra no lugar. `null` = a camada nao tem material de tinta (a arte crua).
	/// </summary>
	public static (Vector3 Cor, int Modo)? TintaDoMaterial(Material? m) =>
		m is ShaderMaterial sm && sm.Shader == ShaderTinta && Tinta.Do(sm) is var t ? (t.Cor, t.Modo) : null;

	/// <summary>Pinta esta camada. <see cref="Tinta.Nenhuma"/> = a cor natural do sprite.</summary>
	private static void Tingir(AnimatedSprite2D s, Tinta t)
	{
		if (s.Material is ShaderMaterial m) t.Escrever(m);
	}

	// (2026-12-20, o pedido 470) A tinta unica antiga continua com a regra de matiz. Uma familia sem
	// escolha usa os pixels exatos do atlas, inclusive quando o usuario seleciona a propria cor padrao.
	private static Tinta TintaDaPeca470(PecaDeRoupa peca, bool jovem = false, bool nova = false, bool feminina = false, bool bulk = false)
	{
		if (string.IsNullOrEmpty(peca.Cores470)) return Tinta.DaFicha(peca.Cor, matiz: true);
		Vector3[]? tons = null;
		for (int i = 0, n = PaletaRoupa470.Canais(peca.Caminho); i < n; i++)
		{
			if (peca.Cor470(i) is not { } cor || cor.Equals(PaletaRoupa470.Padrao(peca.Caminho, i))) continue;
			tons ??= [.. Enumerable.Repeat(-Vector3.One, 8)];
			tons[i] = Tinta.DaFicha(cor).Cor;
		}
		if (tons == null || AtlasDeRoupa470.Mascara(peca.Caminho, jovem, nova, feminina, bulk) is not { } mapa) return Tinta.Nenhuma;
		return Tinta.Nenhuma with { Pele = mapa, Bio = tons };
	}

	// (2026-12-20, o pedido 470) O icone recebe a mesma mascara que a peca vestida.
	internal static ShaderMaterial? MaterialDaPeca470(PecaDeRoupa? peca, Texture2D? icone = null)
	{
		if (peca is not { } p) return null;
		if (string.IsNullOrEmpty(p.Cores470)) return MaterialDeRoupa(p.Cor);
		var tinta = TintaDaPeca470(p);
		if (tinta.Pele == null) return null;
		// (2026-12-22, o pedido 481) O icone da arte nova e um quadro solto, e o mapa das familias dele tambem.
		if (icone?.HasMeta("retrato481") == true && Geracoes480.FamiliasDoRetrato(p.Caminho) is { } mapa) tinta = tinta with { Pele = mapa };
		var material = new ShaderMaterial { Shader = ShaderTinta };
		tinta.Escrever(material);
		return material;
	}

	/// <summary>
	/// O MATERIAL QUE PINTA UMA PECA DE ROUPA FORA DO BONECO -- o icone dela na mochila (`TelaDeInventario`).
	/// E o MESMO shader e a MESMA tinta (MATIZ) que a peca recebe no corpo, pela mesma porta (<see cref="Tinta"/>):
	/// um `Modulate` no icone multiplicaria a arte, e a camisa tingida de azul apareceria na mochila numa cor
	/// e no corpo noutra. Nulo sem cor -- a peca crua nao precisa de material.
	/// </summary>
	public static ShaderMaterial? MaterialDeRoupa(Rgb? cor)
	{
		if (cor == null) return null;
		var m = new ShaderMaterial { Shader = ShaderTinta };
		Tinta.DaFicha(cor, matiz: true).Escrever(m);
		return m;
	}


	// =====================================================================
	// APARENCIA
	// =====================================================================
	/// <summary>
	/// Monta (ou remonta) as camadas a partir da ficha de aparencia. Pode ser chamado a cada
	/// mexida na tela de criacao -- e o que faz a previa ser AO VIVO.
	/// </summary>
	public void Vestir(VisualCatalog cat, Appearance ap, string raca, string genero)
	{
		Garantir();

		// A FICHA FICA, e e o que faz a `BaseDaFicha` funcionar: daqui pra frente "voltar ao normal"
		// PERGUNTA a ficha em vez de consultar uma copia tirada em algum momento do passado. Ver o bloco
		// da `BaseDaFicha` -- e o que apagou os tres registros de "guarde a cor pra devolver".
		_ficha = ap;
		_racaDaFicha = raca;
		_catalogoDaFicha = cat;

		// --- corpo ---
		_jovemDaFicha480 = ap.Jovem480 && !ap.Bebe;
		_baseDoPainel = cat.CorpoSprite(ap, raca, genero);
		if (ap.Freeza480) _baseDoPainel = Geracoes480.DoChefe(_baseDoPainel);
		_jovemDaFicha480 &= PaletaCorpo481.TemJovem(_baseDoPainel);
		Trocar(_corpo!, _baseDoPainel);
		_trajeNovo480 = Molde480;
		_feminina = genero.StartsWith("F", StringComparison.OrdinalIgnoreCase);
		// SO O TOM DO NAMEKUSEIJIN (o `Brilho` 1,18/0,82 de `VisualCatalog.TintaDoCorpo`; 1,0 pro resto,
		// e 1,0 e o neutro da multiplicacao). ESTA LINHA ESTEVE MORTA junto com a tinta da colada: o
		// `Personagem.gdshader` descartava o `self_modulate` no `COLOR = c`, e o efeito era exatamente o
		// que o comentario do catalogo diz que nao pode acontecer -- "os quatro tons de Namekuseijin
		// sairiam todos iguais".
		//
		// Ver o bloco do `COLOR` no shader. (Quem escreve os dois canais do corpo e o `PintarCorpo`: a ficha, e por
		// cima dela o potencial desperto e a forma vestida.)
		PintarCorpo();
		// (2026-10-15) E O PORTE: a Forma Gigante chega pela ficha (`Appearance.Gigante`) -- ver `AplicarOPorte`.
		AplicarOPorte();

		// --- roupa: uma camada por peca, na ordem em que foi vestida ---
		_cabeloCoberto442 = ap.CapaceteDoRelogio || ap.Roupa.Any(p => Fechada442(p.Caminho));
		while (_roupa.Count > ap.Roupa.Count)
		{
			AnimatedSprite2D velha = _roupa[^1];
			_roupa.RemoveAt(_roupa.Count - 1);
			Descartar(velha);
		}
		for (int i = 0; i < ap.Roupa.Count; i++)
		{
			if (i >= _roupa.Count) _roupa.Add(NovaCamada(2 + i));
			// (2026-12-18, o pedido 432) A faixa fica logo abaixo do cabelo e acima das outras roupas. A camada pode voltar a vestir roupa comum.
			bool faixa = ap.Roupa[i].Caminho == "res://Assets/Sprites/Clothes/Bardock432/Bandana Bardock.tres";
			bool brinco = Novo480 && Geracoes480.EhBrinco(ap.Roupa[i].Caminho);
			_roupa[i].SetMeta("ordem", faixa || brinco ? 9 : 2 + i);
			Trocar(_roupa[i], ap.Roupa[i].Caminho);

			// ============================ A COR VEM DEPOIS, E VEM SEMPRE ============================
			// FORA do `Trocar`, porque ele SAI ANTECIPADO quando o caminho e o mesmo -- mexer so na
			// cor nao mudaria um pixel, e a previa da criacao ficaria muda.
			//
			// E SEM `if (cor != null)`, porque a camada e RECICLADA entre chamadas: o material (e a
			// tinta gravada nele) sobrevive. Condicionar deixaria a cor velha grudada ao desmarcar o
			// "cor", e faria a peca 0 herdar a cor da peca que estava ali antes quando a lista
			// desliza. E o mesmo cuidado que o cabelo ja toma na linha do `Tingir` dele.
			// =======================================================================================
			Tingir(_roupa[i], TintaDaPeca470(ap.Roupa[i], RoupaPequena480, Novo480, RegataFeminina480, Bulk480));
		}

		// --- o que se USA: os pesos (por cima da roupa) e o scouter (no rosto, por cima do cabelo) ---
		// Dono, 2026-10-13: *"equipar o scouter e o peso n aparece no sprite do personagem como overlay (oq deveria)"*.
		// Os dois chegam na ficha visual como fatos do corpo (`Appearance.PesosNoCorpo` / `ScouterNoRosto`, do
		// `S2C.PeerLook`); a regra de quem aparece mora em `Items.EquipamentoNoCorpo`.
		VestirOQueSeUsa(ref _pesos, ap.PesosNoCorpo.Length > 0 ? ap.PesosNoCorpo : null, OrdemDosPesos);
		VestirOQueSeUsa(ref _scouter, ap.ScouterNoRosto ? Jandirus.Core.Items.EquipamentoNoCorpo.FolhaDoScouter : null, OrdemDoScouter);
		// (v0.2.1) as luvas e as botas de dreno vestidas -- `usr.overlayList += icon` (`Tier 1.5.dm:273` e `:309`).
		VestirOQueSeUsa(ref _luvasDeDreno, ap.LuvasDeDreno ? Jandirus.Core.Items.EquipamentoNoCorpo.FolhaDasLuvasDeDreno : null, OrdemDasLuvasDeDreno);
		VestirOQueSeUsa(ref _botasDeDreno, ap.BotasDeDreno ? Jandirus.Core.Items.EquipamentoNoCorpo.FolhaDasBotasDeDreno : null, OrdemDasBotasDeDreno);
		// (v0.2.1) o barco embaixo de quem veleja -- a `Boat.dmi`, que no original anda sob o piloto (`Boat.dm:44-47`).
		VestirOQueSeUsa(ref _barco, ap.NoBarco ? Jandirus.Core.Tech.Barco.Folha : null, OrdemDoBarco);
		// (v0.2.1) o capacete do "Henshin!" -- `usr.updateOverlay(/obj/overlay/clothes/henshin, storedclothesicon)` (`Teleports.dm:162`).
		VestirOQueSeUsa(ref _capaceteDoRelogio, ap.CapaceteDoRelogio ? Jandirus.Core.Tech.Teleporte.FolhaDoCapacete : null, OrdemDoCapaceteDoRelogio);

		// --- cabelo: acima da roupa, como no jogo (plano 4 contra 3) ---
		string? cabelo = VisualCatalog.TemCabelo(raca) && !Jandirus.Core.Races.EvolucaoDemonio.EhCorpoEvoluido(ap.Corpo)
			? cat.SpriteDoCabelo(ap.Cabelo) : null;
		if (cabelo == null)
		{
			_ouro477 = _dominado480 = false;
			if (_cabelo != null) { Descartar(_cabelo); _cabelo = null; }
		}
		else
		{
			_cabelo ??= NovaCamada(10);
			TrocarCorte477(cabelo, false);
			// TROCAR DE APARENCIA REDEFINE O BASE. Sem isto, quem mudasse de penteado no
			// guarda-roupa voltaria ao penteado ANTIGO ao sair de uma forma.
			_cabeloBase = _cabeloAtual = cabelo;
			// A MESMA EXPRESSAO QUE O `BaseDaFicha` devolve ao reverter -- de proposito, e e a unica coisa
			// que precisa ser verdade. Aqui morava um `_tintaDoCabeloGuardada = false` pra corrigir um
			// registro que envelhecia quando o jogador trocava de cor no guarda-roupa; sem registro nao ha
			// o que envelhecer. (O `_cabeloBase` da linha acima continua: aquele e o PENTEADO, e o penteado
			// nao esta na ficha em forma de arquivo -- e resolvido pelo catalogo.)
			Tingir(_cabelo, BaseDaFicha(CamadaTingida.Cabelo));
		}

		// --- olhos: um sprite so -- o jogo tem exatamente um arquivo ---
		if (cat.Olhos == null)
		{
			if (_olhos != null) { Descartar(_olhos); _olhos = null; }
		}
		else
		{
			_olhos ??= NovaCamada(11);
			Trocar(_olhos, cat.Olhos);
			// Irma da linha do cabelo: a MESMA expressao que o `BaseDaFicha` devolve ao reverter.
			Tingir(_olhos, BaseDaFicha(CamadaTingida.Olho));
		}

		MontarRabo();
		// O RABO SEGUE O CABELO DA FICHA (metade da cor -- ver `BaseDaFicha`), e a ficha acabou de mudar: o
		// `MontarRabo` so veste o rabo que NASCE, e o que ja existia ficaria com a cor do cabelo de antes. A
		// MESMA expressao do nascimento (`RevestirRaboRecemNascido`): a tinta da forma, se houver, vence.
		PintarRabo(_formaVestida);

		// A AUREOLA AO LADO DO RABO, e pelo mesmo motivo: as duas sao camadas de ESTADO (o servidor
		// manda, e podem estar ligadas quando uma troca de aparencia chega). No-op quando nada
		// mudou -- `Trocar` sai antecipado com o mesmo caminho, e sem morte nao ha camada nenhuma.
		MontarAureola();

		// ============================ O CORPO DA FORMA E REFEITO, PORQUE A PELE PODE TER MUDADO ============================
		// So o <see cref="Jandirus.Core.Forms.CorpoDeForma.Musculoso"/> depende de quem esta dentro
		// dele, e ele resolve o arquivo na hora em que e vestido. Quem trocar de tom de pele no
		// guarda-roupa DENTRO de um Grade 2 (ou de um Legendary) ficaria com o musculo da pele
		// ANTIGA por cima do corpo novo -- moreno de cabeca e claro de tronco -- ate a proxima troca
		// de forma.
		//
		// Uma linha, e ela e no-op pra todo o resto: `Nenhum` sai pelo caminho de remover uma camada
		// que nao existe, e o SSJ4/Oozaru revestem a mesma folha (o `Trocar` de dentro do
		// `CorpoDaForma` nem chega a ser chamado -- o `SpriteFrames` e reatribuido igual).
		// ==============================================================================================================
		CorpoDaForma(_corpoPedido);

		// (2026-12-06, o pedido 304) A SOBRANCELHA DEPOIS DAS DUAS CAMADAS DE CORPO: a ficha nova pode ter trocado a folha do corpo (a pele)
		// e, com ela, a do musculoso logo acima -- e a mascara armada em cada material tem de ser a da folha vestida. O `TingirCabelo` so
		// passa na troca de forma, e este metodo nao o chama; na base esta linha escreve o modo 0.
		PintarSobrancelha();   // a das folhas que a ficha vestiu

		Reordenar();
		Aplicar(force: true);

		// (Camada NOVA nasce visivel, e uma troca de aparencia pode chegar a qualquer instante --
		// inclusive com o jogador virado macaco. Quem impede um penteado de 32 px de aparecer
		// flutuando no peito de um Oozaru e o `Aplicar` logo acima, pela `Escondida`.)

		// A ROUPA NOVA NASCE LIMPA, e trocar de roupa nao fecha ferimento. Ver `ReaplicarFeridas`.
		ReaplicarFeridas();
	}

	/// <summary>As camadas do que se usa -- nulas quando o corpo nao usa. Ver <see cref="VestirOQueSeUsa"/>.</summary>
	private AnimatedSprite2D? _pesos, _scouter, _luvasDeDreno, _botasDeDreno, _barco, _capaceteDoRelogio;

	/// <summary>O capacete do "Henshin!" fica por cima de tudo, do scouter inclusive: ele cobre a cabeca.</summary>
	private const int OrdemDoCapaceteDoRelogio = 13;

	/// <summary>O barco fica por baixo de tudo: o corpo vai dentro dele.</summary>
	private const int OrdemDoBarco = -1;

	/// <summary>Este boneco esta desenhado dentro de um barco? Pra bancada.</summary>
	public bool NoBarcoDeTeste => _barco != null && IsInstanceValid(_barco);

	/// <summary>As luvas e as botas de dreno ficam logo acima dos pesos, e por baixo do cabelo (10).</summary>
	private const int OrdemDasLuvasDeDreno = 7, OrdemDasBotasDeDreno = 8;

	/// <summary>O que este boneco veste de dreno: (as luvas, as botas). Pra bancada.</summary>
	public (bool Luvas, bool Botas) DrenoDeTeste =>
		(_luvasDeDreno != null && IsInstanceValid(_luvasDeDreno), _botasDeDreno != null && IsInstanceValid(_botasDeDreno));

	/// <summary>Os pesos ficam por cima das quatro vagas de roupa (2 a 5) e por baixo do cabelo (10).</summary>
	private const int OrdemDosPesos = 6;

	/// <summary>O scouter fica por cima do cabelo (10) e dos olhos (11): ele e uma lente na frente do rosto.</summary>
	private const int OrdemDoScouter = 12;

	/// <summary>
	/// UMA CAMADA DO QUE SE USA: nasce quando ha folha, troca quando a folha muda e MORRE quando o corpo deixa de usar
	/// -- e uma camada reciclada como a da roupa, e nao um `Visible`: a camada que sobrasse apagada ainda iria na foto
	/// do corpo e na silhueta. Quem a esconde dentro de um Oozaru e a <see cref="Escondida"/>, como toda camada.
	/// </summary>
	private void VestirOQueSeUsa(ref AnimatedSprite2D? camada, string? folha, int ordem)
	{
		if (folha == null)
		{
			if (camada != null) { Descartar(camada); camada = null; }
			return;
		}
		// (o barco nao e o personagem: e a unica coisa "que se usa" que o Kaio-ken nao avermelha -- ver `Kaioken`)
		camada ??= NovaCamada(ordem, doPersonagem: ordem != OrdemDoBarco);
		Trocar(camada, folha);
	}

	/// <summary>O que este boneco esta usando por cima do corpo: (os pesos, o scouter). Pra bancada.</summary>
	public (bool Pesos, bool Scouter) UsandoDeTeste =>
		(_pesos != null && IsInstanceValid(_pesos), _scouter != null && IsInstanceValid(_scouter));

	/// <summary>
	/// O RABO aparece e some em jogo -- nao e escolha de criacao, e estado de corpo. Quem
	/// manda e o servidor (bit no snapshot), porque so ele sabe se o rabo ainda esta la.
	///
	/// Sem rabo o Saiyajin perde o Oozaru e treina 2,5x mais rapido (`tailgain`), entao isto
	/// nao e enfeite: e a leitura visual de uma mudanca grande de ficha.
	/// </summary>
	public void MostrarRabo(bool tem)
	{
		if (_temRabo == tem) return;
		_temRabo = tem;
		MontarRabo();
		Reordenar();
		// ============================ E O RABO NOVO JA NASCE OBEDECENDO A FORMA ============================
		// `MontarRabo` cria um `AnimatedSprite2D` NOVO, e camada nova nasce visivel. O caminho e
		// real -- o rabo vem do bit do snapshot, entao basta o servidor reafirmar "tem rabo"
		// (recolocar, entrar na zona, o tique da forma) durante uma transformacao -- e o resultado
		// seria um rabo de 32 px na barriga do macaco.
		//
		// Nao ha guarda escrita aqui de proposito: e o `Aplicar` abaixo que decide, pela
		// `Escondida`. Uma segunda copia da regra neste ponto e o que a `Escondida` existe pra
		// impedir.
		if (_rabo != null) Aplicar(_rabo, _corpo?.Animation, force: true);
		EncaixarCauda480();
	}

	private void MontarRabo()
	{
		if (!_temRabo && !CaudaDaPelagem480)
		{
			if (_rabo == null) return;
			Descartar(_rabo);
			_rabo = null;
			Reordenar();
			return;
		}

		// (2026-12-18, o pedido 440) A meta 1 identifica a camada corporal. Reordenar decide onde a cauda fica entre as roupas.
		bool nasceuAgora = _rabo == null;
		_rabo ??= NovaCamada(1);
		Trocar(_rabo, SpriteDoRabo);
		if (nasceuAgora) RevestirRaboRecemNascido();
	}

	/// <summary>
	/// ============================ O RABO NASCE TARDE, E TEM QUE NASCER JA VESTIDO ============================
	/// Toda outra camada do boneco (corpo, roupa, cabelo, olhos) nasce no <see cref="Vestir"/>, e a forma e
	/// vestida DEPOIS dele -- entao quando a forma escreve, elas ja existem. O rabo nao: ele vem de um bit do
	/// SNAPSHOT (`RemotePlayer.Receive` -> <see cref="MostrarRabo"/>), que e outro canal e outro instante.
	///
	/// ============================ O CASO QUE ISTO CONSERTA, MEDIDO ============================
	/// Bancada de dois corpos, o rabo dourado do `ssj1` medido nos tres cenarios:
	///
	///     A vendo o proprio corpo ................. tinta (0,85 0,85 0,15) -- dourado
	///     B vendo A, tendo ENTRADO DEPOIS ......... tinta (0,00 0,00 0,00) -- PRETO
	///     B vendo A transformar AO VIVO ........... tinta (0,85 0,85 0,15) -- dourado
	///
	/// A terceira linha e a que fecha o caso: nao e "o corpo remoto nao recebe tinta", e a ENTRADA. No
	/// `World.AoReceberSnapshot` o corpo alheio e vestido no nascimento (`VestirCorpoInteiro`) e so OITO
	/// linhas depois consome o snapshot (`r.Receive(..., e.Rabo, ...)`). Naquele momento `_rabo` ainda e
	/// nulo, o <see cref="PintarRabo"/> sai pelo `return` de cima, a tinta cai no vazio -- e o rabo nasce um
	/// instante depois com o material cru, que e o cinza-escuro do `Tail.png`. Pra sempre.
	///
	/// ============================ POR QUE AQUI E NAO NA ORDEM DO `World` ============================
	/// Trocar as duas linhas la consertaria a ENTRADA e mais nada: o rabo tambem nasce tarde quando ele
	/// volta a existir em jogo (o bit do servidor muda -- rabo cortado que rebrota, saida do Oozaru), e
	/// nesses casos nao ha nenhum "vestir" por perto pra reordenar. Enquanto a criacao da camada estiver
	/// fora do `Vestir`, o lugar que sabe consertar e o proprio nascimento.
	///
	/// ============================ E ELE RECEBE TUDO, NAO SO A TINTA ============================
	/// A mesma comparacao achou um SEGUNDO uniform divergindo na mesma camada -- `aura_cor`, 0,824 no dono
	/// contra 0,85 no alheio (o padrao do shader contra o que a forma escreveu). Mesmo defeito, mesma raiz.
	/// Consertar so a tinta deixaria o proximo uniform de fora do mesmo jeito, entao aqui passam os TRES
	/// canais que a classe escreve por camada, cada um pela funcao que ja e dona dele -- nenhuma regra e
	/// copiada, so re-executada.
	/// ==========================================================================================================
	/// </summary>
	private void RevestirRaboRecemNascido()
	{
		// (2026-12-20, o pedido 475) Ao regenerar, usar a mesma pintura da troca de forma.
		PintarRabo(_formaVestida);

		// 2. O CONTORNO DA FORMA (`aura` + `aura_cor`). PELA FASE e nao pelos valores crus, pelo mesmo
		//    motivo do `AuraDaForma`: escrever o topo aqui faria o pulso estalar toda vez que um rabo
		//    aparecesse. Escreve as outras camadas junto, e isso e de graca -- e o mesmo valor que elas
		//    ja tem.
		EscreverContorno(CorNaFaseDaOscilacao(), ForcaNaFaseDoPulso());

		// 3. AS FERIDAS. Um corpo destrocado nao ganha um rabo limpo. E no-op quando nao ha mascara.
		ReaplicarFeridas();
	}

	// =====================================================================
	// A AUREOLA
	// =====================================================================
	/// <summary>
	/// ============================ A FOLHA DA AUREOLA -- E SAO TRES NO DISCO ============================
	/// `Halo.dmi` existe em DUAS pastas do BYOND, e o `.dme` poe `Icons/Clothes` (linha 24) antes de
	/// `Icons/Misc` (linha 33). Pela ordem de busca do DreamMaker **o jogo original usa a de
	/// Clothes** -- que so tem os estados `""` e `"2"`. Na pratica, la, a aureola SOME do sprite
	/// sempre que o morto esta caido, voando, meditando, treinando ou atacando: um `overlay` sem o
	/// `icon_state` do dono nao desenha nada.
	///
	/// AQUI SE USA A DE `Misc`, e e uma escolha: ela tem as 20 animacoes (walk, flight_mov, meditate,
	/// train, kb, ko, attack, blast) -- e o autor claramente as desenhou pra isso. A de Clothes tem
	/// 5. Reproduzir o defeito do original seria portar um acidente de ordem de pasta.
	///
	/// ============================ O DESLOCAMENTO JA ESTA NOS PIXELS ============================
	/// Medido na folha: os 20 pixels amarelos ocupam `y 1..4, x 11..20` do tile de 32x32. Ou seja o
	/// "sobre a cabeca" **e desenhado**, nao calculado. Nao ha offset a escrever aqui, e escrever um
	/// somaria duas alturas.
	/// ========================================================================================
	/// </summary>
	public const string SpriteDaAureola = "res://Assets/Sprites/Misc/Halo.tres";

	/// <summary>Este corpo esta morto AGORA (o servidor manda pelo `S2C.Aureola`).</summary>
	private bool _temAureola;

	private AnimatedSprite2D? _aureola;

	/// <summary>
	/// ============================ A AUREOLA APARECE E SOME EM JOGO ============================
	/// Irma gemea do <see cref="MostrarRabo"/>, e pelo mesmo desenho: e estado de CORPO e nao escolha
	/// de criacao, quem manda e o servidor, e ela nasce tarde (o pacote e outro canal e outro
	/// instante que o `Vestir`).
	///
	/// ============================ POR QUE E CAMADA DAQUI, E NAO UM NODE SOLTO ============================
	/// Sobre a cabeca ja moram dois nodes -- o `BalaoDeFala` e o `SinalDeVoz` --, e os dois declaram
	/// `ISobeComOCorpo` e `INaoSomeComOCorpo`. **A aureola nao declara nenhuma das duas**, e as duas
	/// ausencias sao decisoes:
	///
	///   * `INaoSomeComOCorpo` -- NAO. A aureola **e pixel do corpo**, nao rotulo sobre ele: no DM ela
	///     e literalmente `overlays` do mob (`OverlayMobHandlers.dm:17-18`), herdando `dir` e
	///     `icon_state` dele, e o `flick('Zanzoken.dmi')` do original **trocava o `icon` inteiro**,
	///     levando a aureola junto. Uma aureola pairando sozinha no ar enquanto o corpo virou tres
	///     listras seria a coisa mais errada da tela. Ela some com o corpo, e e o certo.
	///   * `ISobeComOCorpo` -- NAO, e isto **nao** quer dizer "fica no chao". Aquela interface e pro
	///     node com ALTURA PROPRIA em repouso, que precisa SOMAR o deslocamento do voo em vez de
	///     receber a posicao crua. A aureola nao tem altura propria: o deslocamento dela esta **nos
	///     pixels do sprite** (ver <see cref="SpriteDaAureola"/>). E, sendo camada do `Visual`, ela
	///     nem chega ao `SubirComOVoo.Aplicar` -- que percorre os filhos do CORPO, e nao os do visual.
	///     Ela sobe de graca junto com o boneco inteiro, exatamente como o cabelo.
	///
	/// ============================ E A POSE PARADA EXISTE, POR HERANCA ============================
	/// A folha **nao tem** `default_*`: no .dmi o estado `""` da aureola e `movement = 1`, e o
	/// conversor manda estado-de-movimento pra `walk_*` (`SpriteFramesWriter.cs:116-119`). Nao ha
	/// buraco: o <see cref="Escolher"/> ja trata isso pra qualquer peca -- com o corpo em `default_*`
	/// ele cai no ramo do `outra` e usa `walk_south`, congelado no quadro 0 (`sync` falso). E o mesmo
	/// caminho de 13 roupas sem pose de ataque e 68 sem pose de treino.
	/// ================================================================================================
	/// </summary>
	/// <summary>
	/// (v0.3.2) O MORTO DE PASSAGEM ENTRE OS VIVOS: o corpo inteiro meio transparente -- o dono, 2026-10-16: *"ele aparece meio
	/// transparente e fica 5 segundos no mundo dos vivos"*. Chega no pacote da aureola (`S2C.Aureola`). E o ALFA do `Modulate` da raiz
	/// deste visual (o RGB e do corpo secando, <see cref="Secar"/>; o impacto mora no shader -- ver IMPACTO), e ele multiplica todas as
	/// camadas: corpo, roupa, cabelo e aureola, cada uma a meia opacidade -- como os `overlays` de um `alpha` no BYOND.
	/// </summary>
	public void MostrarDePassagem(bool dePassagem)
	{
		Color c = Modulate;
		c.A = dePassagem && !PassagemOpacaDeTeste ? AlfaDaPassagem : 1f;
		Modulate = c;
	}

	/// <summary>
	/// (2026-10-17) O CORPO SECANDO NA EXECUCAO DO BIO-ANDROIDE (<see cref="CorpoSecando"/>): o RGB do `Modulate` da raiz, de branco ate a
	/// palha, nas camadas todas de uma vez. So o RGB -- o alfa e da passagem do morto (<see cref="MostrarDePassagem"/>), e as duas convivem
	/// no mesmo canal sem se pisar.
	/// </summary>
	public void Secar(float quanto)
	{
		Color seco = Colors.White.Lerp(CorpoSecando.Seco, Math.Clamp(quanto, 0f, 1f));
		Modulate = new Color(seco.R, seco.G, seco.B, Modulate.A);
	}

	/// <summary>(v0.3.2) Quanto do morto de passagem se ve: metade.</summary>
	public const float AlfaDaPassagem = 0.5f;

	/// <summary>
	/// (2026-10-17) A LARVA ENTERRADA NA TELA DO DONO (`LocalPlayer.MostrarEnterrado`): meio transparente -- os outros nao a veem (o `Oculto`
	/// do snapshot). O ALFA do `Modulate` da raiz, como a passagem do morto, e as duas nunca se cruzam (morto nao se enterra).
	/// </summary>
	public void MostrarEnterrado(bool enterrado)
	{
		Color c = Modulate;
		c.A = enterrado ? AlfaDoEnterrado : 1f;
		Modulate = c;
	}

	/// <summary>(2026-10-17) Quanto da larva enterrada o dono ve de si.</summary>
	public const float AlfaDoEnterrado = 0.35f;

	/// <summary>DEFEITO INJETADO (`--diagv030` IT): o morto de passagem aparece opaco, o jogo de antes. Falso em jogo, sempre.</summary>
	public static bool PassagemOpacaDeTeste;

	public void MostrarAureola(bool tem)
	{
		if (_temAureola == tem) return;
		_temAureola = tem;
		MontarAureola();
		Reordenar();
		if (_aureola != null) Aplicar(_aureola, _corpo?.Animation, force: true);
	}

	private void MontarAureola()
	{
		if (!_temAureola)
		{
			if (_aureola == null) return;
			Descartar(_aureola);
			_aureola = null;
			Reordenar();
			return;
		}

		// POR CIMA DE TUDO (ordem 12, acima dos olhos em 11). No BYOND a aureola entra no
		// `overlayList` DEPOIS de cabelo e roupa, entao ela desenha por ultimo; e o pixel dela mora
		// nas quatro primeiras linhas do tile, que e onde o cabelo tambem mora. Poe-la por baixo a
		// esconderia atras de qualquer penteado alto -- justamente o Super Saiyajin 3.
		_aureola ??= NovaCamada(12, doPersonagem: false);
		Trocar(_aureola, FolhaDaAureola481);
	}

	// (2026-12-22, o pedido 481) A mesma aureola amarela, na folha que acompanha a cabeca do corpo novo em cada pose: no voo de lado e no nocaute
	// a cabeca nao esta no alto do quadro, e a do corpo jovem fica mais baixa.
	private string FolhaDaAureola481 => Novo480 && !AureolaAntigaDeTeste ? Geracoes480.Aureola : SpriteDaAureola;

	/// <summary>DEFEITO INJETADO (`--geracoes480`): a aureola e o scouter do corpo antigo em cima do novo. Falso em jogo, sempre.</summary>
	internal static bool AureolaAntigaDeTeste;

	/// <summary>
	/// A auréola esta na tela? SO PRA BANCADA -- irma da `RaboVisivelDeTeste`.
	///
	/// Ela pergunta pelo `Visible` da CAMADA e nao pelo `_temAureola`: o `Escondida` pode apaga-la
	/// sem que o campo mude (o Oozaru engole todo overlay, como no DM), e uma bancada que lesse o
	/// campo diria "tem auréola" olhando pra um macaco sem nenhuma.
	/// </summary>
	public bool AureolaVisivelDeTeste =>
		_aureola != null && IsInstanceValid(_aureola) && _aureola.Visible;

	/// <summary>
	/// ============================ A CAIXA DE PIXEL ACESO DA AUREOLA -- SO PRA BANCADA ============================
	/// Em coordenadas DESTE node (o `Visual`), que e irmao do <see cref="BalaoDeFala"/>: e nessa
	/// regua que as duas coisas sobre a cabeca podem ser comparadas.
	///
	/// ============================ POR QUE O ALFA, E NAO O TILE ============================
	/// O tile e 32x32 e responderia "a auréola ocupa o boneco inteiro" -- o que e falso e inutil: o
	/// desenho mora nas quatro primeiras linhas (ver <see cref="SpriteDaAureola"/>), e e por isso que
	/// o "sobre a cabeca" nao precisa de offset nenhum. A unica medida que responde a pergunta que
	/// interessa -- *"o desenho da auréola invade o balao de fala?"* -- e o retangulo de pixel ACESO
	/// do quadro que esta na tela agora.
	///
	/// A conta que isto substitui estava certa e era FEITA A MAO na entrega anterior ("o topo do tile
	/// e -16, o balao senta em -26, sobram 10 px"). Conta na mao envelhece calada: quem mexer no
	/// `BalaoDeFala.AlturaBase` ou trocar a folha por uma com o desenho mais alto nao tem como saber
	/// que quebrou alguma coisa. Ver `RoboDoVelorio.ACaixaDosDois`.
	///
	/// Nulo quando nao ha auréola na tela -- e isso e uma resposta, nao um erro.
	/// ========================================================================================================
	/// </summary>
	public Rect2? CaixaDaAureolaDeTeste => CaixaAcesaDe(_aureola);

	/// <summary>
	/// ============================ ONDE ESTA CAMADA ACENDE PIXEL, EM COORDENADAS DO `Visual` ============================
	/// Era o corpo da <see cref="CaixaDaAureolaDeTeste"/> e virou funcao no dia em que uma segunda
	/// bancada precisou da MESMA pergunta pra outra camada (<see cref="CaixaDosOlhosDeTeste"/>).
	/// Copia-la teria sido a segunda conta de ancora do arquivo, e ancora errada por sinal trocado e
	/// exatamente o defeito que o comentario la embaixo existe pra impedir.
	///
	/// **O ALFA E NAO O TILE**: o quadro e 32x32 e responderia "esta camada ocupa o boneco inteiro", o
	/// que e falso pra todas elas -- o olho mora em quatro linhas de pixel, a auréola em outras quatro.
	/// A unica medida util e o retangulo de pixel ACESO do quadro que esta na tela AGORA.
	///
	/// Nulo quando a camada nao existe, nao tem quadro ou tem o quadro todo transparente -- e isso e uma
	/// resposta e nao um erro.
	/// ==========================================================================================================
	/// </summary>
	private static Rect2? CaixaAcesaDe(AnimatedSprite2D? camada)
	{
		if (camada == null || !IsInstanceValid(camada) || camada.SpriteFrames is not { } f)
			return null;

		string anim = camada.Animation;
		if (!f.HasAnimation(anim) || f.GetFrameCount(anim) == 0) return null;
		if (f.GetFrameTexture(anim, Math.Clamp(camada.Frame, 0, f.GetFrameCount(anim) - 1))
			is not { } tex) return null;
		if (tex.GetImage() is not { } img) return null;

		int x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1;
		for (int y = 0; y < img.GetHeight(); y++)
			for (int x = 0; x < img.GetWidth(); x++)
			{
				if (img.GetPixel(x, y).A <= 0.02f) continue;
				if (x < x0) x0 = x;
				if (y < y0) y0 = y;
				if (x > x1) x1 = x;
				if (y > y1) y1 = y;
			}
		if (x1 < 0) return null;   // quadro inteiramente transparente

		// A MESMA ANCORA DO `Ancorar`: a camada e `Centered`, entao o canto do QUADRO fica em
		// `Position + Offset - tamanho/2`. Refazer a conta aqui com outro sinal poria a caixa no
		// lugar errado e a bancada mediria uma folga que nao existe.
		Vector2 t = tex.GetSize();
		Vector2 canto = camada.Position + camada.Offset - t * 0.5f;
		return new Rect2(canto + new Vector2(x0, y0), new Vector2(x1 - x0 + 1, y1 - y0 + 1));
	}

	/// <summary>
	/// ============================ ONDE OS OLHOS DESENHAM -- E ELA E O QUE TORNA O PEDIDO MEDIVEL ============================
	/// Os olhos sao ~16 px de tela. Um recorte de 64x80 em volta do boneco tem 5120, e o que se mexe
	/// sozinho la dentro (um dos cento e quarenta e oito cidadaos atravessando, a grama animada, a luz
	/// do dia) ja mediu **300 px numa rodada** -- vinte vezes a coisa medida. Nenhuma quantidade de
	/// repeticao conserta isso: o ruido nao era um pico, era um vizinho parado no quadro.
	///
	/// O conserto e ESPACIAL. Esta caixa diz onde a camada de olhos acende pixel, e a bancada compara
	/// **so ali dentro** -- um transeunte a quarenta pixels de distancia deixa de existir pra medida.
	///
	/// Ela responde MESMO COM A CAMADA APAGADA (le a folha e o quadro, nao o `Visible`), e e isso que a
	/// faz servir: e justamente sobre a larva -- onde os olhos NAO estao na tela -- que se precisa saber
	/// onde eles CAIRIAM.
	/// ====================================================================================================================
	/// </summary>
	public Rect2? CaixaDosOlhosDeTeste => CaixaAcesaDe(_olhos);

	/// <summary>
	/// Onde o CORPO desenha. Irma da <see cref="CaixaDosOlhosDeTeste"/>, e ela existe pela silhueta de
	/// cinematica: a folha de luz e a silhueta do corpo, entao ela cai exatamente aqui -- e este e o
	/// unico recorte que serve pros DOIS lados do contra-exemplo, porque quem nao tem silhueta nenhuma
	/// (toda cena que nao e do bio) nao tem caixa de silhueta pra oferecer.
	/// </summary>
	public Rect2? CaixaDoCorpoDeTeste => CaixaAcesaDe(_corpo);
	internal Vector2 DeslocamentoDoCorpo421 => _corpo?.Offset ?? Vector2.Zero;

	// (2026-12-17, o pedido 421) No perfil o focinho do Yakon avanca quinze pixels a partir do centro da folha.
	internal Vector2 BocaDoYakon421
	{
		get
		{
			Vector2 boca = _facing switch
			{
				Facing.East => new Vector2(15, -18),
				Facing.West => new Vector2(-15, -18),
				_ => new Vector2(0, -20),
			};
			// (2026-12-17, o pedido 425) O ponto do dreno acompanha o aumento e o recuo da camada pelos pes.
			return _corpo is { } corpo ? corpo.Transform * boca : boca;
		}
	}

	private const string FolhaDoYakon425 = "res://Assets/Sprites/Capangas421/Yakon.tres";
	internal float PorteDoYakon425 => FolhaVestidaNoCorpo == FolhaDoYakon425 ? _porte : 0f;

	// (2026-12-21, o pedido 480) Os dois modelos de 21 px usam a mesma distancia do ombro ao piso.
	private bool Novo480 => (CorpoDaFormaSubstitui ? _corpoDaForma : _corpo)?.SpriteFrames?.HasMeta("g480") == true;

	/// <summary>
	/// (2026-12-23, o pedido 481) A POSE SAI DE UMA FOLHA NOVA? O macaco e a criatura inteira por cima da base, e quem aparece e a folha antiga
	/// dele: um golpe so, um nocaute so, sem guarda desenhada. Com a base nova por baixo ele herdava os quatro golpes e ficava parado em tres.
	/// </summary>
	private bool PoseNova481 => Novo480 && (CriaturaNaPoseNovaDeTeste || !_criatura || !IsInstanceValid(_corpoDaForma)
		|| _corpoDaForma!.SpriteFrames?.HasMeta("g480") == true);

	/// <summary>DEFEITO INJETADO (`--diagflick`): o macaco segue as poses da base que esta por baixo dele.</summary>
	internal static bool CriaturaNaPoseNovaDeTeste;
	// (2026-12-21, o pedido 480) No Majin o porte acompanha a forma visivel. A idade da ficha nao troca o molde.
	private int BaseDoTraje480 => Geracoes480.Numero(CorpoDaFormaSubstitui ? FolhaVestidaNaForma : _baseDoPainel);
	private string? Frente481 => Novo480 ? Geracoes480.FrenteDe(CorpoDaFormaSubstitui ? FolhaVestidaNaForma : _baseDoPainel) : null;
	private static bool CorpoPequeno480(int n) => PaletaCorpo481.CorpoBaixo(n);
	private static bool RegataFeminina(int n) => n is 0 or 8 or 10 or 12 or 38 or 40 or 42 or 47 or 133 or 134;
	private bool RoupaPequena480 => Novo480 && (Jovem480 || CorpoPequeno480(BaseDoTraje480));
	private bool RegataFeminina480 => Novo480 && !RoupaPequena480 && RegataFeminina(BaseDoTraje480);
	private (bool Novo, bool Pequena, bool Feminina, bool Bulk, bool SemCima, string? Frente) Molde480 =>
		(Novo480, RoupaPequena480, RegataFeminina480, Bulk480, SemCima481, Frente481);
	private (bool Novo, bool Pequena, bool Feminina, bool Bulk, bool SemCima, string? Frente) _trajeNovo480;

	private void ReverTraje480()
	{
		if (_ficha == null || _trajeNovo480 == Molde480) return;
		_trajeNovo480 = Molde480;
		if (_cabeloAtual is { } atual && _cabelo != null)
		{
			TrocarCorte477(atual, _ouro477, _dominado480);
			if (Jandirus.Core.Forms.Catalogo.ModoDoCabelo(_formaVestida) == Jandirus.Core.Forms.ModoDoCabelo.Base)
				Tingir(_cabelo, BaseDaFicha(CamadaTingida.Cabelo));
		}
		for (int i = 0; i < Math.Min(_roupa.Count, _ficha.Roupa.Count); i++)
		{
			var peca = _ficha.Roupa[i];
			Trocar(_roupa[i], peca.Caminho);
			Tingir(_roupa[i], TintaDaPeca470(peca, RoupaPequena480, Novo480, RegataFeminina480, Bulk480));
		}
		foreach (var peca in new[] { _pesos, _scouter, _luvasDeDreno, _botasDeDreno, _capaceteDoRelogio, _rabo })
			if (peca != null && IsInstanceValid(peca) && peca.HasMeta("src")) Trocar(peca, peca.GetMeta("src").AsString());
		if (_aureola != null && IsInstanceValid(_aureola)) Trocar(_aureola, FolhaDaAureola481);
	}

	private void AjustarOlhos480()
	{
		ReverTraje480();
		if (_olhos == null || _catalogoDaFicha?.Olhos is not { } caminho) return;
		Trocar(_olhos, caminho);
	}

	private void Trocar(AnimatedSprite2D alvo, string caminho, Cabelos480.Plano plano = Cabelos480.Plano.Arte)
	{
		bool jovem = Geracoes480.TemPeca(caminho) ? RoupaPequena480 : Jovem480;
		string? iris = null;
		if (ReferenceEquals(alvo, _olhos))
		{
			// O Bulk preserva cabeça, olhos e tempo da ficha da mesma idade.
			var baseDaIris = (CorpoDaFormaSubstitui && !Bulk480 ? _corpoDaForma : _corpo)?.SpriteFrames;
			if (baseDaIris != null && baseDaIris.HasMeta("g480"))
				iris = baseDaIris.GetMeta("g480").AsString();
			if (alvo.Material is ShaderMaterial mo) mo.SetShaderParameter("iris_geracoes", iris != null);
		}
		bool usaNova = ReferenceEquals(alvo, _corpo) || Novo480;
		bool regataF = caminho == Geracoes480.Regata && RegataFeminina480;
		bool manga = Bulk480 && Geracoes480.PecaDoBulk(caminho);
		bool semCima = SemCima481 && Geracoes480.PerdeACima(caminho);
		string? frente = Geracoes480.PerdeACima(caminho) ? Frente481 : null;
		if (alvo.GetMeta("manga480",false).AsBool()==manga && alvo.GetMeta("nova480", false).AsBool() == usaNova && alvo.GetMeta("src", "").AsString() == caminho
			&& alvo.GetMeta("semcima481", false).AsBool() == semCima
			&& alvo.GetMeta("frente481", "").AsString() == (frente ?? "")
			&& alvo.GetMeta("jovem480", false).AsBool() == jovem
			&& alvo.GetMeta("regata480", false).AsBool() == regataF
			&& alvo.GetMeta("plano480", 0).AsInt32() == (int)plano
			&& alvo.GetMeta("iris480", "").AsString() == (iris ?? "")) return;   // ja e esse: nao reinicia a animacao
		// PELA PORTA, e nao pelo `ResourceLoader` direto: a folha que um corpo veste fica presa pelo processo
		// inteiro. Solta, ela morria com o ultimo corpo que a vestia, os quadros que o `AtualizarCaixa` e o
		// `Ancorar` tinham pedido ficavam no cache so pelo involucro C#, e recarrega-la aqui fazia o motor logar
		// `Handle is not initialized` no meio do vestir. Ver `FolhasPresas`.
		// (2026-12-22, o pedido 481) O cabelo novo sai montado no tom que a forma pede.
		var f = Cabelos480.Novo(caminho) ? Cabelos480.Folha(caminho, plano)
			: (usaNova ? Geracoes480.Obter(caminho, jovem, iris, regataF, manga, semCima, frente) : null) ?? FolhasPresas.Carregar(caminho);
		if (f == null) { GD.PushWarning($"[visual] sprite ausente: {caminho}"); return; }
		alvo.SpriteFrames = f;
		alvo.SetMeta("src", caminho);
		alvo.SetMeta("jovem480", jovem);
		alvo.SetMeta("nova480", usaNova);
		alvo.SetMeta("iris480", iris ?? "");
		alvo.SetMeta("regata480", regataF);
		alvo.SetMeta("manga480", manga);
		alvo.SetMeta("semcima481", semCima);
		alvo.SetMeta("frente481", frente ?? "");
		alvo.SetMeta("plano480", (int)plano);
		// (2026-12-06, a revisao do pedido 289) ...e se a folha e de capa, guardado UMA vez: o `_Process` pergunta por camada e por quadro
		alvo.SetMeta(MetaCapa, VisualCatalog.EhCapa(caminho));
		if (_temFeridas && alvo.Material is ShaderMaterial ferido) PorMembros481(alvo, ferido);
		Ancorar(alvo, f);
	}

	/// <summary>O lado do tile. Toda folha de personagem normal e deste tamanho.</summary>
	private const int Celula = 32;

	/// <summary>
	/// ANCORA A CAMADA PELOS PES, e nao pelo centro.
	///
	/// Quase toda folha de personagem e 32x32 e o `Centered = true` acerta sozinho. Mas nao
	/// TODAS: o Big Broly e 32x64 e o Tyrone e 42x32. Centradas no mesmo ponto, uma folha de 64
	/// de altura desce 16 px em relacao as outras -- o cabelo e a roupa (32) ficam na cintura do
	/// corpo (64), e o personagem sai desmontado.
	///
	/// O BYOND ancora icone no canto INFERIOR ESQUERDO, e e por isso que la isso nunca
	/// aconteceu: la as folhas ja se encostam pelo chao e pela esquerda. Aqui a mesma regra
	/// precisa ser escrita -- o mesmo raciocinio do `texture_origin` do conversor de mapa, que
	/// existe pelo mesmo motivo nos tiles grandes.
	///
	/// Folha 32x32 da deslocamento zero, entao o caso comum nao paga nada.
	/// </summary>
	internal static void Ancorar(AnimatedSprite2D alvo, SpriteFrames f)
	{
		foreach (string anim in f.GetAnimationNames())
		{
			if (f.GetFrameCount(anim) == 0) continue;
			if (f.GetFrameTexture(anim, 0) is not { } tex) continue;
			Vector2 t = tex.GetSize();
			if (t.X <= 0 || t.Y <= 0) return;
			// (2026-12-17, o pedido 421) O quadro largo do Yakon tem o corpo no centro. Manter os pes na altura das folhas de 32.
			// (2026-12-18, o pedido 429) Os quadrantes dos dois dinos tambem se encontram no centro da celula.
			string origem = alvo.GetMeta("src", "").AsString();
			bool central = origem is FolhaDoYakon425 or Core.Npc.Animais.FolhaDoTRex429 or Core.Npc.Animais.FolhaDoTriceratops429;
			alvo.Offset = new Vector2(central ? 0 : (Celula - t.X) * 0.5f, (Celula - t.Y) * 0.5f);
			return;
		}
	}

	// =====================================================================
	// ANIMACAO
	// =====================================================================
	/// <summary>Traduz a pose que veio do servidor no nome do estado de animacao.</summary>
	/// <param name="canalAtirando">
	/// SO IMPORTA COM <see cref="Protocol.Pose.Canalizando"/>: o raio JA saiu da mao (`beaming`) ou o
	/// corpo ainda esta reunindo energia (`charging`)? Ver o bloco do `blast` la embaixo.
	///
	/// TEM PADRAO `false` porque a esmagadora maioria dos chamadores sao bancadas que nunca mandam
	/// esta pose (elas varrem `Normal`/`Atacando`/`Voando`), e o padrao delas e o certo: sem fase
	/// declarada, um canal e um canal CARREGANDO -- que e o estado em que o corpo fica no idle, ou
	/// seja o menos surpreendente dos dois. Os dois chamadores de PRODUCAO (`RemotePlayer.Receive` e
	/// `LocalPlayer.PorAPoseDoCorpo`) passam a fase de verdade.
	/// </param>
	public void SetPose(Protocol.Pose pose, bool canalAtirando = false) => SetState(pose switch
	{
		Protocol.Pose.Treinando => "train",
		Protocol.Pose.Meditando => "meditate",
		Protocol.Pose.Atacando => "attack",
		Protocol.Pose.Bloqueando => "block",
		Protocol.Pose.Voando => "flight",
		// NADAR USA A MESMA FOLHA DO VOO, e isso e literal: o original faz `icon_state = "Flight"`
		// no verb de nadar (`Swim.dm:17`) e reafirma isso todo tique (`Stats.dm:399`). O que separa
		// os dois nao esta aqui, esta na ALTURA -- quem nada tem altitude zero, entao nao sobe na
		// tela e nao ganha sombra. Ver `Protocol.Pose`.
		Protocol.Pose.Nadando => "flight",
		Protocol.Pose.Nocauteado => "ko",
		// ============================ O RAIO NA MAO DESENHA `blast`, E A FOLHA JA TINHA ============================
		// `usr.icon_state = "Blast"` (`beams.dm:280` e as nove irmas), e as folhas convertidas trazem
		// `blast_north/south/east/west` em 218 das 300 -- **importadas e nunca referenciadas por uma
		// linha de C# ate aqui**.
		//
		// O dono chamou isso de "animacao de soco", e ele esta certo: nas folhas que tem os dois,
		// `blast_*` e `attack_*` sao pixel a pixel iguais na grande maioria. Mas nao em todas -- Avatar,
		// Custom_Icon, BaseAndroid1, os Demon e mais duas duzias tem desenho PROPRIO de raio. Por isso
		// e `blast` e nao `attack`: reaproveitar o soco teria apagado a arte propria de quem a tem.
		//
		// A PARTE QUE ESTA POSE **NAO** RESOLVE E A CARGA. No original, carregar nao escreve
		// `icon_state` nenhum (o bloco de carga do verb so poe `forceicon`, som e o overlay --
		// `beams.dm:288-300`), e ha ate a prova de que foi tentado e desistido: no Boom Wave a linha
		// esta la, comentada -- `//usr.icon_state="Blast"` (`beams.dm:485`). Quem desenha a carga e um
		// OVERLAY por cima do corpo parado (`CargaDeRaioVisual`), e por isso a fase vem separada da
		// pose. Ver `EntityState.Canal`.
		// ======================================================================================================
		Protocol.Pose.Canalizando => canalAtirando ? "blast" : "default",
		_ => "default",
	});

	// =====================================================================
	// O CORPO DEITADO -- nocaute e arremesso
	// =====================================================================
	/// <summary>
	/// DEITA O SPRITE NA DIRECAO CERTA.
	///
	/// ============================ O PROBLEMA ============================
	/// O `.dmi` tem UM desenho de nocaute e ele cai sempre pro mesmo lado -- deitado pra direita.
	/// Isso vale quando o personagem estava olhando pra direita e fica errado nos outros tres
	/// casos: o dono viu o corpo cair pro mesmo lado independente de pra onde ele encarava.
	///
	/// Nao ha (e nao precisa haver) quatro desenhos de queda: o corpo deitado e simetrico o
	/// bastante pra que GIRAR resolva, e girar e o que o proprio BYOND fazia com `transform` no
	/// `Small_Impact`.
	/// ====================================================================
	///
	/// O RUMO RECEBIDO E PRA ONDE A CABECA VAI (`ServerPlayer.DirecaoDeitado`): o rumo do golpe que derrubou, o do voo, ou --
	/// pra quem caiu sem golpe -- o olhar ja traduzido pelo servidor (`ServerPlayer.CabecaDeQuemCaiOlhando`). A 0 grau a
	/// cabeca do sprite de nocaute aponta pro LESTE (o quadro `ko` das folhas de corpo: cabeca a direita, pes a esquerda), e
	/// giro positivo e horario (o Y cresce pra baixo): +90 leva a cabeca pra BAIXO e -90 leva pra CIMA. Dai a tabela: leste 0,
	/// oeste 180, sul +90, norte -90 -- a cabeca sempre pro rumo, como no arremesso (<see cref="VoarPara"/>).
	///
	/// ============================ O NORTE E O SUL ESTAVAM INVERTIDOS NO NOCAUTE (dono, 2026-10-16) ============================
	/// *"nocautear a pessoa ao socar pra cima ou pra baixo, ela cai com a rotaçao do corpo invertida, é so trocar , no knock back
	/// ta tudo certo, problema é so no KO mesmo"*. A tabela nasceu quando o rumo era o OLHAR (o dono ditou: "pra cima gira 90 pra
	/// baixo; pra baixo gira 90 pra cima"), e depois o rumo passou a ser o do GOLPE -- que, pra quem apanha de frente (`M.dir =
	/// get_dir(M,src)`), e o OPOSTO do olhar. O dono redisse o eixo horizontal ("um soco que joga pra leste deita o corpo pra
	/// leste") e o vertical ficou com o sinal da era do olhar: o soco pra baixo jogava o corpo voando de cabeca pra BAIXO e o
	/// deitava de cabeca pra CIMA, virado pra quem bateu. Agora os dois eixos seguem o golpe; o olhar de quem cai sem golpe e
	/// traduzido no servidor, e por isso ele continua deitando como deitava.
	/// ========================================================================================================================
	/// </summary>
	public void DeitarPor(Facing cabeca)
	{
		// ============================ A FOLHA QUE NAO TEM DESENHO DE NOCAUTE (o bicho) ============================
		// A tabela abaixo supoe o quadro de `ko`, que ja e um desenho DEITADO com a cabeca pro leste. As folhas
		// de animal (lobo, leao, vaca, galinha... -- `Npc.Animais`, dono em 2026-10-10) so tem caminhada: a
		// escada do `Escolher` entrega o `walk_<dir>`, que e um desenho EM PE, e com a tabela de baixo a carcaca
		// de um lobo que caiu olhando pro leste ficaria a zero grau -- um lobo de pe, parado, igual a um vivo.
		// Quem nao tem o desenho deitado tomba de LADO: um quarto de volta, o focinho pra baixo da tela.
		// ==========================================================================================================
		if (ApontarNaFolha481(cabeca)) return;
		if (SemDesenhoDeNocaute) { Girar(cabeca == Facing.West ? -90f : 90f); return; }

		Girar(cabeca switch
		{
			Facing.East => 0f,
			// ============================ O OESTE E O ESPELHO, NAO A VOLTA INTEIRA ============================
			// Meia-volta no quadro deitado poe a cabeca pra direita, mas de ponta-cabeca: o queixo pra cima
			// da tela, a juba pendurada pra baixo. Num corpo de 32 px visto de cima ninguem repara; no
			// Oozaru o dono reparou (2026-09-06): "ta de cabeca pra baixo o oozaru desmaiado". A folha do
			// macaco tem o quadro ESPELHADO (`ko_east`, cabeca pra direita, desenhado certo), entao quando
			// o corpo da forma e a criatura inteira e tem os dois lados, o oeste entra com o espelho e SEM
			// rotacao -- ver `DeitaPelosDoisLados` e a escolha do quadro em `Escolher`. As folhas de um
			// quadro so continuam dando a meia-volta, que e o que sempre deram.
			// ==================================================================================================
			Facing.West => DeitaPelosDoisLados ? 0f : 180f,
			Facing.South => KoVerticalComoAntesDeTeste ? -90f : 90f,
			_ => KoVerticalComoAntesDeTeste ? 90f : -90f,   // norte
		});
	}

	/// <summary>
	/// DEFEITO INJETADO (bancada `--diagflick`): o norte e o sul do nocaute voltam ao sinal de antes de 2026-10-16 -- o soco pra
	/// baixo deita a cabeca pra CIMA, o contrario do arremesso. Lido pelo <see cref="DeitarPor"/>. Falso em jogo, sempre.
	/// </summary>
	public static bool KoVerticalComoAntesDeTeste;

	/// <summary>
	/// A folha que este corpo veste NAO traz desenho de nocaute nenhum (`ko`, `ko_west`, `ko_east`)? E o caso
	/// das folhas de animal. Conferido UMA vez por folha (o `DeitarPor` e chamado a cada snapshot de todo corpo
	/// caido, e `HasAnimation` com texto cria um `StringName` por pergunta -- lixo pro coletor).
	/// </summary>
	private bool SemDesenhoDeNocaute
	{
		get
		{
			SpriteFrames? f = (_criatura ? _corpoDaForma?.SpriteFrames : null) ?? _corpo?.SpriteFrames;
			if (f == null) return false;
			if (!ReferenceEquals(f, _folhaConferidaDoNocaute))
			{
				_folhaConferidaDoNocaute = f;
				_folhaSemNocaute = !f.HasAnimation(AnimKo) && !f.HasAnimation(AnimKoOeste) && !f.HasAnimation(AnimKoLeste);
			}
			return _folhaSemNocaute;
		}
	}

	private SpriteFrames? _folhaConferidaDoNocaute;
	private bool _folhaSemNocaute;
	private static readonly StringName AnimKo = "ko", AnimKoOeste = "ko_west", AnimKoLeste = "ko_east";

	/// <summary>
	/// O corpo da forma e a criatura inteira (esconde o resto) e a folha dele deita pros DOIS lados
	/// (`ko_west` e `ko_east`, sem o `ko` unico)? Entao o oeste e espelho, nao meia-volta.
	/// </summary>
	private bool DeitaPelosDoisLados =>
		_criatura && _corpoDaForma?.SpriteFrames is { } f
		&& !f.HasAnimation("ko") && f.HasAnimation("ko_east") && f.HasAnimation("ko_west");

	/// <summary>
	/// DEITA O CORPO **ACORDADO** na direcao do voo -- e o arremesso.
	///
	/// ============================ POR QUE E OUTRA TABELA ============================
	/// O <see cref="DeitarPor"/> serve ao sprite de NOCAUTE, que ja e um desenho DEITADO: a 0 grau
	/// a cabeca dele ja aponta pro LESTE, entao girar dali e so escolher pra que lado.
	///
	/// O arremesso usa o sprite ACORDADO (pedido do dono -- quem voa ainda esta consciente), e esse
	/// esta EM PE: a 0 grau a cabeca aponta pro NORTE. Aplicar a tabela do nocaute nele erra por 90
	/// graus, e o caso mais visivel e justamente o mais comum -- voando pra LESTE o angulo dava 0 e
	/// o corpo continuava DE PE. Foi o que o dono fotografou: "era pra girar o corpo e botar a
	/// cabeca nesse caso no lado direito enquanto ele voa".
	///
	/// A conta: rotacao positiva gira no sentido horario (o Y cresce pra baixo), e a cabeca em pe e
	/// o vetor (0,-1). Girar +90 leva (0,-1) pra (1,0) -- leste. Dai a tabela.
	/// ================================================================================
	/// </summary>
	public void VoarPara(Facing rumo)
	{
		if (ApontarNaFolha481(rumo)) return;
		Girar(rumo switch
		{
			Facing.North => 0f,
			Facing.East => 90f,
			Facing.South => 180f,
			_ => -90f,
		});
	}

	/// <summary>
	/// (2026-12-22, o pedido 481) O CORPO ARREMESSADO, em qualquer tela. O corpo novo usa o quadro de VOO com a cabeca no rumo do arremesso. A
	/// folha antiga continua como era: em pe (ou no voo dela, se ja voava) e girada -- o voo de varias e um desenho em pe, e sem o giro o corpo
	/// arremessado deslizaria de pe.
	/// </summary>
	public void Arremessar(Facing rumo)
	{
		SetState(PoseNova481 || _emVoo ? "flight" : "default");
		VoarPara(rumo);
	}

	// (2026-12-22, o pedido 481) A folha nova desenha a queda e o voo nas QUATRO direcoes, com a cabeca no rumo do nome: `ko_west` cai pro oeste.
	// Girar o node por cima disso virava o corpo de ponta-cabeca. Aqui o rumo da cabeca vira a direcao do desenho, o node fica no prumo, e o
	// olhar que chega nesse meio tempo espera em `_facingPedido` ate ele levantar.
	private Facing? _rumoDoCorpo481;
	private bool ApontarNaFolha481(Facing? rumo)
	{
		if (!PoseNova481 || GiroNaFolhaNovaDeTeste) rumo = null;
		if (_rumoDoCorpo481 != rumo)
		{
			if (_rumoDoCorpo481 == null) _facingPedido = _giroResta > 0 ? _facingPedido : _facing;
			_giroResta = 0;
			_rumoDoCorpo481 = rumo;
			SetMotion(_facingPedido, _moving);
			// com o C preso a pose muda junto com o rumo, mesmo quando o olhar ja era aquele e o `SetMotion` nao tem o que fazer
			if (_reunindo481 && !_travado && CargaNoArremessoDeTeste != 2) Aplicar(force: true);
		}
		if (rumo != null) Girar(0f);
		return rumo != null;
	}

	/// <summary>DEFEITO INJETADO (bancada --geracoes480): a folha nova volta a girar por cima do desenho deitado. Falso em jogo, sempre.</summary>
	internal static bool GiroNaFolhaNovaDeTeste;

	/// <summary>
	/// GIRA O CORPO NA DIRECAO DO ARREMESSO -- o mesmo desenho deitado, apontado pra onde ele voa.
	///
	/// VETOR ZERO ENDIREITA. E o caminho de volta: fora do voo o sprite tem que estar no prumo, e
	/// deixar isso a cargo de quem chama seria uma chance a mais de o corpo ficar torto pra sempre.
	///
	/// E O SPRITE ACORDADO, nao o de nocaute -- pedido do dono, e faz sentido: quem esta voando
	/// ainda esta consciente, so nao esta no controle. Quem escolhe o estado e o chamador; aqui so
	/// se gira.
	/// </summary>
	public void GirarPara(Vec2 rumo)
	{
		if (rumo.LengthSquared < 1e-6f) { ApontarNaFolha481(null); Girar(0f); return; }

		// QUATRO DIRECOES, NAO TRESENTAS E SESSENTA.
		//
		// A primeira versao usava o angulo cru do `atan2`, e o resultado foi o que o dono viu: "ao
		// levar knock back o personagem ta girando". Cada correcao do servidor mexia o rumo alguns
		// graus e o sprite acompanhava -- um corpo rodopiando no ar em vez de um corpo arremessado.
		//
		// O pedido e o mesmo do nocaute: "so virasse pro lado, dando uma rotacao no personagem
		// virando a cabeca dele pra direcao q ele ta voando". Quantizar no eixo dominante entrega
		// exatamente isso e ainda mata o tremor: um rumo que oscila 5 graus continua caindo na mesma
		// direcao, e o sprite fica parado.
		VoarPara(MoveRules.FacingFrom(rumo, Facing.East));
	}

	private void Girar(float graus)
	{
		if (Mathf.IsEqualApprox(RotationDegrees, graus)) return;
		RotationDegrees = graus;
	}

	/// <summary>
	/// ============================ A POSE TEM TRES PORTAS, E EU SO GUARDEI UMA ============================
	/// Quem decide a pose sao <see cref="SetMotion"/>, <see cref="SetState"/> e
	/// <see cref="RestartState"/>. A cinematica de estreia tentou mandar na pose guardando o
	/// CHAMADOR (uma guarda por quadro dentro do `LocalPlayer`) -- e o personagem continuou andando,
	/// porque basta QUALQUER outro caminho tocar numa das outras duas portas pra a cena perder.
	///
	/// A tranca mora aqui, onde a decisao e tomada: enquanto ela esta fechada, as tres portas viram
	/// no-op e a pose e a parada virada pra frente -- o `move = 0; dir = SOUTH` do DM.
	///
	/// NAO e o `Congelado` que o dono ja recusou: aquele prendia os QUADROS em 0 e deixava o boneco
	/// duro. Aqui a pose parada roda a animacao dela normalmente; e literalmente o que o corpo faz
	/// quando o jogador solta a tecla depois de andar.
	/// ================================================================================================
	/// </summary>
	/// <remarks>
	/// CONTA OS DONOS, pelo mesmo motivo do `Transformacao.PrendendoOCorpo`: duas cinematicas na
	/// tela ao mesmo tempo (ou uma acabando no quadro em que outra comeca, porque `QueueFree` e
	/// adiado) faziam o `false` de uma destrancar a pose que a outra ainda segurava.
	/// </remarks>
	public void TravarPose(bool travar)
	{
		_donosDaPose = travar ? _donosDaPose + 1 : Mathf.Max(0, _donosDaPose - 1);
		bool queroTravado = _donosDaPose > 0;
		if (_travado == queroTravado) return;
		travar = queroTravado;
		_travado = false;                 // solta pra poder ESCREVER a pose de tranca
		if (travar)
		{
			_state = "default";
			_moving = false;
			_facing = Facing.South;
			_ritmo = 1;
			Aplicar(force: true);
			SeguirDirecaoNaAmputacao();   // virou pro sul: o braco esquerdo trocou de lado na tela
		}
		_travado = travar;
		if (!travar && _pedidosDeEnrage > 0)
		{
			_pedidosDeEnrage = 0;
			Aplicar(force: true);
		}
	}

	private bool _travado;
	private int _donosDaPose;

	// (2026-12-20, o pedido 473) A pose pertence a cena. Quando duas se cruzam, uma nao pode apagar o grito da outra.
	private int _pedidosDeEnrage;
	private bool _emEnrage;
	internal void PedirEnrage(bool pedir)
	{
		_pedidosDeEnrage = pedir ? _pedidosDeEnrage + 1 : Math.Max(0, _pedidosDeEnrage - 1);
		if (_pedidosDeEnrage == (pedir ? 1 : 0)) Aplicar(force: true);
	}

	/// <summary>A animacao que o CORPO esta tocando agora. Pra bancada -- ver `--diagforma`.</summary>
	public string PoseDeTeste => _corpo?.Animation.ToString() ?? "";

	/// <summary>
	/// O QUADRO QUE O CORPO ESTA DESENHANDO AGORA, em pixels. Pra bancada -- ver `--diagpose`.
	///
	/// ============================ POR QUE O NOME DA ANIMACAO NAO BASTAVA ============================
	/// O <see cref="PoseDeTeste"/> ali em cima responde "qual estado", e uma bancada que so o lesse
	/// ficaria verde com a folha inteira desenhando o mesmo boneco em `default_east` e `blast_east` --
	/// que e literalmente o defeito que a `--diagbio` existe pra pegar noutro sistema (quatro degraus,
	/// quatro nomes, um sprite so).
	///
	/// Aqui sai o PIXEL, e ele e o pixel que esta na tela: a textura do quadro corrente
	/// (`Animation` + `Frame`), e nao o quadro 0 nem a folha. Comparar dois destes responde "o corpo
	/// mudou de desenho" sem passar pela camera, pelo cenario, pelo brilho da carga nem pelo proprio
	/// feixe -- que sao justamente as quatro coisas que fariam uma foto de tela mudar sozinha.
	/// ============================================================================================
	///
	/// DUPLICA ANTES DE CONVERTER de proposito: num `ImageTexture` o `GetImage` devolve a imagem
	/// INTERNA da textura, e um `Convert` nela reescreveria o que o jogo esta desenhando. (Num
	/// `AtlasTexture` -- o caso das folhas do BYOND -- ele ja devolve um recorte novo, mas a bancada
	/// nao pode depender de qual dos dois a folha virou na importacao.)
	/// </summary>
	/// <param name="primeiro">
	/// PEGAR O QUADRO ZERO em vez do que esta na tela -- e a distincao existe por uma medida.
	///
	/// O idle destas folhas ANIMA (respiracao), entao duas fotos do mesmo `default_south` caem em
	/// quadros diferentes do ciclo: a primeira rodada da `--diagpose` mediu 8 px de diferenca entre
	/// dois quadros da MESMA pose. Isso e ruido pra quem pergunta "e o mesmo desenho?" e nao e ruido
	/// nenhum pra quem pergunta "mudou?" -- fase so ADICIONA diferenca, nunca esconde.
	///
	/// Por isso as duas leituras existem e cada pergunta usa a sua: "mudou" olha a tela (padrao),
	/// "e o mesmo" olha o quadro zero.
	/// </param>
	public Image? QuadroDoCorpoDeTeste(bool primeiro = false)
	{
		if (_corpo is not { } s || !IsInstanceValid(s) || s.SpriteFrames is not { } f) return null;
		string anim = s.Animation.ToString();
		if (anim.Length == 0 || !f.HasAnimation(anim) || f.GetFrameCount(anim) == 0) return null;

		int quadro = primeiro ? 0 : Math.Clamp(s.Frame, 0, f.GetFrameCount(anim) - 1);
		if (f.GetFrameTexture(anim, quadro)?.GetImage() is not { } img || img.IsEmpty()) return null;

		var copia = (Image)img.Duplicate();
		copia.Convert(Image.Format.Rgba8);
		return copia;
	}

	/// <summary>Se a pose esta trancada pela cinematica. Pra bancada.</summary>
	public bool PoseTravadaDeTeste => _travado;

	/// <summary>Quantas cenas seguram a pose agora. Pra bancada.</summary>
	public int DonosDaPoseDeTeste => _donosDaPose;

	public void SetState(string state)
	{
		if (_travado || _state == state) return;
		_state = state;
		_ritmo = 1;
		_flickAcabou = false;
		Aplicar(force: true);
	}

	/// <summary>
	/// Entra num estado REINICIANDO do primeiro quadro, mesmo se ja estivesse nele.
	///
	/// E o que da ritmo ao soco: sem isto, socar de novo enquanto a animacao roda nao faz
	/// nada visivel, e o ciclo que se repete sozinho parece um personagem TRAVADO socando
	/// pra sempre.
	/// </summary>
	/// <param name="golpe">
	/// (2026-12-22, o pedido 481) Qual dos quatro golpes, quando quem chama sabe (a tecla, o relato do servidor). Nulo continua o da vez: a pose
	/// que chega sozinha pelo retrato e o mesmo golpe que o relato ja contou, e trocar o desenho no meio dele daria dois golpes num so.
	/// </param>
	public void RestartState(string state, double duracaoAlvo = 0, int? golpe = null)
	{
		if (_travado) return;
		if (state == "attack" && golpe is { } qual && _giroResta <= 0) _golpe480 = qual & 3;   // girando, e o chute do Spin Attack ate o fim da volta
		_state = state;
		_ritmo = 1;
		_flickAcabou = false;   // um golpe NOVO: o `flick` toca de novo, do comeco
		Aplicar(force: true);   // ja zera o relogio: o golpe recomeca do primeiro quadro
		if (duracaoAlvo <= 0 || _corpo?.SpriteFrames == null) return;

		// ENCAIXA A ANIMACAO NO TEMPO DO GOLPE. O .dmi traz o soco na cadencia do BYOND
		// (~0,8 s); com a cadencia nova de ~0,33 s a animacao nao terminaria antes do
		// proximo soco e o boneco pareceria empacado no meio do movimento. Esticar o relogio
		// conserta na raiz -- e como o mesmo relogio move TODAS as camadas, roupa e cabelo
		// aceleram junto sem sair de compasso.
		double ciclo = CompassoDe(CondutorDaPose ?? _corpo).Ciclo;
		if (ciclo > 0) _ritmo = Math.Clamp(ciclo / duracaoAlvo, 0.5, 6);
	}

	/// <summary>
	/// Escala do relogio da animacao. 1 = a duracao que veio do .dmi; 2 = o dobro da
	/// velocidade. Quem mexe nisto e o soco (ver <see cref="RestartState"/>).
	/// </summary>
	private double _ritmo = 1;

	/// <summary>O estado que e um `flick` no BYOND: toca uma vez e devolve o corpo ao `icon_state`.</summary>
	private const string EstadoDeFlick = "attack";

	/// <summary>
	/// O SOCO JA TOCOU INTEIRO. Enquanto isto e verdade o `_state` continua "attack" (e o que o servidor
	/// diz que o corpo esta fazendo, e um `SetPose(Atacando)` repetido nao pode recomecar nada) mas o
	/// DESENHO e o do corpo parado ou andando -- ver <see cref="Familia"/>. Cai em `SetState`, que e
	/// outra pose, e em `RestartState`, que e outro golpe.
	/// </summary>
	private bool _flickAcabou;

	/// <summary>
	/// A regra do `flick` pode ser desligada SO pela bancada (`--diagflick`), pra provar que sem ela o
	/// soco volta a rodar em laco -- o defeito que o dono viu no Oozaru.
	/// </summary>
	public static bool SocoTocaUmaVezDeTeste = true;

	/// <summary>
	/// (2026-10-16) O CORPO ESTA NO AR -- ou na agua, que veste a mesma folha (`Pose.Nadando` -> "flight"). E pra onde o SOCO QUE JA
	/// TOCOU devolve o desenho (<see cref="Familia"/>), como o `flick` do DM devolve o `icon_state` de antes (`prev_state`,
	/// `CombatMovement.dm:134`): quem socava no ar estava no "Flight".
	///
	/// ============================ O BONECO ANDANDO NO CEU ============================
	/// O dono: *"ao voar e socar por uns segundos ele fica andando, ele deveria socar e logo voltar pra animaçao de voo"*. A pose
	/// `Atacando` dura a CADENCIA do golpe, e o `flick` acaba antes dela -- no corpo dos outros (esticado pros 0,24 s do relato do
	/// golpe) e no meu tambem, porque o mesmo relato (`World.AoGolpe`) recomeca o meu soco com os 0,24 s. Do fim do `flick` ao fim
	/// da cadencia o desenho caia no parado/ANDANDO, e numa sequencia de socos isso sao segundos.
	///
	/// QUEM ESCREVE E O DONO DO CORPO, com a mesma pergunta da pose de voo dele: o `LocalPlayer` pela altura (e o nado), o
	/// `RemotePlayer` pelo bit de voo do snapshot (`EntityState.Voando`). Mudar com o soco ja acabado troca o desenho na hora: quem
	/// pousa no meio da sequencia volta ao chao sem esperar o proximo golpe.
	/// ===============================================================================
	/// </summary>
	public bool EmVoo
	{
		get => _emVoo;
		set
		{
			if (_emVoo == value) return;
			_emVoo = value;
			if (_flickAcabou || _state == "block" && !PoseNova481) Aplicar(force: true);
		}
	}

	private bool _emVoo;

	/// <summary>
	/// (2026-12-22, o pedido 481) A tecla C esta reunindo energia: o estado do servidor (`EntityState.Reunindo` nos outros, o efeito "carregando"
	/// no meu corpo), e nao a tecla -- quem nao pode carregar nao ganha a pose. Ver <see cref="Familia"/>.
	/// </summary>
	public bool Reunindo
	{
		get => _reunindo481;
		set
		{
			if (_reunindo481 == value) return;
			_reunindo481 = value;
			if (_flickAcabou || _state is "default" or "flight") Aplicar(force: true);
		}
	}
	private bool _reunindo481;

	/// <summary>DEFEITO INJETADO (bancada --geracoes480): carregar com o C nao muda a pose. Falso em jogo, sempre.</summary>
	internal static bool SemPowerupDeTeste;

	/// <summary>
	/// DEFEITOS INJETADOS (--geracoes480): a folha antiga anda de guarda erguida com as pernas presas; o preto escolhido pro olho vira "sem cor"; e
	/// quem e arremessado com o C preso atravessa o voo na pose de carga (1) ou so troca de pose quando o olhar muda (2). Desligados em jogo, sempre.
	/// </summary>
	internal static bool GuardaPresaDeTeste, PretoSemCorDeTeste;
	internal static int CargaNoArremessoDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (bancadas `--diagflick` e `--diagvoo`): o soco que acaba no ar volta ao parado/andando -- o boneco andando no ceu
	/// da foto do dono (2026-10-16). Lido por <see cref="Familia"/>. Falso em jogo, sempre.
	/// </summary>
	public static bool SocoVoltaAndandoNoArDeTeste;

	/// <summary>O estado pedido ao corpo (a pose), mesmo depois de o `flick` acabar -- so pras bancadas.</summary>
	public string EstadoDeTeste => _state;
	/// <summary>O soco ja tocou uma vez e o corpo voltou ao parado? -- so pras bancadas.</summary>
	public bool FlickAcabouDeTeste => _flickAcabou;
	/// <summary>`SetPose` que devolve algo, pra bancada encadear numa expressao. Nada alem disso.</summary>
	public bool SetPoseDeTeste(Protocol.Pose pose, bool canalAtirando) { SetPose(pose, canalAtirando); return true; }
	/// <summary>A animacao do corpo PROPRIO DA FORMA (o macaco, a pelagem do SSJ4) -- so pras bancadas.</summary>
	public string AnimacaoDaFormaDeTeste => _corpoDaForma?.Animation.ToString() ?? "";

	public void SetMotion(Facing facing, bool moving)
	{
		// (v0.3.0) GIRANDO, a direcao pedida espera o fim da volta -- ver `Girar`.
		if (_rumoDoCorpo481 is { } rumo) { _facingPedido = facing; facing = rumo; }
		else if (_giroResta > 0) { _facingPedido = facing; facing = _facing; }
		if (_travado || (_facing == facing && _moving == moving)) return;
		bool virou = _facing != facing;
		_facing = facing;
		_moving = moving;
		Aplicar(force: false);
		// VIROU: o braco esquerdo dele mudou de lado na tela. Ver `AplicarAmputacao`.
		if (virou) SeguirDirecaoNaAmputacao();
	}

	// =====================================================================
	// O GIRO (v0.3.0) -- o Spin Attack da a volta inteira na tela
	// =====================================================================
	/// <summary>
	/// ============================ A VOLTA DE 360 GRAUS DO CHUTE GIRATORIO ============================
	/// O dono (2026-10-15): *"na skill chute giratorio/spin kick faca o personagem realmente dar um 360 pra representar o
	/// giro"*. O BYOND nao girava nada (o `Spin_Attack`, `Martial Skill Attacks.dm:325`, so batia em quem estivesse em volta).
	/// Aqui o desenho passa pelas quatro direcoes, no sentido do relogio a partir de onde olha, e volta a ela -- um quarto de
	/// volta por quarto do tempo -- com o golpe esticado pela volta inteira.
	///
	/// POR CIMA DO `SetMotion`: enquanto gira, a direcao que o dono do corpo pede (o teclado, o snapshot) espera em
	/// <see cref="_facingPedido"/>, e no fim e ela que vale. Quem manda girar e o gesto do servidor (`Protocol.GestoDoCorpo.Giro`).
	/// ==============================================================================================
	/// </summary>
	public void Girar(double segundos)
	{
		if (GiroSoNoServidorDeTeste || _travado || segundos <= 0) return;
		if (_giroResta <= 0) { _facingPedido = _facing; _giroDe = _facing; }
		_giroTotal = segundos;
		_giroResta = segundos;
		_golpe480 = 2;   // (2026-12-22, o pedido 481) o chute giratorio gira com a perna esticada no corpo que tem o desenho
		RestartState(EstadoDeFlick, segundos);
	}

	private double _giroResta, _giroTotal;
	private Facing _giroDe = Facing.South, _facingPedido = Facing.South;

	/// <summary>
	/// DEFEITO INJETADO (bancada `--diagv030`): o desenho nao gira -- o Spin Attack bate parado na tela, o jogo de antes. Lido por
	/// <see cref="Girar"/>. Falso em jogo, sempre.
	/// </summary>
	public static bool GiroSoNoServidorDeTeste;

	/// <summary>A direcao em que o corpo esta DESENHADO agora (a do giro, girando). So pra bancada.</summary>
	public Facing FacingDesenhadoDeTeste => _facing;

	/// <summary>Um quarto de volta no sentido do relogio, na tela: sul -> oeste -> norte -> leste -> sul.</summary>
	private static Facing NoSentidoDoRelogio(Facing f) => f switch
	{
		Facing.South => Facing.West,
		Facing.West => Facing.North,
		Facing.North => Facing.East,
		_ => Facing.South,
	};

	/// <summary>O passo do giro neste quadro: o quarto de volta da vez -- e, no fim, a direcao que foi pedida enquanto girava.</summary>
	private void AndarOGiro(double delta)
	{
		if (_giroResta <= 0) return;
		_giroResta -= delta;
		Facing agora = _facingPedido;
		if (_giroResta > 0)
		{
			int quarto = Math.Clamp((int)((1 - _giroResta / _giroTotal) * 4), 0, 3);
			agora = _giroDe;
			for (int i = 0; i < quarto; i++) agora = NoSentidoDoRelogio(agora);
		}
		else _giroResta = 0;
		if (agora == _facing) return;
		_facing = agora;
		Aplicar(force: false);
		SeguirDirecaoNaAmputacao();
	}

	// =====================================================================
	// O RUBRO DO KAIO-KEN (o pedido 279, 2026-12-01)
	// =====================================================================
	/// <summary>
	/// O VERMELHO QUE O PERSONAGEM VESTE COM O KAIO-KEN ACESO: a cor da luz do Kaio-ken (<see cref="Aura.CorDoKaioken"/>) e, no alfa, a
	/// FORCA da mistura -- o uniform `kaioken` do `Personagem.gdshader`, onde estao a conta e o porque dela. Com 0,7 o corpo fica vermelho
	/// como na foto que o dono mandou (o Goku do anime) e o cabelo claro ainda se separa do rosto; com 0,85 os dois viravam uma mancha so
	/// (previa de 2026-12-01 sobre duas fotos do rosto do painel: uma de cabelo preto, outra de cabelo claro).
	/// </summary>
	public static readonly Color RubroDoKaioken = new(Aura.CorDoKaioken, 0.7f);

	/// <summary>Este boneco esta avermelhado pelo Kaio-ken? Ver <see cref="Kaioken"/>.</summary>
	private bool _noKaioken;

	/// <summary>
	/// O KAIO-KEN DESTE CORPO ACENDEU (OU APAGOU) -- o dono: *"...personagens ao utilizarem qualquer kaioken (mesmo em blue ou na base)
	/// fiquem com a cor do personagem (cabelo, corpo, roupas etc) avermelhado pra mostrar q esta no kaioken, alem da aura vermelha q ja
	/// tem no jogo"*. Quem chama e o `World.MarcarKaioken`, na virada do bit do snapshot, pro meu corpo e pro dos outros.
	///
	/// O QUE AVERMELHA E O PERSONAGEM: o corpo, o corpo da forma, o rabo, a roupa, o cabelo, os olhos e o que ele usa (pesos, luvas,
	/// botas, scouter, capacete). O que NAO e ele fica na cor que tem: os efeitos da forma por cima do corpo (as coladas e a silhueta de
	/// luz da cinematica -- na foto do dono as faiscas continuam amarelas), a aureola do morto e o barco. Quem decide e a camada, no
	/// NASCIMENTO (<see cref="NovaCamada"/>): a marca fica nela, e a varredura daqui e o nascimento dela perguntam a mesma coisa
	/// (<see cref="RubroDa"/>).
	///
	/// AS FOTOS DESTE CORPO LEVAM O RUBRO (a miragem, o rastro de corrida e o rosto do painel -- `Fotografar` e `PilhaDeFrente`). Os
	/// pedacos do Majin desfeito nao (nascem do corpo que caiu, e o Kaio-ken apaga no nocaute), nem o membro arrancado que fica no chao.
	/// </summary>
	public void Kaioken(bool ligado)
	{
		_noKaioken = ligado;
		foreach (AnimatedSprite2D s in _camadas) Avermelhar(s);
	}

	/// <summary>O rubro que esta camada veste AGORA: o do Kaio-ken aceso nas camadas do personagem; nenhum (tudo zero) nas outras, e apagado.</summary>
	private Color RubroDa(AnimatedSprite2D s) => _noKaioken && !s.HasMeta(MetaSemRubro) ? RubroDoKaioken : default;

	private void Avermelhar(AnimatedSprite2D s)
	{
		if (s.Material is ShaderMaterial m) m.SetShaderParameter(UniKaioken, RubroDa(s));
	}

	// =====================================================================
	// A IMAGEM REMANESCENTE (Zanzoken)
	// =====================================================================
	/// <summary>
	/// UMA FOTOGRAFIA DESTE CORPO no instante atual -- o `image(icon=target, icon_state=..., dir=...)`
	/// que o original larga no chao (`Buff Effects.dm:41-46`).
	///
	/// COPIA A PILHA INTEIRA, e nao so o corpo: um fantasma sem roupa nem cabelo nao parece "voce
	/// que ficou pra tras", parece outra pessoa. A textura de cada camada e a MESMA (nao ha copia
	/// de pixels), entao um fantasma custa alguns Sprite2D e nada de memoria de imagem.
	///
	/// SAI SOLTO DA ARVORE deste no de proposito: o fantasma tem que ficar ONDE O CORPO ESTAVA
	/// enquanto o corpo continua andando. Filho, ele iria junto -- e "imagem remanescente" que
	/// acompanha o dono e so um borrao grudado.
	/// </summary>
	/// <param name="comTinta">
	/// Copiar tambem o material de tinta de cada camada. Quem vai TROCAR o material logo em
	/// seguida (o rastro de corrida, que aplica o borrao) pede `false` -- ver o comentario dentro.
	/// </param>
	public Node2D Fotografar(bool comTinta = true) => Fotografar(comTinta, borrar: false, default, 0f);

	/// <summary>
	/// A FOTO DO RASTRO: a mesma copia da pilha, ja BORRADA no <paramref name="rumo"/> e NA COR QUE O CORPO TEM
	/// AGORA.
	///
	/// ============================ POR QUE O BORRAO E POSTO AQUI, E NAO POR QUEM PEDE A FOTO ============================
	/// O rastro de corrida pedia a foto SEM tinta e punha o material de borrao por cima, camada a camada -- e
	/// o material de borrao nao sabia a cor de camada nenhuma. A cor de um corpo nao esta na textura: esta nos
	/// uniforms de tinta do material de cada camada e no modulate dela, e so esta classe os tem na mao. O dono
	/// viu o resultado no playtest de 2026-10-10: *"o borrao do dash usa a cor base do personagem, entao em
	/// Majins que mudaram de cor o efeito fica na cor antiga"*.
	///
	/// Continua sendo UM material por camada por foto (o de borrao, que ja era criado): a cor viaja como tres
	/// uniforms dele, e so nas camadas que tem cor.
	/// ==================================================================================================================
	/// </summary>
	public Node2D FotografarBorrado(Vector2 rumo, float forca) => Fotografar(comTinta: false, borrar: true, rumo, forca);

	private Node2D Fotografar(bool comTinta, bool borrar, Vector2 rumo, float forca)
	{
		// A FOTO HERDA A ROTACAO. Sem isto, o vulto de quem esta voando (ou caido) nascia EM PE --
		// o `Girar` escreve no proprio `CharacterVisual`, que e o PAI das camadas, e a copia so
		// levava as camadas. Uma miragem em pe ao lado de um corpo deitado entrega o truque.
		var copia = new Node2D { Name = "Fantasma", Rotation = Rotation };
		foreach (AnimatedSprite2D s in _camadas)
		{
			if (ReferenceEquals(s, _olhos) && s.Material is ShaderMaterial matOlho
				&& matOlho.GetShaderParameter("iris_geracoes").AsBool() && Tinta.Do(matOlho).Cor.LengthSquared() < 0.0000001f) continue;
			if (!s.Visible || s.SpriteFrames is not { } f || !f.HasAnimation(s.Animation)) continue;
			Texture2D? tex = f.GetFrameTexture(s.Animation, s.Frame);
			if (tex == null) continue;

			var q = new Sprite2D
			{
				Texture = tex,
				Centered = s.Centered,
				Offset = s.Offset,
				Position = s.Position,
				Scale = s.Scale,   // o porte da forma (o Orange) -- ver `AplicarOPorte`
				FlipH = s.FlipH,
				TextureFilter = TextureFilterEnum.Nearest,

				// O `Modulate` VAI JUNTO, e ele so e diferente de branco numa camada: a COLADA pintada
				// (ver `ColadasDaForma`, onde a tinta multiplica em vez de somar). Sem esta linha o
				// vulto de um Legendary sairia com a fagulha CINZA, que e a cor crua da folha -- o
				// mesmo tombo que a tinta do cabelo ja levou aqui, num canal que nao existia na epoca.
				//
				// E O `SelfModulate` TAMBEM: e nele que mora o tom do Namekuseijin (`Vestir`, o `Brilho` do
				// `VisualCatalog.TintaDoCorpo`), e sem ele o vulto de um Namekuseijin claro ou escuro saia
				// no verde do arquivo.
				//
				// NA FOTO BORRADA OS DOIS VIAJAM COMO UNIFORM (o `brilho`, la embaixo) e nao no node: o
				// `Borrao.gdshader` escreve o `COLOR` sem le-lo, entao o modulate do node nao chega ao pixel.
				Modulate = borrar ? Colors.White : s.Modulate,
				SelfModulate = borrar ? Colors.White : s.SelfModulate,
			};

			// A ORDEM DA PILHA VAI JUNTO. E o unico jeito de saber, olhando so a foto, qual copia
			// e o cabelo e qual e o corpo -- as camadas nao tem nome, elas se identificam por este
			// meta (ver `NovaCamada`). Quem precisa: a bancada, que confere que o cabelo fica na
			// parte de cima da caixa do corpo em TODAS as direcoes; e quem for depurar um vulto.
			if (s.HasMeta("ordem")) q.SetMeta("ordem", s.GetMeta("ordem"));

			// A TINTA VAI JUNTO. Sem ela o cabelo do Super Saiyajin volta a preto no fantasma, e a
			// imagem remanescente de um SSJ sairia com o cabelo da forma base.
			//
			// ============================ SO SE ALGUEM FOR OLHAR ============================
			// O rastro de corrida TROCA este material por um de borrao no instante seguinte
			// (`BorraoDirecional.Aplicar`), entao pra ele a tinta e um `ShaderMaterial` criado e
			// jogado fora sem nunca ter desenhado nada. A 30 fotos por segundo e com quatro camadas
			// por foto, sao 120 materiais por segundo de puro desperdicio POR CORPO CORRENDO -- e o
			// suspeito numero um das travadinhas que o dono relatou, porque e o unico que roda o
			// tempo todo e justamente enquanto se anda.
			//
			// Quem vai borrar avisa (`comTinta: false`) e economiza a criacao inteira. Quem quer o
			// fantasma parado (a miragem do Zanzoken) continua pedindo a tinta.
			// ===============================================================================
			if (borrar)
			{
				// A COR DESTA CAMADA, INTEIRA: a tinta (cor e modo, o par) e o modulate. Ver o cabecalho
				// da `FotografarBorrado`.
				// (2026-12-01, o pedido 279) ...E O RUBRO DO KAIO-KEN: o rastro de quem corre com ele aceso e vermelho como o corpo.
				Tinta t = s.Material is ShaderMaterial mb ? Tinta.Do(mb) : Tinta.Nenhuma;
				Color node = s.Modulate * s.SelfModulate;
				BorraoDirecional.Aplicar(q, rumo, forca, t.Cor, t.Modo, new Vector3(node.R, node.G, node.B), RubroDa(s), t.Pele, t.Segunda, t.Bio);
			}
			else if (comTinta && s.Material is ShaderMaterial m)
			{
				// O PAR INTEIRO, e nao dois campos copiados a mao. Copiar so a cor deixaria o material
				// novo no modo SOMA (o padrao) com a cor da roupa -- e copiar so o MODO pinta a peca de
				// PRETO. Ler e escrever um `Tinta` nao deixa nenhuma das duas metades pra tras.
				var mat = new ShaderMaterial { Shader = ShaderTinta };
				Tinta.Do(m).Escrever(mat);
				// (2026-12-01, o pedido 279) ...E O RUBRO DO KAIO-KEN VAI JUNTO: a foto de quem esta com ele aceso e vermelha como o
				// corpo, e a miragem do `Zanzoken` o le deste material pra leva-lo ao dela.
				mat.SetShaderParameter(UniKaioken, RubroDa(s));
				CopiarSobrancelha(m, mat);   // (2026-12-06, o pedido 304) a copia desenha a mesma folha: a sobrancelha armada vai junto
				q.Material = mat;
			}
			if (ReferenceEquals(s, _rabo) && s.Material is ShaderMaterial cauda && q.Material is ShaderMaterial copiaCauda)
				Geracoes480.CopiarRecorte(cauda, copiaCauda);
			copia.AddChild(q);
		}
		return copia;
	}

	// =====================================================================
	// CORRIDA
	// =====================================================================
	/// <summary>Quanto o passo acelera a plena corrida. Casa com o `MultiplicadorCorrida` (2,2x).</summary>
	private const double RitmoDaCorrida = 2.2;

	private bool _correndo;

	/// <summary>
	/// ESTOU CORRENDO -- e com isso o passo acelera.
	///
	/// ============================ O BORRAO SAIU DAQUI ============================
	/// Havia um smear no shader: 4 amostras extras da PROPRIA textura ao longo do rumo. O dono
	/// reportou duas vezes que o personagem "pisca" correndo, e a segunda vez veio com o conserto
	/// junto: "n teria como o efeito ser um motion blur?".
	///
	/// Ele apontou a natureza do defeito. Aquilo NAO era motion blur -- era um borrao ESPACIAL
	/// calculado dentro do quadro atual da animacao. E como a animacao de corrida roda 2,2x mais
	/// rapido, cada troca de quadro trocava de uma vez todo o conteudo amostrado: o borrao dava um
	/// salto por quadro do .dmi, o que o olho le exatamente como piscada. Suavizar a direcao (o que
	/// tentei antes) nao alcanca isso, porque a descontinuidade nao esta na direcao -- esta na
	/// FONTE.
	///
	/// Motion blur de verdade e TEMPORAL: ele mostra onde o corpo ESTEVE. Quem faz isso agora e o
	/// <see cref="RastroDeCorrida"/>, que larga copias do corpo nas posicoes passadas. Copia velha
	/// guarda o quadro velho, entao trocar de quadro nao muda nada do que ja foi desenhado -- a
	/// piscada nao tem por onde nascer.
	/// ============================================================================
	/// </summary>
	public void Correr(bool correndo, Vector2 rumo) => _correndo = correndo;

	/// <summary>
	/// O RITMO DO PASSO ANDANDO (sem correr), em razao do normal -- quem escreve e o dono do corpo, com o
	/// `MoveRules.RitmoDoPasso` da velocidade dele. Um corpo pesado da o passo devagar em vez de deslizar com a
	/// perna parada (dono, 2026-10-12). So mexe na animacao de ANDAR: parado, socando e correndo nao leem isto.
	/// </summary>
	public float RitmoDoPasso { get; set; } = 1f;

	/// <summary>O multiplicador do relogio da pose neste quadro: a corrida acelera o passo, o corpo lento o atrasa.</summary>
	/// (A pernada e a do ANDAR, e a pergunta e a da pose desenhada: o soco que acaba no ar volta ao VOO, que nao anda -- ver `EmVoo`.)
	private double RitmoDaPernada() =>
		Familia() != "walk" ? 1 : _correndo ? RitmoDaCorrida : RitmoDoPasso;

	/// <summary>Quanto o relogio da pose anda por segundo agora. So pra bancada (`--diagv020`).</summary>
	public double RitmoDaPernadaDeTeste => RitmoDaPernada();

	/// <summary>A pose e a de ANDAR? So pra bancada (`--diagv020`).</summary>
	public bool AndandoDeTeste => _moving;

	// O soco NAO volta ao normal por "animacao terminou": todo estado vindo do .dmi tem
	// loop=true (o BYOND repetia o ciclo eternamente), entao esse evento nunca dispararia.
	// Quem encerra a pose e o RELOGIO, dos dois lados.

	// =====================================================================
	// O ANIMADOR
	// =====================================================================
	// QUEM ANIMA E ESTA CLASSE, nao o AnimatedSprite2D. Nenhuma camada chama Play().
	//
	// A primeira tentativa foi "so o corpo toca e as outras copiam o quadro dele". Nao basta:
	// o avanco interno do sprite acontece num ponto do quadro e a copia noutro, entao as
	// camadas ficavam SEMPRE UM QUADRO ATRAS do corpo (medido: corpo no quadro 1 com todas as
	// camadas ainda no 0). Um relogio proprio elimina a corrida -- todas as camadas recebem o
	// quadro na MESMA passada, derivado do MESMO tempo.
	private double _relogio;

	/// <summary>
	/// O RELOGIO DO CORPO E O DO MUNDO, e nao a idade deste node. SO PRA RETRATO.
	///
	/// No mundo o `Aplicar` ZERA o `_relogio` a cada troca de pose (o soco recomeca do primeiro quadro).
	/// O retrato da aba People e um `CharacterVisual` REMONTADO a cada redesenho da aba -- e a aba
	/// redesenha enquanto o jogador anda --, e o quadro 0 do corpo parado e a PISCADA (`delay 1,1,1,30`):
	/// cada remontagem nascia piscando. Foi o que o dono viu (2026-09-05): *"as imagens das pessoas
	/// ficam piscando os olhos mais rapido que o normal quando o meu personagem ta andando; se ele para
	/// de andar, ficam normais"*.
	///
	/// Com o relogio do mundo, dois retratos da mesma pessoa montados em instantes diferentes estao no
	/// MESMO quadro: remontar nao se ve. O <see cref="DeslocamentoDoRelogio"/> e por pessoa, pra galeria
	/// nao piscar em coro.
	/// </summary>
	public bool RelogioDoMundo { get; set; }

	/// <summary>Segundos somados ao relogio do mundo -- a fase propria de cada retrato.</summary>
	public double DeslocamentoDoRelogio { get; set; }

	/// <summary>A fase do corpo dentro do ciclo da pose, em segundos. SO PRA BANCADA (`--diagabas`).</summary>
	public double FaseDoCorpoDeTeste => _relogio;

	/// <summary>A duracao do ciclo da pose atual do corpo, em segundos. SO PRA BANCADA.</summary>
	public double CicloDoCorpoDeTeste => CondutorDaPose is { } corpo ? CompassoDe(corpo).Ciclo : 0;

	/// <summary>Onde o relogio do corpo comeca numa pose nova: zero no mundo, a hora do mundo no retrato.</summary>
	private double RelogioInicial()
	{
		if (!RelogioDoMundo || _corpo == null) return 0;
		double ciclo = CompassoDe(CondutorDaPose ?? _corpo).Ciclo;
		return ciclo > 0 ? (Time.GetTicksMsec() / 1000.0 + DeslocamentoDoRelogio) % ciclo : 0;
	}

	// (A duracao do ciclo e o quadro de cada instante saem do `Compasso` da camada, la em cima.)

	// =====================================================================
	// IMPACTO
	// =====================================================================
	// O impacto e ANIMADO NO SHADER, em todas as camadas ao mesmo tempo -- corpo, roupa,
	// cabelo e rabo lavam juntos, que e o unico jeito de o personagem parecer UM objeto
	// levando um golpe em vez de uma pilha de sprites.
	//
	// A versao anterior usava o `Modulate` da raiz. Modulate MULTIPLICA: piscar de vermelho
	// ESCURECIA o boneco, ou seja levar um soco deixava o personagem mais apagado. Agora o
	// shader MISTURA em direcao a cor, o que clareia e preserva a silhueta.
	private double _flash, _flashTotal;
	private Vector2 _empurrao;

	/// <summary>
	/// Marca o impacto: lava a cor, acende o contorno, achata o corpo e empurra na direcao do
	/// golpe. <paramref name="direcao"/> vem normalizada (de quem bateu pra quem levou).
	/// </summary>
	public void Impacto(Color cor, Color contorno, Vector2 direcao, double segundos = 0.15)
	{
		_flash = _flashTotal = segundos;
		_empurrao = direcao * 3f;
		// O GESTO DO SOCO, e ele e reescrito TODA vez porque o canal e compartilhado com o
		// <see cref="Banhar"/>, que o zera. Sem estas duas linhas, o primeiro soco depois de uma
		// transformacao sairia sem achatamento -- o defeito silencioso de quem so escreve o estado
		// no lado que ele considera "o normal".
		_achatamento = 0.18f;
		_lavagem = 0.85f;
		_corDaLavagem = cor;
		_corDoContornoDoSoco = contorno;
		AplicarImpacto(1);
	}

	/// <summary>
	/// O CONTORNO DA FORMA -- uma LINHA na cor dela, na borda da silhueta, enquanto a forma durar.
	///
	/// ============================ E OUTRO CONTORNO, DE PROPOSITO ============================
	/// O shader ja tinha um `contorno`, mas ele e do IMPACTO: um lampejo de 0,15 s que PINTA a
	/// borda de branco. Se a forma usasse o mesmo uniform, cada soco levado apagaria a marca do
	/// Super Saiyajin por um sexto de segundo -- e, pior, o impacto ficaria invisivel justamente em
	/// quem esta transformado. Sao dois canais e eles se sobrepoem. Ver `Personagem.gdshader`.
	///
	/// ============================ QUEM BRILHA E A AURA, NAO ISTO ============================
	/// Regra do dono, valendo pra TODAS as formas. O halo por fora do corpo e o uniform `aura_pulso`
	/// morreram juntos no shader: o contorno e um TRACO na borda da silhueta, e a diferenca entre um
	/// SSJ1 e um Limit Breaker parados passa a ser dita pela aura e pelos raios, que e onde ela cabe.
	///
	/// O PULSO VOLTOU, mas do lado de ca e como FORCA. Pedido novo do dono ("o contorno deveria
	/// ficar um pouco mais fraco e ele ficar pulsando lentamente"): quem varia e o `aura` que este
	/// metodo ja escrevia, e nao um uniform novo -- ver <see cref="ForcaNaFaseDoPulso"/>. Aumentar o
	/// shader pra isso seria pagar de novo o preco que o `aura_pulso` cobrou: um canal a mais pra
	/// dizer o que um numero que ja trafega ali sabe dizer.
	/// ========================================================================================
	///
	/// ============================ E ELE PODE OSCILAR ENTRE DUAS CORES ============================
	/// <paramref name="alterna"/> nulo (o caso de 35 das 36 formas) e "contorno parado": a cor e
	/// escrita uma vez e o `_Process` nao toca mais nela. Nao-nulo e a OUTRA ponta, e ai o contorno
	/// vai e volta entre as duas em <see cref="Jandirus.Core.Forms.Catalogo.SegundosDoCicloDoContorno"/>.
	/// Hoje so o Beast pede isso.
	///
	/// O PARAMETRO E OBRIGATORIO de proposito -- podia ter `= null` e nao tem. Com valor padrao, um
	/// chamador esquecido compilaria e simplesmente desenharia a Fera travada no azul, calado; sem
	/// ele, o compilador aponta os seis chamadores um por um. E o mesmo motivo pelo qual a `Aura`
	/// deixou de ser um campo so: o que nao e perguntado nao e respondido.
	///
	/// <paramref name="forca"/> e o TOPO do pulso e nao o valor desenhado -- ver
	/// <see cref="ForcaNaFaseDoPulso"/>. 0 apaga, e apagado o contorno nao anda (ver `_Process`).
	/// ==========================================================================================
	/// </summary>
	public void AuraDaForma(Color cor, float forca, Color? alterna)
	{
		// OS RELOGIOS SO ZERAM QUANDO O PAR MUDA, e nao a cada chamada. Este metodo e reescrito a cada
		// pacote de sobrecarga (`World.AplicarContorno` roda no `aura_ki` e a cada snapshot alheio) com
		// exatamente as mesmas cores; zerando sempre, a oscilacao ficaria presa perto do azul e
		// nunca fecharia meia volta. Zerando so na troca, cada transformacao estreia na cor A.
		//
		// O PULSO ZERA NA MESMA HORA e pelo mesmo motivo, com um ganho proprio: fase 0 e o TOPO do
		// pulso (ver `ForcaNaFaseDoPulso`), entao o contorno estreia cheio e so depois respira. Se ele
		// estreasse no vale, cruzar os 100% de Ki acenderia a coisa no ponto mais fraco dela.
		if (cor != _corDoContorno || alterna != _outraCorDoContorno) _relogioDaCor = _relogioDoPulso = 0;
		_corDoContorno = cor;
		_outraCorDoContorno = alterna;
		// A FORCA PEDIDA E GUARDADA, e o que vai pro shader e a fase dela. Esta linha morava dentro do
		// `EscreverContorno` -- e la ela guardaria o valor JA PULSADO, ou seja o pulso comeria a si
		// mesmo: cada quadro multiplicaria de novo o resultado do anterior e o contorno decairia a
		// zero em poucos segundos, sem nunca voltar.
		_auraDaForma = forca;
		// PELA FASE, E NAO PELOS VALORES CRUS. Escrevendo `cor`/`forca` aqui, toda chamada no meio da
		// animacao jogaria o contorno de volta pro comeco por um quadro -- e este metodo e chamado a
		// cada pacote de sobrecarga (`World.AplicarContorno`), ou seja o Beast piscaria azul e o
		// pulso estalaria no topo toda vez que o Ki cruzasse o limite. Os relogios mandam.
		EscreverContorno(CorNaFaseDaOscilacao(), ForcaNaFaseDoPulso());
	}

	/// <summary>
	/// A cor que o contorno tem NESTE instante: a ponta A quando ele nao oscila, ou o ponto do
	/// caminho entre as duas pontas em que o relogio esta. Fonte unica das duas escritas (a da troca
	/// de forma e a do quadro), pra as duas nao poderem discordar sobre onde a oscilacao esta.
	/// </summary>
	private Color CorNaFaseDaOscilacao()
	{
		if (_outraCorDoContorno is not { } outra) return _corDoContorno;
		double ciclo = Jandirus.Core.Forms.Catalogo.SegundosDoCicloDoContorno;
		return _corDoContorno.Lerp(outra, (float)((1 - Math.Cos(_relogioDaCor / ciclo * Math.Tau)) * 0.5));
	}

	/// <summary>
	/// A FORCA que o contorno tem NESTE instante: a pedida, respirando entre o topo e o
	/// <see cref="Jandirus.Core.Forms.Catalogo.PisoDoPulsoDoContorno"/>. Irma da
	/// <see cref="CorNaFaseDaOscilacao"/> e pelo mesmo motivo -- fonte unica das duas escritas (a da
	/// troca de forma e a do quadro), pra as duas nao poderem discordar sobre onde o pulso esta.
	///
	/// ============================ ELE NAO ACENDE NADA SOZINHO ============================
	/// O pulso e um FATOR sobre a forca pedida, nunca uma parcela: com `_auraDaForma` em 0 (Ki abaixo
	/// dos 100%) o resultado e 0 em toda fase do relogio. A regra do dono e obedecida pela
	/// aritmetica, e nao por uma guarda -- guarda se esquece, multiplicacao por zero nao.
	///
	/// FASE 0 E O TOPO (`Lerp(1, piso, ...)` e nao o contrario): quem acabou de cruzar os 100% ve o
	/// contorno cheio e ele afrouxa depois, em vez de nascer no ponto mais apagado.
	///
	/// COSSENO pelo mesmo motivo da cor -- ver `AnimarContorno`.
	/// ==============================================================================
	/// </summary>
	private float ForcaNaFaseDoPulso()
	{
		double ciclo = Jandirus.Core.Forms.Catalogo.SegundosDoPulsoDoContorno;
		float fase = (float)((1 - Math.Cos(_relogioDoPulso / ciclo * Math.Tau)) * 0.5);
		return _auraDaForma * Mathf.Lerp(1f, (float)Jandirus.Core.Forms.Catalogo.PisoDoPulsoDoContorno, fase);
	}

	/// <summary>
	/// Escreve o contorno nas camadas de SILHUETA. Ponto unico: o `_Process` da animacao passa por
	/// aqui tambem, senao a pelagem do SSJ4 (que e uma camada criada depois, com material novo)
	/// ficaria com a cor da estreia enquanto o resto do corpo muda.
	/// </summary>
	private void EscreverContorno(Color cor, float forca)
	{
		foreach (AnimatedSprite2D s in _camadas)
		{
			if (!EhSilhueta(s) || s.Material is not ShaderMaterial m) continue;
			m.SetShaderParameter(UniAuraCor, cor);
			m.SetShaderParameter(UniAura, forca);
		}
	}

	/// <summary>
	/// ============================ O CONTORNO E DA SILHUETA, E O OLHO NAO E SILHUETA ============================
	/// Defeito visto pelo dono: *"o contorno ... ta mudando a cor dos olhos"*. E o shader estava
	/// certo -- o errado era a lista de quem recebe.
	///
	/// A CONTA DO SHADER: `borda = c.a * (1 - viz)`, com `viz` = o alfa dos quatro vizinhos. Ela quer
	/// dizer "pixel opaco encostado em vazio", e num desenho GRANDE isso e mesmo o fio de fora. O
	/// olho e um sprite de meia duzia de pixels: nele quase todo pixel tem vizinho transparente,
	/// entao `borda` da ~1 no desenho INTEIRO e o "contorno" pinta o olho de ponta a ponta. Nao ha
	/// numero que conserte isso -- e a propria definicao de borda que nao se aplica a um detalhe.
	///
	/// ============================ POR QUE POR CAMPO E NAO POR `ordem` NEM POR FLAG ============================
	/// A pilha (`NovaCamada`) numera corpo 0, rabo/forma 1, roupa 2.., cabelo 10, olhos 11 -- e daria
	/// pra cortar em "ordem &lt; 11". So que `ordem` significa ORDEM DE DESENHO e mais nada: no dia em
	/// que um detalhe novo (uma cicatriz, uma marca de rosto) entrar em 12 ele herda o contorno
	/// calado, e no dia em que alguem reempilhar as camadas a regra muda de significado sem ninguem
	/// tocar nela. Sao dois conceitos diferentes viajando no mesmo numero.
	///
	/// Um uniform ou um `SetMeta("silhueta")` seria ESTADO NOVO: cada camada teria que lembrar de se
	/// declarar no nascimento, e a que esquecesse falharia em silencio -- exatamente o modo de falha
	/// que este arquivo ja documenta em outros pontos.
	///
	/// Aqui a pergunta e DERIVADA dos campos que a classe ja tem, e e o mesmo idioma do
	/// <see cref="Escondida"/> logo abaixo, que ja decide comportamento por camada assim. Nao ha
	/// campo novo, nao ha uniform novo e nao ha nada pra sincronizar: o dia em que alguem
	/// acrescentar um detalhe, ele acrescenta um campo -- e o campo cai ao lado deste metodo.
	///
	/// CABELO, RABO, ROUPA E CORPO DA FORMA FICAM: os quatro sao pedacos grandes que desenham a
	/// borda de fora do boneco, e sem eles a linha se interromperia justamente onde o personagem tem
	/// contorno de verdade (o topete do Super Saiyajin, a ponta do rabo).
	///
	/// ============================ E AS COLADAS SAEM PELO MESMO MOTIVO DO OLHO ============================
	/// As folhas de <see cref="ColadasDaForma"/> sao ESPARSAS por desenho -- a `LSSJpowerz` acende 374
	/// pixels num quadro de 6144. Nelas quase todo pixel tem vizinho vazio, `borda` da ~1 no desenho
	/// inteiro, e o "contorno" repinta a fagulha de ponta a ponta. E o defeito do olho, na mesma conta.
	///
	/// E antes disso: contorno e o traco da SILHUETA DO LUTADOR. A colada nao e o lutador, e luz por
	/// cima dele -- contorna-la seria desenhar a borda duas vezes, e na segunda por cima do brilho que
	/// deveria estar apagando essa borda.
	/// ==================================================================================================
	/// </summary>
	// E A SILHUETA DE CENA SAI PELO MESMO ARGUMENTO, so que mais forte: ela E o traco de fora do
	// lutador, desenhado em luz por cima dele (ver `SilhuetaDeCena`). Contorna-la seria pintar a
	// mesma borda duas vezes, no mesmo pixel, com o segundo tracado por cima do primeiro.
	private bool EhSilhueta(AnimatedSprite2D s) =>
		!ReferenceEquals(s, _olhos) && !ReferenceEquals(s, _silhuetaDeCena) && !EhColada(s);

	/// <summary>As duas pontas do contorno. <see cref="_outraCorDoContorno"/> nulo = nao oscila.</summary>
	private Color _corDoContorno = Colors.White;
	private Color? _outraCorDoContorno;
	private double _relogioDaCor;

	/// <summary>
	/// O relogio do PULSO DE FORCA. Separado do <see cref="_relogioDaCor"/> de proposito: os dois
	/// tem periodos diferentes justamente pra nao travarem em fase -- ver
	/// <see cref="Jandirus.Core.Forms.Catalogo.SegundosDoPulsoDoContorno"/>.
	/// </summary>
	private double _relogioDoPulso;

	/// <summary>
	/// ============================ O CONTORNO SE MEXE EM DOIS EIXOS ============================
	/// A COR troca (so o Beast, hoje) e a FORCA respira (todas as formas). O CORE diz quais sao as
	/// duas cores, qual e o fundo do pulso e quanto dura cada volta (dado puro, sem relogio -- ver
	/// `Catalogo.CorDoContornoAlterna`); daqui pra frente e tempo, e tempo e do cliente. Este e o
	/// unico ponto do jogo que conta quadro pro contorno de uma forma.
	///
	/// ============================ OS DOIS EIXOS NAO SE ANULAM ============================
	/// Cada um tem RELOGIO e PERIODO proprios (2,6 s o pulso contra 4,0 s a cor). Um relogio so, ou
	/// dois com o mesmo periodo, travaria os dois em fase pra sempre: a Fera ficaria mais fraca
	/// exatamente quando vira roxa, e o olho leria UMA animacao em vez de duas. Sao coisas
	/// diferentes -- "que forma e essa" e "quanto estou passando do meu limite" -- e elas tem que
	/// poder ser lidas separadas.
	///
	/// ============================ A GUARDA E O TRABALHO ============================
	/// `_auraDaForma <= 0` e a porta, e e a que o dono pediu com todas as letras: o contorno so
	/// acende acima dos 100% de Ki, e a animacao NAO PODE acende-lo nem gastar quadro enquanto ele
	/// esta apagado. Um Beast parado, com Ki normal, custa exatamente uma comparacao por quadro --
	/// nenhuma escrita de uniform, nenhum laco de camadas. E os relogios nem andam: apagado o tempo
	/// nao passa, entao acender de novo continua de onde parou em vez de saltar pra uma fase
	/// qualquer.
	///
	/// A COR TEM UMA GUARDA A MAIS (`_outraCorDoContorno == null`), e a forca nao tem irma dela: 35
	/// das 36 formas nao oscilam de cor e nao devem pagar o `%` de um relogio que nao usam, enquanto
	/// o pulso vale pra todas. Sem essa segunda porta o SSJ3 inteiro passaria a mudar de cor.
	///
	/// (Nao da pra `SetProcess(false)` aqui: este `_Process` tambem sincroniza os quadros de todas
	/// as camadas do boneco. Desligar o node pra economizar a animacao pararia o boneco inteiro.)
	///
	/// ============================ COSSENO, E NAO VAI-E-VEM RETO ============================
	/// `(1 - cos(2 pi t)) / 2` sobe e desce sem canto: nas duas pontas a velocidade chega a zero e
	/// inverte suavemente. Uma interpolacao linear em pingue-pongue passa pelo mesmo caminho, mas
	/// vira de direcao num quadro so -- e e exatamente nesse instante que o olho ve o "corte duro"
	/// que o pedido proibe, mesmo sem nenhum salto de cor. Vale pros dois eixos: no brilho um canto
	/// desses le como ESTALO, que e pior do que na cor.
	/// ==============================================================================
	/// </summary>
	private void AnimarContorno(double delta)
	{
		if (_auraDaForma <= 0f) return;

		if (_outraCorDoContorno != null)
			_relogioDaCor = (_relogioDaCor + delta) % Jandirus.Core.Forms.Catalogo.SegundosDoCicloDoContorno;
		_relogioDoPulso = (_relogioDoPulso + delta) % Jandirus.Core.Forms.Catalogo.SegundosDoPulsoDoContorno;

		EscreverContorno(CorNaFaseDaOscilacao(), ForcaNaFaseDoPulso());
	}

	/// <summary>
	/// O CORPO PROPRIO DA FORMA -- a pelagem do SSJ4, ou o macaco inteiro do Oozaru. Vazio/nulo tira.
	///
	/// E uma CAMADA por cima do corpo, e nao uma troca do corpo: assim a roupa, as feridas e o
	/// tom de pele continuam valendo por baixo, e voltar ao normal e so remover a camada. Trocar o
	/// sprite do corpo obrigaria a guardar o antigo e a restaura-lo -- que e onde o DM tem o
	/// `ussj_saved_icon` e um comentario sobre relogar no meio da forma.
	///
	/// ============================ MENOS QUANDO A FORMA E OUTRO BICHO ============================
	/// O Oozaru quebra o desenho acima: `Oozaru.dm:123-139` faz `overlayList.Remove(overlayList)`,
	/// `RemoveHair()` e `container.icon = targicon` -- ele NAO poe uma pelagem por cima, ele TROCA
	/// o mob por um macaco de 96x96. Cabelo, olhos, roupa e rabo somem; nao ha camisa que caiba
	/// num bicho tres vezes maior.
	///
	/// A distincao e DERIVADA do tamanho do quadro (ver <see cref="EhCriatura"/>) e nao de um
	/// campo novo no catalogo: a folha ja sabe o tamanho dela, e um `bool SubstituiTudo` seria um
	/// segundo lugar dizendo o que o `.tres` ja diz -- com a chance de os dois discordarem.
	/// ==========================================================================================
	/// </summary>
	/// <summary>
	/// O MESMO, A PARTIR DA ENTRADA DO CATALOGO -- e e por aqui que o jogo chama.
	///
	/// ============================ POR QUE A ENTRADA, E NAO SO O SIMBOLO ============================
	/// O <see cref="Jandirus.Core.Forms.CorpoDeForma.FrostEscolhido"/> e um valor so pras SETE formas
	/// do Frost Demon (ver o cabecalho dele) -- o que separa uma da outra e o DEGRAU, e o degrau mora
	/// na entrada. Sete valores de enum diriam a mesma coisa sete vezes; um segundo parametro solto
	/// (`CorpoDaForma(simbolo, 6)`) poria o cliente sabendo que "6" quer dizer alguma coisa.
	///
	/// A sobrecarga que recebe so o simbolo continua viva e continua sendo a que faz o trabalho: ela
	/// e a que a bancada exercita e a que o <see cref="Vestir"/> chama pra remontar a camada quando a
	/// pele muda. O degrau fica GUARDADO entre as duas chamadas, exatamente como `_simboloDoCorpo`.
	/// ==========================================================================================
	/// </summary>
	public void CorpoDaForma(Jandirus.Core.Forms.FormaDef? d)
	{
		_degrauDoFrost = Jandirus.Core.Forms.Catalogo.DegrauDoFrost(d);
		CorpoDaForma(MoldeDaForma480(d));
	}

	// A idade da ficha continua intacta. Na troca do SSJ4, refaz somente as camadas de outra idade.
	private Jandirus.Core.Forms.CorpoDeForma MoldeDaForma480(Jandirus.Core.Forms.FormaDef? d) =>
		d?.Id == "grade2" && Novo480 ? Jandirus.Core.Forms.CorpoDeForma.Nenhum :
		d?.Corpo ?? Jandirus.Core.Forms.CorpoDeForma.Nenhum;

	private void AplicarMolde480(Jandirus.Core.Forms.CorpoDeForma proximo, bool separada = false)
	{
		bool eraJovem = Jovem480, tinhaPelo = Pelagem480;
		_simboloDoCorpo = proximo;
		_pelagemSeparada480 = separada;
		if (tinhaPelo == Pelagem480) return;
		if (eraJovem != Jovem480 && _corpo != null && _ficha != null)
		{
			Trocar(_corpo, _baseDoPainel);
			PintarCorpo();
			if (_cabeloAtual != null) TrocarCorte477(_cabeloAtual, _ouro477, _dominado480);
		}
		MontarRabo();
		PintarRabo(_formaVestida);
	}

	public void CorpoDaForma(Jandirus.Core.Forms.CorpoDeForma simbolo)
	{
		// ============================ O SIMBOLO VIRA CAMINHO AQUI, E COM A PELE JUNTO ============================
		// O `Musculoso` e o unico que depende de QUEM esta se transformando, e a resposta esta a uma
		// linha de distancia: o `Trocar` guarda no meta `src` o caminho da folha que cada camada
		// veste, entao o corpo base sabe dizer a propria pele. E o `container.icon` do
		// `apply_ussj_body()` (`supersaiyanbuff.dm:357`), que compara icone com icone pelo mesmo motivo.
		//
		// Nao ha ficha de aparencia nesta classe nem nos chamadores (`Transformacao.Vestir`,
		// `World.VestirAFormaSemCena`), e nao precisa haver: puxar `Appearance` ate aqui so pra ler
		// o tom de pele acrescentaria uma segunda fonte pra um dado que o boneco JA carrega -- e as
		// duas divergiriam no instante em que alguem trocasse de corpo no guarda-roupa.
		//
		// `null` de volta = nao ha folha musculosa pra esta pele (toda mulher, e toda raca fora das
		// tres humanas). Cai no mesmo caminho do `Nenhum`: o corpo fica o que era. Ver
		// `CorposDeForma.Musculoso`.
		// ====================================================================================================
		// O FROST DEMON RESPONDE PELA FICHA, e nao pela folha que ele veste: os corpos das formas
		// dele sao os que o JOGADOR escolheu na criacao, e eles viajam dentro do `Appearance`. E o
		// mesmo `_ficha` que a `BaseDaFicha` ja usa pra "voltar ao normal" -- uma fonte so.
		//
		// `_ficha` NULO E LEGITIMO (um boneco que ainda nao se vestiu) e devolve `null`, que cai no
		// caminho do `Nenhum`. O `Vestir` chama este metodo de novo no fim, ja com a ficha na mao.
		string? caminho = CaminhoDoCorpoDaForma(simbolo, _degrauDoFrost);
		_corpoPedido = simbolo;

		if (string.IsNullOrEmpty(caminho))
		{
			// E O SIMBOLO GUARDADO TEM QUE CAIR JUNTO. Ele responde "esta folha desenha o proprio
			// rabo?" pra `Escondida`; deixa-lo aceso sem camada esconderia o rabo de um lutador que
			// voltou ao normal -- e o rabo do Saiyajin nao e enfeite (sem ele nao ha Oozaru).
			// (2026-12-18, o pedido 440) Quando a cauda da folha sai, a comum volta por cima da roupa.
			bool voltouACauda = _rabo != null && CaudaNaFolha480;
			AplicarMolde480(Jandirus.Core.Forms.CorpoDeForma.Nenhum);
			// E O DEGRAU CAI JUNTO, pelo mesmo motivo do simbolo: ele so significa alguma coisa
			// enquanto ha camada de forma vestida. Deixado aceso, um Frost Demon que voltasse ao
			// repouso e depois trocasse de roupa reveria o corpo da evolucao (o `Vestir` remonta a
			// camada pelo par simbolo+degrau guardados).
			_degrauDoFrost = 0;

			if (_corpoDaForma != null && IsInstanceValid(_corpoDaForma))
			{
				_camadas.Remove(_corpoDaForma);
				RemoveChild(_corpoDaForma);
				_corpoDaForma.QueueFree();
			}
			_corpoDaForma = null;
			_criatura = false;
			PararCrescimento();
			AplicarOPorte();
			AjustarOlhos480();
			if (voltouACauda) Reordenar();

			// E TUDO VOLTA -- corpo, roupa, cabelo, olhos e RABO. Quem devolve e o `Aplicar`, pela
			// `Escondida`, e agora ele e o unico dono da visibilidade: a versao anterior reacendia o
			// rabo com uma linha propria aqui, e essa linha era metade de uma regra escrita em dois
			// lugares. Sem o rabo de volta nao ha Oozaru, que e justamente a porta do SSJ4.
			Aplicar(force: true);
			return;
		}

		bool corpoJovem = _jovemDaFicha480 && simbolo != Jandirus.Core.Forms.CorpoDeForma.Ssj4;
		var frames = Geracoes480.Obter(caminho, corpoJovem) ?? FolhasPresas.Carregar(caminho);
		if (frames == null) { GD.PushWarning($"[visual] corpo de forma nao carregou: {caminho}"); return; }

		AplicarMolde480(simbolo, caminho == Geracoes480.Pelagem && frames.HasMeta("g480"));

		// ORDEM 1: logo acima do corpo (0) e abaixo da roupa -- a pelagem fica na pele, e a roupa
		// continua por cima dela. Quem esconde o rabo (e, no macaco, o resto) e a `Escondida`.
		//
		// E O MUSCULOSO FICA NA MESMA ORDEM, mesmo sendo um corpo INTEIRO e nao uma pelagem: ele e
		// opaco e do mesmo tamanho, entao cobre a pele de baixo sem esconder a roupa (2..5), o
		// cabelo (10) nem os olhos (11) -- que e exatamente o que o DM faz trocando `container.icon`
		// e deixando o `overlayList` intacto (`supersaiyanbuff.dm:363`).
		_corpoDaForma ??= NovaCamada(1);
		_corpoDaForma.SpriteFrames = frames;

		// (2026-10-16) E A COR, NA MESMA HORA: a Forma Pura do Majin leva a da ficha, as outras nenhuma. O `Vestir` passa por aqui
		// no fim (a ficha pode ter mudado), entao trocar a cor no guarda-roupa repinta o Kid Boo tambem. Ver `PintarCorpoDaForma`.
		PintarCorpoDaForma();

		// ============================ ALINHAR PELOS PES, NAO PELO CENTRO ============================
		// Toda camada e `Centered = true`, o que poe o MEIO do quadro na origem do node. Num quadro
		// de 32 os pes caem em +16; num de 96 cairiam em +48 -- o macaco nasceria 32 px enterrado no
		// chao, e o Y-sort (que ordena pela origem) continuaria achando que ele esta um andar acima
		// de onde ele parece estar.
		//
		// A conta ancora a BASE do quadro na base do quadro base: `(base - dele) / 2`. Da 0 pra
		// quem tem o mesmo tamanho (o SSJ4 nao muda um pixel) e -32 pro macaco. Derivada da folha,
		// entao uma arte de outro tamanho ja nasce alinhada.
		//
		// O DM resolve o mesmo problema com `pixel_x = -16; pixel_y = -16` cravados no `spawn` --
		// numeros que so servem pra um icone de 96 e que ninguem sabe de onde vieram ao ler.
		float alturaBase = TamanhoDoQuadro(_corpo?.SpriteFrames).Y;
		if (alturaBase <= 0) alturaBase = 32f;
		float alturaDele = TamanhoDoQuadro(frames).Y;
		_corpoDaForma.Offset = new Vector2(0, (alturaBase - alturaDele) * 0.5f);

		bool eraCriatura = _criatura;
		_criatura = alturaDele > alturaBase;
		AplicarOPorte();
		AjustarOlhos480();
		if (_criatura && !eraCriatura) Crescer();
		// ============================ CAMADA NOVA TEM QUE PASSAR PELO `Aplicar` ============================
		// Aqui havia `Animation = _corpo.Animation; Play();` -- o UNICO `Play()` da classe, contra
		// o contrato escrito la em cima ("nenhuma camada chama Play(); quem manda no quadro e o
		// `_Process`").
		//
		// O estrago: pro corpo do jogador NAO existe estado `default_*` nas folhas base -- so
		// `walk_*`. Ficar parado nao e outra animacao, e a caminhada PRESA no quadro 0 pelo meta
		// `sync`. E o `sync` so e escrito dentro do `Aplicar`. Uma camada nascida aqui nunca
		// passava por ele, entao herdava o padrao `true` e saia percorrendo o ciclo de
		// `walk_south` por conta propria -- o corpo do SSJ4 ANDANDO no meio da cinematica,
		// por fora das tres portas de pose (e por fora da tranca).
		//
		// `Aplicar(force: true)` resolve os dois: escolhe o nome certo pra folha nova e escreve
		// o `sync` de TODAS as camadas, inclusive desta.
		//
		// ============================ E SEM GUARDA NENHUMA, QUE ERA UM BURACO ============================
		// A chamada vivia dentro de `if (_corpo != null && !_corpo.Animation.IsEmpty &&
		// frames.HasAnimation(_corpo.Animation))`. O ultimo termo faz a pergunta que o `Escolher`
		// existe pra responder -- com toda a cadeia de substitutas (direcao, familia, apelido
		// `_mov`, sul) --, e responde pior que ele.
		//
		// Com a pelagem do SSJ4 (que saiu do mesmo .dmi do corpo) os nomes batiam sempre e ninguem
		// percebeu. O macaco tem OUTRO conjunto: ele traz `flight_south`, e o corpo em voo esta em
		// `flight_mov_south`. Quem olhasse pra lua VOANDO cairia na guarda, a camada nasceria sem
		// `Animation` nenhuma, e o macaco simplesmente NAO SERIA DESENHADO ate a proxima troca de
		// pose -- e agora que ele apaga o corpo por baixo, isso seria um jogador invisivel.
		//
		// Chamar sempre e o que o `Vestir` ja faz no fim dele.
		Aplicar(force: true);
		Reordenar();

		// (2026-10-19) E A FERIDA, DEPOIS DE TUDO: a camada que acabou de nascer tem material novo, que nao sabe de ferida nenhuma, e
		// a mascara so volta a ser escrita quando MUDA. No fim porque a porta le o `_criatura` e a caixa do quadro le a animacao que o
		// `Aplicar` acabou de escolher. Ver `CorpoDaFormaQueSeFere`.
		ReaplicarFeridas();
	}

	/// <summary>
	/// A folha do corpo proprio que este simbolo da a ESTE corpo -- a pele (pro musculoso) e a ficha (pro Frost
	/// Demon) entram na conta --, ou nulo quando nao ha. Ver o bloco no comeco do <see cref="CorpoDaForma(Jandirus.Core.Forms.CorpoDeForma)"/>.
	/// </summary>
	private string? CaminhoDoCorpoDaForma(Jandirus.Core.Forms.CorpoDeForma simbolo, int degrauDoFrost)
	{
		string? caminho = CorposDeForma.Caminho(simbolo, _corpo?.GetMeta("src", "").AsString() ?? "", _ficha?.FormasDeFrost, degrauDoFrost);
		// (2026-12-22, o pedido 481) O chefe tambem muda de forma com as folhas dele.
		return caminho != null && _ficha?.Freeza480 == true ? Geracoes480.DoChefe(caminho) : caminho;
	}

	private AnimatedSprite2D? _corpoDaForma;

	/// <summary>
	/// QUAL corpo de forma esta vestido. Nao e so registro: e a `Escondida` que o le, pra saber se a
	/// folha desenha o proprio rabo (<see cref="Jandirus.Core.Forms.Catalogo.FolhaTrazORabo"/>).
	///
	/// Nao da pra derivar do node como se faz com o <see cref="_criatura"/> (tamanho do quadro): o
	/// corpo musculoso tem os MESMOS 32x32 da pelagem do SSJ4 e a mesma ordem na pilha -- o que os
	/// separa e o que a arte desenha, e isso so o simbolo sabe.
	/// </summary>
	private Jandirus.Core.Forms.CorpoDeForma _simboloDoCorpo = Jandirus.Core.Forms.CorpoDeForma.Nenhum;

	/// <summary>
	/// EM QUE DEGRAU DO FROST DEMON (`fd_form`, 1 a 7) a forma vestida esta. Zero = ela nao e dele.
	///
	/// Vive ao lado do <see cref="_simboloDoCorpo"/> e pelo mesmo motivo: os dois juntos sao "que
	/// corpo esta vestido", e a sobrecarga que recebe so o simbolo (a que o <see cref="Vestir"/>
	/// chama pra remontar a camada) precisa achar o degrau ja guardado -- senao o Frost Demon
	/// voltaria ao corpo de repouso toda vez que trocasse de roupa dentro da 2a Evolucao.
	/// </summary>
	private int _degrauDoFrost;

	// =====================================================================
	// AS CAMADAS COLADAS NO CORPO
	// =====================================================================
	/// <summary>
	/// ONDE A COLADA ENTRA NA PILHA: 12, acima dos olhos (11) e portanto acima de TUDO.
	///
	/// ============================ O NUMERO E O DO ORIGINAL, NAO UM GOSTO MEU ============================
	/// `Overlays.dm:1-9` da os planos do BYOND: corpo 2, roupa 3, cabelo 4, chapeu 5, e
	/// `AURA_LAYER = 7` com o comentario "aura layer 1 over clothes". As duas coladas vivem em 7 --
	/// `/obj/overlay/auras/gk` (`godki.dm:236`) e `/obj/overlay/effects` (`EffectLayer.dm:2`). Ou seja
	/// no original elas desenham por cima de roupa E de cabelo, e e o que 12 faz aqui.
	///
	/// E TEM QUE SER POR CIMA: e um brilho de ki no contorno do corpo. Debaixo da camisa, o efeito
	/// sumiria justamente em quem esta vestido -- que e todo mundo.
	/// ==============================================================================================
	/// </summary>
	private const int OrdemDaColada = 12;
	private int _efeitosDaForma480;

	/// <summary>
	/// As camadas coladas ATIVAS, na ordem em que o <see cref="Jandirus.Core.Forms.Catalogo.Coladas"/>
	/// as devolveu. Vazia e o caso da grande maioria das formas.
	/// </summary>
	private readonly List<AnimatedSprite2D> _coladas = [];

	/// <summary>
	/// O RELOGIO QUE NAO PARA -- ver o bloco dele no `_Process`. Serve a quem tem ciclo proprio (TODA
	/// camada de efeito, ou seja toda colada), e por isso e separado do `_relogio`, que e zerado a cada
	/// troca de pose. Nao ser zerado e o que garante que a aura nunca fique presa no primeiro quadro.
	/// </summary>
	private double _relogioSolto;

	/// <summary>
	/// ============================ O OVERLAY COLADO NO CORPO, POR FORMA ============================
	/// Instala (ou tira) as camadas que a forma cola no boneco -- as fagulhas do Legendary, o brilho
	/// do ki divino. `null` desfaz, e desfazer e a mesma linha de reverter pra base.
	///
	/// ============================ POR QUE ISTO NAO E UMA FOLHA DE AURA ============================
	/// Ver o cabecalho de <see cref="Jandirus.Core.Forms.FolhaColada"/>. Em uma frase: a aura e um node
	/// IRMAO de 96x96 desenhado atras do corpo, com UMA animacao; isto e um sprite de 32x32 que veste
	/// o corpo POSE POR POSE. As tres folhas grandes (`god`, `god blue`, `god - grey`) trazem as mesmas
	/// 24 animacoes do corpo -- `walk_south`, `attack_east`, `flight_north`, `kb`, `ko` --, e foi isso
	/// que decidiu o desenho: elas ja foram desenhadas pra ser camada.
	///
	/// ============================ E POR QUE E UMA LISTA E NAO UMA CAMADA ============================
	/// O Legendary usa DUAS ao mesmo tempo (`LSSJpowerz` mais a cinza pintada de verde). Foi
	/// exatamente isso que impediu a ideia de caber em `Catalogo.Folha`, que devolve uma.
	///
	/// ============================ O QUE ELA NAO RECEBE ============================
	///   * CONTORNO -- ela sai da <see cref="EhSilhueta"/>, e pelo mesmo motivo dos OLHOS: a conta do
	///     shader (`borda = c.a * (1 - viz)`) descreve um fio de fora em desenho CHEIO, e estas folhas
	///     sao esparsas de proposito (a `LSSJpowerz` acende 374 pixels em 6144). Quase todo pixel dela
	///     tem vizinho vazio, entao `borda` da ~1 no desenho inteiro e o contorno a repintaria de ponta
	///     a ponta. E, no fundo: contorno e o traco da SILHUETA do lutador, e isto e luz por cima dela.
	///   * FERIDA -- o `Ferir` so procura `_corpo` e `_roupa`, entao ela ja passa batido. Certo: ki nao
	///     hematoma, e um hematoma pintado no brilho seria uma mancha flutuando.
	///
	/// ============================ E O QUE ELA RECEBE ============================
	/// A pose, como toda camada (o `Aplicar` escreve o `sync`), e o sumico do Oozaru -- a
	/// <see cref="Escondida"/> ja apaga TUDO quando o corpo vira criatura, sem uma linha nova.
	/// ==========================================================================================
	/// </summary>
	public void ColadasDaForma(Jandirus.Core.Forms.FormaDef? d)
	{
		_formaDasColadas = d;
		var efeitos = Jandirus.Core.Forms.Catalogo.Coladas(d);
		_efeitosDaForma480 = efeitos.Length;
		Jandirus.Core.Forms.Colada[] quero = ComAsDoCorpo(efeitos);

		// SOBRA SE DESCARTA. A lista encolhe quando a forma nova pede menos camadas que a anterior --
		// sair do Legendary (duas) pro Blue (uma) tem que APAGAR a segunda, senao a fagulha verde fica
		// grudada no divino pra sempre. E o mesmo tombo do `ussj_saved_icon` do DM, um andar acima.
		// `Descartar` MEXE NA `_camadas`, NAO NESTA. Ele e o dono da pilha de desenho e nao sabe que
		// existe uma segunda lista aqui -- entao quem tira daqui e este laco. Sem a linha de baixo o
		// node continuava na `_coladas` depois de descartado, e a proxima troca de forma tentava
		// `RemoveChild` num node que ja nao era filho: `Condition "p_child->data.parent != this"`, aos
		// montes, na primeira execucao da bancada.
		for (int i = _coladas.Count - 1; i >= quero.Length; i--)
		{
			if (IsInstanceValid(_coladas[i])) Descartar(_coladas[i]);
			_coladas.RemoveAt(i);
		}

		for (int i = 0; i < quero.Length; i++)
		{
			string caminho = ColadasDeForma.CaminhoDa(quero[i].Folha);
			var frames = FolhasPresas.Carregar(caminho);
			if (frames == null) { GD.PushWarning($"[visual] colada nao carregou: {caminho}"); continue; }

			// CAMADA MORTA SE SUBSTITUI EM VEZ DE SE REUSAR: uma troca de aparencia (`Vestir`) pode
			// derrubar nodes por baixo desta lista, e escrever num node liberado e o mesmo erro de
			// cima pelo outro lado.
			if (i < _coladas.Count && !IsInstanceValid(_coladas[i])) _coladas[i] = NovaCamada(OrdemDaColada, doPersonagem: false);
			else if (i >= _coladas.Count) _coladas.Add(NovaCamada(OrdemDaColada, doPersonagem: false));
			AnimatedSprite2D s = _coladas[i];
			s.SpriteFrames = frames;

			// ANCORADA PELOS PES, a mesma conta do `CorpoDaForma`: as folhas de hoje sao todas 32x32 e
			// a conta da zero, e ela existe pra a proxima -- de qualquer tamanho -- ja nascer alinhada.
			float alturaBase = TamanhoDoQuadro(_corpo?.SpriteFrames).Y;
			if (alturaBase <= 0) alturaBase = 32f;
			s.Offset = new Vector2(0, (alturaBase - TamanhoDoQuadro(frames).Y) * 0.5f);

			// ============================ A TINTA AQUI MULTIPLICA, E NAO SOMA ============================
			// `Modulate` e o `color = rgb(110,255,140)` do `EffectLayer.dm:32` -- na linguagem do BYOND o
			// `color` de um atom multiplica. E tem que multiplicar: a folha `god - grey` e cinza CLARO
			// (medida: 150..192 nos tres canais), e somar cor num cinza de 192 estoura tudo pro branco.
			//
			// E o oposto do que o resto desta classe faz, de proposito. Corpo, cabelo e olho somam
			// (`ICON_ADD`) porque os sprites deles sao moldes quase PRETOS -- medido: `Hair_Goku.png` e
			// preto puro no tom dominante. O DM usa as duas operacoes pelo mesmo criterio, e nao ha uma
			// resposta certa pras duas: a operacao pertence a FOLHA, nao a classe.
			//
			// BRANCO E "NAO TINGE" AQUI (multiplicar por 1 nao mexe em nada) -- ao contrario da aura,
			// onde branco APAGA a arte. As duas folhas ja coloridas passam por este ramo.
			//
			// ============================ E ESTA LINHA JA FOI ESCRITA NO VAZIO ============================
			// Tudo acima estava certo e o dono via CINZA assim mesmo: o `Personagem.gdshader` terminava em
			// `COLOR = c` e nunca lia o `COLOR` que o Godot entrega, entao o `Modulate` de toda esta pilha
			// era descartado sem um aviso. Escrever a regra nao e liga-la -- o mesmo modo de falhar do
			// corte de sigilo de BP, cuja API ficou inteira e orfa. A trava contra a volta disso mora na
			// `RoboDeForma.AsDuasContasSaoAsDoShader`, junto das outras tres do shader.
			//
			// E O CEU NAO ENTRA POR ESTE CANAL, medido depois que se suspeitou disso: o `CanvasModulate` do
			// mundo e aplicado pelo Godot DEPOIS do fragment, e nao pelo `modulate` do node (a prova, com
			// numeros, esta no fim do `Personagem.gdshader`). Ligar o canal nao pos o boneco debaixo da luz
			// do dia -- ele ja estava, desde sempre, exatamente como o cenario.
			// =========================================================================================
			s.Modulate = quero[i].Tinta is { } hexa ? new Color(hexa) : Colors.White;
		}

		Aplicar(force: true);
		Reordenar();
	}

	// =====================================================================
	// (2026-10-19) AS DUAS COLADAS QUE NAO SAO DA FORMA -- o descontrole do Mutante e a da cena
	// =====================================================================
	/// <summary>A forma que as coladas vestem agora -- guardada pra as duas de baixo acenderem e apagarem sem ninguem repetir a forma.</summary>
	private Jandirus.Core.Forms.FormaDef? _formaDasColadas;

	/// <summary>O ki deste corpo esta descontrolado -- ver <see cref="MarcarDescontrole"/>.</summary>
	private bool _descontrolado;

	/// <summary>A camada que a cena em curso veste ate a virada (`Cinematica.ColadaDaCena`), ou nula -- ver <see cref="VestirColadaDaCena"/>.</summary>
	private Jandirus.Core.Forms.Colada? _coladaDaCena;

	/// <summary>
	/// O KI DESTE CORPO ESTA DESCONTROLADO: a aura ameacadora VERMELHA do Frost Demon Mutante fica colada nele, por cima do que a forma
	/// vestir (`fd_menacing_red`, `IcerTransform.dm:166-169`; acende quando o ki trava, `icer.dm:62`, e apaga quando o controle volta,
	/// `:50`). E ESTADO DO CORPO e nao da forma -- ele recua da forma base pra 4a, pra 3a, e a aura continua ate a liberacao encher --,
	/// e por isso ela nao mora no `Catalogo.Coladas` (que responde por forma) e sim aqui, somada a ele. Quem marca e o `World`, pelo bit
	/// do `S2C.Forma` (`Protocol.MarcaDescontrolado`).
	/// </summary>
	public void MarcarDescontrole(bool sim)
	{
		if (_descontrolado == sim) return;
		_descontrolado = sim;
		ColadasDaForma(_formaDasColadas);
	}

	/// <summary>
	/// A CAMADA QUE A CENA VESTE do primeiro instante ate a virada (`Cinematica.ColadaDaCena`) -- a aura vermelha que a cena grande do
	/// descontrole poe na largada e tira no climax (`IcerTransform.dm:202`, `:256`). Nula apaga. Quem chama e a `Transformacao`.
	/// </summary>
	public void VestirColadaDaCena(Jandirus.Core.Forms.Colada? c)
	{
		if (Nullable.Equals(_coladaDaCena, c)) return;
		_coladaDaCena = c;
		ColadasDaForma(_formaDasColadas);
	}

	/// <summary>
	/// AS COLADAS DA FORMA COM AS DO CORPO POR CIMA: a do descontrole e a da cena. As duas sao a MESMA folha na mesma cor quando a cena
	/// e a do descontrole com o ki ja travado -- e ai entra uma camada so, senao a mesma aura seria desenhada duas vezes no mesmo pixel.
	/// </summary>
	private Jandirus.Core.Forms.Colada[] ComAsDoCorpo(Jandirus.Core.Forms.Colada[] daForma)
	{
		if (!_descontrolado && _coladaDaCena == null) return daForma;
		var todas = new List<Jandirus.Core.Forms.Colada>(daForma);
		if (_descontrolado) todas.Add(Jandirus.Core.Races.FormasDeFrost.ColadaDoDescontrole);
		if (_coladaDaCena is { } daCena && !todas.Contains(daCena)) todas.Add(daCena);
		return [.. todas];
	}

	/// <summary>O ki deste corpo esta marcado como descontrolado? Pra bancada.</summary>
	public bool DescontroladoDeTeste => _descontrolado;

	/// <summary>
	/// ESTA CAMADA E UMA COLADA? Derivada da lista, como o <see cref="EhSilhueta"/> e a
	/// <see cref="Escondida"/> derivam dos campos -- sem `SetMeta` novo, que e o modo de falhar calado
	/// que esta classe ja documenta em tres lugares.
	/// </summary>
	private bool EhColada(AnimatedSprite2D s)
	{
		foreach (AnimatedSprite2D c in _coladas) if (ReferenceEquals(c, s)) return true;
		return false;
	}

	/// <summary>
	/// ESTA CAMADA E UM EFEITO, OU E PARTE DO DESENHO DO CORPO?
	///
	/// ============================ A PERGUNTA QUE DIZ QUEM TEM RELOGIO PROPRIO ============================
	/// A pilha tem duas naturezas misturadas, e ate aqui so havia uma resposta pras duas:
	///
	///   PARTE DO CORPO -- cabelo, roupa, rabo, corpo-da-forma. Sao o MESMO desenho que o corpo, so que
	///   recortado em folhas. Tem que casar QUADRO A QUADRO: um quadro fora de fase e um braco no lugar
	///   errado, uma camisa no passo que a perna nao esta dando. Continuam travadas na fase do corpo.
	///
	///   EFEITO -- as coladas. Sao brilho de ki POR CIMA do boneco, nao um pedaco dele. Precisam casar
	///   so a POSE e a DIRECAO (o boneco de perfil nao pode ter a aura de frente); o QUADRO e assunto da
	///   folha delas. Andam no relogio proprio.
	///
	/// E o que o `VIS_INHERIT_ICON_STATE` do BYOND (`Overlays.dm:19`) de fato herda: o NOME DO ESTADO. O
	/// `vis_flags` nao tem nenhuma bandeira que herde INDICE DE QUADRO -- isso foi invencao nossa, e e a
	/// causa medida do slideshow (ver o bloco no `_Process`).
	///
	/// DERIVADA, e nao um `if` por ordem na pilha nem por id de node -- o mesmo idioma da
	/// <see cref="Escondida"/> e da <see cref="EhSilhueta"/>. A lista `_coladas` ja E a resposta: quem
	/// entra nela vem de `Catalogo.Coladas`, e o tipo `Colada` do Core e literalmente "efeito grudado no
	/// corpo". O <see cref="_corpoDaForma"/> NAO entra nela (ele nasce em `CorpoDaForma`, na ordem 1) --
	/// e tem que continuar nao entrando: ele e a pelagem do SSJ4 e o corpo do Oozaru, ou seja o proprio
	/// boneco, e solta-lo faria o macaco andar fora de compasso com as pernas que ele mesmo desenha.
	/// ==================================================================================================
	/// </summary>
	// A SILHUETA DE CENA E EFEITO PELA MESMA DEFINICAO: ela casa a POSE e a DIRECAO do corpo (e por
	// isso e camada e nao node solto), mas o QUADRO e da folha dela -- a `bioto2` cicla os 8 quadros
	// dela no proprio ritmo enquanto o corpo anda no dele. Travada na fase do corpo, ela ficaria presa
	// no quadro 0 durante os 28 s da cena, que e o slideshow que este bloco existe pra explicar.
	private bool EhEfeito(AnimatedSprite2D s) => EhColada(s) || ReferenceEquals(s, _silhuetaDeCena);

	// =====================================================================
	// A SILHUETA DE LUZ DA CINEMATICA -- `Efeito.SilhuetaDoCorpo`
	// =====================================================================
	/// <summary>
	/// ACIMA DE TUDO, inclusive das coladas (12).
	///
	/// No DM ela e `plane = 7` nas tres cinematicas do bio (`imperfecttrans.dm:6`,
	/// `perfecttrans.dm:6`, `DNALabs.dm:564`) -- o plano mais alto que aquele codigo usa pra alguma
	/// coisa desenhada em cima do corpo. E o que 13 faz aqui: ela e a SILHUETA DELE se reescrevendo,
	/// entao nao pode ficar debaixo de roupa, de cabelo, nem do brilho de ki.
	/// </summary>
	private const int OrdemDaSilhuetaDeCena = 13;

	private AnimatedSprite2D? _silhuetaDeCena;

	/// <summary>
	/// ACENDE (ou apaga) A SILHUETA DE LUZ QUE A CINEMATICA VESTE POR CIMA DO CORPO.
	///
	/// `null` apaga -- e apagar e o gesto do fim da cena. Ver <see cref="Jandirus.Core.Forms.Efeito.SilhuetaDoCorpo"/>
	/// sobre por que ela e um ESTADO com dois donos (o beat acende, o `Assumir` apaga) e nao um pulso.
	///
	/// ============================ ELA E CAMADA, E NAO UM NODE SOLTO ============================
	/// A alternativa era um `AnimatedSprite2D` filho do ator, como a chama da cena (`_auraGrande` da
	/// <see cref="Transformacao"/>). Nao serve: a folha e 32x32 com uma animacao POR DIRECAO
	/// (`bioto2` traz `default_*`, `bioto3` traz `walk_*`), ou seja ela e desenhada pra vestir o
	/// corpo pose por pose -- exatamente como as coladas. Fora da pilha ela nao passaria pelo
	/// `Aplicar`, e o `Escolher` (com a cadeia de substitutas que ja resolve `default_<dir>` e
	/// `walk_<dir>`) teria que ser reescrito aqui.
	///
	/// Como camada, ela ganha de graca: a direcao certa, o `sync` do relogio solto (ela e EFEITO, ver
	/// <see cref="EhEfeito"/>) e o sumico dentro do Oozaru pela <see cref="Escondida"/>.
	///
	/// ============================ E ELA NAO ENTRA NO CONTORNO ============================
	/// Pelo mesmo motivo das coladas (ver <see cref="EhSilhueta"/>): contorno e o traco de fora do
	/// LUTADOR, e isto e luz por cima dele. Pior aqui do que la, alias -- esta folha e literalmente a
	/// silhueta do corpo, entao contorna-la desenharia a borda duas vezes no mesmo pixel.
	/// </summary>
	public void SilhuetaDeCena(string? caminho)
	{
		if (string.IsNullOrEmpty(caminho))
		{
			if (_silhuetaDeCena == null) return;
			if (IsInstanceValid(_silhuetaDeCena)) Descartar(_silhuetaDeCena);
			_silhuetaDeCena = null;
			Reordenar();
			return;
		}

		if (_silhuetaDeCena != null && !IsInstanceValid(_silhuetaDeCena)) _silhuetaDeCena = null;
		_silhuetaDeCena ??= NovaCamada(OrdemDaSilhuetaDeCena, doPersonagem: false);
		Trocar(_silhuetaDeCena, caminho);

		// SEM TINTA: a folha ja e branco-ciano desenhado. `Tinta.Nenhuma` e SOMA com zero -- ver o
		// bloco do tipo `Tinta`. A camada e reciclada entre cenas, e o material (com a tinta gravada
		// nele) sobrevive; sem esta linha uma silhueta herdaria a cor da anterior.
		Tingir(_silhuetaDeCena, Tinta.Nenhuma);

		// CAMADA NOVA NASCE VISIVEL E SEM POSE. Quem escolhe a animacao e escreve o `sync` e o
		// `Aplicar` -- e sem ele a folha ficaria presa no quadro 0 de nada, exatamente o tombo que o
		// `CorpoDaForma` ja documenta logo acima.
		Aplicar(force: true);
		Reordenar();
	}

	/// <summary>A silhueta de cena acesa agora, ou nulo. Pra bancada.</summary>
	public string? SilhuetaDeCenaDeTeste =>
		_silhuetaDeCena != null && IsInstanceValid(_silhuetaDeCena)
			? _silhuetaDeCena.GetMeta("src", "").AsString() : null;

	// =====================================================================
	// (2026-10-16) A PASSAGEM -- `Efeito.Passagem`: a metamorfose que a folha ja traz desenhada
	// =====================================================================
	/// <summary>
	/// A METAMORFOSE QUE TOCA NO LUGAR DO CORPO -- o `flick(animstate, src)` da saga do Corrupted Majin (`MajinSaga.dm:455-460` e
	/// `:567`). Ver <see cref="Jandirus.Core.Forms.Efeito.Passagem"/>.
	///
	/// ============================ ELA NAO E CAMADA, E POR ISSO MORA FORA DA `_camadas` ============================
	/// A silhueta de cena (logo acima) veste o corpo pose por pose, e por isso e camada: o `Aplicar` escolhe a direcao dela. A
	/// passagem e o contrario -- UMA animacao, sem direcao (`thin_transform` e um estado so, e o corpo inteiro e ela), no relogio
	/// da CENA e nao no da folha. Dentro da `_camadas` o `Escolher` procuraria `walk_south` nela, e o compasso a faria ciclar (as
	/// quatro folhas foram convertidas com `loop`, e o `flick` toca uma vez). Fora dela, quem manda no quadro e o
	/// <see cref="AndarAPassagem"/>, e ela PARA no ultimo quadro ate a virada.
	///
	/// ENQUANTO ELA ESTA ACESA, O BONECO INTEIRO SOME (<see cref="Escondida"/>): o `flick` troca o desenho do mob inteiro pela
	/// animacao, e roupa, cabelo e olhos nao tem quadro na metamorfose.
	///
	/// A COR E A DO CORPO: o `flick` toca o `icon` do mob, que ja leva o `majin_color` somado (`:408`). A passagem copia a tinta e
	/// o brilho que o corpo base esta usando agora.
	/// </summary>
	private AnimatedSprite2D? _passagem;

	/// <summary>A animacao da passagem e quantos quadros ela tem -- lidos uma vez, no acender (o `_Process` nao fabrica `StringName`).</summary>
	private StringName? _passagemAnim;
	private int _passagemQuadros;

	/// <summary>O relogio da passagem, e quanto ela dura: o da folha, ou menos se a virada da cena vier antes.</summary>
	private double _passagemT, _passagemDur;

	/// <summary>
	/// ACENDE A PASSAGEM: a animacao <paramref name="estado"/> da <paramref name="folha"/> toca UMA vez e para no ultimo quadro.
	/// Ela dura o que a folha dura (os quadros no ritmo dela) -- ou <paramref name="teto"/>, se for menos: a cena encurtada
	/// comprime tudo pelo mesmo `k`, e a metamorfose ACELERA pra caber, em vez de ser cortada no meio.
	///
	/// Quem apaga e o <see cref="EncerrarPassagem"/>, na virada da cena (ou no `Soltar` de quem morreu no meio). Falso = a folha
	/// ou a animacao nao existe: a cena segue sem metamorfose e o corpo fica a vista, que e degradacao e nao defeito.
	/// </summary>
	public bool TocarPassagem(string folha, string estado, double teto)
	{
		EncerrarPassagem();
		if (string.IsNullOrEmpty(folha) || string.IsNullOrEmpty(estado)) return false;
		if (FolhasPresas.Original(folha) is not { } frames)
		{
			GD.PushWarning($"[visual] a passagem nao carregou: {folha}");
			return false;
		}
		var anim = new StringName(estado);
		// (2026-11-01, o pedido 218) A PASSAGEM DO SUPER MAJIN NUM QUADRO DE 64 px, sem a metade rosa cortada pela borda -- ver `PassagemSemCorte`.
		frames = PassagemSemCorte.Para(folha, anim, frames);
		int quadros = frames.HasAnimation(anim) ? frames.GetFrameCount(anim) : 0;
		if (quadros <= 0)
		{
			GD.PushWarning($"[visual] a passagem `{estado}` nao existe em {folha}");
			return false;
		}

		// O PRAZO DA FOLHA SAI DA PROPRIA FOLHA -- a soma das duracoes no ritmo dela --, e nao de um numero escrito aqui: as quatro
		// medem de 9,2 a 9,9 s, e uma reconversao do `.dmi` com outro delay mudaria a metamorfose sem ninguem tocar neste arquivo.
		double soma = 0;
		for (int i = 0; i < quadros; i++) soma += frames.GetFrameDuration(anim, i);
		double ritmo = frames.GetAnimationSpeed(anim);
		double daFolha = ritmo > 0 ? soma / ritmo : quadros * 0.1;

		var s = new AnimatedSprite2D { Name = "Passagem", Centered = true, SpriteFrames = frames, Animation = anim, Frame = 0 };
		if (_corpo is { } corpo && IsInstanceValid(corpo))
		{
			s.SelfModulate = corpo.SelfModulate;
			if (corpo.Material is ShaderMaterial m && m.Shader == ShaderTinta)
			{
				var tinta = new ShaderMaterial { Shader = ShaderTinta };
				// (2026-12-17, o pedido 419) A passagem tem outra folha e outros recortes.
				(Tinta.Do(m) with { Pele = null, Segunda = null, Bio = null }).Escrever(tinta);
				s.Material = tinta;
			}
		}
		if (!Mathf.IsEqualApprox(_porte, 1f)) PorNoPorte(s);
		AddChild(s);

		_passagem = s;
		_passagemAnim = anim;
		_passagemQuadros = quadros;
		_passagemT = 0;
		_passagemDur = Math.Max(0.1, Math.Min(daFolha, teto));
		Aplicar(force: true);   // o boneco some -- ver `Escondida`
		return true;
	}

	/// <summary>APAGA A PASSAGEM e devolve o boneco. Sem passagem acesa, nao faz nada.</summary>
	public void EncerrarPassagem()
	{
		if (_passagem == null) return;
		if (IsInstanceValid(_passagem))
		{
			RemoveChild(_passagem);
			_passagem.QueueFree();
		}
		_passagem = null;
		_passagemAnim = null;
		Aplicar(force: true);
	}

	/// <summary>O quadro da passagem pelo relogio dela -- ate o ultimo, e la fica. Ver <see cref="_passagem"/>.</summary>
	private void AndarAPassagem(double delta)
	{
		if (_passagem is not { } s) return;
		if (!IsInstanceValid(s)) { _passagem = null; return; }
		_passagemT += delta;
		int q = Math.Min(_passagemQuadros - 1, (int)(_passagemT / _passagemDur * _passagemQuadros));
		if (s.Frame != q) s.Frame = q;
	}

	/// <summary>A passagem acesa agora (a animacao), ou nulo. Pra bancada e pro robo de fotos.</summary>
	public string? PassagemDeTeste =>
		_passagem != null && IsInstanceValid(_passagem) ? _passagemAnim?.ToString() : null;

	/// <summary>O quadro em que a passagem esta, ou -1. Pra bancada.</summary>
	public int QuadroDaPassagemDeTeste => _passagem != null && IsInstanceValid(_passagem) ? _passagem.Frame : -1;

	/// <summary>(2026-11-01, o pedido 218) A largura do quadro da passagem acesa (0 = nenhuma) -- 64 na do Super Majin, ver `PassagemSemCorte`.</summary>
	public int LarguraDaPassagemDeTeste =>
		_passagem != null && IsInstanceValid(_passagem) && _passagemAnim != null ? _passagem.SpriteFrames?.GetFrameTexture(_passagemAnim, 0)?.GetWidth() ?? 0 : 0;

	/// <summary>Quantas camadas coladas estao instaladas agora. Pra bancada.</summary>
	public int ColadasDeTeste => _coladas.Count;

	/// <summary>A folha e a tinta de cada colada, como o node REALMENTE ficou. Pra bancada.</summary>
	public (string Folha, Color Tinta)[] ColadasNoCorpoDeTeste
	{
		get
		{
			var r = new List<(string, Color)>();
			foreach (AnimatedSprite2D c in _coladas)
				if (IsInstanceValid(c) && c.SpriteFrames is { } f)
					r.Add((f.ResourcePath, c.Modulate));
			return [.. r];
		}
	}

	/// <summary>
	/// O QUADRO que cada colada esta desenhando agora. Pra bancada -- ver `--diagforma`.
	///
	/// Existe porque a bancada era CEGA justo pro defeito do slideshow: ela conferia folha, tinta e pose
	/// (dados escritos no `Aplicar`) e nunca olhou o quadro andar no tempo, que e onde o defeito morava.
	/// E o mesmo buraco da tinta que passava verde no campo e saia cinza na tela.
	/// </summary>
	public int[] QuadrosDasColadasDeTeste
	{
		get
		{
			var r = new List<int>();
			foreach (AnimatedSprite2D c in _coladas) if (IsInstanceValid(c)) r.Add(c.Frame);
			return [.. r];
		}
	}

	/// <summary>A pose que cada colada esta tocando. Pra bancada -- ver `--diagforma`.</summary>
	public string[] PosesDasColadasDeTeste
	{
		get
		{
			var r = new List<string>();
			foreach (AnimatedSprite2D c in _coladas)
				if (IsInstanceValid(c)) r.Add(c.Visible ? c.Animation.ToString() : "");
			return [.. r];
		}
	}

	/// <summary>
	/// A CAMADA DE FORMA E OUTRO BICHO (o Oozaru), e nao uma pelagem -- ver
	/// <see cref="CorpoDaForma"/>. Derivado do tamanho do quadro na hora de vestir; nao e campo de
	/// catalogo nem parametro.
	/// </summary>
	private bool _criatura;

	/// <summary>Este corpo esta como CRIATURA agora? Pra bancada.</summary>
	public bool EhCriatura => _criatura;

	/// <summary>
	/// A FOLHA QUE O CORPO ESTA VESTINDO -- a da criatura quando ha uma, a pele base quando nao ha. E a
	/// CAMADA DO CORPO e nao a roupa nem o cabelo: quem pergunta quer a silhueta.
	///
	/// ============================ QUEM PERGUNTA, E POR QUE NAO DA PRA CRAVAR ============================
	/// A BANCADA DA NEBULOSA (`RoboDeNebulosa.AFolgaEDerivada`), que remede o alfa desta folha por conta
	/// propria pra cobrar que o efeito tenha chegado no mesmo numero.
	///
	/// A PROPRIA <see cref="NebulosaDaForma"/> DEIXOU DE PERGUNTAR ISTO. Ela pedia a folha do CORPO
	/// enquanto a mascara dela era uma ELIPSE ajustada a caixa do alfa; agora ela pede a
	/// <see cref="SilhuetaDesenhada"/>, que entrega o quadro VIVO de TODAS as camadas -- a folha do corpo
	/// sozinha nao tem topete de Super Saiyajin nem rabo, e eram justamente esses dois que sobravam pra
	/// fora da aura na foto do dono.
	///
	/// Sem isto o unico caminho seria cravar "a silhueta tem 16 px" num `.cs` -- que e
	/// verdade pras folhas de 32 e mentira pro macaco de 96, e o tipo de numero que este projeto ja
	/// pagou caro (`AuraObject.dm` versus `SpriteDeAura.AncoraPara`).
	///
	/// Devolve `null` enquanto o boneco nao tem folha (entre o nascimento do node e o `Vestir`), e quem
	/// chama tem que ter um fallback -- nao ha como este metodo inventar uma silhueta que ainda nao
	/// existe.
	/// ================================================================================================
	/// </summary>
	public SpriteFrames? FolhaDoCorpo
	{
		get
		{
			AnimatedSprite2D? s = _criatura && _corpoDaForma != null && IsInstanceValid(_corpoDaForma)
				? _corpoDaForma
				: _corpo;
			return s != null && IsInstanceValid(s) ? s.SpriteFrames : null;
		}
	}

	/// <summary>
	/// ============================ A SILHUETA VIVA: O QUADRO QUE CADA CAMADA ESTA DESENHANDO AGORA ============================
	/// Recheia <paramref name="saida"/> com o par (quadro, centro dele no espaco deste node) de cada
	/// camada que compoe o DESENHO DO LUTADOR. Quem pergunta e a <see cref="NebulosaDaForma"/>, pra
	/// compor a mascara que a nuvem do Ultra Instinto veste -- o dono pediu que o efeito "CONTORNE O
	/// CORPO", e contorno de corpo e a uniao do alfa das camadas, nao a caixa de uma delas.
	///
	/// ============================ QUEM ENTRA E A `EhSilhueta`, E ELA JA EXISTIA ============================
	/// A mesma pergunta que decide quem recebe o CONTORNO da forma decide quem entra aqui, e nao e
	/// coincidencia: as duas querem "o traco de fora do lutador". Entao corpo, corpo-da-forma, rabo,
	/// roupa e cabelo entram; os OLHOS e as COLADAS ficam de fora.
	///
	/// E as duas exclusoes valem por motivos diferentes:
	///   * o olho e um detalhe DENTRO da cabeca -- incluir nao mudaria um pixel do contorno e so custaria
	///     mais uma folha decodificada;
	///   * a colada NAO PODE entrar. Em Ultra Instinto as coladas sao justamente as duas folhas de aura
	///     do DM (`ui_aura` e `ui_dots`), que enchem o quadro de 32x32 quase inteiro. A mascara passaria
	///     a abracar a AURA em vez do lutador -- ou seja, voltaria a ser um retangulo folgado, que e
	///     exatamente o defeito que este canal existe pra consertar. Circular, e calado.
	///
	/// A `Visible` E QUEM CORTA O RESTO, e por isso ela e consultada em vez de uma segunda regra: e ela
	/// que a <see cref="Escondida"/> escreve, e e como o Oozaru some com o corpo de 32 por baixo dele. Um
	/// `if (_criatura)` aqui seria a terceira copia dessa decisao.
	///
	/// ============================ A LISTA E DE QUEM CHAMA ============================
	/// Ela e recheada e nao devolvida porque o chamador le isto POR QUADRO (a mascara acompanha a
	/// animacao): alocar uma lista de seis tuplas 60 vezes por segundo por corpo pra quase sempre
	/// concluir "a pose nao mudou" seria lixo puro.
	/// ==========================================================================================================
	/// </summary>
	public void SilhuetaDesenhada(List<(Texture2D Quadro, Vector2 Centro, bool Espelho, float Escala)> saida)
	{
		saida.Clear();

		foreach (AnimatedSprite2D s in _camadas)
		{
			if (!IsInstanceValid(s) || !s.Visible || !EhSilhueta(s)) continue;
			if (s.SpriteFrames is not { } f || s.Animation.IsEmpty) continue;
			if (s.Frame < 0 || s.Frame >= f.GetFrameCount(s.Animation)) continue;
			if (f.GetFrameTexture(s.Animation, s.Frame) is not { } t) continue;

			// `Centered` e sempre `true` nestas camadas (ver `NovaCamada`), entao o MEIO do quadro cai
			// em `Position + Offset` -- e o `Offset` e quem ancora folha de tamanho estranho pelos pes
			// (ver `Ancorar` e a linha do `_corpoDaForma`). Somar os dois e o que faz o macaco de 96
			// cair no lugar certo sem ninguem repetir a conta la.
			// (2026-12-23, o pedido 481) e se ele sai ESPELHADO: o rabo dos quadros do oeste (ver `Geracoes480.EncaixeDaCauda`).
			// (2026-12-23, o pedido 482) e em que ESCALA: o corpo pequeno, o grande e o gigante
			saida.Add((t, s.Position + s.Offset * s.Scale, s.FlipH, s.Scale.Y));
		}
	}

	/// <summary>
	/// O tamanho do quadro desta folha, em pixels. Pega o primeiro quadro da primeira animacao:
	/// todo `.tres` do pipeline sai de um `.dmi`, e um `.dmi` tem UM tamanho de icone -- nao ha
	/// folha com quadros de tamanhos diferentes.
	///
	/// `internal` porque a <see cref="Transformacao"/> pergunta o mesmo: o buraco que ela abre no
	/// meio do sorteio das pedras e o retangulo DESENHADO do corpo (ver `TilesEmVolta`), e um
	/// segundo "quanto mede este boneco" escrito la seria a mentira de sempre -- 32 e verdade pras
	/// folhas normais e mentira pro macaco de 96.
	/// </summary>
	internal static Vector2 TamanhoDoQuadro(SpriteFrames? f)
	{
		if (f == null) return Vector2.Zero;
		foreach (StringName a in f.GetAnimationNames())
			if (f.GetFrameCount(a) > 0 && f.GetFrameTexture(a, 0) is { } t) return t.GetSize();
		return Vector2.Zero;
	}

	/// <summary>
	/// ESTA CAMADA ESTA APAGADA PELA FORMA? A unica autoridade sobre isso -- consultada pelo
	/// <see cref="Aplicar(AnimatedSprite2D, string?, bool)"/>, que e o unico lugar que liga camada.
	///
	/// Duas regras, e as duas vem do DM:
	///
	///   * **CRIATURA ENGOLE TUDO.** `Oozaru.dm:123-125` faz `overlayList.Remove(overlayList)` e
	///     `RemoveHair()` antes de trocar o icone: o Oozaru nao veste nada. La as camadas sao
	///     GUARDADAS (`storedoverlays`) e devolvidas no DeBuff -- e o proprio original tem um
	///     comentario sobre o que acontece se alguem relogar no meio. Aqui elas so ficam
	///     invisiveis: nao ha o que guardar, e reverter e apagar um `bool`.
	///
	///   * **O RABO SAI PRA QUEM DESENHA O PROPRIO RABO.** O `saiyan4body` ja tem rabo desenhado
	///     (`supersaiyanbuff.dm:245`), e o macaco tem o dele; deixar o de 32 px por cima da dois.
	///
	/// ============================ E ISTO ERA "QUALQUER CORPO DE FORMA" ============================
	/// A regra do rabo perguntava so se HAVIA camada de forma, o que dava o mesmo resultado enquanto
	/// as unicas folhas eram a do SSJ4 e a do macaco -- as duas com rabo desenhado. O corpo
	/// MUSCULOSO quebrou isso: ele e o corpo da raca inchado, humano e SEM rabo nenhum, e um
	/// Saiyajin em Grade 2 ou Legendary sairia sem cauda. Pior: sem cauda ele nao vira Oozaru, e o
	/// Oozaru e a porta do SSJ4 -- um detalhe de desenho apagaria um degrau da escada.
	///
	/// CaudaNaFolha480 distingue a pelagem da copia das folhas com cauda incorporada.
	/// A visibilidade, a ordem e a tinta usam a mesma decisao.
	/// ============================================================================================
	///
	/// O CORPO ESCONDIDO CONTINUA MANDANDO NA POSE: quem escolhe a animacao e o `_corpo` (ver
	/// `Aplicar(bool)`), e ele nao precisa estar visivel pra isso -- o macaco anda no compasso do
	/// corpo que esta por baixo dele. Apagar o `_corpo` de verdade obrigaria a eleger outro condutor.
	/// </summary>
	private bool Escondida(AnimatedSprite2D s, bool noRetrato = false)
	{
		// (2026-10-16) A PASSAGEM ACESA E O CORPO INTEIRO -- o `flick` do DM troca o desenho do mob pela metamorfose. Ver `_passagem`.
		if (_passagem != null) return true;
		// (2026-10-18) O BEBE NAO VESTE NADA -- o dono: *"na forma de bebe eles so vao ser o sprite sem overlay"*. O corpo ja e a folha do
		// bebe (`VisualCatalog.CorpoSprite`); some a roupa e o cabelo da criacao, o que ele usa, o rabo, os olhos de gente (a folha traz o
		// rosto) e o corpo e as coladas de forma. A AUREOLA FICA: ela nao e roupa, e o aviso de que o corpo esta morto.
		if (_ficha is { Bebe: true } && !BebeVesteTudoDeTeste) return !ReferenceEquals(s, _corpo) && !ReferenceEquals(s, _aureola);
		// (2026-10-20) O NEO TUFFLE NO PROPRIO CORPO E CARECA E SEM OS OLHOS DE GENTE: a folha do Baby (`VisualCatalog.CorpoSprite`) ja traz a
		// cabeca e o rosto dele. O dono: *"como neotuffle ele n tem cabelo, ele fica careca"*. A ROUPA DA CRIACAO CONTINUA POR CIMA, e o que ele
		// usa tambem -- escolha do dono no mesmo dia, ao contrario do bebe.
		if (_ficha is { CorpoDoTuffle: true } && !TuffleComCabeloDeTeste && (ReferenceEquals(s, _cabelo) || ReferenceEquals(s, _olhos))) return true;
		// (2026-12-20, o pedido 473) A pose ja tem olhos brancos e boca. O tronco musculoso parado cobriria os bracos.
		// (2026-12-23, o pedido 481) O retrato da barra mostra o corpo em pe, entao ele nao perde os olhos nem o tronco enquanto o corpo grita.
		if (_emEnrage && !(noRetrato && !RetratoGritaDeTeste) && (ReferenceEquals(s, _olhos)
			|| (ReferenceEquals(s, _corpoDaForma) && _simboloDoCorpo == Jandirus.Core.Forms.CorpoDeForma.Musculoso && !Bulk480))) return true;
		if (ReferenceEquals(s, _corpoDaForma)) return false;
		// (2026-10-16) O CORPO DE BAIXO SOME quando o corpo da forma o substitui (o Kid Boo da Forma Pura) -- sem isto eram dois corpos,
		// um em cima do outro. Ver `Catalogo.CorpoDaFormaEscondeOBase`.
		if (ReferenceEquals(s, _corpo) && CorpoDaFormaSubstitui) return true;
		if (_criatura) return true;
		if (ReferenceEquals(s, _cabelo) && _cabeloCoberto442 && !SemCima481) return true;   // (2026-12-23, o pedido 481) o capacete saiu com a forma
		if (ReferenceEquals(s, _olhos)) return !CorpoComRosto;
		return ReferenceEquals(s, _rabo)
			&& CaudaNaFolha480;
	}

	/// <summary>DEFEITO INJETADO (`--geracoes480`): o retrato perde os olhos junto com o corpo que grita. Falso em jogo, sempre.</summary>
	internal static bool RetratoGritaDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (`--diagbebe`): o bebe volta a vestir o que a ficha manda -- a roupa, o cabelo e os olhos de gente por cima da
	/// folha do bebe. Falso em jogo, sempre.
	/// </summary>
	public static bool BebeVesteTudoDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (`--diagtuffle`): o Neo Tuffle no proprio corpo volta a vestir o cabelo e os olhos de gente da ficha por cima da folha
	/// do Baby. Falso em jogo, sempre.
	/// </summary>
	public static bool TuffleComCabeloDeTeste;

	/// <summary>
	/// O CORPO QUE ESTE BONECO VESTE AGORA DESENHA UM ROSTO? -- e a pergunta que apaga os olhos da
	/// larva do bio-androide, e de qualquer corpo que nao seja de uma pessoa.
	///
	/// ============================ QUEM RESPONDE E O CORE, E SAO DUAS PERGUNTAS PORQUE HA DUAS FOLHAS ============================
	/// A camada de olhos e INCONDICIONAL (`Vestir` a cria sempre que o catalogo tem a folha, e o
	/// `visual.json` tem uma so, global -- nao ha tabela por raca como o `SemCabelo`), e a unica
	/// autoridade que apagava camada era a `_criatura`, derivada da ALTURA do quadro. A larva e 32x32
	/// como todo mundo, entao passava por baixo dela e as pupilas ficavam flutuando sobre a barata --
	/// que e literalmente a foto que o dono mandou.
	///
	/// O CORPO DE FORMA MANDA QUANDO EXISTE, porque e ele que esta na tela: um bio na Super Perfeita
	/// veste a `Bio Android 4`, que tem rosto, por cima de um corpo perfeito que tambem tem. Sem
	/// camada de forma quem responde e a ficha (o degrau do bio mora em `Appearance.Corpo`, como o
	/// corpo de qualquer raca -- ver `Races.BioAndroids.Corpos`).
	///
	/// FICHA NULA = TEM ROSTO. E o boneco que ainda nao se vestiu (a previa da criacao monta um antes
	/// de haver aparencia), e o lado certo do erro: uma camada a mais some no quadro seguinte, uma
	/// camada apagada por engano some pra sempre.
	/// ======================================================================================================================
	/// </summary>
	private bool CorpoComRosto =>
		_olhosForcados ?? (_corpoDaForma != null && IsInstanceValid(_corpoDaForma)
			? Jandirus.Core.Forms.Catalogo.FolhaTemRosto(_simboloDoCorpo)
			: _ficha == null || VisualCatalog.CorpoTemRosto(_ficha, _racaDaFicha));

	private bool? _olhosForcados;

	/// <summary>
	/// ============================ O DEFEITO DA CAMADA DE OLHOS, INJETAVEL ============================
	/// **NULO EM JOGO, SEMPRE** -- ninguem alem da bancada escreve aqui, e com nulo o `??` acima
	/// devolve a regra do Core sem mudar um bit do que a producao faz.
	///
	/// Ele existe porque a pergunta do dono e de PIXEL e nao de bandeira: *"os bio androides o OLHO
	/// FICA VOANDO na forma de BARATA"*. A bancada que ja media isto perguntava ao node
	/// (<see cref="OlhosVisiveisDeTeste"/>) se a camada estava ligada -- que e a licao que esta casa
	/// tem escrita como *"uniform escrito nao e pixel desenhado"*. Duas fotos do MESMO quadro, uma com
	/// a regra e outra sem, medem a outra metade: **quantos pixels da tela sao o olho**. Zero delas
	/// prova que a barata esta limpa; um numero maior que zero na foto forcada prova que o desenho
	/// REALMENTE chegaria ali -- ou seja, que o conserto esta fazendo trabalho e nao decorando.
	///
	///   `true`  -- forca os olhos ACESOS: e literalmente o defeito que o dono fotografou;
	///   `false` -- forca APAGADOS: o defeito OPOSTO, um port que perdeu a camada de olhos inteira;
	///   `null`  -- producao.
	///
	/// ============================ E ELE **NAO** PASSA PELO `Aplicar`, E ISSO CUSTOU UMA RODADA ============================
	/// A primeira versao chamava `Aplicar(force: true)` -- que e o que o resto da classe faz pra
	/// reavaliar camada. So que ele nao reavalia: ele REINICIA. `_relogio = 0`, `Stop()` e `Frame = 0`
	/// em TODAS as camadas, o que joga o corpo inteiro pro primeiro quadro do ciclo de animacao.
	///
	/// Numa bancada que compara dois quadros consecutivos isso e catastrofico e **silencioso**: a
	/// rodada saiu com "forcando ACESO muda 56 px" num corpo humano cuja producao JA desenha os olhos
	/// -- e os 56 px eram o corpo inteiro voltando ao quadro 0, nao olho nenhum. A medida ficou
	/// vermelha dizendo a coisa errada, que e melhor que ficar verde dizendo a coisa errada, mas so.
	///
	/// Aqui so a camada de olhos e tocada, e so o `Visible` dela.
	/// ==================================================================================================================
	/// </summary>
	public bool? OlhosForcadosDeTeste
	{
		get => _olhosForcados;
		set
		{
			if (_olhosForcados == value) return;
			_olhosForcados = value;
			if (_olhos != null && IsInstanceValid(_olhos) && _olhos.SpriteFrames != null)
				_olhos.Visible = !Escondida(_olhos);
		}
	}

	/// <summary>Os olhos estao desenhados neste instante? Pra bancada -- ver <see cref="CorpoComRosto"/>.</summary>
	public bool OlhosVisiveisDeTeste =>
		_olhos != null && IsInstanceValid(_olhos) && _olhos.Visible;

	/// <summary>
	/// O MACACO CRESCE, E ISSO E DO DM. `Oozaru.dm:141-149`:
	///
	///     container.transform = matrix().Scale(1/5, 1/5)
	///     animate(container, transform = null, time = 10, alpha = 255, icon = targicon)
	///
	/// O corpo encolhe a 20% e volta ao normal em 10 tiques (**1,0 s** -- o `time` do `animate` do
	/// BYOND tambem e decissegundo, ver `Jandirus.Core.TempoDoDm`) JA com o icone
	/// trocado. Sem isso o lutador de 32 px vira um bicho de 96 px em um quadro -- e um salto de
	/// tres vezes num quadro nao le como transformacao, le como o sprite errado ter carregado.
	///
	/// MORA AQUI E NAO NA CINEMATICA de proposito: quem instala uma criatura ganha o crescimento
	/// por qualquer caminho -- a cena, a bancada, e o dia em que alguem chegar numa zona onde ja ha
	/// um Oozaru. A cena manda no que vem ANTES (aura e tremor); o corpo manda no proprio corpo.
	///
	/// ESCALA O NODE INTEIRO, como o `container.transform` do DM escala o mob inteiro. As camadas
	/// escondidas vao junto e nao custam nada; a aura e os raios sao IRMAOS deste node e nao
	/// encolhem -- o que e certo, porque a aura da cena ja apagou no mesmo instante.
	/// </summary>
	private void Crescer()
	{
		PararCrescimento();

		// FORA DA ARVORE NAO HA TWEEN (o `CreateTween` do Godot exige o node dentro dela), e sair
		// SEM TOCAR na escala e o certo: a previa da criacao e a tela de selecao montam um
		// `CharacterVisual` com `Scale = 5` pra caber no painel, e reescrever 1 aqui encolheria o
		// boneco daquelas telas por um caminho que nao tem nada a ver com elas.
		if (!IsInsideTree()) return;

		Scale = Vector2.One * EscalaInicialDaCriatura;
		_crescimento = CreateTween();
		_crescimento.TweenProperty(this, "scale", Vector2.One, SegundosCrescendo)
					.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
	}

	/// <summary>O `Scale(1/5,1/5)` do DM.</summary>
	private const float EscalaInicialDaCriatura = 0.2f;

	/// <summary>
	/// Os `time = 10` tiques do DM. Estava `10.0/12.0` (0,83 s) pela leitura errada da unidade:
	/// tique do BYOND e DECISSEGUNDO, entao sao 1,0 s. Ver <see cref="Jandirus.Core.TempoDoDm"/>.
	/// </summary>
	private const double SegundosCrescendo = 10 / Jandirus.Core.TempoDoDm.TiquesPorSegundo;

	/// <summary>
	/// Corta o crescimento e devolve o tamanho normal.
	///
	/// CHAMADO TAMBEM AO TIRAR a camada, e nao so ao repor: sem isto, sair do Oozaru no meio do
	/// crescimento (KO, rabo cortado, o prazo da forma) deixaria o tween vivo mexendo na escala de
	/// um corpo que ja voltou ao normal -- o jogador ficaria minusculo por um instante, ou preso
	/// no tamanho em que estava quando a forma caiu.
	/// </summary>
	private void PararCrescimento()
	{
		if (_crescimento == null) return;   // ninguem mexeu na escala: nao ha o que devolver

		if (IsInstanceValid(_crescimento) && _crescimento.IsValid()) _crescimento.Kill();
		_crescimento = null;
		Scale = Vector2.One;
	}

	private Tween? _crescimento;

	/// <summary>
	/// TROCA O SPRITE DO CABELO PELA VARIANTE DA FORMA. Sufixo vazio volta ao normal.
	///
	/// Guarda o penteado base pra poder VOLTAR: sem isso, reverter deixaria o jogador com o cabelo
	/// de Super Saiyajin pra sempre -- o mesmo tombo que o `ussj_saved_icon` do DM documenta ter
	/// levado com o corpo do USSJ.
	///
	/// Quando o penteado nao tem variante, `CabelosDeForma.De` devolve nulo e aqui NAO se mexe: o
	/// cabelo normal fica e so recebe a tinta. Cabelo sem variante nunca some.
	///
	/// ============================ E DEVOLVE **SE A FORMA GANHOU ARTE PROPRIA** ============================
	/// Nao "se trocou de sprite": um jogador que ja estava com o cabelo da forma recebe `true` de novo,
	/// e um que voltou ao penteado normal recebe `false` mesmo tendo mexido no node. A pergunta que o
	/// `ModoDoCabelo.TrocarOuTingir` faz e sobre o RESULTADO ("este boneco esta com a arte do Ultra
	/// Instinct?"), e nao sobre o evento -- se fosse sobre o evento, reafirmar a mesma forma duas vezes
	/// (o que o `Loop` do buff faz o tempo todo) acenderia a prata por cima da arte na segunda.
	/// ==================================================================================================
	/// </summary>
	public bool CabeloDaForma(string sufixo)
	{
		if (_cabelo == null || !IsInstanceValid(_cabelo)) return false;
		_cabeloBase ??= _cabeloAtual;

		// O `_fusao` ENTRA AQUI e nao num ramo proprio: a pergunta continua sendo "qual sprite esta
		// forma usa neste corpo", e a fusao e um fato DO CORPO -- do mesmo tipo que o `_feminina`, que ja
		// escolhe entre `Hair_SSj4` e `Hair_SSJ4Female` na mesma linha. Ver `CabelosDeForma.Universal`.
		//
		// E ELE ENTRA COMO `bool` DE PROPOSITO, mesmo tendo virado tipo: a FOLHA nao depende do tipo de
		// fusao -- toda fusao em SSJ4 usa a cabeca do Gogeta. O que a correcao do dono separou foi a COR
		// (ver `Fusao.TintaDoCabeloDaFusao`), e passar o tipo aqui sugeriria uma escolha que nao existe.
		string? variante = VarianteDoCabelo(sufixo, _formaVestida);
		string? alvo = variante ?? _cabeloBase;
		// (2026-12-20, o pedido 477) Usar o pedido da forma, nao o nome do PNG compartilhado.
		// SSjFP conserva as cores anteriores. Maestria nao troca o sufixo dos demais.
		var (ouro, dominado) = TomDaForma481(sufixo, _formaVestida, variante);
		if (alvo == null || (alvo == _cabeloAtual && _ouro477 == ouro && _dominado480 == dominado && _cinzaFusao480 == MatizDaFusao480(alvo))) return variante != null;

		TrocarCorte477(alvo, ouro, dominado);
		_cabeloAtual = alvo;
		// (2026-12-18, o pedido 449) Quem pede a folha avulsa tambem troca a mascara ao trocar de penteado.
		if (Jandirus.Core.Forms.Catalogo.ModoDoCabelo(_formaVestida) == Jandirus.Core.Forms.ModoDoCabelo.Base)
			Tingir(_cabelo, BaseDaFicha(CamadaTingida.Cabelo));

		// MESMO MOTIVO DO CORPO DA FORMA: `Trocar` troca a FOLHA sem tocar em `Animation`, `Frame`
		// nem no meta `sync`. Como o beat da cinematica pisca o cabelo varias vezes, sem esta linha
		// o cabelo saia andando sozinho enquanto o resto do corpo estava parado.
		Aplicar(force: true);
		return variante != null;
	}

	/// <summary>
	/// A folha de penteado que este sufixo da a ESTE corpo, ou nulo quando o penteado dele nao tem variante (ou o
	/// sufixo e vazio). O penteado e o BASE, e nao o que esta na cabeca agora: ver <see cref="CabeloDaForma"/>.
	/// </summary>
	private string? VarianteDoCabelo(string sufixo, Jandirus.Core.Forms.FormaDef? forma) =>
		string.IsNullOrEmpty(sufixo) ? null : (Novo480 ? Cabelos480.Variante(_cabeloBase, sufixo) : null)
			?? Cabelos449.DaForma(_cabeloBase, sufixo, forma)
			?? CabelosDeForma.De(_cabeloBase ?? _cabeloAtual, sufixo, _feminina, _fusao != null);

	private static (bool Ouro, bool Dominado) TomDaForma481(string sufixo, Jandirus.Core.Forms.FormaDef? forma, string? variante) =>
		(sufixo.Length > 0 && (forma?.Id switch
		{
			"ssj1" => sufixo == "SSj",
			"grade2" or "grade3" or "ssj2" or "ssj3" => true,
			_ => false
		}) && (variante != null || Jandirus.Core.Forms.Catalogo.CorDoCabeloSemArte(forma) != null),
		sufixo == "SSjFP" && forma?.Id == "ssj1" && Cabelos480.Novo(variante));

	// (2026-12-20, o pedido 477) Mesmo caminho, outra paleta ao dominar ou perder o dominio.
	private bool _ouro477, _ouroCauda480, _dominado480, _cinzaFusao480;

	private bool MatizDaFusao480(string? caminho) =>
		_fusao != null && Novo480 && Cabelos480.Novo(caminho) && caminho!.GetFile().GetBaseName() is "Vegito_SSj" or "Vegito_SSj2"
		&& Jandirus.Core.Forms.Catalogo.CorDoCabelo(_formaVestida) != null;
	// (2026-12-22, o pedido 481) `_cabeloBase` e `_cabeloAtual` guardam o corte. A folha dele muda com a cabeca que esta na tela.
	private string FolhaDoCorte480(string caminho) => Cabelos480.Encaixar(caminho, Novo480, RoupaPequena480);

	private void TrocarCorte477(string caminho, bool ouro, bool dominado = false)
	{
		if (_cabelo == null) return;
		bool restaurar = _ouro477;
		caminho = FolhaDoCorte480(caminho);
		_ouro477 = ouro;
		_dominado480 = dominado;
		_cinzaFusao480 = !ouro && !dominado && MatizDaFusao480(caminho);
		if (Cabelos480.Novo(caminho))
		{
			Trocar(_cabelo, caminho, ouro ? Cabelos480.Plano.Ouro : dominado ? Cabelos480.Plano.Dominio : _cinzaFusao480 ? Cabelos480.Plano.Luz : Cabelos480.Plano.Arte);
			return;
		}
		Trocar(_cabelo, caminho);
		if ((ouro || restaurar) && FolhasPresas.Carregar(caminho) is { } fonte)
			_cabelo.SpriteFrames = ouro ? Cabelos449.ComOuro477(caminho, fonte) : fonte;
	}

	private string? _cabeloBase, _cabeloAtual;

	/// <summary>
	/// O corpo e feminino? So o cabelo de SSJ4 usa isto -- ele tem arquivo proprio pra cada
	/// (`Hair_SSj4` / `Hair_SSJ4Female`), e nao e o mesmo desenho espelhado.
	/// </summary>
	private bool _feminina;

	/// <summary>
	/// ESTE CORPO DOMINOU A FORMA EM QUE ESTA (maestria 100%). So o cabelo usa isto -- e so o
	/// Super Saiyajin comum, que aos 100% troca a folha `SSj` pela `SSjFP` (o Grade 4).
	///
	/// ============================ POR QUE CAMPO, E NAO PARAMETRO ============================
	/// Irmao do <see cref="_feminina"/> logo acima, e pelo mesmo motivo: e um fato do CORPO, nao da
	/// chamada. Quem sabe do dominio e o <see cref="World"/> (o bit chega no `S2C.Forma`), mas quem
	/// veste o cabelo tambem e a <see cref="Transformacao"/> -- o beat que PISCA o cabelo durante a
	/// cinematica chama o `VestirCabeloDaForma` varias vezes, de dentro do tocador, sem nenhum
	/// caminho ate o pacote. Um parametro obrigaria a cena inteira a carregar o fato so pra
	/// devolve-lo intacto no fim.
	/// ===================================================================================
	/// </summary>
	private bool _dominouAForma;

	/// <summary>
	/// Diz a este corpo que ele dominou (ou nao) a forma que vai vestir. Chamar ANTES do
	/// <see cref="VestirCabeloDaForma"/> -- ver <see cref="_dominouAForma"/>.
	/// </summary>
	public void MarcarFormaDominada(bool sim) => _dominouAForma = sim;

	/// <summary>
	/// DE QUE FUSAO ESTE CORPO E (nulo = nao e fusao). So o cabelo usa isto, e por uma regra do dono:
	/// *"o ssj4 (e suas variantes) quando esta na fusao potara, o cabelo nao fica vermelho e sim na cor
	/// normal de cabelo q seria se n fosse uma fusao, so a fusao metamoro/danca q muda a cor do cabelo no
	/// ssj4"*.
	///
	/// **ERA UM `bool`.** Enquanto a regra era "TODA fusao pinta", saber que o corpo era fusao respondia
	/// tudo; com Danca e Potara divergindo, o que o desenho precisa e o TIPO. Ele vem do servidor no
	/// `S2C.PeerLook` (ver `GameServer.TrocarAparencias`) e chega aqui pelo `World._fusaoDaZona`.
	///
	/// ============================ POR QUE CAMPO, E NAO PARAMETRO ============================
	/// Irmao do <see cref="_dominouAForma"/> e do <see cref="_feminina"/>, e pelo motivo escrito la: e um
	/// fato do CORPO e nao da chamada. Quem sabe da fusao e o `World` (o bit chega no `S2C.PeerLook`),
	/// mas quem veste o cabelo tambem e a <see cref="Transformacao"/> -- o beat que PISCA o cabelo
	/// durante a cinematica chama o <see cref="VestirCabeloDaForma"/> varias vezes, de dentro do tocador,
	/// sem nenhum caminho ate o pacote. Um parametro obrigaria a cena inteira a carregar o fato so pra
	/// devolve-lo intacto no fim.
	/// ===================================================================================
	/// </summary>
	private Jandirus.Core.Social.TipoDeFusao? _fusao;

	/// <summary>
	/// Diz a este corpo de que fusao ele e (ou que deixou de ser uma). Chamar ANTES do
	/// <see cref="VestirCabeloDaForma"/> -- ver <see cref="_fusao"/>.
	/// </summary>
	public void MarcarFusao(Jandirus.Core.Social.TipoDeFusao? tipo)
	{
		if (_fusao == tipo) return;
		_fusao = tipo;
		if (_efeitosDaForma480 > 0) Reordenar();
	}

	/// <summary>Este corpo esta marcado como fusao? Pra bancada -- ver `--diagforma`.</summary>
	public bool EhFusaoDeTeste => _fusao != null;

	/// <summary>De que fusao este corpo esta marcado, ou nulo. Pra bancada -- ver `--diagfusaolook`.</summary>
	public Jandirus.Core.Social.TipoDeFusao? TipoDeFusaoDeTeste => _fusao;

	/// <summary>
	/// O SERVIDOR ESTA DIRIGINDO ESTE CORPO? (a furia lendaria, o Oozaru sem controle, ou o que vier
	/// depois). So o OLHO usa isto -- ver `Catalogo.CorDoOlho(d, semRedeas)`.
	///
	/// CAMPO E NAO PARAMETRO, pelo mesmo motivo do <see cref="_dominouAForma"/> logo acima: e um fato
	/// do CORPO e nao da chamada, e quem veste o cabelo tambem e a cinematica, que nao tem caminho ate
	/// o pacote.
	/// </summary>
	private bool _semRedeas;

	/// <summary>
	/// A FORMA QUE ESTE CORPO ESTA VESTINDO. Guardada por UM motivo: a posse muda no MEIO da forma, e
	/// o olho tem que responder na hora sem esperar a proxima transformacao.
	///
	/// ============================ POR QUE NAO SE REVESTE TUDO DE NOVO ============================
	/// O caminho obvio pra "a posse mudou, redesenha" seria o `World` chamar `VestirAFormaSemCena` de
	/// novo. Ele erraria feio num caso: quem esta em OOZARU tem a escada na BASE (o `Apeshit` reverte
	/// a forma antes de chamar a fera), entao revestir a "forma atual" arrancaria o corpo do macaco no
	/// instante em que ele perdesse o controle -- que e exatamente quando isso acontece.
	///
	/// A posse muda UMA coisa no desenho, e e esta classe que sabe qual. Guardar a forma e repintar so
	/// o olho e a diferenca entre um redesenho e um efeito colateral.
	/// ========================================================================================
	/// </summary>
	private Jandirus.Core.Forms.FormaDef? _formaVestida;

	/// <summary>
	/// Diz a este corpo quem o esta dirigindo, e REPINTA o olho na hora.
	///
	/// Chamada de dois lugares, e os dois sao necessarios: o funil que veste a forma (pra o corpo que
	/// NASCE ja possuido -- quem entra numa zona onde alguem esta em furia) e o snapshot (pra a
	/// virada, que acontece com o boneco parado na tela). Ver `World.AoMudarPosse`.
	/// </summary>
	public void MarcarSemRedeas(bool sim)
	{
		_semRedeas = sim;
		TingirOlhos(CorDoOlho481(_formaVestida) is { } co
			? new Color(co) : null);
	}

	/// <summary>Qual sprite de cabelo esta vestido agora. Pra bancada.</summary>
	public string CabeloDeTeste => _cabeloAtual ?? "";

	/// <summary>
	/// ESTE CORPO TEM CABELO? Pra bancada.
	///
	/// Um teste de "o cabelo doura" num personagem CARECA passa sem provar nada -- nao ha o que
	/// dourar. Por isso a bancada nasce com o cabelo do Goku e confere isto antes.
	/// </summary>
	public bool TemCabeloDeTeste => _cabelo != null && IsInstanceValid(_cabelo) && _cabelo.SpriteFrames != null;

	/// <summary>Para a bancada, informa a visibilidade da camada de cauda.</summary>
	public bool RaboVisivelDeTeste => _rabo == null || !IsInstanceValid(_rabo) || _rabo.Visible;

	/// <summary>
	/// A TINTA ARMADA NO CABELO AGORA, e o MODO dela (0 = soma, 1 = matiz). Nula quando este corpo
	/// nao tem cabelo.
	///
	/// Lida do material pelo mesmo motivo do <see cref="ContornoNoMaterialDeTeste"/>: um campo diria o
	/// que foi PEDIDO, e so o uniform diz o que esta desenhado. E o modo vem junto porque a diferenca
	/// entre o Beast certo e o Beast dourado-lavado E o modo -- medir so a cor aprovaria os dois.
	/// </summary>
	public (Vector3 Tinta, int Modo)? TintaDoCabeloDeTeste =>
		_cabelo is { } cbt && IsInstanceValid(cbt) && cbt.Material is ShaderMaterial mct
			? (mct.GetShaderParameter("tinta").AsVector3(), mct.GetShaderParameter("tinta_modo").AsInt32())
			: null;

	/// <summary>
	/// A TINTA ARMADA NO RABO AGORA -- nula quando este corpo nao tem rabo.
	///
	/// Mesmo motivo da irma de cima, e aqui ele tem nome: o comentario do <see cref="PintarRabo"/>
	/// descreve um defeito em que a tinta fica ARMADA num node escondido "pra quando ele voltar a
	/// aparecer, no reverter". Um campo guardado diria o que foi pedido; so o uniform diz o que vai
	/// reaparecer.
	/// </summary>
	public Vector3? TintaDoRaboDeTeste =>
		_rabo is { } rb && IsInstanceValid(rb) && rb.Material is ShaderMaterial mr
			? mr.GetShaderParameter("tinta").AsVector3()
			: null;

	/// <summary>
	/// ============================ TODA CAMADA, COM O SPRITE VIVO. SO PRA BANCADA ============================
	/// As duas propriedades acima respondem por UMA camada cada, e as duas devolvem um VALOR -- o que o C#
	/// escreveu no uniform. Isso basta pra "a cor pedida chegou", e nao basta pra duas perguntas que o
	/// relato do dono (*"parece q tem algo pintando o cabelo, e o rabo, de pretos"*) obrigou a fazer:
	///
	///   1. **o PAR.** `tinta` sozinha nao descreve o desenho: `(0,0,0)` em SOMA e a arte intacta e
	///      `(0,0,0)` em MATIZ e preto chapado. Quem pergunta "ha alguma camada em matiz com preto?"
	///      precisa varrer TODAS elas -- inclusive as que nao tem propriedade propria (roupa, corpo de
	///      forma, colada), que sao justamente as que ninguem olha.
	///   2. **o PIXEL.** Ler o uniform nao ve o shader. A causa daquele relato foi uma linha do
	///      `.gdshader` elevando a folha ao quadrado, com os uniformes todos certos -- e nenhuma leitura
	///      de uniform, de qualquer camada, teria mudado de valor. Pra fotografar o que SAI e preciso o
	///      sprite vivo: a folha, o quadro e o material, os tres que o jogo esta desenhando agora.
	///
	/// Por isso aqui volta o NODE e nao um valor. A bancada (`RoboDeForma.ACorQueSaiNaTela`) monta um
	/// `SubViewport` com uma copia que compartilha ESTE material e ESTA folha, e mede o resultado.
	///
	/// So leitura: escrever no material devolvido mexeria no personagem de verdade.
	/// ==================================================================================================
	/// </summary>
	public (string Nome, AnimatedSprite2D Sprite)[] CamadasDeTeste()
	{
		var fora = new List<(string, AnimatedSprite2D)>();
		void Uma(string nome, AnimatedSprite2D? s)
		{
			if (s != null && IsInstanceValid(s)) fora.Add((nome, s));
		}

		Uma("corpo", _corpo);
		Uma("corpodaforma", _corpoDaForma);
		Uma("rabo", _rabo);
		for (int i = 0; i < _roupa.Count; i++) Uma($"roupa{i}", _roupa[i]);
		for (int i = 0; i < _coladas.Count; i++) Uma($"colada{i}", _coladas[i]);
		Uma("cabelo", _cabelo);
		Uma("olho", _olhos);
		return [.. fora];
	}

	/// <summary>
	/// AS CAMADAS QUE ESTAO NA TELA AGORA -- as da <see cref="CamadasDeTeste"/> que o motor desenha (`IsVisibleInTree`: o boneco escondido
	/// inteiro, como os pedacos do Majin o escondem, apaga todas). Pra bancada -- o dono: *"quando tiver na regeneraçao de morte, o
	/// sprite do olho e overlays (roupa etc) vao sumir"*.
	/// </summary>
	public string[] CamadasAcesasDeTeste() => [.. CamadasDeTeste().Where(c => c.Sprite.IsVisibleInTree()).Select(c => c.Nome)];

	/// <summary>
	/// (2026-12-06, o pedido 304) O QUE ESTA ARMADO NA SOBRANCELHA do corpo e do corpo da forma: o modo (0 nada, 1 a cor do cabelo, 2 a
	/// pele), a cor e se a mascara no material e a da folha que a camada veste AGORA -- lido do material, pelo motivo do
	/// `TintaDoCabeloDeTeste`. Nulo sem a camada. So pra bancada.
	/// </summary>
	public (int Modo, Vector3 Cor, bool MascaraDaFolha)? SobrancelhaDeTeste => ArmadaDeTeste(_corpo, FolhaVestidaNoCorpo);

	public (int Modo, Vector3 Cor, bool MascaraDaFolha)? SobrancelhaDaFormaDeTeste => ArmadaDeTeste(_corpoDaForma, FolhaVestidaNaForma);

	private static (int Modo, Vector3 Cor, bool MascaraDaFolha)? ArmadaDeTeste(AnimatedSprite2D? camada, string folha) =>
		camada is { } c && IsInstanceValid(c) && c.Material is ShaderMaterial m
			? (m.GetShaderParameter(UniSobrancelhaModo).AsInt32(), m.GetShaderParameter(UniSobrancelhaCor).AsVector3(),
			   m.GetShaderParameter(UniSobrancelhaMascara).AsGodotObject() is Texture2D posta && MascaraDaSobrancelha(c, folha) is { } dela
			   && posta.GetInstanceId() == dela.GetInstanceId())
			: null;

	/// <summary>
	/// (2026-12-06, o pedido 304) A FOTO SEM A SOBRANCELHA: a bancada desliga o efeito nas duas camadas de corpo (modo 0), fotografa, e o
	/// religa pela porta de producao (<see cref="PintarSobrancelha"/>). O que muda entre as duas fotos e o que o efeito pinta.
	/// </summary>
	public void ApagarSobrancelhaDeTeste(bool apagar)
	{
		if (!apagar)
		{
			PintarSobrancelha();
			return;
		}
		foreach (AnimatedSprite2D? camada in new[] { _corpo, _corpoDaForma })
			if (camada is { } c && IsInstanceValid(c) && c.Material is ShaderMaterial m) m.SetShaderParameter(UniSobrancelhaModo, SobrancelhaComoEsta);
	}

	/// <summary>
	/// (2026-12-06, o pedido 304) O QUADRO DO CORPO PRESO pela bancada: o relogio da pose fica no comeco deste quadro (no parado, o 1 e o olho
	/// fechado do piscar e o 3 o aberto), e a pilha inteira segue o relogio como sempre. Nulo = o relogio de sempre.
	/// </summary>
	public int? QuadroDoCorpoPresoDeTeste;
	internal double TempoDosEfeitosDeTeste480 => _relogioSolto;

	/// <summary>
	/// O cabelo esta DESENHADO na tela? Pra bancada.
	///
	/// Diferente do <see cref="TemCabeloDeTeste"/>, e a diferenca e o Oozaru: a camada continua
	/// existindo e carregada, so que invisivel. Perguntar "tem cabelo?" responderia SIM num macaco
	/// gigante, e o teste passaria sem provar que o `RemoveHair()` do DM foi portado.
	/// </summary>
	public bool TemCabeloVisivelDeTeste =>
		_cabelo != null && IsInstanceValid(_cabelo) && _cabelo.SpriteFrames != null && _cabelo.Visible;

	/// <summary>
	/// Quanto a camada de forma foi deslocada pra a base do quadro dela cair na linha dos pes.
	/// Pra bancada -- ver a conta no <see cref="CorpoDaForma"/>. `NaN` = nao ha camada.
	/// </summary>
	public float AncoraDoCorpoDaFormaDeTeste =>
		_corpoDaForma != null && IsInstanceValid(_corpoDaForma) ? _corpoDaForma.Offset.Y : float.NaN;

	/// <summary>O corpo de forma esta vestido? Pra bancada.</summary>
	public bool CorpoDaFormaDeTeste => _corpoDaForma != null && IsInstanceValid(_corpoDaForma);

	/// <summary>
	/// A camada de forma esta SENDO DESENHADA? Pra bancada.
	///
	/// Diferente do <see cref="CorpoDaFormaDeTeste"/> pelo mesmo motivo que o
	/// <see cref="TemCabeloVisivelDeTeste"/> difere do <see cref="TemCabeloDeTeste"/>: existir e
	/// aparecer sao duas coisas. E no macaco a distincao vale um jogador INVISIVEL -- quando a
	/// criatura esta vestida o <see cref="Escondida"/> apaga o corpo de baixo, entao uma camada de
	/// forma que nao ligue (pose sem substituta, folha vazia) nao deixa "o lutador normal" na tela:
	/// nao deixa nada.
	/// </summary>
	public bool CorpoDaFormaVisivelDeTeste =>
		_corpoDaForma != null && IsInstanceValid(_corpoDaForma) && _corpoDaForma.Visible;

	/// <summary>
	/// QUAL folha a camada de forma esta vestindo. Vazio = nenhuma. Pra bancada.
	///
	/// Existe por causa do corpo MUSCULOSO, que e o unico cujo arquivo nao sai so do catalogo: a
	/// bancada precisa provar que a PELE do boneco chegou na conta, e "tem camada" nao prova isso --
	/// as tres folhas criam camada igual.
	/// </summary>
	public string FolhaDoCorpoDaFormaDeTeste =>
		_corpoDaForma != null && IsInstanceValid(_corpoDaForma)
			? _corpoDaForma.SpriteFrames?.ResourcePath ?? "" : "";

	/// <summary>
	/// ============================ O PIXEL DA CAMADA DE FORMA -- IRMA DO <see cref="QuadroDoCorpoDeTeste"/> ============================
	/// Aquele le so o corpo BASE (`_corpo`), e por isso ele e cego pra metade das trocas de corpo deste
	/// jogo: o bio troca a folha da base, mas o Oozaru **nao troca folha nenhuma la** -- ele APAGA a base
	/// (`CorpoBaseVisivelDeTeste` vira falso) e desenha `_corpoDaForma` por cima.
	///
	/// A cegueira foi medida e nao suposta: a primeira rodada do `--diagfilme` reprovou a linha do sprite
	/// do Oozaru com o filme inteiro CERTO em todas as outras cinco. O `QuadroDoCorpoDeTeste` devolvia o
	/// mesmo `NewPaleMale` do primeiro ao ultimo quadro -- verdade, e irrelevante: aquele sprite nao
	/// estava mais na tela.
	///
	/// Quem pergunta "o desenho do corpo mudou?" tem que ler a camada que esta DESENHANDO, e sao duas.
	/// O `primeiro` tem o mesmo sentido exato da irma -- ver a documentacao do parametro la.
	/// ==============================================================================================================================
	/// </summary>
	public Image? QuadroDoCorpoDaFormaDeTeste(bool primeiro = false)
	{
		if (_corpoDaForma is not { } s || !IsInstanceValid(s) || s.SpriteFrames is not { } f) return null;
		string anim = s.Animation.ToString();
		if (anim.Length == 0 || !f.HasAnimation(anim) || f.GetFrameCount(anim) == 0) return null;

		int quadro = primeiro ? 0 : Math.Clamp(s.Frame, 0, f.GetFrameCount(anim) - 1);
		if (f.GetFrameTexture(anim, quadro)?.GetImage() is not { } img || img.IsEmpty()) return null;

		// DUPLICA ANTES DE CONVERTER, pelo mesmo motivo escrito na irma: num `ImageTexture` o `GetImage`
		// devolve a imagem INTERNA e um `Convert` nela reescreveria o que o jogo esta desenhando.
		var copia = (Image)img.Duplicate();
		copia.Convert(Image.Format.Rgba8);
		return copia;
	}

	/// <summary>Que animacao a camada de forma esta tocando. Vazio = nenhuma. Pra bancada.</summary>
	public string PoseDoCorpoDaFormaDeTeste =>
		_corpoDaForma != null && IsInstanceValid(_corpoDaForma) ? _corpoDaForma.Animation.ToString() : "";

	/// <summary>
	/// O corpo BASE esta visivel? Pra bancada -- sob a criatura ele tem que estar apagado
	/// (`Oozaru.dm:123-125`: o macaco nao veste nada, ele SUBSTITUI o mob).
	/// </summary>
	public bool CorpoBaseVisivelDeTeste => _corpo != null && IsInstanceValid(_corpo) && _corpo.Visible;

	/// <summary>
	/// QUAL folha o corpo BASE esta vestindo. Vazio = nenhuma. Pra bancada.
	///
	/// ============================ IRMA DA <see cref="FolhaDoCorpoDaFormaDeTeste"/>, E ELA FALTAVA ============================
	/// A da FORMA existia porque o corpo musculoso precisava dela; a do corpo base nao, porque ate
	/// agora nenhuma raca trocava o proprio corpo em jogo. O **bio-androide troca quatro vezes** (a
	/// larva, o imperfeito, o semi e o perfeito sao quatro `.dmi` diferentes -- `DNALabs.dm` troca
	/// `icon` **e** `oicon` a cada evolucao), e sem esta linha uma escada em que os quatro degraus
	/// desenhassem o MESMO sprite passaria por qualquer bancada de numero: o degrau esta certo na
	/// ficha, o pacote chega, o node existe, e a criatura nao muda de cara.
	///
	/// SAI DO `Meta("src")` E NAO DO `SpriteFrames.ResourcePath` porque o segundo devolve vazio pra
	/// recurso que veio de cache -- e ai a bancada leria "sem folha" nos dois degraus e chamaria de
	/// diferenca. O `src` e escrito pelo `Trocar`, que e o unico caminho que veste corpo.
	/// ==========================================================================================================================
	/// </summary>
	public string FolhaDoCorpoDeTeste =>
		_corpo != null && IsInstanceValid(_corpo) ? _corpo.GetMeta("src", "").AsString() : "";

	/// <summary>
	/// A forca PEDIDA do contorno -- o TOPO do pulso, e nao o que esta desenhado neste quadro. Pra
	/// bancada. Quem quiser o valor do quadro le a <see cref="ContornoNoMaterialDeTeste"/>.
	/// </summary>
	public float AuraDaFormaDeTeste => _auraDaForma;
	private float _auraDaForma;

	/// <summary>
	/// OS DOIS CONTORNOS escritos no material dos OLHOS -- o da forma (`aura`) e o do impacto
	/// (`contorno`). Pra bancada: os dois tem que ficar SEMPRE em zero, porque os dois saem da mesma
	/// conta de borda e ela nao vale num detalhe (ver <see cref="EhSilhueta"/>).
	///
	/// OS DOIS JUNTOS de proposito: consertar um so e o erro provavel aqui, e um hook que medisse
	/// apenas o da forma nao teria como acusa-lo. Nulo quando nao ha camada de olhos, e quem chama
	/// confere isso antes -- "nao ha olhos" nao prova nada sobre a regra.
	///
	/// O `Flash` VEM JUNTO porque e o CONTROLE: ele e do corpo inteiro e TEM que chegar nos olhos.
	/// Sem ele, "os olhos estao em zero" passaria verde com a camada dos olhos excluida de tudo --
	/// e ai o rosto se descolaria do boneco no quadro do soco. Uma medicao que so sabe dizer o que
	/// NAO chega nao distingue "filtrado certo" de "esquecido".
	/// </summary>
	public (float Forma, float Impacto, float Flash)? ContornosNosOlhosDeTeste =>
		_olhos != null && IsInstanceValid(_olhos) && _olhos.Material is ShaderMaterial m
			? ((float)m.GetShaderParameter("aura"),
			   (float)m.GetShaderParameter("contorno"),
			   (float)m.GetShaderParameter("flash")) : null;

	/// <summary>Ha camada de olhos vestida? Pra bancada -- ver <see cref="ContornosNosOlhosDeTeste"/>.</summary>
	public bool TemOlhosDeTeste => _olhos != null && IsInstanceValid(_olhos) && _olhos.SpriteFrames != null;

	/// <summary>
	/// O CONTORNO COMO O SHADER O VE -- lido do MATERIAL de cada camada, e nao do campo guardado.
	///
	/// ============================ POR QUE NAO BASTA O `AuraDaFormaDeTeste` ============================
	/// Aquele campo diz o que o ULTIMO `AuraDaForma` pediu; este diz o que cada camada REALMENTE tem
	/// escrito. Os dois divergem exatamente no defeito que a Fase 2 corrigiu: `CorpoDaForma` CRIA uma
	/// camada nova (a pelagem do SSJ4) com material proprio e uniform zerado, entao escrever o contorno
	/// ANTES de vestir a pelagem deixava o campo em 1,0 e a pelagem em 0 -- a bancada media 1,0 e o
	/// jogador via um SSJ4 sem contorno.
	///
	/// Por isso a `Forca` devolvida e a MENOR de todas as camadas: uma unica camada que ficou pra tras
	/// derruba o numero. `Camadas` vem junto porque "menor de zero camadas" seria 0 e passaria por
	/// "apagado" -- quem le precisa saber se havia o que medir.
	///
	/// SO AS CAMADAS DE SILHUETA, pela mesma <see cref="EhSilhueta"/> que escreve. Os olhos nao
	/// recebem contorno de proposito, e como a `Forca` e a MENOR de todas, incluir a camada deles
	/// aqui devolveria 0 pra sempre -- a bancada acusaria "o contorno nao chegou" justamente quando o
	/// conserto esta funcionando. Medidor e escritor tem que fazer a mesma pergunta.
	/// ==============================================================================================
	/// </summary>
	public (Color Cor, float Forca, int Camadas) ContornoNoMaterialDeTeste()
	{
		Color cor = Colors.White;
		float menor = float.MaxValue;
		int n = 0;
		foreach (AnimatedSprite2D s in _camadas)
		{
			if (!IsInstanceValid(s) || !EhSilhueta(s) || s.Material is not ShaderMaterial m) continue;
			n++;
			if (m.GetShaderParameter("aura_cor").VariantType == Variant.Type.Color)
				cor = (Color)m.GetShaderParameter("aura_cor");
			menor = Math.Min(menor, (float)m.GetShaderParameter("aura"));
		}
		return (cor, n == 0 ? 0f : menor, n);
	}

	/// <summary>
	/// Escreve o estado do impacto nas camadas. 0 = corpo em repouso.
	///
	/// ============================ TRES DELES VAO EM TODAS, UM NAO ============================
	/// `flash`, `achatar` e `empurrao` sao do CORPO INTEIRO: o boneco clareia, achata e cede na
	/// direcao do golpe, e uma camada que ficasse de fora se descolaria do resto -- os olhos
	/// flutuariam fora do rosto no quadro do soco.
	///
	/// O `contorno` nao: ele e a MESMA conta de borda do contorno da forma
	/// (`borda = c.a * (1 - viz)` no shader), entao tem o MESMO defeito nos detalhes -- pinta o olho
	/// inteiro em vez de contorna-lo. Ver <see cref="EhSilhueta"/>.
	///
	/// AQUI ELE ERA QUASE INVISIVEL, e e por isso que o dono so viu o da forma: o impacto dura 0,15 s
	/// e o `flash` branco cobre o boneco no mesmo instante. Mas "invisivel" nao e "certo", e deixar a
	/// escrita errada num canal e a certa no outro e como o proximo ajuste no flash viraria um
	/// defeito visivel sem ninguem ligar uma coisa a outra.
	/// ====================================================================================
	/// </summary>
	private void AplicarImpacto(float f)
	{
		foreach (AnimatedSprite2D s in _camadas)
		{
			if (s.Material is not ShaderMaterial m) continue;
			// ============================ AS DUAS CORES VAO JUNTO, TODO QUADRO ============================
			// Elas eram escritas UMA VEZ, la no `Impacto`/`Banhar`, e o `AplicarImpacto` so escrevia a
			// mistura. Isso valia enquanto a pilha de camadas nao mudasse no meio do gesto -- e a cena
			// da FUSAO quebra exatamente essa premissa: a lavagem branca comeca no beat que ASSUME, e o
			// `Virar()` do mesmo instante veste a aparencia da fusao, o que **REMONTA as camadas**
			// (`World.VestirCorpoInteiro`). As camadas novas nasciam com o `flash` sendo reescrito por
			// este laco e com o `flash_cor` no PADRAO do shader (1,00 / 0,95 / 0,90 -- um branco morno).
			//
			// O sintoma seria da pior especie: o corpo da fusao lavando quase da cor certa, num gesto
			// que dura tres segundos, sem nada errado aparente. E ele nao e so da fusao -- levar um
			// soco no quadro em que a roupa muda tinha o mesmo defeito, com 0,15 s pra ninguem ver.
			//
			// Guardar as duas em campo e reescreve-las aqui custa dois `SetShaderParameter` por camada
			// enquanto o gesto dura (0,15 s num soco), e faz o estado do canal ser um so: quem entrar
			// na pilha no meio ja entra pintado.
			// ==========================================================================================
			m.SetShaderParameter(UniFlashCor, _corDaLavagem);
			m.SetShaderParameter(UniContornoCor, _corDoContornoDoSoco);
			m.SetShaderParameter(UniFlash, f * _lavagem);
			// ============================ O ACHATAMENTO E DO GOLPE, NAO DO CANAL ============================
			// Isto era `f * 0.18f` cravado, e ficou errado no dia em que um SEGUNDO gesto passou a usar o
			// mesmo `flash`: o <see cref="Banhar"/> lava o corpo na cor da forma por 0,6 s, e com o literal
			// aqui ele espremia o boneco esse tempo todo -- o Legendary "levava um soco" ao virar. Quem
			// achata e quem CHAMA, e por isso o fator virou campo (`_achatamento`), escrito por
			// `Impacto` (0,18) e por `Banhar` (0). Mesma razao do `_empurrao`, que ja era campo.
			// ==========================================================================================
			m.SetShaderParameter(UniAchatar, f * _achatamento);
			m.SetShaderParameter(UniEmpurrao, _empurrao * f);
			if (EhSilhueta(s)) m.SetShaderParameter(UniContorno, f);
		}
	}

	/// <summary>
	/// Quanto o corpo se espreme e quanto ele se lava no pico do <see cref="AplicarImpacto"/>. Sao dois
	/// gestos no mesmo canal e eles pedem numeros diferentes -- ver <see cref="Impacto"/> e
	/// <see cref="Banhar"/>. Nascem com os valores do IMPACTO, que e quem usava o canal sozinho.
	/// </summary>
	private float _achatamento = 0.18f, _lavagem = 0.85f;

	/// <summary>
	/// PRA ONDE O CORPO LAVA e de que cor sai a borda do lampejo -- o par que o
	/// <see cref="AplicarImpacto"/> reescreve todo quadro. Ver o bloco de comentario la sobre por que
	/// eles deixaram de ser escritos uma vez so.
	///
	/// Nascem com o PADRAO DO SHADER (`Personagem.gdshader:12,14`), e nao com `Colors.White`: enquanto
	/// ninguem chamou `Impacto` nem `Banhar`, o valor do campo tem que ser o que os materiais ja tem
	/// -- senao o primeiro quadro de qualquer gesto reescreveria a cor que o shader declarou.
	/// </summary>
	private Color _corDaLavagem = new(1.0f, 0.95f, 0.9f);

	/// <inheritdoc cref="_corDaLavagem"/>
	private Color _corDoContornoDoSoco = new(1.0f, 0.85f, 0.35f);

	/// <summary>
	/// BANHA O CORPO INTEIRO NUMA COR -- o `animate(src, time=6, color=rgb(...))` do DM.
	///
	/// ============================ E O CANAL DO IMPACTO, DE PROPOSITO ============================
	/// O `Personagem.gdshader` ja sabe MISTURAR todas as camadas em direcao a uma cor (o `flash` /
	/// `flash_cor` que o <see cref="Impacto"/> usa), e sabe faze-lo em corpo, roupa, cabelo e rabo ao
	/// mesmo tempo -- que e o requisito inteiro: no BYOND `src.color` e do ATOM, entao ele pinta o
	/// boneco e tudo o que estiver colado nele de uma vez.
	///
	/// Um segundo uniform faria o shader crescer pra dizer o que este ja diz, e o `_Process` teria dois
	/// relogios pra decair. O que o banho NAO quer do impacto e o gesto: nada de achatar, nada de
	/// empurrao. Os dois viraram campo (ver <see cref="_achatamento"/>) exatamente por isso.
	///
	/// ============================ E O ULTIMO A ESCREVER GANHA, QUE E O CERTO ============================
	/// Levar um soco durante o banho corta o banho, e vice-versa. Nao ha o que somar aqui: sao duas
	/// afirmacoes sobre a MESMA cor do corpo, e a mais recente e a verdadeira. Empilha-las daria um tom
	/// que nao e nenhuma das duas -- e o caso e raro de todo jeito, porque quem esta virando esta preso
	/// (`Cinematica.SegundosPreso`).
	///
	/// ============================ A LAVAGEM E MAIS FORTE QUE A DO SOCO ============================
	/// 0,85 no impacto e um lampejo de 0,15 s; o banho dura quatro vezes isso e tem que ler como o corpo
	/// TOMADO pela cor, nao como um retoque. Ele nao vai a 1,0 porque a silhueta tem que continuar
	/// legivel -- em 1,0 o boneco vira uma mancha chapada e o penteado que a cena acabou de trocar some.
	/// ======================================================================================
	///
	/// ============================ E HA UM CHAMADOR QUE QUER EXATAMENTE A MANCHA CHAPADA ============================
	/// O paragrafo acima descreve o 1,0 como defeito, e ele e -- **pra uma transformacao**. A cena da
	/// FUSAO pede o contrario com todas as letras: *"corpo completamente BRANCO, so a silhueta"* (ver
	/// `Core.Forms.Efeito.SilhuetaBranca`). O mesmo numero que apaga o penteado do Super Saiyajin e o
	/// que desenha a silhueta que o dono descreveu.
	///
	/// Entao a forca virou PARAMETRO com o valor de sempre no padrao -- e nao um segundo metodo ao
	/// lado deste, que seria a copia do corpo inteiro pra trocar uma constante, nem um segundo canal
	/// no shader, que e o que o cabecalho deste metodo ja recusou uma vez.
	/// ========================================================================================================
	/// </summary>
	/// <param name="cor">A cor da forma -- ver `Aura.CorDaChamaDe`, que e quem a deriva.</param>
	/// <param name="segundos">Quanto o banho leva pra escoar. O DM usa `time=6` + `spawn(12)`.</param>
	/// <param name="lavagem">
	/// QUANTO O CORPO SE MISTURA NA COR no pico, de 0 a 1. O padrao e o banho da transformacao (ver o
	/// bloco acima); 1,0 chapa o boneco e e o que a cena da fusao pede.
	/// </param>
	public void Banhar(Color cor, double segundos, float lavagem = 0.92f)
	{
		_flash = _flashTotal = segundos;
		_empurrao = Vector2.Zero;
		_achatamento = 0f;
		_lavagem = Math.Clamp(lavagem, 0f, 1f);
		_corDaLavagem = cor;
		_corDoContornoDoSoco = cor;
		AplicarImpacto(1);
	}

	/// <summary>Quanto falta do banho/impacto, em segundos. Pra bancada -- ver `--diagforma`.</summary>
	public double BanhoDeTeste => _flash;

	/// <summary>
	/// O QUE O CORPO ESTA LAVANDO AGORA, lido do MATERIAL: a mistura (`flash`), a cor pra onde ela vai
	/// (`flash_cor`) e o achatamento (`achatar`). Nulo quando este corpo nao tem camada com shader.
	///
	/// Lido do uniform e nao dos campos pelo mesmo motivo do <see cref="TintaDoCabeloDeTeste"/>: um
	/// campo diz o que foi PEDIDO. E aqui a diferenca importa mais que o normal, porque o canal e
	/// COMPARTILHADO com o soco -- o defeito a vigiar e o banho da transformacao saindo com o
	/// achatamento do golpe (o boneco espremido por um segundo ao virar), e so o `achatar` desenhado
	/// separa um do outro.
	/// </summary>
	/// <summary>
	/// A LAVAGEM VISTA NA PILHA INTEIRA: quantas camadas com shader, quantas CORES DIFERENTES elas
	/// declaram, e a MENOR mistura entre elas.
	///
	/// ============================ POR QUE ELE EXISTE, E ELE E O AVESSO DO <see cref="LavagemDeTeste"/> ============================
	/// Aquele le o CORPO -- uma camada que existe desde o `Garantir()` e que sobrevive a qualquer
	/// `Vestir`. Ele nunca poderia acusar o defeito que este par de campos consertou, porque o defeito
	/// e das camadas que **nascem no meio do gesto**: a peca de roupa da fusao (`Metamoran Vest` /
	/// `potara`) entra por `_roupa.Add(NovaCamada(...))` no mesmo instante em que o branco comeca a
	/// escoar, e uma camada nova nasce com o `flash_cor` do PADRAO DO SHADER.
	///
	/// Com uma cor so na pilha, `CoresDistintas == 1` -- e essa e a pergunta certa: nao "de que cor
	/// esta o corpo", e sim **"o boneco inteiro esta lavando da MESMA cor"**. Um brinco branco-morno
	/// no meio de um corpo branco e exatamente o defeito que ninguem repara.
	/// ==========================================================================================================
	/// </summary>
	public (int Camadas, int CoresDistintas, float MenorMistura) LavagemDaPilhaDeTeste
	{
		get
		{
			var cores = new HashSet<Color>();
			float menor = float.MaxValue;
			int n = 0;
			foreach (AnimatedSprite2D s in _camadas)
			{
				if (!IsInstanceValid(s) || s.Material is not ShaderMaterial m) continue;
				n++;
				cores.Add(m.GetShaderParameter("flash_cor").AsColor());
				menor = Math.Min(menor, m.GetShaderParameter("flash").AsSingle());
			}
			return (n, cores.Count, n == 0 ? 0f : menor);
		}
	}

	public (float Mistura, Color Cor, float Achatar)? LavagemDeTeste =>
		_corpo is { } cb && IsInstanceValid(cb) && cb.Material is ShaderMaterial mb
			? (mb.GetShaderParameter("flash").AsSingle(),
			   mb.GetShaderParameter("flash_cor").AsColor(),
			   mb.GetShaderParameter("achatar").AsSingle())
			: null;

	/// <summary>
	/// ============================ (2026-12-05, o pedido 289) A CAPA AO VENTO DA AURA DE CARGA ============================
	/// O dono: *"os jogadores acharam q seria legal manter esse fps alto na capa ao usar power up quando ja tem a aura liberada (aura de carga
	/// com ki control) mas nao ao meditar"*. Verdadeiro enquanto este corpo segura o C com a aura de carga acesa -- o bit cru do C que a
	/// chama de carga recebe (`pl.AuraDaCarga`: so com Ki Control, parado e com folego). Quem escreve e a <see cref="CargaVisual.Definir"/> do
	/// mesmo corpo, o funil por onde o `World` passa esse bit pros dois (o efeito `aura_carga` no meu corpo, o `EntityState.Carregando` do
	/// snapshot nos outros): a condicao e a mesma que acende a chama, por construcao. A chama que fica acesa so pelo Ki acima de 100% (o
	/// `Sobrecarregado`, depois de soltar o C) NAO e "usar power up" e nao venta (escolha minha, a confirmar). O que muda e o `_Process`.
	/// ==================================================================================================================
	/// </summary>
	public bool CapaAoVento
	{
		get => _capaAoVento;
		set
		{
			if (_capaAoVento == value) return;   // a `CargaVisual.Definir` escreve o mesmo bit a cada snapshot, em todo corpo
			_capaAoVento = value;
			ReescolherAsCapas();                 // (2026-12-06, o pedido 295) a capa escolhe a animacao de novo quando o vento vira
		}
	}

	private bool _capaAoVento;

	/// <summary>
	/// ============================ (2026-12-06, o pedido 295) A CAPA SEM BALANCO DESENHADO EM PE ANDA NO LUGAR AO VENTO ============================
	/// Das onze folhas de <see cref="VisualCatalog.Capas"/> so duas tem balanco desenhado parado (`Clothes_HoodedCloak`, 8 quadros; `FlowingCape`,
	/// 7). Seis nao tem `default_*` (em pe emprestam o `walk_*`, congelado no quadro 0 como toda emprestada) e tres tem `default_*` de um quadro
	/// so: com a aura de carga acesa as nove ficavam paradas -- 0 trocas de quadro por segundo, medido na `--diagcapa`. Perguntado no fecho do
	/// pedido 289 ("quer que as outras 9 capas tambem balancem no power up, com os 4 quadros de andar delas?"), o dono: *"Sim, balancar"*.
	///
	/// A REGRA VALE em pe e parado (a familia `default`), com a <see cref="CapaAoVento"/> acesa, na camada de capa. Duas linhas a leem:
	///   * o <see cref="Escolher"/> poe no `walk_*` do lado a capa cuja parada propria nao tem mais de um quadro (as tres de um quadro so; as
	///     seis sem `default_*` ja caiam nele). A capa de balanco desenhado continua na parada dela, como no pedido 289;
	///   * o `Aplicar` da camada conta esse `walk_*` como "na pose" (a meta `sync`), e ai e o ramo do vento do <see cref="_Process"/> que gira
	///     os quatro quadros dele a cada <see cref="CicloDaCapaAoVento"/> (40 trocas por segundo) -- a regra e o botao das duas capas de arte.
	/// SO EM PE: sentada e caida a capa continua calma (*"mas nao ao meditar"*); voando, socando e treinando ela fica na animacao em que
	/// estava; e sem a aura nada muda (escolha minha, a confirmar: e o que as duas capas de arte fazem -- no voo elas tambem nao balancam).
	/// ================================================================================================================================================
	/// </summary>
	private bool CapaAndaNoLugarAoVento(AnimatedSprite2D sprite, string familia) =>
		familia is "default" or "powerup" && _capaAoVento && !CapaSemVentoDeTeste && !CapaParadaAoVentoDeTeste && EhCapa(sprite);

	/// <summary>
	/// (2026-12-06, o pedido 295) O VENTO LIGOU OU DESLIGOU: so as camadas de capa escolhem a animacao de novo (sem isto a capa so trocaria na
	/// proxima mudanca de pose). NAO e o `Aplicar(force)` do boneco inteiro: aquele zera o relogio do corpo, e a piscada do corpo parado
	/// recomecaria a cada aperto do C.
	/// </summary>
	private void ReescolherAsCapas()
	{
		string? doCorpo = CondutorDaPose is { } condutor ? Escolher(condutor, null) : null;
		foreach (AnimatedSprite2D s in _camadas)
			if (EhCapa(s)) Aplicar(s, doCorpo, force: false);
	}

	/// <summary>
	/// O CICLO INTEIRO DA CAPA AO VENTO, em segundos: a folha toda toca uma vez a cada 0,1 s -- o ritmo que os jogadores viam e pediram pra
	/// manter (era o 0,1 s do quadro unico do corpo sentado: `Clothes_HoodedCloak` 12 quadros = 120 por segundo, `FlowingCape` 7 = 70). O
	/// dono ajusta aqui: 0,2 = metade da velocidade.
	/// </summary>
	public const double CicloDaCapaAoVento = 0.1;

	/// <summary>
	/// DEFEITO INJETADO (bancada `--diagcapa`): sentado e caido, a camada volta a ser espremida no quadro unico do corpo -- a capa a 120
	/// quadros por segundo do relato. Lido pela linha do `ritmoDesenhado` no <see cref="_Process"/>. Falso em jogo, sempre.
	/// </summary>
	public static bool CapaNoCompassoDoCorpoDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (bancada `--diagcapa`): a aura de carga nao venta a capa -- em pe ela fica no compasso do corpo parado, o jogo de
	/// antes. Lido pela linha do `capaAoVento` no <see cref="_Process"/>. Falso em jogo, sempre.
	/// </summary>
	public static bool CapaSemVentoDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (bancada `--diagcapa`): as capas sem balanco desenhado em pe voltam a ficar paradas com a aura de carga -- o jogo de
	/// antes do pedido 295. Lido pelo <see cref="CapaAndaNoLugarAoVento"/>. Falso em jogo, sempre.
	/// </summary>
	public static bool CapaParadaAoVentoDeTeste;

	/// <summary>A meta em que o `Trocar` guarda se a folha da camada e de capa (<see cref="VisualCatalog.Capas"/>), escrita junto do `src`.</summary>
	private static readonly StringName MetaCapa = "capa";

	/// <summary>
	/// Esta camada veste uma capa? Perguntado por camada e por quadro (sentado, caido e com a aura de carga acesa), e por isso le o `bool`
	/// que o `Trocar` guardou e nao o caminho da folha: a `string` do caminho era uma alocacao a cada pergunta (2026-12-06, a revisao).
	/// </summary>
	private static bool EhCapa(AnimatedSprite2D s) => s.GetMeta(MetaCapa, false).AsBool();

	public override void _Process(double delta)
	{
		if (_flash > 0)
		{
			_flash -= delta;
			AplicarImpacto(_flashTotal > 0 ? (float)Math.Max(_flash / _flashTotal, 0) : 0);
		}

		AnimarContorno(delta);
		AndarAPassagem(delta);   // (2026-10-16) a metamorfose da saga do Majin -- ver `_passagem`

		if (_corpo?.SpriteFrames == null) return;

		AndarOGiro(delta);   // (v0.3.0) o Spin Attack -- ver `Girar`

		// TUDO anima, inclusive parado: a pose parada e um estado proprio com ciclo proprio
		// (a "respiracao"). Quem NAO anima e a camada que caiu numa pose emprestada.
		double ciclo = CompassoDe(CondutorDaPose ?? _corpo).Ciclo;

		// O PASSO ACELERA NA CORRIDA. Sem isto o personagem desliza: as pernas andam na cadencia
		// de caminhada enquanto o corpo atravessa o dobro do chao, e o cerebro le como patinacao.
		// So vale enquanto ANDANDO -- correndo parado (empurrando parede) nao existe, e acelerar a
		// pose de respiracao daria um personagem ofegante de pe.
		double ritmo = _ritmo * RitmoDaPernada();

		// ============================ O SOCO TOCA UMA VEZ: E `flick`, NAO ESTADO ============================
		// No BYOND o golpe e `flick("Attack", src)` (`attack_proc.dm`): os quadros tocam UMA vez e o
		// corpo volta ao `icon_state` de sempre, enquanto a recarga do golpe segue correndo por fora.
		// Aqui a pose `Atacando` dura a CADENCIA do golpe (`AtaqueAte`, ver `GameServer.Combat.cs`), e
		// o relogio prendia o corpo no ciclo de "attack" ate ela vencer -- pra um corpo comum, cujo
		// ciclo esticado (`RestartState`) e do tamanho da pose, isso nao se via; pro Oozaru, com dois
		// quadros de 0,2 s e uma cadencia de segundos (`Tspeed -= 1,5`), era o soco "loopando rapido
		// por alguns segundos" que o dono viu (2026-09-06). Agora, vencido o primeiro ciclo, o corpo
		// volta ao parado/andando e fica ali ate a pose mudar -- ou ate o proximo golpe, que o
		// `World.AoGolpe` reinicia com `RestartState`, como o `flick` de cada soco.
		// ====================================================================================================
		if (SocoTocaUmaVezDeTeste && _state == EstadoDeFlick && !_flickAcabou && ciclo > 0
			&& _relogio + delta * ritmo >= ciclo)
		{
			_flickAcabou = true;
			_ritmo = 1;
			Aplicar(force: true);   // o corpo volta ao parado/andando, do primeiro quadro
			ciclo = CompassoDe(CondutorDaPose ?? _corpo).Ciclo;   // o `Aplicar` trocou a animacao: o sinal dela ja venceu o compasso
			ritmo = RitmoDaPernada();
		}
		_relogio = ciclo > 0 ? (_relogio + delta * ritmo) % ciclo : 0;
		// (2026-12-06, o pedido 304) a bancada prende o corpo num quadro do piscar -- ver `QuadroDoCorpoPresoDeTeste`
		if (QuadroDoCorpoPresoDeTeste is int preso && CompassoDe(CondutorDaPose ?? _corpo) is { TemAnimacao: true } cp)
		{
			int q = Math.Clamp(preso, 0, cp.Quadros - 1);
			_relogio = (q > 0 ? cp.Fim[q - 1] : 0) + 1e-4;
		}

		// ============================ UM SEGUNDO RELOGIO, E ELE NAO PODE SER O DE CIMA ============================
		// O `_relogio` e a FASE DENTRO DO CICLO DO CORPO: o `Aplicar` o zera a cada troca de pose (pra
		// o soco recomecar do primeiro quadro) e o `%` o prende ao ciclo do corpo. Quem tem ciclo
		// proprio nao pode viver nele -- cada passo do jogador reiniciaria a fagulha do Legendary.
		//
		// Este anda sempre, no ritmo real, e nao e zerado por ninguem. E o mesmo `_relogio` privado que
		// o `SpriteDeAura` mantem pela mesma razao: efeito nao acompanha pose.
		_relogioSolto += delta;

		double fase = ciclo > 0 ? _relogio / ciclo : 0;   // 0..1 dentro do ciclo do corpo

		// ============================ (2026-12-05, o pedido 289) SENTADO E CAIDO, A CAPA ANDA NO TEMPO DELA ============================
		// O dono: *"capas ao sentar no chao balancam mt rapido, como se o fps da animacao ficasse absurdamente alto [...] nocauteado isso
		// acontece tb oq n deveria"*. O corpo-base medita e cai num quadro SO de 0,1 s (`NewPaleMale`: `meditate` e `ko`, 1 quadro de delay
		// 1), e a linha do `alvo` la embaixo espreme o ciclo INTEIRO da camada nesse 0,1 s: a `Clothes_HoodedCloak` sentada (12 quadros de
		// 0,1 s no `meditate`) trocava 120 quadros por segundo, a `Clothes_HoodlessCloak` igual, a `ClothesDaimaouCape` 40, a `FlowingCape`
		// caida (7 no `ko`) 70. Sentada e caida, a capa nao anda mais depressa do que foi DESENHADA: quando o ciclo do corpo e mais curto
		// que o dela, ela anda no ritmo dela, no relogio solto (o mesmo dos efeitos, acima). SO meditar e nocaute, as duas poses que o dono
		// citou: o soco (`flick`) continua no relogio do corpo (a `--diagforma` cobra) e o raio segurado tambem.
		// (2026-12-06, a revisao) DUAS CERCAS, as duas na linha do `alvo`: (1) SO QUANDO O CORPO APERTARIA A CAPA -- dos 54 corpos jogaveis,
		// 20 meditam em varios quadros: nos de ciclo curto (`Makyojin`, `Albino Namek`, `White Male`: 2 quadros em 0,2 s, a capa a 60 por
		// segundo) vale o tempo desenhado; nos de ciclo longo (`Goron` 3,6 s, `Demon4` 4,6 s, a `female majin base (small)` caida 2,8 s) a
		// capa segue o corpo, mais devagar, como sempre seguiu; (2) SO A CAPA -- o dono disse "capas": o `Hair_Goku` sentado (20 trocas por
		// segundo em vez de 10) e as `Phoenix*` (110) sofrem o mesmo aperto e ficam como estavam ate ele dizer (pergunta feita).
		string familia = Familia();
		bool sentadoOuCaido = familia == "meditate" || familia == "ko";
		bool ritmoDesenhado = sentadoOuCaido && !CapaNoCompassoDoCorpoDeTeste;
		// ...E A CAPA AO VENTO (ver `CapaAoVento`): carregando com a aura de carga, a capa toca a folha inteira a cada `CicloDaCapaAoVento`,
		// em pe. Sentado e caido NAO venta, nem no corpo de ciclo longo -- o dono: *"mas nao ao meditar, pq fica estranho"*.
		var corpoDaCintura = _rabo == null ? null : CorpoDaCintura480;
		int quadroInicial = corpoDaCintura?.Frame ?? 0;
		int caudaInicial = _rabo?.Frame ?? 0;
		bool capaAoVento = _capaAoVento && !sentadoOuCaido && !CapaSemVentoDeTeste;

		foreach (AnimatedSprite2D s in _camadas)
		{
			// (sem folha, ou com a folha sem a animacao em que o sprite esta, o compasso diz `TemAnimacao` falso)
			if (!s.Visible) continue;
			Compasso c = CompassoDe(s);
			if (!c.TemAnimacao) continue;
			// ============================ EFEITO NAO EMPRESTA O RELOGIO DO CORPO ============================
			// Aqui embaixo estava o defeito que o dono viu: "os overlays das formas god e lssj estao com
			// baixo fps quando to PARADO, cada frame demora pra trocar, parece um slide show, mas quando
			// ANDO elas voltam a andar em um frame rate bom".
			//
			// A causa nao e taxa de quadros nenhuma: e a linha do `alvo`, la embaixo, que REESCALA o ciclo
			// da folha pra caber no ciclo do CORPO. Medido nos `.tres`, sul, `speed = 10`:
			//
			//   corpo `NewPaleMale`   `default_south` = 4 quadros `1,1,1,30`  -> ciclo 3,300 s
			//   corpo `NewPaleMale`   `walk_south`    = 4 quadros `2,2,2,2`   -> ciclo 0,800 s
			//   `god` / `god blue` / `god - grey`  `default_south` = `1,1,1,1` -> ciclo 0,400 s
			//   `god` / `god blue` / `god - grey`  `walk_south`    = `2,2,2,2` -> ciclo 0,800 s
			//
			// ANDANDO os dois ciclos sao 0,800 s: razao 1:1, e a aura roda na velocidade desenhada -- o
			// "frame rate bom" do relato. PARADO a razao vira 3,300 / 0,400 = 8,25, e cada quadro da aura
			// e esticado de 0,100 s pra 0,825 s: 1,21 quadros por segundo. E o slideshow, e ele nao vem da
			// piscada ser irregular -- vem do `30` do ultimo quadro do corpo (de pe, olhos abertos) ser
			// 91% do ciclo dele. VOAR PARADO tem o mesmo `1,1,1,30` (`flight_south`, 3,300 s) e sofre
			// igual; ATACAR e o defeito pelo avesso (`attack_south` tem 1 quadro, ciclo 0,100 s: a aura
			// correria 4x rapido demais).
			//
			// A roupa se disfarcava porque o `ClothesSaiyanSuit` tem 8 quadros de idle (ciclo 1,600 s) de
			// um traje que quase nao muda -- os 0,4125 s por quadro nao aparecem. A aura nao tem onde se
			// esconder.
			//
			// A `LSSJpowerz` chegava no mesmo lugar pelo caminho oposto: ela tem UMA animacao (`default`,
			// 6 quadros, 0,600 s) e nao um vocabulario de poses. PARADO o `Escolher` devolve `"default"`,
			// o `naPose` do `Aplicar` da true, o `sync` sai VERDADEIRO e ela caia no ramo sincronizado --
			// 3,300 / 0,600 = 5,5x. O relogio proprio so a alcancava ANDANDO, que era exatamente quando
			// ela menos precisava. Era literalmente o inverso do que se queria.
			//
			// A regra agora e a natureza da camada (<see cref="EhEfeito"/>) e nao mais o `sync`: efeito
			// herda POSE e DIRECAO do corpo e avanca o quadro pelos delays da folha DELE.
			//
			// NAO E `Play()`, DE PROPOSITO. Este metodo continua sendo o unico dono do quadro de toda a
			// pilha, e a colada continua passando pelo `Aplicar` (que escreve o `sync`, chama `Stop()` e
			// consulta a `Escondida`). Foi assim que o corpo do SSJ4 saiu ANDANDO no meio da cinematica da
			// outra vez: uma camada com `Play()` proprio pulava o funil inteiro.
			//
			// E NAO PRENDE NO QUADRO 0: o `_relogioSolto` nao e zerado por ninguem (nem pelo `Aplicar`,
			// que zera o `_relogio`). Mesmo que uma troca de pose por quadro escrevesse `Frame = 0` toda
			// vez, a linha de baixo recalcularia o quadro pelo tempo real na mesma passada. A pose em si
			// troca na hora porque o `Aplicar` reescreve o `Animation`, e o ciclo passa a ser o da pose
			// nova (parar de andar, atacar, voar, cair).
			// ==============================================================================================
			if (EhEfeito(s))
			{
				int q = c.Quadros > 1 && c.Ciclo > 0
					? Mathf.Clamp(c.QuadroEm(_relogioSolto % c.Ciclo), 0, c.Quadros - 1)
					: 0;
				if (s.Frame != q) s.Frame = q;
				continue;
			}

			if (!s.GetMeta(MetaSync, true).AsBool())
			{
				// PARTE DO CORPO em pose EMPRESTADA congela no primeiro quadro: a peca nao tem aquele
				// movimento (13 roupas nao tem ataque, 68 nao tem treino -- ver `Escolher`), e percorrer
				// um ciclo que nao e o dela sai fora de compasso com o corpo que ela veste.
				if (s.Frame != 0) s.Frame = 0;
				continue;
			}

			// A MESMA FASE do corpo, lida no relogio DESTA camada: o `ClothesSaiyanSuit` tem
			// 8 quadros de caminhada onde o corpo tem 4, e cada folha pode ter duracoes
			// diferentes. Assim ninguem corre em velocidade errada nem sai de compasso.
			// (2026-12-05, o pedido 289) MENOS a capa sentada ou caida que o corpo apertaria (o tempo desenhado) e a capa ao vento (a folha
			// inteira em 0,1 s) -- ver acima. O `1e-9` e a folga da soma de decimos: ciclos iguais ficam no corpo, sem sorteio.
			int alvo = ritmoDesenhado && c.Ciclo > ciclo + 1e-9 && EhCapa(s) ? c.QuadroEm(_relogioSolto % c.Ciclo)
				: capaAoVento && EhCapa(s) ? c.QuadroEm(_relogioSolto % CicloDaCapaAoVento / CicloDaCapaAoVento * c.Ciclo)
				: c.QuadroEm(fase * c.Ciclo);
			if (s.Frame != alvo) s.Frame = alvo;
		}
		if (_rabo != null && (corpoDaCintura?.Frame != quadroInicial || _rabo.Frame != caudaInicial)) EncaixarCauda480();
	}

	private bool Bulk480 => _simboloDoCorpo == Jandirus.Core.Forms.CorpoDeForma.Musculoso &&
		_corpoDaForma?.SpriteFrames?.HasMeta("g480") == true;
	private AnimatedSprite2D? CorpoDaCintura480 => Bulk480 ? _corpoDaForma : _corpo;

	private void EncaixarCauda480()
	{
		if (_rabo is not { Visible: true, SpriteFrames: not null } rabo) return;
		Vector2 pos = Vector2.Zero;
		var material = rabo.Material as ShaderMaterial;
		var molde = CorpoDaCintura480;
		if ((molde?.SpriteFrames?.HasMeta("g480") != true ||
			 !Geracoes480.EncaixeDaCauda(molde, rabo, Jovem480, out pos, material)) && material != null)
		{
			rabo.FlipH = false;
			Geracoes480.OcluirRaiz(material, null, null, Vector2.Zero);
		}
		rabo.Offset = pos;
	}

	private void Aplicar(bool force)
	{
		// (2026-12-20, o pedido 473) Nao esticar so a roupa quando o corpo a vista nao tem o quadro.
		var corpoAtivo = CorpoDaFormaSubstitui ? _corpoDaForma : _corpo;
		_emEnrage = _pedidosDeEnrage > 0 && corpoAtivo?.SpriteFrames?.HasAnimation("enrage") == true;
		// O CORPO ESCOLHE A POSE PRIMEIRO e as camadas seguem o nome DELE quando podem.
		// Sem isso elas divergem por um detalhe dos .dmi: o corpo tem `train` (uma direcao
		// so) enquanto o cabelo e o `GokuDBSSuit` tem `train_east/north/south/west`. Cada um
		// escolhendo por conta propria acabava com o corpo em `train` e o cabelo em
		// `train_east` -- animacoes diferentes, contagens diferentes, tudo fora de compasso.
		string? doCorpo = CondutorDaPose is { } condutor ? Escolher(condutor, null) : null;
		foreach (AnimatedSprite2D s in _camadas) Aplicar(s, doCorpo, force);
		EncaixarCauda480();
		_relogio = RelogioInicial();   // zero no mundo (o golpe recomeca do primeiro quadro); a hora do mundo no retrato
		AvisarSeDeitado(doCorpo);
	}

	/// <summary>
	/// AS POSES EM QUE O CORPO ESTA DEITADO DENTRO DO QUADRO.
	///
	/// Medido: das 48 animacoes do corpo, so o `ko` e um desenho deitado (pes em x=0, cabeca em
	/// x=0.78). `flight`, `train` e `meditate` sao desenhos EM PE -- neles o node gira e o UV gira
	/// junto, e o shader nao precisa saber de nada.
	/// </summary>
	private static bool PoseDeitada(string? pose) =>
		pose != null && pose.StartsWith("ko", StringComparison.Ordinal);

	private bool _deitadoEnviado;

	/// <summary>
	/// Diz ao shader que o corpo virou de lado DENTRO do desenho.
	///
	/// Sem isto o dono via o defeito exato: "quando voce gira o personagem por knock back ou ko, o
	/// shader nao gira, com isso os ferimentos ficam no lugar errado (e a roupa tb fica errada)".
	/// Girar o NODE resolve a pose na tela e nao mexe no que esta desenhado no quadro -- e o quadro
	/// de nocaute ja vem deitado.
	/// </summary>
	private void AvisarSeDeitado(string? pose)
	{
		bool deitado = PoseDeitada(pose);
		if (deitado == _deitadoEnviado) return;
		_deitadoEnviado = deitado;

		foreach (AnimatedSprite2D s in _camadas)
			if (IsInstanceValid(s) && s.Material is ShaderMaterial m)
				m.SetShaderParameter("ferida_deitado", deitado ? 1f : 0f);
	}

	/// <summary>
	/// A pose desta camada. Ordem: o nome que o CORPO usou, depois a variante com direcao,
	/// depois a sem direcao, e so entao a substituta -- que tem que manter a DIRECAO.
	///
	/// A substituta importa porque 13 roupas nao tem pose de ataque e 68 nao tem a de treino.
	/// A versao antiga caia em `default_south` FIXO: a camisa aparecia de frente, em pose de
	/// caminhada, por cima de um corpo socando pro lado. Errar a direcao e muito mais visivel
	/// que emprestar a pose.
	/// </summary>
	/// <summary>O nome da animacao termina em `_north/_south/_east/_west`?</summary>
	private static bool TemSufixoDeDirecao(string nome) =>
		nome.EndsWith("_north", StringComparison.Ordinal) || nome.EndsWith("_south", StringComparison.Ordinal)
		|| nome.EndsWith("_east", StringComparison.Ordinal) || nome.EndsWith("_west", StringComparison.Ordinal);

	/// <summary>
	/// DEFEITO INJETADO (`--diagroupadeitada`): a peca sem quadro deitado volta a descer a escada ate um quadro em pe
	/// com o corpo no chao -- a armadura "toda bugada" de antes. Falso em jogo, sempre.
	/// </summary>
	public static bool RoupaEmPeNoChaoDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (`--diagsocodelado`, o pedido 286): no soco e no tiro de lado a roupa sem desenho de soco volta a emprestar o
	/// parado de PERFIL por cima do corpo que soca de frente -- a armadura "virada pro lado errado" da foto do dono. Falso em jogo, sempre.
	/// </summary>
	public static bool SocoEmprestaDePerfilDeTeste;

	/// <summary>
	/// (2026-12-05, o pedido 286) ESTA CAMADA E UMA ROUPA (ou armadura) SEM NENHUM DESENHO DE SOCO NEM DE TIRO -- nenhuma animacao
	/// `attack*`/`blast*`, com ou sem direcao --, o corpo esta socando (`attack`) ou atirando (`blast`) pro LESTE ou pro OESTE, e o
	/// corpo A VISTA (o da forma, quando ha um; senao o base) e uma folha que faz essa pose DE FRENTE (`VisualCatalog.SocoDeFrente` /
	/// `TiroDeFrente`)? Ver o bloco do pedido 286 no <see cref="Escolher"/>.
	/// </summary>
	private bool RoupaSemSocoNoCorpoDeFrente(AnimatedSprite2D sprite, SpriteFrames f, string fam, string dir)
	{
		if (fam is not ("attack" or "blast") || dir is not ("east" or "west")) return false;
		// so a roupa e a armadura: nao o corpo, nem o corpo da forma, nem cabelo, rabo, olhos, o que se usa ou as coladas
		if (!_roupa.Contains(sprite) || _catalogoDaFicha is not { } cat) return false;
		// o corpo que esta A VISTA decide: a Forma Pura do Majin (`MajinForm5`) soca de lado em cima de um `Majin` que soca de frente
		string aVista = _corpoDaForma != null && IsInstanceValid(_corpoDaForma)
			? CaminhoDoCorpoDaForma(_simboloDoCorpo, _degrauDoFrost) ?? ""
			: _corpo?.GetMeta("src", "").AsString() ?? "";
		if (!(fam == "blast" ? cat.TiroDeFrente : cat.SocoDeFrente).Contains(aVista)) return false;
		foreach (string a in f.GetAnimationNames())
			if (a.StartsWith("attack", StringComparison.Ordinal) || a.StartsWith("blast", StringComparison.Ordinal)) return false;
		return true;
	}

	private string? Escolher(AnimatedSprite2D sprite, string? doCorpo)
	{
		SpriteFrames? f = sprite.SpriteFrames;
		if (f == null) return null;

		string fam = Familia();

		// ============================ A DIRECAO SAI DO CORPO, NAO DO FACING ============================
		// Quando a pose do CORPO nao tem sufixo de direcao -- e o caso do `train`, que no .dmi e uma
		// unica animacao virada pro SUL --, as camadas nao podem usar o facing do jogador: o corpo
		// vai estar de frente e o cabelo iria pro lado pra onde o personagem estava olhando quando
		// comecou a treinar.
		//
		// Foi o que o dono viu: "se eu treinar quando estava virado pra esquerda ou pra cima o
		// cabelo buga, ele n gira pro lado certo -- a animacao de train e sempre pra mesma direcao
		// entao n importa a posicao inicial do personagem".
		//
		// Regra: pose sem direcao no corpo => as camadas usam SUL, que e a direcao em que o BYOND
		// desenha um estado unico.
		bool corpoSemDirecao = doCorpo != null && !TemSufixoDeDirecao(doCorpo);
		string dir = corpoSemDirecao ? "south" : MoveRules.FacingSuffix(_facing);
		// Na base Saiyajin adulta esses três estados usam as células do recuo,
		// desenhadas no sentido oposto ao sufixo. Selecionar em conjunto corpo,
		// cabelo e traje. A cauda já usa a célula física escolhida pelo corpo.
		if (fam is ("kb" or "dodge" or "held") && !corpoSemDirecao && !Jovem480 &&
			_racaDaFicha is ("Saiyan" or "Halfbreed") && Novo480)
			dir = dir switch { "east" => "west", "west" => "east", "north" => "south", "south" => "north", _ => dir };
		if (ReferenceEquals(sprite, _rabo) && Novo480 &&
			Geracoes480.CaudaDaPose(doCorpo,Jovem480) is { } nomeCauda && f.HasAnimation(nomeCauda))
			return nomeCauda;

		// ============================ O CORPO DEITADO E UM QUADRO SO, E E O "OESTE" ============================
		// As folhas de corpo tem UM quadro de KO, sem direcao, deitado com a cabeca pra DIREITA -- e
		// quem o vira pro rumo da queda e a rotacao do node (`DeitarPor`, pedido do dono). A folha do
		// Oozaru (`oozaruhayate.dmi`) tem QUATRO: o do sul e um macaco enrolado, uma bola que rodada
		// fica igual; o do norte e um macaco de costas, EM PE. Escolher pela direcao e depois rodar
		// dava o "nocauteado sem girar" que o dono viu (2026-09-06). A folha que tem os quatro entrega
		// o do OESTE -- o unico desenhado como o quadro unico das outras folhas -- e a mesma rotacao
		// de todo mundo faz o resto: o macaco cai como qualquer corpo. A UNICA excecao e o corpo
		// olhando pro OESTE: ali a rotacao seria meia-volta (de ponta-cabeca), e a criatura que tem
		// o quadro espelhado (`ko_east`) usa o espelho sem girar -- ver `DeitarPor`.
		// ======================================================================================================
		if (fam == "ko" && (f.HasMeta("g480") || (Novo480 && Cabelos480.Novo(sprite.GetMeta("src","").AsString())))
			&& f.HasAnimation($"ko_{dir}")) return $"ko_{dir}";
		if (fam == "ko" && !f.HasAnimation("ko") && f.HasAnimation("ko_west"))
			return _facing == Facing.West && DeitaPelosDoisLados ? "ko_east" : "ko_west";

		// ============================ A PECA SEM QUADRO DEITADO SOME COM O CORPO NO CHAO ============================
		// Com o corpo deitado, a peca que nao tem desenho de KO descia a escada abaixo ate um quadro EM PE (`default_*`,
		// `walk_*`), e a rotacao do node (`DeitarPor`) deitava esse boneco em pe por cima do corpo: a armadura "toda
		// bugada" que o dono viu (2026-10-14, a `ClothesSaiyanSuit` -- uma das 12 roupas do catalogo sem `ko`). Sem o quadro, a peca
		// nao aparece enquanto ele estiver no chao; a gemea que tem (`Clothes_SaiyanSuit`) continua aparecendo. O corpo
		// e a forma nao entram aqui: sao eles o desenho deitado.
		// ==========================================================================================================
		if (PoseDeitada(doCorpo) && !RoupaEmPeNoChaoDeTeste && !ReferenceEquals(sprite, _corpo) && !ReferenceEquals(sprite, _corpoDaForma)
			&& !EhEfeito(sprite) && !f.HasAnimation(AnimKo) && !f.HasAnimation(AnimKoOeste) && !f.HasAnimation(AnimKoLeste))
			return null;

		// (2026-12-06, o pedido 295) EM PE AO VENTO DA AURA DE CARGA, A CAPA SEM BALANCO DESENHADO ANDA NO LUGAR (`CapaAndaNoLugarAoVento`): a
		// parada propria de um quadro so (ou nenhuma) perde pro `walk_<dir>`; a de varios quadros (`Clothes_HoodedCloak`, `FlowingCape`) fica.
		if (CapaAndaNoLugarAoVento(sprite, fam) && !(f.HasAnimation($"default_{dir}") && f.GetFrameCount($"default_{dir}") > 1)
			&& f.HasAnimation($"walk_{dir}") && f.GetFrameCount($"walk_{dir}") > 1)
			return $"walk_{dir}";
		if (doCorpo != null && f.HasAnimation(doCorpo)) return doCorpo;
		if (f.HasAnimation($"{fam}_{dir}")) return $"{fam}_{dir}";
		// ============================ (2026-11-01, o pedido 218) O RAIO SEM LADO PERDE PRO SOCO COM LADO ============================
		// Seis folhas tem `blast` de UMA direcao so e `attack_*` com as quatro (Majin - Form 3 e Form 4, MajinForm11, Kai - Female,
		// Kai - Grand, o Clothes Helmet). A linha de baixo casava o `blast` cru, e estado de uma direcao e desenhado virado pro SUL: o
		// raio saia pro lado e o corpo olhava pra camera. Na forma 3 (o Super Boo da saga, o corpo da forma 3 do jogador) e pior -- o
		// `Blast` dela e o vapor da cabeca, o mesmo desenho do `Enrage`. O dono: *"ele soltando kamehameha ta na animação errada"*.
		// O soco com lado e o mesmo degrau que as 41 folhas sem `blast` ja usam, mais abaixo.
		if (fam == "blast" && f.HasAnimation($"attack_{dir}")) return $"attack_{dir}";
		if (f.HasAnimation(fam)) return fam;

		// APELIDO `_mov`. Estado com `movement = 1` no .dmi virou `<nome>_mov` na conversao, e
		// nem toda peca marcou o mesmo estado como de movimento -- o corpo tem
		// `flight_mov_south` e o rabo tambem, mas quem escrever "flight" nao acha nenhum dos
		// dois. Sem este apelido, voar deixaria o rabo em pose de caminhada.
		if (f.HasAnimation($"{fam}_mov_{dir}")) return $"{fam}_mov_{dir}";
		if (f.HasAnimation($"{fam}_mov")) return $"{fam}_mov";

		// peca sem POSE PARADA propria usa o primeiro quadro da caminhada, e vice-versa --
		// varias roupas so trazem uma das duas
		//
		// ============================ E O RAIO CAI NO SOCO, E NAO NA CAMINHADA ============================
		// 218 das 300 folhas de personagem trazem `blast_*`; 41 tem `attack_*` e NAO tem `blast_*`
		// (Big Broly, Hatchiyack, Demon - Form 1/4, os dragoes e varios NPCs). Sem este degrau elas
		// desciam a escada inteira sem casar e paravam no `walk_<dir>` la embaixo: quem atira um raio
		// com uma dessas folhas apareceria em POSE DE ANDAR com o feixe saindo da mao -- e no jogo isso
		// nao seria lido como "falta arte", seria lido como "a pose do raio nao funciona".
		//
		// O soco e o parente certo e nao um chute: nas 177 folhas que tem os DOIS estados, `blast_*` e
		// `attack_*` sao pixel a pixel identicos na esmagadora maioria -- o `blast` proprio e a excecao
		// (e quem o tem nem chega aqui, casa no primeiro degrau). Ou seja este degrau devolve
		// exatamente o que a folha teria desenhado se tivesse o estado.
		//
		// A SETA E DE MAO UNICA de proposito: `blast` cai em `attack`, e `attack` **nao** cai em
		// `blast`. Socar e comum e vale pra toda folha; deixar o soco pegar arte de raio poria feixe na
		// mao de quem so deu um cruzado, nas 41 folhas ao contrario.
		// =============================================================================================
		string outra = fam == "walk" ? "default" : fam == "default" ? "walk"
					 : fam == "blast" ? "attack" : "";
		if (outra.Length > 0)
		{
			if (f.HasAnimation($"{outra}_{dir}")) return $"{outra}_{dir}";
			if (f.HasAnimation(outra)) return outra;
		}

		// ============================ (2026-12-05, o pedido 286) NO SOCO DE LADO, A ROUPA SEM SOCO EMPRESTA O PARADO DE FRENTE ============================
		// O dono, com a foto de um Saiyajin de armadura vermelha (`RedArmor`) socando pro leste: *"ao usar um soco ou ataque de ki enquanto
		// ta de lado, a roupa n acompanha a mudanca de posicao e fica bugada virada pro lado errado"*. O corpo-base de quase toda raca desenha
		// o `attack_east`/`blast_east` com o TRONCO DE FRENTE pra camera (so a cabeca e o braco de perfil), e as 26 pecas do catalogo sem
		// desenho de soco nem de tiro desciam ate o `default_east`/`walk_east` logo abaixo: a armadura PARADA DE PERFIL num peito de frente.
		// Medido fora do jogo no `NewTanMale` (o tronco = as linhas 18 a 24 do quadro do soco): a `RedArmor` cobre 26% dele hoje e 79% com
		// o parado de frente; as 15 armaduras Saiyajin vao de 16-44% a 52-79%, os trajes (`Blue/Gray/Yellow suit`) de 58% a 89%.
		//
		// O AVISO LA DE CIMA CONTINUA VALENDO ("a versao antiga caia em `default_south` FIXO ... errar a direcao e muito mais visivel que
		// emprestar a pose"), e isto nao o desfaz: aquele sul servia a TODA pose e a todo corpo -- treinar, voar, o norte, o corpo que soca
		// de perfil --, e la a direcao certa era a do facing. Este e so do soco e do tiro, so de LADO, so na roupa sem soco nem tiro
		// desenhados, e so quando o corpo A VISTA faz a pose de frente (a lista medida do `CorposDeFrente`). Nesse corpo a direcao em que o
		// tronco esta virado E o sul. Corpo fora da lista (o Yardrat, o Arlian, o Majin da saga) continua no parado de lado. Congela no
		// quadro 0 como toda emprestada (`naPose` falso), e o soco que acaba (`Familia`) devolve a peca ao parado de lado.
		// ==============================================================================================================================================
		if (!SocoEmprestaDePerfilDeTeste && RoupaSemSocoNoCorpoDeFrente(sprite, f, fam, dir))
		{
			if (f.HasAnimation("default_south")) return "default_south";
			if (f.HasAnimation("walk_south")) return "walk_south";
		}

		if (f.HasAnimation($"default_{dir}")) return $"default_{dir}";
		if (f.HasAnimation($"walk_{dir}")) return $"walk_{dir}";
		if (f.HasAnimation("default_south")) return "default_south";
		if (f.HasAnimation("walk_south")) return "walk_south";

		// ============================ E A ULTIMA SAIDA E A FOLHA SEM DIRECAO NENHUMA ============================
		// Toda a escada acima procura nome COM sufixo (ou o `fam` cru la em cima, que so serve quando o
		// proprio `fam` e a animacao). Uma folha de UMA animacao chamada `default` -- que e o caso da
		// `LSSJpowerz`, a fagulha do Legendary -- passa por todos os degraus sem casar em nenhum e cai no
		// `return null`, e `null` no `Aplicar` quer dizer ESCONDER a camada.
		//
		// O estrago era visivel e ninguem tinha citado: a fagulha SUMIA por inteiro enquanto o Legendary
		// VOAVA (`flight_east`) e apagava a cada soco (`attack_east`), voltando entre um golpe e outro --
		// um pisca-pisca no meio da luta. Parado e andando funcionava por acidente: com o corpo em
		// `default_*` a linha `if (f.HasAnimation(fam))` casa o `default` cru, e com o corpo em `walk_*` o
		// ramo do `outra` faz o mesmo. Nenhuma das outras poses tem esse atalho.
		//
		// SO SOBRA PRA QUEM NAO TEM DIRECAO ALGUMA, e por isso vem por ULTIMO: qualquer folha com
		// `default_south` ja voltou dois degraus acima. Ou seja, isto nao muda uma unica escolha de
		// cabelo, roupa ou rabo -- eles sao recortes direcionais do boneco e todos tem `default_south`.
		// Quem cai aqui e efeito de animacao unica, e pra ele o certo NAO e sumir: ele nao veste o corpo,
		// ele brilha por cima dele, e brilho nao tem lado.
		// ====================================================================================================
		if (f.HasAnimation("default")) return "default";
		if (f.HasAnimation("walk")) return "walk";
		return null;
	}

	private void Aplicar(AnimatedSprite2D sprite, string? doCorpo, bool force)
	{
		if (sprite.SpriteFrames == null) return;

		string? nome = Escolher(sprite, doCorpo);
		if (nome == null)
		{
			// a peca nao tem nem uma pose parada nesta direcao: some, em vez de desenhar
			// qualquer coisa por cima do corpo
			sprite.Visible = false;
			return;
		}

		// ============================ AQUI E O UNICO LUGAR QUE LIGA UMA CAMADA ============================
		// Era `sprite.Visible = true` cravado, e isso fazia deste metodo o DONO ESCONDIDO da
		// visibilidade: qualquer regra escrita fora dele durava ate a proxima troca de pose. Foi o
		// que aconteceu quando o Oozaru entrou -- as camadas eram escondidas na troca de corpo e o
		// `Aplicar(force: true)` da linha seguinte ja as devolvia, e depois cada passo do macaco
		// devolvia de novo.
		//
		// Agora a regra mora numa funcao so (<see cref="Escondida"/>) e este metodo a consulta.
		// ==========================================================================================
		sprite.Visible = !Escondida(sprite);

		// "sincronizada" = esta na MESMA pose do corpo. Quem esta numa substituta fica
		// congelada no primeiro quadro em vez de acompanhar um ciclo que nao e o dela.
		//
		// SO VALE PRA PARTE DO CORPO (cabelo, roupa, rabo, corpo-da-forma). A camada de EFEITO nem
		// consulta esta meta -- ela tem relogio proprio, ver `EhEfeito` e o bloco no `_Process`. A meta
		// continua sendo escrita pra TODAS de proposito: e por este funil unico que a colada passa, e
		// tirar a colada daqui e o caminho conhecido pro node sair da alcada da `Escondida`.
		// (2026-12-06, o pedido 295) ...E A CAPA QUE ANDA NO LUGAR AO VENTO conta como na pose: o `walk_*` dela so e emprestado no nome, e
		// congelado no quadro 0 ele nao balancaria -- ver `CapaAndaNoLugarAoVento`.
		bool naPose = nome.StartsWith(Familia(), StringComparison.Ordinal)
					  || (CapaAndaNoLugarAoVento(sprite, Familia()) && nome.StartsWith("walk", StringComparison.Ordinal));
		sprite.SetMeta(MetaSync, naPose);

		if (force || sprite.Animation != nome) sprite.Animation = nome;
		sprite.Stop();          // ninguem toca sozinho: o relogio desta classe manda em todos
		sprite.Frame = 0;
	}
}
