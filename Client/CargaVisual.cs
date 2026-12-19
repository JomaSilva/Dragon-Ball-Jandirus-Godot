using Godot;

namespace Jandirus.Client;

/// <summary>
/// O QUE SE VE E SE OUVE de alguem reunindo energia.
///
/// ============================ A LUZ NAO MORA AQUI, MAS SAI DAQUI ============================
/// A primeira versao acendia um <see cref="PointLight2D"/> PROPRIO. Isso foi cortado e continua
/// cortado -- duas luzes no mesmo corpo somam energia e lavam o sprite, e cada regra ligada numa e
/// esquecida na outra virou defeito. A `PointLight2D` e UMA e mora na <see cref="Aura"/>.
///
/// O que mudou foi de quem ela obedece. Enquanto a regra era "so brilha quem esta TRANSFORMADO", a
/// luz respondia a forma e este node so desenhava. Depois que a forma passou a apenas PREPARAR a
/// aura (ordem do dono: "e pra ela vir desativada e so ativar se o ki passar de 100% ou eu apertar
/// C"), quem desenha a chama passou a ser ESTE node -- e a luz ficou orfa, presa numa condicao que
/// ninguem mais satisfazia. A chama do C saia sem iluminar nada no escuro.
///
/// Entao aqui ficam o DESENHO (<see cref="SpriteDeAura"/>) e o SOM, e a chama avisa a `Aura` por
/// `ChamaDaCarga` -- mesma forca, mesmo instante. A COR nao viaja nesse aviso: ela ja e da `Aura`
/// (<see cref="Aura.CorDaChama"/>), e este node a LE em vez de a mandar.
///
/// E A LUZ NAO VOLTA PRA CA. O aviso acima acende a `PointLight2D` da `Aura` SO SE HOUVER FORMA
/// (dono: "na base n importa a % do ki, a unica coisa q deve ficar ativa e o node carga"). Logo, na
/// base este node desenha e NAO ilumina -- e essa e a leitura certa da frase, nao "mudar a luz de
/// dono": uma luz aqui seria um terceiro dono do mesmo efeito e acenderia justamente na base, que e
/// a queixa. Ver a guarda em `Aura.Aplicar`.
/// ==========================================================================================
///
/// ============================ E QUEM MANDA ACENDER E O SERVIDOR ============================
/// A versao anterior acendia direto da TECLA, sem perguntar nada. Resultado que o dono viu: sem
/// Ki Unlocked o servidor recusava a carga e o jogador ACENDIA MESMO ASSIM -- luz e som pra uma
/// coisa que nao estava acontecendo, e o Ki parado. Pior: quem estava do lado nao via nada, porque
/// os OUTROS ja eram desenhados pela verdade do servidor (o snapshot).
///
/// Agora as duas pontas leem a mesma fonte. A tecla so PEDE (`SendCarregar`); o servidor decide e
/// avisa; isto obedece. E o mesmo principio do resto do jogo -- o cliente calcula o que da pra
/// conferir, e pergunta o que nao da.
/// ==========================================================================================
/// </summary>
public partial class CargaVisual : Node2D
{
	// ============================ AS DUAS CORES DESTE NODE FORAM DELETADAS ============================
	// Aqui moravam `CorCarga` (o branco-azulado do ki cru) e `CorExcesso` (um dourado fixo pra quem
	// passou dos 100%). As duas sairam, e a queixa que as matou foi do dono, na BASE: "quando o ki
	// passa de 100% ele fica brilhando de outra cor" -- ele esperava "a mesma de sempre".
	//
	// A raiz nao era o tom escolhido, era haver TRES respostas pra "de que cor e a chama deste
	// corpo": a da forma (guardada no node `Aura`), a de carga e a de sobrecarga daqui. Quem vencia
	// era quem escrevesse por ultimo, e como este node repinta todo quadro enquanto o C esta
	// segurado, quem vencia era sempre este -- inclusive por cima da cor de uma transformacao.
	//
	// Hoje ha UMA: `Aura.CorDaChama`, escrita pela forma e com o ki cru (`Aura.CorDoKiCru`) como
	// padrao, porque um corpo sem forma ESTA na base. Deste node so sai a FORCA -- ver `Pintar`.
	// ================================================================================================

