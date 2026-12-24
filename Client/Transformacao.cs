using Godot;
using Jandirus.Core.Forms;
using Jandirus.Core.World;
using Jandirus.Net;

namespace Jandirus.Client;

/// <summary>
/// A CINEMATICA DE UMA FORMA -- o tocador do roteiro que mora em <see cref="Cinematicas"/>.
///
/// ============================ ELE TOCA AS DUAS VERSOES, E NAO SO A ESTREIA ============================
/// Este arquivo dizia "a cinematica da PRIMEIRA VEZ" porque so havia duas situacoes: cena cheia ou
/// nada. Hoje sao tres degraus (ver <see cref="DegrauDeCena"/>) e o do meio -- a cena ENCURTADA, que
/// roda toda vez ate a maestria da forma passar dos 50% -- e a que o jogador vai ver na maioria das
/// vezes. Ela chega aqui pelo mesmo <see cref="Rodar"/>, com o mesmo tipo: quem a encurta e o Core, e
/// o tocador nao precisa saber qual das duas esta na mao.
///
/// Isso e o que permitiu a mudanca inteira sem tocar em uma linha deste arquivo.
/// ==================================================================================================
///
/// ============================ UM TOCADOR, NAO NOVE CENAS ============================
/// No BYOND cada cena e um `proc` proprio com os `sleep()` no meio dos efeitos
/// (`SSJCinematic.dm`, `SSJ2Cinematic.dm`, `SSJ3Cinematic.dm`...). Aqui a cena e uma lista de
/// <see cref="Beat"/> com o segundo de cada um, e esta classe so a executa. Forma nova = lista
/// nova; ninguem escreve outro tocador.
/// =============================================================================
///
/// ============================ O CABELO E A AURA SO NO BEAT `Assumir` ============================
/// Isto e o que separa uma cinematica de um efeito por cima. No DM o cabelo PISCA entre o normal e
/// o dourado durante a cena e so fica dourado no fim; se a forma fosse aplicada no comeco, o
/// personagem ja estaria transformado assistindo a propria transformacao.
///
/// Por isso o <see cref="World.AoMudarForma"/> ENTREGA a aplicacao pra ca quando ha cena: quem
/// pinta o cabelo e acende a aura e o beat, nao o pacote.
/// =========================================================================================
/// </summary>
public partial class Transformacao : Node2D
{
	// --- o que a cena precisa saber ---
	private Node2D _alvo = null!;
	private Cinematica _cena = null!;

	/// <summary>
	/// O **SEGUNDO** CORPO EM QUADRO -- e ele so existe na cena da fusao.
	///
	/// ============================ POR QUE UM CAMPO, E NAO UMA SEGUNDA CENA ============================
	/// A saida obvia era rodar duas `Transformacao`, uma em cada corpo. Ela nao serve, e nao por
	/// elegancia: **os efeitos de chao sao por CENA e nao por corpo**. Duas cenas dariam duas
	/// crateras, dois clarões de tela no mesmo quadro (que e o estrobo que o `Efeito.ClaraoDeTela`
	/// proibe em texto), dois campos de pedra a se somarem e dois tremores empilhados -- e nada disso
	/// e conserto, e dois roteiros iguais tocando juntos.
	///
	/// **A cena e uma so; o que ela tem e um segundo corpo.** E a UNICA coisa que este campo governa e
	/// **onde a luz da fusao fica** (<see cref="Efeito.LuzDaFusao"/>): ela e UMA so e mora no ponto
	/// medio dos dois -- ver <see cref="PontoMedioDaLuz"/>. Tudo o mais (tremor, anel, pedra, cratera,
	/// branco) continua acontecendo uma vez, no <see cref="_alvo"/>, que e onde a fusao vai nascer.
	///
	/// ============================ ELE PODE SUMIR NO MEIO, E ISSO E O NORMAL ============================
	/// Na virada o servidor manda o passageiro pro selo e o corpo dele **deixa a zona** -- ou seja este
	/// node fica invalido POR CONSTRUCAO, no caminho bom, e nao so no de erro. Todo leitor pergunta
	/// `IsInstanceValid` antes; o ponto medio passa a ser o corpo do dono sozinho, que e onde a fusao
	/// acabou de nascer.
	///
	/// NULO EM 39 DAS 40 CENAS, e o padrao de `Rodar` e nulo justamente pra que ninguem precise pensar
	/// nele pra escrever uma cena de transformacao.
	/// ============================================================================================
	/// </summary>
	private Node2D? _alvoIrmao;

	/// <summary>
	/// QUE FORMA ESTA CENA ESTA CONTANDO -- e **nulo quando ela nao conta forma nenhuma**.
	///
	/// ============================ O NULO E A FURIA, E ELE E UM ESTADO E NAO UM ERRO ============================
	/// Ate aqui toda cena deste tocador era a estreia de uma forma, e o campo era `null!` -- a promessa
	/// de que nunca faltaria. A <see cref="Jandirus.Core.Forms.Cinematicas.Furia"/> quebra a promessa
	/// de proposito: ela e o `AngerCinematic()` do DM (`Murder.dm:136`), que nao veste cabelo, nao
	/// acende aura de forma e nao termina com ninguem transformado.
	///
	/// Os onze usos deste campo passaram a perguntar, e cada um responde o que o DM responde:
	///
	///   * a CHAMA da cena (`ChamaDoDegrau`) -- sem forma ela e a do proprio corpo (a folha base na cor do ki
	///     dele). Era o vermelho da raiva (`Murder.dm:146-150`) ate o dono tira-lo, em 2026-10-11, e hoje
	///     nenhuma cena sem forma a acende -- ver `Cinematicas.Furia`;
	///   * a CRATERA (`Catalogo.NasceDaRaiva`) -- ja aceitava nulo, e devolve a cratera PEQUENA, que e
	///     o `createCrater(loc,2)` da furia contra o `(loc,3)` do SSJ1;
	///   * `Assumir`, `VesteDegrau`, `PiscaCabelo`, `Raios` e `BanhoDeCor` -- **nao existem na cena da
	///     furia**, e mesmo assim cada um foi fechado: um beat escrito por engano num roteiro futuro
	///     nao pode despir o personagem.
	///
	/// A ALTERNATIVA ERA PASSAR A `base` DO CATALOGO no lugar do nulo, e ela e pior de um jeito calado:
	/// `Assumir` com a base VESTE a base -- ou seja, a cena de furia de um Super Saiyajin o devolveria
	/// ao normal. Nulo obriga a pergunta; a base a esconde.
	/// ======================================================================================================
	/// </summary>
	private FormaDef? _forma;

	/// <summary>
	/// COMO CHAMAR ESTA CENA NUM AVISO DE LOG. `_cena.Forma` e o id quando ha forma; sem forma ele e
	/// vazio, e ai o nome e "furia" -- o unico caso que existe hoje. Serve so pra prosa de diagnostico.
	/// </summary>
	// (2026-12-16, o pedido 403) Uma evolucao de corpo sem FormaDef, com tema de transformacao.
	private bool DemonEvoluindo => ReferenceEquals(_cena, Cinematicas.EvolucaoDoDemon);
	private string NomeDaCena() => DemonEvoluindo ? "evolucao do Demon" : _cena.Forma.Length > 0 ? _cena.Forma : "furia";

	// ============================ DUAS CORES, E ANTES ERA UMA SO ============================
	// Era um `_cor` unico, tirado da `FormaDef.Aura`, e ele pintava a chama, o contorno do sprite,
	// os raiozinhos e os feixes de chao. Enquanto foi um campo so, todo pedido de ajuste de cor
	// atravessava o efeito errado -- e o defeito aparecia na cinematica, longe de onde eu tinha
	// mexido. Quem decide agora e o Core (`Catalogo.CorDoContorno` / `CorDosRaios`), pelas mesmas
	// funcoes que o `World` usa fora da cena: uma forma nao pode estrear numa paleta e ficar noutra.
	//
	// ERAM TRES. As duas do CONTORNO sairam quando o `Vestir` passou a servir tambem aos degraus
	// intermediarios: elas guardavam a cor da forma ALVO, e um degrau precisa da cor DELE. Guardar
	// a da forma alvo e perguntar a do degrau seria ter as duas respostas para a mesma pergunta --
	// entao o `Vestir` pergunta ao Core as duas, uma vez por degrau (sao 3 numa cena de 35 s).
	// =====================================================================================
	private Color _corAura;
	private Color _corRaios;
	private bool _souEu;

	/// <summary>O nome de quem esta virando -- so pra linha do chat de quem assiste. Ver `Rodar`.</summary>
	private string _nome = "";

	private double _t;
	private int _proximo;
	private bool _piscando, _soltou;

	/// <summary>
	/// O PISCAR DE CABELO ESTA LIGADO -- e ele e um ESTADO, do beat que o arma ate o `Assumir`.
	///
	/// ============================ POR QUE UM ESTADO, E NAO MAIS BEATS ============================
	/// O dono: *"a do ssj1 o cabelo base e do ssj ficam trocando (oq e legal) mas e so no inicio da
	/// cinematica, teria q durar a cinematica toda, e na transformaçao acelerada (maestria menor q 50%)
	/// tb"*. Era um pulso por beat, e a cena do SSJ1 gastava quatro beats no primeiro segundo e meio de
	/// vinte e um.
	///
	/// A justificativa longa mora no `Efeito.PiscaCabelo` (Core), que e onde a decisao pertence. Aqui
	/// so o mecanismo: o beat liga, o `_Process` conta, o `Assumir` desliga.
	/// =======================================================================================
	/// </summary>
	private bool _piscaLigada;

	/// <summary>Em que instante da cena o cabelo troca de lado. Sorteado a cada troca -- o `rand(3,10)`.</summary>
	private double _proximaPiscada;

	/// <summary>
	/// O QUE O CORPO ESTAVA VESTINDO ANTES DE O PISCAR COMECAR -- pra ele ter pra onde VOLTAR.
	///
	/// Nulo e um valor legitimo aqui ("nenhuma forma", que e a base), e por isso ele nao serve de
	/// sentinela; quem responde "esta piscando?" e o <see cref="_piscaLigada"/>.
	///
	/// ============================ ELE EXISTE POR CAUSA DA CENA INTERROMPIDA ============================
	/// Com o piscar durando um segundo e meio, uma cena morta no meio dele quase nunca pegava o lado
	/// errado. Durando vinte, pega metade das vezes -- e o resultado seria o jogador andando por ai com
	/// o cabelo de uma forma que ele NAO assumiu, ate o proximo pacote de aparencia. E a mesma familia
	/// do "relog careca" que este projeto ja pagou: buff visual que sobrevive a quem o acendeu.
	/// ============================================================================================
	/// </summary>
	private FormaDef? _vestido;

	// --- os nodes da cena ---
	//
	// A ONDA DE CHOQUE SAIU. Era um `ColorRect` de 320x320 com o shader de transformacao desenhado
	// por cima do corpo: uma espiral escura que se abre, e num corpo de 32 px ela nao le como
	// "onda saindo do chao" -- le como o personagem sumindo atras de um borrao. Ver
	// `Efeito.Onda` no Core.
	//
	// ============================ A CHAMA DA CENA E A AURA DA PROPRIA FORMA ============================
	// O dono: *"vamos trocar das cinematicas o Aurabigcombined pela propria aura da transformaçao q vc
	// ta virando, entao se eu for virar ssj pela primeira eu vou usar a o proprio icone da carga dele
	// na cinematica"*.
	//
	// Isto era um `AnimatedSprite2D` cru carregando a `Aurabigcombined.tres` -- um clarao de 32x64 com
	// arte propria, que este node nao tingia ("ESTA NAO SE PINTA"). Virou um <see cref="SpriteDeAura"/>,
	// e nao um sprite parecido, porque a folha da forma traz DOIS problemas que aquela classe ja
	// resolveu e que uma copia teria que resolver de novo:
	//
	//   * a ANCORA sai da altura do quadro (`SpriteDeAura.AncoraPara`) -- a `colorablebigaura` e 96x96
	//     contra os 32x64 da antiga, e um offset cravado poria a chama meio corpo fora do lugar;
	//   * a `AuraSSjBig` da escada Saiyajin JA VEM DOURADA e nao se tinge (`SpriteDeAura.SemTinta` ->
	//     uniform `tingir`); mandar cor pra ela pelo caminho normal escurece o dourado.
	//
	// E O TERCEIRO DESENHO DA MESMA ARTE, dito com todas as letras: o node `Aura` e a `CargaVisual` sao
	// os outros dois. Ele nao briga com eles porque nao e do CORPO -- nasce e morre com a cena, tem
	// pivo proprio (cresce) e forca propria (aparece e some). Quem manda no corpo continua sendo um so.
	// ==============================================================================================
	private SpriteDeAura _auraGrande = null!;

	/// <summary>A chama desta cena. Pra bancada -- ela NAO e a do node `Aura` nem a da `CargaVisual`.</summary>
	public SpriteDeAura ChamaDaCenaDeTeste => _auraGrande;

	/// <summary>
	/// (v0.3.0, adendo 13) A CHAMA DIVINA DA CENA -- a do SSG, do Blue e do Rose, que deixaram de ter folha: a cena deles acende
	/// a `ChamaDeAura` (shader), no mesmo pivo e com a mesma forca da `_auraGrande`, e o sprite fica mudo. Irma de baixo, como
	/// no corpo.
	/// </summary>
	private ChamaDeAura _chamaGrande = null!;

	/// <summary>A chama divina desta cena. Pra bancada.</summary>
	public ChamaDeAura ChamaDivinaDaCenaDeTeste => _chamaGrande;

	/// <summary>
	/// COM QUE CARA A CHAMA DA CENA ESTA AGORA -- a cor e a densidade do degrau que o corpo veste
	/// neste instante.
	///
	/// GUARDADO PORQUE A FORCA E TAMBEM O ALFA: o `Aura.gdshader` termina em `c.a * forca`, entao o
	/// aparecer/sumir da cena multiplica esta densidade quadro a quadro (ver `_Process`). Sem o valor
	/// de repouso guardado, a cena teria que reconstrui-lo da forma toda vez -- e "reconstruir pra
	/// desfazer" e exatamente o erro que os buffs deste projeto ja pagaram.
	/// </summary>
	private (Color Cor, float Forca) _chamaDaCena;

	/// <summary>
	/// A CHAMA DA CENA VESTE O MESMO DEGRAU QUE O CORPO -- folha, cor e densidade.
	///
	/// ============================ ELA TEM QUE SEGUIR O DEGRAU, E NAO A FORMA ALVO ============================
	/// A cena do SSJ3 veste tres degraus antes do dela (`Efeito.VesteDegrau`: base, SSJ1, SSJ2). Presa
	/// na forma ALVO, a chama mostraria a aura do SSJ3 durante os dois minutos em que o corpo ainda e
	/// SSJ1 -- e "a cena mostra um personagem que nao e o que esta na tela" e a familia de defeito que
	/// o <see cref="Vestir"/> existe pra fechar. Por isso quem chama isto e o proprio `Vestir`.
	///
	/// A FOLHA SAI DO CORE (`Catalogo.Folha`, derivada da LINHA da forma) e a cor/densidade da
	/// <see cref="Aura.CorDaChamaDe"/> -- as mesmas duas contas que o corpo usa. Uma chama da cena que
	/// calculasse a propria cor sairia de um tom no meio da cinematica e de outro no fim dela.
	/// ====================================================================================================
	/// </summary>
	private void ChamaDoDegrau(FormaDef? d)
	{
		// ============================ A CENA SEM FORMA NAO TEM CHAMA PROPRIA ============================
		// AQUI MORAVA A UNICA EXCECAO a regra "a chama e a aura da forma": um `if (d == null)` que vestia a
		// folha base tingida do `#ff2a2a` de `Murder.dm:146-150` -- a aura de raiva do `AngerCinematic()`. O
		// dono a tirou em 2026-10-11 (*"a raiva extrema n deveria colocar uma aura vermelha aqui, sem
		// necessidade, apenas a aura normal por conta do ki acima de 100%"*), e a furia perdeu o beat que a
		// acendia (`Cinematicas.Furia`, onde a divergencia do DM esta declarada).
		//
		// Sem o `if`, o nulo cai no caminho de todo mundo, e as tres contas de baixo ja sabiam responder por
		// ele: `Catalogo.Folha(null)` e a folha base, `Aura.CorDaChamaDe(null, ...)` e a chama PESSOAL do
		// corpo e `Aura.ForcaDaChamaDe(null)` e 1. Ou seja: se um roteiro sem forma voltar a escrever o beat
		// `Efeito.AuraGrande`, o que acende e a aura normal de quem esta na cena -- e nao uma cor inventada.
		// ====================================================================================================

		// A FOLHA ANTES DA COR, a mesma ordem do resto do jogo: trocar a folha REMONTA o sprite (a
		// ancora depende da altura do quadro), e remontar repinta com o que estiver guardado.
		//
		// ============================ E A CENA DIZ EXPLICITAMENTE O QUE VESTE QUANDO NAO HA FOLHA ============================
		// Este e o TERCEIRO desenhista da chama, e o unico dos tres que nao pode ficar mudo. Os outros
		// dois (`Aura` e `CargaVisual`) desenham a aura PERSISTENTE, e em Ultra Instinto ela e a nuvem --
		// entao calar os dois e o conserto. Aqui e outra coisa: e a coluna de luz do beat
		// `Efeito.AuraGrande`, que a propria cena NARRA (*"uma coluna de luz azul-prateada engole
		// tudo"*, `Cinematicas.UiSign`). Deixar o nulo passar apagaria um beat escrito.
		//
		// E a nuvem NAO cobre esse buraco: ela so acende no `Assumir`, 22 s depois -- o beat da coluna
		// cai aos 12 s, com o corpo ainda vestindo o degrau anterior.
		//
		// A ESCOLHA E ESCRITA, e nao herdada de um `_ =>`: era exatamente um fallback calado
		// (`FolhaDeAura.Base` por omissao) que punha a chama de todo mundo por cima do Ultra Instinto, e
		// que esta tarefa deletou. Aqui a folha de todo mundo e o que se QUER -- tingida com a cor da
		// forma, que na linha do Ultra Instinto e o azul-prateado que a narracao promete.
		// ==============================================================================================================
		var f = Jandirus.Core.Forms.Catalogo.Folha(d);
		// (v0.3.0, adendo 13) AS TRES DIVINAS SAO DA CHAMA POR SHADER, e na cena tambem: a do SSG, do Blue e do Rose acende a
		// `ChamaDeAura` deles e o sprite fica mudo com o simbolo sem folha. A `Base` por omissao continua sendo so de quem nao
		// tem desenho nenhum -- o Ultra Instinto, a coluna de luz narrada.
		_chamaGrande.DefinirFolha(f);
		_auraGrande.DefinirFolha(SpriteDeAura.CaminhoDa(f) is null && !ChamaDeAura.Desenha(f)
									 ? Jandirus.Core.Forms.FolhaDeAura.Base : f);
		// (2026-10-19) A CENA COM COR PROPRIA (o descontrole do Mutante, `Cinematica.CorPropria`) acende a chama nela, e nao na da forma:
		// e o `fd_red_aura_icon()` do DM, a aura grande tingida de vermelho (`IcerTransform.dm:172-176`). A folha continua a da forma.
		string corPropria = CorPropriaDe(_cena);
		// (2026-11-14, o pedido 233) A CHAMA PESSOAL NAO ESTOURA NA CENA. A forca da chama grande passa de 1 de proposito -- o
		// `Aura.gdshader` multiplica a COR por ela, e e o branco-quente da cena. Numa cor do JOGADOR, que agora e viva, multiplicar nao
		// clareia: DESVIA O TOM (o canal do meio estoura antes do mais fraco -- um verde vivo saia ciano na cinematica do Mistico, visto na
		// foto da bancada). A cor de forma continua estourando como sempre; a do jogador entra com o teto que deixa o produto do
		// `_Process` (forca x 0,8) em 1: a chama inteira, na cor dele. O branco sorteado nao muda (branco vezes qualquer coisa e branco).
		bool daCorDoJogador = corPropria.Length == 0 && Jandirus.Core.Forms.Catalogo.ChamaDoJogador(d);
		_chamaDaCena = (corPropria.Length > 0 ? new Color(corPropria) : Aura.CorDaChamaDe(d, CorPessoalDoAlvo),
						daCorDoJogador ? Mathf.Min(Aura.ForcaDaChamaDe(d), TetoDaChamaPessoalNaCena) : Aura.ForcaDaChamaDe(d));
	}

	/// <summary>
	/// O teto da forca da chama grande quando a cor e a do JOGADOR: 1,25, que vezes o 0,8 do `_Process` da 1 -- a chama inteira, sem
	/// multiplicar a cor. Ver o bloco do `_chamaDaCena`, logo acima.
	/// </summary>
	private const float TetoDaChamaPessoalNaCena = 1.25f;

	/// <summary>
	/// A COR DA CHAMA PESSOAL DE QUEM ESTA NESTA CENA. Ver <see cref="Aura.CorPessoal"/>.
	///
	/// ============================ E POR ISSO QUE ELA TEM QUE SAIR DO CORPO ============================
	/// Os beats desta cena vestem a BASE de verdade (o primeiro degrau da escada do SSJ3), e a base e
	/// pessoal desde sempre. Enquanto a chama pessoal era uma constante compartilhada isso nao tinha
	/// consequencia; com uma cor por personagem, ler a constante aqui poria a chama de OUTRA pessoa na
	/// coluna de luz -- ao lado do corpo, que estaria com a cor certa, no mesmo quadro.
	///
	/// PELO NODE `Aura` DO PROPRIO ALVO, e nao por um campo copiado no comeco da cena: uma copia so
	/// poderia divergir. O fallback e o mesmo dos outros dois leitores (`CargaVisual.Pintar`,
	/// `World.VestirCorpoInteiro`) -- corpo montado pela metade, que na cinematica nem chega a existir.
	/// ==========================================================================================
	/// </summary>
	private Color CorPessoalDoAlvo =>
		_alvo != null && IsInstanceValid(_alvo) && _alvo.GetNodeOrNull<Aura>("Aura") is { } a
			? a.CorPessoal : Aura.CorDoKiCru;

	/// <summary>
	/// ============================ A AURA CRESCE A PARTIR DOS PES ============================
	/// O `Scale` do Godot multiplica o `Offset` junto. Com o sprite escalando em torno do proprio
	/// centro -- que fica na altura do PEITO --, a base descia enquanto a chama crescia:
	///
	///     s=1,00 -> base +16,0 (nos pes)      s=1,24 -> base +19,8
	///     s=1,12 -> base +17,9                s=1,36 -> base +21,8  (~6 px enterrada)
	///
	/// Ou seja a aura AFUNDAVA no chao durante a cinematica -- "aura baixa" de novo, e por um
	/// motivo diferente do offset. Quem escala agora e este PIVO, que mora na linha dos pes; o
	/// sprite pendura nele com a base na origem. Escalar em torno dos pes e o que uma chama faz.
	/// ====================================================================================
	/// </summary>
	private Node2D _auraPivo = null!;

	/// <summary>
	/// ONDE AS PEDRAS MORAM. `TopLevel` NAO E ENFEITE.
	///
	/// Este node inteiro persegue o corpo (`GlobalPosition = _alvo.GlobalPosition`, todo quadro no
	/// `_Process`). Pedra pendurada nele ANDARIA JUNTO com o personagem -- e pedra que acompanha o
	/// dono nao esta saindo do chao, esta grudada nele. `TopLevel` corta a heranca de transformada:
	/// as posicoes dos filhos passam a ser as do mundo, e a pedra fica no tile onde nasceu.
	///
	/// Continua sendo FILHO daqui de proposito -- o `QueueFree` da cena leva as pedras junto, e essa
	/// e a limpeza que fecha qualquer caminho de saida (o teto, o alvo invalido, a troca de zona).
	/// </summary>
	private Node2D _pedrasRaiz = null!;

	/// <summary>
	/// ONDE O ANEL E O CASCALHO MORAM. `TopLevel` pelo mesmo motivo do <see cref="_pedrasRaiz"/> --
	/// ver o comentario no `_Ready`.
	/// </summary>
	private Node2D _chaoRaiz = null!;

	/// <summary>
	/// O CORPO DO JOGADOR ESTA PRESO POR UMA CINEMATICA AGORA? O `move = 0` do DM.
	///
	/// Estatico porque quem pergunta e o <see cref="LocalPlayer"/>, que nao conhece a cena -- e
	/// porque so UMA cinematica prende por vez (a sua). Um campo por instancia obrigaria o
	/// LocalPlayer a procurar o node na arvore todo quadro.
	///
	/// SO A CENA DO PROPRIO JOGADOR prende: assistir alguem transformar do lado nao te paralisa.
	/// </summary>
	/// <summary>
	/// ============================ TRANCA COM DOIS DONOS PRECISA CONTAR ============================
	/// Isto era um `bool`. Com UMA cinematica na tela funcionava; com duas, o `false` da primeira a
	/// terminar apagava a tranca da que ainda estava rodando.
	///
	/// O dono descreveu o sintoma exato: "quando executa todas as transformaçoes de uma vez, o jogo
	/// buga e ele tenta me deixar andar mas fico preso". As duas trancas (esta, do input, e a da
	/// POSE, no `CharacterVisual`) sao apagadas em momentos diferentes, e ai uma solta e a outra
	/// nao -- o input responde e o corpo nao acompanha.
	///
	/// Pior: `QueueFree()` e ADIADO. Uma cena que acaba e outra que comeca no mesmo quadro rodam na
	/// ordem "cena 2 tranca" -> "`_ExitTree` da cena 1 destranca", e a cena 2 nasce destrancada.
	///
	/// Com contador nao ha ordem errada: a tranca cai quando o ULTIMO dono solta.
	/// ====================================================================================
	/// </summary>
	public static bool PrendendoOCorpo => _presos > 0;

	/// <summary>
	/// ============================ A REDE: NINGUEM FICA PRESO PRA SEMPRE ============================
	/// O dono: "ao me transformar ao apertar C duas vezes eu fico preso pra sempre e n consigo
	/// andar". Travar o jogador e o pior defeito que este sistema pode ter -- pior que qualquer
	/// efeito errado, porque nao ha o que fazer a nao ser fechar o jogo.
	///
	/// O contador tem tres caminhos de saida (o prazo, o `_ExitTree` e o alvo invalido) e cada cena
	/// devolve a vez uma vez so (`_contado`). Ainda assim, ficar preso E POSSIVEL: basta um caminho
	/// novo aparecer, ou duas cenas nascerem e uma morrer de um jeito que ninguem previu.
	///
	/// Entao aqui esta a rede, e ela e cega de proposito: se ninguem SOLTAR dentro do prazo da cena
	/// mais longa do jogo com folga, o contador zera na marra. Uma tranca que so abre quando tudo
	/// da certo nao e tranca, e um risco.
	///
	/// ============================ E A "CENA MAIS LONGA" E PERGUNTADA, NAO CHUTADA ============================
	/// Isto era `45.0`, com este mesmo comentario dizendo "o prazo da cena mais longa do jogo com
	/// folga". Batia enquanto a cena mais longa tinha 35 s. Quando o SSJ3 voltou aos 140 s do DM
	/// (ver `Cinematicas`), o literal virou o oposto do que ele existe pra ser: uma rede que corta a
	/// cena legitima no meio e ainda escreve no log que alguem vazou.
	///
	/// A folga e DOBRADA e nao somada porque ela cobre uma cena travada, e nao um atraso: uma cena de
	/// 2 s presa merece a mesma paciencia proporcional que uma de 116.
	/// ====================================================================================================
	///
	/// PUBLICO por causa da bancada: ela e OBRIGADA a fazer a rede disparar, e o unico jeito de fazer
	/// isso sem recopiar o numero e perguntando por ele. Um teste que escreve "60" a mao passa a
	/// aprovar ou reprovar por um motivo diferente do que ele mede no dia em que este prazo mudar --
	/// e ele acabou de mudar.
	public static readonly double PrazoMaximoPreso = Cinematicas.CenaMaisLonga * 2.0;

	private static double _presoDesde;

	/// <summary>Chamado por quadro pelo corpo local. Ver `PrazoMaximoPreso`.</summary>
	public static void VigiarTranca(double delta)
	{
		if (_presos <= 0) { _presoDesde = 0; return; }
		_presoDesde += delta;
		if (_presoDesde < PrazoMaximoPreso) return;

		GD.PushError($"[transformacao] a tranca ficou {_presoDesde:0}s sem soltar ({_presos} dono(s)) "
				   + "-- soltando na marra. Ha um caminho de saida que nao devolveu a vez.");
		_presos = 0;
		_presoDesde = 0;
	}

	/// <summary>Segundos que o corpo esta preso agora. Pra bancada.</summary>
	public static double PresoHaDeTeste => _presoDesde;

	private static int _tetos;

	/// <summary>
	/// QUANTAS VEZES O TETO JA DISPAROU nesta execucao -- ver o bloco do teto no <see cref="_Process"/>.
	///
	/// ============================ O AVISO NAO E MEDIVEL, O CONTADOR E ============================
	/// O teto grita com `GD.PushWarning`, e um aviso e prosa: ele vai pro log da engine, ninguem dentro
	/// do jogo o le, e a bancada nao tem como se perguntar quantos saíram. Foi exatamente esse ponto
	/// cego que deixou setenta e um avisos falsos correrem rodada apos rodada com o placar todo VERDE --
	/// a unica pessoa capaz de contá-los era quem abrisse o log e reparasse neles.
	///
	/// Isto e um contador e nao um derivado de proposito: "quantas vezes ISTO ACONTECEU" nao esta escrito
	/// em lugar nenhum do estado, porque a cena que dispara o teto MORRE logo em seguida e leva o
	/// `FimDaCena.Teto` dela junto. Perguntar as cenas vivas responderia sempre zero.
	///
	/// E ele NAO ZERA. A bancada tira uma linha de base antes de cada trecho (como ja faz com o
	/// `PresosDeTeste`) e mede a diferenca; um `Zerar()` publico seria uma segunda maneira de mexer no
	/// numero, e a primeira bancada que esquecesse de chamá-lo mediria o trecho do vizinho.
	/// ========================================================================================
	/// </summary>
	public static int TetosDeTeste => _tetos;

	private static int _presos;

	/// <summary>
	/// Esta cena ja devolveu a sua vez? Sem isto, os TRES caminhos de saida (o prazo, o
	/// `_ExitTree` e o alvo invalido) decrementariam o mesmo dono ate tres vezes, e o contador
	/// ficaria negativo -- que e a mesma coisa que nao ter tranca.
	/// </summary>
	private bool _contado;

	private void Prender()
	{
		if (_contado) return;
		_contado = true;
		if (_souEu) _presos++;
	}

	private void Devolver()
	{
		if (!_contado) return;
		_contado = false;
		if (_souEu) _presos = Mathf.Max(0, _presos - 1);
	}

	/// <summary>
	/// (2026-11-29, o pedido 267) ESTA CENA TRAVOU A POSE DO CORPO E AINDA NAO A DEVOLVEU? A trava da pose conta donos
	/// (`CharacterVisual.TravarPose`), e a devolucao era seca nos dois pontos de saida -- o prazo e o <see cref="Soltar"/>: toda cena
	/// descontava DUAS vezes, e a que nunca travou (a da furia) descontava uma. Com uma cena so, o piso do contador escondia; com duas
	/// no mesmo corpo, a que saia levava a trava da que ainda prendia -- e a cena que acaba no quadro em que outra comeca (a troca de
	/// forma no meio da cena, <see cref="AcabarSeViraDepois"/>) sai da arvore DEPOIS de a nova travar.
	/// MEDIDO ANTES (2026-11-29, a sonda do pedido 266, a cena curta do Super Saiyajin seguida da estreia do Super Saiyajin 2, duas
	/// corridas): a cena curta saia da arvore aos 11,55 s e a pose ficava sem dono nenhum, com a estreia ainda prendendo o corpo ate
	/// os 20,8 s. E NAS REGUAS NOVAS, no jogo de antes: (2026-11-29, a rodada `va2`, duas corridas iguais) -- a cena do Super Saiyajin
	/// ja virada, ao sair da arvore com a do Super Saiyajin 2 correndo, deixava a pose destravada e sem dono nenhum.
	/// E a guarda do <see cref="_contado"/>, pela mesma razao.
	/// </summary>
	private bool _poseTravada;

	// (2026-12-20, o pedido 473) Tanto na estreia quanto na cena curta, contar ate a troca real, sem incluir o pos-efeito.
	private const double SegundosDeEnrage = 2.0;
	private double _viradaDeRaiva;
	private bool _pediuEnrage;

	internal static double ViradaDeRaiva(FormaDef? forma, Cinematica cena) =>
		Catalogo.NasceDaRaiva(forma) ? cena.SegundosAteAVirada : 0;

