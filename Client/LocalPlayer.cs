using Godot;
using Jandirus.Core.World;
using Jandirus.Net;

namespace Jandirus.Client;

/// <summary>
/// O personagem QUE VOCE controla. Movimento LIVRE em pixel, calculado localmente (por isso
/// nao ha latencia nenhuma no controle) e enviado ao servidor, que confere.
///
/// A COLISAO E A MESMA DAS DUAS PONTAS: cliente e servidor chamam <see cref="MoveRules"/>
/// sobre o mesmo <see cref="ZoneCollision"/>. Sem isso o cliente atravessa a parede, o
/// servidor recusa, manda correcao, o cliente empurra de novo -- e o sintoma que chega ao
/// jogador e o personagem TREMENDO no muro.
///
/// POSICAO EXATA x POSICAO DESENHADA. Sao duas, de proposito:
///
///   _pos      -- float cru, e a VERDADE da simulacao. Vai pro servidor e pro MoveRules.
///   Position  -- o mesmo valor NUM PONTO DA GRADE, e so isso o motor desenha.
///
/// A razao e o `snap_2d_transforms_to_pixel`: ele arredonda a transformacao de cada objeto
/// na hora de desenhar, mas NAO arredonda a transformacao de canvas que a camera gera. Como
/// a camera e FILHA deste no e le a posicao fracionaria, o corpo pulava de ponto em ponto da
/// grade enquanto o mundo rolava em subpixel: o boneco oscilava a cada quadro. Escrevendo ja
/// na grade, a camera herda o MESMO ponto e nada mais se desloca em relacao a nada.
///
/// ============================ QUAL GRADE -- E POR QUE ESSA E A QUEIXA DO DONO ============================
/// A grade era **pixel de MUNDO** (`Floor(_pos)`), e ai esta o defeito que o dono relatou como
/// *"andando pros lados o personagem fica borrado/tremendo"*. Com a camera em zoom 2, um pixel de
/// mundo sao DOIS pixels de tela: o cenario inteiro so podia rolar de 2 em 2 px de tela, nunca 1,
/// nunca 3. E o passo real de caminhada e 2,3 px de tela por quadro. O desenho saia 2,2,2,4 --
/// nenhum quadro certo, 15% deles com o passo DOBRADO. Isso e o tremor, e ele e SIMETRICO.
///
/// A grade agora e **pixel de TELA** (`Floor(_pos * zoom) / zoom`), que e a menor grade que ainda
/// deixa a arte de pixel nitida -- um pixel de tela e o menor deslocamento que um monitor sabe
/// mostrar. O erro maximo de quantizacao cai de `zoom` px de tela pra 1 px, e a sequencia vira
/// 2,3,2,2,3 (media 2,3, a certa). Em zoom 3 a melhora e de tres pra um.
///
/// O QUE ELA **NAO** FAZ, DE PROPOSITO: sair da grade de pixel de tela. Deslizar em subpixel
/// mataria o tremor de vez, mas ai o motor reamostra a arte e a imagem CINTILA andando -- o remedio
/// pior que a doenca, e o mesmo motivo pelo qual o `Settings.Zoom` e inteiro por construcao. A
/// bancada `--diagrolagem` cobra as duas coisas ao mesmo tempo: erro abaixo de 1 px de tela E o
/// cenario sempre assentando na MESMA fracao de pixel.
///
/// E o que o dono ve como assimetria nao esta neste arquivo: o sprite de perfil tem ~10 px de
/// largura contra ~26 px de altura, entao o mesmo erro vale 10% do corpo indo de lado e 3,8% indo
/// pra cima. O tremor sempre foi igual nos dois eixos; so a fracao visivel dele e que muda.
/// ==========================================================================================================
/// </summary>
public partial class LocalPlayer : Node2D
{
	[Export] public float SpeedStat = 1f;

	/// <summary>A geometria da zona. Nulo = zona sem colisao carregada (anda livre).</summary>
	public ZoneCollision? Mapa;

	/// <summary>
	/// OS OUTROS CORPOS -- o segundo plano da mesma pergunta que o <see cref="Mapa"/> responde.
	///
	/// O objeto e criado UMA vez e reenchido por quadro (ver `World.MontarGradeDeCorpos`): o
	/// `Recomecar` e O(1) e a grade nao aloca por tique, entao isto nao entra na conta do quadro.
	/// </summary>
	private readonly Jandirus.Core.World.GradeDeCorpos _corpos = new();

	private CharacterVisual _visual = null!;

	// O IRMAO QUE O `_Process` PROCURA EM TODO QUADRO. O caminho fica guardado: a `string` entregue ao
	// `GetNodeOrNull` fabrica um `NodePath` por chamada, lixo com finalizador (ver o compasso do `CharacterVisual`).
	private static readonly NodePath CaminhoDoRastro = "Rastro";

	/// <summary>
	/// ============================ DERIVADO, PORQUE 40 JA FICOU VELHO ============================
	/// Segundos que o corpo pode ficar sem poder ANDAR antes de o cliente destravar sozinho. E uma
	/// rede: "preso pra sempre" nao pode ser um estado alcancavel.
	///
	/// Isto era `40.0` cravado, com um comentario meu dizendo "generoso: a cena mais longa do jogo
	/// prende 32". Era verdade no dia em que escrevi. Depois as cenas voltaram aos tempos reais do
	/// DM e a do SSJ3 passou a prender 140 s -- entao a rede disparava aos 40 e devolvia o
	/// controle NO MEIO da cinematica. O dono viu: "durante a cinematica do nada o jogo libera ele
	/// andar dnv".
	///
	/// O salva-vidas virou o afogamento, e por um motivo que o proprio projeto ja sabia evitar: o
	/// outro cao de guarda (`Transformacao.PrazoMaximoPreso`) e `CenaMaisLonga * 2` e acompanhou a
	/// mudanca sozinho. Este ficou pra tras porque eu escrevi um NUMERO onde cabia uma CONTA.
	///
	/// Agora ele sai do catalogo: o dobro da cena mais longa, com piso de 40 s pra o caso de
	/// alguem encurtar tudo. Cena nova, por mais longa que seja, ja nasce coberta.
	/// ================================================================================
	/// </summary>
	/// <summary>A rede, pra bancada afirmar que ela cobre a cena mais longa.</summary>
	public static double SegundosAteDestravarDeTeste => SegundosAteDestravar;

	private static double SegundosAteDestravar =>
		Math.Max(40.0, Jandirus.Core.Forms.Cinematicas.CenaMaisLonga * 2.0);

	private double _presoHa;


	private Facing _facing = Facing.South;
	private Vec2 _pos;
	// (2026-12-19, o pedido 451) So guarda movimento livre feito por este corpo, nunca deslocamento imposto pelo servidor.
	internal readonly PassosPendentes451 Passos451 = new();
	private double _sendAccumulator;
	/// <summary>Quanto tempo de passo ainda nao saiu pro servidor (o relogio do envio de 30 Hz). A `--diagcparado` aperta o C no quadro
	/// em que o envio NAO sai e ja ha passo pendente, pra o contra-exemplo do pedido 288 ter o que perder.</summary>
	internal double DesdeOUltimoEnvioDeTeste => _sendAccumulator;
	/// <summary>O corpo saiu do lugar NESTE quadro (o `andando` do `_Process`, o mesmo bit do envio de 30 Hz).</summary>
	private bool _saiuDoLugarNoQuadro;
	// `internal` e nao `private`: o robo da `--diagki` anda nesta MESMA cadencia pra ser um cliente honesto.
	internal const double SendInterval = 1.0 / 30.0; // manda estado na mesma taxa do tick do servidor

	private Protocol.Activity _atividade = Protocol.Activity.Parado;
	private double _ataqueAte;
	/// <summary>(2026-12-23, o pedido 481) Quanto falta da POSE do golpe. O arremesso a acaba; o `_ataqueAte` segue travando a tecla ate a recarga vencer.</summary>
	private double _poseDoGolpe481;
	private bool _guarda;

	/// <summary>
	/// SHIFT segurado. E um PEDIDO: o servidor concede enquanto houver Ki e cobra por segundo
	/// (ver `GameServer.PodeCorrer`). Andar mais rapido do que ele concedeu so gera correcao,
	/// entao quando o Ki acaba o cliente volta sozinho ao passo normal -- a ficha avisa.
	/// </summary>
	private bool _correndo;

	/// <summary>
	/// A CADENCIA DO SOCO, em segundos, dita pelo SERVIDOR (chega na ficha). Nao e uma
	/// constante porque nao e fixa: ela sai do `Eactspeed`, que cai quando o personagem
	/// carrega Ki -- carregar poder deixa a luta mais rapida, nao so mais forte. Usar o
	/// numero do servidor tambem garante que este cliente nunca tente um golpe que la vai
	/// ser recusado por recarga.
	/// </summary>
	private double _cadencia = Protocol.AttackPoseMs / 1000.0;

	// ============================== VOO ==============================

	/// <summary>
	/// A minha altura, em pixels. NAO E PREVISTA: quem sobe, desce, cobra o Ki e derruba por
	/// exaustao e o servidor (`GameServer.Voo.cs`), e ela chega pelo snapshot.
	///
	/// Prever altura localmente seria pior do que inutil: o cliente nao sabe quanto Ki sobrou depois
	/// do dreno deste tique, entao ele erraria justamente no instante em que a altura importa -- o
	/// da queda por exaustao --, e o corpo desceria no servidor enquanto continuava subindo na tela.
	/// </summary>
	private float _altitude;

	/// <summary>
	/// A ALTURA QUE SE DESENHA -- a do servidor perseguida QUADRO A QUADRO.
	///
	/// ============================ MEDIDO: 81% DOS QUADROS PARADOS ============================
	/// A altura chega no SNAPSHOT, a 30 Hz, e a tela roda muito acima disso. Aplicada crua, a
	/// bancada mediu 81% dos 483 quadros da subida sem mexer nada -- e como a CAMERA segue a altura
	/// (`AplicarAltura`), o que treme nao e o boneco: e o mundo inteiro.
	///
	/// E o MESMO problema que o arremesso ja resolvia fatiando o passo grosso do DM no tique do
	/// servidor (`TickDoEmpurrao`), so que um andar acima: ali era passo de 0,1 s dentro de tique de
	/// 33 ms; aqui e pacote de 33 ms dentro de quadro de 8 ms. Andar e correr nunca tiveram isso
	/// porque o corpo local integra no PROPRIO quadro e o remoto tem buffer com atraso.
	///
	/// A SEPARACAO E O QUE IMPORTA: isto e SO desenho. Quem decide se o corpo atravessa parede
	/// continua sendo <see cref="_altitude"/>, o valor cru do servidor -- suavizar a REGRA poria as
	/// duas pontas em desacordo por alguns quadros, que e como nasce correcao de posicao em jogo
	/// honesto.
	/// ========================================================================================
	/// </summary>
	private float _altitudeNaTela;

	/// <summary>
	/// Quanto a altura desenhada persegue a do servidor, por segundo.
	///
	/// 25 nao e chute: a subida do servidor e de 6 tiles/s (192 px/s), e o atraso permanente de uma
	/// perseguicao exponencial e `velocidade / taxa` -- 192/25 da menos de 8 px de altura, ou 2 px
	/// no desenho. Mais lento arrasta visivelmente; mais rapido volta a deixar quadro parado.
	/// </summary>
	private const float PerseguicaoDaAltura = 25f;

	/// <summary>O que ela ja foi no quadro anterior -- so pra nao repintar o que nao mudou.</summary>
	private float _altitudeDesenhada = -1f;

	private SombraDeVoo? _sombra;

	/// <summary>
	/// SONDA: quadros com altura, e quantos deles NAO mexeram o desenho. So pras bancadas.
	///
	/// A pergunta que ela responde: a altura anda no ritmo do QUADRO ou no do PACOTE? Se metade dos
	/// quadros nao mexe nada, ela esta andando a 30 Hz contra uma tela de 60 -- e o mundo inteiro
	/// treme junto, porque a camera segue a altura.
	/// </summary>
	public static int QuadrosDeAltura, QuadrosParadosDeAltura;

	/// <summary>
	/// A altura DESENHADA, em pixels. E o que o mundo usa pra nevoa, veu e zoom, e o que a bancada
	/// le -- tudo isso e desenho, e desenho anda no ritmo do quadro.
	/// </summary>
	public float Altitude => _altitudeNaTela;

	/// <summary>O servidor mandou a minha altura. Ver o laco de snapshot em <c>World</c>.</summary>
	public void ReceberAltura(bool voando, float altitude)
	{
		_altitude = voando ? altitude : 0f;
		_voando = voando;
	}

	/// <summary>O bit de voo CRU do servidor (o do mesmo pacote da altura). So a nave pousada pergunta por ele -- ver <see cref="NavePousada"/>.</summary>
	private bool _voando;

	/// <summary>
	/// A NAVE ESTA POUSADA (v0.2.1): ao leme, sem voo, num planeta -- a pergunta do `GameServer.NavePousada`. No chao
	/// ela nao anda, e o cliente nem tenta o passo (o servidor devolveria uma correcao por pacote). Pra sair do
	/// lugar se decola: a tecla de subir.
	/// </summary>
	private bool NavePousada =>
		AoLeme && !_voando && GameClient.Instance is { } cli && !Jandirus.Core.World.Espaco.EhEspaco(cli.Zone);

	/// <summary>
	/// (2026-10-18) A NAVE ESTA DE TANQUE SECO: ao leme, com a barra dizendo zero -- a pergunta do `GameServer.ParadoPorFaltaDeCombustivel`.
	/// O dono escolheu que ela PARA DE VEZ; o servidor recusa o passo, e aqui ele nem e tentado (uma correcao por pacote seria o corpo
	/// tremendo). Abastecida, a barra volta e o corpo anda.
	/// </summary>
	private static bool NaveSemCombustivel =>
		AoLeme && GameClient.Instance is { Tanque: { Modo: 1, Capacidade: > 0, Nivel: <= 0 } };

	/// <summary>
	/// O DESTINO QUE ESPERA A DECOLAGEM (v0.2.1) -- coordenada de GALAXIA, e nao deste planeta.
	///
	/// Dono (2026-10-13): *"se a nave estiver pousada e vc colocar no nav system pra ir no piloto automatico pra algum
	/// planeta/sistema, a nave vai decolar sozinha, ir pro espaco e dps ir ate o planeta/sistema"*. Enquanto houver um
	/// aqui e o corpo estiver ao leme num planeta, o piloto SEGURA A SUBIDA (o mesmo bit da tecla -- quem decola, sobe
	/// e rompe a atmosfera e o servidor, pelas regras de sempre); chegando ao espaco ele vira o <see cref="Destino"/>.
	///
	/// ESTATICO porque atravessa a troca de zona: o corpo local e teleportado na subida, e o teleporte apaga o
	/// destino comum de proposito ("chegou noutro lugar: o piloto anterior nao vale mais") -- este e justamente o que
	/// tem de sobreviver a ela. Qualquer tecla de movimento o desliga, como ao outro.
	/// </summary>
	public static Vec2? RumoDepoisDeDecolar;

	/// <summary>Liga o piloto que decola: sobe ate o espaco e segue pro destino. Ver <see cref="RumoDepoisDeDecolar"/>.</summary>
	public static void DecolarERumar(Vec2 destinoNoEspaco) => RumoDepoisDeDecolar = destinoNoEspaco;

	/// <summary>
	/// O PILOTO QUE DECOLA, por quadro: devolve se ele esta SEGURANDO A SUBIDA agora. No espaco, entrega o destino ao
	/// piloto comum; fora do leme (desembarcou, a nave se foi), desiste em voz alta.
	/// </summary>
	private bool PilotoSegurandoASubida()
	{
		if (RumoDepoisDeDecolar is not { } rumo) return false;
		if (GameClient.Instance is not { } cli) return false;

		if (Jandirus.Core.World.Espaco.EhEspaco(cli.Zone))
		{
			RumoDepoisDeDecolar = null;
			Destino = rumo;
			Chat.Sistema("a nave saiu do planeta: rumo ao destino.");
			return false;
		}
		if (!AoLeme || _caido)
		{
			RumoDepoisDeDecolar = null;
			Chat.Sistema("piloto automatico desligado.");
			return false;
		}
		return true;
	}

	/// <summary>
	/// O SERVIDOR MANDOU: EU ESTOU COM UM RAIO NA MAO (ou parei de estar).
	///
	/// Irmao exato do <see cref="ReceberAltura"/> logo acima, e chega pelo mesmo laco de snapshot no
	/// `World`. Ver o comentario de la -- este estado e do servidor de ponta a ponta, e nao ha versao
	/// local dele pra espelhar.
	/// </summary>
	/// <param name="soAPose">
	/// O "canal" e so a POSE de um gesto (o sopro, a bola de ki): ela se desenha, mas o corpo NAO fica plantado --
	/// o servidor nunca prendeu ninguem por gesto. Ver `EntityState.CanalSoDePose`.
	/// </param>
	public void ReceberCanalDeKi(bool canal, bool atirando, bool soAPose = false)
	{
		_canalDeKi = canal && !soAPose;
		_raioSaindo = canal && atirando;
	}

	/// <summary>Ha um canal de ki de pe neste corpo -- carregando OU atirando. Ver `Protocol.Pose.Canalizando`.</summary>
	private bool _canalDeKi;

	/// <summary>
	/// DEFEITO INJETADO (bancada): o corpo local ignora o olhar que o servidor cravou -- quem atira em alguem
	/// marcado se ve de costas pro proprio tiro, e o pacote de movimento seguinte manda o olhar velho de volta.
	/// E o jogo sem a metade de ca do `S2C.Olhar`. Falso em jogo, sempre.
	/// </summary>
	public static bool OlharDoServidorIgnoradoDeTeste;

	/// <summary>
	/// O SERVIDOR VIROU O MEU CORPO (`S2C.Olhar`). Hoje e o ataque de ki com alguem marcado: o tiro sai no alvo
	/// e o corpo encara o tiro (dono, 2026-10-09 -- a regra esta em `MiraDeKi`).
	///
	/// ============================ POR QUE NAO BASTA O SERVIDOR VIRAR ============================
	/// A direcao que ele calcula so viaja pros OUTROS, no snapshot. O meu sprite e desenhado por mim, com a
	/// direcao que saiu do MEU movimento -- e e essa que o pacote de input leva de volta. Sem esta metade eu me
	/// veria de costas pro proprio tiro. E a mesma frase do soco no marcado, la embaixo no `LerAcoes`; a diferenca
	/// e que o soco eu sei de antemao que vou dar, e o tiro quem decide que SAIU (Ki, recarga, carga do raio que
	/// fechou) e o servidor.
	///
	/// E O OLHAR FICA CRAVADO PELO MESMO PRAZO DE LA (`MiraDeKi.OlharDoTiroMs`): quem atira andando teria o
	/// olhar reescrito pelo passo no quadro seguinte, e as duas pontas voltariam a discordar -- o servidor
	/// segurando o corpo virado pro alvo e a minha tela nao.
	/// ============================================================================================
	/// </summary>
	public void ReceberOlhar(Facing olhar)
	{
		if (OlharDoServidorIgnoradoDeTeste) return;
		_facing = olhar;
		_olharCravadoPor = Jandirus.Core.Combat.MiraDeKi.OlharDoTiroMs / 1000.0;
	}

	/// <summary>Quantos segundos o olhar ainda e do servidor. Ver <see cref="ReceberOlhar"/>.</summary>
	private double _olharCravadoPor;

	/// <summary>
	/// O raio JA ESTA SAINDO da mao (o `beaming` do DM), e nao so sendo reunido.
	///
	/// SAO DOIS CAMPOS E NAO UM `enum` de tres estados de proposito: cada um responde a UMA pergunta
	/// que ja tem consumidor -- `_canalDeKi` diz "o corpo esta preso" e `_raioSaindo` diz "a pose e a
	/// do feixe". Um enum obrigaria os dois leitores a conhecer os tres valores pra responder a sua
	/// metade.
	/// </summary>
	private bool _raioSaindo;

	/// <summary>
	/// ESTOU NADANDO. Vem da FICHA (`SheetState.Nadando`), e nao do snapshot nem de um palpite local.
	///
	/// ============================ POR QUE ELE NAO E LOCAL ============================
	/// Nadar parece um estado do teclado (aperta N, liga), e nao e: o servidor pode RECUSAR (fora
	/// d'agua, nocauteado) e pode DESLIGAR sozinho (a agua acabou, o Ki acabou). Um espelho local
	/// otimista acertaria no caso comum e mentiria exatamente nos quatro casos em que a resposta
	/// importa -- e um cliente que se acha nadando em terra seca preveria o passo por uma regra que
	/// o servidor ja nao aceita, o que vira correcao de posicao (o corpo tremendo) em jogo honesto.
	///
	/// A FICHA E CONTINUA (5 Hz, e na hora quando muda), entao nao ha evento a perder. Mesmo canal e
	/// mesmo motivo do `Empurrado`, que e a outra coisa que muda COMO este corpo atravessa o mundo.
	/// ================================================================================
	/// </summary>
	private bool _nadando;

	/// <summary>
	/// COMO ESTE CORPO ESTA ATRAVESSANDO AGORA -- a MESMA funcao que o servidor chama
	/// (<c>ClasseDeAgua.ModoDe</c>), com o mesmo estado, pra que nao exista a faixa em que uma ponta
	/// passa pela agua e a outra recusa.
	///
	/// O `_empurrado` nao entra: durante o arremesso este metodo nem e alcancado -- o `_Process`
	/// devolve antes, deslizando ate a posicao que o servidor confirmou (e la o modo `Arremessado`
	/// e escolhido no `TickDoEmpurrao`, no servidor).
	/// </summary>
	private ModoDeTravessia ModoDoCorpo =>
		ClasseDeAgua.ModoDe(arremessado: false, noAr: _altitude > 0f, nadando: _nadando);