	private SpriteDeAura _desenho = null!;

	/// <summary>
	/// (v0.3.0, adendo 13) A CHAMA DAS FORMAS DIVINAS -- a irma de baixo do <see cref="_desenho"/>, pelo mesmo motivo da do
	/// node <see cref="Aura"/> (o cabecalho do campo `_chama` de la conta a regra): o SSG, o Blue e o Rose carregam ki com
	/// ela, e o sprite do Kaio-ken desenha por cima.
	/// </summary>
	private ChamaDeAura _chama = null!;

	private AudioStreamPlayer2D? _laco;

	// OS DOIS IRMAOS QUE O `Pintar` PROCURA -- e ele roda por corpo a cada snapshot (o `Definir` o chama mesmo
	// quando nada mudou). O caminho fica guardado: a `string` entregue ao `GetNodeOrNull` fabrica um `NodePath`
	// por chamada, lixo com finalizador (ver o compasso do `CharacterVisual`).
	private static readonly NodePath CaminhoDaAura = "Aura", CaminhoDaNebulosa = "Nebulosa";

	private bool _ligado, _excesso;

	/// <summary>
	/// (2026-11-14, o pedido 233) A FORCA DA CHAMA DE CARGA E CONSTANTE -- o dono: *"a aura fica pulsando (branco padrao e dps virando a cor q
	/// deveria ser mas mesmo assim ela vem bem fraca) ao inves de se manter constante na cor individual [...] faça a cor da aura de carga ser
	/// constante e parar de pulsar [...] transformaçoes q mudam a cor da aura de carga devem parar de pulsar tb, mas a cor da transformacao
	/// como ssj ficar dourado etc se mantem igual"*. Era uma onda (0,70..0,95 abaixo de 100% de Ki, 0,95..1,50 acima), e acima de 1 o
	/// `Aura.gdshader` multiplica a COR pela forca: a cor estourava pro branco no topo de cada onda. Agora sao dois numeros parados, e nenhum
	/// passa de 1 -- a cor que sai e a que entrou. A SOBRECARGA CONTINUA SE DISTINGUINDO pela forca (a chama inteira, e com forma a luz mais
	/// acesa que a da carga comum), e nao pela cor nem pelo pulso. ESCOLHA MINHA, a confirmar: 85% abaixo de 100% e 100% acima.
	/// </summary>
	internal const float ForcaDaCarga = 0.85f, ForcaDoExcesso = 1f;

	/// <summary>O desenho proprio deste node. Pra bancada -- ele NAO e o mesmo do node `Aura`.</summary>
	public SpriteDeAura DesenhoDeTeste => _desenho;

	/// <summary>A chama divina propria deste node. Pra bancada -- ela NAO e a do node `Aura`.</summary>
	public ChamaDeAura ChamaDeTeste => _chama;

	/// <summary>
	/// ============================ A TESTEMUNHA INDEPENDENTE DA SOBRECARGA ============================
	/// O bit `EntityState.Sobrecarregado` tem DOIS consumidores no cliente: este node (a chama) e o
	/// contorno (`World.MarcarSobrecarga` -> `AplicarContorno`). A bancada que julga o contorno do
	/// corpo ALHEIO precisa saber se aquele corpo esta acima dos 100% -- e perguntar isso ao
	/// `_sobrecarregados` seria perguntar ao proprio reu: se o funil inteiro estivesse morto, os dois
	/// lados da checagem responderiam "nao ha sobrecarga" e ela passaria com o jogo quebrado.
	///
	/// Ler pelo OUTRO consumidor fecha isso. Os dois saem do mesmo bit no mesmo `AoReceberSnapshot`,
	/// mas por caminhos separados -- e sao justamente os dois caminhos que passaram anos discordando
	/// (o contorno era escrito pela FORMA enquanto a chama ja obedecia ao Ki).
	/// ==============================================================================================
	/// </summary>
	public bool ExcessoDeTeste => _excesso;

	/// <summary>O outro bit do mesmo par (`Carregando`): ele esta com o C segurado. Pra bancada.</summary>
	public bool CarregandoDeTeste => _ligado;