	private void AtualizarEnrage()
	{
		double falta = _viradaDeRaiva - _t;
		bool pedir = _poseTravada && !_virou && falta > 0 && falta <= SegundosDeEnrage;
		if (pedir == _pediuEnrage) return;
		_pediuEnrage = pedir;
		_alvo.GetNodeOrNull<CharacterVisual>("Visual")?.PedirEnrage(pedir);
	}

	/// <inheritdoc cref="_poseTravada"/>
	private void DestravarAPose()
	{
		if (!_poseTravada) return;
		_poseTravada = false;
		if (_pediuEnrage && IsInstanceValid(_alvo)) AtualizarEnrage();
		if (IsInstanceValid(_alvo)) _alvo.GetNodeOrNull<CharacterVisual>("Visual")?.TravarPose(false);
	}

	/// <summary>Quantas cenas seguram o corpo agora. Pra bancada.</summary>
	public static int PresosDeTeste => _presos;

	/// <summary>
	/// ============================ A SAIDA DE EMERGENCIA ============================
	/// O contador e `static`: ele sobrevive a troca de zona, a morte, ao respawn e ao fim da cena.
	/// Isso o torna forte -- e o torna perigoso, porque UM vazamento trava o jogador pra sempre.
	/// Foi o que o dono viu: "n consigo mais andar no jogo, mesmo sem me transformar, eu tento
	/// andar mas fico batendo em algo invisivel".
	///
	/// Nao ha desculpa pra esse estado existir. Quem chama e o `LocalPlayer`, quando percebe que
	/// esta preso ha tempo demais pra ser cinematica nenhuma -- a cena mais longa do jogo prende
	/// 32 s. Se isto disparar e defeito, e por isso avisa no log.
	/// ==========================================================================
	/// </summary>
	public static void DestravarTudo(string motivo)
	{
		if (_presos <= 0) return;
		GD.PushWarning($"[transformacao] DESTRAVANDO na marra ({_presos} preso(s)): {motivo}");
		_presos = 0;
	}

	/// <summary>
	/// Onde a base da AURA GRANDE cai, no espaco do personagem. Pra bancada: tem que dar o mesmo
	/// numero da aura persistente, senao a mesma arte esta desenhada em duas alturas.
	/// </summary>
	public float BaseDaAuraGrandeDeTeste =>
		// A BASE DENTRO DO DESENHO E PERGUNTADA A ELE (`SpriteDeAura.BaseDeTeste`), e nao remontada
		// aqui a partir do `Offset` e da altura do quadro: a conta da ancora mudou de dono quando a
		// chama da cena virou uma `SpriteDeAura`, e uma copia da conta mediria a copia.
		//
		// O `* Scale.Y` NAO E DECORACAO. A primeira versao desta sonda lia so a base do sprite e por
		// isso passava em t=0 e NUNCA reprovava o afundamento -- uma checagem que so mede o instante
		// em que nada aconteceu ainda.
		float.IsNaN(_auraGrande.BaseDeTeste)
			? float.NaN
			: _auraPivo.Position.Y
			  + (_auraGrande.Position.Y + _auraGrande.BaseDeTeste) * _auraPivo.Scale.Y;

	/// <summary>Escala a aura grande na marra, pra a bancada medir a base COM ela crescida.</summary>
	public void EscalarAuraDeTeste(float s) => _auraPivo.Scale = Vector2.One * s;

	/// <summary>Quantos beats ja dispararam. Pra bancada -- ver `--diagcine`.</summary>
	public int BeatsDeTeste { get; private set; }

	/// <summary>
	/// ESPIA DE BANCADA -- nula em jogo. Recebe (pedaco, ms) de cada pedaco do `_Process` de uma cena, na ordem em
	/// que eles correm: os efeitos de cada beat que dispara (a cratera, a fumaca, o `Vestir` partido em corpo, cabelo
	/// e coladas, o anel, o clarao, o som...) e depois as pedras, a tempestade, a piscada, o rumor e a chama.
	///
	/// E O QUE DA DONO A UM QUADRO CARO DA CENA. A rodada `--diagestouro --temas --cenas` media o quadro de cada beat,
	/// e parava ai: o beat que ASSUME custava 25 ms na primeira cena do processo e ninguem sabia dizer quanto era a
	/// cratera, quanto a fumaca e quanto o cabelo. Com a espia nula cada marca e uma comparacao e mais nada.
	/// </summary>
	public static Action<string, double>? EspiaoDePedaco;

	private static ulong _marcaDoPedaco;

	/// <summary>O que passou desde a marca anterior foi este pedaco. Ver <see cref="EspiaoDePedaco"/>.</summary>
	private static void Pedaco(string qual)
	{
		if (EspiaoDePedaco is not { } espia) return;
		espia(qual, (Time.GetTicksUsec() - _marcaDoPedaco) / 1000.0);
		// (a marca nova sai DEPOIS da espia: o tempo que ela gasta anotando nao e de pedaco nenhum)
		_marcaDoPedaco = Time.GetTicksUsec();
	}

	/// <summary>
	/// COMO ESTA CENA TERMINOU -- e ele e o GUARDA do <see cref="_Process"/>, nao so uma sonda.
	///
	/// ============================ "ACABOU" E "ACABOU BEM" NAO SAO A MESMA PERGUNTA ============================
	/// Isto era um `bool AcabouDeTeste` escrito so no fim NORMAL. Com um bit so, "a cena chegou ao fim"
	/// e "a rede a soltou na marra" ficavam indistinguiveis de fora -- e quem so sabe perguntar se o
	/// CORPO foi solto da verde justamente no caso que o teto existe pra denunciar.
	/// ====================================================================================================
	/// </summary>
	public enum FimDaCena : byte
	{
		/// <summary>Ainda rodando.</summary>
		Rodando = 0,

		/// <summary>Chegou ao fim do roteiro e se liberou. O UNICO fim que nao e defeito.</summary>
		Sozinha = 1,

		/// <summary>A rede a soltou na marra. Se isto aparecer, e DEFEITO -- ver <see cref="FolgaDoTeto"/>.</summary>
		Teto = 2,

		/// <summary>O corpo sumiu no meio (morreu, mudou de zona, deslogou).</summary>
		AlvoSumiu = 3,

		/// <summary>
		/// NAO E CENA DE JOGO: nasceu pelo <see cref="Ensaiar"/> do aquecimento, fora da tela, so pra o processo
		/// pagar no lobby o primeiro uso da cinematica. O guarda do <see cref="_Process"/> e este campo, entao ela
		/// nunca conta o tempo e nenhum beat dispara -- e quem varre a arvore atras de "uma cena rodando" nao a acha.
		/// </summary>
		Ensaio = 4,

		/// <summary>
		/// (2026-11-29, o pedido 267) O SERVIDOR TROCOU A FORMA DO CORPO por outra no meio da cena, e ela acabou ali, sem vestir a
		/// dela. Nao e defeito: e a cena obedecendo ao servidor. Ver <see cref="AcabarSeViraDepois"/>.
		/// </summary>
		FormaMudou = 5,
	}

	private FimDaCena _fim;

	/// <summary>Como a cena terminou. Pra bancada -- ver <see cref="FimDaCena"/>.</summary>
	public FimDaCena FimDeTeste => _fim;

	/// <summary>
	/// A cena acabou SOZINHA? Pra bancada. DERIVADO do <see cref="_fim"/> e nao um segundo campo: com
	/// os dois lado a lado, um fim novo teria que lembrar de escrever nos dois, e o esquecido daria a
	/// resposta velha calado.
	/// </summary>
	public bool AcabouDeTeste => _fim == FimDaCena.Sozinha;

	/// <summary>Quanto tempo de cena ja correu. Pra bancada saber se o `_Process` esta rodando.</summary>
	public double TempoDeTeste => _t;

	/// <summary>
	/// QUAL ROTEIRO ESTA CENA ESTA TOCANDO. Pra bancada, e ela e a pergunta central dos tres degraus:
	/// "nasceu uma cena" nao distingue a ESTREIA da ENCURTADA -- as duas sao um node com o mesmo tipo,
	/// o mesmo nome e o mesmo dono da tranca. O que as distingue e o objeto que elas estao tocando, e
	/// so quem o segura sabe dizer.
	/// </summary>
	public Cinematica CenaDeTeste => _cena;

	/// <summary>
	/// TOCA A CENA. `souEu` liga o que e do CORPO de quem virou: a tranca do movimento, as falas em
	/// segunda pessoa e o contorno que o Ki manda (ver `Vestir`).
	///
	/// ============================ O QUE `souEu` NAO DECIDE MAIS ============================
	/// Esta linha dizia "`souEu` liga o que e do dono da tela (musica e tremor de camera)", e ela
	/// estava errada nas duas metades:
	///
	///   * a MUSICA nunca passou por `souEu` -- o `_Ready` a poe no ar pra qualquer tela que receba
	///     a cena, e isso ja e o planeta inteiro (o servidor anuncia a forma pra `ZoneList`, e num
	///     planeta nao ha corte de interesse dentro da zona);
	///   * o TREMOR passava, e agora nao passa: quem manda e a DISTANCIA (ver
	///     <see cref="PesoDoTremor"/>).
	///
	/// Um comentario que descreve uma regra que o codigo nao tem e pior que nenhum: foi por ele que
	/// se concluiu que a musica era so de quem virava.
	/// ==================================================================================
	///
	/// A cena e do CLIENTE: ela nao trava o servidor nem o mundo. O que ela prende e o corpo, e so
	/// pelo tempo de <see cref="Cinematica.SegundosPreso"/> -- ver o comentario la sobre por que
	/// ele e menor que a cena.
	/// </summary>
	/// <param name="nome">
	/// COMO SE CHAMA QUEM ESTA VIRANDO. So pra escrever a linha do chat de quem ASSISTE ("Zx:
	/// AINDA MAIS ALEM!"); o balao sobre a cabeca nao precisa dele, porque ele ja mora no corpo.
	/// Vazio (o padrao das bancadas) sai da linha do chat alheio e nao muda mais nada.
	/// </param>
	/// <param name="forma">
	/// A forma que esta cena conta -- **nulo quando ela nao conta forma nenhuma** (a cena da furia).
	/// Ver o campo <see cref="_forma"/>: o nulo e um estado, e nao um esquecimento.
	/// </param>
	/// <param name="irmao">
	/// O SEGUNDO CORPO EM QUADRO -- so a cena da fusao tem um. Ver o campo <see cref="_alvoIrmao"/>:
	/// ele governa **uma** coisa (o ponto medio onde a unica luz da fusao fica) e nada mais.
	/// </param>
	/// <param name="estreia">
	/// (2026-11-16, o pedido 236) ESTA E A CENA DA PRIMEIRA VEZ DA FORMA -- o degrau `Estreia` que o servidor mandou
	/// (`Jandirus.Core.Forms.Cutscene.Vale`). Liga a cutscene na tela de quem vira: as faixas e a camera (`Transformacao.Cutscene.cs`). O
	/// tocador recebe o roteiro pronto e nao tem como saber o degrau; falso (o padrao das bancadas) e a cena como sempre foi.
	/// </param>
	public static Transformacao Rodar(Node pai, Node2D alvo, FormaDef? forma, Cinematica cena,
									  bool souEu, string nome = "", Node2D? irmao = null, bool estreia = false)
	{
		string corPropria = CorPropriaDe(cena);
		var t = new Transformacao
		{
			Name = "Cinematica",
			_alvo = alvo,
			_alvoIrmao = irmao,
			_cena = cena,
			_forma = forma,
			// SEM FORMA NAO HA `FormaDef.Aura` DE ONDE TIRAR A COR, e as duas caem no mesmo lugar: a cor que
			// a CENA declara -- ver `CorSemForma`. (`CorDosRaios(null)` ja devolvia um neutro proprio, mas ele
			// existe pra "forma desconhecida" e nao pra "cena sem forma".)
			// (2026-10-19) A COR PROPRIA DA CENA PASSA NA FRENTE DAS DUAS -- o vermelho do descontrole do Mutante (`Cinematica.CorPropria`).
			_corAura = corPropria.Length > 0 ? new Color(corPropria)
					 : forma != null ? CorDosAneisDaForma(alvo, forma) : CorSemForma(alvo, cena),
			_corRaios = corPropria.Length > 0 ? new Color(corPropria)
					  : forma != null
							? new Color(Jandirus.Core.Forms.Catalogo.CorDosRaios(forma))
							: CorSemForma(alvo, cena),
			_souEu = souEu,
			_nome = nome,
			_estreia = estreia,
		};
		pai.AddChild(t);
		return t;
	}

	/// <summary>
	/// (2026-10-19) A COR PROPRIA DESTA CENA, ou vazia -- o vermelho do descontrole do Mutante (`Cinematica.CorPropria`). Uma porta so
	/// pros quatro leitores (a chama grande, os aneis, os raios e o banho de cor), e e por ela que o defeito injetado entra.
	/// </summary>
	internal static string CorPropriaDe(Cinematica cena) => CenaSemOVermelhoDeTeste ? "" : cena.CorPropria;

