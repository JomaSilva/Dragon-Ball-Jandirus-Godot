using Godot;
using Jandirus.Core.Forms;
using Jandirus.Core.World;

namespace Jandirus.Client;

/// <summary>
/// (2026-11-16, o pedido 236) A CUTSCENE DA PRIMEIRA VEZ E A ESFERA DE CORES INVERTIDAS -- o dono: *"melhore as cinematicas das
/// transformaçoes quando se transforma pela primeira vez, com jogos de cameras, efeitos de proximidade, colocando aquelas 2 barras pretas no
/// topo da tela pra parecer uma cutscene mesmo etc. e nas transformaçoes de LSSJ faça uma esfera de shaders (todos q estao no local veem
/// isso) q se expande, e tudo dessa esfera fica com as cores invertidas, e dps outra esfera pulsa fazendo as cores voltarem, e fica nessa ate
/// o fim da cinematica ao qual as cores ficam normais, sendo so um efeito da primeira vez q transforma"*.
///
/// ============================ DUAS COISAS, E CADA UMA TEM O SEU PUBLICO ============================
///   * AS FAIXAS E A CAMERA SAO DA TELA DE QUEM VIRA (ele, perguntado: *"Só de quem transforma"*): duas faixas pretas entram quando a
///     cena comeca e saem quando ela acaba, a INTERFACE sai da tela enquanto ela dura (*"Esconder o painel"*, vendo a primeira foto, e
///     depois *"Esconda toda a UI do jogo"* -- ver o bloco de baixo), e a camera corta de enquadre em enquadre pelo plano que o Core tira do
///     roteiro (`Jandirus.Core.Forms.Cutscene`) -- zoom INTEIRO a cada corte (*"Cortes secos, em degraus"*), e so o deslocamento desliza.
///     A camera e do `World`: a cena PEDE o enquadre a cada quadro (`World.EnquadrarACena`) e a devolve em todo caminho de saida;
///   * A ESFERA E DO MUNDO (*"todos q estao no local veem isso"*): toda tela que tem a cena a desenha em volta do corpo de quem vira. E um
///     quad de tela na camada ZERO -- abaixo de toda a interface, que nao inverte --, com o centro e os raios convertidos do mundo a cada
///     quadro: quem esta perto ve a esfera passar por cima dele, quem esta longe a ve de fora. O relogio e conta do Core
///     (`EsferaInvertida.Ciclos`).
///
/// SO NA PRIMEIRA VEZ, as duas: a cutscene, porque quem cria a cena diz se ela e a estreia (`Rodar`, pelo degrau que o servidor mandou); a
/// esfera, porque so o roteiro da estreia lendaria tem a bandeira (`Cinematicas.EstreiaLendaria`).
///
/// ============================ A INTERFACE SAI DA TELA, E NAO E APAGADA (2026-11-17) ============================
/// A primeira versao apagava (`Visible = false`) toda camada de tela a vista e as acendia no fim, como o preludio do SSJ2 faz por 4 s.
/// Numa cena inteira (o SSJ3 dura 143 s) isso quebrava de tres jeitos, achados na leitura de revisao:
///   * quase toda tela do jogo e uma camada que fica ACESA a vida inteira e abre/fecha um filho (`_raiz`, `_painel`): apagada a camada,
///     a pausa que quem joga abrisse no meio da cena ficava aberta e INVISIVEL -- e a tela de carregamento, e o QTE do embate;
///   * o campo do chat perde o teclado quando some, e o resto da frase de quem digitava ia pros atalhos do jogo;
///   * o menu P (o unico que abre e fecha pelo `Visible` da propria camada), fechado no meio da cena, voltava aceso no fim.
/// ENTAO a cena nao toca no `Visible` de ninguem: ela DESLOCA a camada pra fora da tela (`CanvasLayer.Offset`, que ninguem mais escreve),
/// e o estado de cada tela continua sendo do dono dela -- inclusive do preludio e do branco das divinas, que apagam e acendem por conta
/// propria. E SO SAI O QUE ESTA NA TELA:
///   * as camadas DE FUNDO (o painel, a faixa do radio, o chat: a camada das faixas pra baixo) saem a cena inteira;
///   * as TELAS (da camada 3 pra cima) so saem se estao mostrando alguma coisa naquele instante, e voltam a ser do dono no momento em
///     que ele mexe nelas (fecha, abre outra parte). Tela fechada nao e tocada: quando abrir, aparece;
///   * QUEM DIGITA VE O QUE DIGITA: o chat fica na tela enquanto o campo dele tem o teclado, e sai de novo quando ele acaba; a tela
///     aberta com o teclado num campo de texto dela volta a ser do dono;
///   * O QTE DO EMBATE E O ANEL DO TREINO FOCADO NAO SAO INTERFACE: sao jogo, e as letras deles tem prazo.
/// (O QUE NAO MUDOU: no SSJ2 e nas estreias divinas o preludio e o branco continuam APAGANDO toda camada acesa enquanto duram, como
/// antes deste pedido -- ali o campo de quem digitava fecha. E o branco de OUTRA cena, de um corpo perto, apaga as faixas e a esfera
/// desta enquanto dura.)
/// ==============================================================================================================
///
/// ============================ A FRASE DO GESTO IGNORADO, NA PROPRIA CENA (2026-11-30, o pedido 269) ============================
/// Desde o pedido 268 o gesto de forma ignorado no meio da cena (o C duplo, a tecla de forma, o X) avisa no chat de quem apertou, uma
/// vez por cena: "a transformacao ainda nao terminou.". NA CUTSCENE O CHAT ESTA FORA DA TELA, e quem apertou so lia a linha quando a
/// cena acabava. Medido em 2026-11-29/30 pelo robo `dcutscene` (as rodadas `vd1` e `vf1`, a regua C15b2 de entao): na estreia do Super
/// Saiyajin a linha do X dos 4 s chegava com o painel e o chat fora da tela, e a cena prende o corpo 25 s; na foto de depois da cena
/// da `vd1` ela esta no chat, acima das narracoes -- e na da `vf1` nem isso: as falas de quem estava perto ja a tinham tirado do painel.
/// O dono, perguntado o que fazer com a frase na estreia: *"Mostrar na cena"*. ENTAO a cena que tirou o chat da tela O OUVE enquanto o
/// segura (<see cref="AoOuvirNaCutscene"/>), e a frase que chega e escrita na FAIXA DE BAIXO, como legenda:
///   * SO ESSA FRASE, e so a do servidor (a categoria e literal): os outros recados e a fala de quem esta perto continuam so no chat;
///   * NO MEIO DA FAIXA DE BAIXO, com a LETRA da frase da cena de chegada de chefe (`CenaDaChegada`, a outra cena de faixas do jogo --
///     la a frase fica no meio da tela; aqui, dentro da faixa): a faixa e preta e a interface saiu dela;
///   * A FRASE E DA FAIXA: esmaece com ela (a opacidade da letra e a da frase vezes a da faixa; o lugar e sempre o da faixa aberta).
///     Nunca fica opaca sobre o quadro que a cutscene enquadra, e a que ainda esta na tela quando a cena acaba sai com as faixas;
///   * POR <see cref="Cutscene.AvisoNaCena"/> SEGUNDOS DE TELA ACESA: o preludio do SSJ2 apaga toda camada de tela (o dono: *"tudo do
///     jogo sumiria"*), e a frase que chega nele espera o preludio acabar pra contar o tempo dela;
///   * A LINHA CONTINUA INDO PRO CHAT: quando a cena acaba ela esta la, como antes;
///   * O QUE PODE COBRI-LA (o tempo dela corre do mesmo jeito, e a linha esta no chat): o chat de quem digita, que volta pra tela por
///     cima da ponta esquerda da faixa; a pausa; o menu P arrastado ou esticado ate a linha (no lugar de fabrica ele acaba acima dela:
///     a regua C10f2); a cena de chegada de um chefe, que tem a faixa dela;
///   * SEM ATO NO AQUECIMENTO DO LOBBY, e medido: o quadro em que a letra nasce nao pesa (a conta esta no <see cref="TocarOAviso"/>).
/// ONDE e POR QUANTO TEMPO sao escolha minha, dita ao dono no fecho do pedido com a foto.
/// ==============================================================================================================
///
/// AS DUAS CAMADAS DA CENA SAO FILHAS DELA: morrem com ela em qualquer saida, e o branco DESTA cena (que apaga as camadas de tela dos
/// outros) as poupa. No SSJ2 a cutscene so comeca quando o preludio acaba (`Cinematica.PreludioNaFrente`): ate la as faixas tem altura
/// zero, e a camera e do jogador.
/// </summary>
public partial class Transformacao
{
	/// <summary>
	/// A camada das faixas: acima do mundo e dos efeitos de tela dele (a esfera, o clima), e ABAIXO das telas (camada 3 em diante) -- a
	/// que quem joga abrir no meio da cena (o menu, a pausa) aparece por cima delas. E a linha que separa a interface DE FUNDO das telas
	/// (<see cref="EhDeFundo"/>).
	/// </summary>
	public const int CamadaDasFaixas = 2;