	/// <summary>
	/// ============================ A CARGA TAMBEM PRECISA DA FOLHA DA FORMA ============================
	/// Este node monta o PROPRIO <see cref="SpriteDeAura"/>, separado do node <see cref="Aura"/> --
	/// e por isso ele nao herdou nada quando a troca de folha foi ligada la. O dono viu o resultado
	/// exato: "ao carregar o C transformado ele ta usando a aura da base, e isso forca com q a aura
	/// do super saiyajin vire o mesmo sprite da base porem pintado de amarelo".
	///
	/// Dois desenhos da mesma coisa, e eu so tinha ensinado um. Agora quem troca a forma avisa os
	/// dois -- `World.PrepararAuraDaForma` e `Transformacao.Assumir`, os mesmos dois lugares que
	/// escrevem a folha do node `Aura`.
	/// ================================================================================================
	///
	/// (Quem traduz o simbolo em caminho e a <see cref="SpriteDeAura.CaminhoDa"/>: a tabela estava
	/// copiada aqui e na <see cref="Aura"/>, e a chama da cinematica seria a terceira copia.)
	/// </summary>
	public void Folha(Jandirus.Core.Forms.FolhaDeAura f)
	{
		_folhaDaForma = f;
		_chama.DefinirFolha(Aura.SimboloDaChama(f, _kaioken), _kaioken);
		// (2026-11-02, o pedido 223) ...MENOS SOBRE A LUZ DO BLUE: a chama dela leva o Kaio-ken por fora (o desenho 4, a chama
		// vermelha), e o sprite vermelho fica mudo -- *"no blue kaioken o efeito da segunda imagem"*. Ver `ChamaDeAura.LevaOKaioken`.
		_desenho.DefinirFolha(_kaioken && !ChamaDeAura.LevaOKaioken(f) ? Jandirus.Core.Forms.FolhaDeAura.Kaioken : f);
	}

	/// <summary>
	/// O KAIO-KEN TROCA A FOLHA DESTE DESENHO TAMBEM -- irmao exato do <see cref="Aura.Kaioken"/>, e
	/// pelo motivo que o bloco acima ja conta: sao dois desenhos da mesma chama, e ensinar so um faz
	/// quem segura C de Kaio-ken voltar a chama azul da base por cima da vermelha. No original o
	/// `AuraCheck` segura a aura base FORA enquanto o Kaio-ken durar (`kaioken.dm:166`).
	///
	/// A cor nao vem pra ca: este node a le da <see cref="Aura.CorDaChama"/>, que ja responde o
	/// vermelho enquanto o buff durar.
	/// </summary>
	public void Kaioken(bool ligado)
	{
		if (_kaioken == ligado) return;
		_kaioken = ligado;
		// (2026-11-02, o pedido 223) ...MENOS SOBRE A LUZ DO BLUE: a chama dela leva o Kaio-ken por fora (o desenho 4, a chama
		// vermelha), e o sprite vermelho fica mudo -- *"no blue kaioken o efeito da segunda imagem"*. Ver `ChamaDeAura.LevaOKaioken`.
		_desenho.DefinirFolha(ligado && !ChamaDeAura.LevaOKaioken(_folhaDaForma) ? Jandirus.Core.Forms.FolhaDeAura.Kaioken : _folhaDaForma);
		_chama.DefinirFolha(Aura.SimboloDaChama(_folhaDaForma, ligado), ligado);
	}

	private bool _kaioken;
	private Jandirus.Core.Forms.FolhaDeAura _folhaDaForma = Jandirus.Core.Forms.FolhaDeAura.Base;

	public override void _Ready()
	{
		// A CHAMA DIVINA ANTES DO SPRITE: irma de baixo, o Kaio-ken desenha por cima dela (ver `_chama`).
		_chama = new ChamaDeAura { Name = "Chama" };
		AddChild(_chama);
		_desenho = new SpriteDeAura { Name = "Desenho" };
		AddChild(_desenho);
		SetProcess(false);
	}