	/// <summary>
	/// ============================ O SERVIDOR ESTA DIRIGINDO ESTE CORPO ============================
	/// Chega no snapshot, 30x/s, junto da altura (ver `World.AoReceberSnapshot`). Enquanto
	/// <paramref name="semRedeas"/> for verdade este corpo e PASSAGEIRO: a posicao vira alvo a
	/// perseguir e a pose vem de quem dirige, exatamente como um `RemotePlayer` sempre fez.
	///
	/// O ESTADO NAO TEM PRAZO NEM CONTADOR de proposito. Ele e reafirmado a cada pacote, entao no
	/// quadro em que o servidor parar de dizer "sem redeas" o corpo volta a ser do dono -- e nao ha
	/// como isto virar a trava permanente que ja travou jogador neste projeto (o portao global de
	/// input, cujo contador `static` sobrevivia ate ao respawn -- ver `_Process`).
	/// ============================================================================================
	/// </summary>
	public void ReceberPosse(bool semRedeas, Vec2 pos, Facing facing, bool andando, Protocol.Pose pose)
	{
		if (semRedeas && !_semRedeas)
		{
			// COMECOU AGORA. O corpo local guarda estados que o dono ligou e que o servidor acabou de
			// desligar sozinho (`TomarAsRedeas` zera a guarda). Sem esta faxina, largar as teclas
			// depois da possessao nao geraria pacote -- as duas pontas discordariam calado.
			_alvoDaPosse = pos;               // comeca perseguindo de onde estou: nada de salto inicial
			_guarda = false;
			_correndo = false;
			LargarAAtividade();               // o servidor desligou o treino e a meditacao (`LargarOInput`)
			if (Destino != null) { Destino = null; Chat.Sistema("piloto automatico desligado."); }
			Chat.Sistema("o seu corpo nao te obedece.");
		}

		_semRedeas = semRedeas;
		// (2026-10-18) O OLHO DE QUEM OBSERVA UMA NAVE persegue o mesmo ponto: e o servidor que o leva com o casco -- ver `SeguirANaveObservada`.
		if (!semRedeas && Observando) _alvoDaPosse = pos;
		if (!semRedeas) return;

		_alvoDaPosse = pos;
		_facing = facing;      // pra as redeas voltarem com o corpo olhando pra onde ele esta olhando
		_andandoNaPosse = andando;

		// A POSE DE GOLPE E EVENTO, nao estado: reinicia a animacao a cada soco novo, senao uma
		// sequencia de golpes vira um ciclo continuo. E o MESMO tratamento do `RemotePlayer.Receive`
		// -- e tem que ser, porque quem esta desenhando e o mesmo servidor pros dois.
		if (pose == Protocol.Pose.Atacando && _poseDaPosse != pose)
			_visual.RestartState("attack", Protocol.AttackPoseMs / 1000.0);
		else _visual.SetPose(pose);
		_poseDaPosse = pose;
	}

	/// <summary>Quem dirige este corpo e o servidor. Ver <see cref="ReceberPosse"/>.</summary>
	private bool _semRedeas;

	/// <summary>Ate onde quem dirige ja levou o corpo -- o cliente persegue este ponto.</summary>
	private Vec2 _alvoDaPosse;

	/// <summary>Andando e pose ditados por quem dirige. A animacao sai daqui, e nao do teclado.</summary>
	private bool _andandoNaPosse;
	private Protocol.Pose _poseDaPosse = Protocol.Pose.Normal;

	// =====================================================================
	// (2026-10-18) O OLHO DE QUEM OBSERVA UMA NAVE DE FORA
	// =====================================================================
	/// <summary>
	/// ESTOU OBSERVANDO UMA NAVE DE FORA? O corpo de verdade ficou de pe na ponte; este e so o olho, e ele anda com a nave. Quem diz e o
	/// servidor (`S2C.Observando`, `GameClient.Observando`). Ver `GameServer.NaveObservar.cs`.
	/// </summary>
	private static bool Observando => GameClient.Instance?.Observador == true;

	/// <summary>
	/// (2026-10-18) O MEU CORPO ESTA POSSUIDO PELO NEO TUFFLE? Quem anda no meu lugar e o corpo dele, com a minha cara; o meu esta escondido
	/// andando junto, e eu so assisto (`S2C.Possuido`, `GameClient.PossuidoPor`). Ver `GameServer.NeoTuffle.cs`.
	/// </summary>
	private static bool Possuido => GameClient.Instance?.PossuidoPor > 0;

	/// <summary>Fui eu que escondi o boneco por estar observando (ou possuido)? (Pra devolve-lo ao acabar, e so entao.)</summary>
	private bool _escondidoPeloOlho;

	/// <summary>
	/// (2026-10-18) O DONO DO CORPO POSSUIDO ASSISTE: o boneco dele some (quem o mundo ve e o Tuffle, com a cara dele), e a camera fica onde o
	/// corpo do possessor esta DESENHADO -- o mesmo "onde ele esta desenhado" do olho da nave com piloto. Sem o corpo dele na tela ainda
	/// (o pacote do possessor nao chegou), persegue o ponto que o servidor manda.
	/// </summary>
	private void SeguirOPossessor(double delta)
	{
		if (_visual.Visible) { _visual.Visible = false; _escondidoPeloOlho = true; }

		if (World.Instancia?.CorpoDoPossessor() is { } corpo)
		{
			_pos = new Vec2(corpo.Position.X, corpo.Position.Y);
			_alvoDaPosse = _pos;
		}
		else
		{
			Vec2 falta = _alvoDaPosse - _pos;
			_pos = falta.LengthSquared > SaltoDoOlho * SaltoDoOlho
				? _alvoDaPosse
				: _pos + falta * MathF.Min(1f, (float)(delta * PerseguicaoDaPosse));
		}
		Desenhar();
	}

	/// <summary>
	/// DEFEITO INJETADO (`--diagcapital`, C10): o olho de quem observa continua com o boneco desenhado -- um personagem de pe no meio do
	/// espaco, ao lado do casco. Lido pela propria linha que esconde. Falso em jogo, sempre.
	/// </summary>
	public static bool OlhoComCorpoDeTeste;

	/// <summary>
	/// O SALTO QUE O OLHO NAO PERSEGUE: o casco de 39x anda ~208 px entre dois snapshots, mais que o corte da posse (160 px) -- com aquele
	/// corte o olho cravaria a cada pacote e o mundo andaria aos trancos. A troca de zona (o pouso, a decolagem) chega por outro caminho
	/// (`Teleportar`), entao aqui so sobra o salto de verdade: o leme trocou de mao no meio da viagem.
	/// </summary>
	private const float SaltoDoOlho = 1500f;

	/// <summary>
	/// O OLHO SEGUE A NAVE: com alguem ao leme, fica onde o corpo do piloto esta DESENHADO -- e nele que a nave e desenhada, e e o mesmo
	/// "onde ele esta desenhado" do colo (`_carregador`), sem um quadro de atraso; sem piloto (parada, a deriva, seguindo sozinha),
	/// persegue o ponto que o servidor manda, como o corpo sem redeas -- e a nave e desenhada no proprio olho (`World.AtualizarNaveObservada`).
	/// O boneco some: o olho nao tem corpo.
	/// </summary>
	private void SeguirANaveObservada(double delta)
	{
		if (_visual.Visible && !OlhoComCorpoDeTeste) { _visual.Visible = false; _escondidoPeloOlho = true; }

		if (World.Instancia?.CorpoDoPilotoObservado() is { } piloto)
		{
			_pos = new Vec2(piloto.Position.X, piloto.Position.Y);
			_alvoDaPosse = _pos;   // quando o leme ficar vazio, o olho segue dali, sem pulo
		}
		else
		{
			Vec2 falta = _alvoDaPosse - _pos;
			_pos = falta.LengthSquared > SaltoDoOlho * SaltoDoOlho
				? _alvoDaPosse
				: _pos + falta * MathF.Min(1f, (float)(delta * PerseguicaoDaPosse));
		}
		Desenhar();
		_visual.SetMotion(_facing, false);
	}

	/// <summary>
	/// Quanto o corpo persegue, por segundo, o ponto que o servidor mandou.
	///
	/// PERSEGUIR e nao teleportar: o ponto chega a 30 Hz e a tela roda acima disso, entao aplica-lo
	/// cru deixaria a maioria dos quadros parada e o resto saltando -- e como a camera e FILHA deste
	/// no, o que treme nao e o boneco, e o mundo inteiro. E o mesmo argumento (e o mesmo remedio) da
	/// altura de voo, ver <see cref="PerseguicaoDaAltura"/>.
	///
	/// 20 deixa o atraso permanente em `velocidade / taxa` -- uns 10 px na velocidade de caminhada,
	/// constante, que nao se acumula. Salto grande (teleporte, troca de zona) nao se interpola: ver
	/// <see cref="SaltoDaPosse"/>.
	/// </summary>
	private const float PerseguicaoDaPosse = 20f;

	/// <summary>
	/// Acima disto o ponto novo nao e perseguido, e CRAVADO. E o mesmo corte do `RemotePlayer`:
	/// corpo nenhum anda tanto entre dois snapshots, entao so ha uma explicacao possivel (teleporte,
	/// volta do planeta, troca de zona) -- e teleporte nao se desliza.
	/// </summary>
	private const float SaltoDaPosse = 160f;

	public override void _Ready()
	{
		_visual = GetNode<CharacterVisual>("Visual");
		_sombra = new SombraDeVoo { Name = "SombraDeVoo" };
		AddChild(_sombra);
		_pos = new Vec2(Position.X, Position.Y);   // o World ja nasceu com o spawn no construtor
		Desenhar();

		// O FILHO QUE NASCER DAQUI PRA FRENTE COM O CORPO NO AR sobe na hora -- ver `SubirComOVoo.AoNascer`.
		// Sinal do proprio node: morre com ele, nao ha o que cancelar.
		ChildEnteredTree += LevantarFilhoNovo;

		if (GameClient.Instance is not { } cli) return;

		cli.PosicaoCorrigida451 += OnCorrected;
		// A velocidade vem da FICHA que o servidor calculou. Andar mais rapido do que ele
		// concedeu so gera correcao, entao nao existe motivo pra divergir.
		cli.SheetUpdated += OnSheet;
		cli.ZoneChanged += OnZone;
		cli.MineracaoMudou += OnMineracao;
		cli.EfeitoCaiu += OnAtividadeCaiu;
		cli.CorpoAtualizado += OnCorpo;
		if (cli.Corpo.Count > 0) OnCorpo(cli.Corpo);
		if (cli.Sheet.SpeedStat > 0) SpeedStat = cli.Sheet.SpeedStat;
	}

	public override void _ExitTree()
	{
		if (GameClient.Instance is not { } cli) return;
		cli.PosicaoCorrigida451 -= OnCorrected;
		cli.SheetUpdated -= OnSheet;
		cli.ZoneChanged -= OnZone;
		cli.MineracaoMudou -= OnMineracao;
		cli.EfeitoCaiu -= OnAtividadeCaiu;
		cli.CorpoAtualizado -= OnCorpo;
	}

	private void OnSheet(SheetState ficha)
	{
		if (ficha.SpeedStat > 0) SpeedStat = ficha.SpeedStat;
		if (ficha.SocoMs > 0) _cadencia = ficha.SocoMs / 1000.0;
		if (ficha.Empurrado && !_empurrado) _alvoDoVoo = _pos;   // comeca o voo de onde estou
		_ultimaFicha = ficha;
		_caido = Caido(ficha);
		// O ANGULO DO CORPO DEITADO VEM DO SERVIDOR, e SO daqui -- 2 bits no Estado, aplicados a CADA
		// pacote, como o `RemotePlayer` faz com o snapshot. Ter duas fontes (o `_facing` local e o do
		// servidor) foi o defeito que o dono fotografou nas duas telas, e depois o corpo "girando
		// bugado" no arremesso: um escrevia o angulo por quadro e o outro o desfazia.
		//
		// ============================ NAO E "SO NO INSTANTE DA QUEDA", E ISSO E DO DM ============================
		// Havia aqui um `caiuAgora` calculado e nunca usado, e um comentario prometendo girar so na
		// queda. Quem decide se o corpo caido acompanha e o SERVIDOR: o vivo derrubado gira quando
		// apanha (`M.dir = get_dir(M,src)`, `CombatMovement.dm:302`) e o morto nunca gira (o cadaver do
		// DM e um `/obj`, e aqui e o `ServerPlayer.ApontarRumoDoGolpe` que o recusa). Se ESTA ponta
		// aplicasse o angulo uma vez so, a minha tela e a de quem me olha discordariam no primeiro
		// golpe que me virasse no chao -- que e exatamente o par de fotos de onde este bloco nasceu.
		// =======================================================================================================
		// O NOCAUTE usa o sprite DEITADO; o arremesso usa o ACORDADO. Sao duas tabelas de rotacao
		// diferentes -- ver `CharacterVisual.VoarPara`.
		var dir = (Facing)((ficha.Estado >> 6) & 3);
		_dirDoCorpo = dir;   // a folha do voo tambem sai daqui -- ver _Process
		// (2026-12-22, o pedido 481) O ARREMESSO VEM ANTES DA QUEDA: o desmaiado que ainda voa usa o quadro de voo, e so deita no pouso.
		if (ficha.Empurrado && !ficha.PuxadoNaFusao) _visual.Arremessar(dir);
		else if (_caido) _visual.DeitarPor(dir);
		// O PUXAO DA FUSAO NAO GIRA O CORPO. Ele e dirigido pelo servidor como o arremesso (mesmo bit
		// `Empurrado`, mesma correcao, mesmo deslize), mas quem esta sendo puxado pro outro esta DE PE
		// -- com a rotacao do arremesso, dois lutadores atraidos no eixo vertical apareceriam de cabeca
		// pra baixo deslizando um pro outro. Ver `SheetState.PuxadoNaFusao`.
		else _visual.GirarPara(default);
		bool pousou = _empurrado && !_puxadoNaFusao && !ficha.Empurrado;
		_empurrado = ficha.Empurrado;   // o servidor esta dirigindo o corpo: ver _Process
		_agarrado = ficha.Agarrado;     // ...e este diz que alguem o segura: a tecla de andar vira a luta. Ver `Debatendo`
		_segurando = ficha.Segurando;           // ...EU seguro alguem: o soco nao e soco, e o aperto. Ver `LerAcoes`
		_estrangulando = ficha.Estrangulando;   // ...e apertando o pescoco dele eu fico plantado. Ver `PorQueNaoAnda`
		// (2026-10-17) ...e enterrado (a larva do bio-androide) tambem -- e me vejo meio transparente sobre a terra. Ver `MostrarEnterrado`.
		if (ficha.Enterrado != _enterrado)
		{
			_enterrado = ficha.Enterrado;
			MostrarEnterrado(_enterrado);
		}
		_puxadoNaFusao = ficha.PuxadoNaFusao;   // ...e este diz que ele NAO esta sendo arremessado
		_nadando = ficha.Nadando;       // ...e este diz por ONDE ele passa: ver _nadando
		// (2026-12-23, o pedido 481) QUEM POUSA ACORDADO ESCOLHE A POSE AQUI, e o golpe que o arremesso cortou acaba, como no servidor
		// (`ServerPlayer.GolpeCortado`). Sem isto o corpo ficava no quadro de voo, de pe no chao, e a guarda erguida no pouso nao aparecia, ate o
		// relogio do golpe vencer: enquanto ele corre o `LerAcoes` nao escolhe pose nenhuma.
		if (pousou && !_caido && !VooFicaNoPousoDeTeste)
		{
			_poseDoGolpe481 = 0;
			PorAPoseDoCorpo();
		}
		_visual.MostrarRabo(ficha.Rabo);
		// 3% de folga sobre o custo de um segundo de corrida: no fio do Ki, correr e desistir
		// a cada quadro daria um solavanco a cada passo
		_temKiPraCorrer = ficha.MaxKi <= 0 || ficha.Ki > ficha.MaxKi * 0.03;

		// A FICHA NAO ACENDE MAIS AURA NENHUMA.
		//
		// Ela acendia -- `Definir(_carregando || _sobrecarregado, ...)` -- e esse era o SEGUNDO
		// ponto do defeito que o dono viu: mesmo consertando a tecla, o proximo pacote de ficha
		// (varios por segundo) religava a luz que o servidor tinha negado. Quem sabe se a carga
		// esta acontecendo e o servidor, e ele ja avisa pelo canal de efeito.
	}

	/// <summary>Nocauteado ou morto: o servidor recusa qualquer passo, entao aqui nem se tenta.</summary>
	/// <summary>
	/// ============================ "NAO POSSO AGIR" E "ESTOU NO CHAO" SAO A MESMA COISA -- E OLHAM A ZONA ============================
	/// Ja foram duas: a pose (`_deitado`) aprendeu a olhar a zona quando o dono se viu deitado no Outro
	/// Mundo, e `_caido` ficou no `SheetState.Imobilizado` cru (`KO || Morto`) "de proposito, porque quem
	/// recusa o passo do morto e o servidor". O servidor deixou de recusar em 2026-09-04 (o morto de pe
	/// anda, corre, luta, treina) e o cliente ficou pra tras: *"quando o personagem morre ele nao
	/// consegue se mover no outro mundo, so os menus abrem, mas movimentos, meditacao etc nao
	/// funcionam"* -- o `if (_caido)` do `LerAcoes` retornava antes de ler qualquer tecla.
	///
	/// Agora e UMA regra, a do servidor, lida da MESMA funcao (<see cref="Caido"/> -> `Alem.MortoDePe`,
	/// que e a mesma que `ServerPlayer.Deitado` e `PodeMexerOCorpo` perguntam): caido = nocauteado, ou
	/// morto FORA do Outro Mundo (o cadaver dos 2 s). O `Empurrado` (o arremesso) continua tendo tabela
	/// propria, que e o `TiquesDeVoo` do outro lado.
	///
	/// E ELA E REAVALIADA NA TROCA DE ZONA (<see cref="OnZone"/>), nao so na ficha: a viagem pro Outro
	/// Mundo muda a resposta sem mudar um bit da ficha, e uma ficha que so chega "quando algum numero
	/// mexeu" deixaria o fantasma preso ate o proximo pacote.
	/// ==============================================================================================================
	/// </summary>
	private bool _caido;

	/// <summary>A ultima ficha que chegou, pra <see cref="OnZone"/> reavaliar <see cref="_caido"/> quando so a zona muda.</summary>
	private SheetState? _ultimaFicha;

	/// <summary>Só bancada: o corpo local se da por caido (nao le teclas de acao nem de passo)?</summary>
	public bool CaidoDeTeste => _caido;

	private void OnZone(ZoneKey zona, Vec2 onde)
	{
		Passos451.Limpar();
		if (_ultimaFicha is { } f) _caido = Caido(f);

		// SAIU DE UMA MENTE: o corpo acorda PARADO. O servidor desliga o `med`/`train` na saida do transe
		// (`GameServer.LimparOCombateDaMente`) sem mandar pacote, e sem esta linha a pose e o HUD daqui
		// continuariam dizendo "MEDITANDO" de um corpo que o resto do mundo ve de pe -- e o M seguinte
		// mandaria um "parado" que nao para nada.
		bool saiuDaMente = Jandirus.Core.World.DimensaoMental.EhAMente(_zonaDeAntes)
						   && !Jandirus.Core.World.DimensaoMental.EhAMente(zona);
		_zonaDeAntes = zona;
		if (saiuDaMente) LargarAAtividade();
	}

	/// <summary>A zona em que este corpo estava antes da ultima troca. Ver <see cref="OnZone"/>.</summary>
	private ZoneKey _zonaDeAntes;

	/// <summary>
	/// O <see cref="ServerPlayer.Deitado"/> do lado de ca, menos o arremesso (que ja tem caminho
	/// proprio logo acima). Ver <see cref="_caido"/>.
	/// </summary>
	public static bool Caido(SheetState f) => f.KO || Cadaver(f);

	/// <summary>
	/// (v0.3.0) O CADAVER, do lado de ca: morto e deitado -- nem de pe num lugar de morto (o Outro Mundo, a mente), nem de
	/// visita com o passe do Enma. E o `GameServer.EhCadaver` lido da mesma regra; a telinha do meditar o pergunta pra apagar a
	/// meditacao profunda (`DimensaoMental.PorQueNaoMergulhar`).
	/// </summary>
	public static bool Cadaver(SheetState f) =>
		f.Morto && !(f.EmVisita && !VisitaDeitaDeTeste)
		&& !Jandirus.Core.World.Alem.MortoDePe(true, GameClient.Instance?.Zone.Name ?? "");

	/// <summary>
	/// DEFEITO INJETADO (bancada `--diagv030`): o bit do passe do Enma (`SheetState.EmVisita`) e ignorado -- o morto que
	/// visita os vivos se ve deitado na propria tela, como o cadaver (o jogo de antes).
	/// </summary>
	public static bool VisitaDeitaDeTeste;

	/// <summary>
	/// PRENSADO NO CHAO pela gravidade ou pelo peso -- a mesma regra que o servidor aplica em
	/// `PodeMexerOCorpo`, lida da MESMA funcao do `Core` e do MESMO numero que veio no fio.
	///
	/// E uma propriedade e nao um campo de proposito: nao ha o que sincronizar nem o que esquecer de
	/// limpar. Tirar o peso ou sair do planeta muda a razao no proximo pacote de atributos e o corpo
	/// anda de novo -- sem um bit pendurado esperando alguem apaga-lo.
	/// </summary>
	private static bool Prensado =>
		GameClient.Instance is { } c
		&& c.Atributos.Esmagamento >= Jandirus.Core.Stats.Esmagamento.RazaoQuePrende;