	/// <summary>
	/// A camada da esfera: a ZERO, a dos filtros de tela do mundo (a nevoa de altitude, a gota) -- acima do mundo, abaixo de TODA a
	/// interface (o painel e a faixa do radio moram na 1), e fora da tinta do dia. Quem assiste continua com a interface dele a vista, e
	/// ela nao pode sair em negativo.
	/// </summary>
	public const int CamadaDaEsfera = 0;

	/// <summary>ESTA CENA E A DA PRIMEIRA VEZ DA FORMA? Dito por quem a cria (`Rodar`): o tocador recebe o roteiro pronto e nao ve o degrau.</summary>
	private bool _estreia;

	/// <summary>Esta cena abriu a cutscene NESTA tela -- as faixas e a camera. So a de quem vira (<see cref="TemCutscene"/>).</summary>
	private bool _cutscene;

	private Cutscene.Plano[] _planos = [];
	private CanvasLayer? _faixas;
	private ColorRect? _faixaDeCima, _faixaDeBaixo;

	private CanvasLayer? _camadaDaEsfera;
	private ColorRect? _quadroDaEsfera;
	private ShaderMaterial? _matDaEsfera;

	/// <summary>Os ciclos da esfera desta cena -- vazio ate o beat que a arma.</summary>
	private EsferaInvertida.Ciclo[] _ciclosDaEsfera = [];

	/// <summary>PRA ONDE VAI A CAMADA QUE SAI DA TELA: cem mil px abaixo dela, somados ao deslocamento que a camada ja tinha.</summary>
	private static readonly Vector2 ForaDaTela = new(0f, 100000f);

	/// <summary>
	/// Uma camada que as cutscenes tiraram da tela: onde ela estava, se e de fundo e -- pras telas -- o retrato de como o dono a deixou
	/// (<see cref="Retrato"/>).
	/// </summary>
	private sealed record Tirada(CanvasLayer Camada, Vector2 Lugar, bool DeFundo, int Retrato);

	/// <summary>
	/// AS CAMADAS DE INTERFACE QUE AS CUTSCENES EM CURSO TIRARAM DA TELA, e quantas cenas as seguram. ESTATICOS, como a tranca do corpo
	/// (`_presos`): duas estreias de quem joga podem se cruzar -- o corpo fica solto na cauda da cena (o SSJ1 prende 25 s de 27,4), e a
	/// forma seguinte pode estrear ali. Se cada cena devolvesse o que tirou, a primeira traria a interface de volta no meio da segunda. A
	/// lista e uma so, e so a ULTIMA cena a sair devolve.
	/// </summary>
	private static readonly List<Tirada> _interfaceFora = [];

	/// <inheritdoc cref="_interfaceFora"/>
	private static int _cenasSemInterface;

	/// <summary>Esta cena e uma das que seguram a interface fora da tela.</summary>
	private bool _semInterface;

	/// <summary>
	/// (2026-11-30, o pedido 269) A FRASE DO GESTO IGNORADO QUE CHEGOU A ESTA CENA, ja na lingua desta tela -- nula ate a primeira chegar
	/// (a maior parte das cutscenes nunca tem uma). Ver <see cref="AoOuvirNaCutscene"/>.
	/// </summary>
	private string? _fraseDoAviso;