	/// <summary>
	/// O SOM E O DESENHO SAO SEPARADOS, e essa separacao veio de uma correcao do dono.
	///
	/// ============================ O DM DIVIDE, E EU TINHA JUNTADO ============================
	/// No original a AURA e o estalo estao dentro de `else if(canPower && stamina > 1)`
	/// (Meditate.dm:181) -- mas o `poweruprunning = 1`, que e quem liga o LACO do
	/// `aurapowered.wav`, esta na linha 193, FORA do gate.
	///
	/// Eu vi isso, chamei de defeito do original e amarrei as tres camadas ao mesmo estado. O dono
	/// jogou e disse: "carregar o ki ta sem som, deveria tocar o mesmo som q toca no byond em
	/// looping". Ele esta certo e a divisao do DM faz sentido: o zumbido e o RETORNO de que a
	/// energia esta subindo -- quem so tem Ki Unlocked precisa dele, porque e a unica coisa que
	/// confirma que a tecla fez algo. A aura e outra coisa: e sinal de controle de verdade.
	///
	/// (O que continua NAO copiado e o som pra quem o servidor RECUSOU -- sem Ki Unlocked nao ha
	/// `carregando`, e portanto nao ha zumbido. No DM ha, e ali e defeito mesmo.)
	/// =======================================================================================
	/// </summary>
	public void Som(bool ligado, bool retrato = false)
	{
		// QUEM EU ENCONTRO JA CARREGANDO NAO COMECOU AGORA. O estalo de inicio e do INSTANTE em que a
		// carga comeca; o primeiro snapshot de um corpo que acabou de entrar no meu campo de visao nao e
		// esse instante -- e so a primeira vez que EU olho. Sem esta guarda quem entrava numa zona ouvia
		// um "estalo de carga" por corpo que ja estava carregando. `retrato` e o chamador dizendo "isto e
		// um estado que li, nao uma transicao que vi" (o snapshot); o canal de efeito do corpo local so
		// fala em transicoes e nao passa por aqui. E o irmao de `RemotePlayer.OuvirODecolar`.
		bool estreia = !_jaSoube;

		// ============================ O PRIMEIRO RELATO JA E SABER, MUDE ELE ALGUMA COISA OU NAO ============================
		// O `_jaSoube` so era marcado DEPOIS da comparacao da linha de baixo -- ou seja so quando o estado
		// MUDAVA. O corpo que chega parado (o caso de quase todos) dizia "nao estou carregando" trinta vezes
		// por segundo sem nunca ser dado por conhecido, e a primeira vez que ele carregava NA MINHA FRENTE
		// era tratada como estreia de retrato: o zumbido entrava e o estalo de inicio era engolido. Uma vez
		// por corpo, e justamente a transicao que o `retrato` existe pra deixar passar. (2026-10-10.)
		// ==================================================================================================================
		if (!EstaloEngolidoDeTeste) _jaSoube = true;
		if (ligado == _comSom) return;
		_jaSoube = true;
		_comSom = ligado;

		if (!ligado) { PararLaco(); return; }
		if (!(retrato && estreia))
		{
			Estalar(this);
			EstalosDeTeste++;
		}
		LigarLaco();
	}

	/// <summary>
	/// O ESTALO DE COMECAR A CARGA, tocado em <paramref name="onde"/>. Estatico e fora do <see cref="Som"/> porque ha um segundo
	/// gesto que soa exatamente assim: a transformacao instantanea (dono, 2026-10-20: *"deveria ser o mesmo som inicial q faz ao
	/// apertar C"*, ver o fim do `World.AoMudarForma`). Uma chamada so pros dois -- arquivo e volume copiados em dois lugares
	/// discordariam no primeiro ajuste de um deles.
	/// </summary>
	public static void Estalar(Node2D onde) => AudioDirector.EfeitoNoLugar(onde, Trilha.CargaInicio, 0.55f);

	private bool _comSom, _jaSoube;

	/// <summary>
	/// DEFEITO INJETADO (bancada `--diagvizinho`): o corpo so e dado por conhecido quando o estado MUDA -- a
	/// ordem de antes de 2026-10-10, que engolia o estalo da primeira carga de todo corpo alheio. Lido pela
	/// propria linha do conserto, em <see cref="Som"/>.
	/// </summary>
	public static bool EstaloEngolidoDeTeste;

	/// <summary>Quantos estalos de inicio de carga este corpo ja soltou. Pra bancada.</summary>
	public int EstalosDeTeste { get; private set; }