	/// <summary>
	/// (2026-10-23) SO A GRAVIDADE ME SEGURA, E EU ME ARRASTO -- o desmaiado pelo esmagamento e o prensado de pe (dono). Quem sabe e o
	/// SERVIDOR (o porque do desmaio nao viaja), pelo bit da ficha (`SheetState.SoRasteja`); o passo e o `SpeedStat` da MESMA ficha, ja no
	/// quarto -- as duas pontas pelo mesmo numero, sem correcao. Abre so o passo: sem corrida, e o corpo deitado nao vira.
	/// </summary>
	private bool SoRasteja => _ultimaFicha?.SoRasteja == true && !RastejoIgnoradoDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (robo `--diagrastejo`): o cliente ignora o bit -- caido ou prensado pela gravidade, nao tenta o passo (o jogo de
	/// antes de 2026-10-23). Lido pelo <see cref="SoRasteja"/>. Falso em jogo, sempre.
	/// </summary>
	public static bool RastejoIgnoradoDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (robo `--diagrastejo`): quem se arrasta pede a corrida com o SHIFT, e o servidor a recusa -- o passo local sairia no
	/// dobro do que ele confere (correcao por pacote). Lido pela linha do `querCorrer`, no `_Process`. Falso em jogo, sempre.
	/// </summary>
	public static bool RastejoCorreDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (robo `--diagrastejo`): o desmaiado que se arrasta vira o olhar pro lado da tecla. Lido pela linha do olhar, no
	/// `_Process`. Falso em jogo, sempre.
	/// </summary>
	public static bool DeitadoViraNoRastejoDeTeste;

	/// <summary>
	/// O QUE O MEU CORPO PERDEU -- a conta de bracos e pernas do `DebuffsDeMembro`, refeita a cada `S2C.Corpo`
	/// (<see cref="OnCorpo"/>) e nao a cada quadro. E a MESMA conta que o servidor faz no `PodeMexerOCorpo` e na
	/// corrida: as duas pontas decidem pelo mesmo corpo e pela mesma funcao, que e o que impede este cliente de
	/// tentar o passo que la vai ser recusado (uma correcao por pacote -- o corpo tremendo).
	/// </summary>
	private Jandirus.Core.Combat.DebuffsDeMembro.Perdas _perdas;

	private void OnCorpo(List<Protocol.ParteState> partes) => _perdas = MenuJogo.PerdasDe(partes);

	/// <summary>Ao leme, a nave nao anda com as pernas do piloto: as duas regras de perna nao valem (como no servidor).</summary>
	private static bool AoLeme => GameClient.Instance is { VeiculoMontado.Length: > 0 };

	/// <summary>(2026-10-31) Este corpo pede a corrida agora? SO PRA BANCADA (`--diagpodtanque`, o shift ao leme).</summary>
	internal bool CorrendoDeTeste => _correndo;

	/// <summary>
	/// DEFEITO INJETADO (`--diagcapital`): ao leme, a pose volta a ser a de voo -- o jogo de antes de 2026-10-18 (*"o personagem fica voando quando
	/// eu piloto a nave"*). Falso em jogo, sempre.
	/// </summary>
	public static bool AoLemeVoaDeTeste;

	/// <summary>
	/// SEM AS DUAS PERNAS, NO CHAO -- `legsLost >= 2 && !flight` (`movement handler.dm:133`): a pergunta do
	/// `GameServer.SemPernasNoChao`, com a mesma altura (a crua, do snapshot). Levantar voo solta o corpo.
	/// </summary>
	private bool SemPernasNoChao =>
		_altitude <= 0f && !Jandirus.Core.Combat.DebuffsDeMembro.AndaNoChao(_perdas) && !AoLeme;

	/// <summary>SEM UMA PERNA NAO HA CORRIDA NO CHAO (`speedy.dm:36`) -- a pergunta do `GameServer.SemPernaPraCorrer`.</summary>
	private bool SemPernaPraCorrer =>
		_altitude <= 0f && !Jandirus.Core.Combat.DebuffsDeMembro.Corre(_perdas) && !AoLeme;

	/// <summary>O motivo que o <see cref="PorQueNaoAnda"/> devolve pra quem perdeu as duas pernas.</summary>
	private const string MotivoSemPernas = "sem as duas pernas (no chao, so voando)";

	/// <summary>Quando a proxima frase de membro pode sair (relogio do motor, em ms): a tecla e SEGURADA, a frase nao.</summary>
	private ulong _avisoDeMembroEm;

	private void AvisarDoMembro(string frase)
	{
		ulong agora = Time.GetTicksMsec();
		if (agora < _avisoDeMembroEm) return;
		_avisoDeMembroEm = agora + 4000;
		Chat.Sistema(frase);
	}

	private static bool TeclaDeAndarApertada() =>
		Teclas.Segura417("move_right") || Teclas.Segura417("move_left")
		|| Teclas.Segura417("move_down") || Teclas.Segura417("move_up");

	/// <summary>
	/// (2026-10-20) NO ESPACO SO SE ANDA VOANDO -- a pergunta do `GameServer.ParadoNoEspaco`, com o bit de voo CRU do snapshot (o do mesmo
	/// pacote da altura) e a zona do fio. Ao leme quem anda e a nave, como la. O servidor recusa o passo; aqui ele nem e tentado -- senao seria
	/// uma correcao por pacote, o corpo tremendo no vazio.
	///
	/// O BIT, E NAO A ALTURA, deste lado: o servidor ainda aceita o passo enquanto o corpo desce ate a altura zero, e parar ANTES dele nunca
	/// gera correcao (so andar depois dele geraria). Ligar o voo solta o corpo assim que o snapshot o diz no ar.
	/// </summary>
	private bool ParadoNoEspaco =>
		!_voando && !AoLeme && !APeNoEspacoAndaDeTeste && GameClient.Instance is { } cli && Jandirus.Core.World.Espaco.EhEspaco(cli.Zone);

	/// <summary>
	/// DEFEITO INJETADO (bancada `--diagespacovoo`): no espaco o cliente volta a prever o passo de quem nao voa -- e o servidor o devolve a cada
	/// pacote. Lido pela propria linha do <see cref="ParadoNoEspaco"/>. Falso em jogo, sempre.
	/// </summary>
	public static bool APeNoEspacoAndaDeTeste;

	/// <summary>O motivo que o <see cref="PorQueNaoAnda"/> devolve a quem esta parado no espaco.</summary>
	private const string MotivoNoEspaco = "no espaco sem voar (so voando se sai do lugar)";

	/// <summary>
	/// DEFEITO INJETADO (bancada `--diagv020`): agarrado, o bit de andar volta a ser so o deslocamento -- que e
	/// zero, porque o corpo preso nao integra tecla. Ninguem se debate. Falso em jogo, sempre.
	/// </summary>
	public static bool AgarradoNaoSeDebateDeTeste;

	/// <summary>
	/// ESTOU ME DEBATENDO: alguem me segura e eu aperto uma direcao (dono, 2026-10-12: *"vc deveria ter a opçao de
	/// ficar tentando sair do grab clicando nos botoes de se mover"*; `movement handler.dm:222-255`). Escrevendo
	/// num campo de texto ninguem se debate: a letra e da frase.
	/// </summary>
	private bool Debatendo => _agarrado && !_caido && !AgarradoNaoSeDebateDeTeste && !Foco.Digitando && TeclaDeAndarApertada();

	/// <summary>O que o proximo pacote de estado diria no bit de andar, parado: a intencao de quem esta preso. So pra bancada.</summary>
	public bool DebatendoDeTeste => Debatendo;

	/// <summary>Estou sendo ARREMESSADO -- quem move o corpo agora e o servidor.</summary>
	private bool _empurrado;

	/// <summary>A pose de andar que nao some num toque de tecla. Ver <see cref="PassoSegurado"/>.</summary>
	private PassoSegurado _passo = new();

	/// <summary>
	/// ALGUEM ME SEGURA (`SheetState.Agarrado`): o corpo nao integra tecla -- e a tecla de andar apertada vira a
	/// INTENCAO de se soltar, mandada no bit `InputAndando` do mesmo pacote de sempre. Ver o `_Process`.
	/// </summary>
	private bool _agarrado;

	/// <summary>
	/// ...E O QUE ME MOVE E O PUXAO DA FUSAO, e nao um golpe. Ver <see cref="SheetState.PuxadoNaFusao"/>:
	/// o <see cref="_empurrado"/> continua ligado (ele e o que faz este cliente parar de integrar tecla),
	/// e este bit tira as duas coisas que sao do ARREMESSO e nao do puxao -- a rotacao de 90 graus do
	/// corpo e a direcao "de onde veio a pancada".
	/// </summary>
	private bool _puxadoNaFusao;

	/// <summary>EU SEGURO ALGUEM (`SheetState.Segurando`): a tecla de golpe vira o estrangulamento, e NAO toca a pose de soco.</summary>
	private bool _segurando;

	/// <summary>EU ESTOU APERTANDO O PESCOCO DE ALGUEM (`SheetState.Estrangulando`): o corpo fica plantado.</summary>
	private bool _estrangulando;

	/// <summary>(2026-10-17) A MINHA LARVA ESTA ENTERRADA (`SheetState.Enterrado`): plantada, e so eu a vejo.</summary>
	private bool _enterrado;

	/// <summary>
	/// (2026-10-17) A LARVA ENTERRADA NA MINHA TELA: o corpo meio transparente sobre o montinho de terra (<see cref="MonteDeTerra"/>). Os outros
	/// nao me veem (o `Oculto` do snapshot); eu preciso saber onde estou e que estou la embaixo.
	/// </summary>
	private void MostrarEnterrado(bool enterrado)
	{
		bool sinal = enterrado && !EnterradoSemSinalDeTeste;
		_visual.MostrarEnterrado(sinal);
		MonteDeTerra? monte = GetNodeOrNull<MonteDeTerra>(MonteDeTerra.NomeDoNode);
		if (sinal && monte == null) AddChild(new MonteDeTerra { Name = MonteDeTerra.NomeDoNode });
		else if (!sinal && monte != null)
		{
			RemoveChild(monte);
			monte.QueueFree();
		}
	}

	/// <summary>
	/// DEFEITO INJETADO (robo `--diaglarva`): enterrada, a larva se ve como na superficie -- opaca e sem o montinho. Lido pelo
	/// <see cref="MostrarEnterrado"/>. Falso em jogo, sempre.
	/// </summary>
	public static bool EnterradoSemSinalDeTeste;

	/// <summary>
	/// QUEM ME LEVA NO COLO (o node do corpo que me carrega), ou nulo -- do `EntityState.LevadoPor`, pelo `World`.
	/// Enquanto vale, o meu corpo e desenhado onde ELE e desenhado: o servidor crava a minha posicao na dele todo
	/// tique, e seguir essas correcoes cruas me poria um decimo de segundo A FRENTE do corpo que me carrega (ele e
	/// desenhado pela interpolacao). Ver `RemotePlayer.Carregador`, que e a outra metade.
	/// </summary>
	private Node2D? _carregador;

	public void ReceberCarregador(Node2D? quem) => _carregador = quem;

	// (2026-11-01, o pedido 219) ...OU DENTRO DE UMA GOSMA: *"a camera do jogador segue a gosma"* -- o `LevadoPor` e a gosma, e o corpo vai onde
	// ela e desenhada, pelo mesmo caminho do colo (a camera e filha do corpo). Ver `ReceberGosma`.
	private bool LevadoNoColo =>
		(_agarrado || (_naGosma && !GosmaSemCameraDeTeste)) && !RemotePlayer.AgarradoVemAtrasadoDeTeste && _carregador != null
		&& IsInstanceValid(_carregador);

	/// <summary>
	/// (2026-11-01, o pedido 219) ENGOLIDO POR UMA GOSMA DE MAJIN, a caminho dele -- o `Ocupacao.NaGosma` do MEU corpo no snapshot (o `World`
	/// entrega). O dono: *"o corpo desse jogador fica invisivel, a camera do jogador segue a gosma"*. Os outros ja nao me veem (o `Oculto`); na
	/// MINHA tela o boneco e o que vai junto com ele somem aqui (a camera fica: e ela que segue), e voltam quando a gosma me entrega ou se
	/// desfaz. A posicao e a da gosma desenhada (`LevadoNoColo`).
	/// </summary>
	public void ReceberGosma(bool dentro)
	{
		if (dentro == _naGosma) return;
		_naGosma = dentro;
		if (dentro)
		{
			foreach (Node n in GetChildren())
				if (n is not Camera2D && n is CanvasItem { Visible: true } c)
				{
					c.Visible = false;
					_sumidosNaGosma.Add(c);
				}
			return;
		}
		foreach (CanvasItem c in _sumidosNaGosma)
			if (IsInstanceValid(c)) c.Visible = true;
		_sumidosNaGosma.Clear();
	}

	private bool _naGosma;
	private readonly List<CanvasItem> _sumidosNaGosma = [];

	/// <summary>Dentro de uma gosma agora? So bancada.</summary>
	public bool NaGosmaDeTeste => _naGosma;

	/// <summary>Quantos pedacos do meu corpo estao escondidos pela gosma. So bancada.</summary>
	public int SumidosNaGosmaDeTeste => _sumidosNaGosma.Count;

	/// <summary>DEFEITO INJETADO (`--diaggosma`): a camera nao segue a gosma -- o corpo engolido fica onde foi pego. Falso em jogo, sempre.</summary>
	public static bool GosmaSemCameraDeTeste;

	/// <summary>
	/// ============================ POR QUE O CORPO NAO ANDA AGORA -- UM LUGAR SO ============================
	/// Vazio = ele anda. E esta propriedade **e a propria condicao** que zera o vetor de andar la no
	/// `_Process` (o `input = ... ? Vector2.Zero : ...`), e nao uma copia dela: ter a lista escrita
	/// duas vezes seria garantir que um dia elas discordem, e a que mente e sempre a que ninguem le.
	///
	/// ELA EXISTE PORQUE "O CORPO NAO SAIU DO LUGAR" NAO E UM DIAGNOSTICO. Sao NOVE estados diferentes
	/// que prendem o corpo, cada um por um motivo legitimo, e de fora eles sao todos identicos: zero
	/// pixel. A bancada da mudez perdeu duas rodadas inteiras adivinhando qual deles era (primeiro
	/// parede, depois o arremesso do golpe de saida do embate -- e nao era nenhum dos dois todas as
	/// vezes), e o unico jeito de isso nao se repetir e o proprio corpo dizer o nome.
	///
	/// OS DOIS PRIMEIROS SAO INALCANCAVEIS DAQUI de proposito: o `_semRedeas` e o `_empurrado` fazem o
	/// `_Process` RETORNAR antes desta linha (por isso incluí-los nao muda o jogo em nada). Eles estao
	/// aqui porque de FORA eles sao a mesma coisa que os outros sete -- um corpo que nao anda --, e
	/// quem le esta propriedade esta perguntando exatamente isso.
	/// ==================================================================================================
	/// </summary>
	/// <summary>
	/// NA AREA DE ESPERA DO TORNEIO -- o efeito `torneio_espera` que o servidor manda ao segurar
	/// (`GameServer.Torneio.cs:Segurar`) e apaga ao soltar. E o unico jeito de o cliente saber: a
	/// espera e do servidor, e o corpo local so obedece.
	/// </summary>
	private static bool PresoNoTorneio => GameClient.Instance?.EfeitosAtivos.Contains("torneio_espera") == true;

	/// <summary>
	/// (2026-10-27, o pedido 128) NA CONTAGEM DA MINHA LUTA NO TORNEIO -- o efeito `torneio_contagem` que o servidor manda aos dois da vez do
	/// "5..." ao "COMECEM!" (`GameServer.NaContagemDoTorneio`). O corpo fica como o da espera: nem anda, nem voa, nem bate.
	/// </summary>
	private static bool NaContagemDoTorneio => GameClient.Instance?.EfeitosAtivos.Contains("torneio_contagem") == true;

	/// <summary>O torneio prende o teclado: a espera da vez, ou a contagem da luta.</summary>
	private static bool TravadoPeloTorneio => PresoNoTorneio || NaContagemDoTorneio;

	/// <summary>
	/// (v0.3.0) PRESO POR UMA TECNICA -- o efeito `tecnica_preso` que o servidor manda enquanto a Genkidama, a Death Ball ou uma
	/// rajada seguram o corpo (`GameServer.AvisarAsTravasG12`). O dono via o boneco andar e ser puxado de volta ("fica te
	/// teleportando pra posicao q vc tava quando jogou a genkidama"): este cliente previa o passo que o servidor recusava.
	/// Agora nem tenta -- o mesmo remedio do torneio, logo acima.
	/// </summary>
	private static bool PresoPelaTecnica =>
		!TravaDaTecnicaSoNoServidorDeTeste
		&& GameClient.Instance?.EfeitosAtivos.Contains(Jandirus.Net.Protocol.EfeitoDaTravaDeTecnica) == true;

	/// <summary>
	/// DEFEITO INJETADO (`--diagv030`, familia GK): o cliente ignora a trava da tecnica e preve o passo -- o boneco piscando de
	/// antes. Lido pela propria <see cref="PresoPelaTecnica"/>. Falso em jogo, sempre.
	/// </summary>
	public static bool TravaDaTecnicaSoNoServidorDeTeste;

	/// <summary>
	/// (2026-10-23) NO RITUAL MISTICO DO VELHO KAIOHSHIN -- o efeito `ritual_kaioshin` que o servidor manda aos dois enquanto o ritual
	/// dura (`GameServer.RitualDoKaioshin.cs`): nenhum dos dois se move (o dono), e o cliente avisado nem preve o passo que o servidor
	/// recusa. O mesmo remedio do torneio e da tecnica, logo acima.
	/// </summary>
	private static bool PresoNoRitual =>
		!TravaDoRitualSoNoServidorDeTeste
		&& GameClient.Instance?.EfeitosAtivos.Contains(Jandirus.Core.Ranks.RitualDoKaioshin.EfeitoDaTrava) == true;

	/// <summary>
	/// DEFEITO INJETADO (robo `--diagritualkai`): o cliente ignora a trava do ritual e preve o passo. Lido pela propria
	/// <see cref="PresoNoRitual"/>. Falso em jogo, sempre.
	/// </summary>
	public static bool TravaDoRitualSoNoServidorDeTeste;

	/// <summary>
	/// (2026-11-05, o pedido 230) NO TEMPO PARADO DO GULDO -- o efeito `Protocol.EfeitoDoTempoParado` que o servidor manda a todo jogador do
	/// planeta enquanto o tempo esta parado (`GameServer.TempoParado.cs`): o corpo nao anda nem age (*"so ele pode se mover"*), e o cliente
	/// avisado nem preve o passo que o servidor recusa. O mesmo remedio do torneio e da tecnica, logo acima.
	/// </summary>
	private static bool NoTempoParado =>
		GameClient.Instance?.EfeitosAtivos.Contains(Jandirus.Net.Protocol.EfeitoDoTempoParado) == true;

	/// <summary>
	/// O EIXO DO RAIO QUE ESTE CORPO SEGURA COM AS MAOS -- a disputa de guarda, do lado sem feixe (nulo fora dela).
	///
	/// ============================ O UNICO EMBATE EM QUE O CORPO DA PASSO (dono, 2026-10-12) ============================
	/// *"se o defensor for mais forte ele pode tentar se mover pros lados e sair da frente do ataque de ki enquanto
	/// defende com a guarda"*. Em todo embate o corpo fica plantado (<see cref="PorQueNaoAnda"/>); neste ele da UM
	/// passo, o ATRAVESSADO ao raio -- e e esse passo que fecha a disputa no servidor, sem vencedor
	/// (`GameServer.SairDeLadoDaDisputa`).
	///
	/// AS DUAS PONTAS PELA MESMA PERGUNTA, COM O MESMO NUMERO: `KiContraCorpo.PassoAtravessado`, e o eixo que o servidor
	/// mandou (`GameClient.EixoDoRaioNasMaos`). A tecla que nao e atravessada nem vira intencao de andar (o `_Process`
	/// a zera), e o passo que o cenario entortou pra ao longo do raio e desfeito: o servidor recusaria qualquer um dos
	/// dois, e passo dado aqui e recusado la e uma correcao por pacote -- o corpo tremendo.
	///
	/// (2026-10-19) O PASSO E PELAS SETAS: o WASD virou o quick time event, e ali ele so responde a letra -- ver
	/// <see cref="TeclasDeAndarSemAsLetras"/>.
	/// ================================================================================================================
	/// </summary>
	private static Vec2? EixoDoRaioQueSeguro => GameClient.Instance?.EixoDoRaioNasMaos;

	/// <summary>
	/// (2026-10-19) O VETOR DE ANDAR SEM AS LETRAS DO QUICK TIME EVENT -- o de quem segura um raio com as maos.
	///
	/// ============================ NA DISPUTA DE GUARDA, O WASD E DO EMBATE (dono, 2026-10-19) ============================
	/// O quick time event passou a pedir so W, A, S e D (`LetrasDoEmbate`), e esta e a unica disputa em que o corpo da
	/// passo: com o WASD andando, a letra pedida que fosse atravessada ao raio tiraria o jogador da disputa no mesmo toque
	/// que a responde (`GameServer.SairDeLadoDaDisputa`). Perguntado, o dono escolheu: o WASD so responde, e quem quer
	/// sair de lado sai pelas SETAS.
	///
	/// TECLA A TECLA, e nao pela forca da acao: o W e a seta pra cima sao a MESMA acao (`move_up`, `Teclas.Todas`), e so
	/// aqui elas se separam. E pelas teclas de AGORA, e nao pela seta cravada -- quem religou o andar sai de lado pela tecla
	/// dele, menos a que for uma das quatro letras.
	/// ==================================================================================================================
	/// </summary>
	private static Vector2 TeclasDeAndarSemAsLetras() => new(
		ForcaSemAsLetras("move_right") - ForcaSemAsLetras("move_left"),
		ForcaSemAsLetras("move_down") - ForcaSemAsLetras("move_up"));

	/// <summary>Alguma tecla desta acao de andar, que nao seja letra do embate, esta apertada? Ver <see cref="TeclasDeAndarSemAsLetras"/>.</summary>
	private static float ForcaSemAsLetras(string acao)
	{
		foreach (Key k in Teclas.Teclado(acao))
		{
			bool letraDoEmbate = k >= Key.A && k <= Key.Z
								 && Jandirus.Core.Combat.LetrasDoEmbate.EhLetra((char)('A' + (k - Key.A)));
			if (!letraDoEmbate && Godot.Input.IsPhysicalKeyPressed(k)) return 1f;
		}
		return 0f;
	}

	/// <summary>
	/// DEFEITO INJETADO (bancada `--diagmudez`, familia F8): o jogo de antes de 2026-10-12 -- apertar uma direcao baixa
	/// a guarda. Lido pela propria linha da guarda (`LerAcoes`). Falso em jogo, sempre.
	/// </summary>
	public static bool AndarBaixaAGuardaDeTeste;

	/// <summary>
	/// (2026-10-19) DEFEITO INJETADO (bancada `--diagmudez`, familia F8): segurando um raio com as maos, o WASD volta a
	/// andar -- o jogo de antes de o quick time event ser so WASD, em que responder a letra de lado tira da disputa. Lido
	/// pela propria linha do vetor de andar, no `_Process`. Falso em jogo, sempre.
	/// </summary>
	public static bool LetraDoQteAndaNaGuardaDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (bancada `--diagv021`): agarrado, a tecla de andar volta a nao virar o boneco -- a v0.2.0, em que
	/// a direcao apertada so contava como luta. Lido pela propria linha, no bloco do `Debatendo`. Falso em jogo, sempre.
	/// </summary>
	public static bool AgarradoNaoViraDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (bancada `--diagv021`): quem estrangula volta a integrar a tecla de andar -- e e corrigido de
	/// volta pelo servidor a cada pacote. Lido pela propria linha do <see cref="PorQueNaoAnda"/>. Falso em jogo, sempre.
	/// </summary>
	public static bool EstranguladorAndaDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (bancada `--diagv021`): apertar o golpe com alguem na mao volta a tocar a pose de soco --
	/// a v0.2.0. Lido pela propria linha, no `LerAcoes`. Falso em jogo, sempre.
	/// </summary>
	public static bool EstrangularTocaOSocoDeTeste;

	public string PorQueNaoAnda =>
		  _semRedeas                             ? "sem as redeas (o servidor dirige)"
		: Observando                             ? "observando a nave de fora (E pra voltar ao corpo)"
		: Possuido                               ? "possuido por um Neo Tuffle (voce so assiste)"
		: _empurrado                             ? "arremessado"
		// (2026-11-01, o pedido 219) ANTES DO CAIDO: o engolido pode estar nocauteado, e e a gosma que o leva -- ver `ReceberGosma`
		: _naGosma                               ? "engolido por uma gosma (ela te leva pro Majin)"
		// (2026-10-23) ...menos quem SO A GRAVIDADE segura: o desmaiado por ela e o prensado de pe se arrastam (`SoRasteja`)
		: _caido && !SoRasteja                   ? "caido (nocaute ou morte)"
		: _agarrado                              ? "agarrado (a tecla de andar e a luta pra se soltar)"
		: _estrangulando && !EstranguladorAndaDeTeste ? "estrangulando alguem (afrouxe o aperto pra andar)"
		: _enterrado                             ? "enterrado (saia da terra pra andar -- e a conta dos 5 min zera)"
		: _carregando                            ? "carregando Ki (C)"
		: _canalDeKi                             ? "com um canal de Ki de pe"
		: Foco.Digitando                         ? "campo de texto em foco"
		// (segurando um raio com as maos o corpo NAO esta plantado: ele da o passo de lado -- `EixoDoRaioQueSeguro`)
		: GameClient.Instance?.EmClash == true && EixoDoRaioQueSeguro == null ? "num embate"
		: Transformacao.PrendendoOCorpo           ? "preso pela cinematica de transformacao"
		: Prensado && !SoRasteja                  ? "prensado pela gravidade (ou pelo peso)"
		: PresoNoTorneio                          ? "na area de espera do torneio"
		: NaContagemDoTorneio                     ? "na contagem do torneio (a luta comeca no COMECEM!)"
		: PresoPelaTecnica                        ? "preso pela tecnica (a Genkidama, a Death Ball, uma rajada)"
		: PresoNoRitual                           ? "no Ritual Mistico do Velho Kaiohshin (o botao do ritual o interrompe)"
		: NoTempoParado                           ? "o tempo parou (so o Guldo se move)"
		: NaveSemCombustivel                      ? "a nave esta sem combustivel (E > Abastecer)"
		: NavePousada                             ? "a nave esta pousada (suba pra decolar)"
		: ParadoNoEspaco                          ? MotivoNoEspaco
		: SemPernasNoChao                         ? MotivoSemPernas
		: "";

	/// <summary>
	/// A DIRECAO DO CORPO DEITADO/VOANDO, ditada pelo servidor.
	///
	/// Nao e o `_facing`. O `_facing` e pra onde eu OLHO, e durante o voo ele fica congelado na
	/// ultima direcao antes do golpe -- o `_Process` volta antes das linhas que o atualizam. O
	/// observador, esse, recebe a direcao do ARREMESSO e escolhe a folha por ela. Resultado: quem
	/// era jogado pro leste olhando pro sul se via como `walk_south` girado e todo mundo o via como
	/// `walk_east` girado. Mesmo angulo, desenhos diferentes.
	///
	/// E o mesmo argumento que ja vale pro angulo: UMA fonte. Ter duas foi o defeito que o dono
	/// fotografou nas duas telas.
	/// </summary>
	private Facing _dirDoCorpo = Facing.South;

	/// <summary>
	/// PRA ONDE ESTE CORPO ESTA VIRADO -- o mesmo nome que o `RemotePlayer` ja publicava, pra que
	/// quem le a direcao de um corpo na tela leia a MESMA coisa nos dois.
	///
	/// ============================ POR QUE ISTO PRECISOU EXISTIR ============================
	/// O rastro da agua perguntava a direcao com `corpo is RemotePlayer r ? r.OlharDeTeste : South`.
	/// O corpo do DONO nao e `RemotePlayer` -- ele caia no `else` e recebia `South` FIXO, ou seja
	/// eixo norte-sul sempre. Foi exatamente o que o dono fotografou: voando de leste pra oeste sobre
	/// a agua, a onda continuava desenhada de pe. Quem visse OUTRO jogador voando de lado veria a
	/// onda certa; so o proprio corpo estava travado, porque so ele nao tinha por onde ser lido.
	/// =======================================================================================
	///
	/// NAO E UM SEGUNDO RUMO: e o mesmo par de campos que o `_Process` usa pra escolher a folha do
	/// sprite, devolvido na MESMA ordem. Arremessado, quem manda e o `_dirDoCorpo` (o `_Process`
	/// volta antes das linhas que atualizam o `_facing`, e desenhar por ele daria uma onda apontando
	/// pra onde o corpo olhava ANTES do golpe); nos outros casos e o `_facing`. Guardar um rumo
	/// proprio aqui seria criar a segunda fonte que ja custou caro neste arquivo.
	///
	/// PARADO NAO VOLTA PRO PADRAO: o `_facing` so muda quando ha tecla de direcao
	/// (`MoveRules.FacingFrom` devolve `atual` com vetor nulo), entao pairar sobre a agua mantem a
	/// ultima onda -- que e o que um corpo parado no ar faz.
	/// </summary>
	public Facing OlharDeTeste => _empurrado ? _dirDoCorpo : _facing;

	/// <summary>
	/// A POSICAO EXATA, o float cru antes de qualquer arredondamento. So pras bancadas.
	///
	/// O <c>World.PosicaoLocal</c> devolve o <c>GlobalPosition</c>, que e a posicao **DESENHADA** --
	/// ja passada pelo <see cref="Desenhar"/>. Medir o tremor com ela seria comparar o resultado do
	/// arredondamento consigo mesmo: o erro daria zero sempre. Quem mede quantizacao precisa das
	/// DUAS pontas, e esta e a de cima.
	/// </summary>
	public Vec2 PosicaoExataDeTeste => _pos;

	/// <summary>Ainda ha Ki pro servidor conceder a corrida.</summary>
	private bool _temKiPraCorrer = true;

	/// <summary>
	/// PRA ONDE O PILOTO AUTOMATICO ESTA INDO (nulo = ninguem pilotando). E o nav system: o
	/// jogador escolhe um planeta na aba Nav e o corpo vai sozinho, no passo normal.
	/// </summary>
	public Vec2? Destino;

	/// <summary>SHIFT segurado AGORA -- o modificador do golpe, independente de estar andando.</summary>
	private bool _shift;

	/// <summary>
	/// DEFEITO INJETADO (bancada `--diagmenuleve`): o quadro longo volta a andar o passo inteiro (ate o `MaxDeltaSeconds`),
	/// como antes de 2026-10-19 -- e o corpo rapido volta a passar do orcamento do servidor depois de um engasgo. Lido pela
	/// propria linha do teto, no `_Process`. Falso em jogo, sempre.
	/// </summary>
	public static bool PassoSemTetoNoQuadroLongoDeTeste;

	/// <summary>
	/// O MAIOR dt com que um quadro andou desde que a bancada zerou este campo, ja com o teto do quadro longo. SO PRA
	/// BANCADA (`--diagmenuleve`): o quadro do engasgo passa entre duas olhadas do robo, e o maior e o que guarda ele.
	/// </summary>
	public static float MaiorDtDoPassoDeTeste;

	/// <summary>
	/// Anda no QUADRO DE RENDER, nao no passo de fisica.
	///
	/// Este no nao usa fisica do Godot (a colisao e nossa, por mapa de bits), e integrar a
	/// 60 Hz fixo enquanto a tela desenha noutra cadencia faz alguns quadros receberem dois
	/// passos e outros nenhum -- tremor de amostragem, visivel como engasgo. Uma atualizacao
	/// por quadro desenhado resolve na raiz. O `Advance` ja e por dt, com teto pra alt-tab.
	/// </summary>
	public override void _Process(double delta)
	{
		// ============================ A REDE PRECISA DE UM LUGAR SEM SAIDA ============================
		// A vigilancia da tranca estava no caminho de FISICA -- e aquele metodo tem `return` antes
		// dela (corpo arremessado, e o ramo de voo). Bastava o jogador estar num desses estados pra
		// a rede nunca rodar, que e o pior lugar possivel pra por uma rede: ela falharia exatamente
		// nos casos estranhos, que sao os que produzem o defeito.
		// ================================================================================================
		Transformacao.VigiarTranca(delta);

		// (2026-12-11, o pedido 368) O PRAZO DO L DUPLO CORRE AQUI, em todo quadro e antes de qualquer `return` deste metodo: no `LerMira`
		// (que caido, arremessado, no tempo parado, no torneio e sem as redeas nao roda) ele congelaria, e dois toques com um nocaute no
		// meio virariam um toque duplo. Ver `_duploLAte`.
		if (_duploLAte > 0) _duploLAte -= delta;

		// ============================ (2026-10-18) OBSERVANDO UMA NAVE, ESTE CORPO E SO UM OLHO ============================
		// O corpo de verdade ficou de pe na ponte (`GameServer.NaveObservar.cs`); o que esta aqui fora nao aparece, nao le tecla e nao
		// declara posicao -- anda com a nave. Mesma forma do ramo "sem as redeas" logo abaixo: nenhuma tecla, nenhum `SendState`.
		if (_empurrado || _semRedeas || Observando || Possuido) Passos451.Limpar();
		if (Observando) { SeguirANaveObservada(delta); return; }
		// (2026-10-18) POSSUIDO PELO NEO TUFFLE, IDEM: o corpo de verdade anda escondido dentro do Tuffle, e eu so assisto -- nenhuma tecla.
		if (Possuido) { SeguirOPossessor(delta); return; }
		if (_escondidoPeloOlho) { _escondidoPeloOlho = false; _visual.Visible = true; }

		// ============================ SEM AS REDEAS, ESTE CORPO E PASSAGEIRO ============================
		// Enquanto o servidor dirige (a fera solta, e qualquer possessao que venha depois) este quadro
		// nao le UMA tecla: o vetor de andar, o SHIFT, o piloto automatico e o `LerAcoes` ficam todos
		// abaixo deste ponto. E a diferenca entre "o dono nao consegue mexer" e "o dono mexe e nao
		// adianta", que foi o que ele viu: *"eu ainda posso tentar mexer ai ele faz animaçao mas
		// continua deslizando"* -- a tecla dava o passo local (animacao de andar) e a posicao vinha da
		// IA (deslize). Duas fontes escrevendo o mesmo corpo.
		//
		// A POSE VEM DE QUEM DIRIGE, e e isso que mata o deslize: a animacao deixa de ser medida no
		// passo do teclado (`andando = _pos - antes`, la embaixo) e passa a ser o `Moving` que a IA
		// escreveu -- o MESMO campo pelo qual todo mundo ja via o macaco andando na tela deles.
		//
		// A REDE FICA ACIMA de proposito (`VigiarTranca`): este `return` e mais um caminho sem saida, e
		// a rede num caminho sem saida nao vigia nada.
		//
		// NAO MANDA `SendState`. Nao ha o que declarar -- o servidor recusaria o passo e responderia
		// uma correcao por PACOTE (trinta por segundo) so pra repetir o que o snapshot ja diz.
		if (_semRedeas)
		{
			Vec2 falta = _alvoDaPosse - _pos;
			_pos = falta.LengthSquared > SaltoDaPosse * SaltoDaPosse
				? _alvoDaPosse                                    // teleporte nao se desliza
				: _pos + falta * MathF.Min(1f, (float)(delta * PerseguicaoDaPosse));
			Desenhar();
			_visual.SetMotion(_facing, _andandoNaPosse);

			// O rastro e o borrao de corrida sao do DONO correndo. Possessao pode durar um minuto, e
			// um rastro pendurado nesse tempo todo e um efeito que ninguem sabe de onde veio.
			_visual.Correr(false, Vector2.Zero);
			if (GetNodeOrNull<RastroDeCorrida>(CaminhoDoRastro) is { } rastroParado) rastroParado.Definir(false);

			// A ALTURA CONTINUA ANDANDO. Ela e do servidor tambem, mas quem a DESENHA e este quadro --
			// pular estas duas linhas congelaria a sombra e o zoom de quem foi possuido no ar.
			SeguirAltura(delta);
			AplicarAltura();

			// NENHUMA TECLA VALE AQUI -- NEM O M. Ele valia ("meditar e a saida da fera", o `angertick` do
			// DM) e o resultado era o que o dono relatou em 2026-10-09: o macaco andando pela IA em pose de
			// meditar. A saida nunca chegou antes do prazo da forma; ver `LerAtividade`.
			if (Jandirus.Core.Forms.Oozaru.FeraMeditaDeTeste) LerAtividade(andando: false);
			return;
		}

		// ESCREVENDO NO CHAT NAO SE JOGA. `Input.IsActionPressed` le a TECLA FISICA e nao sabe
		// que ha um campo de texto com foco -- sem esta guarda, escrever "sai da frente" faz o
		// personagem andar pra direita (D), treinar (T) e mirar na cabeca (1).
		// CARREGANDO NAO SE ANDA -- e nao e "rende menos", e nao anda.
		//
		// A versao anterior so SUSPENDIA o ganho em movimento, e o dono voltou: "ao apertar C o
		// personagem tem q ficar PARADO e n pode se mexer enquanto carrega". Ele esta certo e o
		// motivo e de leitura: um personagem que anda enquanto "carrega" nao mostra que a carga
		// parou -- ele parece estar carregando andando, que e justamente o que a regra proibe.
		// Travar o corpo faz a regra ser OBVIA sem uma linha de texto.
		// NO EMBATE O CORPO NAO E MEU. Durante o ZanzoClash quem escreve a posicao e o servidor,
		// que recoloca os dois a cada cruzamento -- se as teclas continuassem valendo, o jogador
		// brigaria com o proprio efeito e receberia trinta correcoes por segundo.
		// A CINEMATICA DE ESTREIA PRENDE O CORPO -- o `move = 0` do DM. So pelo tempo de
		// `Cinematica.SegundosPreso`, que vai ate o beat em que a forma FICA -- ver o comentario la
		// sobre por que o prazo e a soma dos `sleep` do DM. Eu tinha escrito aqui que "vinte segundos
		// parado com alguem socando voce nao e cinematografia" e por isso comprimi as cenas; o dono
		// decidiu o contrario, com a pergunta na mao: prazos como o DM, e o corpo preso o tempo
		// inteiro da transformacao -- 140 s no SSJ3. Quem joga decide o que e longo demais.
		// ============================ SO O MOVIMENTO E BLOQUEADO ============================
		// Eu tinha trocado isto por um portao GLOBAL que barrava as 15 leituras de tecla deste
		// arquivo. Ninguem pediu: o dono queria a aura consertada, e disse depois, com todas as
		// letras, que "o personagem ficar proibido de se mover na animaçao ja tava funcionando".
		//
		// O portao global tinha um modo de falha que este nao tem: o contador e `static` e
		// sobrevive a troca de zona, a morte e ao respawn, entao um unico vazamento travava o
		// jogador PARA SEMPRE -- e foi o que aconteceu. Zerar so o vetor de andar, no pior caso,
		// deixa alguem parado enquanto a cena roda.
		// ================================================================================
		// ============================ PRENSADO PELA GRAVIDADE (OU PELO PESO) ============================
		// O `gravParalysis` do original (`Gravity.dm:67` -> `movement handler.dm:132`): a partir de
		// quatro vezes a maestria de gravidade -- ou quatro vezes o que o corpo aguenta de peso -- o
		// corpo fica PRESO no chao. Ele continua socando e defendendo; so nao sai do lugar.
		//
		// A GUARDA PRECISA ESTAR DOS DOIS LADOS. O servidor ja recusa o passo pelo `PodeMexerOCorpo`;
		// sem esta linha o cliente continuaria integrando o input e levando uma correcao por pacote --
		// trinta por segundo, o personagem TREMENDO no lugar. E o modo de falha classico deste port, e
		// a defesa e sempre a mesma: as duas pontas decidindo pelo MESMO numero e pela MESMA funcao.
		//
		// O numero vem da ficha lenta (`AtributosState.Esmagamento`) porque `SheetState.Estado` nao
		// tem mais bit livre -- os dois ultimos sao a direcao de quem esta caido.
		// ============================================================================================
		// ============================ E COM UM RAIO NA MAO O CORPO FICA PLANTADO ============================
		// `canmove = 0` na carga (`beams.dm:294`) e ate o `stopbeaming()` (`beams.dm:221`), lido pelo
		// `if(!canmove) mobTime = 0` do `movement handler.dm:88`. O servidor ja recusa o passo desde
		// sempre -- o `EnraizadoPorKi` esta no `PodeMexerOCorpo` --, mas o CLIENTE nao sabia: ele
		// continuava integrando as teclas e comendo uma correcao por pacote, que e o corpo TREMENDO no
		// lugar durante o raio inteiro. E o mesmo modo de falha (e a mesma defesa) do bloco de cima.
		//
		// Este e o consumidor do `_canalDeKi`, e por isso ele existe separado do `_raioSaindo`: a pose
		// so muda quando o feixe SAI, mas o corpo ja esta preso desde que a carga comeca.
		// ================================================================================================
		// A LISTA MORA NO `PorQueNaoAnda`, E SO LA. Ela estava escrita aqui como um `||` de sete
		// termos; virou propriedade quando ficou claro que "o corpo nao saiu do lugar" precisa dizer
		// QUAL dos sete foi -- e duas listas iguais em dois lugares e uma promessa de divergirem.
		// SEM AS DUAS PERNAS o corpo so sai do lugar voando (`movement handler.dm:133`). O servidor recusa o passo
		// pelo `PodeMexerOCorpo`, e aqui ele nem e tentado -- mas quem aperta uma direcao le o PORQUE (a frase e do
		// Core, a mesma regra que o servidor aplica), em vez de achar que o teclado morreu.
		// (2026-10-13) NO COLO DE ALGUEM, O MEU CORPO ESTA ONDE ELE ESTA DESENHADO -- ver `_carregador`.
		if (LevadoNoColo) _pos = new Vec2(_carregador!.Position.X, _carregador.Position.Y);

		string porQueNaoAnda = PorQueNaoAnda;
		if (porQueNaoAnda == MotivoSemPernas && TeclaDeAndarApertada())
			AvisarDoMembro(Jandirus.Core.Combat.DebuffsDeMembro.AvisoDeChao);
		// (2026-10-20) ...E NO ESPACO SEM VOAR a frase diz a tecla do voo, pelo mesmo relogio (a tecla e segurada, a frase nao).
		if (porQueNaoAnda == MotivoNoEspaco && TeclaDeAndarApertada())
			AvisarDoMembro($"no espaço só se anda voando: aperte {Teclas.NomeDaAcao("voar")} pra voar.");

		// (2026-10-13) AGARRADO, A TECLA DE ANDAR SO VIRA O CORPO: *"ele so fica virando de direçao conforme a direçao
		// q o jogador agarrado apertou, mas ele n vai tocar animaçao de andar, nem se mover de verdade"*. O passo
		// continua zerado logo abaixo (o `PorQueNaoAnda`), e a animacao de andar com ele; so o olhar muda -- o mesmo
		// que o servidor escreve pros outros (`GameServer.AplicarInput`).
		if (Debatendo && !AgarradoNaoViraDeTeste)
		{
			var apertado = new Vec2(
				Teclas.Forca417("move_right") - Teclas.Forca417("move_left"),
				Teclas.Forca417("move_down") - Teclas.Forca417("move_up"));
			if (apertado.LengthSquared > 1e-6f) _facing = MoveRules.FacingFrom(apertado, _facing);
		}

		Vec2? eixoDoRaio = EixoDoRaioQueSeguro;
		var input = porQueNaoAnda.Length > 0
			? Vector2.Zero   // no chao nao se anda: ver OnSheet
			// (2026-10-19) SEGURANDO UM RAIO COM AS MAOS, O WASD E DO QUICK TIME EVENT: o passo de lado e pelas setas.
			: eixoDoRaio != null && !LetraDoQteAndaNaGuardaDeTeste ? TeclasDeAndarSemAsLetras()
			// (2026-10-21) NO TREINO FOCADO O WASD E A LETRA DO ANEL. A seta continua andando e derruba o treino.
			: WasdDoTreinoFocado() ? TeclasDeAndarSemAsLetras()
			: new Vector2(
				Teclas.Forca417("move_right") - Teclas.Forca417("move_left"),
				Teclas.Forca417("move_down") - Teclas.Forca417("move_up"));

		var dir = new Vec2(input.X, input.Y);
		// SEGURANDO UM RAIO COM AS MAOS, A TECLA QUE NAO E ATRAVESSADA A ELE NAO E TECLA (ver `EixoDoRaioQueSeguro`):
		// zerada AQUI, ela nao vira o olhar nem liga a corrida -- o corpo continua plantado de frente pro raio, como em
		// qualquer outro embate.
		if (eixoDoRaio is { } eixoDaTecla && !Jandirus.Core.Combat.KiContraCorpo.PassoAtravessado(dir, eixoDaTecla)) dir = Vec2.Zero;
		bool tentandoAndar = dir.LengthSquared > 1e-6f;

		// PILOTO AUTOMATICO (o nav system). NAO e teleporte nem velocidade extra: ele so
		// preenche a direcao que o jogador preencheria com as teclas, e o passo continua
		// passando pelo MoveRules e sendo conferido pelo servidor. Uma viagem de sete dias tem
		// que custar sete dias.
		// CAIDO, CARREGANDO OU COM UM RAIO NA MAO, O PILOTO DESLIGA -- e nao "fica guiando um corpo
		// que nao anda".
		//
		// As tres condicoes zeram o INPUT logo acima, mas o piloto roda DEPOIS e reencheria `dir`.
		// O cliente entao andava; o servidor, que recusa movimento de quem esta carregando ou no
		// chao, devolvia uma Correction por PACOTE -- trinta por segundo, o corpo tremendo e o
		// console cuspindo aviso. Segurar C no meio de uma viagem e o caso comum.
		//
		// O RAIO ENTROU AQUI JUNTO COM O `input` LA EM CIMA, e nao depois: as duas linhas dizem a
		// MESMA frase ("este corpo nao anda") e uma sem a outra reproduz exatamente o defeito que
		// este comentario ja conta -- foi assim que a carga de Ki o produziu da primeira vez.
		if ((_caido || _carregando || _canalDeKi || SemPernasNoChao) && Destino != null)
		{
			Destino = null;
			Chat.Sistema("piloto automatico desligado.");
		}
		// (2026-10-20) NO ESPACO SEM VOAR O PILOTO ESPERA, e nao desliga: ele nao reenche o passo de um corpo que nao sai do lugar (o
		// servidor o devolveria a cada pacote -- o tranco), e quem liga o voo segue viagem; quem fica exausto no meio do caminho so para
		// ali. A frase diz por que, pelo relogio das frases de membro. Ver `ParadoNoEspaco`.
		bool pilotoEspera = ParadoNoEspaco && Destino != null;
		if (pilotoEspera) AvisarDoMembro($"o piloto automático espera: no espaço só se anda voando (aperte {Teclas.NomeDaAcao("voar")}).");

		if (!tentandoAndar && !pilotoEspera && Destino is { } alvo)
		{
			Vec2 rumo = World.Instancia?.Mapa447 is { } globo && MoveRules.NoPlaneta447(globo, alvo).Equals(alvo)
				? MoveRules.Perto447(globo, _pos, alvo) - _pos : alvo - _pos;
			if (rumo.LengthSquared < 64 * 64) { Destino = null; Chat.Sistema("voce chegou."); }
			else { dir = rumo.Normalized(); tentandoAndar = true; }
		}
		else if (tentandoAndar && Destino != null)
		{
			// encostou numa tecla: assume o controle. Piloto que ignora o piloto e um sequestro.
			Destino = null;
			Chat.Sistema("piloto automatico desligado.");
		}
		// (v0.2.1) ...e o piloto que ainda esta DECOLANDO larga do mesmo jeito -- ver `RumoDepoisDeDecolar`.
		if (tentandoAndar && RumoDepoisDeDecolar != null)
		{
			RumoDepoisDeDecolar = null;
			Chat.Sistema("piloto automatico desligado.");
		}

		// SHIFT FAZ DUAS COISAS, e elas NAO sao a mesma:
		//   * andando, ele CORRE (velocidade maior, cobrada em Ki pelo servidor);
		//   * socando, ele e o modificador do golpe PESADO / investida longa.
		// Se as duas dependessem de estar andando, segurar SHIFT parado e apertar espaco
		// daria um soco leve -- e o dono pediu justamente SHIFT+ESPACO como o golpe forte.
		_shift = !_caido && Teclas.Segura417("run");

		// O C TEM PRIORIDADE SOBRE O SHIFT.
		//
		// O dono: "ao correr e segurar C ele ainda faz o som de carregar ki -- o certo seria ele
		// dar prioridade ao C e parar de correr e começar a carregar o ki parado". Faz sentido:
		// reunir energia exige pe plantado (o servidor ja nao rende nada em movimento), entao
		// deixar a corrida ligada punha o jogador num estado que nao produz nada e ainda gasta Ki.
		// Segurar C desliga a corrida; soltar devolve.
		// NO AR, O SHIFT E O SUPERFLIGHT -- e o mesmo borrao.
		//
		// O `_temKiPraCorrer` fica de FORA quando se voa, de proposito: voando, quem cobra o Ki e o
		// `TickDoVoo` pela formula do DM, e o servidor concede a velocidade a qualquer um que esteja
		// no ar (ver `GameServer.Input`). Manter o teste de Ki da corrida aqui faria o borrao piscar
		// no cliente enquanto o servidor continuava dando a velocidade -- as duas pontas contando
		// historias diferentes do mesmo gesto.
		// SEM UMA PERNA NAO HA CORRIDA NO CHAO (`speedy.dm:36`): o servidor nao a concede, entao este cliente nem a
		// pede -- andar no passo de corrida sem ela seria uma correcao por pacote. Quem segura o SHIFT le o porque.
		if (_shift && tentandoAndar && SemPernaPraCorrer)
			AvisarDoMembro(Jandirus.Core.Combat.DebuffsDeMembro.AvisoDeCorrida);
		// (2026-10-23) ...e QUEM SE ARRASTA NAO CORRE: o servidor recusa (`GameServer.Rastejo.cs`), entao este cliente nem pede.
		// (2026-10-31, o pedido 207) ...e AO LEME O SHIFT NAO CORRE: a nave anda na velocidade dela, e o servidor nao concede a corrida a
		// quem pilota (`GameServer.AplicarInput`) -- pedir seria prever um passo que la e recusado (o tranco), com o rastro e o som do
		// arranque de quem corre. O dono: *"Ta dando pra apertar shift na pod ou capital ship pra fazer ela voar mais rapido"*.
		bool querCorrer = _shift && tentandoAndar && !_carregando && (!SoRasteja || RastejoCorreDeTeste) && !AoLeme
			&& (_altitude > 0f || (_temKiPraCorrer && !SemPernaPraCorrer));
		if (querCorrer && !_correndo) AudioDirector.EfeitoNoLugar(this, Trilha.Dash, RemotePlayer.VolumeDoArranque);
		_correndo = querCorrer;

		// ARREMESSADO NAO DIRIGE. Enquanto o servidor esta jogando o corpo, o cliente para de
		// integrar o input e so segue as correcoes -- senao os dois empurram o mesmo corpo em
		// direcoes diferentes, que e a briga que faz o personagem TREMER.
		// ARREMESSADO: o corpo ANDA sozinho na direcao do voo, no cliente, em vez de esperar a
		// correcao de cada tique.
		//
		// A primeira versao so travava o input e deixava o servidor teleportar o corpo a cada 0,1 s.
		// Funcionava e ficava HORRIVEL -- dez saltos de dois tiles em vez de um voo. O dono: "o
		// knock back n ta fluido, o personagem voa meio travado".
		//
		// Agora o cliente INTERPOLA: guarda o rumo que a ultima correcao revelou e desliza nele, e a
		// correcao seguinte so ajusta o erro. O servidor continua sendo o dono da posicao -- ele so
		// parou de ser o unico a mover o corpo.
		if (_empurrado)
		{
			// PERSEGUE A POSICAO DO SERVIDOR em vez de simular por conta propria.
			//
			// A versao anterior integrava o rumo sozinha e a correcao de cada tique batia de frente
			// com ela -- o corpo avancava, era puxado, avancava de novo. Na tela isso e o tranco que
			// o dono viu, e a camera (que e filha do corpo) piscava junto.
			//
			// Aqui nao ha simulacao paralela: o cliente so DESLIZA ate o ultimo ponto que o servidor
			// confirmou. Ele nunca passa dele, entao nao ha o que corrigir de volta.
			Vec2 falta = _alvoDoVoo - _pos;
			float passo = (float)(delta * VelocidadeDoVoo);
			_pos = falta.LengthSquared <= passo * passo ? _alvoDoVoo : _pos + falta.Normalized() * passo;
			Desenhar();
			// A MESMA FOLHA QUE OS OUTROS VEEM -- menos no puxao da fusao.
			//
			// `_dirDoCorpo` e o `DirecaoDeitado` do servidor, e ele responde *"de onde veio a pancada"*
			// (`RumoDoGolpe`). E a pergunta certa pro arremesso e **nao tem resposta nenhuma** num puxao:
			// o valor que estaria la e o do ultimo golpe que este corpo levou, que pode ser de minutos
			// atras. Durante o puxao o corpo fica com a direcao que ele proprio tinha -- de pe, parado,
			// deslizando pro outro --, que e o que o jogador ve como "estou sendo atraido".
			_visual.SetMotion(_puxadoNaFusao ? _facing : _dirDoCorpo, false);
			return;   // QUEM GIRA E O `OnSheet`: o angulo vem do servidor, e so ele.
		}

		Vec2 antes = _pos;
		// VOANDO ALTO, O CENARIO PASSA POR BAIXO -- e o `isflying` do original, e a MESMA escolha que o
		// servidor faz em `GameServer.Input` (`Voo.ModoNaAltura`). As duas pontas decidem pelo mesmo
		// numero e pela mesma funcao, entao nao existe a faixa de altura em que uma passa e a outra
		// recusa (que e o que viraria correcao de posicao em jogo honesto -- o personagem tremendo na
		// parede).
		// ...E ABAIXO DELA, A AGUA: quem esta baixo consulta o mapa, e o `modo` diz se a agua o para.
		// A funcao e a MESMA do servidor (ver `ModoDoCorpo`).
		// ============================ ...E OS CORPOS, NO MESMO `Advance` ============================
		// *"faca com q personagens N CONSIGAM PASSAR DENTRO DO OUTRO andando"*. A grade e reenchida
		// aqui, por quadro, e entra pelo MESMO parametro que o mapa -- nao ha um segundo teste depois
		// deste passo empurrando o corpo pra fora de alguem.
		//
		// **E ELE E PREVISAO, NAO PEDIDO**: o servidor NAO confere corpo no `ValidateStep` (ver la o
		// porque -- corpo e dado dinamico que as duas pontas veem em instantes diferentes, e cobrar
		// concordancia sobre ele so produziria correcao em jogo honesto). Ou seja: esbarrar em gente e
		// resolvido aqui, e nada disto gera pacote nem tremor.
		// ==========================================================================================
		World.Instancia?.MontarGradeDeCorpos(_corpos);
		var vizinhos = new Jandirus.Core.World.Vizinhanca(
			_corpos, GameClient.Instance?.LocalId ?? 0, Jandirus.Core.World.Voo.Andar(_altitude));

		// ACIMA DO CENARIO O MAPA CONTINUA VALENDO, com o modo `PorCima` -- e so a parede de predio para
		// (`ClasseDePredio`). A altura e a CRUA do servidor (`_altitude`, e nao a suavizada do desenho):
		// e a mesma pergunta que ele faz no `Input`, pelo mesmo numero, e suavizar aqui poria as duas
		// pontas em desacordo.
		// O QUADRO LONGO ANDA MENOS, E NAO MAIS LONGE (2026-10-19). Um engasgo chega aqui como um quadro de ate ~0,14 s, e
		// o passo de um corpo rapido nesse quadro passa do orcamento do servidor, que o recusava e puxava o corpo (pela
		// parede, ate o conserto do `ValidateStep`). Com o teto, o corpo perde um pedaco do passo naquele quadro e as duas
		// pontas concordam. Ver `MoveRules.TetoDoQuadroDoCliente`; o passo do quadro e o MESMO dt no `SaiuDoLugar` abaixo.
		float dtDoPasso = (float)Math.Min(delta, PassoSemTetoNoQuadroLongoDeTeste ? MoveRules.MaxDeltaSeconds : MoveRules.TetoDoQuadroDoCliente);
		if (dtDoPasso > MaiorDtDoPassoDeTeste) MaiorDtDoPassoDeTeste = dtDoPasso;
		// (2026-12-18, o pedido 447) O passo visual, a pose e o rumo sao locais, mesmo no quadro que atravessa o zero.
		bool planeta = Mapa != null && World.Instancia?.Mapa447 == Mapa;
		ModoDeTravessia modo = Voo.ModoNaAltura(_altitude, ModoDoCorpo);
		_pos = MoveRules.Advance(_pos, dir, dtDoPasso, SpeedStat,
			Mapa, out _, _correndo, modo, vizinhos, planeta);
		Vec2 proxima = planeta ? MoveRules.Perto447(Mapa!, antes, _pos) : _pos;
		// ...E SEGURANDO UM RAIO COM AS MAOS, SO FICA O PASSO QUE SAIU ATRAVESSADO A ELE (ver `EixoDoRaioQueSeguro`). A
		// tecla ja foi peneirada la em cima; isto e pro passo que uma quina (ou um corpo) entortou pra ao longo do raio,
		// e pro do piloto automatico: o servidor mede o DESLOCAMENTO, e este e o deslocamento.
		if (eixoDoRaio is { } eixoDoPasso && !Jandirus.Core.Combat.KiContraCorpo.PassoAtravessado(proxima - antes, eixoDoPasso)) _pos = proxima = antes;
		// (2026-12-19, o pedido 451) O passo e o deslocamento efetivo, ja limitado por parede, velocidade e borda do planeta.
		if (porQueNaoAnda.Length == 0 && eixoDoRaio == null) Passos451.Andar(proxima - antes, Mapa, modo, planeta);
		else Passos451.Limpar();
		Desenhar();

		// ANDANDO = saiu do lugar, nao = apertou a tecla. Empurrando a parede o personagem
		// fica parado de pe em vez de marchar sem sair do lugar.
		// (a medida e contra o passo que ESTE corpo daria neste quadro, e nao um decimo de pixel fixo: o corpo no
		// piso da velocidade ficava abaixo do corte em taxa de quadros alta e deslizava -- `MoveRules.SaiuDoLugar`.)
		if (!proxima.Equals(_pos)) World.Instancia?.Cruzou447();
		bool andando = MoveRules.SaiuDoLugar(antes, proxima, dtDoPasso, SpeedStat, _correndo);
		_saiuDoLugarNoQuadro = andando;   // (2026-12-05, o pedido 288) o bit da DESCARGA da tecla C -- ver `LerTeclaC`

		// ============================ A CINEMATICA MANDA NA POSE, E MANDA TODO QUADRO ============================
		// Durante a cena de estreia o corpo fica PARADO e virado pra frente -- o `move = 0;
		// dir = SOUTH` do DM.
		//
		// A guarda precisa estar AQUI, e nao numa chamada unica no comeco da cena. Esta linha roda
		// a cada quadro e reescreveria qualquer pose que a cinematica tivesse posto -- e o
		// resultado era o personagem "andando" durante a transformacao inteira. E o MESMO tombo que
		// o comentario do sprite de voo, umas linhas abaixo, ja documenta ter acontecido antes: o
		// corpo local decide a propria pose por quadro, entao quem quiser manda-la tem que entrar
		// no quadro.
		// ================================================================================================
		// O RELOGIO DA SAIDA DE EMERGENCIA. Ver `SegundosAteDestravar`.
		if (Transformacao.PrendendoOCorpo)
		{
			_presoHa += delta;
			if (_presoHa > SegundosAteDestravar)
			{
				Transformacao.DestravarTudo($"o corpo local ficou {_presoHa:0}s sem aceitar comando");
				_presoHa = 0;
				_visual.TravarPose(false);   // a pose tambem: as duas trancas andam juntas
			}
		}
		else _presoHa = 0;

		if (Transformacao.PrendendoOCorpo)
		{
			_facing = Facing.South;
			_visual.SetMotion(Facing.South, moving: false);
		}
		else
		{
			// O OLHAR QUE O SERVIDOR CRAVOU (o tiro no marcado) NAO E REESCRITO PELO PASSO ate o prazo vencer.
			if (_olharCravadoPor > 0) _olharCravadoPor -= delta;
			// (2026-10-23) O DESMAIADO QUE SE ARRASTA NAO VIRA: desliza como caiu, como o servidor o mostra aos outros (`GameServer.Rastejo.cs`).
			else if (tentandoAndar && (!_caido || DeitadoViraNoRastejoDeTeste)) _facing = MoveRules.FacingFrom(dir, _facing);
			// A POSE DE ANDAR dura um minimo depois de comecar (um toque na tecla mostra um passo, e nao um
			// deslize) e anda no ritmo do corpo (o pesado da o passo devagar). Ver `PassoSegurado`.
			_visual.RitmoDoPasso = MoveRules.RitmoDoPasso(SpeedStat);
			_visual.SetMotion(_facing, _passo.Segurar(andando, delta));
		}

		// O BORRAO SEGUE A INTENCAO (`_correndo`), e nao o deslocamento quadro a quadro.
		//
		// ============================ POR QUE MUDOU ============================
		// A versao anterior usava `_correndo && andando`, com o argumento de que rastro saindo de
		// quem nao saiu do lugar nao faz sentido. O argumento e bom e o efeito colateral era pior:
		// `andando` e `(_pos - antes) > 0,01 px`, que PISCA -- um quadro curto, uma quina de
		// parede, um passo diagonal raspando. Cada piscada zerava o alvo do borrao e a subida/
		// descida (0,10 s / 0,22 s) transformava isso num pulso visivel. Foi o que o dono viu:
		// "ele da umas piscadinhas".
		//
		// `_correndo` ja exige tecla de direcao E Ki (`_shift && tentandoAndar && _temKiPraCorrer`),
		// entao empurrar parede segurando SHIFT ainda mostra rastro -- mas isso e um estado raro e
		// visivelmente travado, enquanto a piscada acontecia correndo em linha reta.
		// =======================================================================
		Vec2 desl = proxima - antes;
		_visual.Correr(_correndo, new Vector2(desl.X, desl.Y));

		// O RASTRO segue o deslocamento REAL: parado empurrando parede nao deixa rastro, porque
		// rastro e do corpo que passou por um lugar.
		if (GetNodeOrNull<RastroDeCorrida>(CaminhoDoRastro) is { } rastro) rastro.Definir(_correndo && andando);

		LerAcoes(tentandoAndar, delta);

		// SUBIR E DESCER. Sao PEDIDOS continuos, como correr: o servidor so obedece a quem esta
		// voando (`TickDoVoo`), entao apertar no chao nao faz nada. Escrevendo no chat ninguem sobe.
		//
		// ============================ DAQUI PRA BAIXO E TUDO SONDA, E SONDA NAO SE CALA SOZINHA ============================
		// Estas leituras nao sao eventos: sao perguntas ao `InputMap` dentro do laco de fisica. O
		// `SetInputAsHandled` do quick time event NAO as alcanca -- o unico lugar onde da pra barrar
		// uma sonda e o ponto de LEITURA. Por isso todas elas trocaram `Foco.Digitando` por
		// `Foco.AtalhosMudos`: o R (subir), o G (descer), o F (voar), o N (nadar), o Q (agarrar), o C
		// (carga), o X (reverter), o T (treinar), o M (meditar) e o K (letal) **eram dez das 22 letras
		// que o embate sorteava**, e sem isto responder a letra pedida ligava o voo, mandava meditar ou
		// carregava Ki no meio do embate. Era a queixa do dono, medida. (Desde 2026-10-19 o embate pede
		// so WASD, e o silencio fica: com embate na tela o jogo so ve o embate.)
		//
		// O QUE **NAO** ENTROU, e por que: o vetor de ANDAR (ele ja tem a sua propria trava, logo acima,
		// e mexer nele foi o erro que o dono cobrou uma vez), a GUARDA (soltar o ALT ENCERRA o lado de
		// quem segura um feixe com as maos -- calar a leitura seria PERDER a disputa de ki pelo portao)
		// e o SOCO (o espaco nao e letra, e o corpo ja esta preso pelo `Stun`).
		// ==================================================================================================================
		bool subir = !Foco.AtalhosMudos && !TravadoPeloTorneio &&Teclas.Segura417("subir");
		bool descer = !Foco.AtalhosMudos && !TravadoPeloTorneio && Teclas.Descer476(GameClient.Instance?.Atributos.Tem(Protocol.Poder.Scouter) == true);
		// (v0.2.1) O PILOTO QUE DECOLA SEGURA A SUBIDA: o mesmo bit da tecla, e quem responde e o servidor.
		if (PilotoSegurandoASubida()) { subir = true; descer = false; }
		// (2026-12-06, a revisao do pedido 288) ...e a descarga da tecla C repete os dois pedidos -- ver `LerTeclaC`
		(_querSubir, _querDescer) = DescargaSemAlturaDeTeste ? (false, false) : (subir, descer);

		// V ALTERNA O VOO. Vai pelo canal de habilidade -- e o MESMO caminho do verb do menu, pra
		// que a tecla e o botao nao virem duas regras que precisam concordar.
		if (!Foco.AtalhosMudos && !TravadoPeloTorneio &&Teclas.Apertou417("voar"))
			GameClient.Instance?.SendHabilidade("voar");

		// N ALTERNA O NADO, pelo MESMO canal do voo e do botao do menu. Quem decide se liga (tem agua
		// aqui? esta de pe?) e o servidor -- o cliente so pede, e recebe a resposta na ficha.
		if (!Foco.AtalhosMudos && !TravadoPeloTorneio &&Teclas.Apertou417("nadar"))
			GameClient.Instance?.SendHabilidade("nadar");

		// Q CICLA O AGARRAO -- pegar, levantar no colo, soltar. Pelo MESMO canal do voo e do nado, e
		// pela mesma razao: quem decide se ha alguem ao alcance, se o corpo pode agarrar e em que
		// estado o aperto esta e o SERVIDOR. O cliente so pede.
		//
		// **NAO HA TECLA DE ARREMESSAR**: segurando alguem, o primeiro passo o joga (`Throw.dm:1-3`),
		// e quem ve isso e o `TickDoAgarrao` do servidor lendo o `Moving` que este mesmo laco ja
		// manda. Uma tecla a mais aqui seria um gesto que o original nao tem.
		if (!Foco.AtalhosMudos && Teclas.Apertou417("agarrar"))
			GameClient.Instance?.SendHabilidade("agarrar");

		SeguirAltura(delta);
		AplicarAltura();

		_sendAccumulator += delta;
		if (_sendAccumulator >= SendInterval)
		{
			_sendAccumulator -= SendInterval;
			// (AGARRADO, o bit de "andando" leva a INTENCAO: o corpo nao sai do lugar, e apertar a direcao e se
			// debater -- o servidor le exatamente este bit no `Input`, antes de recusar o passo. Ver `Debatendo`.)
			Passos451.Enviar(GameClient.Instance?.SendState(_pos, _facing, andando || Debatendo, _correndo, subir, descer) ?? 0);
		}
	}

	/// <summary>
	/// PERSEGUE a altura do servidor, por quadro. Ver <see cref="_altitudeNaTela"/>.
	///
	/// A sonda conta so os quadros em que ela DEVERIA estar andando (ainda ha distancia a cobrir) --
	/// contar os quadros parados no teto acusaria como defeito exatamente o comportamento certo.
	/// </summary>
	private void SeguirAltura(double delta)
	{
		float falta = _altitude - _altitudeNaTela;
		bool deveriaAndar = MathF.Abs(falta) > 0.5f;

		if (deveriaAndar)
		{
			QuadrosDeAltura++;
			float antes = _altitudeNaTela;
			_altitudeNaTela += falta * Mathf.Min(1f, (float)delta * PerseguicaoDaAltura);
			if (Mathf.IsEqualApprox(antes, _altitudeNaTela)) QuadrosParadosDeAltura++;
		}
		else
		{
			// COLADO: crava. Perseguicao exponencial nunca CHEGA, e um rabo de meio pixel no pouso
			// deixaria a sombra e a nevoa vivas depois de o corpo ja estar no chao.
			_altitudeNaTela = _altitude;
		}
	}

	/// <summary>
	/// LEVANTA O DESENHO DO CORPO, e so o desenho -- o node fica onde esta (ver
	/// <see cref="SubirComOVoo.Aplicar"/> pra o porque).
	///
	/// ============================ AQUI HAVIA UMA LISTA DE NOMES, E ELA ERA O DEFEITO ============================
	/// Este metodo enumerava a mao quem sobe: `"Aura"`, `"Vida"`, `"Balao"`, `"Carga"`... e esqueceu
	/// alguem QUATRO vezes. O proprio comentario que estava aqui registrava tres delas antes de a
	/// quarta (a nebulosa do Ultra Instinto) ser encontrada por um robo. Uma lista escrita a mao nao
	/// tem como saber que nasceu um node novo em `World.AoEntrar`: o unico aviso e o defeito na tela.
	///
	/// A pergunta foi invertida -- **todo filho visual sobe, menos quem declarar que nao** -- e a
	/// resposta mudou de lugar: ela mora agora na declaracao de cada node (`IFicaNoChao`), que e onde
	/// quem escreve o node esta olhando. O node novo entra na conta sozinho, sem tocar neste arquivo.
	///
	/// A CAMERA SUMIU DAQUI E CONTINUA SUBINDO. Ela tinha uma linha propria (achada por tipo, porque
	/// nasce sem nome); agora e so mais um filho `Node2D` e cai no caso normal da varredura.
	/// ========================================================================================================
	/// </summary>
	/// <summary>
	/// A altura que os filhos JA TEM (a da ultima varredura) vai pro filho que acabou de nascer. Antes da
	/// primeira varredura ela e -1 e nao ha o que dar: o corpo ainda nao foi desenhado em altura nenhuma.
	/// </summary>
	private void LevantarFilhoNovo(Node filho)
		=> SubirComOVoo.AoNascer(filho, new Vector2(0, -Mathf.Max(_altitudeDesenhada, 0f) * Voo.EscalaNaTela));

	private void AplicarAltura()
	{
		if (Mathf.IsEqualApprox(_altitudeNaTela, _altitudeDesenhada)) return;
		_altitudeDesenhada = _altitudeNaTela;

		SubirComOVoo.Aplicar(this, new Vector2(0, -_altitudeNaTela * Voo.EscalaNaTela));

		// A SOMBRA E O CONTRARIO DE TODO O RESTO, e por isso ela tem canal proprio: o vao entre ela e o
		// corpo E a altura na tela. Ela declara `IFicaNoChao`, entao a varredura acima passa por ela.
		if (_sombra != null) _sombra.Altura = _altitudeNaTela;
	}

	/// <summary>O no fica sempre num ponto da grade de PIXEL DE TELA -- ver o cabecalho da classe.</summary>
	private void Desenhar() => Position = NoPontoDaGrade(new Vector2(_pos.X, _pos.Y), World.GradeDeDesenho);

	/// <summary>
	/// O PONTO DA GRADE mais proximo (por baixo) de uma posicao de mundo.
	///
	/// Publica e estatica por dois motivos. O primeiro e que ela nao e so do corpo local: o
	/// <see cref="RemotePlayer"/> desenha na MESMA grade, e dois bonecos lado a lado que
	/// arredondassem de jeitos diferentes andariam com passos diferentes. O segundo e a bancada
	/// `--diagrolagem`, que precisa medir ESTA conta -- uma bancada que reescreve a formula que
	/// julga nao julga nada: ela ficaria verde com o jogo errado desde que os dois erros combinassem.
	///
	/// `pontos` e quantos pontos da grade cabem num pixel de mundo, e quem responde e
	/// <see cref="World.GradeDeDesenho"/>. Com `pontos = 1` a conta e identica ao `Floor` que estava
	/// aqui antes.
	/// </summary>
	public static Vector2 NoPontoDaGrade(Vector2 exata, float pontos)
	{
		if (!(pontos > 1f)) return new Vector2(MathF.Floor(exata.X), MathF.Floor(exata.Y));
		return new Vector2(MathF.Floor(exata.X * pontos) / pontos,
						   MathF.Floor(exata.Y * pontos) / pontos);
	}

	/// <summary>
	/// PÕE O CORPO NA POSE DE GOLPE por um tempo, sem que o golpe tenha vindo do teclado.
	///
	/// ============================ POR QUE ISTO PRECISA EXISTIR ============================
	/// O corpo LOCAL não recebe pose por snapshot -- ele mesmo decide a sua, e `LerAcoes` reescreve
	/// o estado a cada quadro ("default", "train", "meditate"). A única coisa que segura a pose de
	/// soco é o relógio `_ataqueAte`, e ele só é armado no ramo do teclado.
	///
	/// Quem chamava `RestartState("attack")` de fora -- o vislumbre do Zanzo Clash -- via a pose
	/// durar exatamente UM quadro: no seguinte, `LerAcoes` passava por cima. E como o corpo REMOTO
	/// recebe a pose pelo snapshot, ela ficava lá; era essa a assimetria de "o outro aparece
	/// socando e eu não".
	///
	/// Com isto o relógio e a pose andam juntos, e há um dono só pra os dois.
	/// ======================================================================================
	/// </summary>
	/// <summary>
	/// (2026-10-15) O GOLPE QUE O SERVIDOR DEU POR ESTE CORPO -- a tecnica que soca sozinha (o Lariat, o Zanzoken Rush, as
	/// barragens): o corpo posa o soco e vira pro alvo, como o remoto ja faz pelo snapshot. O dono: *"ataques q dao golpes
	/// automaticos como zanzo combo lariat etc, nao estao tendo animaçao de soco ao dar o golpe e nem olham pro target"*.
	///
	/// O SOCO DO TECLADO JA ARMOU A POSE DELE NA TECLA, e o relato dele chega dentro dela: com a pose armada esta chamada
	/// nao faz nada -- nao encurta a cadencia nem vira o corpo que o jogador esta dirigindo.
	/// </summary>
	public void GolpeDoServidor(Vector2 alvo)
	{
		if (_poseDoGolpe481 > 0 || GolpeDoServidorSemPoseDeTeste) return;
		Vec2 rumo = new(alvo.X - _pos.X, alvo.Y - _pos.Y);
		double recarga = _ataqueAte;   // a do golpe que um arremesso cortou continua correndo
		PosarDeGolpe(Protocol.AttackPoseMs / 1000.0, MoveRules.FacingFrom(rumo, _facing));
		_ataqueAte = Math.Max(_ataqueAte, recarga);
	}

	/// <summary>
	/// DEFEITO INJETADO (bancada `--diagv030`): o corpo local ignora o golpe que o servidor deu por ele -- o jogo de antes.
	/// Lido pelo <see cref="GolpeDoServidor"/>. Falso em jogo, sempre.
	/// </summary>
	public static bool GolpeDoServidorSemPoseDeTeste;

	/// <summary>DEFEITO INJETADO (`--telas481`): quem e arremessado no meio do golpe pousa e o golpe continua mandando na pose. Falso em jogo, sempre.</summary>
	internal static bool VooFicaNoPousoDeTeste;

	/// <summary>O corpo esta na pose de soco agora (o relogio `_poseDoGolpe481` armado). Pra bancada.</summary>
	public bool PosandoGolpeDeTeste => _poseDoGolpe481 > 0;
	/// <summary>A tecla de atacar ainda espera a recarga do ultimo golpe. Pra bancada.</summary>
	internal bool RecarregandoGolpeDeTeste => _ataqueAte > 0;

	public void PosarDeGolpe(double segundos, Facing? olhar = null)
	{
		if (segundos <= 0) return;

		// A DIRECAO, QUANDO QUEM MANDA E O SERVIDOR. No embate e ele quem crava quem encara quem
		// (ver `GameServer.Cruzar`), e o teclado do jogador nao opina -- sem isto o meu boneco
		// socava pro lado que eu estava segurando enquanto o outro socava pro lado certo.
		if (olhar is { } d)
		{
			_facing = d;
			_visual.SetMotion(d, false);
		}

		_ataqueAte = _poseDoGolpe481 = segundos;
		_visual.RestartState("attack", segundos);
	}

	/// <summary>
	/// T treina, M medita, ESPACO soca. O cliente so DECLARA -- quem soma BP (e mais tarde
	/// quem calcula o dano) e o servidor. A animacao roda na hora pra nao ter atraso no
	/// controle; o servidor confirma pros OUTROS verem.
	/// </summary>
	private void LerAcoes(bool andando, double delta)
	{
		if (_ataqueAte > 0) _ataqueAte -= delta;
		if (_poseDoGolpe481 > 0) _poseDoGolpe481 -= delta;

		if (_caido)
		{
			// caido: a guarda cai junto, e a pose vem do servidor como qualquer outra
			if (_guarda) { _guarda = false; GameClient.Instance?.SendGuard(false); }
			// O SPRITE DE NOCAUTE SO PRA QUEM ESTA MESMO NO CHAO -- ver `_caido`.
			//
			// ============================ E O DE PE PRECISA SER ESCRITO, NAO BASTA NAO ESCREVER ============================
			// `SetMotion` (que roda todo quadro, la em cima) so mexe em DIRECAO e "esta andando"; quem
			// escolhe o ESTADO e o `SetState`, e ele e pegajoso -- uma vez em `ko`, fica em `ko`. Um
			// morto que caiu na Terra e depois subiu pro Outro Mundo passaria a estadia inteira com o
			// sprite de nocaute na PROPRIA tela (e girado 90 graus, e com a auréola desenhada AO LADO
			// da cabeca, que e o que a folha desenha pro estado `ko`) enquanto todas as outras telas o
			// mostravam de pe. Ver `_caido`.
			//
			// `PorAPoseDoCorpo` e o MESMO chooser do corpo acordado: ele cobre o voo e o nado, que um
			// `SetState("default")` cravado aqui perderia -- e no alem se anda voando.
			// ========================================================================================================
			if (_caido) _visual.SetState("ko");
			else PorAPoseDoCorpo();
			return;
		}

		// A AREA DE ESPERA DO TORNEIO fecha o teclado inteiro (o `move = 0` / `canfight = 0` do
		// `apply_hold`, `Tournament.dm:331-332`): sem soco, sem guarda, sem carga, sem tecnica. O
		// servidor recusa tudo isso de qualquer jeito; aqui e pra que o corpo nem TENTE -- o dono via o
		// boneco andar e ser "teleportado de volta" (2026-09-07). Ver `PorQueNaoAnda`, que zera o passo.
		// (2026-10-27, o pedido 128) E A CONTAGEM DA MINHA LUTA, do mesmo jeito.
		// (2026-11-05, o pedido 230) NO TEMPO PARADO NADA SAI DA MAO: o corpo fica como estava (a guarda e a carga nao caem -- o tempo parou com
		// elas), e o servidor recusa o resto de qualquer jeito. Ver `NoTempoParado`.
		if (NoTempoParado)
		{
			PorAPoseDoCorpo();
			return;
		}

		if (TravadoPeloTorneio)
		{
			if (_guarda) { _guarda = false; GameClient.Instance?.SendGuard(false); }
			if (_carregando) { _carregando = false; GameClient.Instance?.SendCarregar(false); }
			PorAPoseDoCorpo();
			return;
		}

		// GUARDA. Segurar ALT ergue o braco; erguer a guarda no instante do golpe vira
		// contra-ataque, e por isso ela e um estado continuo e nao um toque.
		//
		// ============================ ANDAR NAO BAIXA A GUARDA (dono, 2026-10-12) ============================
		// Ate este dia a linha de baixo tinha um `&& !andando`: apertar uma direcao baixava a guarda. Era do port, desde
		// o primeiro commit, e so do CLIENTE -- o servidor nunca baixou a guarda de quem anda, e os NPCs sempre andaram
		// de guarda erguida (o `Cerebro` manda `Rumo` e `Guardar` no mesmo comando). No DM tambem se anda bloqueando:
		// o `holdblock()` so liga `blocking` (`CombatMovement.dm:73-82`), e quem le esse bit no laco de movimento tira
		// o `canfight`, nao o passo (`movement handler.dm:173`).
		//
		// O dono, perguntado se isso valia so dentro da disputa de guarda ou sempre: *"Sempre, como no BYOND"*. E e o
		// que a saida de lado precisa (*"sair da frente do ataque de ki enquanto defende com a guarda"*): com o
		// `!andando`, a guarda caida no passo chegaria ao servidor ANTES do passo (ela vai na hora, pelo canal
		// confiavel; o passo espera a vez dos 30 Hz), o lado das maos cairia (`GameServer.LadoOk`) e sair seria levar
		// o raio. Ver `EixoDoRaioQueSeguro`.
		// ======================================================================================================
		bool guardaAgora = Teclas.Segura417("guard") && !Foco.Digitando
			&& !(AndarBaixaAGuardaDeTeste && andando);
		if (guardaAgora != _guarda)
		{
			_guarda = guardaAgora;
			_guardaAte481 = _guarda ? Time.GetTicksMsec() + 400 : 0;
			GameClient.Instance?.SendGuard(_guarda);
		}

		if (!Foco.AtalhosMudos) LerMira();

		if (!Foco.AtalhosMudos) LerTeclaC(delta);
		else if (_carregando) { _carregando = false; GameClient.Instance?.SendCarregar(false); }

		if (!Foco.AtalhosMudos && Teclas.Apertou417("reverter"))
			GameClient.Instance?.SendTransformar(false);

		// UM soco por vez. Sem esta trava, martelar o espaco re-armava o cronometro a cada
		// tecla e o personagem ficava preso na pose de soco pra sempre -- e como todo estado
		// do .dmi tem loop, o ciclo se repetia sem nunca voltar a ficar de pe.
		if (!Foco.Digitando && !EspacoDaRespiracaoFocada() && Teclas.Apertou417("attack") && _ataqueAte <= 0)
		{
			// SHIFT + ESPACO = GOLPE PESADO, e com ele a investida longa. So ESPACO = golpe
			// leve, com um passo curto pra fechar o meio metro que falta. Nao ha tecla
			// separada de "soco forte": no original o golpe so ficava pesado quando saia em
			// dash (`1 + dash_delay` virava o `Type`), e SHIFT ja e essa escolha.
			// VIRA PRO ALVO MARCADO, na tela, ANTES de socar.
			//
			// O servidor ja girava o `Facing` pelo marcado (`GameServer.Atacar`) -- mas a direcao
			// que ele calcula so viaja pros OUTROS, no snapshot. O meu proprio sprite e desenhado
			// por mim, com a direcao que saiu do MEU movimento. Sem esta linha, marcar alguem que
			// esta atras e apertar espaco desenhava o soco pro lado errado enquanto o golpe, no
			// servidor, saia certo -- as duas pontas contando historias diferentes do mesmo golpe.
			if (World.Instancia?.PosicaoDoAlvo is { } alvo)
			{
				var pAlvo = new Vec2(alvo.X - _pos.X, alvo.Y - _pos.Y);
				_facing = MoveRules.FacingFrom(pAlvo, _facing);
				_visual.SetMotion(_facing, false);
			}

			Protocol.Golpe golpe = _shift ? Protocol.Golpe.Pesado : Protocol.Golpe.Leve;
			double dura = _cadencia * Protocol.PesoDoGolpe(golpe);

			// DE ONDE EU SAIRIA, guardado pro caso de ter havido investida.
			//
			// O VULTO NAO NASCE AQUI. Nascia -- e o dono viu o defeito: apertar SHIFT+ESPACO sem
			// ninguem por perto deixava miragem parado no lugar. O cliente nao tem como saber se a
			// investida ACONTECEU: quem escolhe o alvo, cobra o Ki e testa a parede no caminho e o
			// servidor. Ele responde isso no relato do golpe (`HitEvent.Zanzo`), e o vulto sai la --
			// neste ponto, que e onde o corpo estava quando a tecla foi apertada.
			//
			// ============================ VALE PROS DOIS GOLPES ============================
			// Isto so rodava no golpe PESADO, e estava errado: o servidor chama `Aproximar` nos DOIS
			// (`longo: golpe == Pesado` -- GameServer.Combat.cs), com 160px no pesado e 80px no leve.
			// Ou seja, o soco LEVE tambem investe, tambem marca `Zanzo`, e tambem faz o cliente
			// chamar `DeixarVulto()` -- so que com a posicao guardada no ULTIMO shift+espaco.
			//
			// O dono descreveu exatamente isso: "ao apertar espaco dentro do range do tp sem o shift,
			// o efeito do zanzoken acontece no ultimo local q usei o shift+espaco, ele n ta
			// atualizando com a posiçao atual do player". A miragem podia nascer do outro lado do
			// mapa, no lugar onde ele tinha investido minutos antes.
			// ==============================================================================
			// (E a marca responde pelo salto DESTE golpe e de mais nenhum -- ver `OrigemDoSalto`.)
			MarcarSaida();

			_ataqueAte = _poseDoGolpe481 = dura;
			// a animacao e ESTICADA pra caber no golpe: com a cadencia nova (~0,33 s) o ciclo
			// que veio do .dmi (~0,8 s) nao terminaria antes do proximo soco
			//
			// (2026-10-13) COM ALGUEM NA MAO O GOLPE NAO E SOCO: ele alterna o estrangulamento
			// (`GameServer.EstrangularEmVezDeSocar`), e a pose de soco nao toca -- *"estrangular um inimigo q ta no
			// teu grab, nao deveria tocar a animaçao de socar"*. O pedido continua indo: quem aperta e o servidor.
			// (2026-12-22, o pedido 481) SOCO OU CHUTE, sorteado aqui e contado ao servidor: os outros veem o golpe que eu vi.
			int desenho481 = _visual.ProximoGolpe();
			if (!_segurando || EstrangularTocaOSocoDeTeste) _visual.RestartState("attack", dura, desenho481);
			_guardaAte481 = 0;   // o servidor baixa a guarda de quem soca -- ver `GuardaErguida481`
			GameClient.Instance?.SendAction(golpe, desenho481);
		}

		LerAtividade(andando);

		// (2026-10-16) NO AR, O SOCO VOLTA PRO VOO: a mesma pergunta da pose de voo (`PorAPoseDoCorpo`), feita ANTES da trava do
		// soco -- e durante ela que o `flick` acaba. Ver `CharacterVisual.EmVoo`.
		_visual.EmVoo = _altitude > 0f || _nadando;

		// a pose de soco tem prioridade enquanto dura
		if (_poseDoGolpe481 > 0) return;

		PorAPoseDoCorpo();
	}

	/// <summary>
	/// A POSE DO CORPO ACORDADO -- guarda, voo/nado, treino, meditacao ou parado.
	///
	/// ============================ POR QUE ELA VIROU FUNCAO ============================
	/// Ela era o fim do <see cref="LerAcoes"/>, e o `if (_caido)` de la em cima RETORNA antes de
	/// chegar aqui. Isso estava certo enquanto "caido" e "morto" eram a mesma coisa; hoje um morto
	/// pode estar **de pe** no Outro Mundo (ver <see cref="_caido"/>), e ele precisa da mesma pose
	/// de sempre -- inclusive a de VOO, que e como se anda por la.
	///
	/// Sem esta chamada o `SetState` fica pegajoso: quem caiu na Terra em `ko` e depois subiu passa a
	/// estadia inteira com o sprite de nocaute na propria tela. Copiar as tres linhas pra dentro do
	/// `if` teria dado a segunda casa da mesma escolha -- e a primeira a envelhecer seria a de la.
	/// ==============================================================================
	/// </summary>
	private void PorAPoseDoCorpo()
	{
		// ============================ O SPRITE DE VOO EXISTE, E NAO ERA USADO ============================
		// A folha de cada personagem tem um estado `flight` desenhado -- o mesmo que o `icon_state =
		// "Flight"` do original (`flying.dm:114`). O `CharacterVisual.SetPose(Voando)` ja mapeava
		// pra ele e o servidor ja mandava a pose... mas so pros OUTROS.
		//
		// O corpo LOCAL nao recebe pose por snapshot: ele decide a sua aqui, e esta linha reescrevia
		// o estado pra "default" TODO QUADRO. Resultado: quem voava se via andando no ar enquanto
		// todo mundo o via em pose de voo. E o mesmo tipo de assimetria que ja tinha aparecido no
		// soco do Zanzo Clash.
		//
		// A altura e o criterio, e nao um `_voando` proprio: ela vem do servidor e ja e a fonte de
		// tudo o mais (colisao, nevoa, sombra). Enquanto o corpo estiver acima do chao -- inclusive
		// CAINDO por exaustao --, a pose e a de voo.
		// ================================================================================================
		// ============================ NADAR ENTRA NA MESMA LINHA, E DE PROPOSITO ============================
		// A pose e a MESMA folha (`flight`), porque o original faz literalmente isso
		// (`icon_state = "Flight"`, `Swim.dm:17`). O que o nado NAO traz junto e o resto do voo: a
		// altura continua zero, entao o corpo nao sobe na tela (o `AplicarAltura` nao mexe nada), a
		// sombra nao nasce (o node so e criado quando a altura sai de zero) e a nevoa de altitude
		// tambem nao. "Entrar na animacao do fly sem sair do chao" e, aqui, exatamente esta linha.
		// ================================================================================================
		// ============================ O RAIO NA MAO VEM ANTES DO VOO, E ISSO E O DM ============================
		// `usr.icon_state = "Blast"` (`beams.dm:280`) e escrito DEPOIS do `icon_state = "Flight"` de
		// quem ja estava voando (`flying.dm:114`), e nada reescreve o Flight por tique -- so o NADO se
		// reafirma assim (`Stats.dm:399`). Entao no original o raio ganha do voo, e o corpo continua no
		// ar (a altura e outro campo) com a pose do feixe.
		//
		// A ORDEM E A MESMA DO SERVIDOR, e tem que ser: quem decide a pose dos OUTROS e o
		// `ServerPlayer.Pose`, que poe o canal acima do `Voando` pelo mesmo argumento. Duas ordens
		// diferentes dariam o defeito classico deste arquivo -- o dono se vendo pairar enquanto todo
		// mundo o ve atirando.
		//
		// E SO A FASE DE TIRO MUDA A POSE: carregar nao escreve `icon_state` nenhum no original (o
		// bloco de carga do verb so poe `forceicon`, som e o overlay -- `beams.dm:288-300`), entao quem
		// esta reunindo energia cai na escada normal e fica no idle, com o brilho da
		// `CargaDeRaioVisual` por cima. Ver `Protocol.Pose.Canalizando`.
		// ===================================================================================================
		// (2026-10-19) QUEM DORME O SLEEP DO MAJIN NAO TEM POSE AQUI: dorme em pe, pela escada de baixo (parado, ou pairando no ar) -- a mesma
		// escolha do `ServerPlayer.Pose` pros outros. O que mostra o sono e o "z" (`World.MarcarDormindo`).
		if (_raioSaindo) { _visual.SetPose(Protocol.Pose.Canalizando, canalAtirando: true); return; }

		// (2026-10-18) AO LEME A POSE NAO E A DE VOO -- o dono: *"o personagem fica voando quando eu piloto a nave , ele deveria so ficar parado na
		// capital ship e meditando na pod"*. Pilotar liga o voo e o corpo paira (e a altura que faz a nave cruzar agua, lava e cenario), mas quem
		// esta dentro esta SENTADO: na nave grande, parado; no pod e no foguete, meditando. A mesma escolha que o servidor faz pros outros
		// (`GameServer.PoseNoSnapshot`).
		if (AoLeme && !AoLemeVoaDeTeste)
		{
			_visual.SetState(GameClient.Instance?.VeiculoMontado == Jandirus.Core.Tech.NaveGrande.Tipo ? "default" : "meditate");
			return;
		}

		// (2026-12-22, o pedido 481) A GUARDA ERGUIDA TEM DESENHO -- o dono: *"O botao de guarda vai usar os frames de guarda"*. O tiro e o soco
		// continuam com prioridade, na mesma ordem do `ServerPlayer.Pose`.
		if (GuardaErguida481) { _visual.SetPose(Protocol.Pose.Bloqueando); return; }
		if (_altitude > 0f || _nadando) { _visual.SetState("flight"); return; }

		_visual.SetState(_atividade switch
		{
			Protocol.Activity.Treinando => "train",
			Protocol.Activity.Meditando => "meditate",
			// MINERAR NAO TEM FOLHA PROPRIA nos .dmi (ver acima o que o corpo tem): a de treino e a de "corpo
			// ocupado trabalhando", e e a mesma que o servidor manda pros outros (`ServerPlayer.Pose`).
			Protocol.Activity.Minerando => "train",
			_ => "default",
		});
	}

	/// <summary>
	/// (2026-12-22, o pedido 481) A GUARDA QUE VALE, e nao a tecla. Socar com o ALT preso baixa a guarda no servidor (`ca.Guardar(false)`) e so
	/// solta-lo e apertar de novo a ergue; sem perguntar a ficha eu me via defendendo e os outros nao. A tecla recem apertada vale por conta
	/// propria ate a ficha responder, pra a pose sair na hora.
	/// </summary>
	private bool GuardaErguida481 => _guarda && (_ultimaFicha?.Guarda == true || Time.GetTicksMsec() < _guardaAte481);
	private ulong _guardaAte481;

	/// <summary>
	/// T TREINA, M MEDITA.
	///
	/// ============================ A FERA NAO MEDITA (dono, 2026-10-09) ============================
	/// *"ta dando pre meditar na forma de oozaru ai ele fica andando meditando tomado pela IA"*.
	///
	/// Este metodo saiu do `LerAcoes` no dia em que o M virou "a saida da fera": o ramo da posse do
	/// `_Process` o chamava sozinho, com um parametro que cortava o treino e deixava a meditacao. A saida
	/// nunca funcionou (300 s de meditacao pra uma forma de 300 s -- ver o bloco do freio em
	/// `Core/Forms/Oozaru.cs`) e o que ela produzia era o defeito acima. O parametro e a chamada sairam, e
	/// ficou o que e daqui:
	///
	///   * possuido, nenhuma tecla e lida (o ramo `_semRedeas` do `_Process` nem chega neste metodo), e a
	///     atividade que estava ligada cai no instante da posse (<see cref="ReceberPosse"/>);
	///   * virado em fera e ainda dirigindo, o M e recusado AQUI. O servidor tambem recusa
	///     (`GameServer.DefinirAtividade`), mas sem esta guarda o `_atividade` local ficaria dizendo
	///     "meditando" pra pose e pro HUD de um corpo que o servidor sabe que nao esta.
	/// ==========================================================================================
	/// </summary>
	/// <summary>
	/// DEFEITO INJETADO (bancada `--diagtranse`): dentro da mente a tecla de meditar volta a so mexer na
	/// atividade -- o estado de antes de 2026-10-10, em que nao havia gesto de saida. Lido pela propria linha da
	/// saida, em <see cref="LerAtividade"/>.
	/// </summary>
	public static bool MNaoAcordaDeTeste;

	private void LerAtividade(bool andando)
	{
		bool fera = !Jandirus.Core.Forms.Oozaru.FeraMeditaDeTeste
					&& GameClient.Instance is { MeuOozaru: not Jandirus.Core.Forms.FormaOozaru.Nao };

		// VIREI FERA AGORA: o servidor desligou o treino e a meditacao na transformacao (o `train=0; med=0`
		// do `Buff()` do DM), e a pose e o HUD daqui acompanham.
		if (fera && !_eraFera) LargarAAtividade();
		_eraFera = fera;

		Protocol.Activity nova = _atividade;
		// "MINERAR" NAO TEM TECLA PROPRIA: o pedido vem do verb e do "Parar" da faixa (ver `PedirMineracao`). ANTES
		// do portao dos atalhos, e de proposito: um clique num botao nao e uma letra que o chat esteja comendo.
		// O mesmo toc-toc do T e do M -- pedir minerando PARA.
		if (LerPedidoDeMineracao())
		{
			if (_atividade == Protocol.Activity.Minerando) nova = Protocol.Activity.Parado;
			// ANDANDO NAO COMECA: o `if (andando)` logo abaixo derrubaria o pedido calado, e verb que nao
			// responde e o pior dos defeitos deste menu.
			else if (andando) Chat.Sistema(Jandirus.Core.Economia.Recurso.NaoSeMineraAndando);
			else
			{
				nova = Protocol.Activity.Minerando;
				GameClient.Instance?.EsquecerMineracao();   // a faixa nao abre com os numeros da leva anterior
			}
		}
		// "treinar" e "meditar" sao T e M -- no meio de uma frase, nao; e no meio de um embate tambem
		// nao (eram letras do embate ate ele virar so WASD, e o silencio ficou). Ver `Foco.AtalhosMudos`.
		else if (Foco.AtalhosMudos) { }
		else if (Teclas.Apertou417("train"))
		{
			// A TELINHA, como a do M: normal (o AFK de hoje) ou focado. Quem ja treina, para.
			if (!LerOTreino(andando, ref nova)) return;
		}
		else if (Teclas.Apertou417("meditate"))
		{
			// ============================ O M PERGUNTA ANTES DE MEDITAR ============================
			// *"faca q ao MEDITAR uma TELINHA vai abrir e perguntar se vc quer so MEDITAR NORMAL ou ir
			// pra MEDITACAO PROFUNDA"*. A pergunta e a <see cref="TelaDeMeditacao"/>, e quem RESPONDE
			// por ela e o `EscolheuMeditar` aqui embaixo -- a atividade e deste arquivo (ela e a pose
			// do proprio corpo), e uma telinha que mandasse o pacote sozinha deixaria o `_atividade`
			// mentindo: o M seguinte reabriria a pergunta em vez de parar a meditacao.
			//
			// SAIR NAO E ESCOLHA: quem ja esta meditando aperta M e para, como sempre. A pergunta e da
			// ENTRADA, e um menu pra levantar seria um clique a mais em cima de um gesto que ja estava
			// certo.
			//
			// ANDANDO NAO ABRE: o `if (andando)` logo abaixo derrubaria o pedido de qualquer jeito, e
			// uma telinha que aparece pra ser ignorada e pior do que nao aparecer.
			//
			// A FERA NAO ABRE, e nao medita: quem virou macaco e ainda dirige o corpo aperta M e ouve por que
			// (a recusa do servidor chegaria pelo chat de qualquer jeito; esta e a que evita a telinha).
			//
			// SEM A TELINHA MONTADA (mundo ainda subindo, bancada sem interface), o M volta a meditar
			// direto. Uma tecla que nao responde porque um node nao nasceu seria a pior das falhas.
			// ==================================================================================
			//
			// DENTRO DA MENTE, O M ACORDA -- `if(mind_session) mind_exit()` (`Meditate.dm:20-21`), o gesto de
			// saida do original que nao tinha sido portado: aqui o M so parava a atividade (ou reabria a
			// telinha com o botao da profunda apagado), e a unica porta era um verb no fim do menu P. ANTES
			// de tudo, e sem olhar a atividade: quem esta numa mente e aperta a tecla de meditar quer sair.
			// O mesmo verbo do botao do alto da tela -- ver `SaidaDaMente`.
			if (!MNaoAcordaDeTeste && SaidaDaMente.NaMente) { SaidaDaMente.Pedir(); return; }

			if (_atividade == Protocol.Activity.Meditando) nova = Protocol.Activity.Parado;
			else if (fera) { Chat.Sistema("a fera não medita."); return; }
			else if (!andando && TelaDeMeditacao.Instancia is { } pergunta)
			{
				// O M FECHA O QUE O M ABRIU -- a mesma toc-toc do menu da tecla E.
				if (pergunta.NaTela) pergunta.Fechar();
				else pergunta.Abrir(EscolheuMeditar);
				return;
			}
			else nova = Protocol.Activity.Meditando;
		}

		if (andando) nova = Protocol.Activity.Parado;   // nao se treina correndo

		if (nova != _atividade)
		{
			_atividade = nova;
			GameClient.Instance?.SendActivity(nova);
		}
	}

	/// <summary>
	/// A RESPOSTA DA TELINHA (ver <see cref="TelaDeMeditacao"/>): `true` = profunda, `false` = normal.
	///
	/// **METODO NOMEADO, e nao lambda**, pelo motivo de sempre neste projeto: o que se entrega pra
	/// outro node tem que ter nome pra poder ser lido (e, no dia em que virar assinatura, cancelado).
	///
	/// ============================ OS DOIS PACOTES, NESTA ORDEM ============================
	/// A profunda manda DOIS: a atividade (`C2S.Activity`, que escreve o `Ficha.med` do servidor) e a
	/// habilidade (`C2S.Habilidade`, que e a porta da mente). A ordem importa, porque o servidor
	/// recusa quem nao esta meditando -- e ela esta GARANTIDA: os dois saem no mesmo canal confiavel
	/// e ordenado (`Protocol.ChannelReliable`, `ReliableOrdered`), entao o `case "mente"` roda depois
	/// do `case Activity` do mesmo jogador, sempre.
	///
	/// O `SendHabilidade` e o MESMO que o verb apagado do menu P mandava: a telinha trocou a porta,
	/// nao o encanamento. Nada mudou no servidor por causa dela.
	/// ================================================================================
	/// </summary>
	private void EscolheuMeditar(EscolhaDaMeditacao escolha)
	{
		// A FOCADA senta e pede o anel da respiracao. Normal e profunda ficam o caminho de sempre.
		if (escolha == EscolhaDaMeditacao.Focada) { EscolheuMeditarFocada(); return; }

		// PELO CAMINHO DE SEMPRE: escrever o `_atividade` aqui e o que faz a pose de meditar aparecer
		// no proprio corpo (`PorAPoseDoCorpo`) e o M seguinte PARAR a meditacao em vez de reperguntar.
		_atividade = Protocol.Activity.Meditando;
		GameClient.Instance?.SendActivity(Protocol.Activity.Meditando);
		if (escolha == EscolhaDaMeditacao.Profunda) GameClient.Instance?.SendHabilidade("mente");
		// (2026-10-25) E QUEM ESCOLHEU ESTUDAR liga o estudo de cabeca -- no mesmo canal ordenado, depois da atividade (o servidor ja o ve meditando)
		if (escolha == EscolhaDaMeditacao.Estudando) GameClient.Instance?.SendTech("estudar_meditando");
	}

	/// <summary>Eu era fera no quadro passado? A virada e o que derruba a atividade -- ver <see cref="LerAtividade"/>.</summary>
	private bool _eraFera;

	/// <summary>
	/// A ATIVIDADE CAI SEM PACOTE: o servidor ja a desligou por conta propria (a fera assumiu o corpo, ou o
	/// corpo acabou de virar fera) e nao esta esperando ouvir nada. O que se acerta aqui e a metade DESTA
	/// ponta -- a pose do proprio corpo e o HUD --, que so sabem do `_atividade`.
	/// </summary>
	private void LargarAAtividade()
	{
		if (_atividade == Protocol.Activity.Parado) return;
		_atividade = Protocol.Activity.Parado;
		GameClient.Instance?.AtividadeCaiu();
	}

	/// <summary>
	/// DEFEITO INJETADO (bancada `--validacoesteste`, ponta do cliente): o corpo nao escuta o servidor derrubar o
	/// treino ou a meditacao -- a pose e o "TREINANDO" do HUD continuam num corpo que ja nao ganha nada. Lido pela
	/// propria escuta, em <see cref="OnAtividadeCaiu"/>.
	/// </summary>
	public static bool AtividadeNaoCaiDeTeste;

	/// <summary>
	/// O SERVIDOR DERRUBOU (OU RECUSOU) O MEU TREINO OU A MINHA MEDITACAO -- o efeito
	/// <see cref="Jandirus.Core.Stats.TreinoEMeditacao.EfeitoDeQueCaiu"/>, a zero, pelo `GameClient.EfeitoCaiu`.
	/// Quem decide se o corpo treina e ele (`GameServer.Atividade.cs`): voando, brigando, caido ou fora do lugar,
	/// nao. A atividade daqui cai SEM PACOTE, como na posse e na mineracao -- foi ele quem parou.
	///
	/// SO AS DUAS: a mineracao tem o canal dela (<see cref="OnMineracao"/>), e um "caiu" atrasado nao pode
	/// derrubar a picareta de quem acabou de trocar de atividade.
	/// </summary>
	private void OnAtividadeCaiu(string efeito, long ms)
	{
		if (AtividadeNaoCaiDeTeste || ms != 0 || efeito != Jandirus.Core.Stats.TreinoEMeditacao.EfeitoDeQueCaiu) return;
		if (_atividade is Protocol.Activity.Treinando or Protocol.Activity.Meditando) LargarAAtividade();
	}

	/// <summary>
	/// O QUE ESTE CORPO ESTA FAZENDO (parado, treinando, meditando). SO PRA BANCADA (`--diagforma`).
	///
	/// Existe pra a bancada poder cobrar que, possuido, NENHUMA das duas teclas muda isto -- a regra do
	/// lado do cliente e a ausencia de uma leitura, e ausencia nao deixa pacote pra espiar.
	/// </summary>
	public Protocol.Activity AtividadeDeTeste => _atividade;

	// =====================================================================
	// MINERAR -- a terceira atividade (dono, 2026-10-10)
	//
	// *"adicionando um verb chamado mineirar ao qual vc comeca a pegar resource por segundo [...] ao estar
	// mineirando e igual meditacao vc n pode se mover nem fazer nada"*. A regra (quanto rende, de onde sai, o
	// que interrompe) e do servidor -- `GameServer.Recursos.cs`. Daqui sai a DECLARACAO, pelo mesmo
	// `C2S.Activity` do treino e da meditacao, e a metade desta ponta: a pose do corpo e o que o HUD diz.
	// =====================================================================
	/// <summary>
	/// HA UM PEDIDO DO VERB "MINERAR" ESPERANDO, e em que QUADRO ele foi feito (`Engine.GetProcessFrames`) e a que
	/// horas (relogio do processo, so pro defeito injetado).
	///
	/// ESTATICO E COM PRAZO, e as duas coisas tem motivo. Estatico: quem pede e o verb do menu P e o "Parar" da
	/// faixa (`PainelDeMineracao`), que nao tem o corpo na mao -- e a atividade e DESTE arquivo (ela e a pose do
	/// proprio corpo; ver <see cref="EscolheuMeditar"/>). Com prazo: o pedido e lido no
	/// <see cref="LerAtividade"/>, que nao roda com o corpo arremessado ou sem as redeas, e um pedido sem prazo
	/// ficaria guardado ate o corpo voltar -- minerando sozinho um minuto depois do clique.
	///
	/// ============================ O PRAZO E EM QUADROS, E NAO EM MILISSEGUNDOS ============================
	/// Era em milissegundos (400), e um QUADRO LONGO comia o clique calado: o botao era apertado, o quadro
	/// seguinte demorava mais que o prazo (o servidor no mesmo processo nascendo a populacao do mundo, uma zona
	/// carregando, uma pausa do coletor) e, quando o corpo enfim lia o pedido, ele ja tinha "vencido" -- sem
	/// frase, sem nada. Foi a `--diagminerar` que pegou, numa rodada com o boot mais pesado. O que se quer do
	/// prazo e "o corpo teve a chance de ler e nao leu", e isso se conta em quadros do corpo: um quadro longo e
	/// UM quadro.
	/// ==================================================================================================
	/// </summary>
	private static bool _haPedidoDeMineracao;
	private static ulong _pedidoDeMineracaoNoQuadro;
	private static long _pedidoDeMineracaoEm;

	/// <summary>
	/// Quantos quadros um pedido de minerar vale sem ser lido. Dois: o do proprio clique (o botao pode ser
	/// apertado depois de o corpo ja ter rodado neste quadro) e o seguinte.
	/// </summary>
	private const ulong QuadrosDeValidadeDoPedidoDeMineracao = 2;

	/// <summary>
	/// DEFEITO INJETADO (bancada `--diagminerar`): o pedido vence pelo RELOGIO (400 ms), como na primeira versao
	/// -- e um quadro mais longo que isso come o clique. Lido pela propria leitura, em
	/// <see cref="LerPedidoDeMineracao"/>.
	/// </summary>
	public static bool PedidoDeMineracaoVenceNoRelogioDeTeste;

	/// <summary>
	/// O VERB "MINERAR" (e o "Parar" da faixa): comeca se o corpo nao esta minerando, para se esta -- o mesmo
	/// toc-toc do T e do M. So um PEDIDO: quem decide se ha o que tirar deste chao e o servidor.
	///
	/// O QUE ESTA PONTA JA SABE RECUSAR, RECUSA AQUI, COM A FRASE: sem isto o "MINERANDO" acenderia e apagaria
	/// no HUD a cada pedido que o servidor fosse negar, e o pedido de um corpo caido (que nem le atividade)
	/// morreria calado. As perguntas sao as do servidor (`PorQueNaoMinera`), pelas mesmas funcoes do Core, e as
	/// frases sao as mesmas constantes -- e ele continua sendo quem decide: o que passar daqui e ele negar, cai
	/// pelo <see cref="OnMineracao"/>.
	/// </summary>
	public static void PedirMineracao()
	{
		if (GameClient.Instance is not { Connected: true } cli) return;

		// PARAR NUNCA E RECUSADO: quem esta minerando e pede, para.
		if (cli.Atividade != Protocol.Activity.Minerando)
		{
			string porque = PorQueNaoMinero(cli);
			if (porque.Length > 0) { Chat.Sistema(porque); return; }
		}
		_haPedidoDeMineracao = true;
		_pedidoDeMineracaoNoQuadro = Engine.GetProcessFrames();
		_pedidoDeMineracaoEm = System.Environment.TickCount64;
	}

	/// <summary>
	/// Por que este corpo nao pode comecar a minerar, pelo que o cliente sabe -- vazio = pode pedir. Na ordem do
	/// servidor. Morto nao minera nem de pe no Outro Mundo: e a ficha que se le aqui, e nao o
	/// <see cref="_caido"/> (que e "deitado").
	///
	/// O LUGAR SAO AS DUAS PERGUNTAS DO CORE, as mesmas do servidor: ha planeta de onde tirar (a superficie, ou
	/// uma CAVERNA dele -- `Recurso.PlanetaDaReserva`), e o teto nao barra (`Recurso.OTetoBarra`: no mapa do
	/// planeta so a ceu aberto; na caverna, em qualquer lugar). O teto e o que ESTA tela ve (`World.EuEstouSobTeto`).
	/// </summary>
	private static string PorQueNaoMinero(GameClient cli) =>
		  cli.Sheet.KO || cli.Sheet.Morto                              ? Jandirus.Core.Economia.Recurso.SemCondicoesDeMinerar
		: cli.MeuOozaru != Jandirus.Core.Forms.FormaOozaru.Nao         ? Jandirus.Core.Economia.Recurso.AFeraNaoMinera
		: PresoNoTorneio || cli.Sheet.Empurrado                        ? Jandirus.Core.Economia.Recurso.NaoDaPraMinerarAgora
		: Jandirus.Core.Economia.Recurso.PlanetaDaReserva(cli.Zone) == null
																	   ? Jandirus.Core.Economia.Recurso.NaoHaOQueMinerar
		: Jandirus.Core.Economia.Recurso.OTetoBarra(cli.Zone, World.Instancia?.EuEstouSobTeto ?? false)
																	   ? Jandirus.Core.Economia.Recurso.NaoSeMineraSobTeto
		: "";

	/// <summary>Ha um pedido de minerar ainda valido? Ler GASTA o pedido -- ele e um clique, nao um estado.</summary>
	private static bool LerPedidoDeMineracao()
	{
		if (!_haPedidoDeMineracao) return false;
		_haPedidoDeMineracao = false;
		return PedidoDeMineracaoVenceNoRelogioDeTeste
			? System.Environment.TickCount64 - _pedidoDeMineracaoEm <= 400
			: Engine.GetProcessFrames() - _pedidoDeMineracaoNoQuadro <= QuadrosDeValidadeDoPedidoDeMineracao;
	}

	/// <summary>
	/// DEFEITO INJETADO (bancada `--diagminerar`): o cliente nao escuta o servidor parar a mineracao -- a pose, o
	/// "MINERANDO" do HUD e a faixa continuam de pe num corpo que ja nao tira nada. Lido pela propria escuta, em
	/// <see cref="OnMineracao"/>.
	/// </summary>
	public static bool MineracaoNaoCaiDeTeste;

	/// <summary>
	/// O SERVIDOR CONTOU COMO ESTA A MINHA MINERACAO (`S2C.Mineracao`, pelo `GameClient.MineracaoMudou`).
	///
	/// PAROU (a reserva secou, eu soquei, o corpo foi tirado do lugar, o pedido foi negado): a atividade daqui
	/// cai SEM PACOTE, como na posse -- foi ele quem parou, e nao ha o que declarar de volta.
	///
	/// ESTA DE PE E ESTA PONTA NAO ESTA MINERANDO: os dois lados se cruzaram no fio (um "parei" daqui e um
	/// "comecou" de la). A atividade e DECLARADA por esta ponta, entao a resposta e redeclarar a que vale aqui:
	/// o servidor para, e as duas pontas voltam a contar a mesma historia. Sem isto o corpo seguiria minerando
	/// la -- recurso pingando, pose de treino na tela dos outros -- com este cliente dizendo que esta parado.
	/// </summary>
	private void OnMineracao(bool ativa)
	{
		if (MineracaoNaoCaiDeTeste) return;
		if (!ativa) { if (_atividade == Protocol.Activity.Minerando) LargarAAtividade(); }
		else if (_atividade != Protocol.Activity.Minerando) GameClient.Instance?.SendActivity(_atividade);
	}

	// =====================================================================
	// A TECLA C
	// =====================================================================
	/// <summary>Segurando C agora (o `is_drawing` do original).</summary>
	private bool _carregando;

	/// <summary>Quanto falta do prazo do toque duplo. 0 = nao ha toque pendente.</summary>
	private double _duploAte;

	/// <summary>
	/// A JANELA DO TOQUE DUPLO, em segundos. E o `spawn(10) dblclk=0` do DM -- dez decimos.
	///
	/// Um segundo parece largo pra duplo clique de mouse, mas isto NAO e duplo clique: e uma tecla
	/// que tambem tem funcao de segurar, e quem toca duas vezes esta alternando entre dois gestos
	/// com o mesmo dedo. Janela curta faria o jogador falhar a transformacao e sair carregando.
	/// </summary>
	private const double JanelaDoDuplo = 1.0;

	/// <summary>DEFEITO INJETADO (bancada --diagcparado): o C pede a carga SEM mandar antes o passo andado (a descarga do `LerTeclaC`), como
	/// ate 2026-12-05 -- o servidor recusa o ultimo passo e o corpo volta pra tras. Desligado no jogo.</summary>
	public static bool CSemDescargaDeTeste;

	/// <summary>Os pedidos de subir e de descer do quadro anterior (as teclas de altura e o piloto que decola): a descarga da tecla C os
	/// repete, pra nao apagar no servidor o pedido que o envio de 30 Hz ja tinha levado (2026-12-06, a revisao do pedido 288).</summary>
	private bool _querSubir, _querDescer;

	/// <summary>DEFEITO INJETADO (bancada --diagcparado): a descarga do C sai SEM os pedidos de altura, como na primeira versao do pedido 288
	/// (2026-12-05) -- o servidor le "nem sobe nem desce" e o corpo que subia ou descia voando para por um tique. Desligado no jogo.</summary>
	public static bool DescargaSemAlturaDeTeste;

	/// <summary>
	/// C FAZ TRES COISAS, e era isso que faltava: o dono avisou que "o C não é só pra transformar".
	///
	///   segurar          reune energia (o servidor decide o quanto, ver `CargaDeKi`)
	///   tocar duas vezes tenta subir a escada de transformacao
	///   soltar           para
	///
	/// A ORDEM IMPORTA: o toque e detectado ANTES de a carga comecar, e a carga comeca no mesmo
	/// quadro. Isso deixa o gesto natural -- tocar duas vezes carrega um tiquinho no meio, que e
	/// exatamente o que acontecia no original (`Draw_Energy` chama `Energy_Draw` E conta o clique
	/// na mesma passada).
	/// </summary>
	private void LerTeclaC(double delta)
	{
		if (_duploAte > 0) _duploAte -= delta;

		// SEGURAR. Caido nao carrega -- o servidor recusa de qualquer jeito, e mandar mesmo assim
		// seria um pacote por quadro pra ouvir nao.
		bool quer = !_caido && Teclas.Segura417("transformar");

		// ============================ A DESCARGA: O PASSO ANDADO SAI ANTES DA CARGA (2026-12-05, o pedido 288) ============================
		// O dono: *"ao apertar C enquanto anda o personagem ao parar ele leva um leve teleporte pra tras... deveria ficar no exato local onde
		// apertou o c"*. O passo deste quadro (e os andados desde o ultimo envio de 30 Hz, ate 33 ms) so sairia no PROXIMO envio sequenciado;
		// o `SendCarregar` (e o `SendTransformar` do toque duplo) vai na hora pelo canal confiavel e chegava ANTES. O servidor ja carregando
		// recusava aquele passo (`PodeMexerOCorpo`, `GameServer.AplicarInput`) e corrigia o corpo pro ultimo ponto que tinha -- o teleporte
		// pra tras, de ate 1 envio de 30 Hz (conta: ~5 px na base de 160 px/s do `MoveRules`, ~12 px correndo). O estado de AGORA vai antes, no canal
		// confiavel e ordenado da carga. (2026-12-06, a revisao) COM OS PEDIDOS DE ALTURA DO QUADRO ANTERIOR: o servidor grava subir/descer de
		// TODO pacote, antes de qualquer recusa (`GameServer.AplicarInput`), e a carga nao prende a altura -- a descarga com os dois falsos
		// fazia o corpo que descia voando parar (ou subir pro andar de pairar) ate o envio seguinte, ate 33 ms depois.
		if (quer && !_carregando && !CSemDescargaDeTeste)
			Passos451.Enviar(GameClient.Instance?.SendState(_pos, _facing, _saiuDoLugarNoQuadro || Debatendo, _correndo,
				_querSubir, _querDescer, confiavel: true) ?? 0);

		if (Teclas.Apertou417("transformar"))
		{
			if (_duploAte > 0) { _duploAte = 0; GameClient.Instance?.SendTransformar(true); }
			else _duploAte = JanelaDoDuplo;
		}

		if (quer == _carregando) return;

		_carregando = quer;
		GameClient.Instance?.SendCarregar(quer);

		// E SO ISSO. A tecla PEDE; quem decide e o servidor, e quem acende e o `World` ao receber
		// o efeito de volta (ver World.AoCairEfeito).
		//
		// A VERSAO ANTERIOR ACENDIA AQUI MESMO, com o comentario "o meu corpo nao entra no
		// snapshot, entao tem que ser ligado aqui". O raciocinio estava certo sobre o snapshot e
		// errado sobre a conclusao: o corpo local realmente nao vem no snapshot, mas a resposta
		// nao era adivinhar -- era usar o canal de efeito, que o servidor ja mandava e ninguem
		// escutava. Sem isso, apertar C sem Ki Unlocked acendia aura pra um poder que o servidor
		// tinha recusado, e o jogador ficava com luz, som e Ki parado.
	}

	/// <summary>O typepath da skill que libera a imagem remanescente (`misc.dm:35`).</summary>
	private const string PathDoZanzoken = "/datum/skill/ki/Afterimage";

	/// <summary>
	/// Sei fazer o Zanzoken?
	///
	/// O CLIENTE PODE DECIDIR ISTO SOZINHO porque a resposta nao muda nada no mundo -- ela decide
	/// se um sprite semitransparente aparece por meio segundo. A lista de skills ja chega aqui
	/// (`S2C.Skills`), entao perguntar ao servidor seria uma ida e volta de rede pra desenhar.
	///
	/// Se algum dia o vulto virar mecanica (confundir a mira do adversario, como o
	/// `Zanzoken_Afterimage` de nivel 4 faz no original), a decisao muda de lado na hora: efeito
	/// que altera o resultado da luta e do servidor, sem excecao.
	/// </summary>
	private static bool TemZanzoken() =>
		GameClient.Instance?.SkillsAprendidas.Contains(PathDoZanzoken) == true;

	/// <summary>
	/// Onde o corpo estava quando o golpe saiu. O relato do servidor chega um RTT depois, e ate la
	/// o personagem JA investiu -- desenhar o vulto na posicao do momento o poria em cima do alvo,
	/// que e o oposto de "ficou pra tras".
	/// </summary>
	private Vector2 _deOndeSai;

	/// <summary>
	/// Ate quando o <see cref="_deOndeSai"/> responde por um salto (relogio do motor, em ms). Zero: nenhum gesto
	/// meu esta esperando o servidor, e o salto que chegar nao foi pedido por mim. Ver <see cref="OrigemDoSalto"/>.
	/// </summary>
	private ulong _saidaValeAte;

	/// <summary>
	/// UM SEGUNDO: a confirmacao de um gesto chega um RTT depois dele, e um RTT de um segundo ja e um jogo que
	/// nao responde a nada. Passado isso, o salto que chegar nao e o deste gesto.
	/// </summary>
	private const ulong JanelaDaSaidaMs = 1000;

	/// <summary>
	/// GRAVA DE ONDE EU SAIO, pra um gesto que ainda vai ser confirmado pelo servidor.
	///
	/// O soco ja fazia isso sozinho; a PISCADA por duplo clique precisava disto e nao tinha. Ver
	/// o comentario do <see cref="DeixarVulto"/>.
	/// </summary>
	public void MarcarSaida()
	{
		_deOndeSai = new Vector2(_pos.X, _pos.Y);
		_saidaValeAte = Time.GetTicksMsec() + JanelaDaSaidaMs;
	}

	/// <summary>A marca do ultimo gesto, como ele a gravou. So pra bancada (`--diagmiragem`).</summary>
	public Vector2 SaidaMarcadaDeTeste => _deOndeSai;

	/// <summary>
	/// O servidor confirmou o deslocamento: e aqui que o vulto nasce, na <paramref name="origem"/> que o
	/// <see cref="OrigemDoSalto"/> escolheu pra ESTE salto -- a posicao que o CLIENTE guardou no instante
	/// do gesto, quando o salto e de um gesto meu.
	///
	/// ============================ POR QUE NAO USAR A POSICAO DO SERVIDOR ============================
	/// O pacote da piscada (`S2C.Zanzo`) traz a posicao de onde o corpo saiu, e a piscada usava ELA.
	/// Duas coisas dao errado nisso, e nenhuma acontece no caminho do soco:
	///
	///   1. E UMA POSICAO ATRASADA. `pl.Pos` no servidor e a ultima que CHEGOU por pacote de input.
	///      Entre o cliente mandar o duplo clique e o servidor atender, o corpo ja andou -- entao a
	///      miragem nasce alguns pixels atras de onde o jogador realmente estava.
	///
	///   2. OS DOIS PACOTES VEM POR CANAIS DIFERENTES. A `Correction` (que move o corpo) vai no canal
	///      CONFIAVEL e o `Zanzo` (que cria a miragem) no NAO CONFIAVEL -- e o LiteNetLib nao garante
	///      ordem ENTRE canais. Ou seja, a ordem em que o corpo salta e a miragem aparece muda de
	///      pacote pra pacote, e as vezes a miragem nasce em cima do corpo que ainda nao saiu.
	///
	/// O caminho do soco nunca teve nenhum dos dois problemas porque ele NAO PERGUNTA a posicao ao
	/// servidor: o cliente guarda onde estava no instante da tecla e desenha ali. O dono notou
	/// exatamente essa assimetria -- "o tp via dash nao causa o bug visual" --, e a correcao e fazer
	/// a piscada usar o mesmo caminho, nao inventar um terceiro.
	/// ================================================================================================
	/// </summary>
	public void DeixarVulto(Vector2 origem, bool longa = false)
	{
		if (GetParent() is { } palco) Zanzoken.Deixar(palco, this, origem, longa: longa);
	}

	/// <summary>
	/// O BORRAO DO SALTO, no meu proprio corpo -- pela MESMA origem que o vulto usa.
	///
	/// Ele nao e a outra metade do <see cref="DeixarVulto"/>: o vulto e a Afterimage (skill), o borrao
	/// e o deslocamento (qualquer corpo). Estao lado a lado porque compartilham a origem.
	///
	/// **NAO HA NADA AQUI QUE SEJA "DO JOGADOR"**: o `RastroDeCorrida.Arranque` e o mesmo node e o mesmo
	/// metodo que o corpo remoto e o do NPC chamam. A <paramref name="origem"/> chega escolhida pelo
	/// <see cref="OrigemDoSalto"/>, a unica coisa que o corpo local sabe melhor que o pacote -- e nem sempre.
	/// </summary>
	public void BorrarArranque(Vector2 origem)
	{
		if (GetNodeOrNull<RastroDeCorrida>(CaminhoDoRastro) is { } rastro) rastro.Arranque(origem);
	}

	/// <summary>
	/// DE ONDE ESTE CORPO SALTOU -- e a resposta muda conforme quem esta dirigindo. Perguntada UMA vez por
	/// salto anunciado (`World.AoPiscar`): a resposta GASTA a marca, e o borrao e o vulto recebem a mesma.
	///
	/// ============================ COM AS REDEAS: A MINHA, GUARDADA ============================
	/// Quem apertou a tecla fui eu, e eu guardei a posicao no instante do gesto (`_deOndeSai`). As duas
	/// razoes pra nao usar a do pacote estao inteiras no <see cref="DeixarVulto"/>: ela esta ATRASADA
	/// (e a ultima que chegou ao servidor por input) e vem por um canal SEM ORDEM garantida com a
	/// correcao que move o corpo.
	///
	/// ============================ MAS SO PRO SALTO QUE EU PEDI: A MARCA E DE UM SALTO SO ============================
	/// O dono (2026-10-14): *"zanzoken miragem ta bem bugado, ele n fica criando miragem por onde passo, ele fica
	/// criando miragem no ultimo local q usei o zanzoken/after image"*. A marca so e escrita por DOIS gestos -- a tecla
	/// do soco e o duplo clique da piscada -- e era lida por TODO salto anunciado pro corpo local. Ha saltos que nenhum
	/// dos dois pede: a Zanzoken Afterimage (lote G14) anuncia uma miragem a cada meio segundo ONDE O CORPO ESTA,
	/// durante cinco segundos; o Zanzoken Rush salta de diagonal em diagonal em volta do alvo; o Zanzoken Combo, o
	/// Rapid Movement e o Light Buster tambem saltam pelo servidor. Todos saiam daqui com a posicao do ULTIMO soco ou da
	/// ultima piscada: as onze miragens da Afterimage empilhadas num ponto que o corpo tinha deixado ha minutos. Quem
	/// assistia de fora via certo -- o corpo remoto sempre usou a origem do pacote.
	///
	/// Entao a marca responde por UM salto, e so dentro da janela do gesto (<see cref="JanelaDaSaidaMs"/>): o primeiro
	/// salto que chega a gasta. O que chega sem marca viva -- o salto de tecnica, ou o segundo salto do Rush -- usa a
	/// origem do servidor, e as duas objecoes acima nao mordem ali: nao ha instante de gesto pra ela estar atrasada em
	/// relacao a ele, e a miragem de quem anda nasce onde o corpo ESTAVA, que e o que ela desenha.
	///
	/// A JANELA E O QUE SEGURA O SOCO QUE NAO INVESTIU: colado no outro nao ha arranque (e o soco mais comum de uma
	/// troca), e a marca dele ficaria viva sem salto nenhum pra gasta-la -- respondendo pelo proximo salto, que veio de
	/// outra tecla, talvez minutos depois.
	/// ==============================================================================================================
	///
	/// ============================ SEM AS REDEAS: A DO SERVIDOR, SEMPRE ============================
	/// **E aqui mora a fera do Oozaru e a furia lendaria.** Um corpo possuido tambem arranca -- so que
	/// quem aperta a tecla e o cerebro, no servidor. O `_deOndeSai` so e escrito no `LerAcoes`, que a
	/// posse nao roda: ele ficaria parado no ultimo soco que o DONO deu, possivelmente minutos e uma
	/// zona atras. O borrao nasceria como uma faixa atravessando o mapa.
	///
	/// Nao e hipotese: e literalmente o defeito que o dono ja relatou uma vez neste mesmo campo --
	/// *"o efeito do zanzoken acontece no ultimo local q usei o shift+espaco"*. Sem redeas, as duas
	/// objecoes acima nem se aplicam: o corpo ja nao anda por input nenhum (ele PERSEGUE o ponto do
	/// servidor, ver `ReceberPosse`), entao a posicao do pacote e a unica verdade que existe.
	/// ==========================================================================================
	/// </summary>
	public Vector2 OrigemDoSalto(Vector2 doServidor)
	{
		bool doMeuGesto = !_semRedeas && (Time.GetTicksMsec() <= _saidaValeAte || MarcaDeSaidaEternaDeTeste);
		_saidaValeAte = 0;
		return doMeuGesto ? _deOndeSai : doServidor;
	}

	/// <summary>
	/// DEFEITO INJETADO (bancada `--diagmiragem`): a marca volta a responder por TODO salto do corpo local, sem prazo
	/// e sem gastar -- o estado de antes de 2026-10-14, o relato do dono. Lido pelo <see cref="OrigemDoSalto"/>.
	/// Falso em jogo, sempre.
	/// </summary>
	public static bool MarcaDeSaidaEternaDeTeste;

	/// <summary>(2026-12-11, o pedido 368) Quanto falta da janela do L duplo, em segundos (0 = nenhum toque pendente): aberta pelo 1o
	/// toque no `travar_alvo` (o `LerMira`), fechada pelo 2o; o prazo corre no topo do `_Process`.</summary>
	private double _duploLAte;

	/// <summary>
	/// (2026-12-11, o pedido 368) A JANELA DO L DUPLO, em segundos: o 2o toque no `travar_alvo` ate este tanto depois do 1o solta o alvo.
	/// Mais curta que o 1 s do toque duplo do C (`JanelaDoDuplo`): o toque simples do L passa pro seguinte, e quem pula o lacaio pra
	/// pegar o chefe atras dele toca em sequencia -- com 1 s, o 2o toque do ciclo viraria soltar. Publica pra bancada (`--diagtrava`).
	/// </summary>
	public const double JanelaDoDuploL = 0.3;

	/// <summary>(2026-12-11, o pedido 368) DEFEITO INJETADO (bancada `--diagtrava`): o 2o toque rapido no L nao solta o alvo -- passa
	/// pro seguinte, como antes do pedido. Falso em jogo, sempre.</summary>
	public static bool DuploLNaoSoltaDeTeste;

	/// <summary>
	/// Onde mirar. A zona nao GARANTE o membro -- so pesa o sorteio a favor dele -- mas e o
	/// que permite ir atras das pernas de quem foge ou da cabeca de quem esta quase caindo.
	/// (2026-12-11, o pedido 368) Sem o `static`: o L duplo guarda a janela no corpo (`_duploLAte`).
	/// </summary>
	private void LerMira()
	{
		if (GameClient.Instance is not { } cli) return;

		byte? zona = null;
		if (Teclas.Apertou417("aim_none")) zona = 0;
		else if (Teclas.Apertou417("aim_head")) zona = 1;
		else if (Teclas.Apertou417("aim_torso")) zona = 2;
		else if (Teclas.Apertou417("aim_abdomen")) zona = 3;
		else if (Teclas.Apertou417("aim_arms")) zona = 4;
		else if (Teclas.Apertou417("aim_legs")) zona = 5;
		else if (Teclas.Apertou417("aim_tail") && Hud.Instancia?.PodeMirarRabo == true) zona = 6;   // (2026-12-18, o pedido 437)
		if (zona.HasValue) cli.SendAim(zona.Value);

		if (Teclas.Apertou417("lethal")) cli.SendLethal(!cli.Letal);
		// (2026-10-17) o lock-on. (2026-12-11, o pedido 368) E O L DUAS VEZES RAPIDO SOLTA O ALVO -- o dono: *"faca com q apertar L duas
		// vezes rapido vc tire o target q vc esta no momento ao inves de so tirar target clicando em si mesmo duas vezes"*. O 1o toque
		// trava (ou passa pro seguinte) NA HORA, como sempre, e abre a janela; o 2o dentro dela solta o alvo e a fecha -- o 3o rapido e um
		// toque novo. E o toque duplo do C (`LerTeclaC`) com a janela do L. Pela acao, e nao pelo `Key.L`: vale pra tecla que o jogador
		// religar.
		if (!Teclas.Apertou417("travar_alvo")) return;
		if (_duploLAte > 0 && !DuploLNaoSoltaDeTeste)
		{
			_duploLAte = 0;   // fechada: o 3o toque rapido trava de novo
			World.Instancia?.SoltarOAlvo();
		}
		else
		{
			_duploLAte = JanelaDoDuploL;
			World.Instancia?.TravarNoMaisPerto();
		}
	}

	/// <summary>
	/// O servidor recusou o passo. Aqui NAO se discute: a posicao dele vale. Escreve na
	/// posicao EXATA, nao so no no -- senao o proximo quadro parte da posicao antiga e a
	/// correcao e engolida.
	/// </summary>
	private void OnCorrected(uint seq, Vec2 pos, bool repetir)
	{
		// (2026-12-19, o pedido 451) Ordem de reposicionar ou perda do controle local encerra o historico antes de qualquer retorno.
		if (!repetir || PorQueNaoAnda.Length != 0 || EixoDoRaioQueSeguro != null || LevadoNoColo)
		{
			Passos451.Limpar();
			repetir = false;
		}
		// NO MEIO DO VOO a correcao tambem REVELA O RUMO: e a diferenca entre onde o servidor diz
		// que estou e onde eu estava. Sem isso o cliente nao teria como deslizar sozinho -- o rumo
		// do arremesso nunca viaja num campo proprio.
		// NO VOO a correcao vira ALVO, nao teleporte: o corpo desliza ate la (ver _Process). Fora
		// dele continua valendo na hora -- correcao de passo tem que ser imediata.
		if (_empurrado) { _alvoDoVoo = pos; return; }
		// SEM AS REDEAS, IDEM: a correcao que ainda estiver no ar (pacotes de input que sairam antes de
		// a fera assumir) vira ALVO. Aplicada crua, ela teleportaria o corpo entre dois quadros e
		// desfaria a perseguicao -- que e o proprio deslize voltando por outra porta.
		if (_semRedeas) { _alvoDaPosse = pos; return; }
		// (2026-10-18) OBSERVANDO UMA NAVE, IDEM: o olho persegue a nave (`SeguirANaveObservada`), e a correcao que ainda estiver no ar e so
		// mais um ponto dela.
		if (Observando) { _alvoDaPosse = pos; return; }
		if (Possuido) { _alvoDaPosse = pos; return; }   // (2026-10-18) e possuido pelo Neo Tuffle, idem: e so mais um ponto do corpo que eu sigo
		// NO COLO, a posicao e a do corpo que me leva, DESENHADO (2026-10-13): a correcao crua me poria a frente dele.
		if (LevadoNoColo) return;
		bool planeta = Mapa != null && World.Instancia?.Mapa447 == Mapa;
		if (repetir)
		{
			World.Instancia?.MontarGradeDeCorpos(_corpos);
			var vizinhos = new Vizinhanca(_corpos, GameClient.Instance?.LocalId ?? 0, Voo.Andar(_altitude));
			pos = Passos451.Corrigir(seq, pos, Mapa, Voo.ModoNaAltura(_altitude, ModoDoCorpo), planeta, vizinhos);
		}
		bool cruzou = planeta && !MoveRules.Perto447(Mapa!, _pos, pos).Equals(pos);
		_pos = pos;
		Desenhar();
		if (cruzou) World.Instancia?.Cruzou447();
	}

	/// <summary>Ate onde o servidor ja arremessou o corpo. O cliente desliza ate aqui.</summary>
	private Vec2 _alvoDoVoo;

	/// <summary>
	/// Velocidade do voo em px/s. E a mesma do servidor -- dois tiles a cada 0,1 s = 640 px/s --,
	/// entao o cliente chega no mesmo lugar e a correcao seguinte quase nao tem o que corrigir.
	/// </summary>
	private const double VelocidadeDoVoo =
		Jandirus.Core.Combat.Empurrao.TilesPorTique * ZoneCollision.TileSize / Jandirus.Core.Combat.Empurrao.SegundosPorTique;

	/// <summary>
	/// PARA ONDE O SERVIDOR ME MANDOU. Troca de zona, decolagem, pouso, saida da mente.
	///
	/// Escreve na posicao EXATA (`_pos`) e nao so no no. Escrever so no no e um bug silencioso:
	/// `_pos` e a verdade da simulacao -- e dela que sai o proximo passo e o que se manda pro
	/// servidor -- entao o corpo continuaria andando a partir do lugar ANTIGO e o servidor
	/// corrigiria pra sempre. Em terra isso passava batido (os spawns sao perto); no espaco a
	/// distancia e de milhoes de pixels e o defeito virou visivel na hora.
	/// </summary>
	public void Teleportar(Vec2 pos)
	{
		Passos451.Limpar();
		_pos = pos;
		// O ALVO DA POSSESSAO VAI JUNTO. Sem isto, quem for teleportado enquanto o servidor dirige o
		// corpo seria puxado de volta pelo alvo antigo no quadro seguinte -- ate o proximo snapshot
		// chegar, o corpo andaria pro lugar de onde acabou de sair.
		_alvoDaPosse = pos;
		Destino = null;   // chegou noutro lugar: o piloto anterior nao vale mais
		Desenhar();
	}
}