	/// <summary>
	/// DEFEITO INJETADO (bancada `--diagmutante`): a cena do descontrole volta a sair na cor da forma e sem a aura vermelha colada no
	/// corpo -- o jogo de antes. Lido pela <see cref="CorPropriaDe"/> e pela camada da largada. Falso em jogo, sempre.
	/// </summary>
	internal static bool CenaSemOVermelhoDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (bancada `--diaglingua`): o balao da cena volta a receber a fala CRUA, em portugues, com o jogo em
	/// ingles -- o jogo de antes de 2026-10-23. Lido pela linha do balao em <see cref="Disparar"/>. Falso em jogo, sempre.
	/// </summary>
	internal static bool FalaCruNoBalaoDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (bancada `--diagraiva`): a cena que pede a cor do corpo (`Cinematica.NaCorDoCorpo` -- a
	/// furia) volta a cair na cor das cenas sem forma: os aneis de choque VERMELHOS do port ate 2026-10-11. Lido
	/// pela <see cref="CorSemForma"/>.
	/// </summary>
	internal static bool CorDoCorpoIgnoradaDeTeste;

	/// <summary>
	/// A COR DE UMA CENA QUE NAO CONTA FORMA NENHUMA -- o anel de choque, o clarao de tela e os feixes de chao.
	///
	/// DUAS RESPOSTAS, e quem escolhe e a cena (`Cinematica.NaCorDoCorpo`):
	///
	///   * A DO KI DE QUEM ELA ACONTECE -- a furia. O dono tirou o vermelho dela em 2026-10-11, e o anel "e da
	///     cor do PODER" (ver <see cref="Anel"/>): numa raiva o poder que empurra o ar e o do proprio corpo, na
	///     cor da chama que ele tem AGORA -- a pessoal na base, a da forma em que ele estiver. Lida do node
	///     `Aura` do alvo (<see cref="Aura.CorDaChama"/>), que e quem ja responde isso pra carga de Ki; o
	///     fallback e o dos outros leitores (corpo montado pela metade);
	///   * A DAS CENAS SEM FORMA (<see cref="Cinematicas.CorDaCenaSemForma"/>) -- a fusao e as tres do bio, que
	///     nao declararam cor nenhuma e ficaram com a cara que tinham.
	/// </summary>
	/// <remarks>`internal` pra bancada perguntar a MESMA funcao que o `Rodar` chama, com e sem o defeito injetado.</remarks>
	internal static Color CorSemForma(Node2D alvo, Cinematica cena) =>
		cena.NaCorDoCorpo && !CorDoCorpoIgnoradaDeTeste
			? alvo.GetNodeOrNull<Aura>("Aura")?.CorDaChama ?? Aura.CorDoKiCru
			: new Color(Cinematicas.CorDaCenaSemForma);

	/// <summary>
	/// (2026-11-14, o pedido 234b) A COR DOS ANEIS DE CHOQUE E DO CLARAO DA CENA DE UMA FORMA (os feixes de chao sao da cor dos raios, e
	/// nao passam por aqui) -- a `Aura` da entrada dela, como
	/// sempre, MENOS na forma cujo contorno sai na cor da aura do PERSONAGEM (`Catalogo.ContornoNaCorDaAura`: o Potential Unleashed). O dono,
	/// perguntado *"Ponho os anéis da cinemática do Potential Unleashed na cor da aura também?"*: *"Sim, pôr"*. A chama, o banho e o
	/// contorno dessa forma ja eram da cor do jogador; os aneis e o clarao saiam no lilas da entrada dela.
	///
	/// A MESMA COR DA AURA E A MESMA CONTA da chama da cena (`Aura.CorDaChamaDe`, com a cor pessoal do proprio alvo). E DEPOIS AS DO
	/// FROST DEMON (2026-11-15: perguntado *"Levo os anéis das cenas do Frost Demon pra cor da aura também?"*, o dono: *"Sim, levar"*)
	/// -- quem responde QUAIS formas e o Core (`Catalogo.AneisNaCorDaAura`). A God Fury, a outra forma de chama do jogador, nao foi
	/// pedida (e hoje nem tem cena).
	/// </summary>
	/// <remarks>`internal` pra bancada perguntar a MESMA funcao que o `Rodar` chama.</remarks>
	internal static Color CorDosAneisDaForma(Node2D alvo, FormaDef forma) =>
		Jandirus.Core.Forms.Catalogo.AneisNaCorDaAura(forma)
			? Aura.CorDaChamaDe(forma, alvo.GetNodeOrNull<Aura>("Aura")?.CorPessoal ?? Aura.CorDoKiCru)
			: new Color(forma.Aura);

	/// <summary>
	/// O ENSAIO DO LOBBY (ver `Aquecimento.AtosDaCena`): NASCE uma cena de verdade -- o mesmo <see cref="Rodar"/>, o
	/// mesmo `_Ready` -- em volta de um corpo que nao e de ninguem, num palco fora da tela, so pra o processo pagar
	/// ALI, e nao no quadro em que a primeira transformacao comeca, o primeiro uso da cinematica.
	///
	/// ============================ O QUE O PRIMEIRO NASCIMENTO CUSTAVA ============================
	/// Medido em 2026-10-08 pela `--diagestouro --temas` (com o cache de shader em disco vazio): o quadro em que a
	/// primeira cena do processo nascia custava 41 a 43 ms de trabalho contra 4 das seguintes -- tela parada no
	/// instante em que a transformacao comeca. Partido pela rodada `--cenas --cenapartida`, na ordem de tamanho:
	///
	///   * 21 a 24 ms com a thread principal ESPERANDO O SHADER DA CHAMA (`Aura.gdshader`), no preparo do desenho
	///     do quadro. O Godot comeca a compilar o shader, em segundo plano, quando o primeiro material dele nasce;
	///     quem nasce e e desenhado no MESMO quadro espera a compilacao inteira. Com um quadro de antecedencia nao
	///     ha espera: o mesmo primeiro desenho custou 1 ms. (E a parcela de quem abre o jogo pela primeira vez: com
	///     o cache de shader em disco cheio ela some, e o quadro custava 18 ms, todos de script);
	///   * 9 ms de codigo rodando pela primeira vez: o .NET compilando o caminho inteiro, do pacote no `World` ate
	///     o `_Ready` daqui;
	///   * 3 a 4 ms lendo do disco a folha da chama da forma (`SpriteDeAura.Montar`);
	///   * 2 ms montando o material e o sprite da chama.
	///
	/// DEPOIS: 6,2 a 7,2 ms, script 5,7 a 6,8 e desenho 0,4 -- dentro de uma volta do monitor. Os 2 a 3 ms que a
	/// primeira cena ainda tem a mais que as seguintes sao a parte do codigo de primeira vez que mora no `World`
	/// (o `AoMudarForma` e o que ele chama), onde este ensaio nao chega.
	///
	/// O SHADER NAO E SO DA CENA: e o da chama de todo corpo (`SpriteDeAura`), e a espera por ele cai em quem
	/// acender uma aura primeiro no processo -- esta cena, ou uma carga de ki.
	///
	/// (O QUE ESTE ENSAIO NAO TIRAVA, porque nao e de primeira vez: o Godot carregava este arquivo como script em toda
	/// `new Transformacao()` que nascia sem outra cena viva. Medido depois, em 2026-10-09, por esta mesma porta: eram
	/// 1,4 a 1,5 dos 1,6 a 1,8 ms que um nascimento custava. Hoje o aquecimento segura o script, e o nascimento custa
	/// 0,3 ms: ver `Aquecimento.NodesDeVidaCurta`.)
	///
	/// ============================ SO O NASCIMENTO: A CENA DO ENSAIO NAO RODA ============================
	/// Ela nasce com <see cref="FimDaCena.Ensaio"/>, e o guarda do <see cref="_Process"/> a deixa parada: nenhum beat
	/// dispara. Beat mexe no MUNDO -- treme a camera, planta cratera, toca som --, e o ensaio cai nos primeiros
	/// quadros do mundo quando o login foi mais rapido que ele: nao pode ser visto nem ouvido. O que fica
	/// desenhado no palco e a chama da cena com forca zero, que e como toda cena nasce (ver o `_Ready`).
	///
	/// A ENCURTADA DO PRIMEIRO DEGRAU, e a escolha tem motivo: ela nao tem tema (o `_Ready` de uma estreia pediria
	/// a musica dela a maquina de som, no lobby) e, com `souEu` falso e um corpo sem boneco, nao prende nem trava
	/// ninguem. QUAL forma nao importa pro que se paga aqui -- o shader e o codigo sao os mesmos de todas --, e a
	/// folha da chama de cada linha de forma o aquecimento carrega por fora (`Aquecimento.FolhasDeChama`).
	///
	/// (2026-11-17, o pedido 236) A CUTSCENE DA PRIMEIRA VEZ ENTRA POR FORA: a encurtada de quem assiste nao tem cutscene, e o codigo
	/// dela so rodaria na primeira estreia de quem joga. O ensaio a abre e fecha no mesmo gesto, com o roteiro da estreia da mesma forma
	/// -- ver `EnsaiarACutscene` (`Transformacao.Cutscene.cs`).
	/// ================================================================================================
	/// </summary>
	public static void Ensaiar(Node2D pai, Vector2 onde)
	{
		if (Jandirus.Core.Forms.Catalogo.Def(Jandirus.Core.Forms.Catalogo.IdSsj1) is not { } forma
			|| Cinematicas.NoDegrau(forma, DegrauDeCena.Curta) is not { } cena) return;

		var corpo = new Node2D { Name = "CorpoDoEnsaio", Position = onde };
		pai.AddChild(corpo);

		Transformacao t = Rodar(pai, corpo, forma, cena, souEu: false);
		t._fim = FimDaCena.Ensaio;
		// QUEM POE A CENA EM CIMA DO CORPO E O `_Process`, que aqui nao roda. Sem esta linha as duas cenas do ensaio
		// ficariam empilhadas na origem do palco, e nenhuma debaixo da luz dele.
		t.Position = onde;

		// (2026-11-17, o pedido 236) E A CUTSCENE DA PRIMEIRA VEZ, que esta cena nao tem: abre e fecha aqui -- ver `EnsaiarACutscene`.
		if (Cinematicas.NoDegrau(forma, DegrauDeCena.Estreia) is { } estreia) t.EnsaiarACutscene(estreia);
	}

	public override void _Ready()
	{
		ZIndex = 90;
		ZAsRelative = false;

		// A CHAMA DA CENA. Ver o campo `_auraGrande`: e a aura da PROPRIA forma, desenhada pela mesma
		// classe que a do corpo -- entao a ancora e a tinta ja vem resolvidas.
		//
		// ATRAS DO CORPO, e essa linha e a que importa. `ZAsRelative = false` com `ZIndex = -1` a
		// poe abaixo de tudo do corpo; se ela ficasse na frente (que e o que acontece com um
		// ZIndex relativo, herdando o 90 deste node), ela taparia o personagem.
		_auraPivo = new Node2D { Name = "AuraPivo", Position = new Vector2(0, SpriteDeAura.LinhaDosPes) };
		AddChild(_auraPivo);

		// ============================ O DESCONTO DA LINHA DOS PES, E POR QUE ELE EXISTE ============================
		// A `SpriteDeAura` ancora sozinha pela ALTURA DO QUADRO, e a conta dela poe a base da chama na
		// `LinhaDosPes` do CORPO (ver `AncoraPara`). Aqui o pai ja esta nessa linha -- o pivo mora nela
		// pra que crescer nao afunde a chama --, entao a ancora seria aplicada duas vezes e a chama
		// nasceria um corpo inteiro abaixo do chao.
		//
		// O desconto e a MESMA constante, e nao um numero solto: mudar a linha dos pes conserta os dois
		// lados ao mesmo tempo, que e o unico jeito de eles nao divergirem.
		// ====================================================================================================
		// a chama divina da cena ANTES do sprite: irma de baixo, como no corpo (e com o mesmo desconto da linha dos pes)
		_chamaGrande = new ChamaDeAura
		{
			Name = "ChamaDivinaDaCena",
			Position = new Vector2(0, -SpriteDeAura.LinhaDosPes),
		};
		_auraPivo.AddChild(_chamaGrande);
		_auraGrande = new SpriteDeAura
		{
			Name = "ChamaDaCena",
			Position = new Vector2(0, -SpriteDeAura.LinhaDosPes),
		};
		_auraPivo.AddChild(_auraGrande);

		// ============================ O Z **DEPOIS** DO `AddChild`, E ISTO E ARMADILHA ============================
		// `SpriteDeAura._Ready` escreve `ZIndex = 0` -- de proposito, porque no CORPO quem poe a aura atras
		// do personagem e a ordem de irmao e nao o z (ver o comentario la). E `_Ready` roda DENTRO do
		// `AddChild`: escrever o z no inicializador do objeto seria escreve-lo antes, e ele seria zerado
		// meio microssegundo depois -- calado, com a chama indo desenhar no balde z 0, na frente do corpo.
		//
		// Aqui a ordem de irmao nao serve porque a chama nao e irma de ninguem do corpo: ela mora dentro da
		// cena, que e `ZIndex = 90` ABSOLUTO. So o z absoluto a poe atras.
		// ====================================================================================================
		_auraGrande.ZIndex = -1;
		_auraGrande.ZAsRelative = false;
		_chamaGrande.ZIndex = -1;
		_chamaGrande.ZAsRelative = false;

		// ============================ NASCE MONTADA E INVISIVEL ============================
		// `Definir(true, ...)` com FORCA ZERO, e nao `Definir(false, ...)`: a `SpriteDeAura` so monta o
		// sprite quando acende (ver `Montar`), e sem sprite montado nao ha quadro pra medir -- a base
		// da chama viraria `NaN` e a bancada da ancora nao teria o que perguntar antes do primeiro beat.
		// Com forca zero o shader zera o alfa (`c.a * forca`), entao ela esta la, animando, e nao aparece.
		//
		// A FOLHA E A COR SAO DA FORMA ALVO -- e o que o dono pediu ("o proprio icone da carga dele").
		// Numa cena que veste degraus, o primeiro `Efeito.VesteDegrau` reescreve as duas (ver `Vestir`).
		// ==============================================================================
		ChamaDoDegrau(_forma);
		_auraGrande.Definir(true, _chamaDaCena.Cor, 0f);
		_chamaGrande.Definir(true, _chamaDaCena.Cor, 0f);

		_pedrasRaiz = new Node2D { Name = "Pedras", TopLevel = true };
		AddChild(_pedrasRaiz);

		// ============================ E O CHAO, PELO MESMO MOTIVO DAS PEDRAS ============================
		// O anel de choque e o cascalho sao coisas que acontecem NUM LUGAR: o chao se abriu ali. Se eles
		// pendurassem neste node -- que persegue o corpo todo quadro (`GlobalPosition = _alvo...`) --, o
		// buraco andaria junto com quem o abriu, e um anel que acompanha o dono nao esta saindo do chao.
		//
		// FILHO DAQUI mesmo assim, e tambem pela mesma razao: o `QueueFree` da cena leva tudo junto, e e
		// essa limpeza que fecha os caminhos de saida (o teto, o alvo invalido, a troca de zona).
		// ==========================================================================================
		_chaoRaiz = new Node2D { Name = "Chao", TopLevel = true };
		AddChild(_chaoRaiz);

		// ============================ EXISTIR NA PASTA NAO E ESTAR IMPORTADO ============================
		// `ResourceLoader.Exists` responde a pergunta certa: o Godot RESOLVE este caminho? Um `.tres`
		// solto na pasta sem o `.png` importado (sem `.import`, sem `.ctex` em `.godot/imported/`)
		// carrega nulo e o efeito some CALADO -- foi exatamente o que aconteceu com os sons que
		// estavam no disco e o editor nunca tinha importado.
		//
		// Nulo aqui vira aviso no console e cena SEM pedras (nao derruba nada), e vira REPROVA na
		// bancada -- ver a checagem deste mesmo caminho em `--diagforma`.
		// ==========================================================================================
		if (ResourceLoader.Exists(CaminhoDasPedras))
			_framesDaPedra = FolhasPresas.Carregar(CaminhoDasPedras);
		else
			GD.PushWarning($"[cena] `{CaminhoDasPedras}` nao resolve -- o Godot nao importou a folha. "
						 + "A cinematica vai rodar sem as pedras subindo.");

		// DEPOIS DA FOLHA E DEPOIS DO `_pedrasRaiz`: ele mede a camera, o boneco e o relogio da cena
		// pra saber quanta pedra cabe e de quanto em quanto tempo ela nasce. Uma vez -- a area nao pode
		// mudar no meio da cena, senao o `_ocupadas` passaria a guardar celulas de outra grade.
		MontarOChaoSolto();

		// PELA MESMA RAZAO E NO MESMO LUGAR: ela congela ONDE a cena esta acontecendo antes de o corpo
		// poder sair de la. Ver `MontarATempestade` -- em 33 das 34 cenas ela nao faz nada.
		MontarATempestade();

		// (2026-11-16, o pedido 236) A CUTSCENE DA PRIMEIRA VEZ (as faixas e o plano de camera, so na tela de quem vira) e o quad da esfera
		// de cores invertidas das estreias lendarias (em toda tela). Nascem apagados -- ver `Transformacao.Cutscene.cs`.
		MontarACutscene();

		// ============================ CENA QUE NAO PRENDE NAO TRANCA NADA ============================
		// `SegundosPreso == 0` e a cena da FURIA, e o zero e do proprio DM: `AngerCinematic()` abre com
		// `set waitfor = 0` e o comentario do original explica -- *"Non-blocking so it never freezes the
		// player mid-fight"*. E a diferenca de natureza entre as duas cenas: transformar e escolha,
		// enfurecer e coisa que ACONTECE com voce no meio de uma briga (ver `Cinematicas.Furia`).
		//
		// O `if` nao e cosmetico. Sem ele o caminho seria "tranca no `_Ready`, destranca no primeiro
		// `_Process`" -- um quadro de `PrendendoOCorpo` verdadeiro e um quadro de pose travada. Um
		// quadro nao se ve, mas ele existe: o contador e `static` e serve o jogo inteiro, e o pior
		// defeito deste arquivo (o jogador preso pra sempre) mora exatamente no par prender/devolver.
		// Nao entrar nele e mais barato que sair dele.
		//
		// `_soltou` JA VAI VERDADEIRO nesse caso, pra o `_Process` nao chamar `TravarPose(false)` numa
		// pose que ninguem travou.
		//
		// E ELE **NAO** PULA O RESTO DO `_Ready`: a musica, o `_noPlaneta` e a chama continuam valendo.
		// A furia toca o tema do DM (`emit_RageMusic`) e treme a camera como qualquer cena -- o que ela
		// nao faz e tomar o corpo de quem esta lutando.
		// ======================================================================================
		_soltou = _cena.SegundosPreso <= 0;
		if (!_soltou) Prender();

		// (2026-10-19) E A AURA DE CARGA DO CORPO SE CALA ATE A CENA ACABAR -- outro emprestimo deste nascimento, devolvido pelo
		// `Soltar` como a tranca. Ver `Transformacao.CargaDaCena.cs`.
		CalarACargaDoCorpo();

		// ============================ O CORPO SO PARA -- NAO CONGELA ============================
		// O `move = 0; dir = SOUTH` do DM. E "parar" aqui e exatamente o que o corpo ja faz quando
		// o jogador solta a tecla depois de andar: `SetMotion(..., moving: false)`, e o resto do
		// visual se acerta sozinho.
		//
		// A primeira versao CONGELAVA os quadros em 0. Errado por dois motivos, e o dono apontou os
		// dois: o quadro 0 e um quadro qualquer do ciclo (podia ser um passo no meio da passada), e
		// o jogo ja tem o comportamento certo de parada -- reimplementa-lo era inventar um segundo
		// jeito de o corpo ficar parado.
		// ==================================================================================
		// ============================ VALE PRO MEU CORPO TAMBEM -- ESSE ERA O DEFEITO ============================
		// Este bloco tinha um `if (!_souEu)`: a cena trancava a pose de TODO MUNDO menos a de quem
		// estava se transformando. O argumento era "o corpo local reescreve a pose todo quadro,
		// entao quem o segura e a guarda do `LocalPlayer`" -- verdadeiro pra um `SetMotion` (que
		// dura um quadro) e FALSO pra uma tranca (que recusa a reescrita).
		//
		// O que o dono via era exatamente a diferenca entre as duas: "ele comeca na animaçao mas
		// logo dps para" -- os quadros ate a guarda do `LocalPlayer` alcancar.
		//
		// Agora e uma porta so: a tranca vive no `CharacterVisual` e nao interessa quem tenta
		// escrever depois. Pro corpo REMOTO ela ja era necessaria de todo jeito (quem assiste
		// recebe pose por snapshot, e sem tranca via o outro andando a cinematica inteira).
		// ================================================================================================
		//
		// **SO QUEM PRENDE TRAVA A POSE**, e as duas andam juntas por definicao: travar a pose de um
		// corpo que continua andando (a furia) deixaria o boneco deslizando pelo chao em pose parada.
		// Ver o bloco de cima.
		// (2026-11-29, o pedido 267) ...E A CENA ANOTA QUE A TRAVA E DELA: so quem travou devolve, e uma vez so -- ver `DestravarAPose`.
		if (!_soltou && _alvo.GetNodeOrNull<CharacterVisual>("Visual") is { } visualDaPose)
		{
			visualDaPose.TravarPose(true);
			_poseTravada = true;
			_viradaDeRaiva = ViradaDeRaiva(_forma, _cena);
			AtualizarEnrage();
		}

		// (2026-10-19) A CAMADA DA CENA ACENDE NA LARGADA -- a aura ameacadora vermelha do descontrole do Mutante
		// (`Cinematica.ColadaDaCena`), o `updateOverlay(fd_menacing_red)` que abre o `fd_grand_cinematic()` (`IcerTransform.dm:202`).
		// Quem apaga e a virada (`Assumir`, o `removeOverlay` de `:256`) -- e o `Soltar`, em todo caminho de saida.
		if (_cena.ColadaDaCena is { } colada && !CenaSemOVermelhoDeTeste && _alvo.GetNodeOrNull<CharacterVisual>("Visual") is { } vc)
		{
			vc.VestirColadaDaCena(colada);
			_coladaAcesa = true;
		}

		// ONDE ESTA CENA ACONTECEU. Lido aqui e guardado porque o rumor da aura base pergunta por ele
		// TODO QUADRO, e `Espaco.EhPlaneta` varre os pre-feitos -- sessenta varreduras por segundo
		// durante 116 s de SSJ3 pra sempre receber a mesma resposta. A zona nao muda no meio de uma
		// cena: trocar de planeta destroi o `World` e leva a cinematica junto.
		_noPlaneta = Jandirus.Core.World.Espaco.EhPlaneta(GameClient.Instance?.Zone ?? default);

		// ============================ A MUSICA E DE TODO O PLANETA, E JA ERA ============================
		// O dono: *"a musica de transformaçao toca pra todos os jogadores no planeta? pq e pra ser
		// assim"*. Ela toca, e esta linha e o motivo: nao ha `_souEu` nenhum aqui, e o `_Ready` roda
		// em TODA tela que recebeu a cena. Quem define "todas" e o servidor -- o `S2C.Forma` sai pra
		// `ZoneList(pl.Zone.Hash)` inteira (`GameServer.Formas.cs`) e um planeta nao tem corte de
		// interesse dentro da zona (o `Tick` manda o MESMO buffer de snapshot pra zona toda), entao
		// todo mundo ali tem corpo desenhado e recebe a cena. Fica registrado porque o comentario do
		// `Rodar` afirmava o contrario e por anos ninguem tinha por que duvidar dele.
		//
		// O ALCANCE DEIXA DE VALER SOZINHO FORA DE UM PLANETA, e sem precisar de `if`: no espaco o
		// corte de interesse E a chunk, entao quem esta a setores de distancia nao tem o corpo
		// desenhado, o `World.AoMudarForma` desiste no `Corpo(id) == null` e a cena nem nasce. Quem
		// ouve la e quem estaria dentro do `view` de todo jeito.
		//
		// AQUI ELA E MAIS GENEROSA QUE O ORIGINAL, e e decisao do dono: o `emit_TransformMusic`
		// (`BattleMusic.dm:135`) toca pra `view(src)`, ou seja so pra quem esta na tela.
		//
		// COMECA JUNTO COM A CENA E TOCA ATE O FIM DA FAIXA -- e NADA aqui a corta no fim da
		// cinematica (o DM tambem nao: la a faixa dura os `durationDs` dela, muito alem da cena). A
		// camada `Transformacao` e a mais alta do `AudioDirector`, entao ela abafa a de combate pelo
		// periodo -- que e o `duck_battle_music` do original.
		//
		// O PEDIDO SAI NESTE QUADRO; O SOM ENTRA QUANDO O ARQUIVO CHEGA. O tema de uma cena so se conhece
		// aqui, e os maiores tem 10 MB: lido na hora pela thread principal, o mp3 parava a tela por 10 a
		// 32 ms no primeiro quadro da cinematica. Hoje o `AudioDirector.Cruzar` o pede a thread de carga e
		// liga o tocador quando ela o entrega -- 1 a 3 quadros depois, debaixo de um cruzamento de 1,2 s.
		//
		// E QUANDO O ARQUIVO ACABA, ESTA CENA NAO PEDE MAIS NADA. Nao ha `repetir` pra passar: a
		// camada ja diz que este pedido e passageiro, e quem decide o que vem depois e o
		// `AudioDirector.AoTerminar`, sozinho. Fora de combate o que vem depois e o silencio (*"no
		// momento q ela acabar N TOCA MAIS NADA"*); com a tag de combate de pe o que vem depois e a
		// trilha de batalha de volta (*"VOLTA PRA MUSICA DE COMBATE"*). Nenhuma das duas e decidida
		// aqui -- daqui so sai o pedido.
		// =========================================================================================
		//
		// ============================ E A CAMADA SAI DA CENA, NAO DE UM PARAMETRO ============================
		// Cena SEM FORMA e a furia, e o DM poe o tema dela num canal proprio, ABAIXO do de transformacao:
		// `emit_TransformMusic` corta o canal de raiva antes de tocar (*"a transformation always wins"*,
		// `BattleMusic.dm:133`) e `emit_RageMusic` nem comeca se um tema de forma estiver no ar (`:148`).
		//
		// Isso e exatamente `Camada.Raiva < Camada.Transformacao` -- a hierarquia do `AudioDirector` ja
		// faz as duas coisas (a de cima interrompe, a de baixo fica de sobreaviso), e o `duck` do combate
		// e o mesmo `Raiva > Combate`. Nao ha canal novo nem `if` de audio; ha uma pergunta.
		//
		// DERIVADA DE `_forma` E NAO UM CAMPO DA CENA: "que canal esta faixa usa" seria a MESMA
		// informacao que "esta cena tem forma?", escrita duas vezes -- e o dia em que as duas
		// discordassem daria o tema da furia por cima de uma transformacao, calado.
		// ==============================================================================================
		if (_cena.Musica.Length > 0)
			AudioDirector.Instance?.Musica($"res://Assets/Sounds/Music/{_cena.Musica}",
										   _forma == null && !DemonEvoluindo ? AudioDirector.Camada.Raiva
														  : AudioDirector.Camada.Transformacao,
										   $"cinematica `{NomeDaCena()}` comecou");
	}

	// ======================================================================================
	//  AS PEDRAS QUE SOBEM DO CHAO -- `EliteGroundGrind` / `SSj2GroundGrind`
	//  (`Code/Ascension.dm:40` e `:77`) e o `lssj_transform_buildup`
	//  (`Code/Modules/Skills/Buffs/racial/lssjbuff.dm:465`).
	// ======================================================================================
	//
	// ============================ A ARTE DO BYOND, E NAO CACOS DESENHADOS ============================
	// Isto era um `GpuParticles2D` com a textura feita em codigo -- `Image.CreateEmpty(3, 4)` pintada
	// de marrom, 26 retangulos de 3x4 px subindo com gravidade. O dono: "nas cinematicas e pra tirar
	// o efeito de pedras levitando em particulas, ficou mt feio, prefiro usar o proprio rising rocks
	// .png q era usado no byond em tiles aleatorios perto do personagem".
	//
	// E ele esta certo pelo MESMO motivo que a aura grande e sprite e nao shader: no DM isto nunca
	// foi particula. `createDustmisc(T, 2)` poe um `/obj/meff/Rising` -- um icone de 32x32 com quatro
	// quadros (`Code/Modules/CombatMechanics/combat_effects/dusts.dm:203-208`) -- EM CIMA DE UM TURF,
	// e e o turf que da o alinhamento. Os `for(var/turf/T in view(N,src))` do `GroundGrind` sorteiam
	// TILES, nao pixels.
	//
	// O QUE SE PERDE: o espalhamento continuo da particula e a fisica dela (subir e cair). O que se
	// ganha: o desenho de verdade e a grade. Pedra nascendo a meio tile de distancia da grade le como
	// bug -- e era assim que a caixa de emissao de 68x12 px espalhava os cacos.
	// ==========================================================================================

	/// <summary>
	/// A FOLHA DAS PEDRAS. **O `.tres`, e NAO o `.png`** -- mesma regra da aura grande logo acima: o
	/// arquivo e uma FOLHA de 4 quadros de 32x32 (128x32 no total), e um `Sprite2D` com o PNG poria
	/// a folha inteira na tela.
	///
	/// `internal` porque a bancada confere ESTE caminho, e nao uma copia dele: com a string escrita
	/// duas vezes, trocar a arte de lugar deixaria o `--diagforma` provando que um arquivo que o jogo
	/// nao usa mais continua importado -- verde, e medindo nada.
	/// </summary>
	internal const string CaminhoDasPedras = "res://Assets/Sprites/Decor/Rising Rocks.tres";

	// ======================================================================================
	//  O CHAO SOLTO -- e ele e um ESTADO DA CENA, nao um acontecimento dela
	// ======================================================================================
	// ============================ O QUE O DONO PEDIU, E O QUE ELE TINHA ============================
	//   * *"deveria ter mais `rising rocks.png` q ficariam do INICIO AO FIM em todas as
	//     transformacoes"*;
	//   * *"aumente a area q o jogo pode spawnar esse efeito de rising rock, pq ta mt perto do
	//     personagem e dura mt pouco"*.
	//
	// MEDIDO ANTES DE MEXER: a pedra era uma leva de 10 disparada pelo bit `Efeito.PedrasSubindo`,
	// num retangulo de 3x2 tiles, viva 2,4 ou 3,6 s. Das 32 cenas, ONZE nao levantavam nenhuma; a do
	// SSJ1 tinha pedra em 13,1% do tempo e a melhor de todas em 46,5%.
	//
	// ============================ E A CULPA ERA DA FORMA, NAO DOS NUMEROS ============================
	// Um bit de beat so sabe dizer INSTANTE. "Do inicio ao fim" com beats seria escrever um beat de
	// pedra a cada dois segundos em trinta e duas cenas -- e a versao ENCURTADA multiplica os
	// instantes por `k`, entao a densidade mudaria sozinha entre as duas versoes da MESMA cena.
	//
	// Entao a pedra virou o que o <see cref="Cinematicas.PiscaCabelo"/> ja tinha virado antes dela:
	// um estado, com o tocador contando o tempo. Nem beat pra escrever, nem beat pra esquecer.
	//
	// ============================ TODO NUMERO DAQUI E DO DM ============================
	// E nao e coincidencia: o original ja fazia isto por fora do roteiro. `SSJCinematic.dm:28-31`
	// varre o `view()` inteiro e, em cada tile, `if(prob(15)) spawn(rand(10,150)) createDustmisc(T,2)`
	// -- 15% do chao, com atraso de 1,0 a 15,0 s --, e cada `/obj/meff/Rising` vive
	// `spawn(rand(100,400))` = 10 a 40 s (`dusts.dm:203-208`). Ou seja: um fundo que ENCHE ao longo
	// da cena e fica. O port tinha copiado o sprite e jogado fora o comportamento.
	// ==============================================================================================

	/// <summary>
	/// QUANTO DO CHAO A VISTA FICA SOLTO -- o `prob(15)` de `SSJCinematic.dm:31` e `SSJ2Cinematic.dm:13`,
	/// literal.
	///
	/// E uma FRACAO e nao um numero de pedras de proposito: quem multiplica e a quantidade de tiles
	/// que a camera mostra (ver <see cref="MontarOChaoSolto"/>), entao a densidade na TELA e a mesma
	/// em qualquer zoom. Um "17 pedras" cravado aqui daria chao vazio no zoom 2 e chao de pedra no 6.
	///
	/// (O SSJ3 do DM usa `prob(20)`, mas sobre `view(24)` -- 2401 tiles, ~480 pedras. Aquilo e a
	/// escala do BYOND, nao a nossa; o 15 e o numero das duas cenas que todo mundo ve.)
	/// </summary>
	internal const double FracaoDoChaoSolto = 0.15;

	/// <summary>
	/// ATE QUANDO A LEVA INICIAL TERMINA DE NASCER -- o teto do `spawn(rand(10,150))` de
	/// `SSJCinematic.dm:31`, que sao 15,0 s.
	///
	/// A pedra NAO nasce toda no primeiro quadro, e isso e do original: la o chao vai se soltando
	/// enquanto o poder sobe. Dezessete pedras aparecendo juntas em `_t = 0` leriam como um piscar.
	///
	/// E ele e um TETO e nao o prazo: quem manda e o <see cref="Cinematica.SegundosPreso"/> (o chao
	/// tem que estar todo solto quando a forma fica, que e quando a cratera cai). O teto so existe
	/// pro SSJ3, cujos 140 s de prazo deixariam a tela quase vazia pelos primeiros dois minutos.
	/// </summary>
	internal const double EnchimentoMaximo = 15.0;

	/// <summary>
	/// QUANTO UMA PEDRA VIVE -- `spawn(rand(100,400))` em `dusts.dm:207`, que sao 10,0 a 40,0 s.
	///
	/// ANTES ERAM 2,4 ou 3,6 s (dois ou tres ciclos da folha), e era daqui que saia o *"dura mt
	/// pouco"* do dono: quatro a onze vezes menos que o original. O encurtamento foi nosso e o
	/// numero certo sempre esteve no DM.
	/// </summary>
	internal const double VidaMinima = 10.0, VidaMaxima = 40.0;

	/// <summary>
	/// O RETANGULO DO SORTEIO, EM TILES (meia-largura e meia-altura) -- e ele e MEDIDO, nao escrito.
	///
	/// ============================ POR QUE ELE DEIXOU DE SER CONSTANTE ============================
	/// Era `3 x 2` cravado, com a justificativa certa e a conta feita a mao: "no zoom padrao cabem ~6
	/// tiles pra cada lado na horizontal e ~3,4 na vertical". O dono reclamou do resultado (*"ta mt
	/// perto do personagem"*), e com razao -- o retangulo era METADE do que a camera mostra.
	///
	/// Refazer a conta a mao daria o mesmo defeito com outro numero. Agora a pergunta e feita a
	/// CAMERA: o sorteio cobre todo tile que ela toca, nem um a mais. O que esta fora da tela e
	/// efeito pago e nao visto; o que esta dentro e o pedido do dono, e os dois lados se resolvem
	/// sozinhos em qualquer zoom, em qualquer janela.
	/// ========================================================================================
	/// </summary>
	private int _alcanceX = 3, _alcanceY = 2;

	/// <summary>
	/// OS TILES CANDIDATOS -- todo o retangulo MENOS o que o corpo desenha por cima.
	///
	/// POR INSTANCIA, e nao mais estatico: os dois numeros que o montam mudam de cena pra cena (a
	/// camera, la em cima; e o TAMANHO DO BONECO, aqui). Uma pedra de 32x32 embaixo de quem esta se
	/// transformando fica escondida pelo sprite -- efeito pago e nao visto, e ainda ocupando uma vaga.
	///
	/// O BURACO SAI DA FOLHA DO CORPO (`CharacterVisual.TamanhoDoQuadro`) e nao de um "1 tile"
	/// escrito: num boneco de 32 ele da exatamente a celula dos pes, que e o que valia antes; num
	/// macaco de 96 ele da 3x3, que e o que sempre devia valer. Cravar 1 aqui seria a mentira que
	/// este arquivo ja pagou caro duas vezes (`AuraObject.dm`, `SpriteDeAura.AncoraPara`).
	/// </summary>
	private Vector2I[] _tilesEmVolta = [];

	/// <summary>Quantas pedras ficam vivas ao mesmo tempo. Ver <see cref="MontarOChaoSolto"/>.</summary>
	private int _alvoDePedras;

	/// <summary>De quanto em quanto tempo nasce uma. Ver <see cref="MontarOChaoSolto"/>.</summary>
	private double _intervaloDePedra = 1.0;

	/// <summary>Quando nasce a proxima. Tempo de cena.</summary>
	private double _proximaPedra;

	/// <summary>
	/// A CELULA DO CHAO QUE SE SOLTA, congelada no comeco da cena.
	///
	/// O chao que quebra e o chao ONDE A TRANSFORMACAO ACONTECEU. Perguntar a posicao do corpo a cada
	/// nascimento parece igual (o corpo esta preso), mas nao e: o `Devolver` solta o jogador no beat
	/// que assume, e a cauda da cena ainda dura ate 2,2 s -- pedra nascendo em volta de quem ja saiu
	/// andando e pedra perseguindo o dono, que e o mesmo defeito que fez o `_pedrasRaiz` ser `TopLevel`.
	/// </summary>
	private Vector2I _celulaDoChao;

	private SpriteFrames? _framesDaPedra;

	/// <summary>
	/// Uma pedra viva: o node, a CELULA que ela ocupa, quando ela APARECE e quando ela morre.
	///
	/// A celula esta aqui porque ela precisa ser DEVOLVIDA na morte -- ver <see cref="_ocupadas"/>.
	/// </summary>
	private readonly record struct PedraViva(AnimatedSprite2D No, Vector2I Celula, double Nasce, double Morre);

	private readonly List<PedraViva> _pedras = [];

	/// <summary>
	/// AS CELULAS QUE JA TEM PEDRA. Uma por tile, e o teto de populacao sai daqui de graca.
	///
	/// Antes o "sem repetir" valia dentro de UMA leva (a sacola de tiles livres do sorteio). Com a
	/// pedra virando estado, as levas acabaram: agora as pedras nascem uma a uma ao longo da cena
	/// inteira, e duas nascidas com trinta segundos de diferenca cairiam no mesmo tile sem que
	/// ninguem visse -- desenhadas uma sobre a outra, o efeito perde uma pedra e paga por duas.
	/// </summary>
	private readonly HashSet<Vector2I> _ocupadas = [];

	/// <summary>
	/// MEDE O CHAO QUE VAI SE SOLTAR -- area, populacao e cadencia. Uma vez, no `_Ready`.
	///
	/// ============================ A AREA E O QUE A CAMERA TOCA ============================
	/// `GetViewportRect().Size / zoom` sao os pixels de MUNDO que cabem na tela; metade disso pra
	/// cada lado, dividido pelo tile, e o retangulo. `CeilToInt` e de proposito: o tile da borda
	/// aparece pela metade, e meia pedra na beirada e melhor que uma faixa de chao intocado exatamente
	/// onde a tela acaba.
	///
	/// SEM CAMERA (bancada headless antes do mundo montar) cai no zoom da configuracao, que e o que o
	/// jogador escolheu -- e nao um "3" escrito aqui, que mentiria pra quem joga em 2 ou em 6.
	///
	/// ============================ A POPULACAO SAI DA AREA, E NAO O CONTRARIO ============================
	/// <see cref="FracaoDoChaoSolto"/> vezes os tiles candidatos. Assim a densidade NA TELA nao muda
	/// com o zoom nem com o tamanho da janela: quem afasta a camera ve mais chao e mais pedra, na
	/// mesma proporcao.
	///
	/// ============================ E A CADENCIA SAI DO RELOGIO DA CENA ============================
	/// A leva enche ate o <see cref="Cinematica.SegundosPreso"/> -- o instante em que a forma fica e a
	/// cratera cai --, porque e ai que o chao tem que estar no seu pior. Com o teto do DM
	/// (<see cref="EnchimentoMaximo"/>) por cima, que e quem impede os 140 s do SSJ3 de virarem dois
	/// minutos de tela quase vazia.
	/// ================================================================================================
	/// </summary>
	private void MontarOChaoSolto()
	{
		const int T = ZoneCollision.TileSize;

		float zoom = GetViewport()?.GetCamera2D() is { } cam && cam.Zoom.X > 0.01f
			? cam.Zoom.X
			: Math.Max(1, Boot.Config.Zoom);
		// (2026-11-16, o pedido 236) NA CUTSCENE A CAMERA ABRE UM DEGRAU (o plano aberto do anel e da virada): o chao solto mede a tela
		// DESSE plano, senao as beiradas dele ficariam sem pedra nenhuma -- a area e medida uma vez so, aqui.
		if (TemCutscene()) zoom = Math.Min(zoom, Cutscene.Zoom(Cutscene.Enquadre.Aberto, Boot.Config.Zoom, Settings.ZoomMin));
		Vector2 meiaVista = GetViewportRect().Size / (2f * zoom);
		_alcanceX = Math.Max(1, Mathf.CeilToInt(meiaVista.X / T));
		_alcanceY = Math.Max(1, Mathf.CeilToInt(meiaVista.Y / T));

		// A CELULA DOS PES, e nao a do centro do sprite. A origem do corpo fica no meio dele e o
		// `MoveRules.FeetOffsetY` e o desconto que poe a caixa no chao -- o MESMO que o `Plantar`
		// (cratera, fumaca) ja usa. Sem ele, com o corpo perto da borda de cima de um tile, o chao
		// inteiro sai deslocado uma celula pra cima.
		Vector2 pes = _alvo.GlobalPosition + new Vector2(0, MoveRules.FeetOffsetY);
		_celulaDoChao = new Vector2I(Mathf.FloorToInt(pes.X / T), Mathf.FloorToInt(pes.Y / T));

		// ============================ O BURACO DO CORPO, MEDIDO DA FOLHA ============================
		// O boneco desenha um quadrado de `lado` px com a BASE na linha dos pes (e por isso o retangulo
		// sobe de `pes.Y - lado` ate `pes.Y`) -- a mesma ancoragem que o `CharacterVisual` usa pra
		// alinhar o macaco de 96 pelo pe em vez de pelo centro.
		//
		// Um boneco de 32 da exatamente a celula dos pes, que e o que valia antes. O de 96 da 3x3.
		float lado = CharacterVisual.TamanhoDoQuadro(
			_alvo.GetNodeOrNull<CharacterVisual>("Visual")?.FolhaDoCorpo).X;
		if (lado <= 0) lado = T;
		var corpo = new Rect2(pes.X - lado * 0.5f, pes.Y - lado, lado, lado);

		var l = new List<Vector2I>();
		for (int dx = -_alcanceX; dx <= _alcanceX; dx++)
			for (int dy = -_alcanceY; dy <= _alcanceY; dy++)
			{
				// A CELULA DOS PES SAI SEMPRE, mesmo que o retangulo do corpo nao a pegue: com os pes
				// exatamente na borda de duas celulas, `Floor` cai numa e o retangulo cobre a outra.
				if (dx == 0 && dy == 0) continue;
				var centro = new Vector2((_celulaDoChao.X + dx + 0.5f) * T, (_celulaDoChao.Y + dy + 0.5f) * T);
				if (corpo.HasPoint(centro)) continue;
				l.Add(new Vector2I(dx, dy));
			}
		_tilesEmVolta = [.. l];

		_alvoDePedras = Mathf.RoundToInt(_tilesEmVolta.Length * FracaoDoChaoSolto);

		double janela = Math.Min(Math.Max(_cena.SegundosPreso, 0.1), EnchimentoMaximo);
		_intervaloDePedra = janela / Math.Max(1, _alvoDePedras);
		_proximaPedra = 0;
	}

	/// <summary>
	/// FAZ NASCER UMA PEDRA, se houver tile livre e tempo de cena pra ela viver.
	///
	/// O sorteio e de TILE e o desenho e ALINHADO A GRADE: o quadro tem exatamente
	/// <see cref="ZoneCollision.TileSize"/> de lado, entao o centro do sprite no centro da celula faz
	/// a pedra COBRIR o tile -- que e o que o `new/obj/meff/Rising(T)` do BYOND faz de graca, porque
	/// la o obj herda a posicao do turf.
	/// </summary>
	/// <param name="naMarra">
	/// Bancada: ignora o prazo da cena. Ver <see cref="SoltarPedrasDeTeste"/> -- a checagem do macaco
	/// enche o chao DEPOIS de rodar a cena inteira, e sem isto o "o maquinario funciona" mediria o
	/// relogio no fim em vez de medir a folha.
	/// </param>
	/// <returns>Verdadeiro se nasceu.</returns>
	private bool NascerPedra(bool naMarra = false)
	{
		if (_framesDaPedra is not { } frames || frames.GetAnimationNames().Length == 0) return false;
		if (_tilesEmVolta.Length == 0 || _ocupadas.Count >= _tilesEmVolta.Length) return false;

		string anim = frames.GetAnimationNames()[0];
		double ciclo = DuracaoDoCiclo(frames, anim);
		const int T = ZoneCollision.TileSize;

		// ============================ PEDRA QUE NAO CABE NA CENA NAO NASCE ============================
		// Com a vida do DM (10 a 40 s) e cenas de 4,6 a 143 s, quem nao tem nem UM ciclo da folha pela
		// frente nem chega a nascer: uma pedra que aparecesse a meio segundo do fim seria um piscar.
		//
		// Efeito colateral desejado: no ultimo ciclo da cena a populacao para de se repor, e o chao
		// assenta sozinho junto com a poeira da cratera.
		// ==========================================================================================
		double sobra = naMarra ? VidaMaxima : _cena.Segundos - _t;
		if (sobra < ciclo) return false;

		// ============================ A VIDA, E OS DOIS CORTES DELA ============================
		// A DO DM: `spawn(rand(100,400))` = 10,0 a 40,0 s (`dusts.dm:207`). Antes eram 2,4 ou 3,6 s --
		// quatro a onze vezes menos --, e era dai que saia o *"dura mt pouco"* do dono.
		//
		//  1. CICLOS INTEIROS: a pedra some no FIM da animacao e nao no meio dela. O ultimo quadro da
		//     folha e o fim do movimento, e cortar antes le como a pedra sendo apagada.
		//  2. E NUNCA ALEM DA CENA: o `QueueFree` da cena leva as pedras junto (e essa limpeza e o que
		//     fecha os caminhos de saida -- ver `_pedrasRaiz`), entao uma vida maior que o que resta
		//     nao existe, ela so nao seria cumprida.
		//
		// O CORTE 2 VEM DEPOIS DO 1 e engole os ciclos, de proposito: quando ele morde, a pedra morre
		// no MESMO instante em que a cena inteira some da tela -- e ai nao ha meio-movimento pra
		// ninguem ver. Cortar em ciclo inteiro tambem aqui deixaria as cenas curtas (4,6 s) com o
		// ultimo segundo e meio sem uma pedra na tela, que e o contrario do que o dono pediu.
		// ==================================================================================
		double vidaCrua = VidaMinima + GD.Randf() * (VidaMaxima - VidaMinima);
		double vida = Math.Min(Math.Max(1, (int)(vidaCrua / Math.Max(0.01, ciclo))) * ciclo, sobra);

		ZoneCollision? mapa = Mundo()?.Colisao;

		// SORTEIO SEM REPOSICAO, agora com memoria: `_ocupadas` guarda as celulas que ja tem pedra pela
		// cena inteira, e nao so dentro de uma leva. Ver o campo.
		//
		// `GD.Randi` E O SORTEIO DO CLIENTE. Aleatoriedade nao entra no Core -- a cena e do cliente e
		// nao viaja pela rede, entao duas maquinas assistindo a mesma transformacao veem pedras em
		// tiles diferentes, e isso nao e defeito: e a mesma licenca que o `Plantar` ja toma.
		//
		// TENTATIVAS LIMITADAS pelo numero de candidatos: com o chao quase cheio, sortear ate achar um
		// livre seria um laco sem teto no meio do `_Process`.
		for (int tentativa = 0; tentativa < _tilesEmVolta.Length; tentativa++)
		{
			Vector2I off = _tilesEmVolta[(int)(GD.Randi() % (uint)_tilesEmVolta.Length)];
			if (!_ocupadas.Add(off)) continue;

			int tx = _celulaDoChao.X + off.X, ty = _celulaDoChao.Y + off.Y;

			// PEDRA NAO SAI DE DENTRO DE PAREDE. `if(T && !T.density)` -- `lssjbuff.dm:471`. Sem
			// mapa (bancada, zona ainda carregando) nao ha o que checar e a pedra vai assim mesmo.
			//
			// A CELULA FICA MARCADA MESMO ASSIM: ela e um lugar onde nao vai nascer pedra nunca, e
			// devolve-la a sacola faria o sorteio insistir na mesma parede a cena inteira.
			//
			// (2026-11-17, o pedido 237) ...E O SORTEIO SEGUE PRO PROXIMO TILE: a parede sorteada nao gasta a vez da pedra. Gastava
			// (era um `return false`), e a vez so voltava um intervalo depois: perto de parede e de agua o chao enchia mais devagar
			// do que a cadencia promete, e duas paredes seguidas no comeco deixavam a cena 1,5 s sem pedra nenhuma (medido na
			// `--diagcena`, o `ssg` nascido na Terra: pedra em 92% dos quadros, contra o "do inicio ao fim" do dono).
			if (EhParedeDoChaoSolto(mapa, tx, ty))
			{
				if (ParedeGastaAVezDeTeste) return false;
				continue;
			}

			var p = new AnimatedSprite2D
			{
				SpriteFrames = frames,
				Animation = anim,
				// CENTRO DO SPRITE NO CENTRO DA CELULA -- ver o `+ 0.5f`, que e a mesma conta do
				// `GeradorDeTerreno.PontoDeNascimento`. Alinhar pelo canto poria meia pedra em cada
				// um de dois tiles.
				Position = new Vector2((tx + 0.5f) * T, (ty + 0.5f) * T),
				// ============================ SOBRE O CHAO, SOB OS CORPOS ============================
				// A ordem do BYOND: `OBJ_LAYER` fica ACIMA de `TURF_LAYER` e ABAIXO de `MOB_LAYER`.
				// Aqui: chao das zonas em -2 (ver os `.tscn` de `Assets/Maps`) e decalques em -2 (ver
				// `Decalques._Ready`); os atores em 0. Entao -1 e o degrau do meio, e e o mesmo que a
				// aura grande usa.
				//
				// ABSOLUTO (`ZAsRelative = false`) porque senao a pedra herdaria o `ZIndex = 90` desta
				// cena e desenharia POR CIMA do personagem -- tapar o corpo justo no unico momento em
				// que o jogador para pra olhar pra ele.
				ZIndex = -1,
				ZAsRelative = false,
				TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
				// NASCE INVISIVEL: quem a acende e o `TocarPedras`, na hora marcada logo abaixo.
				Visible = false,
			};
			_pedrasRaiz.AddChild(p);

			// UM PINGO DE ATRASO, e ele e o `if(prob(20)) sleep(1)` que o DM tem dentro da varredura
			// (`Ascension.dm:42`). O escalonamento GRANDE nao mora mais aqui -- ele e a cadencia da
			// cena inteira (ver `MontarOChaoSolto`); este resto so tira as pedras do compasso exato do
			// intervalo, que a olho vira ritmo de metronomo.
			double nasce = _t + GD.Randf() * 0.2;

			_pedras.Add(new PedraViva(p, off, nasce, nasce + vida));
			return true;
		}
		return false;
	}

	/// <summary>
	/// ESTE TILE DO CHAO SOLTO E PAREDE? O mapa da zona responde; sem mapa (bancada, zona ainda carregando) nada e parede.
	/// O <see cref="MetadeDoChaoEParedeDeTeste"/> e o palco da `--diagcena`.
	/// </summary>
	private static bool EhParedeDoChaoSolto(ZoneCollision? mapa, int tx, int ty) =>
		(mapa != null && mapa.BlockedCell(tx, ty)) || (MetadeDoChaoEParedeDeTeste && ((tx + ty) & 1) == 0);

	/// <summary>
	/// PALCO DE BANCADA (`--diagcena`): os tiles de soma par -- metade do chao, em xadrez -- contam como parede pro chao solto.
	/// E o chao de beira de agua e de cidade posto de proposito, em qualquer berco. Falso em jogo, sempre.
	/// </summary>
	internal static bool MetadeDoChaoEParedeDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (bancada `--diagcena`): a parede sorteada volta a gastar a vez da pedra -- o jogo de antes do pedido 237.
	/// Lido pelo <see cref="NascerPedra"/>. Falso em jogo, sempre.
	/// </summary>
	internal static bool ParedeGastaAVezDeTeste;

	/// <summary>
	/// QUANTO DURA UMA VOLTA DA FOLHA, LIDO DO `.tres` -- e nao "1,2 s" escrito aqui.
	///
	/// Hoje sao 4 quadros de peso 3 a 10 fps = 1,2 s. Trocar a arte (mais quadros, outra velocidade)
	/// nao pode obrigar ninguem a lembrar deste arquivo: o numero cravado envelheceria calado e as
	/// pedras passariam a sumir no meio da animacao de novo.
	/// </summary>
	private static double DuracaoDoCiclo(SpriteFrames f, string anim)
	{
		double fps = f.GetAnimationSpeed(anim);
		if (fps <= 0) return 1.0;
		double soma = 0;
		for (int i = 0; i < f.GetFrameCount(anim); i++) soma += f.GetFrameDuration(anim, i);
		return soma > 0 ? soma / fps : 1.0;
	}

	// (2026-12-16, o pedido 406) O ceu usa TocarTempestade, tal qual a estreia do SSJ1.
	// O vento e as pedras ficam no chao. A aura aos 16 s acelera a espiral.
	internal static (int Alcance, int Fase) AmbienteDoDemon(double t) =>
		t < 0 || t >= Cinematicas.EvolucaoDoDemon.SegundosPreso ? (0, 0) : t < 16 ? (9, 1) : (10, 2);

	// A queda sorteada continua onde caiu se estiver dentro da tomada. O ceu do SSJ1 nao usa este ajuste.
	internal static Vector2 EnquadrarRaioDoDemon(Vector2 queda, Vector2 centro, Vector2 tela, float zoom, float minimo, int ordem)
	{
		if (zoom <= 0 || tela.X <= 0 || tela.Y <= 0) return queda;
		Vector2 ponto = centro + queda * zoom;
		float faixa = Cutscene.AlturaDaFaixa + 24;
		if (ponto.X >= 36 && ponto.X <= tela.X - 36 && ponto.Y >= faixa && ponto.Y <= tela.Y - faixa) return queda;
		int lado = ordem % 2 == 0 ? -1 : 1;
		float espaco = (lado > 0 ? tela.X - centro.X : centro.X) / zoom;
		float distancia = Math.Clamp(espaco * (0.52f + 0.23f * Math.Abs(queda.Normalized().Y)), minimo, Cinematicas.RaioDoTremorCheio);
		return new Vector2(lado * distancia, 0);
	}

	// A boca do funil se alarga com a altura. As curvas de tras escurecem enquanto as da frente pegam luz.
	// A fase e local. Interromper uma cena nao altera outra.
	private const string VentoDoDemon = """
		shader_type canvas_item;
		render_mode unshaded, blend_add;
		uniform vec4 cor : source_color;
		uniform float idade = 0.0;
		uniform float fase = 0.0;

		void fragment() {
			float h = 1.0 - UV.y;
			float tempo = idade * 13.0 + fase;
			float eixo = h * (0.12 * sin(tempo * 0.6 + 4.0 * h) + 0.17 * sin(fase));
			float raio = 0.09 + 0.58 * pow(h, 1.6);
			float x = UV.x * 2.0 - 1.0 - eixo;
			float mascara = smoothstep(0.0, 0.1, h) * (1.0 - smoothstep(0.63, 0.99, h));
			float ar = 0.0;
			float borda = 0.0;
			for (int i = 0; i < 3; i++) {
				float f = float(i);
				float a = h * (13.5 + 1.2 * f) - tempo + 2.0944 * f + 0.33 * sin(6.0 * h + fase);
				float frente = 0.5 + 0.5 * cos(a);
				float dist = abs(x - raio * (1.0 + f * 0.12) * sin(a));
				float fio = 0.028 + 0.056 * frente;
				float brilho = (0.18 + 0.82 * frente) * (1.0 - 0.24 * f);
				borda += brilho * (1.0 - smoothstep(fio * 0.25, fio, dist));
				ar += brilho * (1.0 - smoothstep(0.0, fio * 3.4, dist));
			}
			vec3 tom = mix(cor.rgb, vec3(1.0, 0.91, 1.0), min(borda, 1.0) * 0.67);
			COLOR = vec4(tom, COLOR.a * mascara * min(borda * 0.91 + ar * 0.39, 1.0));
		}
		""";

	private static Shader? _ventoDoDemon;
	private static ImageTexture? _quadDoDemon;
	private static ImageTexture QuadDoDemon()
	{
		if (_quadDoDemon != null) return _quadDoDemon;
		Image img = Image.CreateEmpty(32, 64, false, Image.Format.Rgba8);
		img.Fill(Colors.White);
		return _quadDoDemon = ImageTexture.CreateFromImage(img);
	}

	private static ShaderMaterial TintaDoVentoDoDemon(Color cor, float fase)
	{
		_ventoDoDemon ??= new Shader { Code = VentoDoDemon };
		var tinta = new ShaderMaterial { Shader = _ventoDoDemon };
		tinta.SetShaderParameter("cor", cor);
		tinta.SetShaderParameter("fase", fase);
		return tinta;
	}

	private readonly record struct Rajada(Node2D No, ShaderMaterial Tinta, Vector2I Celula, double Inicio);
	private readonly List<Rajada> _rajadas = [];

	private void RajadaDoDemon(Vector2 onde, Vector2I celula, bool surto, double atraso, float tamanho)
	{
		float escala = tamanho * (0.92f + 0.14f * GD.Randf()) * (surto ? 1.13f : 1);
		Color cor = _corAura.Lerp(new Color("d2acff"), surto ? 0.85f : 0.71f);
		var raiz = new Node2D { Position = onde, Visible = false, ZIndex = -1, ZAsRelative = false, Scale = Vector2.One * escala };
		var tinta = TintaDoVentoDoDemon(cor, GD.Randf() * Mathf.Tau);
		raiz.AddChild(new Sprite2D
		{
			Texture = QuadDoDemon(), Material = tinta, Position = new Vector2(0, -28), Scale = new Vector2(1.75f, 1),
		});
		raiz.AddChild(new Sprite2D
		{
			Texture = Fogo.Radial(24), Scale = new Vector2(1, 0.36f),
			Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add, LightMode = CanvasItemMaterial.LightModeEnum.Unshaded },
			Modulate = new Color(cor.R, cor.G, cor.B, 0.3f),
		});
		_chaoRaiz.AddChild(raiz);
		_ocupadas.Add(celula);
		_rajadas.Add(new(raiz, tinta, celula, _t + atraso));
	}