	/// <summary>O laco do zumbido esta de pe NESTE corpo. Pra bancada -- e o player, nao o pedido.</summary>
	public bool ZumbindoDeTeste => _laco != null && IsInstanceValid(_laco);

	// =====================================================================
	// O RONCO DA CARGA ALTA -- item 5b do playtest de 2026-10-10
	// =====================================================================
	/// <summary>
	/// O CHAO TREME EM VOLTA DESTE CORPO (o bit `EntityState.CargaAlta`: ele segura o C com o Ki acima de 120%).
	///
	/// O ESTADO MORA AQUI, e quem sacode e o `World`, quadro a quadro, enquanto este node estiver vivo e com o
	/// estado ligado (<see cref="_Process"/>). Por isso nao ha tabela de "quem esta tremendo" pra limpar: o
	/// corpo que sai de vista leva o node junto e o tremor cai sozinho -- o molde do Kaio-ken
	/// (`World.MarcarKaioken`).
	/// </summary>
	public void TremerOChao(bool ligado)
	{
		if (ligado == _tremendo) return;
		_tremendo = ligado;
		SetProcess(_ligado || _tremendo);
	}

	/// <summary>O chao esta tremendo em volta deste corpo, pelo que o servidor disse. Pra bancada.</summary>
	public bool TremendoDeTeste => _tremendo;

	private bool _tremendo;

	/// <summary>
	/// O DESENHO da aura de carga. Chamado a cada snapshot, entao a primeira linha e a comparacao
	/// e nao o trabalho.
	/// </summary>
	public void Definir(bool carregando, bool excesso)
	{
		_segurando = carregando;
		_excesso = excesso;

		// (2026-12-05, o pedido 289) A CAPA DO MESMO CORPO VENTA COM O C DA AURA (`CharacterVisual.CapaAoVento`) -- o bit cru do C, que e
		// "usar power up com a aura liberada" nas palavras do dono, e nao o excesso. Daqui, e nao do `World`, porque este e o funil por onde
		// os dois corpos passam (o meu pelo efeito `aura_carga`, os outros pelo snapshot): uma linha so, e a condicao e a da chama.
		if (GetParent()?.GetNodeOrNull<CharacterVisual>(CaminhoDoBoneco) is { } boneco) boneco.CapaAoVento = carregando;

		// ============================ A CHAMA ACENDE COM O C **OU** COM O EXCESSO, E A REGRA MORA AQUI ============================
		// Os dois chamadores passam os BITS CRUS (o C e o Ki acima dos 100%) e a decisao e uma. Antes a
		// regra vivia no chamador: `World.AplicarChamaDaCargaLocal` fazia o `||` antes de chamar, e
		// `World.AoReceberSnapshot` passava so o bit do C -- ou seja o corpo LOCAL ficava em chamas depois de
		// soltar a tecla acima dos 100%, e o mesmo corpo, visto pelos outros, apagava no instante em que a
		// tecla subia. Quem entrava na zona depois nunca via chama nenhuma nele, porque o bit do C ja estava
		// em zero. Foi o relato do dono (2026-09-04): "quando o efeito de carga ta ativado e alguem entra no
		// seu planeta, ele nao sincroniza quem ja tava com isso ativado". O snapshot sempre trouxe os dois
		// bits; era a segunda copia da regra que os lia pela metade.
		// ==================================================================================================================
		bool acesa = carregando || (excesso && !ChamaSoComOCDeTeste);
		if (acesa == _ligado) { Pintar(); return; }
		_ligado = acesa;

		if (_ligado) Acender();
		else Apagar();
	}

	/// <summary>O bit CRU do C, como chegou. Pra bancada separar "segurando" de "acesa pelo excesso".</summary>
	public bool SegurandoDeTeste => _segurando;

	/// <summary>(2026-12-05, o pedido 289) O boneco irmao deste node (`World.NovoVisual`), cuja capa venta com o C. Caminho guardado: ver `CaminhoDaAura`.</summary>
	private static readonly NodePath CaminhoDoBoneco = "Visual";

	private bool _segurando;