	/// <summary>...ha quantos segundos de tela ACESA ela chegou (<see cref="Cutscene.OpacidadeDoAviso"/>)...</summary>
	private double _avisoHa;

	/// <summary>...e a letra dela na faixa de baixo: nasce no primeiro quadro depois da chegada, filha da camada das faixas (sai com a cena).</summary>
	private Label? _aviso;

	/// <summary>DEFEITO INJETADO (bancada `--diagcutscene`): nenhuma cena abre faixas nem mexe na camera -- o jogo de antes do pedido 236. Falso em jogo, sempre.</summary>
	internal static bool SemCutsceneDeTeste;

	/// <summary>DEFEITO INJETADO (bancada `--diagcutscene`): a cutscene abre tambem na tela de quem ASSISTE. Falso em jogo, sempre.</summary>
	internal static bool CutscenePraQuemAssisteDeTeste;

	/// <summary>DEFEITO INJETADO (bancada `--diagcutscene`): a esfera so e desenhada na tela de quem vira. Falso em jogo, sempre.</summary>
	internal static bool EsferaSoDeQuemViraDeTeste;

	/// <summary>DEFEITO INJETADO (bancada `--diagcutscene`): a cena interrompida nao devolve a camera. Falso em jogo, sempre.</summary>
	internal static bool CutsceneNaoDevolveDeTeste;

	/// <summary>DEFEITO INJETADO (bancada `--diagcutscene`): a interface fica na tela durante a cutscene, cortada pelas faixas -- a primeira foto que o dono viu. Falso em jogo, sempre.</summary>
	internal static bool InterfaceNaCutsceneDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (bancada `--diagcutscene`): TODA camada de interface sai da tela, mostre alguma coisa ou nao, e fica fora ate o
	/// fim da cena -- a cutscene de antes de 2026-11-17, em que a pausa aberta no meio dela ficava aberta e invisivel. Falso em jogo, sempre.
	/// </summary>
	internal static bool TelaFechadaSaiDaTelaDeTeste;

	/// <summary>DEFEITO INJETADO (bancada `--diagcutscene`): a camada em que quem joga digita continua fora da tela -- ele escreve as cegas. Falso em jogo, sempre.</summary>
	internal static bool DigitaAsCegasDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (bancada `--diagcutscene`): a saida da cena para logo depois de devolver a cutscene -- o passo de baixo do `Soltar`
	/// que quebra. Com ele ligado a camera e a interface tem que ter voltado assim mesmo. Falso em jogo, sempre.
	/// </summary>
	internal static bool SaidaQuebradaDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (bancada `--diagcutscene`): a volta da interface nao confere se a camada ainda vive -- a que morreu no mesmo quadro
	/// da cena lanca no meio da volta, e as que vinham depois dela na lista ficam fora da tela. Falso em jogo, sempre.
	/// </summary>
	internal static bool VoltaSemConferirDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (bancada `--diagcutscene`): o ensaio da cutscene abre e nao fecha -- a interface fica fora da tela ate a cena do
	/// ensaio sair da arvore. Falso em jogo, sempre.
	/// </summary>
	internal static bool EnsaioNaoFechaDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (bancada `--diagcutscene`): o ensaio roda mesmo com uma cutscene em curso -- e leva pra fora da tela a tela que quem
	/// joga abriu no meio dela. Falso em jogo, sempre.
	/// </summary>
	internal static bool EnsaioComCutsceneEmCursoDeTeste;

	/// <summary>Quantas vezes o ensaio da cutscene rodou neste processo (o aquecimento monta cada ato duas vezes). Pra bancada.</summary>
	internal static int EnsaiosDaCutsceneDeTeste { get; private set; }

	/// <summary>
	/// HA UMA CUTSCENE COM A INTERFACE FORA DA TELA AGORA? Pra quem acende coisa na tela sozinho, sem gesto de quem joga, e nao pode
	/// faze-lo no meio dela: a dica "[E] ..." do `MenuDeInteracao`, que segue o que esta por perto (o adversario que cai nocauteado ao
	/// lado de quem vira).
	/// </summary>
	internal static bool InterfaceForaDaTela => _cenasSemInterface > 0;

	/// <summary>DEFEITO INJETADO (bancada `--diagcutscene`): a camada das faixas fica onde nasceu entre os filhos da cena -- por cima do chat. Falso em jogo, sempre.</summary>
	internal static bool FaixasPorCimaDoChatDeTeste;

	/// <summary>
	/// ESTA CENA TEM CUTSCENE NESTA TELA? A da primeira vez, na tela de quem vira. Perguntado no nascimento (o chao solto mede a tela do
	/// plano aberto) e uma vez so: quem vira nao muda no meio da cena.
	/// </summary>
	private bool TemCutscene() => _estreia && !SemCutsceneDeTeste && (_souEu || CutscenePraQuemAssisteDeTeste);

	/// <summary>
	/// O NASCIMENTO (do `_Ready`): as faixas, fora da tela, o plano de camera e a interface tirada da tela -- so na cena que tem cutscene;
	/// e o quad da esfera, apagado, em toda tela que recebeu um roteiro com a bandeira. O material da esfera nasce AQUI, segundos antes do
	/// primeiro desenho: o Godot compila o shader em segundo plano quando o primeiro material dele nasce, e quem nasce e desenha no mesmo
	/// quadro espera a compilacao. (Desde 2026-11-17 o primeiro material deste shader nasce no ensaio do lobby, e com ele a compilacao e a
	/// pipeline -- ver <see cref="EnsaiarAEsfera"/>; esta ordem continua valendo pra quem roda sem o aquecimento.)
	/// </summary>
	private void MontarACutscene()
	{
		if (TemCutscene()) AbrirACutscene(_cena);

		if (!_cena.Beats.Any(b => b.Faz.HasFlag(Efeito.EsferaInvertida))) return;
		(_quadroDaEsfera, _matDaEsfera) = NovoQuadroDaEsfera();
		_camadaDaEsfera = new CanvasLayer { Name = "EsferaInvertida", Layer = CamadaDaEsfera, Visible = false };
		AddChild(_camadaDaEsfera);
		_quadroDaEsfera.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_camadaDaEsfera.AddChild(_quadroDaEsfera);
	}