	private void PedraDoDemon(Vector2I off, Vector2 onde)
	{
		if (_framesDaPedra is not { } folha) return;
		var pedra = new AnimatedSprite2D
		{
			SpriteFrames = folha, Animation = "default", Visible = false, Position = onde,
			ZIndex = -1, ZAsRelative = false, TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
		};
		_pedrasRaiz.AddChild(pedra);
		_ocupadas.Add(off);
		double vida = VidaMinima + GD.Randf() * (VidaMaxima - VidaMinima);
		_pedras.Add(new PedraViva(pedra, off, _t, _t + vida));
	}

	// O chao inteiro e medido pelo plano aberto. No close a faixa de 3 a 10 tiles pode ficar TODA fora da tela.
	// Por isso tambem ha uma frente junto do Demon. Os pontos continuam no mundo depois que a camera muda.
	private void FrenteDoDemon(ZoneCollision? mapa, int segundo, bool surto)
	{
		const int T = ZoneCollision.TileSize;
		float zoom = Math.Max(1, _alvo.GetCanvasTransform().Scale.X);
		Vector2 meia = GetViewportRect().Size * 0.5f;
		float largura = Math.Clamp((meia.X - 16) / zoom - 20, 50, 128);
		float altura = Math.Max(22, (meia.Y - Cutscene.AlturaDaFaixa - 8) / zoom);
		float tamanho = Math.Clamp(altura / 51, 0.65f, 1);
		Vector2 centro = _alvo.GlobalPosition;
		int lado = segundo % 2 == 0 ? 1 : -1;
		float distancia = Mathf.Lerp(Math.Min(60, largura), largura, GD.Randf());
		float baseDoVento = altura * (0.35f + 0.5f * GD.Randf());
		for (int i = 0; i < 8; i++)
		{
			// Rodar os lados e as fileiras quando uma pedra, uma parede ou o vento anterior ocupa o ponto.
			float dx = (i < 4 ? -lado : lado) * ((i & 2) == 0 ? distancia : distancia > 77 ? 58 : largura);
			float dy = (i & 1) == 0 ? baseDoVento : baseDoVento - T;
			Vector2 onde = centro + new Vector2(dx, dy);
			int tx = Mathf.FloorToInt(onde.X / T), ty = Mathf.FloorToInt(onde.Y / T);
			Vector2I off = new Vector2I(tx, ty) - _celulaDoChao;
			if (_ocupadas.Contains(off) || EhParedeDoChaoSolto(mapa, tx, ty)) continue;
			RajadaDoDemon(onde, off, surto, 0.01, tamanho);
			break;
		}

		// As pedras da frente ocupam os intervalos ao redor dos pes. A figura e a aura ficam livres.
		if (segundo % 3 != 0) return;
		for (int i = 0; i < 4; i++)
		{
			int x = (i % 2 == 0 ? lado : -lado) * (i < 2 ? 1 : 3);
			int y = i >= 2 || segundo % 2 == 0 ? -1 : 1;
			Vector2I off = new(x, y);
			int tx = _celulaDoChao.X + x, ty = _celulaDoChao.Y + y;
			if (_ocupadas.Contains(off) || EhParedeDoChaoSolto(mapa, tx, ty)) continue;
			PedraDoDemon(off, new Vector2((tx + 0.5f) * T, (ty + 0.5f) * T));
			break;
		}
	}

	private void ChaoDoDemon()
	{
		const double vidaDoVento = 1.82;
		var (alcance, fase) = AmbienteDoDemon(_t);
		bool surto = fase == 2;
		for (int i = _rajadas.Count - 1; i >= 0; i--)
		{
			var r = _rajadas[i];
			double idade = _t - r.Inicio;
			if (alcance == 0 || idade >= vidaDoVento)
			{
				r.No.QueueFree();
				_ocupadas.Remove(r.Celula);
				_rajadas.RemoveAt(i);
				continue;
			}
			if (idade < 0) continue;
			r.No.Visible = true;
			float f = (float)(idade / vidaDoVento);
			r.Tinta.SetShaderParameter("idade", (float)(idade + 0.4 * Math.Clamp(_t - 16, 0, idade)));
			float luz = Math.Min(1, Math.Min(f * 5, (1 - f) * 3));
			r.No.Modulate = new Color(1, 1, 1, luz);
		}
		if (_t < _proximaPedra || alcance == 0 || _tilesEmVolta.Length == 0) return;
		int segundo = (int)_t;
		_proximaPedra = segundo + 1;
		bool ventoDistante = true;
		int alvo = (int)Math.Ceiling(_alvoDePedras * Math.Min(1, _proximaPedra / EnchimentoMaximo) * 0.5);
		const int T = ZoneCollision.TileSize;
		ZoneCollision? mapa = Mundo()?.Colisao;
		FrenteDoDemon(mapa, segundo, surto);
		for (int i = 0; i < _tilesEmVolta.Length && (ventoDistante || _pedras.Count < alvo); i++)
		{
			// O vento continua a distancia, inclusive para quem assiste de fora.
			int j = GD.RandRange(i, _tilesEmVolta.Length - 1);
			(_tilesEmVolta[i], _tilesEmVolta[j]) = (_tilesEmVolta[j], _tilesEmVolta[i]);
			Vector2I off = _tilesEmVolta[i];
			int distancia = Math.Max(Math.Abs(off.X), Math.Abs(off.Y));
			if (distancia < 3 || distancia > alcance || _ocupadas.Contains(off)) continue;
			int tx = _celulaDoChao.X + off.X, ty = _celulaDoChao.Y + off.Y;
			if (EhParedeDoChaoSolto(mapa, tx, ty)) continue;
			var onde = new Vector2((tx + 0.5f) * T, (ty + 0.5f) * T);
			if (ventoDistante)
			{
				RajadaDoDemon(onde, off, surto, GD.Randf() * 0.48, 0.8f);
				ventoDistante = false;
				continue;
			}
			if (GD.Randf() < (surto ? 0.06f : 0.05f)) PedraDoDemon(off, onde);
		}
	}

	internal static bool VentoDoDemonDeTeste()
	{
		var ar = TintaDoVentoDoDemon(Colors.White, 1);
		return ar.Shader?.Code == VentoDoDemon && ar.GetShaderParameter("fase").AsSingle() == 1;
	}

	/// <summary>
	/// FAZ NASCER, ACENDE E RECOLHE AS PEDRAS. Roda por quadro, junto com o resto da cena.
	///
	/// ============================ O RELOGIO DO CHAO INTEIRO MORA AQUI ============================
	/// Enquanto a cena roda: se falta pedra pro alvo e a hora da proxima chegou, nasce uma. E so.
	/// A mesma linha faz o ENCHIMENTO do comeco (a lista comeca vazia, entao nascem `_alvoDePedras`
	/// seguidas, uma a cada `_intervaloDePedra`) e a REPOSICAO do resto da cena (uma morreu, falta
	/// uma, nasce uma). Nao ha "modo de encher" e "modo de manter" pra sair de sincronia.
	///
	/// SEM `Tween` E SEM `SceneTreeTimer` de proposito: os dois so sabem chamar de volta por LAMBDA,
	/// e lambda nao da pra cancelar quando a cena morre antes da pedra (foi o que custou 19 assinaturas
	/// orfas por ciclo de relog nas telas). Aqui nao ha assinatura nenhuma pra vazar: a lista morre
	/// com o node, e o `QueueFree` da cena leva as pedras que ainda estiverem vivas.
	/// </summary>
	private void TocarPedras()
	{
		// O GATE E DA CENA E VEM DO CORE: `OChaoSeSolta` e falso so na linha do Oozaru, e por pedido
		// do dono (*"oozaru n tem esse efeito de rocks nem de particulas"*). Ver a propriedade la.
		if (DemonEvoluindo) ChaoDoDemon();
		else if (_cena.OChaoSeSolta)
			while (_pedras.Count < _alvoDePedras && _t >= _proximaPedra)
			{
				_proximaPedra += _intervaloDePedra;
				if (!NascerPedra()) break;
			}

		for (int i = _pedras.Count - 1; i >= 0; i--)
		{
			PedraViva p = _pedras[i];
			if (!IsInstanceValid(p.No)) { _pedras.RemoveAt(i); _ocupadas.Remove(p.Celula); continue; }
			// A CELULA VOLTA PRA SACOLA na morte: sem isto o chao encheria uma vez e nunca mais se
			// renovaria numa cena longa -- o SSJ3 tem 143 s e a pedra vive no maximo 40.
			if (_t >= p.Morre) { p.No.QueueFree(); _pedras.RemoveAt(i); _ocupadas.Remove(p.Celula); continue; }
			if (!p.No.Visible && _t >= p.Nasce) { p.No.Visible = true; p.No.Play(); }
		}
	}

	/// <summary>Quantas pedras estao vivas agora. Pra bancada.</summary>
	public int PedrasVivasDeTeste => _pedras.Count;

	/// <summary>Quantas deveriam ficar vivas ao mesmo tempo -- o teto de custo da cena. Pra bancada.</summary>
	public int AlvoDePedrasDeTeste => _alvoDePedras;

	/// <summary>Quantos tiles o sorteio alcanca (o teto ABSOLUTO: uma pedra por tile). Pra bancada.</summary>
	public int TilesDePedraDeTeste => _tilesEmVolta.Length;

	/// <summary>A meia-extensao do sorteio, em tiles. Pra bancada conferir que ela veio da camera.</summary>
	public Vector2I AlcanceDePedraDeTeste => new(_alcanceX, _alcanceY);

	/// <summary>Onde as pedras vivas estao, no mundo. Pra bancada medir o alinhamento a grade.</summary>
	public Vector2[] PedrasDeTeste =>
		[.. _pedras.Where(p => IsInstanceValid(p.No)).Select(p => p.No.GlobalPosition)];

	/// <summary>
	/// ENCHE O CHAO NA MARRA, sem esperar a cadencia. Pra bancada.
	///
	/// Ela existe pelo mesmo motivo de sempre: o zero da cena do Oozaru precisa ser uma ESCOLHA
	/// provada, e nao uma folha que nao carregou. Por isso ela pula o gate `OChaoSeSolta` -- e o
	/// unico caminho do arquivo que pula.
	/// </summary>
	public void SoltarPedrasDeTeste()
	{
		for (int i = 0; i < _alvoDePedras && NascerPedra(naMarra: true); i++) { }
	}

	public override void _Process(double delta)
	{
		// ============================ CENA ENCERRADA NAO VOLTA A CONTAR O TEMPO ============================
		// `QueueFree()` e ADIADO: o node so morre no FIM do quadro, e ate la ele continua sendo um objeto
		// valido, dentro da arvore, que qualquer um pode tocar de novo. Todos os tres caminhos de saida
		// daqui de baixo terminam em `QueueFree` + `return` -- e nenhum deles impedia a chamada SEGUINTE.
		//
		// Quem chama de novo e quem bombeia o relogio a mao dentro de um quadro so: a bancada roda a cena
		// inteira com `SetProcess(false)` + `_Process(0.1)` num laco, e a guarda dela (`IsInstanceValid`)
		// nunca vira falsa porque a liberacao ainda nao aconteceu. A cena que ja tinha acabado voltava a
		// somar `_t`, ultrapassava `Segundos + FolgaDoTeto` e o TETO passava a acusar de "presa pra
		// sempre" justamente a cena que terminou na hora certa -- 71 avisos por rodada, todos falsos.
		//
		// A rede continua onde estava e cega como era. O que muda e o que ela julga: cena que ainda esta
		// RODANDO. Uma cena morta nao tem como estar presa.
		// ============================================================================================
		if (_fim != FimDaCena.Rodando) return;

		// O ALVO PODE SUMIR NO MEIO (morreu, mudou de zona, deslogou). Soltar o corpo aqui tambem
		// nao e redundancia: sem isto, uma cena interrompida deixaria o jogador PARALISADO PRA
		// SEMPRE -- o pior defeito que este arquivo pode ter.
		if (!IsInstanceValid(_alvo)) { _fim = FimDaCena.AlvoSumiu; Soltar(); QueueFree(); return; }

		GlobalPosition = _alvo.GlobalPosition;
		_t += delta;
		if (EspiaoDePedaco != null) _marcaDoPedaco = Time.GetTicksUsec();

		// SOLTA O CORPO NA HORA MARCADA, e nao no fim da cena. O congelamento sai junto: nao faz
		// sentido o corpo voltar a andar e continuar sem animacao.
		// ============================ TETO QUE DISPARA DE VERDADE ============================
		// O dono: "ao me transformar ao apertar C duas vezes eu fico preso pra sempre e n consigo
		// andar". A soltura depende deste `_Process` chegar no prazo e do node morrer -- e QUALQUER
		// coisa que interrompa isso (a cena nao processar, o node nao ser liberado, um caminho de
		// saida que nao passe pelo `_ExitTree`) deixa o jogador travado PARA SEMPRE, porque hoje
		// TODA tecla passa pelo `SemComando`.
		//
		// "Preso pra sempre" nao pode ser um estado alcancavel. Este teto transforma o pior caso em
		// "preso alguns segundos a mais": passou da duracao da cena com folga, solta na marra e se
		// libera. Se ele disparar, e defeito -- e por isso avisa no log em vez de calar.
		// ================================================================================
		if (_t > _cena.Segundos + FolgaDoTeto)
		{
			// O ROTULO SAI DA CENA e nao da forma: `_cena.Forma` e o id quando ha forma e a string
			// vazia quando nao ha (a furia). Escrever `_forma.Id` aqui explodiria com `NullReference`
			// -- dentro do bloco que existe pra impedir que o jogador fique preso pra sempre.
			GD.PushWarning($"[transformacao] TETO: a cena de `{NomeDaCena()}` passou de "
						 + $"{_cena.Segundos + FolgaDoTeto:0.#}s sem terminar -- soltando na marra.");
			_tetos++;
			_fim = FimDaCena.Teto;
			Soltar();
			QueueFree();
			return;
		}

		if (_t >= _cena.SegundosPreso && !_soltou)
		{
			_soltou = true;
			Devolver();
			DestravarAPose();
		}
		// --- dispara os beats que venceram ---
		if (_poseTravada && _viradaDeRaiva > 0) AtualizarEnrage();

		Pedaco("antes dos beats");
		int beatsAntes = _proximo;
		while (_proximo < _cena.Beats.Length && _cena.Beats[_proximo].Em <= _t)
			Disparar(_cena.Beats[_proximo++]);

		// DEPOIS dos beats, e nao antes: uma leva solta neste quadro ja pode ter uma pedra com o
		// `Nasce` vencido (o sorteio permite atraso zero), e faze-la esperar o quadro seguinte pra
		// aparecer seria um quadro de nada no comeco do efeito.
		TocarPedras();
		Pedaco("as pedras");

		// A LUZ DA FUSAO, DEPOIS DOS BEATS PELO MESMO MOTIVO: o beat que a ACENDE tem que poder
		// pinta-la no proprio quadro em que ele vence. Ela sai de graca nas 39 cenas que nao a acendem
		// -- a primeira linha do metodo e um `if` contra nulo, e nada mais.
		TocarALuzDaFusao(delta);
		Pedaco("a luz da fusao");

		// (2026-10-25) AS ESTREIAS DIVINAS, DEPOIS DOS BEATS pelo motivo da luz da fusao: o beat que acende pinta no proprio quadro.
		TocarAEstreiaDivina(delta);
		Pedaco("a estreia divina");

		// (2026-11-16, o pedido 236) A CUTSCENE E A ESFERA, DEPOIS DOS BEATS pelo mesmo motivo: o beat que arma a esfera a desenha no quadro dele.
		// (2026-11-30, o pedido 269) ...e a frase do gesto ignorado, que conta o tempo dela pelo `delta` deste quadro.
		TocarACutscene(delta);
		Pedaco("a cutscene");

		// DEPOIS DOS BEATS TAMBEM, e o motivo aqui e o inverso do das pedras: o beat que ASSUME acende
		// o `ClaraoDeTela`, e um raio caindo no MESMO quadro tem que somar clarao POR CIMA dele em vez
		// de ser lavado por ele. Rodando antes, o unico instante da cena que o dono chama de climax
		// seria o unico em que a tempestade nao aparece.
		TocarTempestade();
		Pedaco("a tempestade");

		// ============================ O CABELO PISCANDO, ATE A FORMA FICAR ============================
		// DEPOIS dos beats pelo mesmo motivo das pedras: o beat que ARMA o piscar tem que poder trocar o
		// cabelo no proprio quadro em que ele vence, e nao no seguinte.
		//
		// E DEPOIS TAMBEM PORQUE O `Assumir` E UM BEAT: rodando antes, o quadro em que a forma fica
		// poderia acabar com o penteado da piscada por cima do que o `Assumir` acabou de vestir -- meio
		// segundo de base num personagem que ja e Super Saiyajin, no instante mais visto da cena.
		//
		// O SORTEIO E O `rand(3,10)` DO DM (`SSJCinematic.dm:13`), lido do Core -- ver
		// `Cinematicas.PiscadaMinima`.
		// ==========================================================================================
		if (_piscaLigada && _t >= _proximaPiscada
			&& _alvo.GetNodeOrNull<CharacterVisual>("Visual") is { } vp)
		{
			// PISCA ENTRE A FORMA E O QUE ESTAVA VESTIDO, e o segundo lado quase sempre e `null` (a
			// base). Nao e "entre o sufixo e o vazio": `null` no `VestirCabeloDaForma` e "sem forma
			// nenhuma", que desfaz sprite, tinta e rabo de uma vez -- inclusive nas formas que so
			// TINGEM (o SSG), onde piscar so o sufixo nao piscaria nada, porque o sufixo delas e vazio
			// dos dois lados.
			_piscando = !_piscando;
			vp.VestirCabeloDaForma(_piscando ? _forma : _vestido);
			_proximaPiscada = _t + Cinematicas.PiscadaMinima
							+ GD.Randf() * (Cinematicas.PiscadaMaxima - Cinematicas.PiscadaMinima);
		}
		Pedaco("a piscada do cabelo");

		// AS FOLHAS DA FORMA, PEDIDAS ANTES DE ALGUEM PRECISAR DELAS -- ver `AdiantarAsFolhasDaForma`. No primeiro
		// quadro em que nenhum beat disparou: o do nascimento e o do beat zero ja tem o que fazer.
		AdiantarAsFolhasDaForma(quadroCalmo: _proximo == beatsAntes);
		Pedaco("as folhas da forma adiantadas");


		// ============================ O TREMOR CONTINUO -- A CENA INTEIRA ============================
		// O dono: *"vamos fazer as transformacoes causarem camera shake do inicio ao fim sem ficar
		// parando, pq ta estranho ele tremendo e parando, tremendo e parando"*.
		//
		// O `Sacudir` e um IMPULSO: ele levanta `_tremor` e o `World` o derruba a
		// `Cinematicas.QuedaDoTremor` por segundo, ou seja um beat de forca 6 dura 0,75 s. Na cena do
		// SSJ3 sao 22 beats de tremor em 119,5 s -- 16,5 s de camera viva e 103 s de camera PARADA. E
		// exatamente o liga-desliga da queixa, e ele nao se conserta com mais beats: o buraco maior
		// tem 9,2 s (o vao de 10,0 s a 19,2 s), e enche-lo de solavancos seria trocar o entrecortado
		// pela camera sacudindo forte por dois minutos, que o dono tambem recusou.
		//
		// ENTAO O RUMOR VIROU O PISO, e os beats viraram os PICOS por cima dele. Reacender por quadro
		// num valor BAIXO e o que faz o piso: o `LevantarTremor` so SOBE (`if (forca <= _tremor)
		// return`), entao o pico de 6 desce sozinho ate os 1,6 e para ali em vez de morrer no zero --
		// nao ha como o rumor abafar um beat, nem como o beat apagar o rumor.
		//
		// ============================ ISTO ERA `if (_auraBaseAcesa)` ============================
		// So a cena do Oozaru acende a aura base (`Efeito.AuraBase` aparece em UM roteiro), entao o
		// rumor existia em 1 das 34 cenas e as outras 33 eram o liga-desliga inteiro. A condicao foi
		// DELETADA, e nao afrouxada: "a cena esta rodando" ja e a pergunta certa -- o `_Process`
		// inteiro so chega aqui enquanto `_fim == Rodando`, e a saida da cena deixa o `_tremor` cair
		// pelos 1,6/8 = 0,2 s da queda normal, que e o fim macio de que ela precisa.
		//
		// Quem decide a FORCA continua sendo o `PesoDoTremor`, pela distancia -- o dono: *"o camera
		// shake tb afeta todos no planeta"*. Quem esta longe sente o eco, nao o solavanco; quem esta
		// noutro planeta nao sente nada.
		// ==========================================================================================
		float pesoDoRumor = PesoDoTremor();
		if (pesoDoRumor > 0f)
			Mundo()?.Sacudir(Cinematicas.RumorDaCena, peso: pesoDoRumor,
							 queda: Cinematicas.QuedaDoTremor, cadencia: Cinematicas.CadenciaDoTremor);
		Pedaco("o rumor");

		// --- a chama da cena cresce e apaga ---
		if (_auraT >= 0)
		{
			_auraT += delta;
			// ============================ ELA DURA A CENA INTEIRA ============================
			// O dono: "a AuraBigcombined pode durar do inicio ao fim da cinematica". Isto era
			// `(1.0 - _auraT / 3.0)`: um decaimento cravado em TRES segundos, sem relacao nenhuma
			// com o tamanho da cena. Numa cinematica de 11 s (SSJ1) ou 35 s (SSJ3) a aura morria no
			// comeco e o resto da cena rodava sem ela.
			//
			// Agora sao dois fatores: sobe em ~0,33 s e SEGURA em 1, e o unico decaimento e o do
			// FIM -- os ultimos 0,8 s da cena. Assim ela acompanha qualquer cena, inclusive as que
			// ainda nao existem.
			// ============================================================================
			//
			// ============================ E O QUE APARECE E A FORCA, NAO O `Modulate` ============================
			// Esta linha escrevia `_auraGrande.Modulate`, e ela PAROU de funcionar no instante em que a
			// chama passou a ser uma `SpriteDeAura`: o `Aura.gdshader` ESCREVE `COLOR` inteiro no
			// fragmento, entao a modulacao do node e descartada -- a chama sairia opaca da primeira ao
			// ultimo quadro da cena, e a "aparicao" e o "apagar" simplesmente nao existiriam.
			//
			// Quem faz as duas coisas agora e a `forca` do shader (`c.a * forca`, ultima linha dele) --
			// o MESMO canal por onde a chama da carga ja pulsa. Nao ha caminho novo: ha o de sempre,
			// multiplicado pela curva da cena.
			// ================================================================================================
			double restante = _cena.Segundos - _t;
			float a = (float)(Mathf.Min(_auraT * 3.0, 1.0) * Mathf.Clamp(restante / 0.8, 0, 1));
			_auraGrande.Definir(true, _chamaDaCena.Cor, _chamaDaCena.Forca * a * 0.8f);
			_chamaGrande.Definir(true, _chamaDaCena.Cor, _chamaDaCena.Forca * a * 0.8f);
			// QUEM ESCALA E O PIVO (que esta nos pes), nao o sprite (que esta centrado no peito).
			// O CRESCIMENTO TEM TETO agora. Antes ele nao precisava: a aura morria aos 3 s e nunca
			// passava de 1,36x. Durando a cena inteira, um SSJ3 de 35 s chegaria a 5x -- a chama
			// engoliria a tela. Ela cresce nos primeiros 3 s e fica.
			_auraPivo.Scale = Vector2.One * (float)(1.0 + Mathf.Min(_auraT, 3.0) * 0.12);
		}
		Pedaco("a chama da cena");

		if (_proximo >= _cena.Beats.Length && _t > _cena.Segundos)
		{
			_fim = FimDaCena.Sozinha;
			DevolverACargaDoCorpo();   // (2026-10-19) no quadro em que a cena acaba, e nao no `_ExitTree` adiado -- ver la
			QueueFree();
		}
	}

	/// <summary>Rede de seguranca: sair da arvore por qualquer motivo solta o corpo.</summary>
	public override void _ExitTree() => Soltar();