	/// <summary>
	/// DEFEITO INJETADO (`--dois b --doisinjetar`): a regra de antes, chama so com o C. A bancada de dois
	/// processos tem que ficar vermelha na linha "a chama continua depois de soltar o C".
	/// </summary>
	internal static bool ChamaSoComOCDeTeste;

	private void Acender()
	{
		SetProcess(true);
		Pintar();
	}

	/// <summary>
	/// O ZUMBIDO CONTINUO, num player dedicado.
	///
	/// ============================ POR QUE O LACO ESTAVA PICOTADO ============================
	/// A versao anterior fazia `wav.LoopEnd = wav.Data.Length / 2`, com um comentario dizendo
	/// "16 bits por amostra, mono". O comentario descrevia o ARQUIVO e nao o RECURSO: os 49 .wav
	/// deste projeto sao importados com `compress/mode=2`, ou seja QOA -- `Data` e bitstream
	/// COMPRIMIDO, nao PCM. Deram 6960/2 = 3480 contra 17124 quadros reais: o laco repetia os
	/// primeiros 0,158 s de um som de 0,777 s, ~6 vezes por segundo. Foi isso que o dono ouviu
	/// como "toca varias vezes e nao em loop".
	///
	/// `GetLength() * MixRate` e AGNOSTICO DE FORMATO -- o proprio recurso sabe quanto dura,
	/// esteja em PCM, IMA-ADPCM ou QOA. Nao ha divisor pra acertar, e por isso nao ha divisor
	/// pra errar de novo quando alguem trocar o modo de importacao.
	/// =======================================================================================
	/// </summary>
	private void LigarLaco()
	{
		AudioStream? fluxo = SonsPresos.Carregar(Trilha.CargaLaco);
		if (fluxo == null) { GD.PushWarning($"[carga] som ausente: {Trilha.CargaLaco}"); return; }

		if (fluxo is AudioStreamWav wav && wav.LoopMode == AudioStreamWav.LoopModeEnum.Disabled)
		{
			// DUPLICA ANTES DE MEXER: o ResourceLoader entrega a instancia do CACHE, compartilhada
			// por todo mundo. Mutar em cima mudaria o som pra qualquer outro uso dele.
			wav = (AudioStreamWav)wav.Duplicate();
			wav.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
			wav.LoopBegin = 0;
			wav.LoopEnd = (int)Math.Round(wav.GetLength() * wav.MixRate);
			fluxo = wav;
		}

		_laco = new AudioStreamPlayer2D
		{
			Stream = fluxo,
			Bus = AudioDirector.BusEfeitos,
			MaxDistance = 560,
			Attenuation = 1.5f,
			VolumeDb = Mathf.LinearToDb(0.42f),
		};
		AddChild(_laco);
		_laco.Play();
	}

	/// <summary>
	/// SOLTOU O C. Passa pelo `Pintar` em vez de apagar o desenho na mao, e isso e o conserto de um
	/// vazamento: apagar aqui deixava de fora o aviso a <see cref="Aura"/>, entao quem soltava o C
	/// nunca DEVOLVIA a vez -- a aura de forma ficava suprimida e (desde que a luz passou a seguir a
	/// chama) a `PointLight2D` ficava acesa pra sempre. Dois lugares apagando a mesma coisa era o
	/// jeito de a proxima regra nascer so num deles; agora ha um caminho de apagar so.
	/// </summary>
	private void Apagar()
	{
		SetProcess(_tremendo);   // o ronco da carga alta ainda precisa do quadro -- ver `TremerOChao`
		Pintar();   // o ramo `!_ligado`: apaga o desenho E devolve a chama, com a luz, pra `Aura`
	}

	private void PararLaco()
	{
		if (_laco == null) return;
		_laco.Stop();
		_laco.QueueFree();
		_laco = null;
	}