	/// <summary>
	/// A CUTSCENE ABRE: as faixas, fora da tela, o plano de camera do <paramref name="roteiro"/> e a interface tirada da tela. Do nascimento
	/// da cena que tem cutscene, com o roteiro dela -- e do ensaio do aquecimento, com o da estreia (<see cref="EnsaiarACutscene"/>).
	/// </summary>
	private void AbrirACutscene(Cinematica roteiro)
	{
		_cutscene = true;
		_planos = Cutscene.Planos(roteiro);
		_faixas = new CanvasLayer { Name = "FaixasDeCinema", Layer = CamadaDasFaixas };
		AddChild(_faixas);
		// POR BAIXO DO CHAT, que mora na mesma camada 2 e volta pra tela enquanto quem joga digita: entre camadas do mesmo numero o
		// motor desenha primeiro a de menor indice entre os filhos do pai dela, e o chat nao e o primeiro filho do `Boot`.
		if (!FaixasPorCimaDoChatDeTeste) MoveChild(_faixas, 0);
		var raiz = new Control { Name = "Raiz", AnchorRight = 1, AnchorBottom = 1, MouseFilter = Control.MouseFilterEnum.Ignore };
		_faixas.AddChild(raiz);
		_faixaDeCima = new ColorRect { Name = "DeCima", Color = Colors.Black, AnchorRight = 1, MouseFilter = Control.MouseFilterEnum.Ignore };
		_faixaDeBaixo = new ColorRect
		{
			Name = "DeBaixo", Color = Colors.Black, AnchorTop = 1, AnchorRight = 1, AnchorBottom = 1, MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		raiz.AddChild(_faixaDeCima);
		raiz.AddChild(_faixaDeBaixo);

		// A INTERFACE SAI DA TELA ENQUANTO A CUTSCENE DURA -- ver `TirarAInterfaceDaTela`.
		if (!InterfaceNaCutsceneDeTeste)
		{
			_semInterface = true;
			_cenasSemInterface++;
			TirarAInterfaceDaTela();
			// (2026-11-30, o pedido 269) ...E QUEM TIROU O CHAT DA TELA PASSA A OUVI-LO, ate devolver -- ver `AoOuvirNaCutscene`.
			if (GameClient.Instance is { } cli) cli.Falou += AoOuvirNaCutscene;
		}
	}

	/// <summary>
	/// (2026-11-30, o pedido 269) UMA LINHA DE CHAT CHEGOU COM O CHAT FORA DA TELA. Se e a frase do gesto ignorado
	/// (<see cref="Cutscene.AvisoDoGestoIgnorado"/>), a cena a guarda pra escrever na faixa de baixo (<see cref="TocarOAviso"/>):
	///   * SO O RECADO DO SERVIDOR (o canal `Sistema`): quem esta perto e escreve a mesma frase no chat nao poe letra na cutscene de
	///     ninguem;
	///   * SO ESSA FRASE, E COMO ELA CHEGA NESTA TELA: o `GameClient` traduz o recado antes de avisar os ouvintes, e a mesma funcao
	///     (`Idioma.DoServidor`) diz aqui como a frase do Core fica depois dela -- com o jogo em ingles, a inglesa;
	///   * UMA SEGUNDA CHEGADA RECOMECA O TEMPO: o servidor avisa uma vez por cena DELE, e a cena de outra forma que nasce por cima desta
	///     (a estreia seguinte, na cauda desta) devolve o aviso com esta cutscene ainda na tela. As duas cutscenes ouvem e escrevem a
	///     mesma frase no mesmo lugar: as letras se sobrepoem ate a mais velha sair com a cena dela.
	/// So guarda: a letra nasce e anda no quadro da cena -- a linha pode chegar depois dele, e uma letra nascida aqui apareceria inteira
	/// por um quadro antes de comecar a entrar.
	/// </summary>
	private void AoOuvirNaCutscene(Jandirus.Net.Protocol.Fala canal, string autor, string texto)
	{
		if (canal != Jandirus.Net.Protocol.Fala.Sistema) return;
		if (texto != Idioma.DoServidor(canal, Cutscene.AvisoDoGestoIgnorado, automatica: false)) return;
		_fraseDoAviso = texto;
		_avisoHa = 0;
	}

	/// <summary>
	/// (2026-11-30, o pedido 269) A FRASE DO GESTO IGNORADO NESTE QUADRO (do <see cref="TocarACutscene"/>, com quanto das faixas esta na
	/// tela): no primeiro depois da chegada nasce a letra -- a da frase da cena de chegada de chefe (`Tema.Legenda`, 16 px, com contorno),
	/// no retangulo da faixa de baixo ABERTA e centrada nele, SEM A TRADUCAO AUTOMATICA DO GODOT (a frase ja chega na lingua desta tela,
	/// como a das sugestoes de comando do chat: `Chat.Comandos.cs`) --; em todos, a opacidade e a do relogio da frase
	/// (<see cref="Cutscene.OpacidadeDoAviso"/>) VEZES A DA FAIXA: a frase entra e sai com ela. O RELOGIO SO ANDA COM A LETRA A VISTA (a
	/// camada das faixas acesa): o preludio do SSJ2 (`FundoDaEstreia`) e o branco de outra cena apagam toda camada de tela enquanto
	/// duram, e a frase que chega ali espera na faixa apagada.
	///
	/// SEM ENSAIO NO AQUECIMENTO DO LOBBY, E MEDIDO (2026-11-30, o robo `dcutscene`, o detalhe da regua C10f2, numa tela de 120 Hz): o
	/// quadro em que a frase chega e a letra nasce pela primeira vez no processo durou 8,9, 9,8 e 8,4 ms (as duas passadas da rodada
	/// `ab6` e a `ab7`); o passo vizinho, sem linha nenhuma, 8,3, 7,8 e 5,6 ms. NENHUM CHEGOU PERTO DOS 16,7 ms de um quadro a 60 por
	/// segundo. A MEDIDA E GROSSA -- o intervalo entre dois quadros, o mais longo de tres, uma amostra por rodada --: diz que o quadro
	/// nao estourou, e nao quanto a letra custa. Com um ato que desenhava a letra no palco do aquecimento (a rodada `ab4`) deu 10,0 ms,
	/// contra 9,3 do vizinho: nenhuma diferenca que essa medida enxergue, e o ato nao entrou. (O quadro longo daquele passo e outro: o
	/// do PRIMEIRO passo depois da foto, em que chega a primeira linha de chat -- 14,3 a 16,7 ms em seis medidas: com esta frase nas
	/// rodadas `ab2` e `ab3`, com outra linha qualquer nas `ab4`, `ab6` (duas passadas) e `ab7`. Com a frase em segundo, nao se repete.)
	/// </summary>
	private void TocarOAviso(double delta, float faixas)
	{
		if (_fraseDoAviso == null) return;
		if (_aviso == null)
		{
			_aviso = Tema.Legenda("", Tema.Texto, 16);
			_aviso.HorizontalAlignment = HorizontalAlignment.Center;
			_aviso.VerticalAlignment = VerticalAlignment.Center;
			_aviso.AutoTranslateMode = Node.AutoTranslateModeEnum.Disabled;
			_aviso.SetAnchorsPreset(Control.LayoutPreset.BottomWide);
			_aviso.OffsetTop = -Cutscene.AlturaDaFaixa;
			_faixaDeBaixo!.GetParent().AddChild(_aviso);
		}
		_aviso.Text = _fraseDoAviso;
		if (_aviso.IsVisibleInTree()) _avisoHa += delta;
		_aviso.Modulate = new Color(1, 1, 1, Cutscene.OpacidadeDoAviso(_avisoHa) * faixas);
	}

	/// <summary>
	/// O ENSAIO DA CUTSCENE (do `Ensaiar`, no palco do aquecimento): ABRE E FECHA NO MESMO GESTO, com o roteiro da ESTREIA da forma do
	/// ensaio. A cena do ensaio e a encurtada de quem assiste (ver o `Ensaiar`), que nao tem cutscene: sem isto o nascimento da cutscene
	/// (o <see cref="AbrirACutscene"/> e o plano de camera do Core) rodava pela primeira vez no quadro em que a primeira estreia do
	/// processo nasce, e o .NET o compilava ali. Medido em 2026-11-17 pela `--diagestouro --temas`: esse quadro custava 12,6 ms de mediana
	/// contra 7,9 de antes do pedido 236, e em 2 de 10 rodadas passava do teto da bancada (16,7). So o primeiro uso eram 3,8 ms -- 1,4 no
	/// plano de camera, 0,3 nas faixas e 2,1 na ida e na volta da interface --, que agora o aquecimento paga: com o ensaio o quadro
	/// custa 9,5 ms de mediana (14 rodadas, de 8,5 a 13,6), e nenhuma passou do teto. (O que fica em TODA estreia e a busca das
	/// camadas de tela pela arvore, no `TirarAInterfaceDaTela`: 1,3 a 1,5 ms num mundo de 3.300 nodes. E o quadro seguinte ao do
	/// nascimento ainda compila o `TocarACutscene`: 0,6 ms num quadro que tem folga.)
	///
	/// NADA CHEGA A SER DESENHADO: a interface que estiver na tela -- as telas do lobby, ou o painel e o chat de quem entrou no mundo antes
	/// de o aquecimento chegar aqui -- sai e volta dentro desta chamada, e a camera nao e pedida (quem a pede e o quadro da cena, que no
	/// ensaio nao roda). As faixas ficam com a cena do ensaio, de altura zero, e saem com o palco.
	///
	/// COM UMA CUTSCENE JA EM CURSO NAO HA ENSAIO: o codigo ja rodou, e nao ha mais o que pagar -- e a ida da interface desta chamada
	/// levaria junto a tela que quem joga abriu no meio da cena, que ficaria aberta e fora da tela ate ele mexer nela (a cena em curso so
	/// devolve tudo quando acaba).
	/// </summary>
	internal void EnsaiarACutscene(Cinematica estreia)
	{
		if (InterfaceForaDaTela && !EnsaioComCutsceneEmCursoDeTeste) return;
		AbrirACutscene(estreia);
		if (!EnsaioNaoFechaDeTeste) FecharACutscene();
		EnsaiosDaCutsceneDeTeste++;
	}

	/// <summary>O shader da esfera. Pedido na fila do aquecimento (`Aquecimento._Ready`), e por isso ja na memoria quando uma cena o usa.</summary>
	public const string CaminhoDoShaderDaEsfera = "res://Assets/Shaders/EsferaInvertida.gdshader";

	/// <summary>O lado do quad do ensaio, em pixels do palco: a pipeline e do shader e do jeito de desenhar, e nao do tamanho.</summary>
	private const float QuadDoEnsaioDaEsfera = 32f;

	/// <summary>O QUAD DA ESFERA, pela receita unica: a da cena (<see cref="MontarACutscene"/>) e a do ensaio do lobby (<see cref="EnsaiarAEsfera"/>).</summary>
	private static (ColorRect Quadro, ShaderMaterial Tinta) NovoQuadroDaEsfera()
	{
		var tinta = new ShaderMaterial { Shader = GD.Load<Shader>(CaminhoDoShaderDaEsfera) };
		var quadro = new ColorRect
		{
			Name = "Negativo", Color = Colors.White, Material = tinta, MouseFilter = Control.MouseFilterEnum.Ignore,
			LightMask = 0,   // na camada zero as luzes do mundo alcancam o quad, e o motor montaria uma segunda pipeline pra ele (ver `LoucuraNaTela`)
		};
		return (quadro, tinta);
	}

	/// <summary>
	/// O ENSAIO DO LOBBY (ver `Aquecimento.AtosDaEsfera`): o quad da esfera, pela receita de producao, ACESO num palco fora da tela com as
	/// duas frentes no ar -- pra a pipeline dele ser montada ALI, e nao no quadro em que a primeira esfera do processo aparece. Medido em
	/// 2026-11-17 pelo `--diagcutscene`, com o shader salgado (o driver de video nunca o tinha visto): no quadro do primeiro desenho da
	/// esfera o motor montava uma pipeline 2D, e ele durava 24,9 ms contra 8 dos vizinhos. (O material ja nascia segundos antes, no
	/// `MontarACutscene`, e a compilacao do shader nao caia ali; a pipeline so e montada no primeiro DESENHO.) O arquivo do shader vai na
	/// fila do aquecimento: sem isso era lido do disco no quadro em que a primeira estreia lendaria nasce. SEM GEMEA ILUMINADA: o quad nao
	/// recebe luz nenhuma (a `LightMask` zero da receita), e so existe a pipeline do item sem luz. O quad sai com o palco do aquecimento.
	/// </summary>
	public static void EnsaiarAEsfera(Node2D pai, Vector2 onde)
	{
		(ColorRect quadro, ShaderMaterial tinta) = NovoQuadroDaEsfera();
		quadro.Name = "EsferaDoEnsaio";
		quadro.Size = new Vector2(QuadDoEnsaioDaEsfera, QuadDoEnsaioDaEsfera);
		quadro.Position = onde - quadro.Size * 0.5f;
		tinta.SetShaderParameter("tamanho", quadro.Size);
		tinta.SetShaderParameter("centro", quadro.Size * 0.5f);
		tinta.SetShaderParameter("raio_de_fora", QuadDoEnsaioDaEsfera * 0.45f);
		tinta.SetShaderParameter("raio_de_dentro", QuadDoEnsaioDaEsfera * 0.2f);
		pai.AddChild(quadro);
	}

	/// <summary>
	/// TIRA DA TELA A INTERFACE QUE ESTA NELA, e a poe na lista do que volta -- o dono, vendo na primeira foto o painel de vida/ki cortado
	/// pela faixa de cima: *"Esconder o painel"*; e, vendo a segunda rodada, com o chat por cima da faixa de baixo: *"Esconda toda a UI do
	/// jogo"*. As DE FUNDO saem sempre (<see cref="EhDeFundo"/>); as TELAS, so as que estao mostrando alguma coisa agora
	/// (<see cref="MostraAlgo"/>) -- a pausa, a tela de carregamento, o QTE do embate e as outras telas FECHADAS ficam onde estao, e
	/// aparecem quando abrirem. O porque do deslocamento, e nao do `Visible`, esta no cabecalho do arquivo.
	///
	/// A CAMADA QUE JA SAIU NAO ENTRA DE NOVO: na segunda de duas estreias que se cruzam, o lugar dela e o que a primeira guardou.
	///
	/// E A VIGIA RODA JA AQUI: quem esta digitando quando a cena nasce nao ve o campo dele piscar (<see cref="VigiarAInterface"/>).
	/// </summary>
	private void TirarAInterfaceDaTela()
	{
		foreach (Node n in GetTree().Root.FindChildren("*", nameof(CanvasLayer), true, false))
		{
			if (n is not CanvasLayer c || !EhDeInterface(c) || _interfaceFora.Exists(t => t.Camada == c)) continue;
			bool deFundo = EhDeFundo(c);
			if (!deFundo && !TelaFechadaSaiDaTelaDeTeste && !MostraAlgo(c)) continue;
			_interfaceFora.Add(new Tirada(c, c.Offset, deFundo, Retrato(c)));
			c.Offset += ForaDaTela;
		}
		VigiarAInterface(GetViewport().GuiGetFocusOwner());
	}

	/// <summary>
	/// ESTA CAMADA DE TELA E DE INTERFACE? Toda camada e, menos as que desenham o MUNDO -- os filtros de tela da camada zero (a nevoa de
	/// altitude, a gota, a loucura, a esfera), o veu do clima, o filtro do tempo parado e as camadas de uma cena de transformacao (o
	/// clarao e as faixas, desta cena ou da de outro corpo) -- e os dois JOGOS DE LETRA COM PRAZO, que sao jogo e nao interface: o QTE DO
	/// EMBATE (o embate nao para porque uma estreia nasceu -- a que nasce da raiva chega do servidor sem ninguem pedir) e o ANEL DO TREINO
	/// FOCADO (o servidor conta cada letra perdida: bonus e vigor a menos).
	/// </summary>
	internal static bool EhDeInterface(CanvasLayer c)
	{
		if (c.Layer <= 0 || c.GetParent() is ClimaNaTela or FiltroDoTempoParado) return false;
		if (c is ClashQte) return false;
		if (c is TelaDoTreinoFocado) return false;
		for (Node? p = c.GetParent(); p != null; p = p.GetParent())
			if (p is Transformacao) return false;
		return true;
	}

	/// <summary>
	/// ESTA CAMADA E DE FUNDO? A interface que esta sempre na tela -- o painel e a faixa do radio (camada 1), o chat (2): tudo o que mora
	/// na camada das faixas ou abaixo dela. Sai a cena inteira, mostre o que mostrar: a faixa do radio que acende no meio da cena, ou um
	/// pedaco do painel que aparece e some, nao a traz de volta.
	/// </summary>
	internal static bool EhDeFundo(CanvasLayer c) => c.Layer <= CamadaDasFaixas;

	/// <summary>
	/// ESTA CAMADA ESTA MOSTRANDO ALGUMA COISA AGORA? Acesa, e com algum filho direto aceso. E o que separa a tela ABERTA da fechada: as
	/// telas deste jogo sao camadas que ficam acesas a vida inteira e abrem acendendo um filho (o `_raiz`, o `_painel`, a dica do [E]).
	/// </summary>
	internal static bool MostraAlgo(CanvasLayer c) => c.Visible && c.GetChildren().Any(f => f is CanvasItem { Visible: true });

	/// <summary>
	/// O RETRATO DE COMO O DONO DEIXOU UMA TELA: quais filhos diretos estao acesos -- e, no menu P, se ele esta aberto (e a unica tela
	/// que abre e fecha pelo `Visible` da propria camada, que o preludio do SSJ2 e o branco das divinas tambem escrevem; o `Aberto` so o
	/// menu escreve). Retrato diferente do do nascimento = o dono mexeu na tela.
	/// </summary>
	private static int Retrato(CanvasLayer c)
	{
		var r = new HashCode();
		r.Add(c is MenuJogo && MenuJogo.Aberto);
		foreach (Node f in c.GetChildren())
			if (f is CanvasItem i)
			{
				r.Add(i.GetInstanceId());
				r.Add(i.Visible);
			}
		return r.ToHashCode();
	}

	/// <summary>
	/// A VIGIA DA INTERFACE QUE ESTA FORA DA TELA (a cada quadro de uma cena que a segura, e uma vez no nascimento). <paramref name="foco"/>
	/// e quem tem o teclado agora (`Viewport.GuiGetFocusOwner`):
	///   * a camada que MORREU sai da lista (a cena de chegada de um chefe acaba e se libera no meio da cutscene);
	///   * QUEM DIGITA VE O QUE DIGITA. O deslocamento nao tira o teclado de ninguem, e sem isto a frase iria as cegas -- e o ENTER a
	///     mandaria. O CHAT (de fundo) fica no lugar enquanto o campo dele tem o teclado e sai quando ele o larga: ENTER abre a linha no
	///     meio da cena, e quem ja escrevia quando ela nasceu nem ve o chat sair. A TELA com o teclado num campo de texto dela (a caixa de
	///     texto do menu do E, a busca do menu P) volta a ser do dono DE VEZ, como a tela em que ele mexe: se saisse de novo quando o
	///     campo larga o teclado, o clique no botao "Gravar" da propria caixa -- que leva o foco -- a tiraria de baixo do mouse;
	///   * A TELA EM QUE O DONO MEXEU VOLTA A SER DELE: saiu aberta, e quem joga a fechou (ou abriu outra parte dela) -- o lugar dela
	///     volta, e dali em diante ela aparece e some como sempre. Sem isto a tela reaberta ficaria aberta e fora da tela.
	/// </summary>
	private static void VigiarAInterface(Control? foco)
	{
		Control? campo = (foco is LineEdit or TextEdit) && !DigitaAsCegasDeTeste ? foco : null;
		for (int i = _interfaceFora.Count - 1; i >= 0; i--)
		{
			Tirada t = _interfaceFora[i];
			if (!IsInstanceValid(t.Camada))
			{
				_interfaceFora.RemoveAt(i);
				continue;
			}
			bool comOTeclado = campo != null && t.Camada.IsAncestorOf(campo);
			if (t.DeFundo)
			{
				Vector2 onde = comOTeclado ? t.Lugar : t.Lugar + ForaDaTela;
				if (t.Camada.Offset != onde) t.Camada.Offset = onde;
				continue;
			}
			if (!comOTeclado && (TelaFechadaSaiDaTelaDeTeste || Retrato(t.Camada) == t.Retrato)) continue;
			t.Camada.Offset = t.Lugar;
			_interfaceFora.RemoveAt(i);
		}
	}

	/// <summary>O BEAT ARMA A ESFERA (do `Disparar`): os ciclos saem do instante do beat, da virada e do fim da cena. Um segundo beat com a bandeira nao faz nada.</summary>
	private void ArmarAEsfera(Beat b)
	{
		if (!b.Faz.HasFlag(Efeito.EsferaInvertida) || _ciclosDaEsfera.Length > 0) return;
		_ciclosDaEsfera = EsferaInvertida.Ciclos(b.Em, _cena.SegundosAteAVirada, _cena.Segundos);
	}

	/// <summary>
	/// O QUADRO (do `_Process`, depois dos beats: o beat que arma a esfera a desenha no proprio quadro): a esfera pra toda tela, a vigia da
	/// interface pra cena que a segura fora da tela, e as faixas e o enquadre pra tela que tem a cutscene.
	/// (2026-11-30, o pedido 269) E a frase do gesto ignorado, pra cena a que ela chegou (<see cref="TocarOAviso"/>): depois das faixas,
	/// com o quanto delas esta na tela.
	/// </summary>
	private void TocarACutscene(double delta)
	{
		TocarAEsfera();
		if (_semInterface) VigiarAInterface(GetViewport().GuiGetFocusOwner());
		if (!_cutscene) return;

		float a = Cutscene.Faixas(_t, _cena.PreludioNaFrente, _cena.Segundos);
		if (_faixaDeCima != null && _faixaDeBaixo != null)
		{
			_faixaDeCima.OffsetBottom = Cutscene.AlturaDaFaixa * a;
			_faixaDeBaixo.OffsetTop = -Cutscene.AlturaDaFaixa * a;
		}
		TocarOAviso(delta, a);

		if (Mundo() is not { } mundo) return;
		if (Cutscene.PlanoEm(_planos, _t) is not { } plano)
		{
			mundo.SoltarACameraDaCena(this);   // antes do primeiro plano (o preludio do SSJ2) a camera e do jogador
			return;
		}
		int zoom = Cutscene.Zoom(plano.Enquadre, Boot.Config.Zoom, Settings.ZoomMin);
		(float x, float y) = Cutscene.Deslocamento(plano, _t);
		// NA GRADE DA TELA: um pixel de tela vale 1/zoom px do mundo, e deslocamento fora dela faz o cenario rolar em passos quebrados -- o
		// mesmo tremor que a grade de desenho do `World` existe pra tirar.
		mundo.EnquadrarACena(this, zoom, new Vector2(MathF.Round(x * zoom) / zoom, MathF.Round(y * zoom) / zoom));
	}

	/// <summary>
	/// A ESFERA NESTE QUADRO: as duas frentes pelo relogio da cena, e o centro e os raios levados do mundo pra tela -- um tile vale
	/// `TileSize` vezes a escala da camera. O CENTRO E O BONECO, e nao o chao: quem vira voando tem o corpo no chao e o desenho la em
	/// cima (`SubirComOVoo` levanta o node `Visual`), e a esfera nasce de onde o personagem ESTA NA TELA; corpo sem boneco (o de bancada)
	/// fica com a propria origem. Fora de um ciclo o quad fica apagado: um quad que le a tela copia o quadro inteiro enquanto esta a
	/// vista (ver `GotaNaTela`).
	/// </summary>
	private void TocarAEsfera()
	{
		if (_camadaDaEsfera == null || _quadroDaEsfera == null || _matDaEsfera == null) return;
		EsferaInvertida.Frentes f = EsferaInvertida.Em(_ciclosDaEsfera, _t);
		bool acesa = f.Acesa && (_souEu || !EsferaSoDeQuemViraDeTeste);
		_camadaDaEsfera.Visible = acesa;
		if (!acesa) return;

		float escala = _alvo.GetCanvasTransform().Scale.X;
		float raio = EsferaInvertida.RaioEmTiles * ZoneCollision.TileSize * escala;
		_matDaEsfera.SetShaderParameter("tamanho", _quadroDaEsfera.Size);
		_matDaEsfera.SetShaderParameter("centro", (_alvo.GetNodeOrNull<Node2D>("Visual") ?? _alvo).GetGlobalTransformWithCanvas().Origin);
		_matDaEsfera.SetShaderParameter("raio_de_fora", f.DeFora * raio);
		_matDaEsfera.SetShaderParameter("raio_de_dentro", f.DeDentro * raio);
		_matDaEsfera.SetShaderParameter("aro", EsferaInvertida.AroEmTiles * ZoneCollision.TileSize * escala);
	}

	/// <summary>
	/// A SAIDA (do `Soltar`, em todo caminho): a camera volta pro jogador e a interface volta pra tela -- uma cena interrompida nao pode
	/// deixar a tela presa num enquadre, nem sem painel. As duas camadas da cena nao precisam de gesto: sao filhas dela e saem da arvore
	/// com ela, antes do proximo desenho. Idempotente.
	/// </summary>
	private void FecharACutscene()
	{
		if (_cutscene && !CutsceneNaoDevolveDeTeste) Mundo()?.SoltarACameraDaCena(this);
		_cutscene = false;
		if (!_semInterface) return;
		_semInterface = false;
		// (2026-11-30, o pedido 269) QUEM DEVOLVE O CHAT DEIXA DE OUVI-LO, em todo caminho de saida como o resto desta devolucao: o
		// ouvinte que ficasse seguraria a cena morta na memoria ate o jogo fechar -- uma por estreia.
		if (GameClient.Instance is { } cli) cli.Falou -= AoOuvirNaCutscene;
		if (--_cenasSemInterface > 0) return;   // outra cutscene de quem joga ainda dura: quem devolve a interface e a ultima a sair
		// (a camada que morreu no MESMO quadro da cena -- a troca de zona derruba as duas juntas -- ainda esta na lista: a vigia nao a viu)
		foreach (Tirada t in _interfaceFora)
			if (VoltaSemConferirDeTeste || IsInstanceValid(t.Camada)) t.Camada.Offset = t.Lugar;
		_interfaceFora.Clear();
	}

	// ---- as portas da bancada (`--diagcutscene`) ----

	/// <summary>Esta cena abriu a cutscene nesta tela? Pra bancada.</summary>
	public bool CutsceneDeTeste => _cutscene;

	/// <summary>Os planos de camera desta cena (vazio sem cutscene). Pra bancada.</summary>
	public Cutscene.Plano[] PlanosDeTeste => _planos;

	/// <summary>As faixas: estao a vista (a camada acesa e alguma altura), e quanto cada uma mede agora (px da tela de 720). Pra bancada.</summary>
	public (bool NaTela, float DeCima, float DeBaixo) FaixasDeTeste =>
		_faixas != null && _faixaDeCima != null && _faixaDeBaixo != null && IsInstanceValid(_faixas)
			? (_faixas.Visible && _faixaDeCima.OffsetBottom > 0f, _faixaDeCima.OffsetBottom, -_faixaDeBaixo.OffsetTop)
			: (false, 0f, 0f);

	/// <summary>O numero da camada de tela das faixas e o da esfera desta cena (-1: a cena nao tem). Pra bancada.</summary>
	public (int CamadaDasFaixas, int CamadaDaEsfera) PilhaDaCutsceneDeTeste => (_faixas?.Layer ?? -1, _camadaDaEsfera?.Layer ?? -1);

	/// <summary>
	/// (2026-11-30, o pedido 269) A frase do gesto ignorado nesta cena: esta a vista (a letra na arvore, com a camada das faixas acesa, e
	/// alguma opacidade), o texto, o retangulo dela na tela, a opacidade, e se a letra esta fora da traducao automatica do Godot. Sem
	/// frase (nenhuma chegou, ou a cena nao tem cutscene), tudo vazio. Pra bancada.
	/// </summary>
	public (bool NaTela, string Texto, Rect2 Onde, float Opacidade, bool JaTraduzida) AvisoDeTeste =>
		_aviso != null && IsInstanceValid(_aviso)
			? (_aviso.IsVisibleInTree() && _aviso.Modulate.A > 0f, _aviso.Text, _aviso.GetGlobalRect(), _aviso.Modulate.A,
			   _aviso.AutoTranslateMode == Node.AutoTranslateModeEnum.Disabled)
			: (false, "", default, 0f, false);

	/// <summary>(2026-11-30, o pedido 269) Quantas letras a raiz das faixas desta cena tem: a da frase e UMA so, chegue ela quantas vezes chegar. Pra bancada.</summary>
	public int LetrasNaFaixaDeTeste =>
		_faixaDeBaixo != null && IsInstanceValid(_faixaDeBaixo) ? _faixaDeBaixo.GetParent().GetChildren().OfType<Label>().Count() : 0;

	/// <summary>A esfera: o quad esta a vista, e o que o shader recebeu (o centro, as duas frentes e o aro, em px do quad). Pra bancada.</summary>
	public (bool NaTela, Vector2 Centro, float DeFora, float DeDentro, float Aro) EsferaDeTeste =>
		_camadaDaEsfera != null && _matDaEsfera != null && IsInstanceValid(_camadaDaEsfera) && _camadaDaEsfera.Visible
			? (true, _matDaEsfera.GetShaderParameter("centro").AsVector2(), _matDaEsfera.GetShaderParameter("raio_de_fora").AsSingle(),
			   _matDaEsfera.GetShaderParameter("raio_de_dentro").AsSingle(), _matDaEsfera.GetShaderParameter("aro").AsSingle())
			: (false, Vector2.Zero, 0f, 0f, 0f);

	/// <summary>Os ciclos da esfera desta cena (vazio antes do beat que a arma, e em cena sem ela). Pra bancada.</summary>
	public EsferaInvertida.Ciclo[] CiclosDaEsferaDeTeste => _ciclosDaEsfera;
}