	/// <summary>Desfaz TUDO o que a cena prendeu. Chamado de todo caminho de saida.</summary>
	private void Soltar()
	{
		// (2026-11-17, o pedido 236) A CUTSCENE SAI PRIMEIRO, antes de qualquer outro passo desta saida: a camera volta pro jogador e a
		// interface volta pra tela -- uma cena interrompida nao pode deixar a camera presa num enquadre, nem a tela sem painel. PRIMEIRO
		// porque a lista do que saiu da tela e ESTATICA: se um passo de baixo quebrasse antes de a cena devolver, o painel ficaria fora da
		// tela ate o jogo fechar. (As faixas e a esfera sao filhas da cena: saem da arvore com ela.) Ver `Transformacao.Cutscene.cs`.
		FecharACutscene();
		if (SaidaQuebradaDeTeste) return;
		Devolver();

		// A SILHUETA DE LUZ E O TERCEIRO EMPRESTIMO DESTA CENA, e ela volta em TODO caminho de saida
		// -- nao so no bom. Uma evolucao de bio interrompida (o teto, a troca de zona, a morte, o alvo
		// sumindo) deixaria a folha `bioto3` grudada no corpo pra sempre, e a unica saida seria
		// relogar. E, letra por letra, o defeito que o DM tem nas duas cinematicas nativas do bio.
		//
		// ELA SUBIU ACIMA DO CORTE DO ALVO INVALIDO porque ja pergunta sozinha se o alvo vive (ver la),
		// e porque a ordem do clímax do DM e essa: o contorno sai (`overlayList -= MORPH`) antes de a
		// aparencia nova entrar (`icon = ...`) -- `DNALabs.dm:614-617`. Quem entra depois e o `Virar`,
		// no fim deste metodo.
		ApagarSilhueta();
		ApagarPassagem();   // (2026-10-16) a metamorfose da saga do Majin, pela mesma regra da silhueta
		ApagarColadaDaCena();   // (2026-10-19) a aura vermelha do descontrole, pela mesma regra

		// E A LUZ DA FUSAO E O QUARTO EMPRESTIMO, pela mesma regra dos tres. Ver `ApagarALuzDaFusao`:
		// no fim BOM o ultimo estouro ja se apagou sozinho e tirar o node e formalidade; nos outros
		// tres fins (o teto, o alvo sumindo, o `_ExitTree`) a cena pode morrer NO MEIO de um estouro,
		// e sem esta linha o clarão sobreviveria a cena que o acendeu.
		ApagarALuzDaFusao();

		// (2026-10-25) E AS ESTREIAS DIVINAS, pela mesma regra: a coluna, o branco (com o painel e o plano do corpo), a galaxia e o fogo
		// saem em todo caminho de saida, e o preto segurado sai num instante. Ver `Transformacao.EstreiaDivina.cs`.
		ApagarAEstreiaDivina();

		// (2026-10-19) E A AURA DE CARGA VOLTA, pela mesma regra: a cena que a calou devolve em todo caminho de saida, e nao so no
		// bom. Ela pergunta sozinha se o alvo vive (ver `Transformacao.CargaDaCena.cs`).
		DevolverACargaDoCorpo();

		// ============================ O CORTE DO ALVO INVALIDO VIROU UM BLOCO ============================
		// Era um `return` no meio, e ele passou a ser caro: o <see cref="Virar"/> la embaixo PRECISA
		// rodar mesmo sem alvo -- e justamente quando o corpo sumiu (nocaute, morte, troca de zona) que
		// a aparencia pendurada nao pode ficar pendurada pra sempre. Um `return` aqui seria o unico
		// caminho de saida da cena que nao entrega o que ficou devendo.
		// ==========================================================================================
		if (IsInstanceValid(_alvo))
		{
			DestravarAPose();

			// ============================ O CABELO VOLTA PRO LADO CERTO DA PISCADA ============================
			// A cena pode morrer no meio de um piscar (o teto, a troca de zona, a morte, o alvo sumindo) --
			// e agora a janela e a cena INTEIRA, e nao o segundo e meio de antes. Metade dessas mortes
			// pegaria o boneco com o cabelo da forma que ele NAO assumiu, e ele ficaria assim ate o proximo
			// pacote de aparencia chegar.
			//
			// E a mesma regra do emprestimo da aura logo abaixo: quem acende, apaga -- em TODO caminho de
			// saida, e nao so no bom. O `Assumir` nao passa por aqui piscando (ele desliga a bandeira antes
			// de vestir), entao esta linha so roda quando a cena de fato foi interrompida.
			// ============================================================================================
			if (_piscaLigada)
			{
				_piscaLigada = false;
				_alvo.GetNodeOrNull<CharacterVisual>("Visual")?.VestirCabeloDaForma(_vestido);
			}

			// A AURA EMPRESTADA VOLTA TAMBEM. Sem isto, uma cena do Oozaru interrompida antes do
			// `Assumir` (o teto, a troca de zona, a morte) deixaria o jogador brilhando PARA SEMPRE
			// numa forma que ele nem chegou a assumir -- e a unica saida seria carregar e soltar o C.
			// E a mesma logica da tranca: quem empresta devolve em TODO caminho de saida, nao so no bom.
			if (_auraBaseAcesa)
			{
				_auraBaseAcesa = false;
				_alvo.GetNodeOrNull<Aura>("Aura")?.Apagar();
			}
		}

		// ============================ A VIRADA POR ULTIMO, E A ORDEM E REGRA ============================
		// Ela e a entrega do que estava pendurado (a aparencia nova), e no `Assumir` ela tambem e a
		// ultima linha -- pelo mesmo motivo. Aqui ela precisa vir DEPOIS das tres devolucoes acima: a do
		// piscar reescreve o CABELO, e a virada pode vestir o corpo inteiro (`World.VestirCorpoInteiro`,
		// que remonta as camadas). Virando antes, uma cena interrompida no meio de um piscar deixaria o
		// penteado intermediario da cena por cima da aparencia que acabou de chegar.
		// ==========================================================================================
		Virar();
	}

	/// <summary>
	/// A CENA ACENDEU A SILHUETA DE LUZ? Guardado pelo mesmo motivo do <see cref="_auraBaseAcesa"/>:
	/// so quem acendeu apaga. Sem o registro, o <see cref="Soltar"/> de uma cena QUALQUER (as 39 que
	/// nao acendem nada) apagaria a silhueta de uma cena do bio que estivesse rodando no mesmo corpo.
	/// </summary>
	private bool _silhuetaAcesa;

	/// <inheritdoc cref="_silhuetaAcesa"/>
	private void ApagarSilhueta()
	{
		if (!_silhuetaAcesa) return;
		_silhuetaAcesa = false;
		if (IsInstanceValid(_alvo))
			_alvo.GetNodeOrNull<CharacterVisual>("Visual")?.SilhuetaDeCena(null);
	}

	/// <summary>
	/// (2026-10-16) A CENA ACENDEU A PASSAGEM? Irma da <see cref="_silhuetaAcesa"/>, pelo mesmo motivo: so quem acendeu apaga -- o
	/// `Soltar` de uma cena qualquer nao pode apagar a metamorfose de outra que estiver rodando no mesmo corpo.
	/// </summary>
	private bool _passagemAcesa;

	/// <inheritdoc cref="_passagemAcesa"/>
	private void ApagarPassagem()
	{
		if (!_passagemAcesa) return;
		_passagemAcesa = false;
		if (IsInstanceValid(_alvo))
			_alvo.GetNodeOrNull<CharacterVisual>("Visual")?.EncerrarPassagem();
	}

	/// <summary>
	/// (2026-10-19) A CENA VESTIU A CAMADA DELA (`Cinematica.ColadaDaCena`)? Irma da <see cref="_silhuetaAcesa"/>, pelo mesmo motivo:
	/// so quem acendeu apaga, e em todo caminho de saida -- uma cena do descontrole interrompida nao pode deixar a aura vermelha da
	/// CENA grudada (a do ESTADO, quando o ki trava, e outra e quem a apaga e o servidor).
	/// </summary>
	private bool _coladaAcesa;

	/// <inheritdoc cref="_coladaAcesa"/>
	private void ApagarColadaDaCena()
	{
		if (!_coladaAcesa) return;
		_coladaAcesa = false;
		if (IsInstanceValid(_alvo))
			_alvo.GetNodeOrNull<CharacterVisual>("Visual")?.VestirColadaDaCena(null);
	}

	// ======================================================================================
	//  A LUZ DA FUSAO -- `FusionLight.png`, **UMA SO**, no ponto medio entre os dois corpos
	// ======================================================================================
	/// <summary>
	/// A FOLHA. `FusionLight.tres`: 128x128, **uma** animacao (`flick`, 7 quadros a 10 fps).
	///
	/// ============================ ERAM DUAS, E O DONO ESTAVA CERTO ============================
	/// *"na fusao o `FusionLight.png` n e um em cada personagem, e so UM efeito em cima dos dois
	/// personagens, atualmente sao 2 e fica estranho"*. Ele nao estava so descrevendo o gosto dele:
	/// estava descrevendo **o original**, e as duas linhas que decidem isso sao do DU
	/// (`Code/Combat/Skills/Ki/Fusion/_Fusion.dm:117` e `:119-127`):
	///
	///     spawn(1) FusionVFX(A)
	///     ...
	///     FusionVFX(mob/M)
	///         var/obj/vfx/fusion/O = new(M.loc)   //create a vfx obj
	///         O.transform *= 2                    //double its size
	///         CenterIcon(O)                       //Center the icon
	///         O.Play()
	///
	/// UM `new`, uma vez, com UM mob. Nao ha laco, nao ha `FusionVFX(B)`. O port nascia com o dobro
	/// da contagem e a METADE do tamanho -- os dois erros no mesmo efeito.
	///
	/// ============================ E LA NEM HA DOIS CORPOS NA HORA ============================
	/// No DU a luz acende DEPOIS de os dois entrarem no corpo fundido (`MoveFusees`,
	/// `_Fusion.dm:244-250`, faz `M.loc = src`): ela cobre UM corpo, no lugar onde estavam os dois.
	/// Aqui a cena roda ANTES da virada, com os dois ainda no mapa -- entao a unica luz vai pro
	/// **ponto medio** deles (ver <see cref="PontoMedioDaLuz"/>). Isso e desenho novo, e e a leitura
	/// menos errada do original: um clarao so, no lugar onde a fusao vai nascer.
	/// </summary>
	internal const string CaminhoDaLuzDaFusao = "res://Assets/Sprites/DU/VFX/FusionLight.tres";

	/// <summary>
	/// ACIMA DE TUDO. A cena ja e `ZIndex = 90` ABSOLUTO, e a luz precisa ficar por cima dos corpos.
	/// E o `layer = FLY_LAYER` do `obj/vfx` do DU (`Code/Misc/_vfx.dm:2`): FLY_LAYER e 5, acima do
	/// MOB_LAYER que e 4.
	///
	/// **ABSOLUTO tambem**: a luz e `TopLevel` (ela mora no ponto medio, e nao no corpo da cena), e
	/// node `TopLevel` nao herda transformacao -- com z relativo ela desenharia noutro balde.
	/// </summary>
	private const int ZDaLuzDaFusao = 95;

	/// <summary>
	/// ============================ A ESCALA E **2**, E ELA E DO DM ============================
	/// `O.transform *= 2` (`_Fusion.dm:121`). Nao e um numero escolhido pra caber: e o que o original
	/// faz, e o port simplesmente nunca escreveu `Scale` nenhum.
	///
	/// ============================ E COM O PUXAO ELA PASSOU A SOBRAR, MEDIDO NA FOLHA ============================
	/// A cena so comeca com os dois COLADOS -- <see cref="Jandirus.Core.Social.Fusao.TilesColados"/>,
	/// um tile: a Danca e a Namekuseijin ja exigem isso no convite e no aceite, e a Potara **anda com
	/// os dois ate isso valer** (`Fusao.PuxaOsCorpos`). O pior caso deixou de ser o portao do convite e
	/// passou a ser o vizinho de DIAGONAL: 45,25 px entre centros.
	///
	/// Com a luz no MEIO, cobrir os dois pede um nucleo opaco de raio `d/2 + 16` (16 = meio boneco) --
	/// ou seja **38,6 px**. Medidos os 7 quadros da folha, o nucleo 100% solido vai de 37 a 51 px na
	/// escala 1 (o pico e o quadro 3), e portanto de **74 a 102 px na escala 2**:
	///
	///     escala 1 -> cobre os dois colados em todos os quadros do meio, com pouca folga no q1
	///     escala 2 -> cobre com quase TRES vezes o raio necessario
	///
	/// Ou seja o `transform *= 2` deixou de ser a coisa que faz o efeito funcionar e voltou a ser o
	/// que ele e no original: o tamanho do clarao. **A folga e proposital** -- o dono pediu o clarao
	/// *"cobrindo ambos"*, e cobrir com sobra e o que faz a leitura "dois corpos -> clarao -> um corpo
	/// branco" existir.
	///
	/// ============================ E ESTICAR NAO BORRA, PORQUE ELA E INTEIRA ============================
	/// 2 e escala INTEIRA com <see cref="CanvasItem.TextureFilterEnum.Nearest"/>: cada pixel da arte
	/// vira um bloco 2x2 exato, sem interpolar. Uma escala quebrada (1,23 / 1,64 / 2,05) daria linhas
	/// de larguras diferentes num disco que PULSA de tamanho 10 vezes por segundo -- cintilacao de
	/// borda -- e com filtro Linear seria pior: o alfa desta folha e **binario** (medidos os 147.456
	/// pixels: so existem 0 e 255), entao interpolar inventaria um halo cinza em volta de um desenho
	/// que nao tem uma linha de anti-alias.
	///
	/// E a camera do jogo ja e de zoom INTEIRO (`World.PisoDoZoom = 2`), entao 2x fica alinhado na
	/// grade de pixel da tela.
	/// </summary>
	internal const float EscalaDaLuzDaFusao = 2f;

	/// <summary>A UNICA luz da cena. Nula ate o primeiro beat <see cref="Efeito.LuzDaFusao"/>.</summary>
	private AnimatedSprite2D? _luzDaFusao;

	/// <summary>
	/// QUANTO FALTA DO ESTOURO EM CURSO, em segundos -- **negativo = a luz esta apagada**.
	///
	/// Mesmo sentinela do <see cref="_auraT"/>: um `bool` ao lado seria um segundo lugar dizendo a
	/// mesma coisa. Quem o arma e cada beat <see cref="Efeito.LuzDaFusao"/>.
	/// </summary>
	private double _estouroDaLuz = -1;

	/// <summary>
	/// QUANTO DURA UM ESTOURO -- **derivado da folha** (soma das duracoes dos quadros / velocidade da
	/// animacao), e nao um `0.7` escrito aqui.
	///
	/// Com a `.tres` de hoje da 7 quadros x 1,0 / 10,0 fps = 0,7 s, que e o `delay = 1,1,1,1,1,1,1` do
	/// `.dmi` original (delay 1 = 1 decissegundo por quadro). Reconverter o `.dmi` com outra cadencia
	/// acerta este numero sozinho.
	/// </summary>
	private double _duracaoDoEstouro;

	/// <summary>
	/// Quantos ESTOUROS esta cena ja disparou. Pra bancada -- e hoje o roteiro tem **um**, que e o
	/// pedido do dono (*"essa animacao do fusion light so toca uma vez"*).
	/// </summary>
	public int EstourosDaLuzDeTeste { get; private set; }

	/// <summary>Quantas luzes da fusao esta cena acendeu -- hoje 0 ou **1**. Pra bancada.</summary>
	public int LuzesDaFusaoDeTeste => _luzDaFusao != null && IsInstanceValid(_luzDaFusao) ? 1 : 0;

	/// <summary>
	/// A LUZ ESTA DESENHANDO NESTE INSTANTE? -- lido do NODE (`Visible`) e nao do campo, pela mesma
	/// razao do `CharacterVisual.LavagemDeTeste`: um campo diz o que foi PEDIDO.
	///
	/// **E ela e a prova de que a cena nao fica tapada**: entre um estouro e o seguinte isto e falso,
	/// e e nesses segundos que o jogador ve os dois corpos.
	/// </summary>
	public bool LuzDaFusaoAcesaDeTeste =>
		_luzDaFusao != null && IsInstanceValid(_luzDaFusao) && _luzDaFusao.Visible;

	/// <summary>
	/// ONDE A LUZ ESTA DESENHADA. Nula quando nao ha luz.
	///
	/// Pra bancada, e ela mede a unica coisa que o `TopLevel` existe pra garantir: **a luz fica no
	/// PONTO MEDIO dos dois**, e nao em cima do corpo em que a cena nasceu.
	/// </summary>
	public Vector2? PosDaLuzDaFusaoDeTeste =>
		_luzDaFusao != null && IsInstanceValid(_luzDaFusao) ? _luzDaFusao.GlobalPosition : null;

	/// <summary>
	/// O TAMANHO COM QUE A LUZ ESTA DESENHADA, em pixels de mundo. Nulo quando nao ha luz.
	///
	/// **Quadro da folha x escala do NODE**, e nao a constante <see cref="EscalaDaLuzDaFusao"/>
	/// relida: a memoria deste projeto e explicita em que *"uniform escrito nao e pixel desenhado"* --
	/// uma prova que le a constante ficaria verde no dia em que alguem esquecesse de aplica-la.
	/// </summary>
	public Vector2? TamanhoDaLuzDeTeste
	{
		get
		{
			if (_luzDaFusao is not { } l || !IsInstanceValid(l)) return null;
			Vector2 quadro = l.SpriteFrames?.GetFrameTexture(l.Animation, 0)?.GetSize() ?? Vector2.Zero;
			return quadro * l.Scale;
		}
	}

	/// <summary>
	/// QUE QUADRO DA FOLHA ESTA NA TELA AGORA -- **-1 quando nao ha luz**.
	///
	/// Pra bancada, e ela existe por um motivo medido: a `--diagfotofusao` disparava o obturador pelo
	/// RELOGIO DELA (`beat + 0,30 s`) e a primeira rodada com janela mostrou que o clique caia no
	/// quadro 4 do estouro do MEIO, e nao no quadro 3 do ULTIMO. Entre o `ComecarACenaDaFusao` do
	/// servidor e o `_Ready` desta cena passam ~0,35 s de rede, e nenhum relogio de bancada adivinha
	/// isso. Com o numero do quadro na mao o obturador dispara por FATO -- que e a mesma licao que
	/// aquela bancada ja tinha aprendido no SSJ4 e nao tinha aplicado aqui.
	/// </summary>
	public int QuadroDaLuzDeTeste =>
		_luzDaFusao != null && IsInstanceValid(_luzDaFusao) ? _luzDaFusao.Frame : -1;

	/// <summary>
	/// O TAMANHO E A AREA DE **UMA** COPIA DA FOLHA, do jeito que ela esta desenhada NESTE quadro, em
	/// pixels de mundo. Nulo quando nao ha luz.
	///
	/// ============================ ELA E A REGUA DA CONTAGEM DE DISCOS ============================
	/// A prova central que o dono pediu -- *"UM efeito em cima dos dois"* -- e medida NO PIXEL da
	/// foto: a mancha luminosa da cena tem que ter o tamanho, a area e o centro de UMA copia desta
	/// folha. Sem esta propriedade a bancada teria que CRAVAR "224 px de largura", e no dia em que o
	/// `.dmi` fosse reconvertido com outra arte a prova ficaria vermelha sem ninguem ter errado --
	/// ou, pior, ficaria verde medindo um numero que nao existe mais.
	///
	/// **E ela le o QUADRO QUE ESTA NA TELA, e nao o quadro 0.** Os sete quadros do `flick` tem
	/// tamanhos muito diferentes (26 px no primeiro, 112 no quarto, 6 no ultimo -- e a `.tres` recorta
	/// os sete de um atlas 128x128, entao `GetSize()` responde 128 pros sete). Comparar a mancha da
	/// foto com o quadro errado era o jeito mais facil de a prova mentir nas duas direcoes.
	///
	/// O `Scale` sai do NODE e nao da constante <see cref="EscalaDaLuzDaFusao"/>, pela regra que a
	/// memoria deste projeto ja pagou caro ("uniform escrito nao e pixel desenhado").
	/// </summary>
	public (Vector2 Tamanho, double Area)? CaixaDoDiscoDesenhadoDeTeste
	{
		get
		{
			if (_luzDaFusao is not { } l || !IsInstanceValid(l)) return null;
			if (l.SpriteFrames?.GetFrameTexture(l.Animation, l.Frame) is not { } tex) return null;
			if (tex.GetImage() is not { } img || img.IsEmpty()) return null;

			int x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1, opacos = 0;
			for (int y = 0; y < img.GetHeight(); y++)
				for (int x = 0; x < img.GetWidth(); x++)
				{
					if (img.GetPixel(x, y).A <= 0.5f) continue;
					opacos++;
					if (x < x0) x0 = x;
					if (x > x1) x1 = x;
					if (y < y0) y0 = y;
					if (y > y1) y1 = y;
				}
			if (opacos == 0) return null;

			Vector2 e = l.Scale.Abs();
			return (new Vector2((x1 - x0 + 1) * e.X, (y1 - y0 + 1) * e.Y), opacos * (double)e.X * e.Y);
		}
	}

	/// <summary>
	/// O PONTO MEDIO ENTRE OS DOIS CORPOS -- e o corpo da cena quando nao ha segundo.
	///
	/// **Nao existia linha nenhuma disto no port**: as duas luzes antigas eram centradas cada uma no
	/// seu boneco. Com uma luz so, centra-la num deles poria o outro na beirada do clarao -- que era,
	/// palavra por palavra, o argumento com que as duas luzes tinham sido justificadas. O ponto medio
	/// e o que torna "uma luz" e "sobre os dois" a mesma coisa.
	///
	/// DESENHO NOVO: o DU nao precisa dele porque la os dois ja entraram no corpo fundido antes de a
	/// luz acender (`MoveFusees`, `_Fusion.dm:244-250`). Aqui a cena roda ANTES da virada, com os dois
	/// ainda no mapa -- mas **colados**, porque o convite exige (Danca e Namekuseijin) ou porque o
	/// puxao fechou a distancia (Potara). Ver <see cref="TocarALuzDaFusao"/>.
	/// </summary>
	private Vector2 PontoMedioDaLuz()
	{
		Vector2 meu = IsInstanceValid(_alvo) ? _alvo.GlobalPosition : GlobalPosition;
		return _alvoIrmao is { } irmao && IsInstanceValid(irmao)
			? (meu + irmao.GlobalPosition) * 0.5f
			: meu;
	}

	/// <summary>
	/// DISPARA UM ESTOURO DE LUZ -- o beat <see cref="Efeito.LuzDaFusao"/>, e a cena da fusao tem UM.
	///
	/// ============================ E `flick`, E `flick` TOCA UMA VEZ ============================
	/// O `obj/vfx/fusion` do DU nasce com `icon_state = ""` (nada desenhado) e o `Play()` dele e:
	/// `flick("flick",src)` / `sleep(20)` / `flick(...)` / `sleep(5)` / `flick(...)` / `sleep(50)` /
	/// `del src` (`Code/Misc/_vfx.dm:8-16`). No BYOND `flick` toca o state UMA vez e volta ao
	/// `icon_state` base -- que aqui e o NADA. O port tocava a mesma animacao EM LACO os 7 segundos
	/// inteiros, o que da dez piscadas por segundo de estrobo; isso, somado as duas copias, era o
	/// *"fica estranho"*.
	///
	/// **DOS TRES `flick` DO DU SOBROU UM**, e a ordem e do dono: *"essa animacao do fusion light so
	/// toca uma vez, e quando ela acabar a fusao ja vai estar pronta"*. A razao da divergencia esta
	/// escrita em `Efeito.LuzDaFusao` -- no DU a luz acende DEPOIS de a fusao existir e por isso pode
	/// piscar; aqui ela e a transicao por baixo da qual os dois viram um.
	///
	/// ============================ E ISTO E O QUE RESPONDE "A ARTE E OPACA" ============================
	/// Medida: a folha so tem alfa 0 e 255 (transparencia de 1 bit, como todo `.dmi` antigo). **Onde
	/// ela desenha, ela TAPA** -- e a escala 2 tapa os dois corpos inteiros.
	///
	/// **E tapar e o pedido**: *"a `FusionLight.png` aparece entre eles COBRINDO AMBOS"*. O que nao
	/// pode e a cortina -- 7 segundos de disco por cima da unica cena do jogo que existe pra mostrar
	/// dois lutadores virando um. Por isso o estouro dura o que a folha dura (0,7 s) e **acaba no
	/// mesmo instante em que o corpo branco nasce** (ver o bloco do `Efeito.Assumir` no `Disparar`):
	/// dois corpos -> clarao cobrindo -> um corpo branco -> o branco escoa.
	///
	/// (Baixar o alfa nao era saida: a folha nao tem anti-alias, entao um alfa global mostraria a
	/// borda dura de 1 bit como um vulto e o clarao viraria gelatina.)
	///
	/// ============================ REPETIVEL MESMO ASSIM, E DE PROPOSITO ============================
	/// O metodo era IDEMPOTENTE (`if (_luzDaFusao != null) return`) porque a luz era estado. Ele
	/// continua repetivel embora o roteiro so o chame uma vez: quem decide quantos estouros ha e o
	/// ROTEIRO (um beat = um `flick`), e um tocador que so soubesse acender uma vez transformaria uma
	/// decisao de dado num limite de codigo -- e o dia em que o dono pedir os tres do DU de volta seria
	/// um beat a mais, e nao um conserto aqui.
	///
	/// ============================ ARTE QUE NAO RESOLVE NAO DERRUBA A CENA ============================
	/// `ResourceLoader.Exists` responde a pergunta certa -- o Godot RESOLVE este caminho? --, que e
	/// diferente de "o arquivo esta na pasta": um `.tres` sem o `.png` importado carrega nulo e o
	/// efeito some CALADO. Aqui isso vira aviso no console e cena sem luz (a fusao acontece do mesmo
	/// jeito, porque quem funde e o servidor), e vira REPROVA na bancada.
	/// ============================================================================================
	/// </summary>
	private void AcenderALuzDaFusao()
	{
		if (_luzDaFusao == null) NascerALuzDaFusao();
		if (_luzDaFusao is not { } luz || !IsInstanceValid(luz)) return;

		EstourosDaLuzDeTeste++;
		_estouroDaLuz = _duracaoDoEstouro;

		// DO PRIMEIRO QUADRO, SEMPRE. `Play()` num sprite que ja tocou continuaria de onde parou --
		// e o segundo estouro comecaria no meio do desenho, sem o ponto que abre o rebentamento.
		luz.Visible = true;
		luz.SetFrameAndProgress(0, 0);
		luz.Play();
	}

	/// <summary>
	/// CRIA O NODE DA LUZ -- uma vez por cena. Ver <see cref="AcenderALuzDaFusao"/>, que e quem chama.
	/// </summary>
	private void NascerALuzDaFusao()
	{
		if (!ResourceLoader.Exists(CaminhoDaLuzDaFusao))
		{
			GD.PushWarning($"[cena] `{CaminhoDaLuzDaFusao}` nao resolve -- o Godot nao importou a "
						 + "folha. A cena da fusao vai rodar sem a luz.");
			return;
		}

		var frames = FolhasPresas.Carregar(CaminhoDaLuzDaFusao);
		if (frames == null || frames.GetAnimationNames().Length == 0)
		{
			GD.PushWarning($"[cena] `{CaminhoDaLuzDaFusao}` carregou sem animacao nenhuma.");
			return;
		}

		// O NOME DA ANIMACAO SAI DA FOLHA, e nao um `"flick"` escrito aqui -- mesma regra do
		// `RomperACarapaca` e do `NascerPedra`: reconverter o `.dmi` com outro nome deixaria a luz
		// muda e nada no codigo diria por que.
		string anim = frames.GetAnimationNames()[0];

		_duracaoDoEstouro = DuracaoDaAnimacao(frames, anim);
		if (_duracaoDoEstouro <= 0)
		{
			// SEM DURACAO NAO HA ESTOURO: velocidade zero na folha faria o `flick` nunca terminar, e a
			// luz ficaria acesa a cena inteira -- que e justamente o defeito que este passe corrigiu.
			GD.PushWarning($"[cena] `{CaminhoDaLuzDaFusao}` tem duracao ZERO (velocidade da animacao "
						 + $"`{anim}` e {frames.GetAnimationSpeed(anim)}). A cena vai rodar sem a luz.");
			return;
		}

		_luzDaFusao = new AnimatedSprite2D
		{
			Name = "LuzDaFusao",
			SpriteFrames = frames,
			Animation = anim,
			// CENTRADA NO PONTO MEDIO, sem deslocamento -- e e o `CenterIcon(O)` do DU
			// (`Skills.dm:1778-1784` -> `pixel_x = -((128-32)*0,5) = -48` nos dois eixos). Qualquer
			// ancoragem "pelos pes" jogaria tres quartos da luz pra debaixo do chao: ela nao veste
			// corpo nenhum (isso e a silhueta do bio) -- ela ENVOLVE os dois.
			Centered = true,
			Scale = new Vector2(EscalaDaLuzDaFusao, EscalaDaLuzDaFusao),
			ZIndex = ZDaLuzDaFusao,
			ZAsRelative = false,
			// `TopLevel` porque ela NAO mora no corpo da cena: ela mora no ponto medio dos dois, e
			// este node persegue o `_alvo` todo quadro. Pendurada nele sem `TopLevel`, a luz seria
			// arrastada pelo corpo do dono.
			TopLevel = true,
			TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
			// NASCE APAGADA: quem a acende e o estouro, e nao o nascimento. Sem isto o primeiro quadro
			// da cena teria o disco parado no ar antes de o `flick` comecar.
			Visible = false,
		};
		AddChild(_luzDaFusao);
		_luzDaFusao.GlobalPosition = PontoMedioDaLuz();
	}

	/// <summary>
	/// QUANTO TEMPO UM CICLO DESTA ANIMACAO LEVA, em segundos -- soma das duracoes dos quadros
	/// dividida pela velocidade. Zero quando a folha nao tem como avancar (velocidade &lt;= 0).
	/// </summary>
	private static double DuracaoDaAnimacao(SpriteFrames f, string anim)
	{
		double vel = f.GetAnimationSpeed(anim);
		if (vel <= 0) return 0;

		double soma = 0;
		int n = f.GetFrameCount(anim);
		for (int i = 0; i < n; i++) soma += f.GetFrameDuration(anim, i);
		return soma / vel;
	}

	/// <summary>
	/// A LUZ FICA NO PONTO MEDIO E O ESTOURO ACABA -- chamado do <see cref="_Process"/>.
	///
	/// ============================ O PONTO MEDIO E RECALCULADO TODO QUADRO ============================
	/// Os dois corpos estao presos pela cena (`CenaSegundos` + `Stun`), mas "preso" nao e "cravado":
	/// empurrao, agarrao e a propria virada mexem posicao. E na VIRADA o passageiro deixa a zona (o
	/// servidor o manda pro selo) -- dali em diante o ponto medio vira o corpo do dono sozinho, que e
	/// exatamente onde a fusao acabou de nascer. Nao ha caso especial: o `IsInstanceValid` do
	/// <see cref="PontoMedioDaLuz"/> e a mesma pergunta que ja governa o `_alvoIrmao` inteiro.
	///
	/// ============================ E OS DOIS **JA CHEGARAM COLADOS**, POR FORA DESTA CENA ============================
	/// Aqui morava a divida de que o port *"nao aproxima ninguem"*. **Ela foi paga, e do lado certo**:
	/// aproximar e trabalho de SERVIDOR (quem escreve `Pos`), e nao de cinematica. O
	/// `GameServer.TickDoPuxaoDeFusao` porta o `step_to` do `Potara_Fusion.dm:124-129` pelo mesmo cano
	/// que o arremesso e o feixe ja usam (o bit "o servidor esta dirigindo este corpo" + a correcao de
	/// posicao), e a cena **so comeca quando eles se encostam** -- que e o pedido do dono.
	///
	/// Entao quando este metodo roda os dois estao a no maximo um tile
	/// (<see cref="Jandirus.Core.Social.Fusao.TilesColados"/>), e o ponto medio esta em cima dos dois
	/// de qualquer jeito. Ele continua sendo recalculado por quadro pela razao do paragrafo acima (a
	/// virada tira o passageiro da zona), e nao por causa de distancia.
	/// ==========================================================================================================
	/// </summary>
	private void TocarALuzDaFusao(double delta)
	{
		if (_luzDaFusao is not { } luz || !IsInstanceValid(luz)) return;

		luz.GlobalPosition = PontoMedioDaLuz();

		if (_estouroDaLuz < 0) return;

		_estouroDaLuz -= delta;
		if (_estouroDaLuz > 0) return;

		TerminarOEstouroDaLuz();
	}

	/// <summary>
	/// APAGA O ESTOURO EM CURSO -- o `flick` do BYOND voltando ao `icon_state` base, que neste objeto
	/// e `""` (nada).
	///
	/// DOIS CHAMADORES, E ELES SAO AS DUAS METADES DA MESMA REGRA: o <see cref="TocarALuzDaFusao"/>
	/// chama quando o PRAZO da folha escoa, e o beat <see cref="Efeito.Assumir"/> chama porque o fim da
	/// animacao **e** o instante da virada (ver o bloco la). Um metodo e nao duas copias porque as duas
	/// tem que apagar exatamente as mesmas tres coisas -- e a que ficasse pra tras deixaria a animacao
	/// correndo por baixo de um node invisivel.
	///
	/// O `Stop` existe pra o proximo estouro nao achar a animacao correndo; o
	/// `SetFrameAndProgress(0,0)` do <see cref="AcenderALuzDaFusao"/> cuida do resto.
	/// </summary>
	private void TerminarOEstouroDaLuz()
	{
		if (_estouroDaLuz < 0) return;
		_estouroDaLuz = -1;
		if (_luzDaFusao is not { } luz || !IsInstanceValid(luz)) return;
		luz.Stop();
		luz.Visible = false;
	}

	/// <summary>
	/// APAGA A LUZ NA MARRA -- o quarto emprestimo que o <see cref="Soltar"/> devolve, e pelo mesmo
	/// motivo dos tres primeiros: **em TODO caminho de saida, e nao so no bom**.
	///
	/// Sem ele, uma cena de fusao interrompida (o teto, a morte, a troca de zona, o logout) deixaria o
	/// clarao pendurado no mapa. No caso normal o `QueueFree` do node levaria a luz junto -- mas ela e
	/// `TopLevel`, e o gesto explicito e o que garante que ela nao sobreviva a cena em nenhum dos
	/// quatro fins.
	/// </summary>
	private void ApagarALuzDaFusao()
	{
		if (_luzDaFusao != null && IsInstanceValid(_luzDaFusao)) _luzDaFusao.QueueFree();
		_luzDaFusao = null;
		_estouroDaLuz = -1;
	}