	public override void _Process(double delta)
	{
		// O RONCO, REACESO A CADA QUADRO: o tremor do `World` so SOBE e cai sozinho, entao reacender e o que o
		// faz continuo e parar de chamar e o que o deixa morrer. A distancia e medida ate o CHAO deste corpo
		// (o pai), e nao ate este node -- em voo ele sobe com o desenho.
		if (_tremendo) World.Instancia?.TremerPelaCarga((GetParent() as Node2D)?.GlobalPosition ?? GlobalPosition);
		if (!_ligado) return;   // so o ronco mantinha este node acordado: nao ha chama pra pintar

		// (2026-11-14, o pedido 233) NAO PULSA MAIS: a onda que morava aqui (a fase que andava a cada quadro) saiu -- ver `ForcaDaCarga`. A
		// pintada por quadro fica: e ela que rele a cor da `Aura` (a forma que troca com o C seguro, o Kaio-ken que acende).
		Pintar();
	}

	private void Pintar()
	{
		// ============================ E A FORMA NAO CALA MAIS ESTE DESENHO ============================
		// A primeira linha daqui era `if (!_ligado || FormaAcesa)`: um campo `FormaAcesa`, escrito pelo
		// World e pela cinematica, suprimia a chama da carga quando a forma tinha aura propria. Fazia
		// sentido no desenho antigo, em que transformar ja acendia uma, e duas auras empilhadas ficavam
		// feias.
		//
		// A regra mudou por pedido do dono ("e pra ela vir desativada e so ativar se o ki passar de 100%
		// ou eu apertar C"): com a forma so PREPARANDO a aura, a guarda parou de proteger de coisa
		// nenhuma e virou o defeito -- segurar C na base funcionava e em Super Saiyajin nao acendia
		// nada. O campo foi DELETADO junto com a guarda; deixa-lo escrito e nunca lido so daria a quem
		// vier depois um fato sem consumidor pra confiar. Quem impede as duas chamas hoje e a
		// `Aura.ChamaDaCarga` la embaixo, e ela e a mesma linha que acende a luz.
		// ==========================================================================================

		// A COR VEM DA `Aura`, E ELA E A UNICA. Ver o bloco das duas cores deletadas la em cima: este
		// node so responde POR QUANTO a chama esta forte, nunca por que cor ela tem. UMA busca por
		// pintada e nao duas -- as duas escritas abaixo (desenho e luz) tem que sair do mesmo node,
		// senao voltam a poder discordar.
		Aura? aura = GetParent()?.GetNodeOrNull<Aura>(CaminhoDaAura);

		// ============================ E EM ULTRA INSTINTO (E NO ULTRA EGO) QUEM DESENHA A CARGA E A NUVEM ============================
		// Ordem do dono: *"a aura/carga do ultra instinto deveria ser essa aura em shaders, e nao o icone
		// de carga atual"* -- e depois *"a aura/carga do ultra ego e a mesma do instinto superior so q
		// ROXA"*. NENHUMA LINHA DESTE ARQUIVO MUDOU pra o segundo pedido, e isso e o teste do desenho:
		// a carga do Ultra Ego passou a sair na nuvem pelo mesmo caminho, so por causa do simbolo.
		// Nao ha `if` por forma aqui, e nao pode haver: quem responde "esta forma nao
		// tem folha" e o Core, pelo simbolo `FolhaDeAura.Nebulosa`, e quem obedece e o `SpriteDeAura`
		// (o `_desenho` abaixo fica MUDO sozinho). Este node so entrega a mesma `forca` num terceiro
		// lugar -- e quem decide se ela vale e a nuvem, que sabe se esta acesa.
		//
		// PELO IRMAO, como a `Aura` logo acima, e com o mesmo cuidado: um corpo remoto montado pela
		// metade nao tem o node ainda, e travar aqui faria a carga do Ultra Instinto sumir CALADA num
		// corpo que chegou fora de ordem. (Em jogo os tres nascem juntos, `World.cs:1358-1372`.)
		NebulosaDaForma? nuvem = GetParent()?.GetNodeOrNull<NebulosaDaForma>(CaminhoDaNebulosa);
		// SEM IRMA `Aura` nao ha luz nem cor guardada; o padrao e o MESMO campo que ela usa, pra os
		// dois nao poderem divergir num corpo montado pela metade. (Em jogo nunca acontece: os dois
		// nodes nascem juntos, `World.cs:1241-1242`.)
		// (2026-11-14, o pedido 233) A COR INDIVIDUAL SAI MAIS VIVA, NO MESMO TOM -- o dono, perguntado: *"Mais vivas, mesmo tom"*. O sorteio
		// da cor e claro de proposito (metade branca, o resto pastel: a distribuicao do DM), e parada na cor crua a chama continuaria parecendo
		// branca. A conta mora na `Aura` (`CorDaChamaDe`): a `CorDaChama` de quem usa a cor do jogador ja vem viva -- pra carga, pra luz e
		// pras cenas --, e a cor de forma, a emprestada e o vermelho do Kaio-ken saem como entraram.
		Color cor = aura?.CorDaChama ?? Aura.CorDoKiCru;
		// a chama DIVINA leva a cor da forma, e nunca o vermelho do Kaio-ken -- esse e do sprite, por cima dela
		Color corDaForma = aura?.CorDaForma ?? Aura.CorDoKiCru;

		// (2026-10-19) A CENA DE FORMA POR CIMA CALA O DESENHO pelo mesmo ramo do C solto -- ver `_cenasPorCima`, no
		// `CargaVisual.CenaPorCima.cs`. E e esse ramo de proposito: ele devolve a vez (e a luz) pra `Aura`, que e por onde a aura base
		// EMPRESTADA da cena do Oozaru aparece, e a nuvem volta ao papel de overlay da forma.
		if (!_ligado || (_cenasPorCima > 0 && !CargaPorCimaDaCenaDeTeste))
		{
			_desenho.Definir(false, cor);
			_chama.Definir(false, corDaForma);
			aura?.ChamaDaCarga(false, 0);   // devolve a vez
			nuvem?.Carga(false, 0);         // e a nuvem volta ao papel de overlay da forma
			return;
		}

		// A SOBRECARGA CONTINUA SE DISTINGUINDO, so que pela FORCA e nao pela cor: passar dos 100% nao troca a
		// energia do corpo, so aperta mais dela no mesmo lugar. Trocar o tom dizia "outro tipo de ki", que e o
		// que o dono estranhou. (2026-11-14, o pedido 233) E NAO PULSA: dois numeros parados, nenhum acima de 1
		// -- a forca governa so o ALFA do desenho (e a luz e a nuvem), e a cor sai como entrou. Ver `ForcaDaCarga`.
		float forca = _excesso ? ForcaDoExcesso : ForcaDaCarga;

		// FOLHA JA COLORIDA IGNORA A COR (ver `SpriteDeAura.SemTinta` e o uniform `tingir`): num
		// Super Saiyajin a chama sai dourada da arte, e nao do que vai aqui. A cor continua sendo
		// mandada porque quem decide se ela vale e o shader -- mandar branco aqui APAGARIA a arte,
		// que foi o defeito da rodada passada.
		// QUEM ESTA DESENHANDO SOU EU, E POR ISSO A LUZ SEGUE A MINHA CHAMA: a aura de forma cala o
		// desenho e ACENDE a luz com a forca que vai aqui. Uma chama por corpo, uma luz por corpo --
		// foi ficar so com a metade "cala o desenho" que deixou a aura sem brilho no escuro ao
		// segurar C. Ver `Aura.ChamaDaCarga`.
		//
		// NA BASE ESTE AVISO NAO ACENDE NADA, e e de proposito: a `Aura` so deixa a chama da carga
		// virar luz se houver FORMA (a guarda `_temForma`, em `Aura.Aplicar`). Aqui se manda a forca
		// do mesmo jeito -- quem decide e a `Aura`, dona da luz, e nao este node.
		aura?.ChamaDaCarga(true, forca, _segurando);
		// A MESMA `forca` NOS TRES, e isso e o ponto: a chama, a luz e a nuvem sao o mesmo esforco visto
		// de tres jeitos. Mandar um numero proprio pra nuvem seria a quarta resposta pra "quanto este
		// corpo esta carregando" -- e este arquivo ja apagou duas (as cores que moravam aqui).
		//
		// Em Ultra Instinto o `_desenho` nao desenha nada (folha nula) e a nuvem adensa; em qualquer
		// outra forma a nuvem esta apagada e sai na primeira linha do `Carga`. Nunca as duas.
		nuvem?.Carga(true, forca);
		_desenho.Definir(true, cor, forca);
		_chama.Definir(true, corDaForma, forca);
	}
}