	/// <summary>
	/// Quanto a cena pode passar da propria duracao antes de o teto soltar o corpo na marra.
	/// Generoso de proposito: ele nao e o relogio da cena, e a rede embaixo dela.
	///
	/// PUBLICO por causa da bancada, pelo mesmo motivo do <see cref="PrazoMaximoPreso"/>: pra afirmar
	/// que uma cena NAO precisa do teto e preciso rodá-la ALEM do prazo dele -- parar antes torna a
	/// afirmacao vazia, e era o que acontecia (o laco ia ate `Segundos + 3`, e 3 e menor que esta
	/// folga). Um `5` recopiado la mediria outra coisa no dia em que este numero mudasse.
	/// </summary>
	public const double FolgaDoTeto = 5.0;

	/// <summary>
	/// HA QUANTO TEMPO A CHAMA DA CENA ESTA ACESA. **NEGATIVO = o beat <see cref="Efeito.AuraGrande"/>
	/// ainda nao veio**, e por isso ela nao desenha.
	///
	/// O ESTADO ERA LIDO DO `Modulate.A` do sprite, e ele deixou de responder (ver o `_Process`: o
	/// shader da aura escreve `COLOR` inteiro). Precisava de um estado proprio, e o sentinela cabe
	/// neste mesmo campo: "faz -1 s que acendeu" nao e um instante alcancavel, entao ele nao colide
	/// com nenhum valor legitimo -- e um `bool` ao lado seria um segundo lugar dizendo a mesma coisa.
	/// </summary>
	private double _auraT = -1;

	/// <summary>
	/// O `World`, achado UMA VEZ.
	///
	/// Era `GetTree().Root.FindChild("World", true, false)` escrito nos dois pontos que sacodem a
	/// camera -- uma busca RECURSIVA pela arvore inteira. Nos beats isso e barato (poucas por
	/// cena); no tremor continuo do Oozaru seriam 60 varreduras por segundo durante quatro
	/// segundos, pra sempre achar o mesmo node. E o cache nao pode vazar: a cena morre no fim, e
	/// com ela a referencia.
	/// </summary>
	private World? Mundo()
	{
		// O MUNDO PODE MORRER ANTES DA CENA -- trocar de zona destroi e refaz o `World`, e uma
		// cinematica de 32 s sobrevive a isso com folga. Chamar `Sacudir` num node ja liberado
		// derruba o cliente com `ObjectDisposedException`; largar o cache e procurar de novo custa
		// uma busca.
		if (_mundo != null && !IsInstanceValid(_mundo)) _mundo = null;
		return _mundo ??= GetTree()?.Root?.FindChild("World", true, false) as World;
	}

	private World? _mundo;

	/// <summary>
	/// ESTA CENA ACONTECEU NA SUPERFICIE DE UM PLANETA? Lido UMA VEZ, no `_Ready`.
	///
	/// ============================ E POR QUE A ZONA DA TELA RESPONDE POR ELA ============================
	/// A pergunta que interessa e "a cena e no MEU planeta?", e o pacote ja a respondeu: o
	/// `S2C.Forma` so sai pra `ZoneList(pl.Zone.Hash)` (`GameServer.Formas.cs`), ou seja quem esta na
	/// MESMA zona de quem virou. Chegou aqui = e no meu lugar. Entao perguntar pela minha zona e
	/// perguntar pela dele, e nao ha campo novo a inventar no pacote.
	///
	/// ============================ O QUE ISTO EXISTE PRA IMPEDIR ============================
	/// "Planeta" nao e "servidor", e ha uma zona no jogo que nao respeita isso: o ESPACO e UMA zona
	/// so pro universo inteiro (`Espaco.NomeDoEspaco`), e o corte de interesse la e a CHUNK. Sem esta
	/// pergunta, alguem virando Super Saiyajin numa chunk sacudiria a tela de quem esta a setores de
	/// distancia -- e o dono foi explicito: quem esta no espaco ou noutro planeta NAO sente.
	///
	/// Interiores (Sala do Tempo, o dentro de uma nave, a Dimensao Mental) tambem respondem `false`
	/// pelo motivo oposto: ali todo mundo ja esta a menos de um `view` de distancia, entao o tremor
	/// cheio alcanca -- e o "resto do planeta" nao existe pra alcancar.
	/// ==============================================================================
	/// </summary>
	private bool _noPlaneta;

	/// <summary>
	/// QUANTO DO TREMOR CHEGA A ESTA TELA -- 0 a 1, pelo `peso` do <see cref="World.Sacudir"/>.
	///
	/// ============================ DOIS DEGRAUS, E OS DOIS SAO DO DM OU DO DONO ============================
	///   * dentro de <see cref="Cinematicas.RaioDoTremorCheio"/> (o `view(src)` do `Quake()`,
	///     `Ascension.dm:8`): CHEIO, e pra todo mundo -- o original nao tem meia tremida;
	///   * fora dele, no mesmo planeta: <see cref="Cinematicas.PesoDoTremorDeLonge"/>, o eco pelo
	///     chao. Nunca zero, porque o dono disse "afeta todos no planeta";
	///   * fora dele e fora de um planeta: NADA. Ver <see cref="_noPlaneta"/>.
	///
	/// ============================ A COSTURA DO MAPA MENTE, E TUDO BEM ============================
	/// A distancia e a reta, e o planeta DA A VOLTA (`GameServer.Volta.cs`): quem esta encostado na
	/// borda leste esta a um passo de quem esta na oeste, e esta conta o poe a um mapa inteiro. O erro
	/// so pode cair pro lado do eco -- alguem que teria direito ao solavanco cheio recebe metade --, e
	/// esse e exatamente o caso que o dono ja aceitou pro resto do planeta. Consertar isso obrigaria a
	/// cena a conhecer o tamanho do mapa pra medir a distancia toroidal, e o preco nao paga o ganho.
	/// ====================================================================================================
	/// </summary>
	private float PesoDoTremor()
	{
		// O MEU PROPRIO CORPO NAO PRECISA DE MEDICAO: a distancia e zero por construcao. Vale pela
		// bancada tambem, que roda cenas com `souEu: true` sem corpo local montado no mundo.
		if (_souEu) return 1f;

		// SEM CORPO LOCAL NAO DA PRA MEDIR -- e nesse caso nao ha camera montada pra sacudir de todo
		// jeito. O eco e a resposta conservadora: reivindicar o solavanco cheio sem ter medido nada
		// seria o liquidificador voltando pela porta dos fundos.
		if (Mundo()?.PosicaoLocal is not { } eu) return Cinematicas.PesoDoTremorDeLonge;

		return eu.DistanceTo(_alvo.GlobalPosition) <= Cinematicas.RaioDoTremorCheio
			? 1f
			: _noPlaneta ? Cinematicas.PesoDoTremorDeLonge : 0f;
	}

	/// <summary>O peso do tremor nesta tela agora. Pra bancada -- ver `--diagforma`.</summary>
	public float PesoDoTremorDeTeste => PesoDoTremor();

	private void Disparar(Beat b)
	{
		BeatsDeTeste++;

		// (2026-10-24) O FUNDO DA ESTREIA DO SSJ2: so na tela de QUEM VIRA -- quem assiste ve o corpo parado e, depois, a cena de sempre.
		// Ver `Efeito.FundoDaEstreia` e `FundoDaEstreia`.
		if (b.Faz.HasFlag(Efeito.FundoDaEstreia) && (_souEu || FundoDaEstreia.PraQuemAssisteDeTeste))
			FundoDaEstreia.Abrir(_alvo, Cinematicas.SegundosDoPreludio);
		// (2026-11-17, o pedido 237) o pedaco com o nome de quem custa: ate aqui o fundo saia somado ao do tremor, la embaixo
		Pedaco("o fundo da estreia");

		// (2026-10-25) AS ESTREIAS DIVINAS: a coluna de luz, o branco com a sombra, a galaxia e o fogo -- o beat so acende. Ver
		// `Transformacao.EstreiaDivina.cs`.
		AcenderAEstreiaDivina(b);
		// (2026-11-19, o pedido 238) o pedaco com o nome de quem custa, como o do fundo: os quadros da estreia divina saiam somados ao do tremor
		Pedaco("os quadros da estreia divina");

		// (2026-11-16, o pedido 236) A ESFERA DE CORES INVERTIDAS DAS ESTREIAS LENDARIAS: o beat arma, e o relogio dela e conta. Ver
		// `Transformacao.Cutscene.cs`.
		ArmarAEsfera(b);

		// ============================ O TREMOR E DE QUEM ESTA NO PLANETA ============================
		// A FORCA, A QUEDA E A CADENCIA SAO DA CENA e por isso saem do Core (ver
		// `Cinematicas.QuedaDoTremor`): o padrao do `Sacudir` e o solavanco SECO do combate, e uma
		// transformacao nao treme como um soco.
		//
		// A AMPLITUDE E SEMPRE A CHEIA aqui; quem a corta pela distancia e o `peso` -- ver
		// `PesoDoTremor`. Antes esta linha escolhia entre duas constantes por `_souEu`, e era uma
		// escolha errada nos dois sentidos: dava metade pra quem estava do lado (o DM da o solavanco
		// INTEIRO pra todo o `view`) e nao dava nada pra quem estava do outro lado do planeta.
		// ======================================================================================
		if (b.Faz.HasFlag(Efeito.Tremor))
			Mundo()?.Sacudir(Cinematicas.ForcaDoTremor, peso: PesoDoTremor(),
							 queda: Cinematicas.QuedaDoTremor, cadencia: Cinematicas.CadenciaDoTremor);
		Pedaco("o tremor");

		// A CHAMA DA CENA ACENDE. Zerar o relogio ja e o suficiente -- o `_Process` cuida da subida, e
		// ele so olha pra ela quando `_auraT >= 0` (ver o campo).
		if (b.Faz.HasFlag(Efeito.AuraGrande)) _auraT = 0;

		if (b.Faz.HasFlag(Efeito.AuraBase)) AcenderAuraBase();

		// A LUZ DA FUSAO -- e ela e a EXCECAO da familia: o piscar, a silhueta e a aura base sao ESTADO
		// (o beat arma uma vez e o tocador segura). Esta e PULSO: o beat e um `flick`
		// (`obj/vfx/fusion.Play()`, `_vfx.dm:8-16`), e a cena da fusao tem UM -- ver `Efeito.LuzDaFusao`
		// sobre por que dos tres do DU sobrou um. Quem apaga o estouro no prazo e o `TocarALuzDaFusao`;
		// quem tira o node em todo caminho de saida e o `Soltar`.
		if (b.Faz.HasFlag(Efeito.LuzDaFusao)) AcenderALuzDaFusao();

		// ============================ A SILHUETA DE LUZ -- O BEAT SO ACENDE ============================
		// Irma do piscar e do emprestimo da aura base: quem apaga e o `Assumir` (e o `Soltar`, pra cena
		// que morrer no meio). Ver `Efeito.SilhuetaDoCorpo`, que explica por que ela e ESTADO -- e por
		// que o DM esquece de tira-la em duas das tres cinematicas do bio.
		//
		// A FOLHA E DA CENA e nao do beat (`Cinematica.Silhueta`): uma cena acende uma silhueta so.
		// Caminho nulo = o simbolo e `Nenhuma`, ou a arte sumiu do disco -- e nos dois casos o certo e
		// nao acender nada em vez de rabiscar um retangulo cor-de-rosa por cima do lutador.
		if (b.Faz.HasFlag(Efeito.SilhuetaDoCorpo)
			&& SilhuetasDeCena.CaminhoDa(_cena.Silhueta) is { } folhaDaSilhueta
			&& _alvo.GetNodeOrNull<CharacterVisual>("Visual") is { } vs)
		{
			_silhuetaAcesa = true;
			vs.SilhuetaDeCena(folhaDaSilhueta);
		}

		// ============================ (2026-10-16) A PASSAGEM -- O BEAT SO ACENDE ============================
		// Irma da silhueta logo acima: a folha e a animacao sao da CENA (`Cinematica.FolhaDaPassagem`), o beat arma, e quem apaga e
		// o `Assumir` (e o `Soltar`, pra cena que morrer no meio). Ver `Efeito.Passagem`.
		//
		// O TETO E O QUE FALTA ATE A VIRADA: a metamorfose nunca passa do instante em que o corpo novo entra -- na encurtada ela
		// acelera pra caber (ver `CharacterVisual.TocarPassagem`).
		// =====================================================================================================
		if (b.Faz.HasFlag(Efeito.Passagem)
			&& _alvo.GetNodeOrNull<CharacterVisual>("Visual") is { } vp
			&& vp.TocarPassagem(_cena.FolhaDaPassagem, _cena.EstadoDaPassagem, Math.Max(0.1, _cena.SegundosAteAVirada - _t)))
			_passagemAcesa = true;

		// AQUI HAVIA `Efeito.PedrasSubindo` -> `SoltarPedras()`. A pedra deixou de ser um beat: ela
		// corre por baixo da cena inteira agora, no `TocarPedras`. Ver o bloco do CHAO SOLTO.

		Pedaco("a chama, a aura base, a luz e a silhueta acesas");

		if (b.Faz.HasFlag(Efeito.Cratera))
		{
			// QUEM VEM DA RAIVA ABRE O CHAO. A escolha sai de `Catalogo.NasceDaRaiva` -- a mesma
			// regra derivada que a bancada percorre nas 33 entradas --, e nao de uma lista escrita
			// aqui: um degrau novo de Legendary ja nasce com a cratera certa.
			Plantar(Jandirus.Core.Forms.Catalogo.NasceDaRaiva(_forma)
					? Protocol.Decal.CrateraGrande : Protocol.Decal.Cratera, 0);
			Pedaco("a cratera");
			Plantar(Protocol.Decal.Fumaca, 0);
			Pedaco("a fumaca da cratera");
		}
		// ============================ POEIRA E FUMACA, NAO CICATRIZ ============================
		// Eu tinha ligado o `Efeito.Poeira` ao `ChaoDanificado` -- o decalque PERMANENTE de terra
		// revirada. Dois erros num:
		//
		//  1. **Errado no DM.** `createDustmisc` e uma baforada que sobe e some; a marca de terra e
		//     `createCrater`, que a cena ja dispara no beat certo.
		//  2. **Errado no jogo.** O `ChaoDanificado` so some quando o planeta recarrega (foi pedido
		//     assim). Toda primeira transformacao deixava tres cicatrizes permanentes no chao.
		//
		// E era ISTO que aparecia como "aura torta": tres manchas de terra em volta do corpo,
		// pintadas de vermelho pela luz da aura. Passei duas rodadas procurando o defeito no sprite
		// da aura -- que estava certo o tempo todo.
		// ==================================================================================
		if (b.Faz.HasFlag(Efeito.Poeira))
			for (int i = 0; i < 3; i++) Plantar(Protocol.Decal.Fumaca, 26);
		Pedaco("a poeira (tres fumacas)");

		// ============================ VESTIR VEM ANTES DOS EFEITOS, E AGORA ISSO IMPORTA ============================
		// O DEGRAU DE BAIXO, VESTIDO POR UM INSTANTE. Ver `Efeito.VesteDegrau`.
		//
		// ELE SUBIU PRA CA, e o motivo nasceu neste passe: agora o `Vestir` mexe na faisca (ver la), e
		// o beat que veste o SSJ2 na cena do SSJ3 e o MESMO que pede `Efeito.Raios`. Rodando depois, o
		// estado calmo do degrau apagaria por cima a rajada que a cena acabou de soltar -- o degrau e o
		// ESTADO, o beat de efeito e o ACONTECIMENTO, e acontecimento se desenha por cima de estado.
		// ==========================================================================================================
		if (b.Faz.HasFlag(Efeito.VesteDegrau)) VestirODegrauSeguinte();
		Pedaco("o degrau vestido");

		// OS RAIOS DA CENA sao os MESMOS do estado transformado (`RaiosDaForma`), disparados a mao.
		// Ter dois sistemas de raio no jogo seria ter dois lugares pra consertar o mesmo defeito.
		// `_forma != null` NAO E PARANOIA DE COMPILADOR: sem forma nao ha `Raios` a ler, e a faisca
		// e ESTADO da forma (`RaiosDaForma.Definir` deixa o node armado depois da cena). Uma cena de
		// furia que acendesse faisca deixaria o corpo faiscando pra sempre, sem forma pra apagar.
		if (b.Faz.HasFlag(Efeito.Raios) && _forma != null
			&& _alvo.GetNodeOrNull<RaiosDaForma>("Raios") is { } r)
		{
			r.Definir(true, _corRaios, Math.Max(1, _forma.Raios));
			r.DispararDeTeste();
		}
		Pedaco("os raios");

		if (b.Faz.HasFlag(Efeito.FeixesNoChao)) Feixes();
		Pedaco("os feixes no chao");

		// ============================ OS TRES DO ENCHIMENTO ============================
		// Nenhum deles inventa engine: o anel e o `CombatFx.Onda` do combate, a descarga e o
		// `Iluminacao.Raio` da tempestade, e o clarao e um `ColorRect` numa `CanvasLayer`. Ver os
		// metodos, um a um, e os comentarios dos proprios `Efeito` no Core sobre o que e porte e o
		// que e invencao.
		//
		// ERAM QUATRO. O quarto era o `Efeito.Cascalho` -> `Cascalho()` -> `PoeiraDeEstrago.Soltar`, e
		// o dono o descreveu com precisao antes de mandar tirar: *"uns quadrados marrons caindo e
		// criando uma fumaca parecendo q quebrou uma parede ou objeto"*. Era literalmente isso -- a
		// cinematica chamando o sistema de ESTRAGO DE CENARIO pra fazer enfeite. A `PoeiraDeEstrago`
		// continua inteira e em uso no combate; o que morreu foi a chamada daqui.
		// ============================================================================
		if (b.Faz.HasFlag(Efeito.AnelDeChoque))
		{
			// (2026-12-16, o pedido 403) Dois diametros, 512 e 256 px, no mesmo instante da virada.
			if (DemonEvoluindo) Anel(b.Faz.HasFlag(Efeito.Assumir) ? 4f : 8f);
			else Anel();
		}
		Pedaco("o anel de choque");

		if (b.Faz.HasFlag(Efeito.DescargaNoCeu)) Descarga();
		Pedaco("a descarga no ceu");

		if (b.Faz.HasFlag(Efeito.ClaraoDeTela)) Clarao();
		Pedaco("o clarao de tela");

		// ============================ O BANHO DE COR -- `animate(src, color=rgb(...))` ============================
		// A COR SAI DA FORMA e nao do beat: `Aura.CorDaChamaDe` e a MESMA funcao que pinta a chama da
		// cena, a aura do corpo e a folha da carga (ver `Vestir`). Um quinto lugar decidindo "de que cor
		// e esta forma" seria o quinto lugar a discordar dos outros quatro. Ver `Efeito.BanhoDeCor`.
		//
		// O PRAZO E O DO DM: `animate(time=6)` sobe em 0,6 s e `spawn(12) color=null` devolve em 1,2 s --
		// e o `Banhar` decai LINEAR do pico, entao 1,2 s de escoamento cobre os dois gestos com um
		// relogio so. `LSSj()` usa `time=7` (0,7 s); a diferenca de um tique nao vale um segundo campo.
		// =====================================================================================================
		//
		// SEM FORMA NAO HA BANHO: `Aura.CorDaChamaDe(null)` devolve a chama do proprio corpo (era o branco do ki cru
		// quando isto foi escrito), e lavar o corpo nela no meio de uma cena vermelha nao e o gesto do DM -- os cinco `animate` que
		// isto porta sao todos de transformacao.
		// (2026-10-19) A CENA COM COR PROPRIA (o descontrole do Mutante) lava o corpo NELA, pela mesma regra da chama.
		if (b.Faz.HasFlag(Efeito.BanhoDeCor) && _forma != null
			&& _alvo.GetNodeOrNull<CharacterVisual>("Visual") is { } vb)
			vb.Banhar(CorPropriaDe(_cena) is { Length: > 0 } corPropria ? new Color(corPropria) : Aura.CorDaChamaDe(_forma, CorPessoalDoAlvo),
					  Cinematicas.SegundosDoBanho);

		// ============================ A SILHUETA BRANCA -- O MESMO CANAL, CHEIO E DEVAGAR ============================
		// *"o personagem da fusao brilhando, corpo completamente BRANCO, so a silhueta"*. E o `Banhar`
		// do banho de cor com os tres numeros trocados, e cada troca e um pedaco do pedido: a cor e
		// BRANCA (e nao derivada de forma, que esta cena nao tem), a lavagem e CHEIA (1,0 -- "so a
		// silhueta" e literalmente o boneco chapado) e o prazo e **o que sobra da cena**.
		//
		// ============================ O PRAZO NAO E UM NUMERO ESCRITO ============================
		// `_cena.Segundos - _t` e a cauda que este beat tem pela frente. Cravar "3,0 s" aqui seria uma
		// segunda verdade sobre o fim da cena: mudar o ultimo beat do roteiro deixaria o branco sumindo
		// antes da cena acabar (um corpo normal parado por um segundo) ou sobrando depois dela (o
		// boneco branco andando). Derivado, ele acompanha -- e a promessa *"a cena acaba com a fusao
		// feita"* passa a ser verdade por construcao.
		//
		// O PISO DE 0,1 s existe pra um beat de `SilhuetaBranca` escrito no ULTIMO instante de uma cena
		// (que a bancada reprova por outro caminho): sem ele o `Banhar` receberia zero, e zero num
		// relogio de escoamento e o branco desenhado por um quadro e apagado no seguinte -- um estalo,
		// que e o oposto de *"somem lentamente"*.
		// ====================================================================================================
		if (b.Faz.HasFlag(Efeito.SilhuetaBranca)
			&& _alvo.GetNodeOrNull<CharacterVisual>("Visual") is { } vbr)
		{
			double escoa = Math.Max(0.1, _cena.Segundos - _t);
			vbr.Banhar(Colors.White, escoa, lavagem: 1f);

			// AQUI HAVIA O ESCOAMENTO DA LUZ DA FUSAO (`_luzEscoando = escoa`), e ele foi DELETADO com
			// o resto do desenho antigo. A luz deixou de ser uma cortina acesa a cena inteira e virou
			// UM estouro de 0,7 s (o `flick` -- ver `AcenderALuzDaFusao`) que **acaba exatamente neste
			// beat** (o `TerminarOEstouroDaLuz`, logo acima, o apaga por construcao): quando o branco
			// acende, ja nao ha nada aceso pra desbotar neste instante. Um alfa
			// escoando num sprite ja invisivel seria codigo que nao faz nada -- e "codigo substituido
			// se DELETA" e regra da casa.
			//
			// *"o branco E A CLARIDADE somem lentamente"* continua sendo verdade e continua sendo
			// medido: quem escoa e este `Banhar` (o corpo branco) junto com o `Efeito.ClaraoDeTela`
			// deste mesmo beat.
		}

		// ============================ O PISCAR DE CABELO: O BEAT SO ARMA ============================
		// Era `_piscando = !_piscando` aqui -- uma troca por beat. Virou um interruptor porque a cena
		// que ele serve tem 25,0 s e os beats acabavam aos 2,9 (ver `Efeito.PiscaCabelo` no Core, que e
		// onde a decisao mora). Quem troca agora e o `_Process`, na cadencia do DM.
		//
		// GUARDA O QUE ESTAVA VESTIDO ANTES: e pra la que o `Soltar` devolve o cabelo se a cena morrer
		// no meio de uma piscada -- ver `_vestido`.
		//
		// IDEMPOTENTE: um segundo beat com esta bandeira nao reinicia nada. Nao ha nenhum hoje (a
		// bancada cobra que seja um so), e se houvesse ele nao poderia significar "pisca mais rapido" --
		// a cadencia e do roteiro, nao do numero de beats.
		// ========================================================================================
		//
		// E SEM FORMA ELE NEM ARMA: piscar e alternar ENTRE dois penteados, e um dos dois e a forma.
		// Sem ela o `_Process` chamaria `VestirCabeloDaForma(null)` metade do tempo -- que e "sem forma
		// nenhuma", ou seja o Super Saiyajin em luto piscaria de volta pra base duas vezes por segundo.
		if (b.Faz.HasFlag(Efeito.PiscaCabelo) && _forma != null && !_piscaLigada)
		{
			_piscaLigada = true;
			_proximaPiscada = _t;   // a primeira troca sai no MESMO quadro do beat, e nao um sorteio depois
		}

		Pedaco("o banho de cor, a silhueta branca e o piscar armado");

		// O INSTANTE EM QUE A FORMA FICA. Ver o cabecalho da classe.
		if (b.Faz.HasFlag(Efeito.Assumir))
		{
			// ============================ O ESTOURO DA FUSAO ACABA **AQUI**, POR CONSTRUCAO ============================
			// O pedido do dono amarra as duas coisas num instante so: *"essa animacao do fusion light so
			// toca uma vez, e QUANDO ELA ACABAR a fusao ja vai estar pronta com a fusao brilhando
			// branca"*. O roteiro ja poe a virada em `Cinematicas.SegundosDaLuzDaFusao` -- a duracao da
			// folha --, entao no papel os dois instantes coincidem.
			//
			// **No papel nao basta**, e o motivo e de QUADRO: o estouro comeca no primeiro `_Process` em
			// que o beat zero vence, ou seja alguns milissegundos DEPOIS de 0,0 -- e ele acaba com esse
			// mesmo atraso, um quadro depois da virada. Um quadro em que o disco OPACO fica por cima do
			// corpo branco que acabou de nascer e exatamente o que a cena existe pra nao fazer, e ele
			// nao aparece em bancada que amostre pelo relogio.
			//
			// Zerar aqui e o mesmo gesto do `flick` do BYOND, que devolve o `icon_state` base (`""` =
			// nada) -- so que ancorado no FATO em vez de no prazo. Nas 39 cenas que nao acendem a luz
			// isto e um `if` contra nulo e mais nada.
			// ======================================================================================================
			TerminarOEstouroDaLuz();
			Assumir();
			Pedaco("a virada (o que esperava a cena acabar)");
		}

		if (b.Som.Length > 0) Som(b.Som);
		Pedaco("o som");

		// ============================ AS FALAS SAO DE QUEM ESTA PERTO -- A DIVIDA FOI PAGA ============================
		// Aqui morava um `if (!_souEu) return`, justificado assim: *"o cliente nao tem mapa de
		// id -> nome (nenhum pacote o carrega)"*. **Isso caducou.** O `S2C.PeerLook` carrega o nome
		// desde que a aparencia passou a viajar, e o cliente ja o guarda em `World._nomes` -- e e de
		// la que sai o `_nome` deste node (ver `Rodar`). No DM as falas saiam pra `view(8)` COM o
		// nome (`SSJ3Cinematic.dm:16`), que e exatamente o que volta a acontecer.
		//
		// A FALA VIRA BALAO, pra todo mundo: e voz de um corpo, e ela nasce onde o corpo esta -- e o
		// mesmo tratamento que o `Diz` do chat recebe. O canal e `Diz` de proposito: as falas de cena
		// tem "!" e caem sozinhas no laranja de GRITO, que e o que elas sao.
		//
		// A NARRACAO NAO VIRA BALAO. Ela nao e voz de ninguem -- ela descreve o MUNDO ("o chao comeca
		// a tremer"), sem sujeito. Balao de narracao poria na boca do personagem uma frase que ele nao
		// disse. Ela continua no chat, onde ja era o `*[src] ...` do DM.
		//
		// (2026-10-23) O BALAO RECEBE A FALA JA NA LINGUA DA TELA. Ele desenha a mao (`BalaoDeFala._Draw`), e a
		// fala que chega do servidor ja vem traduzida (`GameClient`, no `S2C.Chat`) -- esta nasce AQUI, no
		// cliente, e passava crua: quem joga em ingles via "AINDA MAIS ALEM!" em cima da cabeca na cena do SSJ3
		// (a unica falada do jogo) e na do Blue, do Rose, do Frost... As linhas do chat logo abaixo ja se
		// traduziam no `Chat.Sistema`.
		// ========================================================================================================
		if (b.Fala.Length > 0)
		{
			_alvo.GetNodeOrNull<BalaoDeFala>("Balao")?.Dizer(Jandirus.Net.Protocol.Fala.Diz, FalaCruNoBalaoDeTeste ? b.Fala : Idioma.T(b.Fala));
			if (_souEu) Chat.Sistema($"Você: {b.Fala}");
			else if (_nome.Length > 0) Chat.Sistema($"{_nome}: {b.Fala}");
		}
		if (b.Narra.Length > 0) Chat.Sistema($"* {b.Narra}");
		Pedaco("a fala e a narracao");
	}

	/// <summary>
	/// ACENDE A AURA BASE DO CORPO -- o `Efeito.AuraBase`.
	///
	/// ============================ QUEM E O DONO DA AURA, E POR QUE ESTE ============================
	/// Ja ha DOIS desenhando a mesma arte: o node <see cref="Aura"/> e a <see cref="CargaVisual"/>.
	/// Um terceiro dono seria o começo do fim -- as duas chamas empilhadas ja foram defeito
	/// fotografado uma vez, e a `Aura.ChamaDaCarga` existe pra isso.
	///
	/// Escolhido o node `Aura`, por eliminacao honesta:
	///
	///   * A `CargaVisual` E O SERVIDOR. Ela e escrita pelo canal de efeito de carga
	///     (`Definir`, vindo do pacote), e o proprio cabecalho dela diz por que: a versao que
	///     acendia direto da tecla mentia quando o servidor recusava. Acender ali seria FINGIR uma
	///     carga que nao existe -- e o proximo pacote de carga apagaria a cena no meio.
	///   * O node `Aura` ja tem `Acender`/`Apagar` publicos, ja e onde a forma guarda cor e folha
	///     (`Preparar`), e HOJE SO A BANCADA o acende. Esta cena e o primeiro chamador de jogo do
	///     `Acender` -- o que tambem tira aquele metodo da situacao de existir so pra teste.
	///
	/// A supressao continua valendo nos dois sentidos: se o jogador estiver segurando C quando
	/// olhar pra lua, a `CargaVisual` ja mandou `ChamaDaCarga(true, ...)` e quem DESENHA e ela. A COR
	/// nao muda de dono nesse caso -- e a que a linha abaixo acabou de guardar, porque ha uma
	/// resposta so (`Aura.CorDaChama`). Uma chama por corpo, em qualquer ordem.
	/// ==========================================================================================
	/// </summary>
	private void AcenderAuraBase()
	{
		if (_alvo.GetNodeOrNull<Aura>("Aura") is not { } aura) return;

		// A FOLHA BASE NA MARRA, e nao a `Catalogo.Folha(_forma)`: o dono pediu a
		// `colorablebigaura`, e a folha da forma so vale quando a forma JA E dele -- o que so
		// acontece no `Assumir`, que reescreve a folha logo depois (pelo `Vestir`).
		aura.Folha(Jandirus.Core.Forms.FolhaDeAura.Base);
		// A COR PESSOAL DESTE CORPO, e nao o `Aura.CorDoKiCru` que estava cravado aqui. O beat se
		// chama `Efeito.AuraBase` e a aura da base e pessoal -- com a constante, o Oozaru era o
		// unico momento do jogo em que o jogador via a chama de outra pessoa acender no proprio
		// corpo. O node ja tem a resposta; pedir a ele e o que impede uma segunda.
		// (2026-11-14, o pedido 233) ...E MAIS VIVA, como a chama de carga (`Aura.Viva`): o dono, perguntado se a cor viva valia nas cenas
		// que mostram a cor da aura do personagem, *"Sim, levar"*. A aura base da cena e a mesma que a tecla C acende.
		aura.Acender(Aura.Viva(aura.CorPessoal), 1.4f);
		_auraBaseAcesa = true;
	}

	/// <summary>
	/// A cena acendeu a aura base (emprestada) e ainda nao a devolveu. Ele NAO manda mais no tremor:
	/// o rumor de camera e da cena inteira agora (ver o `_Process`), e nao deste emprestimo.
	/// </summary>
	private bool _auraBaseAcesa;

	/// <summary>A aura base esta acesa por esta cena agora? Pra bancada.</summary>
	public bool AuraBaseDeTeste => _auraBaseAcesa;

	/// <summary>
	/// A FORMA FICA -- e "ficar" e vestir a forma ALVO, nada mais.
	///
	/// ============================ ELE NAO TEM MAIS APARENCIA PROPRIA ============================
	/// Este metodo escrevia a aura, os raios e a folha da carga por conta propria, e o `Vestir` so
	/// cuidava de cabelo/corpo/tinta. Eram duas descricoes do mesmo personagem, e a do `Vestir` era
	/// a incompleta -- entao todo degrau intermediario herdava calado o que estivesse ligado antes.
	/// Foi assim que o dono viu "os efeitos dos raiozinhos continuam" ao subir de SSJ2 pra SSJ3: o
	/// primeiro beat da cena veste a BASE, e vestir a base nao desligava faisca nenhuma.
	///
	/// Hoje ha uma descricao so (ver `Vestir`), e o `Assumir` e o degrau final dela.
	/// ==========================================================================================
	/// </summary>
	private void Assumir()
	{
		if (DemonEvoluindo)
		{
			_auraT = -1;
			_auraPivo.Visible = false;
		}
		// ============================ QUEM ACENDEU, APAGA -- E APAGA AQUI ============================
		// O dono: "ele vai virar o oozaru e nesse momento a aura desativa". Nao ha um
		// `Efeito.ApagarAura` porque nao precisa haver: a aura base e um EMPRESTIMO que dura da
		// cena ate a forma ficar, e "a forma ficou" e exatamente este metodo. Um flag separado
		// deixaria possivel escrever uma cena que acende e nunca apaga.
		//
		// ANTES DO `Vestir`, e a ordem e a regra: quem prepara a aura hoje e o `Vestir` (ver la), e
		// `Preparar` num node ACESO troca a cor sem apagar (ver `Aura.Preparar`) -- apagar depois
		// desligaria tambem a cor que a forma acabou de guardar. E e este `false` que abre o desvio
		// do `Vestir`: enquanto o emprestimo dura, ele nao encosta na aura.
		if (_auraBaseAcesa)
		{
			_auraBaseAcesa = false;
			_alvo.GetNodeOrNull<Aura>("Aura")?.Apagar();
		}

		// ============================ E O PISCAR ACABA AQUI, PELA MESMA REGRA DA AURA ============================
		// O piscar e um estado que a cena acende e que a cena tem que apagar -- exatamente como o
		// emprestimo da aura base logo acima, e pelo mesmo motivo: nao ha `Efeito.ParaDePiscar` porque
		// nao precisa haver. "A forma ficou" e este metodo, e um beat separado pra desligar tornaria
		// possivel escrever uma cena que pisca pra sempre.
		//
		// ANTES DO `Vestir`, senao o `_Process` do proximo quadro trocaria o cabelo por cima da forma
		// que acabou de ficar. Nao ha nada a restaurar aqui: o `Vestir` da linha de baixo escreve o
		// penteado definitivo, qualquer que seja o lado em que a piscada parou.
		// ====================================================================================================
		_piscaLigada = false;

		// ============================ E A SILHUETA DE LUZ SE APAGA AQUI, PELA MESMA REGRA DOS DOIS ACIMA ============================
		// O `BioLabEvolve()` do DM tira os dois overlays no CLIMAX (`overlayList -= I`,
		// `overlayList -= MORPH`, `DNALabs.dm:611-613`) -- e as outras duas cinematicas do bio
		// simplesmente esquecem (`imperfecttrans.dm:7`, `perfecttrans.dm:7`: `+=` sem `-=` e sem
		// `overlaychanged = 1`). Aqui quem apaga e a virada, entao nao ha versao que esqueca.
		// ==========================================================================================================================
		ApagarSilhueta();
		// (2026-10-16) E A PASSAGEM, pela mesma regra: a metamorfose sai no MESMO quadro em que o corpo novo entra (o `Vestir` e o
		// `Virar` logo abaixo) -- nenhum quadro de corpo velho no meio. Ver `Efeito.Passagem`.
		ApagarPassagem();
		// (2026-10-19) E A CAMADA DA CENA -- o `removeOverlay(fd_menacing_red)` do climax do DM (`IcerTransform.dm:256`).
		ApagarColadaDaCena();

		// ============================ E QUANDO NAO HA FORMA, A VIRADA NAO VESTE NINGUEM ============================
		// Este e o ponto em que o <see cref="Efeito.Assumir"/> deixa de ser "assumir a forma" e passa a
		// ser o que ele sempre foi estruturalmente: a VIRADA da cena (ver o bit no Core). Na furia a
		// virada e a erupcao -- a cratera e o `powerup.wav` de `Murder.dm:158-160` --, e o DM nao
		// escreve cabelo, aura nem contorno em lugar nenhum daquele proc.
		//
		// `Vestir(null)` NAO seria "nao fazer nada": ele desfaz sprite, tinta e rabo (ver
		// `VestirAFormaSemCena` no `World`), ou seja um SSJ3 que perdesse um amigo voltaria ao normal
		// no meio da propria furia. Por isso a pergunta, e nao um `?`.
		//
		// As duas linhas de cima FICAM valendo mesmo sem forma, e de proposito: se um roteiro futuro de
		// cena sem forma acender a aura base ou o piscar, quem os apaga continua sendo a virada.
		// ======================================================================================================
		Pedaco("a aura base, o piscar e a silhueta devolvidos");
		if (_forma != null) Vestir(_forma);

		// (2026-10-25) E AS ESTREIAS DIVINAS COMECAM A CAUDA AQUI, depois de a forma vestir o corpo: o preto da sombra escoa por cima dela.
		VirarAEstreiaDivina();

		// ============================ E QUEM ESPERAVA A CENA ACABAR ENTRA AQUI, POR ULTIMO ============================
		// O <see cref="Virar"/> e o instante unico de "a cena acabou" (ver o campo `_naVirada`). Ele vem
		// DEPOIS do `ApagarSilhueta` e do `Vestir` porque essa e a ordem literal do clímax do DM: o
		// contorno SAI (`overlayList -= MORPH`, `DNALabs.dm:614`) e so entao a aparencia nova ENTRA
		// (`icon = ...`, `DNALabs.dm:617`). Invertido, a silhueta de luz do bio ficaria um quadro por
		// cima do corpo novo -- que e, em miniatura, o defeito que este bloco existe pra fechar.
		// =========================================================================================================
		Virar();
	}

	/// <summary>
	/// ============================ O INSTANTE UNICO EM QUE "A CENA ACABOU" ============================
	/// O dono, duas vezes, com o mesmo formato de queixa: *"tem transformacao q estao criando a CRATERA
	/// NO MEIO da cinematica (deveria ser sempre no FINAL)"* e *"o bio androide ta MUDANDO O CORPO ANTES
	/// DA CINEMATICA ACABAR"*. **Efeito que pertence ao FIM acontecendo no COMECO** -- e nas duas vezes a
	/// causa foi a mesma: o efeito tinha relogio PROPRIO em vez de pendurar no da cena.
	///
	/// A cratera foi consertada virando efeito DERIVADO do beat <see cref="Efeito.Assumir"/> (ver
	/// `Cinematica.Beats` no Core). Este metodo e a mesma resposta aberta pra quem esta FORA da cena: o
	/// `World` pendura aqui a aparencia que chegou no meio, e qualquer efeito de fim que nasca amanha
	/// pendura no mesmo lugar em vez de inventar o segundo relogio.
	///
	/// ============================ ELE DISPARA EM TODO CAMINHO DE SAIDA, E ISSO E A REGRA ============================
	/// `Assumir` e o fim BOM. Mas cena tem outros fins (ver <see cref="FimDaCena"/>) -- o teto, o alvo sumindo (morte, troca de zona,
	/// logout), o `_ExitTree` e, desde o pedido 267, a forma trocada pelo servidor (<see cref="AcabarSeViraDepois"/>) --, e todos
	/// passam pelo <see cref="Soltar"/>, que chama isto. **Ninguem pode ficar com a aparencia velha pra
	/// sempre**: uma cena de 28 s interrompida aos 3 s entrega a aparencia nova aos 3 s, adiantada, e
	/// nunca "nunca". E a mesma logica dos tres emprestimos que o `Soltar` ja devolve (a silhueta, o
	/// piscar, a aura base): quem acende apaga em TODO caminho de saida, e nao so no bom.
	///
	/// UMA VEZ SO (`_virou`): o caminho normal passa pelo `Assumir` **e** pelo `_ExitTree` logo depois.
	/// ==========================================================================================================
	/// </summary>
	private Action? _naVirada;

	/// <inheritdoc cref="_naVirada"/>
	private bool _virou;

	/// <summary>
	/// PENDURA UM EFEITO NA VIRADA DESTA CENA -- ver <see cref="_naVirada"/>.
	///
	/// CENA JA VIRADA EXECUTA NA HORA, e nao guarda pra nunca: entre o pacote chegar e este metodo ser
	/// chamado pode ter passado o quadro em que a cena terminou (ou ela pode ter sido interrompida no
	/// mesmo quadro). Guardar num objeto que ja virou seria exatamente o "ficar com a aparencia velha
	/// pra sempre" que a regra proibe.
	/// </summary>
	public void NaVirada(Action oQue)
	{
		if (_virou) { oQue(); return; }
		_naVirada += oQue;
	}

	/// <inheritdoc cref="_naVirada"/>
	private void Virar()
	{
		if (_virou) return;
		_virou = true;
		// LIMPA ANTES DE CHAMAR: um efeito de fim pode pendurar outro (o `NaVirada` de cima ja
		// executa na hora quando `_virou`), e sem isto a lista mudaria durante a propria chamada.
		Action? oQue = _naVirada;
		_naVirada = null;
		oQue?.Invoke();
	}

	/// <summary>
	/// O CORPO QUE ESTA CENA ESTA TOCANDO. E como o `World` acha "a cena de fulano" pra pendurar nela
	/// -- ver <see cref="NaVirada"/>. Perguntar ao node em vez de manter um mapa `id -> cena` no
	/// `World` e o que impede um segundo registro pra envelhecer sozinho: a cena morre e a resposta
	/// morre junto, sem ninguem ter que lembrar de apagar linha.
	/// </summary>
	public Node2D AlvoDaCena => _alvo;

	/// <summary>Esta cena ainda esta rodando? DERIVADO do <see cref="_fim"/>, pela mesma razao do
	/// <see cref="AcabouDeTeste"/>.</summary>
	public bool Rodando => _fim == FimDaCena.Rodando;

	// (2026-12-16, o pedido 403) Soltar tambem ao cancelar antes dos 28 s. Libera a camera, a pose e a entrada do jogador.
	internal void InterromperEvolucaoDoDemon()
	{
		if (!Rodando || !DemonEvoluindo) return;
		_fim = FimDaCena.FormaMudou;
		Soltar();
		QueueFree();
	}

	/// <summary>
	/// (2026-10-16) QUANTO FALTA PRA VIRADA desta cena, em segundos do relogio dela -- zero se ja virou. E por ele que o `World` escolhe,
	/// entre duas cenas no mesmo corpo, a que guarda a aparencia nova (ver `World.CenaEmCurso`).
	/// </summary>
	public double FaltaPraVirada => _virou ? 0 : Math.Max(0, _cena.SegundosAteAVirada - _t);

	/// <summary>
	/// (2026-11-29, o pedido 267) O SERVIDOR TROCOU A FORMA DESTE CORPO POR OUTRA. A cena que ainda fosse virar DEPOIS de a forma nova
	/// estar vestida acaba agora, sem vestir a dela (<see cref="FimDaCena.FormaMudou"/>) -- o `World.AoMudarForma` pergunta isto a toda
	/// cena do corpo, antes de escrever a forma nova. E o que eu disse ao dono no fecho do pedido 266: a cena nunca deixa no boneco uma
	/// forma que o servidor ja trocou.
	///
	/// MEDIDO ANTES (2026-11-29, a sonda do pedido 266; e a do 262, com o X): nada encerrava a cena quando a forma dela era trocada, e
	/// cada cena vestia a propria forma na virada -- o boneco terminava com o cabelo da cena que virava POR ULTIMO, e nao com o da forma
	/// do servidor. Com a forma de baixo em 50% de maestria ou mais (ela entra sem cena): o X no instante em que o servidor solta o
	/// corpo (ele solta de 20 a 70 ms antes da virada na tela, 12 de 12 vezes) descia a forma, e a virada vestia a de cima em seguida
	/// (2 de 2); e o X entre a virada e o raio da cauda da cena curta do Super Saiyajin 2 deixava as faiscas dele num boneco que o
	/// servidor tinha no Super Saiyajin (1 de 1). E com a forma caindo no meio da estreia o cliente seguia a cena inteira -- o corpo
	/// preso por mais 18,3 s e a interface fora da tela por mais 20,7 s.
	/// E NAS REGUAS NOVAS, no jogo de antes: (2026-11-29, a rodada `va2`, duas corridas iguais) -- o X mandado quando o servidor
	/// soltava o corpo (faltavam 0,04 s pra virada na tela) descia pro Super Saiyajin, e dois segundos depois o boneco vestia o Super
	/// Saiyajin 2, com a faisca; a base devolvida pelo servidor aos 4 s da estreia deixava a cena rodando, a interface fora da tela e o
	/// corpo preso; e o Super Saiyajin 2 posto aos 2 s da cena curta do Super Saiyajin deixava duas cenas e duas travas de pose no
	/// boneco, que terminava com o cabelo do Super Saiyajin, sem faisca.
	///
	/// QUEM FICA: (1) a cena da MESMA forma -- o pacote de estado (quem domina a forma, quem entra na zona) nao troca forma nenhuma;
	/// (2) a cena sem forma (a furia, a fusao, o bio) e a do Oozaru, que nao e degrau da escada: quem o veste e o desfaz e o pacote
	/// dele; (3) a cena que vira ANTES de a forma nova ser vestida. <paramref name="viradaDaNova"/> e quanto falta pra isso: zero
	/// quando a forma nova entra sem cena, o tempo ate a virada quando ela tem cena. Essa cena veste a forma de ONDE o corpo vem, e
	/// a cena nova veste a de agora por cima, depois -- a ordem certa. E o caso de quem pede a forma seguinte no instante em que o
	/// servidor solta o corpo, um instante antes da virada na tela: cortar ali tiraria o desfecho de uma transformacao que acabou.
	/// (A cena que fica segue escrevendo no corpo como sempre -- a virada dela, o raio da cauda --, e quem fecha a aparencia e a virada
	/// da cena nova.)
	/// </summary>
	internal void AcabarSeViraDepois(FormaDef? agora, double viradaDaNova)
	{
		if (_fim != FimDaCena.Rodando || _forma == null || _forma.Id == agora?.Id || Catalogo.NaoSeSobePraEla(_forma)) return;
		if (FaltaPraVirada < viradaDaNova) return;
		_fim = FimDaCena.FormaMudou;
		Soltar();
		QueueFree();
	}

	/// <summary>
	/// VESTE O DEGRAU SEGUINTE DA ESCADA -- o <see cref="Efeito.VesteDegrau"/>.
	///
	/// O contador e a UNICA memoria disto: o beat nao diz qual degrau quer, ele diz "o proximo". A
	/// tabela vem do Core (<see cref="Jandirus.Core.Forms.Cinematicas.EscadaDaCena"/>) e e guardada
	/// aqui porque ela aloca -- e uma cena pode pedir varias.
	///
	/// BEAT A MAIS NAO VESTE NADA: uma cena com mais `VesteDegrau` do que a escada tem degraus e
	/// erro de quem escreveu a cena, e a bancada o acusa (`--diagforma`). Repetir o ultimo degrau
	/// aqui esconderia isso atras de um instante em que nada muda, que e o defeito mais dificil de
	/// perceber que existe.
	/// </summary>
	private void VestirODegrauSeguinte()
	{
		// SEM FORMA NAO HA ESCADA -- e nao ha o que vestir. `EscadaDaCena` deriva os degraus ABAIXO da
		// forma da cena; sem forma a pergunta nao existe.
		if (_forma == null) return;
		_escada ??= Jandirus.Core.Forms.Cinematicas.EscadaDaCena(_forma);
		if (_degrau >= _escada.Length) return;

		// ============================ O PISCAR CEDE A ESCADA ============================
		// Os dois escrevem cabelo, e por dois relogios diferentes: o degrau e um ESTADO que a cena
		// narra (*"o que voce esta vendo agora e o meu estado normal"*), o piscar e uma textura que
		// troca duas vezes por segundo. Rodando juntos, o piscar apagaria o degrau meio segundo depois
		// de ele ser vestido -- e o defeito seria o mesmo que o `Vestir` existe pra fechar (descricao
		// parcial sobrescrevendo pedaco de outra), so que oscilando.
		//
		// QUEM CEDE E O PISCAR, e nao o contrario, porque a escada CONTA a cena e o piscar so a
		// tempera: uma fala sobre um cabelo errado e um defeito que o jogador le; um cabelo que parou
		// de piscar e uma cena mais calma.
		//
		// E ISTO NAO MUDA NADA HOJE -- e de proposito. Nenhuma cena tem as duas bandeiras (as tres que
		// piscam sao `ssj1`, `future_ssj` e `primal_c_type`, e nenhuma veste degrau; a unica que veste
		// e a do `ssj3`, que nao pisca), e a bancada tranca isso como invariante. Esta linha e a rede
		// embaixo: no dia em que alguem escrever as duas juntas numa cena nova, ela sai calma em vez de
		// sair quebrada. O `Disparar` ja ajuda -- ele chama este metodo ANTES do bloco do piscar.
		// ============================================================================
		_piscaLigada = false;

		Vestir(_escada[_degrau++]);
	}

	private FormaDef[]? _escada;
	private int _degrau;

	/// <summary>
	/// POE A APARENCIA DE UMA FORMA NO CORPO -- a aparencia INTEIRA: penteado, corpo proprio, tinta
	/// do rabo, faisca, cor/folha da aura, folha da carga e contorno. E o irmao do
	/// <see cref="Jandirus.Client.World.VestirAFormaSemCena"/>, que faz o mesmo fora de cinematica.
	///
	/// ============================ ELE PRECISA DESCREVER TUDO, E NAO SO O QUE MUDA ============================
	/// Ele descrevia so cabelo/corpo/tinta, e o resto (raios, aura, carga) era escrito uma vez so, no
	/// `Assumir`. Descricao parcial nao VESTE: ela sobrescreve um pedaco e deixa o resto do degrau
	/// ANTERIOR no corpo.
	///
	/// Foi o defeito que o dono viu: em SSJ2, iniciar a cena do SSJ3 faz o primeiro beat vestir a BASE
	/// ("o que voce esta vendo agora e o meu estado normal") -- e o cabelo voltava ao preto com a
	/// faisca azul do SSJ2 ainda crepitando por cima, porque desligar raio nao era trabalho de
	/// ninguem. A aura preparada e a folha da carga tinham exatamente a mesma falha, calada: quem
	/// segurasse o C no meio da cena veria a chama do Super Saiyajin num corpo em forma base.
	///
	/// A regra que fecha a familia inteira: **se e possivel ver, sai daqui**. Efeito novo que o
	/// `Assumir` acenda por fora renasce como este mesmo defeito com outro nome.
	/// =========================================================================================================
	///
	/// ============================ UM SO LUGAR DECIDE COMO UMA FORMA SE PARECE ============================
	/// Estas linhas eram do `Assumir`; os degraus intermediarios precisavam das MESMAS quatro, e uma
	/// segunda copia envelheceria contra a primeira -- e o modo de falha seria "a cena mostra um SSJ1
	/// diferente do SSJ1 de verdade", que ninguem liga a esta funcao.
	///
	/// ============================ A ORDEM MUDOU, E ELA ERA DEFEITO ============================
	/// No `Assumir` a tinta vinha ANTES do `CorpoDaForma`. `PintarCabelo` pinta o rabo BASE e desiste
	/// quando a forma traz o proprio corpo (`CharacterVisual.PintarCabelo:215`) -- rodando antes, o
	/// SSJ4 e o Oozaru tingiam de dourado um rabo que o `CorpoDaForma` esconderia na linha seguinte,
	/// deixando a tinta armada pra reaparecer no reverter. E o mesmo risco que o comentario de la ja
	/// descrevia, e a ordem certa e a que o `World.VestirAFormaSemCena` usa.
	/// ==============================================================================================
	/// </summary>
	private void Vestir(FormaDef d)
	{
		// A BASE NAO E FORMA NENHUMA, e tres das linhas abaixo perguntam isso. Ela aparece aqui como
		// degrau de verdade (e o primeiro da escada do SSJ3, o `RemoveHair()` de `SSJ3Cinematic.dm:12`),
		// entao "vestir" tem que saber desfazer tanto quanto sabe fazer.
		bool ehBase = d.Id == Jandirus.Core.Forms.Catalogo.IdBase;

		// O QUE O CORPO ESTA VESTINDO AGORA -- e o outro lado da piscada, e o valor de volta se a cena
		// morrer no meio de uma. `null` (a base) e o valor inicial e ele e legitimo: ate o primeiro
		// `Vestir` o corpo esta como o `World.AoMudarForma` o deixou, que numa cena e "sem mexer".
		// Ver `_vestido`.
		_vestido = ehBase ? null : d;

		// O BONECO PODE FALTAR E O RESTO NAO PODE PARAR POR ISSO. Este metodo saia com um `return`
		// quando o `Visual` nao existia, e com a faisca e a aura morando aqui esse `return` deixaria
		// de ser inofensivo: um corpo sem `CharacterVisual` (o macaco em construcao, um remoto que
		// ainda esta nascendo) ficaria com os raios do degrau anterior pra sempre.
		var vis = _alvo.GetNodeOrNull<CharacterVisual>("Visual");

		// PRIMEIRO AS CAMADAS: `CorpoDaForma` cria a camada da pelagem do SSJ4 com material novo, e
		// uniform novo nasce zerado -- escrevendo o contorno antes, a pelagem estreava sem ele.
		// Mesma ordem do `World.AoMudarForma`.
		Pedaco("o vestir: antes das camadas");
		vis?.CorpoDaForma(d);
		Pedaco("o vestir: o corpo proprio da forma");
		// UMA CHAMADA, e a ordem entre sprite, tinta e rabo mora dentro dela -- ver
		// `CharacterVisual.VestirCabeloDaForma` e o bloco de cima sobre a ordem contra o `CorpoDaForma`.
		vis?.VestirCabeloDaForma(d);
		Pedaco("o vestir: o cabelo");
		// O OVERLAY COLADO NO CORPO. Junto das outras duas e pelo mesmo motivo de ordem: as tres
		// mexem em CAMADAS, e o contorno/faisca daqui pra baixo escreve nos materiais delas.
		vis?.ColadasDaForma(d);
		Pedaco("o vestir: as coladas");

		// ============================ A FAISCA, E ELA E DOS DOIS CORPOS ============================
		// `Raios > 0` E NAO "tem forma": o SSJ1 e o SSJ4 tem `Raios = 0` e ligar o node pra emitir zero
		// raio seria um `_Process` e um sorteio por quadro pra nao desenhar nada. O mesmo teste do
		// `World.AcenderFormaNoCorpo`, que e quem faz isto quando nao ha cena.
		//
		// SEM PERGUNTAR DE QUEM E O CORPO: a faisca e da FORMA, e quem esta transformado a solta na
		// propria tela tambem. (Havia um `if (_souEu) return` logo abaixo, por causa do contorno; ele
		// morreu junto com o contorno daqui -- ver o bloco no fim deste metodo.)
		if (_alvo.GetNodeOrNull<RaiosDaForma>("Raios") is { } raios)
			raios.Definir(d.Raios > 0, new Color(Jandirus.Core.Forms.Catalogo.CorDosRaios(d)), d.Raios);
		Pedaco("o vestir: a faisca");

		// ============================ A NEBULOSA, PELO MESMO MOTIVO DA FAISCA ============================
		// Ela e da FORMA e nao do Ki, entao vale nos dois corpos sem perguntar de quem eles sao --
		// mesma razao escrita no bloco de cima. E entra AQUI, no `Vestir`, e nao no `Assumir`: o `Vestir` e
		// o unico lugar que descreve como uma forma se PARECE, e um degrau intermediario da cena que
		// nao passasse por ele deixaria a nuvem do degrau anterior acesa.
		//
		// A BASE APAGA SOZINHA: ela esta na linha Saiyajin do catalogo, e a paleta so existe pra a linha
		// do Ultra Instinto e pro `ultra_ego`. Nao ha `if (ehBase)` aqui de proposito -- seria uma
		// segunda verdade sobre a mesma pergunta.
		//
		// E A COR VEM JUNTA, no mesmo `nulo = apagar`: a nuvem tem duas paletas (indigo e roxa) desde o
		// pedido do Ultra Ego, e quem escolhe e o Core. Ver `NebulosaDaForma.Definir` pra o porque de
		// isto nao ser um `bool` mais uma chamada de cor.
		// ==============================================================================================
		if (_alvo.GetNodeOrNull<NebulosaDaForma>("Nebulosa") is { } nebulosa)
			nebulosa.Definir(Jandirus.Core.Forms.Catalogo.PaletaDaNebulosa(d));
		Pedaco("o vestir: a nebulosa");

		// ============================ A AURA E A CARGA: A COR E A FOLHA, NAO O ACENDER ============================
		// PREPARA, NAO ACENDE -- nem na estreia. A cinematica tem os proprios efeitos (a aura GRANDE,
		// os raios, a cratera); a aura persistente so nasce da carga ou da sobrecarga. O que se escreve
		// aqui e com que cara ela sairia SE alguem a acendesse -- e alguem acende: a tecla C.
		//
		// A FOLHA ANTES DA COR, e sao DUAS folhas porque sao dois desenhos da mesma chama (o node
		// `Aura` e a `CargaVisual`). Sem elas, carregar Ki no meio da cena desenha a chama do degrau
		// errado: a do Super Saiyajin num corpo que acabou de vestir a base, ou a da base num corpo que
		// ja e SSJ2.
		//
		// NA BASE A COR E O `CorDoKiCru` e nao o `d.Aura`, que la e `ffffff`: branco multiplicando a
		// folha colorivel APAGA a arte (defeito ja pago uma vez -- ver `Aura.Acender`). E a mesma
		// escolha que o `World.PrepararAuraDaForma` faz no ramo do `def == null`.
		//
		// ENQUANTO A AURA BASE EMPRESTADA ESTIVER ACESA ELA E A DONA DO NODE: `Preparar` num node ACESO
		// repinta na hora (ver `Aura.Preparar`), entao um degrau vestido durante o emprestimo trocaria a
		// cor de uma aura que a cena esta usando. Quem devolve o emprestimo e o `Assumir`, e ele o faz
		// ANTES de vestir -- por isso a forma final nunca cai neste desvio.
		if (!_auraBaseAcesa && _alvo.GetNodeOrNull<Aura>("Aura") is { } aura)
		{
			aura.Folha(Jandirus.Core.Forms.Catalogo.Folha(d));
			// O TERCEIRO ARGUMENTO E A GUARDA DA LUZ (o outro lugar que a escreve e o
			// `World.PrepararAuraDaForma`): `ehBase` e nao ter forma, e sem forma este node nao acende
			// por Ki nenhum. Ver `Aura.Aplicar`. Vale tambem pros degraus INTERMEDIARIOS da cena -- o
			// primeiro beat veste a BASE, e vestir a base tem que APAGAR a luz de quem estava segurando
			// C, senao a "base" da cinematica continuaria iluminando.
			//
			// A COR E A FORCA VEM DAS MESMAS DUAS FUNCOES que a chama da cena usa logo abaixo (e que o
			// `World` usa fora da cinematica): eram duas contas escritas a mao aqui, e a terceira copia
			// nasceria agora. Ver `Aura.CorDaChamaDe`.
			// A FORMA INTEIRA, e nao o par (cor, forca) ja resolvido: quem tem a cor PESSOAL deste
			// corpo em maos e o proprio node (ver `Aura.Preparar`). Este era o segundo dos dois
			// lugares que escreviam as duas contas a mao.
			aura.Preparar(d, !ehBase);
		}
		_alvo.GetNodeOrNull<CargaVisual>("Carga")?.Folha(Jandirus.Core.Forms.Catalogo.Folha(d));
		Pedaco("o vestir: a aura e a carga");

		// ============================ E A CHAMA DA CENA VESTE O MESMO DEGRAU ============================
		// O terceiro desenho da mesma arte -- ver `ChamaDoDegrau`. Ele entra AQUI, junto dos outros dois,
		// exatamente pela regra que o cabecalho deste metodo escreve: **se e possivel ver, sai daqui**.
		// Deixa-lo no `Assumir` seria a segunda descricao do personagem de novo, e a cena do SSJ3 mostraria
		// a aura do SSJ3 por cima de um corpo que ainda esta em SSJ1.
		//
		// NAO ACENDE: quem acende e o beat `Efeito.AuraGrande` (`_auraT`). Aqui so se diz com que cara ela
		// sai -- a mesma divisao "prepara, mas nao acende" do node `Aura` logo acima.
		// ==========================================================================================
		ChamaDoDegrau(d);
		Pedaco("o vestir: a chama da cena");

		// ============================ O CONTORNO NAO SAI DAQUI, E NEM DO CORPO ALHEIO ============================
		// Aqui morava um `if (_souEu) return;` seguido de um `vis.AuraDaForma(CorDoContorno(d),
		// 0.35 + d.Intensidade * 0.13, ...)`: no corpo do dono da tela o contorno ja era do KI
		// (`World.AplicarContorno`), e no corpo ALHEIO era da FORMA, com a conta velha.
		//
		// Aquilo era a TERCEIRA escrita do mesmo pixel (as outras duas eram o `World.AcenderFormaNoCorpo`
		// e o cache do `World`), e a justificativa -- *"o cliente nao sabe o Ki alheio"* -- caducou: o bit
		// `EntityState.Sobrecarregado` viaja no snapshot por corpo. Hoje ha um dono so, e ele vale nos dois
		// corpos; ver `World._sobrecarregados`.
		//
		// E NAO FICA BURACO DE ORDEM: o `CorpoDaForma` la em cima cria camada nova com uniform zerado, mas
		// o `_Process` do `CharacterVisual` reescreve o contorno em TODAS as camadas de silhueta enquanto
		// ele estiver aceso (`EscreverContorno`) -- entao a pelagem que nasce no meio da cena se acerta no
		// quadro seguinte, e apagada nao ha o que acertar.
		// ====================================================================================================
	}

	/// <summary>
	/// VESTE UMA FORMA NESTE CORPO AGORA, sem esperar o beat. So pra bancada -- ver
	/// `RoboDeForma.AAparenciaInteiraDoDegrau`.
	///
	/// CHAMA O METODO DE PRODUCAO e nao uma copia dele, e isso e a checagem inteira: o que a bancada
	/// prova aqui e que UMA descricao veste o corpo todo. Uma segunda porta "equivalente" seria a
	/// segunda descricao de novo -- exatamente o defeito que o <see cref="Vestir"/> existe pra fechar.
	/// </summary>
	public void VestirDeTeste(FormaDef d) => Vestir(d);

	/// <summary>As folhas da forma ja foram pedidas a thread de carga? Ver <see cref="AdiantarAsFolhasDaForma"/>.</summary>
	private bool _folhasPedidas;

	/// <summary>
	/// ============================ AS FOLHAS DA FORMA CHEGAM ANTES DO BEAT QUE AS VESTE ============================
	/// O penteado, o corpo proprio e as coladas da forma eram lidos do disco, pela thread principal, no quadro em que
	/// eram vestidos pela primeira vez -- e esse quadro e o do beat que ASSUME, o instante mais visto da cena (ou o da
	/// primeira piscada de cabelo, nas tres cenas que piscam). MEDIDO em 2026-10-08 pela `--diagestouro --temas
	/// --cenas`, cada folha no pedaco dela: o penteado 6,5 a 9,4 ms, o corpo do SSJ4 7,0, a colada do Blue 9,9.
	///
	/// A CENA SABE A FORMA DESDE QUE NASCE, e o corpo sabe que folhas ela lhe pede (`CharacterVisual.FolhasDaForma`:
	/// a resposta depende do penteado, da pele e da ficha de quem se transforma -- por isso isto nao e do lobby).
	/// Entao a cena as pede a thread de carga logo no comeco, pela porta das folhas (`FolhasPresas.Adiantar`), e as
	/// recolhe conforme chegam: quando o beat for vestir, elas ja estao presas.
	///
	/// NO PRIMEIRO QUADRO CALMO, e nao no `_Ready`: achar o penteado da forma varre a pasta atras da variante
	/// (`CabelosDeForma.De`, uma vez por penteado e sufixo), e o quadro em que a cena nasce e o do beat zero ja tem
	/// a conta deles pra pagar. O primeiro beat que veste alguma coisa esta a um quarto de segundo dali, no minimo.
	///
	/// QUEM NAO CHEGAR A TEMPO NAO QUEBRA NADA: o `FolhasPresas.Carregar` do beat espera a leitura que ja comecou --
	/// no pior caso, o que ele esperava antes.
	/// ==============================================================================================================
	/// </summary>
	private void AdiantarAsFolhasDaForma(bool quadroCalmo)
	{
		if (!_folhasPedidas && quadroCalmo)
		{
			_folhasPedidas = true;
			if (!Aquecimento.SemAdiantarACenaDeTeste && _forma != null
				&& _alvo.GetNodeOrNull<CharacterVisual>("Visual") is { } vis)
			{
				// OS DEGRAUS QUE A CENA VESTE NO CAMINHO (so a do SSJ3, hoje) e, por ultimo, a forma.
				if (Array.Exists(_cena.Beats, b => b.Faz.HasFlag(Efeito.VesteDegrau)))
					foreach (FormaDef degrau in Cinematicas.EscadaDaCena(_forma))
						vis.AdiantarAForma(degrau);
				vis.AdiantarAForma(_forma);
			}
		}

		// O QUE A THREAD JA ENTREGOU PASSA A ESTAR PRESO, um ou dois quadros depois do pedido.
		FolhasPresas.RecolherAsAdiantadas();
	}

	/// <summary>Os oito feixes de chao DESTA cena, na cor dos raios dela. Ver <see cref="MontarOsFeixes"/>.</summary>
	private void Feixes() => MontarOsFeixes(this, _corRaios);

	/// <summary>
	/// O ENSAIO DO LOBBY (ver `Aquecimento.AtosDosRaios`): os oito feixes de chao, pela receita de producao
	/// (<see cref="MontarOsFeixes"/>), em volta de um ponto do palco fora da tela -- pra a pipeline do raio desenhado
	/// por SPRITE ser montada ALI, e nao no quadro do primeiro beat de feixes do processo (aos 6 s da primeira
	/// cinematica de quase toda forma). Sem cena: os feixes nao precisam de nada dela alem da cor, e uma cena de
	/// ensaio nao dispara beat nenhum (ver <see cref="Ensaiar"/>). Morrem sozinhos em 0,75 s, ou antes, com o palco.
	/// </summary>
	public static void EnsaiarOsFeixes(Node2D pai, Vector2 onde)
	{
		var chao = new Node2D { Name = "FeixesDoEnsaio", Position = onde };
		pai.AddChild(chao);
		MontarOsFeixes(chao, Colors.White);
	}

	/// <summary>
	/// OS OITO FEIXES DE CHAO -- `Electricgroundbeam.dmi` saindo nas 8 direcoes.
	///
	/// Reaproveita o shader do raio: um feixe e um raio esticado, apontado pra fora. Fazer um
	/// segundo shader quase igual seria pagar duas vezes pelo mesmo desenho.
	///
	/// ESTATICO, com o pai e a cor vindos de fora: a cena os pendura em si mesma (<see cref="Feixes"/>) e o ensaio do
	/// aquecimento num node do palco (<see cref="EnsaiarOsFeixes"/>). A receita e UMA, e e isso que faz a pipeline
	/// montada no ensaio ser a que a cena acha pronta.
	/// </summary>
	private static void MontarOsFeixes(Node2D pai, Color cor)
	{
		var sh = ResourceLoader.Load<Shader>("res://Assets/Shaders/RaioDaForma.gdshader");
		if (sh == null) return;

		var img = Image.CreateEmpty(10, 40, false, Image.Format.Rgba8);
		img.Fill(Colors.White);
		ImageTexture tex = ImageTexture.CreateFromImage(img);

		for (int i = 0; i < 8; i++)
		{
			var m = new ShaderMaterial { Shader = sh };
			// O FEIXE E RAIO, e nao aura: ele reusa o `RaioDaForma.gdshader` logo acima e desenha a
			// mesma eletricidade deitada no chao. Entao ele segue a cor dos RAIOS -- no SSJ2 e no
			// SSJ3 os oito feixes saem azuis junto com a faisca, e nao dourados por conta propria.
			m.SetShaderParameter("cor", cor);
			m.SetShaderParameter("zigue", 0.16f);
			m.SetShaderParameter("grossura", 0.07f);
			m.SetShaderParameter("halo", 1.4f);

			// ============================ O FEIXE NAO E UM RAIOZINHO ============================
			// O afinamento pedido pelo dono ("uns sao mt coisa") e dos raios que correm NO CORPO, e
			// mora no padrao do shader -- que este feixe herdaria por reusar o mesmo arquivo. Ele
			// se prende no 1,0 porque o quad dele tem 10 px de largura contra os 16 do raio: os
			// mesmos 0,07 de grossura ja dao um traco mais FINO em pixel de tela, e afinar de novo
			// deixaria os oito feixes do chao com meio pixel de nucleo -- some contra o clarao da
			// cinematica.
			//
			// E a variacao fica em zero porque os oito saem JUNTOS e em leque: a graca deles e a
			// simetria da estrela. Grossura sorteada aqui nao le como acaso, le como feixe torto.
			m.SetShaderParameter("afinar", 1.0f);
			m.SetShaderParameter("variacao_grossura", 0.0f);

			float ang = i * Mathf.Pi / 4f;
			var s = new Sprite2D
			{
				Texture = tex,
				Material = m,
				Rotation = ang,
				Position = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * 26,
				Scale = new Vector2(1, 1.5f),
				ZIndex = 4,
				ZAsRelative = false,
			};
			pai.AddChild(s);

			// O FEIXE VIAJA PRA FORA e apaga. `spawn walk(A, dir, 2)` + `spawn(50) del(A)` no DM.
			Tween tw = pai.CreateTween().SetParallel();
			tw.TweenProperty(s, "position", s.Position * 3.4f, 0.75);
			tw.TweenProperty(s, "modulate:a", 0f, 0.75);
			tw.Chain().TweenCallback(Callable.From(s.QueueFree));
		}
	}

	// ======================================================================================
	//  OS TRES EFEITOS DO ENCHIMENTO -- ver `Efeito.AnelDeChoque`, `ClaraoDeTela` e
	//  `DescargaNoCeu` no Core, que e onde esta escrito o que e porte e o que e invencao.
	// ======================================================================================

	/// <summary>
	/// QUE TAMANHO TEM O ANEL, em tiles. TRES, e agora o numero e do DM e nao de uma coincidencia:
	/// `createShockwavemisc(loc,3)` -- o raio com que os quatro procs de surto (`SSj4FP` e irmaos)
	/// abrem, e o mesmo do `BeastUp` (`Mystic.dm:142`).
	///
	/// A justificativa ANTIGA era outra e morreu neste passe: "a mesma conta do `TilesEmVolta`, o
	/// sorteio das pedras cobre 3 tiles pra cada lado". O sorteio das pedras deixou de ser 3 (ele e
	/// medido da camera agora, ver <see cref="_alcanceX"/>), e amarrar o anel a ele teria dobrado o
	/// anel de tabela -- num efeito de que o dono nao reclamou. Sao duas coisas diferentes: a pedra e
	/// o CHAO que se solta, e o anel e o AR sendo empurrado.
	///
	/// Escrever o pixel envelheceria calado no dia em que o tile mudasse -- o mesmo motivo pelo qual
	/// o <see cref="Cinematicas.TilesDoTremorCheio"/> tambem esta em tiles.
	/// </summary>
	private const float RaioDoAnelEmTiles = 3f;

	/// <summary>
	/// O ANEL DE CHOQUE -- e ele e o `CombatFx.Onda` do combate, sem uma linha de desenho nova.
	///
	/// ============================ POR QUE A COR E A DA AURA, E NAO A DOS RAIOS ============================
	/// Os feixes de chao usam <see cref="_corRaios"/> porque feixe E raio (ver `Feixes`). O anel nao e
	/// eletricidade: e o ar sendo empurrado pelo poder que acabou de ser solto, entao ele e da cor do
	/// PODER. No SSJ2 os oito feixes saem azuis e o anel sai dourado, e isso e o certo -- sao duas
	/// coisas diferentes acontecendo no mesmo instante.
	/// ================================================================================================
	///
	/// SEMITRANSPARENTE de proposito. Opaco ele vira um disco no chao; a 0,75 ele le como deslocamento
	/// de ar, que e o que a onda do DM (`createShockwavemisc`) contava.
	/// </summary>
	private void Anel(float raio = RaioDoAnelEmTiles)
	{
		AneisDeTeste++;
		Vector2 pes = _alvo.GlobalPosition + new Vector2(0, MoveRules.FeetOffsetY);
		CombatFx.Onda(_chaoRaiz, pes, raio * ZoneCollision.TileSize,
					  new Color(_corAura.R, _corAura.G, _corAura.B, 0.75f), duracao: 0.5);
	}

	// ============================ AQUI MORAVA O `Cascalho()` ============================
	// Ele soltava tres pontos de `PoeiraDeEstrago` por beat -- 73 beats em 22 cenas, 219 despejos --,
	// e foi cortado pelo dono: *"vc colocou uns efeitos de particula nas cinematicas q parecem q tem
	// uns quadrados marrons caindo e criando uma fumaca parecendo q quebrou uma parede ou objeto,
	// TIRE esse efeito"*.
	//
	// A DESCRICAO BATE COM O CODIGO DE LA, linha por linha (`PoeiraDeEstrago.cs:155,164`): a textura
	// e um `Quadrado(3, pedra)` -- 3x3 px de cor chapada --, a `Gravity` e `(0, 420)` (cai), a cor
	// padrao e `TerraPadrao` = marrom, e o node leva dois sistemas de fumaca junto.
	//
	// **A `PoeiraDeEstrago` NAO foi tocada.** Ela e do estrago de cenario, tem dono proprio e e usada
	// em combate; o defeito era esta classe estar chamando ela. O buraco que ela preenchia (as cenas
	// longas com tela parada) e da PEDRA agora, do inicio ao fim -- ver o bloco do CHAO SOLTO.
	// ==================================================================================

	/// <summary>
	/// UM RAIO CAI DO CEU EM CIMA DE QUEM ESTA VIRANDO.
	///
	/// Uma chamada, e o resto ja existia: <see cref="Iluminacao.Raio"/> -> `ClimaNaTela.Estourar`
	/// desenha o risco em zigue-zague, acende o ceu com forca que cai com a distancia e agenda o
	/// TROVAO pelo tempo que o som leva pra chegar. E o canal da tempestade, reusado.
	///
	/// ============================ SO EM PLANETA, E A PERGUNTA JA ESTAVA RESPONDIDA ============================
	/// Nao ha ceu pra rachar no espaco, dentro de uma nave ou na Sala do Tempo -- e o `_noPlaneta` ja
	/// sabe disso desde o `_Ready`, pela mesma leitura que o tremor de longe usa. Uma segunda pergunta
	/// aqui seria a mesma decisao anotada em dois lugares.
	///
	/// A SEMENTE E SORTEADA e nao viaja: ela existe pra dois jogadores olhando pro MESMO raio verem o
	/// mesmo risco, e isso e do canal do servidor. A cena e do cliente (o mesmo argumento do sorteio
	/// dos tiles das pedras) -- duas telas veem zigue-zagues diferentes, e isso nao e defeito.
	/// ====================================================================================================
	/// </summary>
	private void Descarga()
	{
		if (!_noPlaneta) return;
		DescargasDeTeste++;
		Cair(_alvo.GlobalPosition);
	}

	/// <summary>
	/// CAI UM RAIO NAQUELE PONTO. O unico caminho de desenho de descarga desta classe.
	///
	/// Extraido porque passaram a existir DOIS pedidos de raio -- o pulso do beat
	/// (<see cref="Descarga"/>) e a tempestade da estreia (<see cref="TocarTempestade"/>) -- e duas
	/// chamadas iguais a `Iluminacao.Raio` seriam duas oportunidades de uma delas envelhecer sozinha
	/// no dia em que o canal do clima mudar de assinatura. Os CONTADORES e que continuam separados: e
	/// a bancada que precisa distinguir "o roteiro pediu" de "o estado da cena pediu".
	///
	/// A SEMENTE E SORTEADA AQUI e nao viaja pela rede -- ver <see cref="Descarga"/> sobre isso.
	/// </summary>
	private void Cair(Vector2 onde) =>
		Mundo()?.GetNodeOrNull<Iluminacao>("Iluminacao")?.Raio(onde, GD.Randf() * 1000f);

	// ======================================================================================
	//  A TEMPESTADE DA ESTREIA -- e ela e um ESTADO DA CENA, como a pedra e como o piscar
	// ======================================================================================
	// O dono: *"o ssj1 na cinematica da primeira vez, deveria fazer raios cairem durante TODA a
	// cinematica na regiao q o personagem esta se transformando"*.
	//
	// (2026-12-16, o pedido 406) O Core escolhe a estreia do SSJ1 e a evolucao do Demon, nas duas so
	// a versao cheia. O tocador nao sabe o nome de forma nenhuma, e nao e ele que decide quando a
	// estreia acontece -- essa e a mesma divisao que o `OChaoSeSolta` e o `PiscaCabelo` ja usam.
	//
	// NAO HA DESENHO NOVO: e o `Iluminacao.Raio` -> `ClimaNaTela.Estourar` da tempestade, que ja
	// desenha o risco em zigue-zague, acende o ceu com forca que cai com a distancia e agenda o trovao
	// pelo tempo que o som leva pra chegar. O beat `Efeito.DescargaNoCeu` ja o usava como pulso; aqui
	// ele vira cadencia.

	/// <summary>ONDE a tempestade cai, congelado no comeco da cena. Ver <see cref="MontarATempestade"/>.</summary>
	private Vector2 _centroDaTempestade;

	/// <summary>O buraco do meio, em pixels. Ver <see cref="MontarATempestade"/>.</summary>
	private float _mioloDaTempestade;

	/// <summary>Quando cai o proximo. Tempo de cena.</summary>
	private double _proximoRaio;

	private readonly List<Vector2> _pontosDeRaio = [];

	/// <summary>
	/// MEDE A REGIAO ONDE O CEU VAI DESCARREGAR -- centro, buraco do meio e o primeiro prazo. Uma vez,
	/// no `_Ready`.
	///
	/// ============================ O CENTRO E CONGELADO, E ISSO NAO E DETALHE ============================
	/// O `Devolver` solta o corpo no beat que assume (25,0 s) e a cena ainda tem 1,4 s de cauda: raio
	/// perguntando a posicao do corpo a cada queda PERSEGUIRIA o jogador que ja saiu andando. E o mesmo
	/// defeito -- e a mesma correcao -- do <see cref="_celulaDoChao"/> das pedras.
	///
	/// Nos PES e nao no centro do sprite: `MoveRules.FeetOffsetY` e o mesmo desconto que o `Plantar`
	/// (cratera, fumaca) e o chao solto ja usam. O raio atinge o CHAO, e o chao esta nos pes.
	///
	/// ============================ O BURACO DO MEIO SAI DO BONECO ============================
	/// *"na regiao"* e uma area EM VOLTA, e o `Descarga` do beat ja cobre o caso de cair em cima (ele
	/// atinge o proprio corpo). Aqui o pe do risco tem que sobrar do sprite, senao dezessete descargas
	/// caem todas dentro do mesmo boneco e a "regiao" some.
	///
	/// O numero e o LADO DA FOLHA DO CORPO (`CharacterVisual.TamanhoDoQuadro`) -- a mesma medida, da
	/// mesma fonte, que ja faz o buraco das pedras. Num boneco de 32 e um tile inteiro de folga (meio
	/// tile ja tiraria o pe de cima do sprite; um tile e a primeira distancia em que a descarga LE como
	/// estando ao lado dele); num macaco de 96 sao tres, sozinho.
	///
	/// O TETO EM METADE DO ALCANCE existe pra que o anel nunca se inverta: uma folha maior que o
	/// proprio `RaioDoTremorCheio` daria `miolo > raio` e um sorteio negativo, que e um defeito que
	/// nao acusa -- ele so poe o raio do lado errado do personagem.
	/// ================================================================================================
	/// </summary>
	private void MontarATempestade()
	{
		if (!_cena.OCeuDescarrega) return;

		_centroDaTempestade = _alvo.GlobalPosition + new Vector2(0, MoveRules.FeetOffsetY);

		float lado = CharacterVisual.TamanhoDoQuadro(
			_alvo.GetNodeOrNull<CharacterVisual>("Visual")?.FolhaDoCorpo).X;
		if (lado <= 0) lado = ZoneCollision.TileSize;
		_mioloDaTempestade = Math.Min(lado, Cinematicas.RaioDoTremorCheio * 0.5f);

		// O PRIMEIRO JA SORTEADO, e nao em `_t = 0`: no DM tambem nao cai raio antes do primeiro
		// segundo (`spawn(rand(10,150))`, `SSJCinematic.dm:51-52`), e uma descarga no quadro de
		// abertura disputaria a tela com o `rockmoving` e o tremor que abrem a cena.
		_proximoRaio = IntervaloDoRaio();
	}

	/// <summary>
	/// QUANTO O CEU SEGURA ATE O PROXIMO -- o sorteio do Core, ver <see cref="Cinematicas.DescargaMinima"/>.
	/// </summary>
	private static double IntervaloDoRaio() =>
		Cinematicas.DescargaMinima
		+ GD.Randf() * (Cinematicas.DescargaMaxima - Cinematicas.DescargaMinima);

	/// <summary>
	/// FAZ CAIR O QUE VENCEU. Chamado todo quadro, do primeiro segundo da cena ao ultimo.
	///
	/// ============================ DO INICIO AO FIM, E SEM UM BEAT SEQUER ============================
	/// O prazo nao para no `Assumir`: o dono disse *"durante TODA a cinematica"*, e a cauda de 1,4 s da
	/// cena e a poeira da cratera baixando -- uma ultima descarga ali fecha o acontecimento em vez de
	/// deixa-lo terminar no silencio. Quem para o efeito e o `_Process` deixando de rodar quando a cena
	/// morre, que e o mesmo guarda das pedras.
	///
	/// `while` E NAO `if` pelo mesmo motivo do chao solto: a bancada bombeia o relogio a mao em passos
	/// de 0,1 s, mas um quadro engasgado em jogo pode passar de 2,0 s -- e ai o prazo vencido teria que
	/// esperar o quadro seguinte, e o seguinte, acumulando atraso que nunca se paga. Ele TERMINA sempre:
	/// cada volta soma pelo menos <see cref="Cinematicas.DescargaMinima"/> a um alvo que nao anda.
	/// ============================================================================================
	/// </summary>
	private void TocarTempestade()
	{
		// AS DUAS PERGUNTAS, e nenhuma delas e redundante: a primeira e do ROTEIRO (so a estreia do
		// SSJ1 tem tempestade) e a segunda e do LUGAR (nao ha ceu pra rachar no espaco, dentro de uma
		// nave ou na Sala do Tempo). O `Descarga` do beat faz a segunda pela mesma razao.
		if (!_cena.OCeuDescarrega || !_noPlaneta) return;

		while (_t >= _proximoRaio)
		{
			_proximoRaio += IntervaloDoRaio();

			RaiosDaEstreiaDeTeste++;
			float ang = GD.Randf() * Mathf.Tau;
			// UNIFORME NO RAIO e nao na AREA, de proposito: sortear a area espalharia a maioria das
			// descargas na borda do circulo (ha mais area longe do centro que perto), e o pedido e
			// *"na regiao q o personagem esta se transformando"* -- ele e o centro do acontecimento,
			// nao o furo de uma rosca.
			float d = _mioloDaTempestade
					+ GD.Randf() * (Cinematicas.RaioDoTremorCheio - _mioloDaTempestade);
			Vector2 onde = _centroDaTempestade + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * d;

			// (2026-12-16, o pedido 406) Quando o close corta a queda, traze-la para a lateral livre do mesmo plano.
			if (DemonEvoluindo && _souEu)
			{
				Transform2D tela = GetCanvasTransform();
				Vector2 centro = tela * _centroDaTempestade;
				onde = _centroDaTempestade + EnquadrarRaioDoDemon(onde - _centroDaTempestade, centro, GetViewportRect().Size,
					tela.Scale.X, _mioloDaTempestade, RaiosDaEstreiaDeTeste);
			}

			_pontosDeRaio.Add(onde);
			Cair(onde);
		}
	}

	/// <summary>Quantos raios da tempestade cairam nesta cena. Pra bancada. Ver <see cref="TocarTempestade"/>.</summary>
	public int RaiosDaEstreiaDeTeste { get; private set; }

	/// <summary>Onde cada um caiu, em coordenada de mundo. Pra bancada medir a regiao.</summary>
	public Vector2[] PontosDeRaioDeTeste => [.. _pontosDeRaio];

	/// <summary>O centro congelado da regiao. Pra bancada -- ver <see cref="MontarATempestade"/>.</summary>
	public Vector2 CentroDaTempestadeDeTeste => _centroDaTempestade;

	/// <summary>O buraco do meio, em pixels. Pra bancada.</summary>
	public float MioloDaTempestadeDeTeste => _mioloDaTempestade;

	/// <summary>
	/// EM QUE CAMADA O CLARAO VIVE.
	///
	/// 1: acima do mundo e da nevoa de altitude (0), abaixo do chat (2), dos menus (3 e 4) e do pause
	/// (20). Empata com o HUD e com o tinte do clima, e nos 0,45 s dele isso e o certo -- um clarao
	/// que respeitasse a barra de vida nao seria um clarao.
	/// </summary>
	private const int CamadaDoClarao = 1;

	/// <summary>Quanto do branco entra na cor da forma, e quanto de tela ele toma, e quanto dura.</summary>
	private const float BrancoDoClarao = 0.7f, AlfaDoClarao = 0.55f;

	/// <inheritdoc cref="BrancoDoClarao"/>
	private const double DuracaoDoClarao = 0.45;

	private ColorRect? _telaDoClarao;

	/// <summary>
	/// O CLARAO QUE LAVA A TELA. Um `ColorRect` de tela cheia que nasce na cor da forma puxada pro
	/// branco e some em meio segundo.
	///
	/// ============================ ELE NAO E BRANCO PURO, E NAO E OPACO ============================
	/// Branco puro a 100% e um corte pra branco -- perde-se o quadro inteiro e, com ele, justamente o
	/// que se queria ver (o cabelo mudando). A 55% de um branco puxado pra cor da forma, o clarao
	/// LAVA a cena sem apaga-la: o Blue estoura azulado, o Ultra Ego roxo, e o personagem continua
	/// visivel por dentro.
	///
	/// ============================ E A FORCA CAI COM A DISTANCIA ============================
	/// Pelo mesmo <see cref="PesoDoTremor"/> do tremor, e nao por uma regra propria: quem esta do
	/// outro lado do planeta ve um lampejo (metade), quem esta fora de um planeta nao ve nada. Uma
	/// segunda regra de alcance envelheceria contra a primeira -- e o modo de falha seria a tela de
	/// alguem no espaco ficando branca por causa de um SSJ3 num planeta qualquer.
	/// ==================================================================================
	///
	/// UM POR CENA, e a regra mora no Core (ver <see cref="Efeito.ClaraoDeTela"/>): so o beat que
	/// ASSUME pode acende-lo. Este metodo REAPROVEITA o node se for chamado de novo em vez de
	/// empilhar dois -- nao pra permitir, mas pra que o pior caso seja um clarao mais forte e nao
	/// duas camadas de tela cheia vazando pelo resto da cena.
	/// </summary>
	private void Clarao()
	{
		float peso = PesoDoTremor();
		if (peso <= 0f) return;
		ClaroesDeTeste++;

		if (_telaDoClarao == null || !IsInstanceValid(_telaDoClarao))
		{
			var camada = new CanvasLayer { Name = "Clarao", Layer = CamadaDoClarao };
			AddChild(camada);
			_telaDoClarao = new ColorRect { MouseFilter = Control.MouseFilterEnum.Ignore };
			_telaDoClarao.SetAnchorsPreset(Control.LayoutPreset.FullRect);
			camada.AddChild(_telaDoClarao);
		}

		Color c = _corAura.Lerp(Colors.White, BrancoDoClarao);
		_telaDoClarao.Color = new Color(c.R, c.G, c.B, AlfaDoClarao * peso);

		// EXPO OUT: ele cai rapido no comeco e alonga o rabo. Linear le como uma cortina subindo;
		// um estouro de luz apaga quase todo na primeira fracao e deixa um resto no ar.
		_telaDoClarao.CreateTween()
			.TweenProperty(_telaDoClarao, "color:a", 0f, DuracaoDoClarao)
			.SetTrans(Tween.TransitionType.Expo).SetEase(Tween.EaseType.Out);
	}

	/// <summary>
	/// QUANTO DO CLARAO DE TELA AINDA ESTA PINTADO -- o alfa do `ColorRect`, 0 quando ja escoou.
	///
	/// ============================ ELE E LIDO DO NODE, E ISSO E O PONTO ============================
	/// O <see cref="ClaroesDeTeste"/> conta quantos clarões DISPARARAM; esta diz quanto de tela ainda
	/// esta coberto NESTE quadro. Sao perguntas diferentes e a segunda so passou a existir quando a
	/// bancada de FOTO precisou dela: o clarao e um `ColorRect` de tela cheia na cor da AURA
	/// (`_corAura.Lerp(White, 0,7)`) e a fusao nao tem forma, entao ele sai na cor da
	/// <see cref="Cinematicas.CorDaCenaSemForma"/> -- **vermelho**. Medir "o corpo esta branco" com meia tela
	/// de vermelho por cima mede o clarao, e nao a lavagem: a `--diagfotofusao` leu 0,0% de branco num
	/// quadro em que o boneco estava com a lavagem em 0,99.
	///
	/// Com isto o obturador espera por FATO (o clarao escoou) em vez de por prazo, que e a mesma
	/// disciplina do resto daquela bancada.
	/// </summary>
	public float ClaraoNaTelaDeTeste =>
		_telaDoClarao != null && IsInstanceValid(_telaDoClarao) ? _telaDoClarao.Color.A : 0f;

	/// <summary>Quantas vezes cada efeito novo disparou nesta cena. Pra bancada.</summary>
	public int AneisDeTeste { get; private set; }

	/// <summary>
	/// A cor com que esta cena pinta os aneis de choque (e o clarao de tela). Pra bancada -- e ela diz o que foi
	/// PEDIDO ao `CombatFx.Onda`; o que chega na tela, a `--diagraiva` mede no pixel.
	/// </summary>
	public Color CorDosAneisDeTeste => _corAura;

	/// <summary>(2026-10-19) A cor da chama grande desta cena (a aura que sobe em volta do corpo). Pra bancada (`--diagmutante`).</summary>
	public Color CorDaChamaDaCenaDeTeste => _chamaDaCena.Cor;

	/// <inheritdoc cref="AneisDeTeste"/>
	public int DescargasDeTeste { get; private set; }

	/// <inheritdoc cref="AneisDeTeste"/>
	public int ClaroesDeTeste { get; private set; }

	private void Plantar(Protocol.Decal tipo, float raio)
	{
		if (Decalques.Instancia is not { } d) return;
		Vector2 onde = GlobalPosition + new Vector2(0, MoveRules.FeetOffsetY);
		if (raio > 0)
			onde += new Vector2(GD.Randf() - 0.5f, GD.Randf() - 0.5f) * raio * 2;
		d.Plantar(tipo, onde, Facing.South);
	}

	/// <summary>
	/// O NOME QUE O BEAT PEDE -> O ARQUIVO. Nulo = nome desconhecido.
	///
	/// ============================ POR QUE NULO E NAO UM SOM QUALQUER ============================
	/// Este switch tinha um `_ => Trilha.Dash` no fim, e ele nao era uma rede: era um DISFARCE. As
	/// cinematicas do SSJ1 e do SSJ2 pedem `Som: "rockmoving"` (o nome do proprio DM, citado no
	/// comentario do beat), o `rockmoving.ogg` esta convertido e importado -- e nao havia caso pra
	/// ele. As duas estreias abriam com o swoosh do dash, e nada dizia que o som pedido nao existia,
	/// porque um som errado toca exatamente como um som certo.
	///
	/// Devolvendo nulo, o nome errado vira SILENCIO + aviso no console -- e, o que importa mais,
	/// vira REPROVA na bancada (`--diagforma` percorre todo `Beat.Som` de todas as cenas). O custo
	/// e um som a menos num caso que hoje nao existe; o ganho e que o caso nao pode voltar calado.
	///
	/// PUBLICO E ESTATICO de proposito: a bancada precisa fazer a mesma pergunta que o jogo faz, e
	/// nao uma tabela paralela que envelheceria em silencio junto com esta.
	/// ========================================================================================
	/// </summary>
	public static string? CaminhoDoSom(string nome) => nome switch
	{
		"powerup" => Trilha.PowerUp,
		"chargeaura" => Trilha.CargaInicio,
		"roar" => Trilha.Rugido,
		"rockmoving" => Trilha.PedrasRolando,
		"aura" => Trilha.AuraDaEvolucao,
		"dash" => Trilha.Dash,

		// ============================ OS DOIS QUE ENTRARAM COM O ENCHIMENTO DAS CENAS LONGAS ============================
		// `zumbido` e o MESMO arquivo do laco da carga (`aurapowered.wav`, ver `Trilha.CargaLaco`), e
		// nao um som novo: ele existe nas cenas pra encher intervalo com som CONTINUO onde antes so
		// havia estalo. Numa cena de 20 s (e mais ainda numa de 116) tres solavancos secos e mais
		// silencio soam iguais entre si; um zumbido no meio do vao e o que separa a segunda metade da
		// primeira sem precisar de mais um efeito na tela.
		//
		// `explosao` e o `explosion.ogg` -- ver `Trilha.Explosao`, que anota que o DM so o usa em
		// bomba e por que ele aparece no penultimo beat do SSJ3.
		// ============================================================================================================
		"zumbido" => Trilha.CargaLaco,
		"explosao" => Trilha.Explosao,

		// ============================ OS DOIS DIVINOS, QUE ESTAVAM NA PASTA E SEM PORTA ============================
		// `ssg.wav` e `ssb.wav` estao convertidos e com `.import` desde o pipeline e nao tinham um unico
		// leitor em `.cs` -- ver `Trilha.KiDivino` e `Trilha.KiDivinoAzul`. Nao e o mesmo defeito do
		// `rockmoving` (que era pedido pelo beat e devolvido errado pelo `_ =>`): aqui ninguem pedia. E
		// por isso ele e mais silencioso -- um som que ninguem toca nao soa errado, so nao soa.
		// ======================================================================================================
		"ssg" => Trilha.KiDivino,
		"ssb" => Trilha.KiDivinoAzul,

		// O SOM DA FUSAO, e ele e o unico que o `Fusion.dm` toca -- ver `Trilha.Fusao`. Terceiro do
		// mesmo tipo: estava importado e sem um leitor no repositorio inteiro.
		"fusao" => Trilha.Fusao,

		// O DO ULTRA INSTINTO (2026-10-17) -- nao e beat de cena nenhuma: e o som que a transformacao toca fora da estreia
		// (`Cinematicas.SomDoDegrau`, `World.TocarSomDaForma`). Mora aqui pra nao existir uma segunda tabela de nomes.
		Jandirus.Core.Forms.Cinematicas.SomDoUltraInstinto => Trilha.UltraInstinto,

		_ => null,
	};

	/// <summary>
	/// OS ARQUIVOS DE SOM QUE AS CENAS TOCAM: o `Beat.Som` de cada beat de cada roteiro, ja resolvido pelo
	/// <see cref="CaminhoDoSom"/>, sem repeticao. E o que o `Aquecimento` carrega no lobby, numa thread, e SEGURA.
	///
	/// LIDO NA HORA pelo <see cref="Som"/> (`AudioDirector.EfeitoNoLugar` carrega o arquivo a cada toque), cada som
	/// parava a thread principal por 2,5 a 5,6 ms no quadro do beat dele -- medido em 2026-10-08 pela `--diagestouro
	/// --temas --cenas` --, e ninguem o segurava: o tocador acaba, o coletor do .NET passa, e a cena seguinte le o
	/// mesmo arquivo de novo.
	///
	/// A LISTA SAI DOS ROTEIROS, e nao de uma segunda tabela ao lado do `CaminhoDoSom`: som novo num beat ja entra
	/// aqui. (As cenas avulsas -- a furia, a fusao e as tres do bio-androide -- nao estao em `Cinematicas.Todas`, e
	/// por isso vem nomeadas.)
	/// </summary>
	public static IEnumerable<string> SonsDasCenas()
	{
		var vistos = new HashSet<string>(StringComparer.Ordinal);
		Cinematica[] cenas = [.. Cinematicas.Todas, Cinematicas.Furia, Cinematicas.Fusao,
							  Cinematicas.BioSemiPerfeito, Cinematicas.BioPerfeito, Cinematicas.BioSsj2, Cinematicas.EvolucaoDoDemon];
		foreach (Cinematica cena in cenas)
			foreach (Beat beat in cena.Beats)
				if (beat.Som.Length > 0 && CaminhoDoSom(beat.Som) is { Length: > 0 } caminho && vistos.Add(caminho))
					yield return caminho;

		// E O SOM PROPRIO DA TRANSFORMACAO (o do Ultra Instinto, `Cinematicas.SomDoDegrau`, 2026-10-17): nao e beat, mas toca no mesmo
		// gesto -- e lido na hora, ele pararia a thread principal no quadro da transformacao como os beats paravam.
		if (CaminhoDoSom(Cinematicas.SomDoUltraInstinto) is { Length: > 0 } doInstinto && vistos.Add(doInstinto))
			yield return doInstinto;
	}

	private void Som(string nome)
	{
		if (CaminhoDoSom(nome) is not { Length: > 0 } caminho)
		{
			GD.PushWarning($"[cena] beat pede um som que nao existe no resolvedor: '{nome}'");
			return;
		}
		AudioDirector.EfeitoNoLugar(_alvo, caminho, 1.0f);
	}
}
