using Godot;
using Jandirus.Core.Forms;
using Jandirus.Core.World;

namespace Jandirus.Client;

/// <summary>
/// OS PRIMEIROS USOS AVULSOS (`--diagestouro --avulsos`): os seis shaders do projeto que ato nenhum do ensaio do lobby
/// desenhava e que nenhuma rodada desta bancada punha na tela em jogo -- a GOTA do transe, o ESTOURO de planeta, a
/// NEBULOSA do Ultra Instinto, a NEVOA de altitude, a tela do EMBATE e o PLANETA visto do espaco. (O setimo, o da
/// miragem do Zanzoken, e de outra frente: o arquivo `RoboDoPrimeiroEstouro.Miragem.cs`.) A historia e os numeros estao
/// no cabecalho do `RoboDoPrimeiroEstouro`, no bloco "E OS SEIS QUE NENHUMA RODADA PUNHA NA TELA"; aqui fica o que e so
/// desta rodada.
///
/// (2026-11-19, o pedido 238) E MAIS QUATRO, que entraram no jogo depois daqueles seis e sem ato no ensaio do lobby: os quads das
/// ESTREIAS DIVINAS (a coluna de luz e o branco com a sombra do -Sign-, a galaxia do Perfected, o fogo em volta do Ultra Ego). E
/// dois gestos que nao sao regua de shader: o MARROM do tempo parado, que continua sem ensaio e aqui so e MEDIDO, e o ZOOLOGICO --
/// as folhas de bicho, que ninguem carregava antes da hora.
///
/// (2026-11-20, o pedido 239) E OS TRES GRUPOS QUE AQUELE PEDIDO LISTOU SEM MEDIR: a ARVORE (o vento nas copas: o `VentoNaCopa.gdshader`
/// de todo tile de vegetacao, sem luz e com luz), o DESFILE (os corpos de folha propria, de fora do catalogo de aparencia: a tropa do
/// Freeza, as Forcas Ginyu, os capangas do Babidi, o bio-androide, o Majin da saga, o Patriarca, a 18, o Bills e o Whis, o
/// Interceptador, os bebes, o Neo Tuffle e as formas do Frost) e as tres ESFERAS DO ULTIMATO (a Supernova, a Death Ball e a esfera
/// rosa do Kid Boo), cuja folha a `SupernovaDesenhada` lia do disco no quadro em que o chefe a erguia.
///
/// ============================ O QUE SE MEDE ============================
/// O QUADRO DO PRIMEIRO USO DE CADA UM, sozinho: um gesto a cada segundo e meio ou dois, pela porta por onde o jogo
/// chega no efeito, com o corpo no mundo e a base ja medida. O quadro sai partido em tres -- o SCRIPT, o PREPARO do
/// desenho (e onde a thread principal espera um shader que ainda esta compilando) e a TELA (e onde a pipeline e
/// montada) --, com as pipelines 2D que o motor montou nele e no seguinte.
///
/// DUAS PASSADAS, e a segunda com uma luz em cima do corpo: o motor desenha o item que tem luz em cima com OUTRA
/// pipeline do mesmo shader (a gemea iluminada), e a ordem cara e esta -- a COM luz montada depois da SEM luz. A luz e a
/// do `--raioscomluz`; aqui e a propria rodada que a acende, entre uma passada e a outra.
///
/// ============================ OS GESTOS, NA ORDEM ============================
///   1. a GOTA -- `World.AoCairEfeito("ondulacao")`, a chamada do pacote de efeito: a `GotaNaTela` nasce ali e ondula
///      no mesmo quadro;
///   2. o ESTOURO -- `World.AoCairEfeito("explosao_final")`: um quad com o `EstouroDePlaneta.gdshader` em volta do
///      corpo (a Final Explosion, a Aura da Destruicao, o tremor de um planeta que morre);
///   3. a NEBULOSA -- `NebulosaDaForma.Definir` no node do corpo local, a chamada dos dois caminhos que vestem uma
///      forma: o quad dela nasce invisivel com o corpo, e so e desenhado quando alguem entra em Ultra Instinto;
///   4. a NEVOA -- o corpo decola pela tecla do voo (`SendHabilidade("voar")`): o `World` cria a `NevoaDeAltitude`
///      no primeiro quadro em que o corpo tem altura;
///   4a. (2026-11-20, o pedido 239) a ARVORE -- o servidor leva o corpo pra junto da arvore mais perto do campo da bancada
///       (`GameServer.ProceduralDeFoto_Levar`, o teleporte de palco; o campo fica a oito celulas de qualquer arvore, e nenhuma entra
///       na tela antes): o tile de vegetacao e desenhado com o material do `VentoNaVegetacao`, e o primeiro que entra na tela e o
///       primeiro uso do `VentoNaCopa.gdshader` do processo. E o corpo volta pro campo;
///   (a luz acende; o corpo vai ate a arvore de novo, com a luz em cima -- a gemea iluminada --, e volta; e os quatro de cima se
///   repetem)
///   5. o EMBATE -- um ZanzoClash de verdade, armado no servidor pela fixture da bancada da mudez
///      (`GameServer.EmbateDeVelocidadeDeTeste`): a tela do `ClashQte` nasce invisivel com o mundo, e o fundo dela (o
///      `Embate.gdshader`) so e desenhado quando o pacote do comeco chega. Fica numa camada de interface: luz nenhuma
///      do mundo a alcanca, e por isso ela so tem a primeira passada;
///   (2026-11-19, o pedido 238) e, antes de o corpo sair do chao, OS QUE CHEGARAM DEPOIS, cada um pela porta por onde o jogo
///   chega nele:
///   5a. a ESTREIA DO -SIGN- (`World.AoMudarForma` com `DegrauDeCena.Estreia`, o pacote do servidor): a COLUNA DE LUZ nasce no
///       beat dos 2,0 s e o BRANCO COM A SOMBRA no dos 12,0 s -- cada um e um quad com o shader dele, criado no quadro do beat
///       (`Transformacao.AcenderAEstreiaDivina`). A cena e cortada meio segundo depois do segundo;
///   5b. a ESTREIA DO PERFECTED: a GALAXIA, no beat dos 2,0 s;
///   5c. a ESTREIA DO ULTRA EGO: o FOGO EM VOLTA (e o cone por dentro, que usa o shader da coluna), no beat dos 4,0 s;
///   5d. o TEMPO PARADO -- `World.AoCairEfeito("tempo_parado")`, a chamada do pacote de efeito: o retangulo de tela cheia do
///       `FiltroDoTempoParado` nasce invisivel com o mundo, e so e desenhado quando o Guldo para o tempo. SO MEDIDO: o ensaio do
///       lobby nao o desenha, e a pipeline dele nasce aqui -- medido em 2026-11-19, o quadro custa 8,4 a 9,8 ms com o driver de
///       video quente e 17,7 a 19,1 com ele frio, contra um teto de 26,6: nao engasga. A regua dele e so a do quadro;
///   5e. o ZOOLOGICO -- um bicho de cada especie nasce em volta do corpo (`GameServer.ZooDeTeste`): o que se mede e a FOLHA de
///       cada um, que o `FolhasPresas.Carregar` lia do disco pela thread principal no quadro em que o primeiro corpo da
///       especie era vestido.
///   SEM SEGUNDA PASSADA: os quatro quads das estreias nao recebem luz (a `LightMask` zero da receita deles) e o do tempo
///   parado mora numa camada de interface -- nenhum tem gemea iluminada.
///   (2026-11-20, o pedido 239) e, ainda no chao, OS OUTROS DOIS GRUPOS QUE FALTAVAM. NA ORDEM EM QUE RODAM: as esferas (5g) logo
///   depois do tempo parado; e so entao a zona fica sem povo (`GameServer.PalcoC_SemPovo`), pro zoologico (5e) e pro desfile (5f) --
///   a espera por folha que os dois medem e a de toda folha que passa pela porta, e tem de ser so a dos corpos do palco:
///   5f. o DESFILE -- figurantes de bancada em volta do corpo, um por folha de corpo de fora do catalogo, grupo a grupo
///       (`GameServer.PalcoCorpos_Desfile`): o que se mede e a FOLHA de cada um, como no zoologico. O primeiro grupo e o controle
///       (dois humanos de corpo de catalogo), que gasta antes a leitura das folhas de catalogo que todo figurante puxa;
///   5g. as ESFERAS DO ULTIMATO -- o retrato do servidor dizendo que o corpo esta concentrando a Supernova, depois a Death Ball,
///       depois a esfera rosa (`World.AoReceberSnapshot` com a `Ocupacao` de cada uma, a chamada do pacote): o `World` cria a
///       `SupernovaDesenhada`, que carrega a folha dela no `_Ready`. No corpo LOCAL, pra o quadro ser so o da esfera: o chefe de
///       verdade nasceria no mesmo retrato, e o quadro pagaria o corpo novo junto. O retrato seguinte do servidor desfaz a esfera.
///   6. o PLANETA -- o servidor leva o corpo pro espaco (`GameServer.MoveToZone`), em cima da Terra: cada disco e um
///      sprite com o `PlanetaMorrendo.gdshader`. Depois a luz acende de novo, e por fim o planeta estoura
///      (`PlanetaDesenhado.AplicarAgonia`), com o mesmo shader do gesto 2 -- o CONTROLE: as duas casas do estouro usam
///      as mesmas pipelines, e nenhuma nasce nele;
///   7. a CHAMA DIVINA (v0.3.0, adendo 13) -- ainda no espaco, a `CargaVisual` do corpo local veste o simbolo do Blue e
///      acende (`Folha` + `Definir`, a porta da tecla C): o quad da `ChamaDeAura` so nasce quando a primeira forma
///      divina do processo acende. Primeiro com a luz da bancada em cima (a do gesto 6), depois sem ela.
///
/// ============================ A REGUA ============================
/// A DOS PRIMEIROS DESENHOS (o arquivo `RoboDoPrimeiroEstouro.Raios.cs`), em cada um dos onze quadros: NENHUMA
/// PIPELINE 2D NASCE nele -- contagem do proprio motor, que reprova o defeito sempre -- e o DESENHO custa um desenho
/// normal, que e a perna que o jogador sente e so morde com o driver de video frio. E mais duas, daqui:
///   * O ARQUIVO JA ESTAVA NA MEMORIA antes do primeiro gesto, pros quatro shaders que o jogo lia do disco na hora (a
///     gota, o estouro, a nevoa, o planeta) -- um fato perguntado ao Godot, e nao um tempo;
///   * O QUADRO CUSTA UM QUADRO NORMAL, na gota, no estouro, na nevoa e no embate. Os outros saem como numero, porque o
///     quadro deles tem uma conta que nao e de shader: o da nebulosa constroi o campo de distancia da silhueta (13 a
///     14 ms de script na primeira vez), e os do espaco sao o quadro em que a zona monta.
/// E o item de cada uso tem que estar NA TELA: item fora dela, ou invisivel, nao e desenhado, e sem desenho nao ha
/// pipeline -- o quadro passaria pela regua sem provar nada.
///
/// (2026-11-19, o pedido 238) OS QUATRO QUADS DAS ESTREIAS entram na dos primeiros desenhos e na do quadro como os outros, e ha duas
/// pernas novas. A FILA DO LOBBY SEGURA o arquivo de cada um e as folhas de bicho: quem responde e o `Aquecimento.SeguraDeTeste`, e nao
/// o cache do Godot, que quem carrega o arquivo por fora (o ato do ensaio, o proprio mundo) tambem enche por um tempo. E NO
/// GESTO DO ZOOLOGICO A THREAD PRINCIPAL NAO ESPERA POR FOLHA (`FolhasPresas.EsperaDeTeste`), com cada bicho vestido da folha da
/// especie dele. SEM RODADA DE INJECAO, como a esfera invertida e o fundo da estreia: a contraprova e o binario de mutantes do
/// ciclo (o aquecimento sem o ato, e sem o arquivo na fila).
///
/// (2026-11-20, o pedido 239) A ARVORE E AS TRES ESFERAS entram na dos primeiros desenhos e na do quadro como os outros; a FILA DO
/// LOBBY SEGURA o shader do vento, as duas folhas das esferas e as folhas de corpo; NO DESFILE A THREAD PRINCIPAL NAO ESPERA POR
/// FOLHA, grupo a grupo, com cada figurante vestido da folha dele; e AS FOLHAS DAS ESFERAS ENTRAM PELA PORTA DE TODA FOLHA
/// (`FolhasPresas`, que as segura e cronometra a carga), sem espera. Duas montagens guardam os quadros da arvore: nenhuma entrou na
/// tela antes do gesto, e ha arvore debaixo da luz no quadro da gemea iluminada. E UMA GUARDA CONTRA A LISTA ENVELHECER: a bancada varre o proprio
/// `VisualCatalog.CorpoSprite` pelos indices de corpo (0 a 299) e cobra que toda folha de fora do catalogo que ele devolve tenha
/// desfilado -- o corpo reservado que alguem acrescentar sem por no desfile (e na fila) reprova aqui.
///
/// (2026-11-21, o pedido 240) A CHEGADA EM GRUPO. O mesmo desfile mede o QUADRO EM QUE CADA GRUPO ENTRA NA TELA, pelo que ele custa FORA
/// DO SCRIPT -- que era onde o tempo ia: a luz da aura de cada corpo novo montava uma textura so dela (`Aura.Radial`), que o motor gera
/// numa chamada adiada (depois do ultimo `_Process`, fora dos dois cronometros desta bancada) e poe no atlas das luzes, que o
/// renderizador remonta inteiro no preparo do desenho. Por grupo: A MEMORIA DE TEXTURA do renderizador nao cresce com os corpos, e A LUZ
/// DA AURA DE TODO FIGURANTE USA A MESMA TEXTURA do corpo local; e, nos grupos de ate oito (as levas de dezoito formas do Frost nao sao
/// caso de jogo: so numero), A FILA DE CHAMADAS ADIADAS do quadro da chegada custa menos de 2 ms (quem a mede e um carimbo que o gancho
/// do fim do quadro enfileira por ultimo: ele roda depois das adiadas que o script deixou; sem as pausas do coletor do .NET), O PREPARO
/// do desenho tambem, e O QUADRO INTEIRO cabe no teto do quadro. E A MEMORIA DA ABA PEOPLE
/// (`VistosDeGente`): as aparencias de um grupo chegam num quadro so, e o arquivo e gravado UMA vez por quadro, e nao uma por pessoa
/// -- e a gravacao adiada CHEGA AO DISCO: uma marca que a bancada poe na memoria antes do desfile, sem gravar, esta no arquivo no fim
/// da corrida. Uma montagem por grupo: os figurantes entram na tela no MESMO
/// quadro, e ele e o do rotulo `corpo novo na zona`.
///
/// (2026-11-22, o pedido 241) O QUE CADA CORPO NOVO MONTA. Depois do 240 o quadro da chegada ficou quase so script, e uma sonda (cronometros
/// em cada peca do nascimento, nunca publicada) disse onde: os `RaiosDaForma` e a `NebulosaDaForma` montavam o recheio inteiro em TODO
/// corpo -- um emissor de particulas, tres materiais, duas texturas e dois nodes que so acendem em algumas formas --, e o resto e o preco
/// de criar os nodes do corpo. E a propria bancada lia errado: o jogo escrevia uma linha de log por corpo, e num binario de depuracao cada
/// linha descarrega a saida -- era isso, e nao o jogo, uma parte grande do quadro que esta rodada media. Por grupo: NENHUM FIGURANTE
/// NASCE COM O RECHEIO DOS RAIOS NEM COM O DA NEBULOSA; cada corpo nasce com no maximo 16 nodes, contados debaixo dele; e OS CORPOS DO GRUPO ENTRAM NO LOG NUMA
/// LINHA POR RETRATO, com o id de cada um, e fora do quadro da chegada nao sai linha nenhuma -- quem conta e um ouvido posto no log do
/// motor (<see cref="OuvidoDoLog"/>), e nao um contador escrito ao lado do print. E os CONTROLES, no gesto da nebulosa e no ultimo grupo
/// (em tres quadros, depois de a bancada mandar o coletor passar): apagar quem nunca acendeu nao monta nada; o processo segura um material
/// de particula, e ele tem a configuracao do de um corpo que acende, nas duas intensidades; o primeiro raio monta o recheio, sozinho no
/// quadro dele; acender duas vezes monta uma vez; as cinco portas que a bancada de dois processos le em todo corpo respondem sem montar --
/// o mesmo que o recheio recem-montado responde; e o retrato de corpo nao enxerga o recheio apagado, enxerga o aceso, e nao deixa passar
/// calado o que pisca.
///
/// (2026-11-23, o pedido 242) A FILA DE NASCIMENTO (`World.FilaDeNascimento.cs`). O grupo de mais de quatro corpos nao nasce mais no quadro
/// do retrato: nasce quatro por quadro, o mais perto primeiro. A CHEGADA de cada grupo do desfile deixou de ser UM quadro e passou a ser
/// do primeiro nascimento ao ultimo, e as reguas do 240 valem em cada quadro dela. Por grupo: OS CORPOS NASCEM NO MAXIMO QUATRO POR
/// QUADRO, EM QUADROS SEGUIDOS (18 = 4+4+4+4+2), OS MAIS PERTO PRIMEIRO (a ordem sai das linhas de log, e a distancia do boneco de cada
/// um); uma linha de log por LEVA; e O QUADRO INTEIRO de cada quadro da chegada cabe no teto da chegada (metade do teto do quadro da
/// base: 1,6 quadro) -- agora cobrado tambem nas levas de dezoito formas do Frost, que a fila tornou caso de jogo. O CONTRA-EXEMPLO mora
/// na mesma corrida: a leva do MEIO do Frost chega com a fila DESLIGADA (o botao `World.TetoDeNascimentosDeTeste`, o jogo de antes) -- os
/// dezoito nascem num quadro so, na ordem do retrato, e a mesma regua tem de REPROVAR; e ela e a medida do ANTES de toda corrida (o script
/// do pior quadro com a fila tem de custar menos da metade do script daquele). E OS CONTROLES DA FILA, depois do desfile, com FANTASMAS
/// (corpos que so existem no retrato que a bancada fabrica): o retrato grande faz nascer so os quatro mais perto; quem chega sozinho com
/// a fila andando entra nela; a fila anda no quadro do mundo, sem retrato nenhum; quem sai antes de nascer nao nasce; o corpo nasce onde
/// o retrato o mostrou por ultimo, com a hora dele; o retrato pequeno sem fila nasce inteiro na chamada, na ordem dele, e nem o meu corpo
/// nem quem ja tem boneco entram na conta dele; o retrato e a fila dividem a conta do quadro; cada corpo que sai da tela abre uma vaga a
/// mais no quadro (o cadaver entra junto com a saida do vivo); a troca de zona leva a fila e a memoria de forma de quem esperava; e no
/// empate de distancia nasce o de menor id.
///
/// OS SEIS DEFEITOS QUE ELA GUARDA sao os do `Aquecimento` sem o ato (e sem o arquivo na fila) de cada um:
/// `--semensaiodagota`, `--semensaiodoplaneta` (o planeta e o estouro dele), `--semensaiodanebulosa`,
/// `--semensaiodanevoa`, `--semensaiodoembate` e (adendo 13) `--semensaiodachamadivina`. Com os seis na linha, a mesma
/// regua tem que reprovar os treze quadros.
///
/// A RODADA PRECISA DE `--mudezteste` (as fixtures do embate) E DE `--vooteste` (a skill de voo) na linha. E roda com
/// `--semfauna` (2026-11-19): com a fauna ligada os bichos do planeta vestem a folha da especie deles antes do gesto do
/// zoologico, e a espera que ele mede fica so a das folhas que ainda faltavam.
/// </summary>
public partial class RoboDoPrimeiroEstouro
{
	/// <summary>`--avulsos`: A RODADA DOS PRIMEIROS USOS AVULSOS. Sozinha: nao divide processo com as outras rodadas.</summary>
	private readonly bool _avulsos = Tem("--avulsos") && !Tem("--temas") && !Tem("--pecas") && !Tem("--sons") && !Tem("--scripts") && Passivo() <= 0;

	/// <summary>
	/// AS CINCO RODADAS DE INJECAO (os defeitos do `Aquecimento` de mesmo nome, ligados pelo `Boot` na linha em que o
	/// aquecimento nasce): o jogo de antes, em que ninguem desenhava o efeito antes da hora. A mesma regua tem que REPROVAR
	/// os quadros de cada um.
	/// </summary>
	private readonly bool _semEnsaioDaGota = Tem("--semensaiodagota"), _semEnsaioDaNevoa = Tem("--semensaiodanevoa"),
						  _semEnsaioDaNebulosa = Tem("--semensaiodanebulosa"), _semEnsaioDoEmbate = Tem("--semensaiodoembate"),
						  _semEnsaioDoPlaneta = Tem("--semensaiodoplaneta"), _semEnsaioDaChamaDivina = Tem("--semensaiodachamadivina");

	private const string DefeitoDaGota = "o aquecimento sem o shader e sem o ensaio da gota",
						 DefeitoDaNevoa = "o aquecimento sem o shader e sem o ensaio da nevoa de altitude",
						 DefeitoDaNebulosa = "o aquecimento sem o ensaio da nebulosa",
						 DefeitoDoEmbate = "o aquecimento sem o ensaio da tela do embate",
						 DefeitoDoPlaneta = "o aquecimento sem os shaders e sem o ensaio do planeta e do estouro dele",
						 DefeitoDaChamaDivina = "o aquecimento sem o ensaio da chama divina";

	private enum Avulso
	{
		Gota, Estouro, Nebulosa, Nevoa, Embate, Planeta, EstouroNoEspaco, ChamaDivina, Coluna, Branco, Galaxia, Fogo, TempoParado,
		Arvore, Sol, DeathBall, EsferaRosa,
	}

	/// <summary>Quanto dura a gota do gesto, e o `ms` do estouro (600 e o da Final Explosion: um quad de 660 px de lado), em ms.</summary>
	private const long MsDaGota = 1200, MsDoEstouro = 600;

	/// <summary>A forma cuja paleta acende a nebulosa do gesto: o primeiro estagio do Ultra Instinto.</summary>
	private const string FormaDaNebulosa = "ui_sign";

	private static readonly NodePath CaminhoDaNevoa = "NevoaDeAltitude/Nevoa", CaminhoDosPlanetas = "Planetas";

	/// <summary>O arquivo que cada gesto usa pela primeira vez: o do shader -- ou, nas tres esferas do ultimato, o da folha.</summary>
	private static string ShaderDoAvulso(Avulso a)
	{
		if (a == Avulso.Sol) return SupernovaDesenhada.FolhaDoSol;
		if (a is Avulso.DeathBall or Avulso.EsferaRosa) return SupernovaDesenhada.FolhaDaDeathBall;
		string nome = a switch
		{
			Avulso.Gota => "Gota",
			Avulso.Estouro or Avulso.EstouroNoEspaco => "EstouroDePlaneta",
			Avulso.Nebulosa => "NebulosaDaForma",
			Avulso.Nevoa => "Altitude",
			Avulso.Embate => "Embate",
			Avulso.ChamaDivina => "ChamaDeAura",
			Avulso.Coluna => "ColunaDeLuz",
			Avulso.Branco => "BrancoDaSombra",
			Avulso.Galaxia => "GalaxiaDoInstinto",
			Avulso.Fogo => "FogoEmVolta",
			Avulso.TempoParado => "TempoParado",
			Avulso.Arvore => "VentoNaCopa",
			_ => "PlanetaMorrendo",
		};
		return $"{PastaDosShaders}/{nome}.gdshader";
	}

	/// <summary>Quem no ensaio do lobby desenha o que cada gesto usa -- e, por tabela, que defeito injetado o reprova.</summary>
	private static AtoDoEnsaio AtoDoAvulso(Avulso a) => a switch
	{
		Avulso.Gota => AtoDoEnsaio.Gota,
		Avulso.Estouro or Avulso.EstouroNoEspaco => AtoDoEnsaio.EstouroDePlaneta,
		Avulso.Nebulosa => AtoDoEnsaio.Nebulosa,
		Avulso.Nevoa => AtoDoEnsaio.Nevoa,
		Avulso.Embate => AtoDoEnsaio.Embate,
		Avulso.ChamaDivina => AtoDoEnsaio.ChamaDivina,
		Avulso.Coluna or Avulso.Branco or Avulso.Galaxia or Avulso.Fogo => AtoDoEnsaio.EstreiaDivina,
		Avulso.TempoParado or Avulso.Sol or Avulso.DeathBall or Avulso.EsferaRosa => AtoDoEnsaio.SemAto,
		Avulso.Arvore => AtoDoEnsaio.Vento,
		_ => AtoDoEnsaio.Planeta,
	};

	private static string NomeDoAvulso(Avulso a) => a switch
	{
		Avulso.Gota => "a GOTA do transe (`World.AoCairEfeito(\"ondulacao\")` -> `GotaNaTela.Cair`: um retangulo de tela cheia com o `Gota.gdshader`)",
		Avulso.Estouro => "o ESTOURO no mundo (`World.AoCairEfeito(\"explosao_final\")` -> `EstouroNoMundo`: um quad com o `EstouroDePlaneta.gdshader`)",
		Avulso.Nebulosa => "a NEBULOSA do Ultra Instinto (`NebulosaDaForma.Definir` no corpo local: um sprite com o `NebulosaDaForma.gdshader`)",
		Avulso.Nevoa => "a NEVOA de altitude (o corpo decola -> `World.EfeitosDaAltura` -> `NevoaDeAltitude`: um retangulo de tela cheia com o `Altitude.gdshader`)",
		Avulso.Embate => "a tela do EMBATE (o pacote do comeco de um ZanzoClash -> `ClashQte.Comecou`: o fundo de tela cheia com o `Embate.gdshader`)",
		Avulso.Planeta => "o PLANETA visto do espaco (`World.DesenharPlanetas` -> `PlanetaDesenhado`: um sprite com o `PlanetaMorrendo.gdshader`)",
		Avulso.ChamaDivina => "a CHAMA DIVINA (a `CargaVisual` do corpo local veste o Blue e acende -> `ChamaDeAura`: um quad com o `ChamaDeAura.gdshader`)",
		Avulso.Coluna => "a COLUNA DE LUZ da estreia do -Sign- (o beat `ColunaDeLuz` dos 2,0 s -> `Transformacao.AcenderAEstreiaDivina`: um quad com o `ColunaDeLuz.gdshader`)",
		Avulso.Branco => "o BRANCO COM A SOMBRA da estreia do -Sign- (o beat `SombraNoBranco` dos 12,0 s -> `Transformacao.AbrirOBranco`: um quad de tela cheia com o `BrancoDaSombra.gdshader`)",
		Avulso.Galaxia => "a GALAXIA da estreia do Perfected (o beat `Galaxia` dos 2,0 s -> `Transformacao.AcenderAEstreiaDivina`: um quad com o `GalaxiaDoInstinto.gdshader`)",
		Avulso.Fogo => "o FOGO EM VOLTA da estreia do Ultra Ego (o beat `FogoEmVolta` dos 4,0 s -> `Transformacao.AcenderAEstreiaDivina`: um quad com o `FogoEmVolta.gdshader`, e o cone por dentro)",
		Avulso.TempoParado => "o MARROM do tempo parado (`World.AoCairEfeito(\"tempo_parado\")` -> `FiltroDoTempoParado.Ligado`: um retangulo de tela cheia com o `TempoParado.gdshader`)",
		Avulso.Arvore => "a ARVORE que entra na tela (o corpo chega ao lado dela: um tile de vegetacao com o material do `VentoNaVegetacao`, o `VentoNaCopa.gdshader`)",
		Avulso.Sol => "a SUPERNOVA (o retrato com `Ocupacao.Supernova` -> `World.MarcarSupernova` -> `SupernovaDesenhada`: a folha do sol, `MegaSupernova2018`)",
		Avulso.DeathBall => "a DEATH BALL do ultimato (o retrato com `Ocupacao.DeathBallDoUltimato` -> `SupernovaDesenhada`: a folha `deathball2017purple2`)",
		Avulso.EsferaRosa => "a ESFERA ROSA do Kid Boo (o retrato com `Ocupacao.EsferaRosaDoUltimato` -> `SupernovaDesenhada` e `EsferaRosaDoKid`: a folha da Death Ball, escondida, e o `EsferaDeKi.gdshader`)",
		_ => "o planeta ESTOURA no espaco (`PlanetaDesenhado.AplicarAgonia` -> `Estourar`: um quad com o `EstouroDePlaneta.gdshader`)",
	};

	/// <summary>O que esta rodada tem de proprio dos avulsos, pra nota "rodada:" do relatorio.</summary>
	private string RotuloDosAvulsos() =>
		(_semEnsaioDaGota ? $" | DEFEITO INJETADO: {DefeitoDaGota} (`--semensaiodagota`)" : "")
		+ (_semEnsaioDoPlaneta ? $" | DEFEITO INJETADO: {DefeitoDoPlaneta} (`--semensaiodoplaneta`)" : "")
		+ (_semEnsaioDaNebulosa ? $" | DEFEITO INJETADO: {DefeitoDaNebulosa} (`--semensaiodanebulosa`)" : "")
		+ (_semEnsaioDaNevoa ? $" | DEFEITO INJETADO: {DefeitoDaNevoa} (`--semensaiodanevoa`)" : "")
		+ (_semEnsaioDoEmbate ? $" | DEFEITO INJETADO: {DefeitoDoEmbate} (`--semensaiodoembate`)" : "")
		+ (_semEnsaioDaChamaDivina ? $" | DEFEITO INJETADO: {DefeitoDaChamaDivina} (`--semensaiodachamadivina`)" : "");

	/// <summary>Cada primeiro uso que a rodada alcancou: qual, se a luz estava acesa, o quadro, e o que o Godot respondeu antes e depois dele.</summary>
	private readonly List<(Avulso Qual, bool ComLuz, int Quadro, bool NaMemoriaAntes, bool NaTela, string Nota)> _usosAvulsos = [];

	/// <summary>
	/// Os usos a espera de conferencia no fim do quadro, e quantos quadros ainda se espera pelo item de cada um: e no fim
	/// do quadro que se sabe se o item esta na tela, e o do planeta pode entrar nela um ou dois quadros depois de nascer
	/// (a camera ainda esta chegando na zona).
	/// </summary>
	private readonly List<(int Uso, int Quadros)> _usosAConferir = [];

	/// <summary>O FATO DE PARTIDA de cada shader: o Godot o tinha no cache antes do primeiro gesto da rodada (`ResourceLoader.HasCached`)?</summary>
	private readonly Dictionary<string, bool> _avulsoNaMemoria = new(StringComparer.Ordinal);

	/// <summary>Os shaders que a bancada carregou ela mesma, pra o sal do `--driverfrio` entrar antes do primeiro material. Ver <see cref="PrepararOsAvulsos"/>.</summary>
	private readonly List<Shader> _carregadosPraOSal = [];

	private int _passoAvulso;
	private bool _avulsosComLuz, _ouvindoOEmbate, _embatePedido, _embateVisto, _esperandoANevoa, _nevoaVista, _esperandoOPlaneta, _planetaVisto;
	private double _embateAos, _nevoaAos, _planetaAos;
	private PointLight2D? _luzAvulsa;
	private bool _zonaTrocou, _coberturaNoPlaneta;

	/// <summary>
	/// (2026-11-19, o pedido 238) A estreia divina do gesto em curso (5a a 5c), quantos beats dela ja foram vistos, quais dos quatro
	/// quads ja nasceram nesta rodada e quando (na vida da bancada) nasceu o ultimo.
	/// </summary>
	private Transformacao? _cenaDivina;
	private int _beatsDaCenaDivina;
	private bool _colunaVista, _brancoVisto, _galaxiaVista, _fogoVisto;
	private double _ultimoQuadDivinoAos = -1;

	/// <summary>Quanto a estreia divina do gesto fica viva depois de o ultimo quad dela nascer, em segundos: os quadros em que ele e desenhado.</summary>
	private const double DepoisDoQuadDivino = 0.5;

	/// <summary>
	/// (2026-11-19, o pedido 238) O zoologico do gesto 5e: os corpos que o servidor pos; a espera por folha da thread principal antes
	/// dele e a que o gesto custou (-1: a rodada nao chegou nele); quantas das folhas de bicho o Godot nao tinha na memoria antes; e
	/// quantos bichos apareceram vestidos da folha da especie deles.
	/// </summary>
	private List<(int Id, string Nome, string Folha, bool Bravo)> _zoo = [];
	private double _esperaAntesDoZoo, _esperaDoZoo = -1;
	private int _folhasDeBichoFrias, _bichosVestidos;

	/// <summary>
	/// (2026-11-20, o pedido 239) A ARVORE do gesto 4a. As celulas de vegetacao em volta do campo da bancada -- a camada, a celula e o
	/// retangulo DESENHADO de cada uma, no espaco da camada --, achadas uma vez no preparo; a do gesto; a celula de onde o corpo saiu;
	/// e o que a rodada viu: se alguma entrou na tela ANTES do gesto (o primeiro uso ja teria sido gasto) e quando a do gesto entrou.
	/// </summary>
	private readonly List<(TileMapLayer Camada, Vector2I Celula, Rect2 Desenho)> _arvores = [];
	private (TileMapLayer Camada, Vector2I Celula, Rect2 Desenho)? _arvoreDoGesto;
	private Vector2I _casaDoCorpo;
	private bool _esperandoAArvore, _arvoreVista, _arvoreAntesDaHora, _arvoreDebaixoDaLuz;
	private double _arvoreAos;

	/// <summary>Quantas celulas em volta do corpo a rodada varre atras de vegetacao, e a quantas da arvore o corpo para (ao norte dela: a copa cresce pra cima).</summary>
	private const int RaioDasArvores = 24, CelulasAteAArvore = 3;

	/// <summary>
	/// (2026-11-20, o pedido 239) O DESFILE do gesto 5f (os corpos de folha propria): os nomes dos grupos (do servidor), o grupo em curso, os figurantes dele (o id e a
	/// folha que cada um tem de vestir), a espera por folha da thread principal antes dele e as folhas dele que o Godot nao tinha na
	/// memoria antes; e, de cada grupo fechado, o que a rodada mediu.
	/// </summary>
	private string[] _gruposDoDesfile = [];
	private int _grupoDoDesfile;
	private List<(int Id, string Folha)> _figurantes = [];
	private double _esperaAntesDoGrupo;
	private string[] _friasDoGrupo = [];
	private readonly List<(string Nome, string[] Folhas, int Postos, int Vestidos, double Espera, string[] Frias)> _desfile = [];

	/// <summary>Ate quando o grupo do desfile espera os figurantes aparecerem vestidos, em segundos (o pacote de aparencia e o retrato chegam em um ou dois tiques).</summary>
	private const double PrazoDoGrupo = 4.0;

	/// <summary>
	/// (2026-11-21, o pedido 240) A CHEGADA EM GRUPO: o quadro em que os figurantes de cada grupo do desfile entram na tela do cliente, e o
	/// que ele custa fora do script. Por quadro da rodada (a numeracao do `_desenhoPartido`): quando rodou o carimbo que o gancho do fim do
	/// quadro ANTERIOR enfileirou como chamada adiada (o motor esvazia a fila na ordem: ele roda depois das adiadas que o script daquele
	/// quadro deixou) e quanto o coletor do .NET ja tinha parado o processo ate ali, a memoria de textura do renderizador, os dois
	/// contadores do `VistosDeGente` e quantos corpos a tela do cliente
	/// tem. Por grupo fechado: o quadro em que
	/// ele foi posto, o da chegada (-1 = ninguem entrou na tela), o do fecho, quantos figurantes entraram na tela nesse quadro, e quantas
	/// texturas distintas as luzes de aura deles e a do corpo local usam.
	/// (2026-11-22, o pedido 241) E mais, por quadro: quantas linhas `campo de visao` o ouvido do log ja pegou e quantos retratos o mundo
	/// ja tratou, e os contadores de nodes e de objetos do motor; por grupo fechado: quantos figurantes estavam com o recheio dos raios
	/// montado e quantos com o da nebulosa (ver <see cref="ComRecheio"/>), os ids deles e quantos nodes cada um tem (<see cref="NosDoCorpo"/>).
	/// (2026-11-23, o pedido 242) E mais dois, por quadro: quantos corpos remotos o mundo ja fez nascer (`World.NascimentosDeTeste`: so sobe)
	/// e quantos esperam a vez na fila de nascimento; por grupo fechado: a distancia do boneco de cada figurante ao corpo local (na ordem
	/// dos ids; -1 = sem boneco) e se o grupo chegou com a fila desligada.
	/// </summary>
	private readonly List<(ulong FimDaFilaAnterior, double PausaNaFilaAnterior, ulong TexturaMem, int Anotacoes, int Gravacoes, int Remotos,
	                       int Linhas, int Retratos, int Nos, int Objetos, int Nascimentos, int NaFila, long FolhasKiB)> _chegadaPorQuadro = new(16384);
	private readonly List<(int Posto, int Chegada, int Fecho, int Juntos, int TexturasDeLuz, int ComRaios, int ComNebulosa, int[] Ids, int[] Nos,
	                       float[] Distancias, bool SemFila)> _chegadas = [];

	/// <summary>
	/// (2026-11-23, o pedido 242) A FILA DE NASCIMENTO (`World.FilaDeNascimento.cs`): quantos corpos nascem por quadro enquanto ha fila. O
	/// numero e ESCRITO AQUI, e nao lido do `World.NascimentosPorQuadro`: a regua que le a constante que ela mede passa com qualquer valor
	/// dela (ha uma guarda que compara os dois).
	/// </summary>
	private const int PorQuadroNaFila = 4;

	/// <summary>A folga da regua da ordem, em pixels: dois figurantes a menos disso um do outro contam como empatados (as duas fileiras do desfile tem pares a mesma distancia do corpo).</summary>
	private const float FolgaDaOrdem = 0.5f;

	/// <summary>
	/// (2026-11-23, o pedido 242) Os ids dos FANTASMAS dos controles da fila: corpos que so existem nos retratos que a bancada fabrica. O
	/// servidor da ids pequenos, em ordem; estes ficam longe deles (cem ids, de `IdDoFantasma` em diante). As familias: os vinte do retrato
	/// grande, os seis da fila parada, os dez dos retratos pequenos, os cinco que saem da tela, os nove da conta do quadro, os dezesseis
	/// dos dois retratos com vagas, os tres da troca de zona e os tres do empate.
	/// </summary>
	private const int IdDoFantasma = 1_942_000, IdDaFilaParada = IdDoFantasma + 20, IdDoRetratoPequeno = IdDoFantasma + 30,
	                  IdDoQueSai = IdDoFantasma + 40, IdDaConta = IdDoFantasma + 50, IdDaVaga = IdDoFantasma + 60,
	                  IdDaTrocaDeZona = IdDoFantasma + 80, IdDoEmpate = IdDoFantasma + 85;

	/// <summary>
	/// (2026-11-23, o pedido 242) OS CONTROLES DA FILA -- ver <see cref="ControlarAFila"/>: o passo em curso (-1 = nao comecou), as reguas
	/// que cada passo ja fechou na hora, os quadros em que cada familia de fantasmas foi posta -- o retrato grande, a fila parada e a fila
	/// solta, os retratos pequenos, a conta do quadro, o retrato com vagas e o empate (as contas por quadro e a ordem das linhas de log
	/// saem deles no relatorio) --, a hora do servidor no quadro em que a fila parou e quantos quadros a bancada esperou o relogio dele
	/// andar, quantos dos tres fantasmas da troca de zona esperavam a vez quando o servidor levou o corpo e quantos ainda esperavam no
	/// quadro em que a zona trocou (-1 = a rodada nao chegou la), e se a conferencia no espaco ja rodou e os tres do empate ja sairam.
	/// </summary>
	private int _passoDaFila = -1;
	private readonly List<(bool Ok, string Frase)> _controlesDaFila = [];
	private int _quadroDoRetratoGrande = -1, _quadroDaFilaParada = -1, _quadroDaFilaSolta = -1, _quadroDoRetratoPequeno = -1, _quadroDaConta = -1,
	            _quadroDaVagaSemFila = -1, _quadroDoEmpate = -1, _esperavamNaTroca = -1, _naFilaNaTrocaDeZona = -1;
	private long _horaDaFilaParada;
	private int _esperaDoRelogio;
	private bool _filaConferidaNoEspaco, _empateTirado;

	/// <summary>O grupo do desfile que chega com a fila DESLIGADA (o defeito injetado, o jogo de antes): o penultimo -- a leva do meio das formas do Frost.</summary>
	private int GrupoSemFila => _gruposDoDesfile.Length - 2;

	/// <summary>(2026-11-22, o pedido 241) O ouvido do log e as linhas `campo de visao` que ele pegou, cada uma com o quadro em que saiu. Ver <see cref="OuvidoDoLog"/>.</summary>
	private readonly OuvidoDoLog _ouvido = new();
	private readonly List<(int Quadro, string Texto)> _linhasDeChegada = [];

	/// <summary>(2026-11-22, o pedido 241) Quantos nodes um corpo traz ao nascer, no maximo: os figurantes do desfile nascem com 16 (eram 18 com o recheio dos raios e o da nebulosa).</summary>
	private const int NosPorCorpoNaChegada = 16;

	/// <summary>
	/// (2026-11-22, o pedido 241) O recheio da nuvem do corpo LOCAL em volta do primeiro acender dela (o gesto da nebulosa): montado antes,
	/// montado depois, e o nome da excecao se o `Definir` estourou. Nulo = a rodada nao passou pelo gesto.
	/// </summary>
	private (bool Antes, bool Depois, string Estouro)? _recheioDaNuvem;

	/// <summary>
	/// (2026-11-22, o pedido 241) Os controles do recheio no ultimo grupo do desfile, na ordem: passou, e a frase com a medida. Ver
	/// <see cref="ControlarORecheio"/>, que roda em tres quadros (`_faseDoControle`): o que as cinco portas responderam sem recheio, o
	/// quadro do primeiro raio e quanto custou montar o recheio por uma porta ficam guardados de um quadro pro outro.
	/// </summary>
	private readonly List<(bool Ok, string Frase)> _controlesDoRecheio = [];
	private int _faseDoControle;

	/// <summary>
	/// (2026-11-23) Os ids dos cinco figurantes dos controles, escolhidos na fase 1; e o que, numa rodada de injecao sem o ensaio do lobby
	/// (`--semensaio`, `--semaquecimento`), vira nota em vez de regua.
	/// </summary>
	private int[] _corposDoControle = [];
	private readonly List<string> _notasDoRecheio = [];
	private (bool Emitindo, Color Cor, float Forca, float Lado, Vector2 Centro) _portasSemRecheio;
	private int _quadroDoPrimeiroRaio = -1;
	private readonly List<string> _montagensDoRecheio = [];

	/// <summary>(2026-11-22, o pedido 241) Quanto custou, em ms, cada print de controle -- um por grupo do desfile, no quadro em que o grupo e posto. Print lento e a saida da bancada travando, e nao o jogo.</summary>
	private readonly List<double> _printsDeControle = [];
	private Callable? _carimboDaFila;
	private ulong _fimDaFilaUsec;
	private double _pausaNoFimDaFila;

	/// <summary>O carimbo do fim da fila de chamadas adiadas -- ver `_chegadaPorQuadro`. E METODO, e sem retorno: uma lambda que devolvesse valor viraria um `Callable` com retorno, e o motor reclamaria a cada quadro do que nao sabe converter.</summary>
	private void CarimbarOFimDaFila()
	{
		_fimDaFilaUsec = Time.GetTicksUsec();
		_pausaNoFimDaFila = GC.GetTotalPauseDuration().TotalMilliseconds;
	}
	private int _quadroDoPosto = -1, _quadroDaChegada = -1, _chegaramJuntos;

	/// <summary>
	/// (2026-11-21, o pedido 240) A MARCA DESTA CORRIDA na memoria da aba People: uma pessoa de bancada, posta so na memoria
	/// (`VistosDeGente.AnotarDeTeste`) antes do primeiro grupo, com uma "raca" que so esta corrida conhece. Quem a leva pro disco e a
	/// gravacao que a primeira aparencia do desfile pede: achada no arquivo no fim da corrida, ela prova que uma gravacao pedida DEPOIS
	/// dela chegou ao disco. E GUARDA DO CONSERTO, e nao regua do defeito: o jogo de antes, que gravava na hora, tambem a leva. (A raca
	/// unica so importa pra corrida feita a mao no APPDATA de verdade: o da bancada nasce vazio a cada corrida.)
	/// </summary>
	private const string NomeDaMarcaDaMemoria = "Marca da bancada";
	private string _marcaDaMemoria = "";

	/// <summary>O teto da fila de chamadas adiadas, e o do preparo do desenho, em cada quadro da chegada de um grupo (ms).</summary>
	private const double TetoForaDoScriptNaChegada = 2.0;

	/// <summary>
	/// (2026-11-23, o pedido 242) O TETO DA CHEGADA, pro quadro do MEIO da chegada de uma leva grande: metade do teto do quadro da base --
	/// 1,6 quadro da base, 13,3 ms num monitor de 120 Hz. O quadro em que nascem quatro corpos custa um quadro parado (8,0 a 8,6 ms nas
	/// rodadas `sc1` e `sc2`), e o dos dezoito de uma vez, 19,2 a 19,5: o teto do quadro da base (3,2 quadros, 26,6 ms) deixa os dois
	/// passarem. Ver o `RelatarAsChegadas`, que diz por que e o do meio.
	/// </summary>
	private double TetoDoQuadroDaChegada => _tetoDoQuadroDaBase / 2;

	/// <summary>Quanto a memoria de textura do renderizador pode crescer por corpo no quadro da chegada, em KiB (os quads dos raios e da nebulosa de cada corpo somam 8).</summary>
	private const int TexturaPorCorpoNaChegada = 32;

	/// <summary>Em quantos quadros depois do fecho de um grupo a rodada procura o quadro em que os figurantes saem da tela do cliente (o grupo seguinte so e posto 1,5 s depois).</summary>
	private const int QuadrosAteASaida = 150;

	/// <summary>
	/// (2026-11-20, o pedido 239) O PALCO SEM POVO, do zoologico ate o corpo ir pro espaco. A espera por folha que o zoologico e o
	/// desfile medem (`FolhasPresas.EsperaDeTeste`) e a de TODA folha que passa pela porta: o habitante que entra na tela do cliente
	/// (ou que troca de roupa, ou de forma) no meio de um grupo le a folha dele, e a leitura cai na conta do grupo. Na rodada `ka1` de
	/// 2026-11-20 o grupo do Babidi "esperou" 2,6 ms com as tres folhas dele na memoria e sem corpo novo nenhum alem dos tres dele --
	/// de quem foi a leitura, nao se achou. A zona e esvaziada antes (`GameServer.PalcoC_SemPovo`: quantos sairam), e no fecho de cada
	/// grupo a rodada conta os corpos ALHEIOS que entraram na tela do cliente desde que ele foi posto; e no fim do desfile a mesma limpeza
	/// roda de novo, e nao pode achar ninguem. As duas contas tem de dar zero.
	/// </summary>
	private bool _zonaVazia;
	private int _sairamDaZona, _alheiosNoPalco, _remotosAntesDoGrupo, _voltaramPraZona = -1;

	/// <summary>
	/// (2026-11-20, o pedido 239) As tres esferas do ultimato (o gesto 5g): quantas folhas entraram pela porta de toda folha do cliente
	/// (`FolhasPresas.Quantas`) dentro dos tres gestos, e quanto a thread principal esperou por elas ali (`FolhasPresas.EsperaDeTeste`).
	/// </summary>
	private int _folhasDoUltimatoPelaPorta;
	private double _esperaDoUltimato;

	/// <summary>
	/// Quao escuro o espaco esta pra as luzes de efeito, lido no ultimo gesto da rodada (segundos depois de a zona montar:
	/// no quadro em que o planeta aparece o ambiente ainda e o do planeta de onde se veio): e o que diz se uma luz pode
	/// alcancar um planeta em jogo.
	/// </summary>
	private float _escuridaoNoEspaco = -1, _noiteNoEspaco = -1;

	// =====================================================================
	// O ROTEIRO
	// =====================================================================
	/// <summary>
	/// UM GESTO POR VEZ, cada primeiro uso num quadro so dele. Chamado todo quadro depois da base (quem chama e o
	/// `_Process`); cada passo comeca pela espera dele.
	/// </summary>
	private void AndarNosAvulsos(World mundo, Jandirus.Server.GameServer srv, GameClient cli)
	{
		switch (_passoAvulso)
		{
			case 0:
				if (_t < 1.0) return;
				PrepararOsAvulsos(cli);
				break;

			// ---- OS QUATRO GESTOS DO CHAO: a primeira passada (1 a 6) sem luz, a segunda (12 a 17) com a luz em cima do corpo ----
			case 1 or 12:
			{
				if (_t < 1.5) return;
				bool antes = NaMemoria(Avulso.Gota);
				mundo.AoCairEfeito("ondulacao", MsDaGota);
				AnotarOAvulso(Avulso.Gota, antes);
				break;
			}
			case 2 or 13:
			{
				if (mundo.OndulandoDeTeste || _t < 2.0) { if (_t > 8) Desistir("a gota do gesto acabou de ondular em 8 s"); return; }
				bool antes = NaMemoria(Avulso.Estouro);
				mundo.AoCairEfeito("explosao_final", MsDoEstouro);
				AnotarOAvulso(Avulso.Estouro, antes);
				break;
			}
			case 3 or 14:
			{
				if (_t < 2.0) return;
				if (NebulosaDoCorpo(mundo, cli) is not { } nuvem) { Desistir("o corpo local tem o node da nebulosa (`Nebulosa`)"); return; }
				bool antes = NaMemoria(Avulso.Nebulosa);
				// (2026-11-22, o pedido 241) o recheio da nuvem do corpo local nasce AQUI, no primeiro acender -- ver `_recheioDaNuvem`. (O
				// `Definir` que estoura vira regua vermelha, e nao um robo parado no mesmo passo ate a paciencia acabar.)
				bool montada = nuvem.MontadoDeTeste;
				string estouro = "";
				try { nuvem.Definir(Catalogo.PaletaDaNebulosa(Catalogo.Def(FormaDaNebulosa))); }
				catch (Exception x) { estouro = x.GetType().Name; }
				_recheioDaNuvem ??= (montada, nuvem.MontadoDeTeste, estouro);
				AnotarOAvulso(Avulso.Nebulosa, antes);
				break;
			}
			case 4 or 15:
				if (_t < 1.5) return;
				NebulosaDoCorpo(mundo, cli)?.Definir(null);
				Marcar("a nebulosa apaga");
				break;
			case 5 or 16:
				if (_t < 0.8) return;
				_nevoaVista = false;
				_esperandoANevoa = true;
				cli.SendHabilidade("voar");
				Marcar("o corpo DECOLA (`SendHabilidade(\"voar\")`, a tecla do voo)");
				break;
			case 6 or 17:
				if (!_nevoaVista) { if (_t > 8) Desistir("a nevoa de altitude apareceu em 8 s depois de o corpo decolar (a rodada precisa de `--vooteste`)"); return; }
				if (_vida - _nevoaAos < 2.0) return;
				cli.SendHabilidade("voar");
				Marcar("o corpo POUSA (a mesma tecla)");
				break;

			// ---- pousou: (2026-11-20, o pedido 239) A ARVORE -- sem luz agora (7), e de novo logo depois de a luz acender (10) ----
			// ANTES DO EMBATE: nas duas corridas de medida com o driver frio (2026-11-20, com a arvore depois dele) uma arvore entrou
			// na tela no quadro em que o rival do embate nasce, e o primeiro uso foi gasto ali, calado; e o embate deixa o corpo fora
			// do campo da bancada (de 1 a 9 celulas de onde estava, nas quatro corridas). O corpo vai pra junto da arvore mais perto,
			// e o primeiro uso e o quadro em que a primeira entra na tela -- quem o anota e o `NoFimDoQuadroDosAvulsos`. Depois o
			// corpo volta pro campo.
			case 7 or 10:
				if (_passoAvulso == 7 && mundo.AlturaDeTeste > 0.01f) { if (_t > 12) Desistir("o corpo pousou em 12 s"); return; }
				if (_t < 1.5) return;
				if (!IrAteAArvore(mundo, srv, cli)) { Desistir("ha uma arvore (um tile com o material do vento) a ate " + RaioDasArvores + " celulas do campo da bancada, com chao livre ao lado"); return; }
				break;
			case 8 or 11:
				if (!_arvoreVista) { if (_t > 6) Desistir("a arvore do gesto entrou na tela em 6 s depois de o corpo chegar ao lado dela"); return; }
				if (_vida - _arvoreAos < 1.5) return;
				LevarOCorpo(mundo, srv, cli, _casaDoCorpo);
				Marcar("o corpo VOLTA pro campo da bancada");
				break;

			// ---- A LUZ ACENDE (no campo, longe de qualquer arvore), e os quatro se repetem depois da arvore com luz ----
			case 9:
				if (_t < 1.5) return;
				if (!AcenderALuzAvulsa(mundo, cli)) { Desistir("o corpo local existe pra receber a luz da segunda passada"); return; }
				_avulsosComLuz = true;
				Marcar("a LUZ da segunda passada acende em cima do corpo");
				AnotarOPrimeiroCorpoIluminado("a luz da rodada dos avulsos, acesa em cima do corpo");
				break;

			// ---- pousou de novo: a luz apaga, e vem O EMBATE ----
			case 18:
				if (mundo.AlturaDeTeste > 0.01f || _t < 1.5) { if (_t > 12) Desistir("o corpo pousou em 12 s (segunda passada)"); return; }
				ApagarALuzAvulsa();
				_avulsosComLuz = false;
				Marcar("a luz da segunda passada apaga");
				break;
			case 19:
				if (_t < 1.0) return;
				_embatePedido = true;
				if (!srv.EmbateDeVelocidadeDeTeste(cli.LocalId))
				{
					Conferir(false, "o servidor armou o ZanzoClash do gesto do embate (a rodada precisa de `--mudezteste`, e o gatilho de producao tem que aceitar)");
					_passoAvulso = 22;
					_t = 0;
					return;
				}
				Marcar("o servidor ARMA um ZanzoClash contra um corpo forjado ao lado (`GameServer.EmbateDeVelocidadeDeTeste`)");
				break;
			case 20:
				if (!_embateVisto)
				{
					if (_t <= 4) return;
					Conferir(false, "o pacote do comeco do embate chegou ao cliente em 4 s");
					_passoAvulso = 21;
					_t = 0;
					return;
				}
				if (_vida - _embateAos < 1.5) return;
				srv.SoltarEmbateDeTeste(cli.LocalId);
				Marcar("o embate e ENCERRADO no servidor (`GameServer.SoltarEmbateDeTeste`)");
				break;
			case 21:
				// (o desfecho fica 2,2 s na tela e o fundo sai em fade: so depois disso a tela do embate apaga)
				if (_t < 3.6) return;
				srv.LimparAMudezDeTeste();
				break;

			// ---- (2026-11-19, o pedido 238) OS CINCO QUE CHEGARAM DEPOIS, ainda no chao e sem luz ----
			// AS TRES ESTREIAS DIVINAS, de verdade: a cena nasce pelo pacote do servidor e os quads dela nascem nos beats deles -- quem os
			// anota e o `AcompanharAEstreiaDivina`, no fim do quadro do beat.
			case 22 or 24 or 26:
			{
				if (_t < 1.5) return;
				string forma = _passoAvulso == 22 ? "ui_sign" : _passoAvulso == 24 ? "ui_perfected" : "ultra_ego";
				if (!EstrearADivina(mundo, cli, forma)) { Desistir($"a forma `{forma}` tem cena de estreia, e ela nasceu no corpo local"); return; }
				break;
			}
			case 23:
				if (!OsQuadsDaEstreiaNasceram(_colunaVista && _brancoVisto, 20, "a coluna de luz e o branco com a sombra nasceram em 20 s da estreia do -Sign-")) return;
				break;
			case 25:
				if (!OsQuadsDaEstreiaNasceram(_galaxiaVista, 10, "a galaxia nasceu em 10 s da estreia do Perfected")) return;
				break;
			case 27:
				if (!OsQuadsDaEstreiaNasceram(_fogoVisto, 12, "o fogo em volta nasceu em 12 s da estreia do Ultra Ego")) return;
				break;

			// O TEMPO PARADO: liga pela chamada do pacote de efeito, e desliga um segundo e meio depois.
			case 28:
			{
				if (_t < 1.5) return;
				bool antes = NaMemoria(Avulso.TempoParado);
				mundo.AoCairEfeito(Jandirus.Net.Protocol.EfeitoDoTempoParado, -1);
				AnotarOAvulso(Avulso.TempoParado, antes);
				break;
			}
			case 29:
				if (_t < 1.5) return;
				mundo.AoCairEfeito(Jandirus.Net.Protocol.EfeitoDoTempoParado, 0);
				Marcar("o tempo volta a andar (o marrom apaga)");
				break;

			// ---- (2026-11-20, o pedido 239) OS DOIS GRUPOS QUE FALTAVAM ALEM DA ARVORE, ainda no chao ----
			// AS TRES ESFERAS DO ULTIMATO: o retrato do servidor diz que o corpo local esta concentrando, e o seguinte (o de verdade)
			// desfaz -- a esfera se apaga em meio segundo, sem estouro. ANTES DO ZOOLOGICO: dele em diante a zona fica sem povo, e o
			// quadro de um mundo vazio custa menos que o da base da rodada -- a regua do quadro perderia a folga que tem.
			case 30 or 31 or 32:
			{
				if (_t < 1.5) return;
				(Avulso qual, Ocupacao ocupacao) = _passoAvulso switch
				{
					30 => (Avulso.Sol, Ocupacao.Supernova),
					31 => (Avulso.DeathBall, Ocupacao.DeathBallDoUltimato),
					_ => (Avulso.EsferaRosa, Ocupacao.EsferaRosaDoUltimato),
				};
				bool antes = NaMemoria(qual);
				int presas = FolhasPresas.Quantas;
				double espera = FolhasPresas.EsperaDeTeste;
				mundo.AoReceberSnapshot([new Jandirus.Net.EntityState
				{
					Id = cli.LocalId,
					Facing = (byte)Facing.South,
					Pose = Jandirus.Net.Protocol.Pose.Normal,
					Ocupacao = ocupacao,
				}]);
				// (a esfera nasce dentro da chamada de cima, e carrega a folha dela no `_Ready`: o que a porta das folhas viu e so dela)
				_folhasDoUltimatoPelaPorta += FolhasPresas.Quantas - presas;
				_esperaDoUltimato += FolhasPresas.EsperaDeTeste - espera;
				AnotarOAvulso(qual, antes);
				break;
			}

			// O ZOOLOGICO: um bicho de cada especie em volta do corpo, e a espera por folha medida ate todos estarem vestidos.
			case 33:
				if (_t < 1.5) return;
				if (!_zonaVazia)
				{
					// (2026-11-20, o pedido 239) antes do primeiro corpo de palco, a zona fica sem povo -- ver o `_zonaVazia`
					_zonaVazia = true;
					_sairamDaZona = srv.PalcoC_SemPovo(cli.LocalId);
					Marcar($"a zona fica SEM POVO: {_sairamDaZona} corpo(s) sem cliente saem do mundo (`GameServer.PalcoC_SemPovo`)");
					_t = 0;
					return;
				}
				_folhasDeBichoFrias = FolhasDeBicho().Count(c => !ResourceLoader.HasCached(c));
				_remotosAntesDoGrupo = mundo.CorposRemotosDeTeste;
				_esperaAntesDoZoo = FolhasPresas.EsperaDeTeste;
				FolhasPresas.EsperasDeTeste?.Clear();
				_zoo = srv.ZooDeTeste(cli.LocalId);
				Marcar($"o ZOOLOGICO: o servidor poe {_zoo.Count} bicho(s), um de cada especie, em volta do corpo (`GameServer.ZooDeTeste`)");
				break;
			case 34:
			{
				// (um bicho so e vestido quando chega o segundo dos dois pacotes dele -- o retrato do mundo e a aparencia; e os bravos
				// ficam quietos por 4 s: o zoologico sai antes disso)
				int vestidos = _zoo.Count(z => mundo.CorpoDeTeste(z.Id)?.GetNodeOrNull<CharacterVisual>("Visual")?.FolhaDoCorpoDeTeste == z.Folha);
				if (_t < 2.0 || (vestidos < _zoo.Count && _t < 3.5)) return;
				_bichosVestidos = vestidos;
				_esperaDoZoo = FolhasPresas.EsperaDeTeste - _esperaAntesDoZoo;
				_esperasDoZoo = FolhasPresas.EsperasDeTeste?.ToArray() ?? [];
				_alheiosNoPalco += AlheiosNoGrupo(mundo, _zoo.Count);
				srv.LimparZooDeTeste(0);
				Marcar("o zoologico SAI do mundo (`GameServer.LimparZooDeTeste`)");
				break;
			}

			// O DESFILE: um grupo de cada vez -- os figurantes nascem, a rodada espera todos aparecerem vestidos, mede e os tira.
			case 35:
				if (_t < 1.5) return;
				if (_gruposDoDesfile.Length == 0)
				{
					_gruposDoDesfile = srv.PalcoCorpos_GruposDoDesfile();
					// (2026-11-21, o pedido 240) a marca desta corrida na memoria da aba People -- ver `_marcaDaMemoria`. (O `Quantos` primeiro: ele
					// le o arquivo se ninguem o leu ainda, e a porta de bancada nao o le.)
					_marcaDaMemoria = $"corrida {Time.GetTicksUsec() % 1_000_000_000}";
					_ = VistosDeGente.Quantos;
					VistosDeGente.AnotarDeTeste(NomeDaMarcaDaMemoria, _marcaDaMemoria, "Male", cli.Visual);
				}
				if (_grupoDoDesfile >= _gruposDoDesfile.Length)
				{
					// (o desfile acabou: a limpeza de novo, pra saber se a zona ficou vazia enquanto ele durou -- ninguem pode ter voltado)
					_voltaramPraZona = srv.PalcoC_SemPovo(cli.LocalId);
					// (2026-11-23, o pedido 242) e, antes do espaco, os controles da fila de nascimento -- o passo 50
					_passoAvulso = 50;
					_t = 0;
					return;
				}
				if (_grupoDoDesfile == _gruposDoDesfile.Length - 1)
				{
					// (2026-11-22, o pedido 241) O COLETOR PASSA AGORA, a mando da bancada: o palco do ensaio do lobby morreu ha muito, e com
					// isto os embrulhos dele (o emissor e os materiais dos raios do ensaio) vao embora de verdade antes dos controles do
					// ultimo grupo -- e o estado em que o primeiro raio de uma sessao comprida acontece.
					GC.Collect();
					GC.WaitForPendingFinalizers();
					GC.Collect();
					Marcar("o coletor do .NET passa a mando da bancada, antes do ultimo grupo do desfile");
				}
				{
					long antesDoPrint = System.Diagnostics.Stopwatch.GetTimestamp();
					GD.Print($"[estouro] (print de controle: o grupo {_grupoDoDesfile + 1} do desfile vai ser posto)");
					_printsDeControle.Add((System.Diagnostics.Stopwatch.GetTimestamp() - antesDoPrint) * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
				}
				_remotosAntesDoGrupo = mundo.CorposRemotosDeTeste;
				_esperaAntesDoGrupo = FolhasPresas.EsperaDeTeste;
				// (2026-11-23, o pedido 242) O DEFEITO INJETADO, num grupo so: a leva do meio do Frost chega com a fila de nascimento DESLIGADA
				// -- o jogo de antes, em que os dezoito nascem no quadro do retrato. O botao volta ao do jogo no fecho do grupo.
				if (_grupoDoDesfile == GrupoSemFila)
				{
					World.TetoDeNascimentosDeTeste = int.MaxValue;
					Marcar("DEFEITO INJETADO: este grupo do desfile chega com a fila de nascimento DESLIGADA (`World.TetoDeNascimentosDeTeste`)");
				}
				_figurantes = srv.PalcoCorpos_Desfile(cli.LocalId, _grupoDoDesfile);
				(_quadroDoPosto, _quadroDaChegada, _chegaramJuntos) = (_quadros.Count, -1, 0);
				_friasDoGrupo = [.. _figurantes.Select(f => f.Folha).Distinct().Where(c => !ResourceLoader.HasCached(c))];
				Marcar($"o DESFILE, grupo {_grupoDoDesfile + 1} de {_gruposDoDesfile.Length}: {_gruposDoDesfile[_grupoDoDesfile]} -- o servidor poe {_figurantes.Count} figurante(s) em volta do corpo (`GameServer.PalcoCorpos_Desfile`)");
				break;
			case 36:
			{
				// (2026-11-22, o pedido 241) OS CONTROLES DO RECHEIO, no ultimo grupo, em TRES QUADROS -- ver `ControlarORecheio`
				if (_faseDoControle == 1)
				{
					if (_t < 0.4) return;
					ControlarORecheio(mundo, 2);
					(_faseDoControle, _t) = (2, 0);
					return;
				}
				if (_faseDoControle == 2)
				{
					if (_t < 0.6) return;
					ControlarORecheio(mundo, 3);
					_faseDoControle = 3;
				}
				if (_faseDoControle == 0)
				{
				int vestidos = _figurantes.Count(f => f.Folha.Length > 0 && mundo.CorpoDeTeste(f.Id)?.GetNodeOrNull<CharacterVisual>("Visual")?.FolhaDoCorpoDeTeste == f.Folha);
				if (_t < 1.5 || (vestidos < _figurantes.Count && _t < PrazoDoGrupo)) return;
				_desfile.Add((_gruposDoDesfile[_grupoDoDesfile], [.. _figurantes.Select(f => f.Folha).Distinct()], _figurantes.Count, vestidos,
							  FolhasPresas.EsperaDeTeste - _esperaAntesDoGrupo, _friasDoGrupo));
				_alheiosNoPalco += AlheiosNoGrupo(mundo, _figurantes.Count);
				// (2026-11-21, o pedido 240) a chegada deste grupo, com os figurantes ainda na tela -- ver `_chegadaPorQuadro`
				(int comRaios, int comNebulosa) = ComRecheio(mundo, _figurantes.Select(f => f.Id));
				_chegadas.Add((_quadroDoPosto, _quadroDaChegada, _quadros.Count, _chegaramJuntos,
				               TexturasDeLuzDaAura(mundo, _figurantes.Select(f => f.Id).Append(cli.LocalId)), comRaios, comNebulosa,
				               [.. _figurantes.Select(f => f.Id)], [.. _figurantes.Select(f => NosDoCorpo(mundo, f.Id))],
				               [.. _figurantes.Select(f => DistanciaDoCorpo(mundo, f.Id))], _grupoDoDesfile == GrupoSemFila));
				// (2026-11-23, o pedido 242) o botao da fila volta ao do jogo -- so a leva do meio do Frost o tinha mexido
				World.TetoDeNascimentosDeTeste = -1;
				// (2026-11-22, o pedido 241) os controles do recheio, no ultimo grupo -- DEPOIS da conta de cima, que e a do grupo como ele chegou
				if (_grupoDoDesfile == _gruposDoDesfile.Length - 1)
				{
					ControlarORecheio(mundo, 1);
					(_faseDoControle, _t) = (1, 0);
					return;
				}
				}
				srv.PalcoCorpos_Tirar(_figurantes.Select(f => f.Id));
				_figurantes = [];
				Marcar("o grupo do desfile SAI do mundo (`GameServer.PalcoCorpos_Tirar`)");
				_grupoDoDesfile++;
				_passoAvulso = 35;
				_t = 0;
				return;
			}

			// ---- (2026-11-23, o pedido 242) OS CONTROLES DA FILA DE NASCIMENTO, um passo por quadro, entre o desfile e o espaco ----
			case 50:
				if (_passoDaFila < 0 && _t < 1.0) return;
				if (!ControlarAFila(mundo)) return;
				_passoAvulso = 37;
				_t = 0;
				return;

			// ---- O ESPACO ----
			case 37:
				if (_t < 1.5) return;
				if (!IrProEspaco(srv, cli)) return;
				break;
			case 38:
				if (!_planetaVisto) { if (_t > 12) Desistir("um planeta foi desenhado em 12 s depois de o corpo ir pro espaco"); return; }
				// (2026-11-23, o pedido 242) a fila depois da troca de zona, um segundo antes da luz: longe dos dois quadros medidos do espaco
				if (!_filaConferidaNoEspaco && _vida - _planetaAos >= 1.0)
				{
					_filaConferidaNoEspaco = true;
					ConferirAFilaNoEspaco(mundo);
				}
				if (_filaConferidaNoEspaco && !_empateTirado && _vida - _planetaAos >= 1.5)
				{
					_empateTirado = true;
					TirarOsDoEmpate(mundo);
				}
				if (_vida - _planetaAos < 2.0) return;
				if (!AcenderALuzAvulsa(mundo, cli)) { Desistir("o corpo local existe pra receber a luz no espaco"); return; }
				_avulsosComLuz = true;
				Marcar("a LUZ acende em cima do corpo, no espaco");
				AnotarOAvulso(Avulso.Planeta, NaMemoria(Avulso.Planeta));
				break;
			case 39:
			{
				if (_t < 1.5) return;
				// (o planeta e procurado de novo, e nao guardado: o `World.DesenharPlanetas` refaz os discos a cada pacote de vizinhanca)
				if (PlanetaMaisPerto(mundo) is not { } planeta) { Desistir("ha um planeta desenhado pra estourar no gesto do espaco"); return; }
				bool antes = NaMemoria(Avulso.EstouroNoEspaco);
				_escuridaoNoEspaco = Iluminacao.Escuridao;
				_noiteNoEspaco = Iluminacao.ForcaDaNoite();
				planeta.AplicarAgonia(1.0, 0.0);
				AnotarOAvulso(Avulso.EstouroNoEspaco, antes);
				break;
			}

			// ---- (adendo 13) A CHAMA DIVINA, ainda no espaco: primeiro com a luz da bancada em cima (a do 38), depois sem ----
			// Pela `CargaVisual` (a porta da tecla C), e nao pela `Aura`: a carga nao tem luz propria, e o quadro sem luz e sem
			// luz mesmo -- a `Aura` acesa traria a `PointLight2D` dela, e as duas passadas usariam a mesma pipeline.
			case 40 or 42:
			{
				if (_t < 1.5) return;
				if (CargaDoCorpo(mundo, cli) is not { } carga) { Desistir("o corpo local tem o node da carga (`Carga`)"); return; }
				bool antes = NaMemoria(Avulso.ChamaDivina);
				carga.Folha(FolhaDeAura.DeusFrio);
				carga.Definir(true, false);
				AnotarOAvulso(Avulso.ChamaDivina, antes);
				break;
			}
			case 41 or 43:
				if (_t < 1.5) return;
				if (CargaDoCorpo(mundo, cli) is { } apagada)
				{
					apagada.Definir(false, false);
					apagada.Folha(FolhaDeAura.Base);
				}
				Marcar("a chama divina apaga");
				if (_passoAvulso == 41)
				{
					ApagarALuzAvulsa();
					_avulsosComLuz = false;
					Marcar("a luz da bancada apaga, pra a chama divina SEM luz");
				}
				break;

			default:
				if (_t >= 2.6) Fechar();
				return;
		}
		_passoAvulso++;
		_t = 0;
	}

	/// <summary>
	/// (2026-11-19, o pedido 238) ESTREIA UMA FORMA DIVINA pelo caminho por onde o pacote do servidor entra (`World.AoMudarForma` com
	/// `DegrauDeCena.Estreia`), passando pela base antes -- como o `Estrear` da rodada dos temas. A cena que nasce passa a ser
	/// seguida beat a beat (<see cref="AcompanharAEstreiaDivina"/>). Devolve falso se a forma nao existe ou a cena nao nasceu.
	/// </summary>
	private bool EstrearADivina(World mundo, GameClient cli, string id)
	{
		if (Catalogo.Def(id) is not { } def) return false;
		ushort b = Catalogo.Rede(Catalogo.IdBase);
		mundo.AoMudarForma(cli.LocalId, b, b, DegrauDeCena.Nenhuma);
		mundo.AoMudarForma(cli.LocalId, b, def.IdRede, DegrauDeCena.Estreia);
		Marcar($"a ESTREIA de `{id}` NASCE (`World.AoMudarForma` com `DegrauDeCena.Estreia`)");
		_cenaDivina = CenaDoCorpoLocal(mundo, cli);
		_beatsDaCenaDivina = 0;
		return _cenaDivina != null;
	}

	/// <summary>
	/// A ESTREIA DO GESTO FICA VIVA ATE OS QUADS DELA NASCEREM e <see cref="DepoisDoQuadDivino"/> segundos mais -- os quadros em que
	/// eles sao desenhados --, e ai e cortada pela porta da rodada dos temas (<see cref="CortarACena"/>: a cena sai, o tema dela sai
	/// do ar e o corpo volta a base). Devolve verdadeiro quando a rodada pode seguir; passado o prazo, desiste.
	/// </summary>
	private bool OsQuadsDaEstreiaNasceram(bool vistos, double prazo, string oque)
	{
		if (!vistos)
		{
			if (_t > prazo) Desistir(oque);
			return false;
		}
		if (_vida - _ultimoQuadDivinoAos < DepoisDoQuadDivino) return false;
		if (AudioDirector.Instance is { } audio) CortarACena(audio);
		_cenaDivina = null;
		Marcar("a estreia divina do gesto e CORTADA");
		return true;
	}

	/// <summary>
	/// UM BEAT DA ESTREIA DIVINA DO GESTO DISPAROU NESTE QUADRO (quem chama e o <see cref="NoFimDoQuadroDosAvulsos"/>): o que acende um
	/// dos quatro quads e o quadro do primeiro uso do shader dele -- sem ensaio, a leitura do arquivo, o primeiro material e a
	/// pipeline caem todos aqui. So o primeiro de cada um nesta rodada: o cone do Ultra Ego usa o shader da coluna, ja visto.
	/// </summary>
	private void AcompanharAEstreiaDivina(Transformacao cena)
	{
		if (!IsInstanceValid(cena) || cena.IsQueuedForDeletion() || !cena.Rodando) { _cenaDivina = null; return; }

		int n = cena.BeatsDeTeste;
		Beat[] beats = cena.CenaDeTeste.Beats;
		for (int i = _beatsDaCenaDivina; i < n && i < beats.Length; i++)
		{
			if (beats[i].Faz.HasFlag(Efeito.ColunaDeLuz) && !_colunaVista) { _colunaVista = true; AnotarOQuadDivino(Avulso.Coluna); }
			if (beats[i].Faz.HasFlag(Efeito.SombraNoBranco) && !_brancoVisto) { _brancoVisto = true; AnotarOQuadDivino(Avulso.Branco); }
			if (beats[i].Faz.HasFlag(Efeito.Galaxia) && !_galaxiaVista) { _galaxiaVista = true; AnotarOQuadDivino(Avulso.Galaxia); }
			if (beats[i].Faz.HasFlag(Efeito.FogoEmVolta) && !_fogoVisto) { _fogoVisto = true; AnotarOQuadDivino(Avulso.Fogo); }
		}
		_beatsDaCenaDivina = n;
	}

	/// <summary>O quad de uma estreia divina nasceu neste quadro: "na memoria antes" e o fato de partida do shader dele, o de antes do primeiro gesto.</summary>
	private void AnotarOQuadDivino(Avulso qual)
	{
		_ultimoQuadDivinoAos = _vida;
		AnotarOAvulso(qual, _avulsoNaMemoria.GetValueOrDefault(ShaderDoAvulso(qual)));
	}

	/// <summary>Os arquivos das folhas de bicho, na ordem da lista do jogo (`Animais.Folhas`).</summary>
	private static IEnumerable<string> FolhasDeBicho() =>
		Enumerable.Range(0, Jandirus.Core.Npc.Animais.Folhas.Length).Select(Jandirus.Core.Npc.Animais.CaminhoDaFolha);

	/// <summary>
	/// A PERNA DA FILA: o aquecimento segura estes arquivos (`Aquecimento.SeguraDeTeste`) -- a fila do lobby os pediu, e eles ficam
	/// na memoria ate o fim do processo.
	/// </summary>
	private void AFilaDoLobbySegura(string oque, IEnumerable<string> caminhos, string eDai)
	{
		string[] todos = [.. caminhos];
		string[] soltos = [.. todos.Where(c => !Aquecimento.SeguraDeTeste(c))];
		Conferir(soltos.Length == 0,
				 $"o aquecimento SEGURA {oque}: a fila do lobby os pediu, e {eDai} "
			   + (soltos.Length == 0 ? $"({todos.Length} de {todos.Length} na fila)"
				   : $"({soltos.Length} de {todos.Length} FORA da fila: {string.Join(", ", soltos.Select(c => c.GetFile()))})"));
	}

	/// <summary>
	/// Quantos corpos ALHEIOS entraram na tela do cliente desde que o grupo em curso foi posto: os remotos que ela tem agora
	/// (`World.CorposRemotosDeTeste`), menos os que tinha antes do grupo e os `doGrupo` dele. Por DIFERENCA: a tela guarda um corpo
	/// parado que nao e do palco (medido na rodada `ka3`: um a mais em cada grupo, nas duas corridas), e corpo parado nao se veste.
	/// </summary>
	private int AlheiosNoGrupo(World mundo, int doGrupo) => Math.Max(0, mundo.CorposRemotosDeTeste - _remotosAntesDoGrupo - doGrupo);

	/// <summary>(2026-11-21, o pedido 240) Quantas texturas DISTINTAS as luzes de aura destes corpos usam. O corpo sem aura na tela conta como uma a mais (a "0"): nao passa calado.</summary>
	private static int TexturasDeLuzDaAura(World mundo, IEnumerable<int> ids) =>
		ids.Select(id => mundo.CorpoDeTeste(id)?.GetNodeOrNull<Aura>("Aura")?.TexturaDaLuzDeTeste ?? 0UL).Distinct().Count();

	/// <summary>
	/// (2026-11-22, o pedido 241) Quantos destes corpos estao com o recheio dos raios montado, e quantos com o da nebulosa. Le so a porta que
	/// NAO monta (`MontadoDeTeste`); o corpo que nao esta na tela, ou que nao tem o node, conta como montado: nao passa calado.
	/// </summary>
	private static (int Raios, int Nebulosa) ComRecheio(World mundo, IEnumerable<int> ids)
	{
		int raios = 0, nebulosa = 0;
		foreach (int id in ids)
		{
			if (mundo.CorpoDeTeste(id)?.GetNodeOrNull<RaiosDaForma>("Raios") is not { MontadoDeTeste: false }) raios++;
			if (mundo.CorpoDeTeste(id)?.GetNodeOrNull<NebulosaDaForma>("Nebulosa") is not { MontadoDeTeste: false }) nebulosa++;
		}
		return (raios, nebulosa);
	}

	/// <summary>
	/// (2026-11-23, o pedido 241) Quantos nodes o corpo `id` tem, ele e tudo debaixo dele (os internos do motor tambem). O corpo que nao esta
	/// na tela conta como 999: nao passa calado.
	/// </summary>
	private static int NosDoCorpo(World mundo, int id) => mundo.CorpoDeTeste(id) is { } corpo ? NosDe(corpo) : 999;

	private static int NosDe(Node no)
	{
		int n = 1;
		foreach (Node f in no.GetChildren(true)) n += NosDe(f);
		return n;
	}

	/// <summary>
	/// (2026-11-22, o pedido 241) OS CONTROLES DO RECHEIO, em cinco figurantes do ultimo grupo do desfile, que nunca acenderam nada -- cada
	/// controle num figurante proprio, pra a falha de um nao esconder a do outro. Cada um e uma regua (<see cref="_controlesDoRecheio"/>),
	/// e a excecao de dentro dele vira regua vermelha em vez de um robo parado. Os cinco sao escolhidos na fase 1 e achados pelo id nas
	/// outras duas (<see cref="_corposDoControle"/>). Em TRES QUADROS:
	///   fase 1 (o fecho do grupo): APAGAR quem nunca acendeu nao monta nada -- e o `Definir` que o corpo recebe quando chega numa forma
	///     sem raio e sem nuvem; as cinco portas que a bancada de dois processos (`--dois`) le em TODO corpo respondem SEM montar; e o
	///     processo SEGURA um material de particula dos raios (o coletor passou a mando da bancada antes de o grupo ser posto);
	///   fase 2 (0,4 s depois, sozinho no quadro dele): o PRIMEIRO RAIO monta o recheio e solta a rajada -- o quadro fica anotado;
	///   fase 3 (0,6 s depois), NESTA ORDEM: acender os raios DUAS vezes monta UMA vez; o material preso tem a MESMA configuracao do de
	///     quem acendeu, nas duas intensidades; acender a nuvem monta e liga, e acende-la DUAS vezes monta UMA vez; as cinco portas
	///     respondem o mesmo que o recheio recem-montado responde, e ele nasce com a geometria de nascimento; e o `RetratoDeCorpo` -- o
	///     comparador da `--dois` -- nao enxerga o recheio apagado, enxerga o aceso, e nao deixa passar calado o que pisca. (A nuvem
	///     acende ANTES das portas de proposito: a chamada que esquenta a porta da nebulosa precisa de um recheio ja montado.)
	/// Numa rodada de injecao sem o ensaio do lobby (`--semensaio`, `--semaquecimento`) os dois controles do material preso viram nota:
	/// ali quem o prende nao e o ensaio.
	/// </summary>
	private void ControlarORecheio(World mundo, int fase)
	{
		// (2026-11-23) OS CINCO SAO ESCOLHIDOS NA FASE 1 E FICAM: nas outras duas cada um e achado pelo id. Refazer a lista em cada fase
		// deixaria um figurante que saiu da tela ser trocado pelo seguinte, e os controles da fase 3 leriam um corpo que nao passou pelas
		// outras duas.
		if (fase == 1) _corposDoControle = [.. _figurantes.Select(f => f.Id).Where(id => mundo.CorpoDeTeste(id) != null).Take(5)];
		Node2D?[] achados = [.. _corposDoControle.Select(mundo.CorpoDeTeste)];
		RaiosDaForma?[] raios = [.. achados.Select(c => c?.GetNodeOrNull<RaiosDaForma>("Raios"))];
		NebulosaDaForma?[] nuvens = [.. achados.Select(c => c?.GetNodeOrNull<NebulosaDaForma>("Nebulosa"))];
		if (achados.Length < 5 || raios.Any(r => r == null) || nuvens.Any(n => n == null))
		{
			int[] sumidos = [.. _corposDoControle.Where((_, i) => raios[i] == null || nuvens[i] == null)];
			_controlesDoRecheio.Add((false, $"(montagem) os cinco figurantes dos controles do recheio estao na tela na fase {fase}, cada um com o node dos raios e o da nebulosa "
			                              + $"({achados.Length} escolhido(s) no ultimo grupo do desfile; sem corpo ou sem node: {(sumidos.Length > 0 ? "id " + string.Join(", id ", sumidos) : "nenhum")})"));
			return;
		}
		Node2D[] corpos = [.. achados.Select(c => c!)];
		RaiosDaForma r0 = raios[0]!, r1 = raios[1]!, r2 = raios[2]!, r4 = raios[4]!;
		NebulosaDaForma n0 = nuvens[0]!, n1 = nuvens[1]!, n3 = nuvens[3]!, n4 = nuvens[4]!;
		double us = 1e6 / System.Diagnostics.Stopwatch.Frequency;

		void Controle(string frase, Func<(bool Ok, string Medida)> medir)
		{
			try
			{
				(bool ok, string medida) = medir();
				_controlesDoRecheio.Add((ok, $"{frase} ({medida})"));
			}
			catch (Exception x) { _controlesDoRecheio.Add((false, $"{frase} (ESTOUROU: {x.GetType().Name})")); }
		}
		(bool Emitindo, Color Cor, float Forca, float Lado, Vector2 Centro) Ler() =>
			(r1.EmitindoDeTeste, r1.CorDeTeste, n1.ForcaDeTeste, n1.LadoDeTeste, n1.PosicaoDoQuadDeTeste);
		string Dizer((bool Emitindo, Color Cor, float Forca, float Lado, Vector2 Centro) l) =>
			$"emitindo {l.Emitindo}, cor {l.Cor.ToHtml()}, forca {l.Forca:0.###}, lado {l.Lado:0.#}, centro do quad {l.Centro}";

		if (fase == 1)
		{
			Controle("(conserto 241) APAGAR os raios de quem nunca acendeu nao monta o recheio", () =>
			{
				bool antes = r0.MontadoDeTeste;
				r0.Definir(false, Colors.White, 0);
				return (!antes && !r0.MontadoDeTeste, $"montado antes {antes}, depois {r0.MontadoDeTeste}");
			});
			Controle("(conserto 241) APAGAR a nebulosa de quem nunca acendeu nao monta o recheio", () =>
			{
				bool antes = n0.MontadoDeTeste;
				n0.Definir(null);
				return (!antes && !n0.MontadoDeTeste, $"montado antes {antes}, depois {n0.MontadoDeTeste}");
			});
			Controle("(guarda das portas) as cinco portas que a bancada de dois processos le em todo corpo NAO montam o recheio", () =>
			{
				bool antes = r1.MontadoDeTeste || n1.MontadoDeTeste;
				_portasSemRecheio = Ler();
				return (!antes && !r1.MontadoDeTeste && !n1.MontadoDeTeste,
				        $"montado antes de ler {antes}; lidas uma vez: raios montados {r1.MontadoDeTeste}, nebulosa montada {n1.MontadoDeTeste}");
			});
			if (_semEnsaio != null)
				_notasDoRecheio.Add($"o processo segura um material de particula dos raios: {RaiosDaForma.FisicaPresaDeTeste} (nesta rodada o aquecimento nao e o do jogo: quem o prenderia e o ensaio do lobby)");
			else
				Controle("(conserto 241) o processo SEGURA um material de particula dos raios desde o ensaio do lobby, e o coletor nao o leva", () =>
					(RaiosDaForma.FisicaPresaDeTeste, $"preso {RaiosDaForma.FisicaPresaDeTeste}, com o coletor passado antes de o grupo ser posto e nenhum raio aceso nesta corrida"));
			Marcar("os controles do recheio dos raios e da nebulosa, fase 1 (apagar, as portas, o material preso)");
			return;
		}

		if (fase == 2)
		{
			Controle("(conserto 241) o PRIMEIRO RAIO de um figurante monta o recheio e solta a primeira rajada", () =>
			{
				bool antes = r2.MontadoDeTeste;
				_quadroDoPrimeiroRaio = _quadros.Count;
				r2.Definir(true, Colors.White, 2);
				GpuParticles2D? fogo = r2.GetNodeOrNull<GpuParticles2D>("Fogo");
				return (!antes && r2.MontadoDeTeste && r2.RajadasDeTeste == 1 && fogo is { Visible: true },
				        $"montado antes {antes}, depois {r2.MontadoDeTeste}; {r2.RajadasDeTeste} rajada(s); `Raios/Fogo` {(fogo is null ? "nao existe" : $"visivel {fogo.Visible}")}");
			});
			Marcar("os controles do recheio, fase 2: o PRIMEIRO RAIO de um figurante, sozinho no quadro");
			return;
		}

		Controle("(conserto 241) acender os raios DUAS vezes monta o recheio UMA vez", () =>
		{
			r2.Definir(true, Colors.White, 2);
			// (so os emissores: cada rajada pendura no node o tocador do estalo dela, e ele nao e recheio)
			int filhos = r2.GetChildren().OfType<GpuParticles2D>().Count();
			int rajadas = r2.RajadasDeTeste;
			r2.Definir(false, Colors.White, 0);
			return (filhos == 1 && rajadas >= 2, $"{filhos} emissor(es) no node dos raios depois do segundo `Definir` aceso; {rajadas} rajada(s)");
		});
		// (2026-11-23) O PRESO SO SEGURA O SHADER DE QUEM TEM A MESMA CONFIGURACAO: e ela que escolhe o shader de particula que o motor gera.
		// A porta compara o material de um figurante que acabou de acender com o preso, propriedade por propriedade.
		// NAS DUAS INTENSIDADES: o ensaio do lobby acende na 2, e uma flag ou uma curva posta so na 1 (a do Super Saiyajin 2) passaria calada.
		(string NaUm, string NaDois) DifereDoPreso()
		{
			r2.Definir(true, Colors.White, 1);
			string naUm = r2.DiferencaDaFisicaPresaDeTeste;
			r2.Definir(true, Colors.White, 2);
			string naDois = r2.DiferencaDaFisicaPresaDeTeste;
			r2.Definir(false, Colors.White, 0);
			return (naUm, naDois);
		}
		string DizerODoPreso((string NaUm, string NaDois) d) =>
			d.NaUm.Length == 0 && d.NaDois.Length == 0
				? "nenhuma propriedade diferente nas duas, fora o `scale_max` que o `Definir` reescreve"
				: $"o que a porta respondeu na intensidade 1: {(d.NaUm.Length == 0 ? "nada diferente" : d.NaUm)}; na 2: {(d.NaDois.Length == 0 ? "nada diferente" : d.NaDois)}";
		if (_semEnsaio != null)
		{
			string achado;
			try { achado = DizerODoPreso(DifereDoPreso()); }
			catch (Exception x) { achado = "ESTOUROU: " + x.GetType().Name; }
			_notasDoRecheio.Add($"o material preso e o de um figurante que acendeu: {achado} (nesta rodada o aquecimento nao e o do jogo)");
		}
		else
			Controle("(conserto 241) ...e o material preso tem a MESMA configuracao do de um figurante que acendeu, nas duas intensidades: e ela que escolhe o shader de particula, e o preso mantem vivo o dos corpos", () =>
			{
				(string naUm, string naDois) = DifereDoPreso();
				return (naUm.Length == 0 && naDois.Length == 0, DizerODoPreso((naUm, naDois)));
			});
		Controle("(conserto 241) ACENDER a nebulosa de um figurante monta o recheio e liga a nuvem", () =>
		{
			bool antes = n3.MontadoDeTeste;
			n3.Definir(Catalogo.PaletaDaNebulosa(Catalogo.Def(FormaDaNebulosa)));
			Sprite2D? quad = n3.GetNodeOrNull<Sprite2D>("Quad");
			return (!antes && n3.MontadoDeTeste && n3.ForcaDeTeste == 1f && quad is { Visible: true },
			        $"montado antes {antes}, depois {n3.MontadoDeTeste}; forca {n3.ForcaDeTeste:0.###}; `Nebulosa/Quad` {(quad is null ? "nao existe" : $"visivel {quad.Visible}")}");
		});
		Controle("(conserto 241) acender a nebulosa DUAS vezes monta o recheio UMA vez", () =>
		{
			n3.Definir(Catalogo.PaletaDaNebulosa(Catalogo.Def(FormaDaNebulosa)));
			int filhos = n3.GetChildren().OfType<Sprite2D>().Count();
			n3.Definir(null);
			return (filhos == 1 && n3.ForcaDeTeste == 0f, $"{filhos} quad(s) no node da nebulosa depois do segundo `Definir` aceso; apagada, forca {n3.ForcaDeTeste:0.###}");
		});
		Controle("(guarda das portas) ...e respondem o mesmo que o recheio recem-montado responde", () =>
		{
			var sem = _portasSemRecheio;
			// (2026-11-23) as duas portas que montam sao chamadas UMA VEZ ANTES, em corpos de recheio ja montado: o cronometro de baixo mede a
			// montagem, e nao a primeira chamada da porta no processo
			_ = r2.GrossuraBaseDeTeste;
			_ = n3.CamadaDeTeste;
			long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
			_ = r1.GrossuraBaseDeTeste;   // (uma porta que MONTA o recheio dos raios)
			long t1 = System.Diagnostics.Stopwatch.GetTimestamp();
			_ = n1.CamadaDeTeste;         // (e uma que monta o da nebulosa)
			long t2 = System.Diagnostics.Stopwatch.GetTimestamp();
			_montagensDoRecheio.Add($"{(t1 - t0) * us:0} us o dos raios e {(t2 - t1) * us:0} o da nebulosa");
			var com = Ler();
			List<string> divergem = [];
			if (sem.Emitindo != com.Emitindo) divergem.Add("emitindo");
			if (sem.Cor != com.Cor) divergem.Add("cor");
			if (sem.Forca != com.Forca) divergem.Add("forca");
			if (sem.Lado != com.Lado) divergem.Add("lado");
			if (sem.Centro.DistanceTo(com.Centro) >= 0.01f) divergem.Add("centro");
			return (r1.MontadoDeTeste && n1.MontadoDeTeste && divergem.Count == 0,
			        $"divergem: {(divergem.Count == 0 ? "nada" : string.Join(", ", divergem))}; sem recheio: {Dizer(sem)}; com ele: {Dizer(com)}");
		});
		Controle("(guarda das portas) ...e o recheio que uma porta monta nasce com a geometria de NASCIMENTO: o retangulo do fallback, e nao a silhueta do boneco", () =>
		{
			float cheio = n1.PreenchimentoDeTeste;
			return (n1.MontadoDeTeste && Mathf.Abs(cheio - 1f) < 0.001f, $"a mascara enche {cheio:0.000} da propria caixa; o retangulo enche 1,000");
		});
		Controle("(conserto 241) o retrato do corpo (`RetratoDeCorpo`, o comparador da bancada de dois processos) NAO ENXERGA o recheio apagado: o mesmo corpo da o mesmo retrato antes e depois de montado", () =>
		{
			var antes = new RetratoDeCorpo();
			antes.Amostrar(corpos[4]);
			long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
			_ = r4.GrossuraBaseDeTeste;
			long t1 = System.Diagnostics.Stopwatch.GetTimestamp();
			_ = n4.CamadaDeTeste;
			long t2 = System.Diagnostics.Stopwatch.GetTimestamp();
			_montagensDoRecheio.Add($"{(t1 - t0) * us:0} us o dos raios e {(t2 - t1) * us:0} o da nebulosa");
			var depois = new RetratoDeCorpo();
			depois.Amostrar(corpos[4]);
			List<string> fora = RetratoDeCorpo.Comparar(antes, depois, Array.Empty<string>());
			return (r4.MontadoDeTeste && n4.MontadoDeTeste && antes.Campos > 100 && fora.Count == 0,
			        $"os dois recheios montados e apagados; {antes.Campos} campo(s) antes e {depois.Campos} depois; {fora.Count} diferenca(s)"
			        + (fora.Count > 0 ? ": " + string.Join(" | ", fora.Take(3)) : ""));
		});
		// (2026-11-23) ...E O OUTRO LADO DA MESMA REGRA: o que o retrato deixa de fora e o filho INVISIVEL dos dois efeitos, e so ele
		Controle("(conserto 241) ...e ENXERGA o recheio ACESO: o `Raios/Fogo` e o `Nebulosa/Quad` de quem esta com o efeito ligado entram no retrato", () =>
		{
			r2.Definir(true, Colors.White, 2);
			n3.Definir(Catalogo.PaletaDaNebulosa(Catalogo.Def(FormaDaNebulosa)));
			var comRaio = new RetratoDeCorpo();
			comRaio.Amostrar(corpos[2]);
			var comNuvem = new RetratoDeCorpo();
			comNuvem.Amostrar(corpos[3]);
			r2.Definir(false, Colors.White, 0);
			n3.Definir(null);
			bool fogo = comRaio.Chaves.Contains("Raios/Fogo (existe)"), quad = comNuvem.Chaves.Contains("Nebulosa/Quad (existe)");
			return (fogo && quad, $"`Raios/Fogo` no retrato de quem esta com o raio aceso: {fogo}; `Nebulosa/Quad` no de quem esta com a nuvem acesa: {quad}");
		});
		// (2026-11-23) ...E QUEM PISCA NAO PASSA CALADO: com o filho invisivel de fora, o retrato so guardaria as amostras em que o efeito
		// desenha, e o corpo alheio que apagasse numa parte da janela sairia igual ao do dono, aceso o tempo todo. Por isso a visibilidade do
		// recheio entra em TODA amostra, como numero. (So a nuvem: os raios apagados continuam visiveis por 0,9 s, e nao piscam num quadro.)
		Controle("(conserto 241) ...e quem PISCA nao passa calado: o retrato de um corpo com a nuvem acesa em metade das amostras difere do de um com ela acesa em todas", () =>
		{
			n3.Definir(Catalogo.PaletaDaNebulosa(Catalogo.Def(FormaDaNebulosa)));
			var aceso = new RetratoDeCorpo();
			aceso.Amostrar(corpos[3]);
			aceso.Amostrar(corpos[3]);
			var piscando = new RetratoDeCorpo();
			piscando.Amostrar(corpos[3]);
			n3.Definir(null);
			piscando.Amostrar(corpos[3]);
			List<string> fora = RetratoDeCorpo.Comparar(aceso, piscando, Array.Empty<string>());
			bool soAVisibilidade = fora.Count == 1 && fora[0].StartsWith("Nebulosa (recheio desenha)", StringComparison.Ordinal);
			return (soAVisibilidade, $"{fora.Count} diferenca(s), e a esperada e uma so, a da visibilidade do recheio" + (fora.Count > 0 ? ": " + string.Join(" | ", fora.Take(3)) : ""));
		});
		Marcar("os controles do recheio, fase 3 (duas vezes, o material preso, a nuvem, as portas, o retrato)");
	}

	// =====================================================================
	// (2026-11-23, o pedido 242) OS CONTROLES DA FILA DE NASCIMENTO
	// =====================================================================
	/// <summary>Um FANTASMA: o estado de um corpo parado num ponto, como o retrato do servidor o traria.</summary>
	private static Jandirus.Net.EntityState Fantasma(int id, Vector2 onde) => new()
	{
		Id = id,
		Pos = new Vec2(onde.X, onde.Y),
		Facing = (byte)Facing.South,
		Pose = Jandirus.Net.Protocol.Pose.Normal,
	};

	/// <summary>Os ids de FANTASMA que as linhas `campo de visao` do quadro `q` nomeiam, na ordem em que nasceram. So os fantasmas: um corpo do servidor que nasca no meio dos controles nao entra na conta deles.</summary>
	private int[] FantasmasNo(int q) => [.. IdsDitosNo(q).Where(id => id >= IdDoFantasma && id < IdDoFantasma + 100)];

	/// <summary>
	/// (2026-11-23, o pedido 242) OS CONTROLES DA FILA DE NASCIMENTO (`World.FilaDeNascimento.cs`), com FANTASMAS: corpos que so existem no
	/// retrato que a bancada fabrica (`World.AoReceberSnapshot`, a chamada do pacote), em ids que o servidor nao usa. O servidor nunca fala
	/// deles: cada um fica onde o retrato da bancada o pos, ate a bancada o tirar (`World.AoSair`, a chamada do `PeerLeft`). Depois do
	/// desfile, com a zona sem povo; UM PASSO POR QUADRO, e devolve verdadeiro no ultimo. Cada familia de fantasmas SAI INTEIRA no fim do
	/// passo que a fecha (quem ainda esperava a vez sai da fila): a seguinte comeca com a fila vazia, com defeito no jogo ou sem.
	///   passo 0: DEZENOVE fantasmas num retrato so, enfileirados a leste do corpo, o de MENOR id mais LONGE -- nascem na chamada os quatro
	///            mais perto, e quinze esperam;
	///   passo 1: um vigesimo chega SOZINHO num retrato, o mais longe de todos, com a fila andando: entra na fila;
	///   passos 2 a 4: (tres quadros sem retrato nenhum da bancada: e o `_Process` do mundo que da a vez)
	///   passo 5: os vinte nasceram e a fila esta vazia. Saem todos;
	///   passo 6: a fila PARADA pelo botao da bancada. Tres chegam num retrato e ninguem nasce; um deles SAI (`AoSair`); outro MUDA de lugar
	///            num retrato novo, de longe pra perto; chegam mais tres, um por retrato;
	///   passo 7: (repetido ate o relogio do servidor andar: um retrato de verdade chegar) o botao volta ao do jogo, e a fila anda;
	///   passos 8 e 9: (dois quadros pra fila andar)
	///   passo 10: quem saiu nao nasceu, os outros cinco sim; o que mudou de lugar nasceu no lugar NOVO; e a amostra do nascimento leva a
	///            hora do retrato que trouxe o estado, e nao a do quadro em que o corpo nasceu. Saem todos;
	///   passo 11: SEM FILA -- quatro num retrato so nascem na chamada; mais dois, cada um no seu retrato, tambem; e um retrato que MISTURA
	///            o meu corpo, os seis que ja tem boneco e quatro novos faz nascer os quatro na chamada: quem ja tem boneco e o meu corpo
	///            nao entram na conta do retrato. Dez corpos no mesmo quadro, como sempre foi. Saem todos;
	///   passo 12: A CONTA DO QUADRO E UMA SO -- tres num retrato nascem na chamada e, no mesmo quadro, de um retrato de seis nasce UM so;
	///   passos 13 e 14: (dois quadros pra fila andar)
	///   passo 15: os nove nasceram. Saem todos, e chegam os cinco que vao sair nos dois passos seguintes (um retrato de quatro e um de um);
	///   passo 16: A VAGA DE QUEM SAI, sem fila -- tres dos cinco saem, e um retrato de SETE nasce inteiro na chamada (quatro e tres vagas);
	///   passo 17: ...e com fila -- os outros dois saem, e de um retrato de NOVE nascem na chamada os SEIS mais perto (quatro e duas vagas);
	///   passo 18: (um quadro pra fila andar)
	///   passo 19: saem todos; a fila PARADA de novo e tres esperando, um deles com a forma ja contada pelo servidor (o pacote de forma
	///            chega antes do boneco): e com eles la que o corpo vai pro espaco -- ver o `IrProEspaco`, o gancho do fim do quadro e o
	///            <see cref="ConferirAFilaNoEspaco"/>, que fecha tambem o EMPATE.
	/// Cada controle fechado na hora e uma regua (<see cref="_controlesDaFila"/>), e a excecao dentro de um passo vira regua vermelha em vez
	/// de um robo parado. O que e POR QUADRO (quantos nasceram em cada um) e a ORDEM saem no relatorio
	/// (<see cref="RelatarOsControlesDaFila"/>), das linhas de log que o gancho do fim do quadro guardou: assim nao dependem de quem roda
	/// primeiro no quadro, a bancada ou o mundo.
	/// </summary>
	private bool ControlarAFila(World mundo)
	{
		_passoDaFila++;
		if (mundo.PosicaoLocal is not { } eu || GameClient.Instance is not { } cli)
		{
			_controlesDaFila.Add((false, "(fila) o corpo local existe pra servir de centro dos controles da fila"));
			return true;
		}
		void Controle(bool ok, string frase) => _controlesDaFila.Add((ok, frase));
		bool Tem(int id) => mundo.CorpoDeTeste(id) != null;
		void Retrato(IEnumerable<Jandirus.Net.EntityState> estados) => mundo.AoReceberSnapshot([.. estados]);
		Vector2 Leste(float px, float sul = 0f) => eu + new Vector2(px, sul);
		int EsperamDe(int primeiro, int quantos) => Enumerable.Range(primeiro, quantos).Count(mundo.EsperaAVezDeTeste);
		void Saem(int primeiro, int quantos) { for (int k = 0; k < quantos; k++) mundo.AoSair(primeiro + k); }
		int x = IdDaFilaParada, y = IdDaFilaParada + 1, z = IdDaFilaParada + 2, w = IdDaFilaParada + 3, q1 = IdDaFilaParada + 4, q2 = IdDaFilaParada + 5;
		int p = IdDoRetratoPequeno, c = IdDaConta, sai = IdDoQueSai;
		try
		{
			switch (_passoDaFila)
			{
				case 0:
				{
					_quadroDoRetratoGrande = _quadros.Count;
					Retrato(Enumerable.Range(0, 19).Select(k => Fantasma(IdDoFantasma + k, Leste((19 - k) * 24f))));
					int[] nasceram = [.. Enumerable.Range(0, 19).Where(k => Tem(IdDoFantasma + k))];
					Controle(nasceram.SequenceEqual([15, 16, 17, 18]) && EsperamDe(IdDoFantasma, 19) == 15,
					         $"(fila) o retrato que traz MAIS de {PorQuadroNaFila} corpos sem boneco faz nascer na chamada so os {PorQuadroNaFila} MAIS PERTO, e os outros esperam a vez "
					       + $"(dezenove fantasmas a leste do corpo, o de menor numero mais longe: nasceram os de numero {string.Join(", ", nasceram)}; "
					       + $"{EsperamDe(IdDoFantasma, 19)} esperam)");
					Marcar("os controles da fila, passo 0: dezenove fantasmas num retrato so");
					break;
				}
				case 1:
				{
					int sozinho = IdDoFantasma + 19;
					Retrato([Fantasma(sozinho, Leste(480f))]);
					Controle(mundo.EsperaAVezDeTeste(sozinho) && !Tem(sozinho),
					         "(fila) o corpo que chega SOZINHO num retrato com a fila andando entra na fila, e nao nasce na frente de quem esta mais perto "
					       + $"(o vigesimo fantasma, o mais longe de todos: espera a vez? {mundo.EsperaAVezDeTeste(sozinho)}; nasceu? {Tem(sozinho)})");
					break;
				}
				case 5:
				{
					int vivos = Enumerable.Range(0, 20).Count(k => Tem(IdDoFantasma + k));
					Controle(vivos == 20 && EsperamDe(IdDoFantasma, 20) == 0,
					         $"(fila) cinco quadros depois do retrato os vinte nasceram e a fila esta vazia ({vivos} de 20 com boneco; {EsperamDe(IdDoFantasma, 20)} esperam)");
					Saem(IdDoFantasma, 20);
					break;
				}
				case 6:
				{
					_quadroDaFilaParada = _quadros.Count;
					// (a hora que o `AoReceberSnapshot` carimba nos estados deste quadro: nenhum pacote chega entre as chamadas de baixo)
					_horaDaFilaParada = cli.ServidorMsDoSnapshot;
					World.TetoDeNascimentosDeTeste = 0;
					Retrato([Fantasma(x, Leste(60f, 60f)), Fantasma(y, Leste(400f)), Fantasma(z, Leste(80f))]);
					Controle(!Tem(x) && !Tem(y) && !Tem(z) && EsperamDe(IdDaFilaParada, 6) == 3,
					         $"(fila) com o botao da bancada em zero a fila fica PARADA: tres chegam num retrato e ninguem nasce ({EsperamDe(IdDaFilaParada, 6)} esperam, de 3)");
					mundo.AoSair(x);
					Retrato([Fantasma(y, Leste(40f))]);
					Retrato([Fantasma(w, Leste(120f))]);
					Retrato([Fantasma(q1, Leste(160f))]);
					Retrato([Fantasma(q2, Leste(200f))]);
					Controle(!mundo.EsperaAVezDeTeste(x) && EsperamDe(IdDaFilaParada, 6) == 5,
					         $"(fila) quem SAI antes de nascer sai da fila (o que saiu ainda espera? {mundo.EsperaAVezDeTeste(x)}; {EsperamDe(IdDaFilaParada, 6)} esperam, de 5)");
					Marcar("os controles da fila, passo 6: a fila parada, quem sai e quem muda de lugar");
					break;
				}
				case 7:
				{
					// A FILA SO E SOLTA DEPOIS DE O RELOGIO DO SERVIDOR ANDAR (um retrato de verdade chegar): assim a hora do quadro em que os
					// corpos nascem ja nao e a do retrato que os trouxe, e o passo 10 pode dizer qual das duas a amostra do nascimento leva
					if (cli.ServidorMsDoSnapshot == _horaDaFilaParada && ++_esperaDoRelogio < 240)
					{
						_passoDaFila--;
						return false;
					}
					_quadroDaFilaSolta = _quadros.Count;
					World.TetoDeNascimentosDeTeste = -1;
					Marcar("os controles da fila, passo 7: a fila solta");
					break;
				}
				case 10:
				{
					float doLugarNovo = mundo.CorpoDeTeste(y)?.GlobalPosition.DistanceTo(Leste(40f)) ?? -1f;
					int vivos = new[] { y, z, w, q1, q2 }.Count(Tem);
					Controle(!Tem(x) && !mundo.EsperaAVezDeTeste(x) && vivos == 5 && EsperamDe(IdDaFilaParada, 6) == 0,
					         $"(fila) QUEM SAI ANTES DE NASCER NAO NASCE, e os outros cinco nascem ({vivos} de 5 com boneco; o que saiu tem boneco? {Tem(x)}; "
					       + $"{EsperamDe(IdDaFilaParada, 6)} esperam)");
					Controle(doLugarNovo >= 0f && doLugarNovo < 1f,
					         "(fila) o corpo nasce onde o retrato o mostrou POR ULTIMO, e nao onde estava quando entrou na fila "
					       + $"(o que mudou de lugar esperando nasceu a {doLugarNovo:0.0} px do lugar novo, que fica a 360 px do velho)");
					// (o fantasma chega com idade zero: a hora da amostra e a do retrato, inteira)
					double horaDaAmostra = (mundo.CorpoDeTeste(y) as RemotePlayer)?.HoraDaUltimaAmostraDeTeste ?? double.NaN;
					long horaDeAgora = cli.ServidorMsDoSnapshot;
					Controle(horaDaAmostra == _horaDaFilaParada && horaDeAgora != _horaDaFilaParada,
					         "(fila) a amostra com que o corpo nasce leva a HORA DO RETRATO que trouxe o estado, e nao a do quadro em que ele nasceu "
					       + $"(a amostra: {horaDaAmostra:0} ms; o retrato que o trouxe: {_horaDaFilaParada} ms; o relogio do servidor agora: {horaDeAgora} ms)");
					Saem(IdDaFilaParada, 6);
					break;
				}
				case 11:
				{
					_quadroDoRetratoPequeno = _quadros.Count;
					bool filaVazia = mundo.NaFilaDeNascimentoDeTeste == 0;
					Retrato(Enumerable.Range(0, 4).Select(k => Fantasma(p + k, Leste((4 - k) * 40f, -60f))));
					bool osQuatro = Enumerable.Range(0, 4).All(k => Tem(p + k));
					Retrato([Fantasma(p + 4, Leste(200f, -60f))]);
					Retrato([Fantasma(p + 5, Leste(240f, -60f))]);
					bool osDois = Tem(p + 4) && Tem(p + 5);
					Controle(filaVazia && osQuatro && EsperamDe(p, 10) == 0,
					         $"(fila) o retrato que traz ATE {PorQuadroNaFila} corpos sem boneco, sem fila andando, faz nascer todos na chamada, como sempre "
					       + $"(a fila estava vazia? {filaVazia}; os quatro nasceram? {osQuatro}; {EsperamDe(p, 10)} esperam)");
					Controle(osDois,
					         "(fila) ...e outros dois retratos de um corpo so, no MESMO quadro, tambem: a conta por quadro so segura a fila, e seis corpos nascem no quadro como "
					       + $"sempre nasceram (os dois nasceram? {osDois})");
					// O RETRATO QUE MISTURA: o meu corpo (o retrato de verdade sempre o traz), os seis que ja tem boneco, nos lugares deles, e
					// quatro novos -- so os quatro contam, e nascem na chamada
					Retrato(new[] { Fantasma(cli.LocalId, eu) }
					        .Concat(Enumerable.Range(0, 4).Select(k => Fantasma(p + k, Leste((4 - k) * 40f, -60f))))
					        .Append(Fantasma(p + 4, Leste(200f, -60f))).Append(Fantasma(p + 5, Leste(240f, -60f)))
					        .Concat(Enumerable.Range(0, 4).Select(k => Fantasma(p + 6 + k, Leste((4 - k) * 40f, -100f)))));
					int misturados = Enumerable.Range(6, 4).Count(k => Tem(p + k));
					Controle(misturados == 4 && EsperamDe(p, 10) == 0,
					         "(fila) ...e o retrato que MISTURA o meu corpo, seis que ja tem boneco e quatro novos faz nascer os quatro na chamada: nem o meu corpo nem quem ja tem "
					       + $"boneco entram na conta do retrato ({misturados} de 4 com boneco; {EsperamDe(p, 10)} esperam)");
					Saem(p, 10);
					Marcar("os controles da fila, passo 11: os retratos pequenos, sem fila");
					break;
				}
				case 12:
				{
					// A CONTA DO QUADRO E UMA SO: os tres que nasceram direto do retrato pequeno contam, e a vez da fila, no mesmo quadro, e de um so
					_quadroDaConta = _quadros.Count;
					Retrato(Enumerable.Range(0, 3).Select(k => Fantasma(c + k, Leste(40f + k * 40f, 60f))));
					Retrato(Enumerable.Range(3, 6).Select(k => Fantasma(c + k, Leste((9 - k) * 40f, 100f))));
					int diretos = Enumerable.Range(0, 3).Count(k => Tem(c + k));
					int[] daFila = [.. Enumerable.Range(3, 6).Where(k => Tem(c + k))];
					Controle(diretos == 3 && daFila.SequenceEqual([8]) && EsperamDe(c, 9) == 5,
					         $"(fila) o retrato pequeno e a fila dividem a conta do quadro: com tres ja nascidos no quadro, do retrato de seis nasce UM so na chamada, o mais perto "
					       + $"({diretos} de 3 nasceram direto; do retrato de seis nasceram os de numero {string.Join(", ", daFila)}; {EsperamDe(c, 9)} esperam, de 5)");
					Marcar("os controles da fila, passo 12: tres direto e seis pela fila, no mesmo quadro");
					break;
				}
				case 15:
				{
					int vivos = Enumerable.Range(0, 9).Count(k => Tem(c + k));
					Controle(vivos == 9 && EsperamDe(c, 9) == 0,
					         $"(fila) ...e os outros cinco nascem nos dois quadros seguintes ({vivos} de 9 com boneco; {EsperamDe(c, 9)} esperam)");
					Saem(c, 9);
					// (os cinco que vao sair da tela nos dois passos seguintes: um retrato de quatro e um de um, sem fila -- nascem na chamada)
					Retrato(Enumerable.Range(0, 4).Select(k => Fantasma(sai + k, Leste(40f + k * 40f, -60f))));
					Retrato([Fantasma(sai + 4, Leste(200f, -60f))]);
					int prontos = Enumerable.Range(0, 5).Count(k => Tem(sai + k));
					Controle(prontos == 5 && mundo.NaFilaDeNascimentoDeTeste == 0,
					         $"(montagem) os cinco fantasmas que vao sair da tela nasceram, e a fila esta vazia ({prontos} de 5 com boneco; {mundo.NaFilaDeNascimentoDeTeste} na fila)");
					break;
				}
				case 16:
				{
					// A VAGA DE QUEM SAI, SEM FILA: tres corpos saem da tela neste quadro, e o retrato de sete cabe (quatro e tres vagas) -- e a
					// morte em massa em que o aviso de saida do vivo chega antes do retrato com o cadaver
					_quadroDaVagaSemFila = _quadros.Count;
					Saem(sai, 3);
					Retrato(Enumerable.Range(0, 7).Select(k => Fantasma(IdDaVaga + k, Leste((7 - k) * 40f, 100f))));
					int nasceram = Enumerable.Range(0, 7).Count(k => Tem(IdDaVaga + k));
					Controle(nasceram == 7 && EsperamDe(IdDaVaga, 7) == 0,
					         "(fila) o corpo que SAI da tela abre uma VAGA de nascimento no quadro dele: com tres saidas, o retrato de SETE corpos sem boneco nasce inteiro na chamada "
					       + $"({nasceram} de 7 com boneco; {EsperamDe(IdDaVaga, 7)} esperam)");
					Marcar("os controles da fila, passo 16: tres saem e sete chegam, sem fila");
					break;
				}
				case 17:
				{
					// ...E COM FILA: os outros dois saem, e do retrato de nove (mais do que quatro e duas vagas) nascem na chamada os seis mais perto
					Saem(sai + 3, 2);
					Retrato(Enumerable.Range(0, 9).Select(k => Fantasma(IdDaVaga + 10 + k, Leste((9 - k) * 40f, 140f))));
					int[] nasceram = [.. Enumerable.Range(0, 9).Where(k => Tem(IdDaVaga + 10 + k))];
					Controle(nasceram.SequenceEqual([3, 4, 5, 6, 7, 8]) && EsperamDe(IdDaVaga + 10, 9) == 3,
					         $"(fila) ...e com a fila: com duas saidas no quadro, de um retrato de NOVE nascem na chamada os SEIS mais perto ({PorQuadroNaFila} e duas vagas), e tres esperam "
					       + $"(nove fantasmas, o de menor numero mais longe: nasceram os de numero {string.Join(", ", nasceram)}; {EsperamDe(IdDaVaga + 10, 9)} esperam)");
					Marcar("os controles da fila, passo 17: dois saem e nove chegam, com fila");
					break;
				}
				case 19:
				{
					Saem(IdDaVaga, 7);
					Saem(IdDaVaga + 10, 9);
					World.TetoDeNascimentosDeTeste = 0;
					Retrato(Enumerable.Range(0, 3).Select(k => Fantasma(IdDaTrocaDeZona + k, Leste(40f + k * 40f, 60f))));
					FormaDef ssj4 = Catalogo.Def("ssj4")!;
					mundo.AoMudarForma(IdDaTrocaDeZona, ssj4.IdRede, ssj4.IdRede, DegrauDeCena.Nenhuma);
					Controle(EsperamDe(IdDaTrocaDeZona, 3) == 3,
					         $"(montagem) tres fantasmas ficam esperando a vez, com a fila parada, antes de o corpo ir pro espaco ({EsperamDe(IdDaTrocaDeZona, 3)} esperam, de 3)");
					Marcar("os controles da fila, passo 19: tres esperando com a fila parada, antes do espaco");
					return true;
				}
			}
		}
		catch (Exception ex)
		{
			World.TetoDeNascimentosDeTeste = -1;
			Controle(false, $"(fila) o passo {_passoDaFila} dos controles da fila ESTOUROU: {ex.GetType().Name}: {ex.Message}");
			return true;
		}
		return false;
	}

	/// <summary>
	/// (2026-11-23, o pedido 242) A FILA DEPOIS DA TROCA DE ZONA, ja no espaco, um segundo depois de o planeta aparecer. Os tres fantasmas que
	/// esperavam a vez na zona de antes NAO nasceram aqui: a troca levou a fila -- e eles ainda esperavam no instante em que o servidor levou
	/// o corpo (`_esperavamNaTroca`, contado no `IrProEspaco`; sem isso as duas reguas passariam vazias). O que tinha a forma contada pelo
	/// servidor, visto de novo num retrato, nasce na forma BASE: a troca levou tambem a memoria de forma de quem esperava. (O botao da fila
	/// voltou ao do jogo no quadro em que a zona trocou -- quem tivesse sobrado na fila ja teria nascido.)
	///
	/// E O EMPATE, aqui porque a tabela da fila acabou de ser esvaziada pela troca de zona: com a fila parada, TRES fantasmas chegam num
	/// retrato so, NO MESMO LUGAR, com o id do meio primeiro (o +1, o +0, o +2), e a fila e solta. Numa tabela recem-esvaziada a ordem em que
	/// ela entrega os tres e a de chegada: sem o desempate pelo id nasceria primeiro o +1 (ou o +2, se valesse o ultimo); com ele, o +0. A
	/// ordem sai das linhas de log, no relatorio; os tres saem meio segundo depois (`TirarOsDoEmpate`).
	/// </summary>
	private void ConferirAFilaNoEspaco(World mundo)
	{
		try
		{
			int nasceram = Enumerable.Range(0, 3).Count(k => mundo.CorpoDeTeste(IdDaTrocaDeZona + k) != null);
			_controlesDaFila.Add((_esperavamNaTroca == 3 && _naFilaNaTrocaDeZona == 0 && nasceram == 0,
			                      "(fila) a TROCA DE ZONA leva a fila junto: quem esperava a vez na zona que ficou pra tras nao nasce na nova ("
			                    + $"{_esperavamNaTroca} dos 3 fantasmas esperavam quando o servidor levou o corpo; "
			                    + (_naFilaNaTrocaDeZona < 0 ? "a rodada nao viu a zona trocar" : $"{_naFilaNaTrocaDeZona} deles ainda esperavam no quadro em que a zona trocou")
			                    + $"; {nasceram} com boneco no espaco)"));
			if (mundo.PosicaoLocal is not { } eu)
			{
				_controlesDaFila.Add((false, "(fila) o corpo local existe no espaco pra a conferencia da memoria de forma e do empate"));
				return;
			}
			mundo.AoReceberSnapshot([Fantasma(IdDaTrocaDeZona, eu + new Vector2(64f, 0f))]);
			CharacterVisual? vis = mundo.CorpoDeTeste(IdDaTrocaDeZona)?.GetNodeOrNull<CharacterVisual>("Visual");
			_controlesDaFila.Add((_esperavamNaTroca == 3 && vis is { CorpoDaFormaDeTeste: false },
			                      "(fila) ...e leva a memoria de FORMA de quem esperava: o mesmo id, visto de novo na zona nova, nasce na forma base ("
			                    + (vis == null ? "o corpo nao nasceu" : vis.CorpoDaFormaDeTeste ? "nasceu em SSJ4, a forma que o servidor tinha contado na zona de antes" : "nasceu na base")
			                    + ")"));
			mundo.AoSair(IdDaTrocaDeZona);

			// O EMPATE: tres no mesmo lugar, o id do meio primeiro, com a fila parada; e a fila e solta
			World.TetoDeNascimentosDeTeste = 0;
			Vector2 lugar = eu + new Vector2(64f, 40f);
			mundo.AoReceberSnapshot([Fantasma(IdDoEmpate + 1, lugar), Fantasma(IdDoEmpate, lugar), Fantasma(IdDoEmpate + 2, lugar)]);
			int esperam = Enumerable.Range(0, 3).Count(k => mundo.EsperaAVezDeTeste(IdDoEmpate + k));
			_controlesDaFila.Add((esperam == 3 && mundo.NaFilaDeNascimentoDeTeste == 3,
			                      $"(montagem) os tres fantasmas do empate esperam a vez, com a fila parada, e so eles ({esperam} de 3; {mundo.NaFilaDeNascimentoDeTeste} na fila)"));
			_quadroDoEmpate = _quadros.Count;
			World.TetoDeNascimentosDeTeste = -1;
			Marcar("os controles da fila: a conferencia no espaco e o empate");
		}
		catch (Exception ex)
		{
			World.TetoDeNascimentosDeTeste = -1;
			_controlesDaFila.Add((false, $"(fila) a conferencia da fila no espaco ESTOUROU: {ex.GetType().Name}: {ex.Message}"));
		}
	}

	/// <summary>(2026-11-23, o pedido 242) Os tres fantasmas do empate saem do espaco, meio segundo depois de nascerem -- ver <see cref="ConferirAFilaNoEspaco"/>.</summary>
	private static void TirarOsDoEmpate(World mundo)
	{
		for (int k = 0; k < 3; k++) mundo.AoSair(IdDoEmpate + k);
	}

	/// <summary>
	/// (2026-11-23, o pedido 242) As reguas dos controles da fila de nascimento -- ver <see cref="ControlarAFila"/> e
	/// <see cref="ConferirAFilaNoEspaco"/> --, a guarda do numero e as contas que saem do que o gancho do fim do quadro guardou: os
	/// nascimentos por quadro e a ordem das linhas de log de cada familia de fantasmas.
	/// </summary>
	private void RelatarOsControlesDaFila()
	{
		Conferir(World.NascimentosPorQuadro == PorQuadroNaFila,
		         $"(guarda) o teto de nascimentos por quadro do jogo e o que esta bancada mede (`World.NascimentosPorQuadro` = {World.NascimentosPorQuadro}; a bancada mede {PorQuadroNaFila})");
		// (os fechados na hora: 1 no passo 0, 1 no 1, 1 no 5, 2 no 6, 3 no 10, 3 no 11, 1 no 12, 2 no 15, 1 no 16, 1 no 17, 1 no 19 e 3 no espaco)
		const int Esperados = 20, UltimoPasso = 19;
		Conferir(_passoDaFila >= UltimoPasso && _filaConferidaNoEspaco && _controlesDaFila.Count == Esperados,
		         $"(montagem) os controles da fila de nascimento rodaram todos, entre o desfile e o espaco e depois da troca de zona ({_controlesDaFila.Count} de {Esperados}; "
		       + $"passo {_passoDaFila} de {UltimoPasso}; a conferencia no espaco {(_filaConferidaNoEspaco ? "rodou" : "NAO rodou")})");
		foreach ((bool ok, string frase) in _controlesDaFila) Conferir(ok, frase);

		// O RETRATO GRANDE, quadro a quadro: 4 + 4 + 4 + 4 + 4 em quadros seguidos, do mais perto pro mais longe
		int a = _quadroDoRetratoGrande;
		if (a < 0 || a + 6 >= _quadros.Count) Conferir(false, "(fila) a corrida gravou os quadros do retrato grande dos controles da fila");
		else
		{
			int[] porQuadro = [.. Enumerable.Range(a, 6).Select(f => FantasmasNo(f).Length)];
			// (os quadros a+2, a+3 e a+4 nao tem retrato nenhum da bancada; em quantos deles tambem nao chegou retrato do servidor)
			int semRetrato = Enumerable.Range(a + 2, 3).Count(f => ChegadaNo(f).Retratos == ChegadaNo(f - 1).Retratos && FantasmasNo(f).Length == PorQuadroNaFila);
			Conferir(porQuadro.SequenceEqual([4, 4, 4, 4, 4, 0]),
			         $"(fila) os vinte fantasmas nascem {PorQuadroNaFila} POR QUADRO, em cinco quadros SEGUIDOS -- e a vez da fila roda no quadro do mundo, sem retrato nenhum "
			       + $"(nascidos por quadro, do retrato em diante: {string.Join("+", porQuadro)}; {semRetrato} dos tres quadros sem retrato da bancada nao tiveram retrato do "
			       + "servidor, e a fila andou neles)");
			// (com o monitor lento todo quadro recebe um retrato do servidor, e a frase de cima nao tem como ser provada: fica dito)
			if (semRetrato == 0) Nota("os controles da fila: os tres quadros sem retrato da bancada receberam retrato do servidor -- nesta corrida a vez da fila no quadro do mundo, sem retrato nenhum, so e provada pelo desfile");
			int[] ordem = [.. Enumerable.Range(a, 5).SelectMany(f => FantasmasNo(f))];
			int[] esperada = [.. Enumerable.Range(0, 19).Select(k => IdDoFantasma + 18 - k), IdDoFantasma + 19];
			Conferir(ordem.SequenceEqual(esperada),
			         "(fila) ...e na ordem do MAIS PERTO pro mais longe -- a do retrato era a contraria --, com o que chegou sozinho, o mais longe, por ultimo "
			       + $"(a ordem nas linhas de log, pelo numero do fantasma: {string.Join(" ", ordem.Select(id => id - IdDoFantasma))})");
		}

		// A FILA PARADA E SOLTA: o que mudou de lugar primeiro e os outros pela distancia -- quatro num quadro, um no seguinte
		int b = _quadroDaFilaParada, solta = _quadroDaFilaSolta;
		if (b < 0 || solta < b || solta + 4 >= _quadros.Count) Conferir(false, "(fila) a corrida gravou os quadros da fila parada e da fila solta dos controles da fila");
		else
		{
			int y = IdDaFilaParada + 1, z = IdDaFilaParada + 2, w = IdDaFilaParada + 3, q1 = IdDaFilaParada + 4, q2 = IdDaFilaParada + 5;
			int[] ordem = [.. Enumerable.Range(b, solta - b + 4).SelectMany(f => FantasmasNo(f))];
			Conferir(ordem.SequenceEqual([y, z, w, q1, q2]),
			         "(fila) solta a fila, os cinco nascem do mais perto pro mais longe, e o primeiro e o que MUDOU de lugar: ele era o mais longe quando entrou na fila "
			       + $"(a ordem nas linhas de log, pelo numero do fantasma, o 1 e o que mudou: {string.Join(" ", ordem.Select(id => id - IdDaFilaParada))})");
			int primeiro = Enumerable.Range(solta, 3).Where(f => FantasmasNo(f).Contains(y)).DefaultIfEmpty(-1).First();
			int[] noPrimeiro = primeiro < 0 ? [] : FantasmasNo(primeiro), noSeguinte = primeiro < 0 ? [] : FantasmasNo(primeiro + 1);
			int parados = primeiro < 0 ? -1 : Enumerable.Range(b, primeiro - b).Sum(f => FantasmasNo(f).Length);
			Conferir(noPrimeiro.Length == PorQuadroNaFila && noSeguinte.SequenceEqual([q2]) && parados == 0,
			         $"(fila) ...{PorQuadroNaFila} num quadro e o quinto no quadro seguinte, com a fila parada ate ali ({noPrimeiro.Length} no primeiro quadro depois de solta; "
			       + $"{noSeguinte.Length} no seguinte; {parados} nascido(s) nos quadros em que ela ficou parada)");
		}

		// OS RETRATOS PEQUENOS: a ordem do RETRATO -- os seis, e os quatro do retrato misturado
		int c = _quadroDoRetratoPequeno;
		if (c < 0 || c + 2 >= _quadros.Count) Conferir(false, "(fila) a corrida gravou o quadro dos retratos pequenos dos controles da fila");
		else
		{
			int[] ordem = FantasmasNo(c);
			int[] osSeis = [.. Enumerable.Range(0, 6).Select(k => IdDoRetratoPequeno + k)], osQuatro = [.. Enumerable.Range(6, 4).Select(k => IdDoRetratoPequeno + k)];
			Conferir(ordem.Take(6).SequenceEqual(osSeis),
			         "(fila) os corpos do retrato pequeno nascem na ordem do RETRATO (aqui do mais longe pro mais perto), e nao na da fila "
			       + $"(a ordem nas linhas de log, pelo numero do fantasma: {string.Join(" ", ordem.Take(6).Select(id => id - IdDoRetratoPequeno))})");
			Conferir(ordem.Length == 10 && ordem.Skip(6).SequenceEqual(osQuatro),
			         "(fila) ...e os quatro do retrato misturado tambem: dez nascem nesse quadro, em quatro retratos "
			       + $"({ordem.Length} nascidos; os do retrato misturado, pelo numero: {string.Join(" ", ordem.Skip(6).Select(id => id - IdDoRetratoPequeno))})");
		}

		// A CONTA DO QUADRO: tres direto e um pela fila no quadro do retrato, quatro no seguinte e um no outro
		int k0 = _quadroDaConta;
		if (k0 < 0 || k0 + 3 >= _quadros.Count) Conferir(false, "(fila) a corrida gravou os quadros da conta do quadro dos controles da fila");
		else
		{
			int[] porQuadro = [.. Enumerable.Range(k0, 3).Select(f => FantasmasNo(f).Length)];
			Conferir(porQuadro.SequenceEqual([4, 4, 1]),
			         $"(fila) ...{PorQuadroNaFila} no quadro dos dois retratos (tres direto e um pela fila), {PorQuadroNaFila} no seguinte e um no outro ({string.Join("+", porQuadro)})");
		}

		// O RETRATO COM VAGAS, SEM FILA: os sete nascem na ordem do retrato (do mais longe pro mais perto) -- eles nao passaram pela fila
		int v = _quadroDaVagaSemFila;
		if (v < 0 || v + 2 >= _quadros.Count) Conferir(false, "(fila) a corrida gravou o quadro do retrato com vagas dos controles da fila");
		else
		{
			int[] ordem = FantasmasNo(v);
			int[] esperada = [.. Enumerable.Range(0, 7).Select(k => IdDaVaga + k)];
			Conferir(ordem.SequenceEqual(esperada),
			         "(fila) ...e os sete do retrato com vagas nascem na ordem do RETRATO: nao passaram pela fila "
			       + $"(a ordem nas linhas de log, pelo numero do fantasma: {string.Join(" ", ordem.Select(id => id - IdDaVaga))})");
		}

		// O EMPATE, no espaco: os tres do mesmo lugar nascem pelo id, e nao pela ordem em que a tabela os entrega
		int e = _quadroDoEmpate;
		if (e < 0 || e + 9 >= _quadros.Count) Conferir(false, "(fila) a corrida gravou os quadros do empate dos controles da fila, no espaco");
		else
		{
			int[] ordem = [.. Enumerable.Range(e, 9).SelectMany(f => FantasmasNo(f)).Where(id => id >= IdDoEmpate && id < IdDoEmpate + 3)];
			Conferir(ordem.SequenceEqual([IdDoEmpate, IdDoEmpate + 1, IdDoEmpate + 2]),
			         "(fila) no EMPATE de distancia nasce primeiro o de MENOR id: tres fantasmas no mesmo lugar, que entraram na fila recem-esvaziada na ordem 1, 0, 2, "
			       + $"nascem na ordem {string.Join(", ", ordem.Select(id => id - IdDoEmpate))}");
		}
	}

	/// <summary>(2026-11-22, o pedido 241) As reguas dos controles do recheio -- ver <see cref="ControlarORecheio"/> e o gesto da nebulosa (`_recheioDaNuvem`) -- e tres numeros: os prints de controle, o quadro do primeiro raio e o custo de montar o recheio por uma porta.</summary>
	private void RelatarOsControlesDoRecheio()
	{
		OS.RemoveLogger(_ouvido);
		bool nuvem = _recheioDaNuvem is { } rn && !rn.Antes && rn.Depois && rn.Estouro.Length == 0;
		Conferir(nuvem, "(conserto 241) a NUVEM do corpo local nasce SEM recheio, e o primeiro acender o monta "
		              + (_recheioDaNuvem is { } r
		                    ? $"(montado antes do primeiro `Definir` aceso: {r.Antes}; depois: {r.Depois}{(r.Estouro.Length > 0 ? $"; o `Definir` ESTOUROU: {r.Estouro}" : "")})"
		                    : "(a rodada nao passou pelo gesto da nebulosa)"));
		// (2026-11-23) catorze controles; numa rodada de injecao sem o ensaio do lobby os dois do material preso viram nota (`_notasDoRecheio`)
		int esperados = _semEnsaio != null ? 12 : 14;
		Conferir(_controlesDoRecheio.Count == esperados, $"(montagem) os controles do recheio rodaram todos no ultimo grupo do desfile, em tres quadros ({_controlesDoRecheio.Count} de {esperados}; fase {_faseDoControle} de 3)");
		foreach ((bool ok, string frase) in _controlesDoRecheio) Conferir(ok, frase);
		foreach (string nota in _notasDoRecheio) Nota(nota);

		if (_montagensDoRecheio.Count > 0)
			Nota($"montar o recheio por uma porta de bancada, num corpo que ja estava na tela, com as duas portas ja chamadas uma vez noutro corpo: {string.Join("; noutro corpo, ", _montagensDoRecheio)}");
		int q = _quadroDoPrimeiroRaio;
		if (q >= 2 && q + 7 < _quadros.Count)
			Nota($"o PRIMEIRO RAIO depois de o coletor passar (um figurante que nunca acendeu, com o palco do ensaio do lobby ja morto): script {ScriptMs(q) - ColetorNoScript(q):0.0} ms"
			   + $" | fila adiada {FilaAdiadaMs(q):0.0} | preparo {Partido(q + 1).Preparo:0.0} | tela {Partido(q + 2).Tela:0.0} | quadro inteiro {TotalLiquido(q):0.0};"
			   + $" os cinco quadros seguintes: {string.Join(" ", Enumerable.Range(q + 1, 5).Select(f => TotalLiquido(f).ToString("0.0")))}");
		if (_printsDeControle.Count > 0)
		{
			double[] p = [.. _printsDeControle.Order()];
			Nota($"a SAIDA DA BANCADA: os {p.Length} prints de controle (um por grupo do desfile, no quadro em que ele e posto) custaram de {p[0]:0.00} a {p[^1]:0.00} ms"
			   + $" (mediana {p[p.Length / 2]:0.00}) -- print lento e a saida da bancada travando, e nao o jogo");
		}
	}

	/// <summary>(2026-12-23, o pedido 481) As folhas por que a thread principal esperou no gesto dos bichos, pra falha dizer quais foram.</summary>
	private string NaHora481() => _esperasDoZoo.Length > 0 ? $"[esperou por {string.Join(", ", _esperasDoZoo)}] " : "";
	private string[] _esperasDoZoo = [];

	/// <summary>O que o `_chegadaPorQuadro` guardou no fim do script do quadro `quadro` (zeros fora da rodada).</summary>
	private (ulong FimDaFilaAnterior, double PausaNaFilaAnterior, ulong TexturaMem, int Anotacoes, int Gravacoes, int Remotos,
	         int Linhas, int Retratos, int Nos, int Objetos, int Nascimentos, int NaFila, long FolhasKiB) ChegadaNo(int quadro)
	{
		int k = quadro - _primeiroQuadroPartido;
		return _primeiroQuadroPartido >= 0 && k >= 0 && k < _chegadaPorQuadro.Count ? _chegadaPorQuadro[k] : default;
	}

	/// <summary>(2026-11-23, o pedido 242) Quantos corpos remotos o mundo fez nascer no quadro `q` (do fim do script do anterior ao fim do dele), e quantas linhas `campo de visao` sairam nele.</summary>
	private int NascidosNo(int q) => ChegadaNo(q).Nascimentos - ChegadaNo(q - 1).Nascimentos;
	private int LinhasNo(int q) => ChegadaNo(q).Linhas - ChegadaNo(q - 1).Linhas;

	/// <summary>(2026-11-23, o pedido 242) Os ids que as linhas `campo de visao` do quadro `q` nomeiam, na ordem em que estao escritos -- a ordem em que os corpos nasceram.</summary>
	private int[] IdsDitosNo(int q) =>
		[.. _linhasDeChegada.Where(l => l.Quadro == q)
		                    .SelectMany(l => System.Text.RegularExpressions.Regex.Matches(l.Texto, @"\bid (\d+)").Select(m => int.Parse(m.Groups[1].Value)))];

	/// <summary>(2026-11-23, o pedido 242) A distancia do boneco do corpo `id` ao corpo local, em pixels. -1 = o corpo nao tem boneco na tela: nao passa calado.</summary>
	private static float DistanciaDoCorpo(World mundo, int id) =>
		mundo.CorpoDeTeste(id) is { } corpo && mundo.PosicaoLocal is { } eu ? corpo.GlobalPosition.DistanceTo(eu) : -1f;

	/// <summary>
	/// A FILA DE CHAMADAS ADIADAS do quadro `q`, em ms: do ultimo `_Process` dele ao carimbo que o gancho do fim enfileirou por ultimo (lido
	/// no quadro seguinte), sem as pausas do coletor do .NET que cairam ali -- como o quadro inteiro (`TotalLiquido`). -1 = o carimbo nao rodou.
	/// </summary>
	private double FilaAdiadaMs(int q) =>
		ChegadaNo(q + 1).FimDaFilaAnterior > _quadros[q].Fim
			? Math.Max(0, (ChegadaNo(q + 1).FimDaFilaAnterior - _quadros[q].Fim) / 1000.0 - (ChegadaNo(q + 1).PausaNaFilaAnterior - _quadros[q].PausaNoFim))
			: -1;

	/// <summary>Quanto a memoria de textura do renderizador cresceu do fim do script do quadro `q` ao do seguinte, em KiB: o que a fila adiada e o desenho de `q` criaram.</summary>
	private long TexturaNovaKiB(int q) => ((long)ChegadaNo(q + 1).TexturaMem - (long)ChegadaNo(q).TexturaMem) / 1024;

	/// <summary>Ate que indice de corpo (`Appearance.Corpo`) a guarda do desfile varre o `CorpoSprite`: os reservados de hoje vao de 101 a 223.</summary>
	private const int TetoDaVarredura = 300;

	/// <summary>
	/// (2026-11-20, o pedido 239) A GUARDA CONTRA A LISTA ENVELHECER. O elenco do desfile e escrito a mao, simbolo a simbolo
	/// (`GameServer.GruposDoDesfile`), e a fila do lobby tambem; o que diz quais folhas existem e o `VisualCatalog.CorpoSprite`. Entao a
	/// bancada pergunta a ELE: varre o indice de corpo de 0 a <see cref="TetoDaVarredura"/>, num humano e num bio-androide (a unica
	/// raca que le o indice por um ramo proprio), e cobra que toda folha devolvida que nao e do catalogo de aparencia tenha
	/// desfilado. O corpo reservado que alguem acrescentar ao `CorpoSprite` sem por no desfile reprova aqui -- e, posto no desfile, a
	/// perna da fila cobra a folha dele no lobby.
	///
	/// O QUE ELA NAO ALCANCA: o ramo que nao e de indice -- uma raca nova de folha propria (como o Bills), ou uma marca nova no pacote
	/// (como a do bebe) --, e o indice reservado que so valha pra uma raca que nao seja o humano nem o bio-androide. Esses entram no
	/// `CorpoSprite` por uma linha propria, e quem a escrever tem de lembrar do desfile. E A FOLHA DE INDICE QUE TAMBEM E DO CATALOGO
	/// (a do Dabura) passa por ser do catalogo -- que so a fila das aparencias traz: quem a cobra da primeira fila e a perna dela.
	/// </summary>
	private void ConferirOElencoDoDesfile()
	{
		Jandirus.Core.Appearance.VisualCatalog cat;
		try { cat = Jandirus.Core.Appearance.VisualCatalog.Parse(Godot.FileAccess.GetFileAsString("res://Assets/Data/visual.json")); }
		catch (Exception e) { Conferir(false, $"(montagem) o `visual.json` abre pra a guarda do desfile ({e.Message})"); return; }

		var doCatalogo = new HashSet<string>(StringComparer.Ordinal)
		{
			Jandirus.Core.Appearance.VisualCatalog.CorpoPadraoM, Jandirus.Core.Appearance.VisualCatalog.CorpoPadraoF,
		};
		foreach (Jandirus.Core.Appearance.BodyOptions b in cat.Corpos.Values)
		{
			doCatalogo.UnionWith(b.Masculino);
			doCatalogo.UnionWith(b.Feminino);
		}

		var deFora = new SortedSet<string>(StringComparer.Ordinal);
		foreach (string raca in new[] { "Human", Jandirus.Core.Races.BioAndroids.Raca })
			foreach (string genero in new[] { "Male", "Female" })
				for (int corpo = 0; corpo < TetoDaVarredura; corpo++)
				{
					string folha = cat.CorpoSprite(new Jandirus.Core.Appearance.Appearance { Corpo = corpo }, raca, genero);
					if (!doCatalogo.Contains(folha)) deFora.Add(folha);
				}

		var desfilaram = new HashSet<string>(_desfile.SelectMany(d => d.Folhas), StringComparer.Ordinal);
		string[] faltam = [.. deFora.Where(f => !desfilaram.Contains(f))];
		Conferir(faltam.Length == 0 && deFora.Count > 0,
				 $"toda folha de fora do catalogo que o `VisualCatalog.CorpoSprite` devolve por indice de corpo (0 a {TetoDaVarredura - 1}, num humano e num bio-androide) "
			   + $"DESFILOU ({deFora.Count} folha(s)"
			   + (faltam.Length > 0 ? $"; {faltam.Length} FORA do desfile: {string.Join(", ", faltam.Select(f => f.GetFile()))})" : ")"));
	}

	// =====================================================================
	// (2026-11-20, o pedido 239) A ARVORE
	// =====================================================================
	/// <summary>A celula do mapa em que um corpo PISA: o ponto do corpo e a cintura dele, e os pes ficam `MoveRules.FeetOffsetY` abaixo.</summary>
	private static Vector2I CelulaDe(Vector2 corpo) =>
		new((int)MathF.Floor(corpo.X / ZoneCollision.TileSize), (int)MathF.Floor((corpo.Y + MoveRules.FeetOffsetY) / ZoneCollision.TileSize));

	/// <summary>
	/// AS CELULAS DE VEGETACAO EM VOLTA DO CORPO (quem chama e o preparo): toda celula, de toda camada do cenario, cujo tile carrega o
	/// material do vento -- o `TileData.Material` com o `VentoNaCopa.gdshader`, que o `VentoNaVegetacao.Preparar` poe em cada quadro
	/// de vegetacao do tileset. De cada uma fica o retangulo DESENHADO, no espaco da camada: a regiao do quadro, centrada na celula e
	/// deslocada pela origem da textura (a conta do `RoboDoVento`).
	/// </summary>
	private void AcharAsArvores(World mundo)
	{
		_arvores.Clear();
		if (mundo.PosicaoLocal is not { } eu) return;
		Vector2I meio = CelulaDe(eu);
		foreach (TileMapLayer camada in mundo.CamadasDoCenarioDeTeste)
		{
			if (!IsInstanceValid(camada) || camada.TileSet is not { } ts) continue;
			for (int y = meio.Y - RaioDasArvores; y <= meio.Y + RaioDasArvores; y++)
				for (int x = meio.X - RaioDasArvores; x <= meio.X + RaioDasArvores; x++)
				{
					var c = new Vector2I(x, y);
					int fonte = camada.GetCellSourceId(c);
					if (fonte < 0 || ts.GetSource(fonte) is not TileSetAtlasSource atlas) continue;
					if (atlas.GetTileData(camada.GetCellAtlasCoords(c), 0) is not { Material: ShaderMaterial { Shader: { } shader } } dado) continue;
					if (shader.ResourcePath != VentoNaVegetacao.CaminhoDoShader) continue;
					Vector2 tam = atlas.TextureRegionSize;
					_arvores.Add((camada, c, new Rect2(camada.MapToLocal(c) - tam / 2 - (Vector2)dado.TextureOrigin, tam)));
				}
		}
	}

	/// <summary>O retangulo desenhado de uma arvore, no espaco do mundo.</summary>
	private static Rect2 NoMundo((TileMapLayer Camada, Vector2I Celula, Rect2 Desenho) arvore) =>
		arvore.Camada.GetGlobalTransform() * arvore.Desenho;

	/// <summary>Alguma das arvores achadas no preparo tem pedaco dentro da tela agora?</summary>
	private bool AlgumaArvoreNaTela()
	{
		foreach ((TileMapLayer Camada, Vector2I Celula, Rect2 Desenho) a in _arvores)
			if (IsInstanceValid(a.Camada) && a.Camada.IsVisibleInTree() && NaTelaDoMundo(a.Camada.GetViewport(), NoMundo(a))) return true;
		return false;
	}

	/// <summary>
	/// O CORPO VAI PRA JUNTO DA ARVORE MAIS PERTO: <see cref="CelulasAteAArvore"/> celulas ao norte dela (a copa cresce pra cima do pe),
	/// ou, com o chao de la ocupado, a um dos lados. Devolve falso se nao ha arvore por perto com chao livre ao lado.
	/// </summary>
	private bool IrAteAArvore(World mundo, Jandirus.Server.GameServer srv, GameClient cli)
	{
		if (mundo.PosicaoLocal is not { } eu) return false;
		_casaDoCorpo = CelulaDe(eu);

		Vector2I[] lados = [new(0, -CelulasAteAArvore), new(-CelulasAteAArvore, 0), new(CelulasAteAArvore, 0), new(0, CelulasAteAArvore)];
		foreach ((TileMapLayer Camada, Vector2I Celula, Rect2 Desenho) a in _arvores.OrderBy(v => ((Vector2)(v.Celula - _casaDoCorpo)).LengthSquared()))
			foreach (Vector2I lado in lados)
			{
				Vector2I chao = a.Celula + lado;
				if (mundo.CelulaBloqueiaDeTeste(chao.X, chao.Y)) continue;
				_arvoreDoGesto = a;
				_arvoreVista = false;
				_esperandoAArvore = true;
				LevarOCorpo(mundo, srv, cli, chao);
				Marcar($"o servidor leva o corpo pra JUNTO DA ARVORE da celula ({a.Celula.X},{a.Celula.Y}), a {((Vector2)(a.Celula - _casaDoCorpo)).Length():0.0} celulas do campo (`GameServer.ProceduralDeFoto_Levar`)");
				return true;
			}
		return false;
	}

	/// <summary>
	/// O TELEPORTE DE PALCO, nos dois lados no mesmo quadro: o servidor crava o corpo no meio da celula
	/// (`GameServer.ProceduralDeFoto_Levar`) e a tela o desenha la (`World.TeleportarLocalDeTeste`) -- sem o segundo, o quadro em que
	/// o corpo chega seria o da correcao de posicao, uns quadros depois.
	/// </summary>
	private static void LevarOCorpo(World mundo, Jandirus.Server.GameServer srv, GameClient cli, Vector2I celula)
	{
		const int t = ZoneCollision.TileSize;
		srv.ProceduralDeFoto_Levar(cli.LocalId, celula.X, celula.Y);
		mundo.TeleportarLocalDeTeste(new Vec2(celula.X * t + t / 2f, celula.Y * t + t / 2f - MoveRules.FeetOffsetY));
	}

	/// <summary>
	/// HA ARVORE NA TELA DEBAIXO DA LUZ DA BANCADA? O motor decide que um item "tem luz em cima" pelo retangulo dele contra o da luz
	/// (ver o `ListarAsPipelinesNascidasEmJogo`): fora dele a arvore seria desenhada sem luz, e o quadro passaria pela regua sem
	/// provar a gemea iluminada.
	/// </summary>
	private bool AlgumaArvoreDebaixoDaLuz()
	{
		if (_luzAvulsa is not { Texture: { } tex } luz) return false;
		Vector2 lado = tex.GetSize() * luz.TextureScale;
		var claro = new Rect2(luz.GlobalPosition - lado / 2, lado);
		foreach ((TileMapLayer Camada, Vector2I Celula, Rect2 Desenho) a in _arvores)
			if (IsInstanceValid(a.Camada) && claro.Intersects(NoMundo(a)) && NaTelaDoMundo(a.Camada.GetViewport(), NoMundo(a))) return true;
		return false;
	}

	private void Desistir(string oque)
	{
		Conferir(false, oque);
		Fechar();
	}

	private static bool NaMemoria(Avulso a) => ResourceLoader.HasCached(ShaderDoAvulso(a));

	private static NebulosaDaForma? NebulosaDoCorpo(World mundo, GameClient cli) =>
		mundo.CorpoDeTeste(cli.LocalId)?.GetNodeOrNull<NebulosaDaForma>("Nebulosa");

	private static CargaVisual? CargaDoCorpo(World mundo, GameClient cli) =>
		mundo.CorpoDeTeste(cli.LocalId)?.GetNodeOrNull<CargaVisual>("Carga");

	/// <summary>
	/// O PRIMEIRO PASSO E SO O PREPARO, um segundo e meio antes de qualquer gesto: o fato de partida de cada shader (esta
	/// na memoria?), a escuta do pacote do embate e, com `--verbose` na linha, o ouvido das cargas.
	///
	/// E O CASO QUE SO A BANCADA TEM: `--driverfrio` de um shader que NAO veio do lobby (as rodadas de injecao: sem o
	/// conserto, a gota, a nevoa, o estouro e o planeta so sao lidos na hora do primeiro uso). O sal entra num shader ja
	/// carregado, e desses nao ha nenhum na memoria -- lido no quadro do gesto, o sal chegaria depois de o primeiro
	/// material ter comecado a compilar o codigo sem sal, e o quadro pagaria duas compilacoes. A bancada o carrega aqui e
	/// o segura: a leitura do arquivo sai do quadro medido (quem a cobra e a perna do fato, que ja foi anotada), e o que
	/// fica nele e o shader compilando uma vez e a pipeline montada do zero, como na maquina de quem acabou de instalar.
	/// </summary>
	private void PrepararOsAvulsos(GameClient cli)
	{
		LigarAEscutaDeCarga();

		// (a regua da musica de combate nao e desta rodada: o embate do gesto 5 abre uma luta, e a faixa dela so ganha rotulo)
		_lutaAberta = true;

		foreach (Avulso a in Enum.GetValues<Avulso>())
		{
			string caminho = ShaderDoAvulso(a);
			_avulsoNaMemoria.TryAdd(caminho, ResourceLoader.HasCached(caminho));
		}

		foreach (string caminho in _shadersFrios)
		{
			if (_salgados.ContainsKey(caminho) || ResourceLoader.HasCached(caminho) || !ResourceLoader.Exists(caminho)) continue;
			if (ResourceLoader.Load<Shader>(caminho) is not { } shader) continue;
			_carregadosPraOSal.Add(shader);
			Marcar($"`--driverfrio` sem o `{caminho.GetFile()}` na memoria: a bancada o carrega aqui, pra o sal entrar antes do primeiro uso");
		}

		// (2026-11-20, o pedido 239) as arvores em volta do campo: daqui em diante a rodada vigia se alguma entra na tela antes do gesto dela
		if (World.Instancia is { } mundo) AcharAsArvores(mundo);

		if (!_ouvindoOEmbate)
		{
			_ouvindoOEmbate = true;
			cli.ClashComecou += AoComecarOEmbateAvulso;
		}
	}

	/// <summary>O pacote do comeco de um embate chegou neste quadro: se e o do gesto, e o quadro do primeiro uso da tela dele.</summary>
	private void AoComecarOEmbateAvulso(Jandirus.Net.Protocol.TipoDeEmbate tipo, int a, int b, int ms, float meu, float dele)
	{
		if (!_embatePedido || _embateVisto) return;
		_embateVisto = true;
		_embateAos = _vida;
		AnotarOAvulso(Avulso.Embate, NaMemoria(Avulso.Embate));
	}

	/// <summary>
	/// A LUZ DA SEGUNDA PASSADA: a mesma do `--raioscomluz` (a radial das luzes de ki, filha do corpo local, com um
	/// retangulo de 307 px de lado), acesa pela propria rodada.
	/// </summary>
	private bool AcenderALuzAvulsa(World mundo, GameClient cli)
	{
		if (mundo.CorpoDeTeste(cli.LocalId) is not { } corpo) return false;
		ApagarALuzAvulsa();
		_luzAvulsa = new PointLight2D
		{
			Name = "LuzDaBancadaDosAvulsos",
			Texture = Fogo.Radial(LuzDeKi.RaioDaTextura),
			TextureScale = 1.6f,
			Energy = 0.5f,
		};
		corpo.AddChild(_luzAvulsa);
		return true;
	}

	private void ApagarALuzAvulsa()
	{
		if (_luzAvulsa != null && IsInstanceValid(_luzAvulsa)) _luzAvulsa.QueueFree();
		_luzAvulsa = null;
	}

	/// <summary>
	/// O SERVIDOR LEVA O CORPO PRO ESPACO, logo acima da Terra (`Espaco.PontoDeDecolagem`: 90 px acima da superficie
	/// dela, que e onde quem decola aparece). Devolve falso -- e fecha a rodada -- se nao ha planeta pra onde ir.
	/// </summary>
	private bool IrProEspaco(Jandirus.Server.GameServer srv, GameClient cli)
	{
		PlanetaNoEspaco alvo = default!;
		bool achei = false;
		foreach (PlanetaNoEspaco p in Espaco.PreFeitos())
		{
			if (achei && !string.Equals(p.Nome, "Earth", StringComparison.OrdinalIgnoreCase)) continue;
			alvo = p;
			achei = true;
		}
		if (!achei) { Desistir("ha um planeta pre-feito na carta estelar pra o gesto do espaco"); return false; }

		_zonaTrocou = false;
		_planetaVisto = false;
		_esperandoOPlaneta = true;
		ApagarALuzAvulsa();
		_avulsosComLuz = false;
		// (2026-11-23, o pedido 242) quantos dos tres fantasmas da troca de zona esperam a vez AGORA: e a premissa das duas reguas do espaco
		_esperavamNaTroca = World.Instancia is { } mundoDaTroca ? Enumerable.Range(0, 3).Count(k => mundoDaTroca.EsperaAVezDeTeste(IdDaTrocaDeZona + k)) : -1;
		srv.MoveToZone(cli.LocalId, Espaco.Zona(cli.SeedDoUniverso), Espaco.PontoDeDecolagem(alvo));
		Marcar($"o servidor leva o corpo pro ESPACO, em cima de `{alvo.Nome}` (`GameServer.MoveToZone`)");
		return true;
	}

	// =====================================================================
	// O FIM DE CADA QUADRO
	// =====================================================================
	/// <summary>
	/// No fim de cada quadro, depois de todos os scripts (quem chama e o <see cref="NoFimDoQuadro"/>) -- so nesta rodada:
	///
	///   * guarda o PREPARO e a TELA que o Godot acabou de entregar (a mesma gaveta das rodadas das cenas e das pecas,
	///     que nesta ninguem mais enche);
	///   * ve os dois primeiros usos que nao acontecem no quadro do gesto -- a nevoa, que o `World` cria quando a altura
	///     do corpo chega pelo servidor, e o planeta, que nasce quando a zona do espaco monta;
	///   * confere se o item de cada uso anotado esta NA TELA: item fora dela (ou invisivel) nao e desenhado, e sem
	///     desenho nao ha pipeline -- o quadro passaria pela regua sem provar nada.
	/// </summary>
	private void NoFimDoQuadroDosAvulsos()
	{
		if (!_avulsos) return;

		if (_primeiroQuadroPartido < 0)
		{
			_primeiroQuadroPartido = _quadros.Count;
			OS.AddLogger(_ouvido);   // (2026-11-22, o pedido 241) o ouvido do log: as linhas `campo de visao`, como o motor as escreve
		}
		while (_ouvido.CampoDeVisao.TryDequeue(out string? dita)) _linhasDeChegada.Add((_quadros.Count, dita));
		_desenhoPartido.Add((RenderingServer.GetFrameSetupTimeCpu(), RenderingServer.ViewportGetMeasuredRenderTimeCpu(_tela)));
		// (2026-11-21, o pedido 240) a chegada em grupo, quadro a quadro -- ver `_chegadaPorQuadro`. O carimbo e enfileirado AQUI, no ultimo
		// `_Process` do quadro: o instante que ele le e o do fim da fila de chamadas adiadas que o script deste quadro deixou.
		_chegadaPorQuadro.Add((_fimDaFilaUsec, _pausaNoFimDaFila, RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TextureMemUsed),
		                       VistosDeGente.AnotacoesDeTeste, VistosDeGente.GravacoesDeTeste, World.Instancia?.CorposRemotosDeTeste ?? 0,
		                       _linhasDeChegada.Count, World.Instancia?.RetratosDeTeste ?? 0,
		                       (int)Performance.GetMonitor(Performance.Monitor.ObjectNodeCount), (int)Performance.GetMonitor(Performance.Monitor.ObjectCount),
		                       World.Instancia?.NascimentosDeTeste ?? 0, World.Instancia?.NaFilaDeNascimentoDeTeste ?? 0,
		                       Geracoes480.KiBNaPlacaDeTeste));
		(_carimboDaFila ??= Callable.From(CarimbarOFimDaFila)).CallDeferred();

		if (World.Instancia is not { } mundo || C is not { } cli) return;

		// (2026-11-21, o pedido 240) o quadro em que os figurantes do grupo em curso entram na tela do cliente
		if (_figurantes.Count > 0 && _quadroDaChegada < 0 && mundo.CorposRemotosDeTeste > _remotosAntesDoGrupo)
			(_quadroDaChegada, _chegaramJuntos) = (_quadros.Count, mundo.CorposRemotosDeTeste - _remotosAntesDoGrupo);

		if (_esperandoANevoa && mundo.GetNodeOrNull<ColorRect>(CaminhoDaNevoa) is { Visible: true })
		{
			_esperandoANevoa = false;
			_nevoaVista = true;
			_nevoaAos = _vida;
			// (sem o conserto o shader da nevoa e lido no `_Ready` dela, neste mesmo quadro: "na memoria antes" e o fato
			// de partida -- e, na segunda passada, verdade)
			AnotarOAvulso(Avulso.Nevoa, _avulsosComLuz || _avulsoNaMemoria.GetValueOrDefault(ShaderDoAvulso(Avulso.Nevoa)));
		}

		if (_esperandoOPlaneta)
		{
			if (!_zonaTrocou && Espaco.EhEspaco(cli.Zone))
			{
				_zonaTrocou = true;
				Marcar("a zona do cliente passou a ser o ESPACO");
				// (2026-11-23, o pedido 242) A FILA NA TROCA DE ZONA: tres fantasmas esperavam a vez, com a fila parada pelo botao da bancada
				// (o ultimo passo do `ControlarAFila`). Quantos DELES sobraram e lido AQUI, no quadro em que a zona trocou, e o botao volta ao
				// do jogo: se algum sobrou, ele nasce no espaco nos quadros seguintes -- e o `ConferirAFilaNoEspaco` o acha.
				_naFilaNaTrocaDeZona = Enumerable.Range(0, 3).Count(k => mundo.EsperaAVezDeTeste(IdDaTrocaDeZona + k));
				World.TetoDeNascimentosDeTeste = -1;
			}
			if (PlanetaMaisPerto(mundo) != null)
			{
				_esperandoOPlaneta = false;
				_planetaVisto = true;
				_planetaAos = _vida;
				_coberturaNoPlaneta = TelaDeCarregamento.Instancia is { NoAr: true };
				AnotarOAvulso(Avulso.Planeta, _avulsoNaMemoria.GetValueOrDefault(ShaderDoAvulso(Avulso.Planeta)));
			}
		}

		// (2026-11-19, o pedido 238) os quads de uma estreia divina nascem no quadro do BEAT deles, e nao no do gesto
		if (_cenaDivina is { } divina) AcompanharAEstreiaDivina(divina);

		// (2026-11-20, o pedido 239) a arvore: o primeiro uso e o quadro em que a primeira entra na tela, depois de o corpo chegar ao
		// lado dela -- e antes do gesto nenhuma pode ter entrado (o primeiro uso ja teria sido gasto, calado)
		if (_esperandoAArvore)
		{
			if (AlgumaArvoreNaTela())
			{
				_esperandoAArvore = false;
				_arvoreVista = true;
				_arvoreAos = _vida;
				if (_avulsosComLuz) _arvoreDebaixoDaLuz = AlgumaArvoreDebaixoDaLuz();
				AnotarOAvulso(Avulso.Arvore, NaMemoria(Avulso.Arvore));
			}
		}
		else if (!_arvoreVista && !_arvoreAntesDaHora && AlgumaArvoreNaTela())
		{
			_arvoreAntesDaHora = true;
			Marcar("uma ARVORE entrou na tela antes do gesto dela");
		}

		for (int k = _usosAConferir.Count - 1; k >= 0; k--)
		{
			(int n, int restam) = _usosAConferir[k];
			(Avulso qual, bool comLuz, int quadro, bool antes, _, _) = _usosAvulsos[n];
			CanvasItem? item = ItemDoAvulso(qual, mundo, cli);
			// (a arvore e tile, e nao node: o item dela e a camada, e quem diz se ha arvore na tela e a lista do preparo)
			bool naTela = item != null && item.IsVisibleInTree() && (qual == Avulso.Arvore ? AlgumaArvoreNaTela() : ItemNaTela(item));
			if (!naTela && restam > 0) { _usosAConferir[k] = (n, restam - 1); continue; }

			int depois = _quadros.Count - quadro;
			string nota = naTela ? (depois > 0 ? $"entrou na tela {depois} quadro(s) depois" : "")
				: item == null ? "o item nao foi achado" : !item.IsVisibleInTree() ? "o item esta INVISIVEL" : "o item esta FORA da tela";
			_usosAvulsos[n] = (qual, comLuz, quadro, antes, naTela, nota);
			_usosAConferir.RemoveAt(k);
		}
	}

	/// <summary>O planeta desenhado mais perto do corpo local, ou nulo enquanto a zona do espaco nao desenhou nenhum.</summary>
	private static PlanetaDesenhado? PlanetaMaisPerto(World mundo)
	{
		if (mundo.GetNodeOrNull<Node2D>(CaminhoDosPlanetas) is not { } orbes || mundo.PosicaoLocal is not { } eu) return null;
		PlanetaDesenhado? perto = null;
		float d2 = float.MaxValue;
		foreach (Node n in orbes.GetChildren())
		{
			if (n is not PlanetaDesenhado p || p.IsQueuedForDeletion()) continue;
			float d = p.GlobalPosition.DistanceSquaredTo(eu);
			if (d < d2) { d2 = d; perto = p; }
		}
		return perto;
	}

	/// <summary>
	/// O PAPEL DO QUADRO DE UM USO na perna do TEMPO (a das pipelines e a mesma pra todos: ver <see cref="AnotarOAvulso"/>).
	///
	/// REGUA na gota, no estouro, na nevoa, no embate, na chama divina, (2026-11-19) nos quatro quads das estreias divinas e no
	/// tempo parado e (2026-11-20) na arvore e nas tres esferas do ultimato. NUMERO na nebulosa e nos do espaco, porque o quadro deles tem uma conta que nao e de
	/// shader e fica na beira do teto com o conserto ou sem ele: o da nebulosa constroi o campo de distancia da silhueta
	/// na primeira vez (13 a 14 ms de script), e os do espaco sao o quadro em que a zona monta e o do campo de destrocos.
	///
	/// NAS RODADAS DE INJECAO o quadro so tem que REPROVAR quando ha o que esperar: com o cache de shader do Godot vazio (o
	/// de toda bancada) a thread principal espera a compilacao no primeiro uso sem luz, e com o driver frio a pipeline e
	/// montada do zero -- a da gemea iluminada so custa assim. Fora disso o defeito inteiro sao poucos milissegundos, e o
	/// quadro sai como numero: quem reprova ai e a contagem. O do embate sai sempre como numero: o custo dele e so de
	/// tela (14 a 20 ms com o driver frio), e o quadro inteiro fica na beira do teto.
	/// </summary>
	private Papel PapelDoAvulso(Avulso qual, bool comLuz)
	{
		if (_semEnsaio != null || qual is Avulso.Nebulosa or Avulso.Planeta or Avulso.EstouroNoEspaco) return Papel.Nota;
		if (DefeitoQueReprova(AtoDoAvulso(qual)) == null) return Papel.Regua;
		if (qual == Avulso.Embate) return Papel.Nota;
		bool frio = Array.IndexOf(_shadersFrios, ShaderDoAvulso(qual)) >= 0;
		return (comLuz ? frio : frio || _shadersEmDiscoNoComeco == 0) ? Papel.Injetado : Papel.Nota;
	}

	/// <summary>
	/// UM PRIMEIRO USO CAIU NESTE QUADRO: vira evento (a perna do tempo), entra na lista dos primeiros desenhos (a das
	/// pipelines e do desenho) e o item dele e conferido no fim do quadro.
	///
	/// O ESTOURO NO ESPACO NAO ENTRA NA LISTA: e o controle -- o quad dele e o do estouro no mundo (os gestos 2), e as
	/// pipelines ja nasceram la, com o conserto e sem ele. Quem o cobra e o <see cref="RelatarOsAvulsos"/>.
	///
	/// (2026-11-19, o pedido 238) O MARROM DO TEMPO PARADO TAMBEM NAO: ele nao tem ato no ensaio do lobby, de proposito -- medido, o
	/// primeiro uso dele nao engasga --, e a pipeline dele nasce aqui. Dele so o quadro e regua.
	/// </summary>
	private void AnotarOAvulso(Avulso qual, bool naMemoriaAntes)
	{
		bool comLuz = _avulsosComLuz;
		string oque = NomeDoAvulso(qual) + (comLuz ? ", COM LUZ em cima do corpo (a gemea iluminada)" : ", sem luz");
		AtoDoEnsaio ato = AtoDoAvulso(qual);
		Evento("AVULSO: " + oque, PapelDoAvulso(qual, comLuz), DefeitoQueReprova(ato) ?? "");
		if (qual is not (Avulso.EstouroNoEspaco or Avulso.TempoParado)) _primeirosDesenhos.Add((_quadros.Count, "AVULSO -- " + oque, ato));
		// (o planeta pode entrar na tela ate tres quadros depois de nascer; os outros estao nela no quadro do gesto)
		_usosAConferir.Add((_usosAvulsos.Count, qual == Avulso.Planeta ? 3 : 0));
		_usosAvulsos.Add((qual, comLuz, _quadros.Count, naMemoriaAntes, false, ""));
	}

	/// <summary>O item de tela que carrega o shader de cada uso -- procurado no quadro do uso.</summary>
	private CanvasItem? ItemDoAvulso(Avulso qual, World mundo, GameClient cli) => qual switch
	{
		Avulso.Gota => mundo.GetNodeOrNull<CanvasItem>("GotaNaTela/Gota"),
		Avulso.Estouro => mundo.FindChild("Estouro", true, false) as CanvasItem,
		Avulso.Nebulosa => mundo.CorpoDeTeste(cli.LocalId)?.GetNodeOrNull<CanvasItem>("Nebulosa/Quad"),
		Avulso.Nevoa => mundo.GetNodeOrNull<CanvasItem>(CaminhoDaNevoa),
		Avulso.Embate => GetTree().Root.FindChild("ClashQte", true, false)?.FindChildren("*", "ColorRect", true, false) is [CanvasItem fundo, ..] ? fundo : null,
		Avulso.Planeta => PlanetaMaisPerto(mundo)?.GetNodeOrNull<CanvasItem>("Icone"),
		Avulso.ChamaDivina => mundo.CorpoDeTeste(cli.LocalId)?.GetNodeOrNull<CanvasItem>("Carga/Chama/Quad"),
		Avulso.Coluna => CenaDoCorpoLocal(mundo, cli)?.GetNodeOrNull<CanvasItem>("ColunaDeLuz"),
		Avulso.Branco => CenaDoCorpoLocal(mundo, cli)?.GetNodeOrNull<CanvasItem>("BrancoDaEstreia"),
		Avulso.Galaxia => CenaDoCorpoLocal(mundo, cli)?.GetNodeOrNull<CanvasItem>("Galaxia"),
		Avulso.Fogo => CenaDoCorpoLocal(mundo, cli)?.GetNodeOrNull<CanvasItem>("FogoEmVolta"),
		Avulso.TempoParado => mundo.GetNodeOrNull<CanvasItem>("TempoParado/Tela/Marrom"),
		Avulso.Arvore => _arvoreDoGesto is { } a && IsInstanceValid(a.Camada) ? a.Camada : null,
		Avulso.Sol or Avulso.DeathBall => mundo.SupernovaDeTeste(cli.LocalId)?.GetNodeOrNull<CanvasItem>("Sol"),
		Avulso.EsferaRosa => mundo.SupernovaDeTeste(cli.LocalId)?.GetNodeOrNull<CanvasItem>("EsferaRosa"),
		_ => PlanetaMaisPerto(mundo)?.GetNodeOrNull<CanvasItem>("Estouro"),
	};

	/// <summary>
	/// O ITEM TEM PEDACO DENTRO DA TELA? O de uma camada de interface (`CanvasLayer`) mora no espaco da tela; o do mundo,
	/// no da camera -- a mesma conta do `RiscoNaTela`.
	/// </summary>
	private static bool ItemNaTela(CanvasItem item)
	{
		if (item.GetViewport() is not { } tela) return false;
		Rect2 r = item switch
		{
			Control c => c.GetGlobalRect(),
			Sprite2D s => s.GetGlobalTransform() * s.GetRect(),
			// (2026-11-20, o pedido 239) as esferas do ultimato: a folha animada (o quadro em cartaz, centrado) e a esfera rosa (o diametro dela)
			AnimatedSprite2D a when a.SpriteFrames?.GetFrameTexture(a.Animation, a.Frame) is { } quadro =>
				a.GetGlobalTransform() * new Rect2(-quadro.GetSize() / 2, quadro.GetSize()),
			EsferaRosaDoKid e => new Rect2(e.GlobalPosition - Vector2.One * (e.Diametro / 2), Vector2.One * e.Diametro),
			_ => new Rect2(),
		};
		if (r.Size.X <= 0 || r.Size.Y <= 0) return false;

		for (Node? pai = item.GetParent(); pai != null; pai = pai.GetParent())
			if (pai is CanvasLayer) return tela.GetVisibleRect().Intersects(r);

		return NaTelaDoMundo(tela, r);
	}

	/// <summary>Um retangulo do MUNDO tem pedaco dentro do que a camera mostra?</summary>
	private static bool NaTelaDoMundo(Viewport tela, Rect2 r)
	{
		Camera2D? camera = tela.GetCamera2D();
		Vector2 mundo = camera != null ? tela.GetVisibleRect().Size / camera.Zoom : tela.GetVisibleRect().Size;
		Vector2 centro = camera?.GetScreenCenterPosition() ?? mundo * 0.5f;
		return new Rect2(centro - mundo * 0.5f, mundo).Intersects(r);
	}

	/// <summary>
	/// A escuta do embate, a luz e os cinco defeitos saem: o evento e do cliente e os defeitos sao campos ESTATICOS de
	/// producao -- os dois sobrevivem a este node.
	/// </summary>
	private void SoltarOsAvulsos()
	{
		Aquecimento.SemEnsaioDaGotaDeTeste = false;
		Aquecimento.SemEnsaioDaNevoaDeTeste = false;
		Aquecimento.SemEnsaioDaNebulosaDeTeste = false;
		Aquecimento.SemEnsaioDoEmbateDeTeste = false;
		Aquecimento.SemEnsaioDoPlanetaDeTeste = false;
		Aquecimento.SemEnsaioDaChamaDivinaDeTeste = false;
		World.TetoDeNascimentosDeTeste = -1;   // (2026-11-23, o pedido 242) o botao da fila de nascimento: a leva sem fila, a fila parada
		ApagarALuzAvulsa();
		// (o grupo do desfile que a rodada largou no meio: os figurantes sao do servidor, e ficariam no mundo)
		if (_figurantes.Count > 0 && Jandirus.Server.GameServer.Instance is { Running: true } srv) srv.PalcoCorpos_Tirar(_figurantes.Select(f => f.Id));
		_figurantes = [];
		if (!_ouvindoOEmbate) return;
		_ouvindoOEmbate = false;
		if (C is { } cli) cli.ClashComecou -= AoComecarOEmbateAvulso;
	}

	// =====================================================================
	// AS CONTAS
	// =====================================================================
	private string LinhaDoAvulso(int q) =>
		$"script {ScriptMs(q) - ColetorNoScript(q),5:0.0} | preparo {Partido(q + 1).Preparo,5:0.0} | tela {Partido(q + 2).Tela,5:0.0} | quadro inteiro {TotalLiquido(q),5:0.0} ms"
		+ $" | pipelines 2D +{_quadros[q + 1].Canvas - _quadros[q].Canvas}"
		+ (ColetorNoQuadro(q) > 0.05 ? $" | coletor {ColetorNoQuadro(q):0.0}" : "");

	/// <summary>
	/// (2026-11-21, o pedido 240) AS REGUAS DA CHEGADA EM GRUPO, um bloco por grupo do desfile -- ver `_chegadaPorQuadro` e o cabecalho do
	/// arquivo. O primeiro quadro medido e o que o gancho do fim do quadro anotou quando a conta de corpos da tela do cliente subiu com o
	/// grupo no palco; a fila adiada e a textura de um quadro saem da leitura do quadro SEGUINTE (e nele que o carimbo e a conta do
	/// renderizador ja viram o que aquele quadro deixou), o preparo tambem, e a tela da de dois quadros depois -- como em todo avulso.
	///
	/// (2026-11-23, o pedido 242) A CHEGADA E UMA FAIXA DE QUADROS, do primeiro nascimento do grupo ao ultimo: com a fila de nascimento o
	/// grupo de mais de quatro nasce quatro por quadro. As reguas de tempo do 240 valem em CADA quadro da faixa (o que se cobra e o pior),
	/// agora em todos os grupos; nas levas grandes o quadro do MEIO cabe no teto da chegada; e ha tres reguas novas por grupo -- quatro por
	/// quadro em quadros seguidos, os mais perto primeiro, uma linha de log por leva. A leva do meio do Frost chega com a fila DESLIGADA:
	/// nela a dos quatro por quadro e a da ordem tem de reprovar, e os tempos dela sao a medida do ANTES.
	/// </summary>
	private void RelatarAsChegadas()
	{
		var medidas = new List<(string Nome, int N, bool SemFila, int Quadros, double PiorQuadro, double PiorScript, double ScriptDoMeio)>();
		for (int g = 0; g < _chegadas.Count && g < _desfile.Count; g++)
		{
			(int posto, int q, int fecho, int juntos, int texturas, int comRaios, int comNebulosa, int[] ids, int[] nosDosCorpos, float[] distancias, bool semFila) = _chegadas[g];
			string nome = _desfile[g].Nome;
			int n = _desfile[g].Postos;
			if (q < 0 || q + 2 >= _quadros.Count)
			{
				Conferir(false, $"a CHEGADA, {nome}: os figurantes entraram na tela do cliente antes de o grupo fechar, e a corrida gravou os dois quadros seguintes");
				continue;
			}

			// (2026-11-23, o pedido 242) OS QUADROS DA CHEGADA: do primeiro nascimento do grupo (o quadro `q`) ao ultimo quadro, ate o fecho, em que
			// algum corpo nasceu
			int ultimo = q;
			for (int f = q; f <= fecho && f + 2 < _quadros.Count; f++) if (NascidosNo(f) > 0) ultimo = f;
			int[] quadros = [.. Enumerable.Range(q, ultimo - q + 1)];
			int[] porQuadro = [.. quadros.Select(f => NascidosNo(f))];
			string levas = string.Join("+", porQuadro);
			string rotulo = _quadros[q].Marcas;
			Conferir(porQuadro.Sum() == n && juntos == porQuadro[0] && rotulo.Contains("corpo novo na zona"),
			         $"(montagem) a CHEGADA, {nome}: os {n} figurantes nascem na tela do cliente antes de o grupo fechar, e o primeiro quadro da chegada e o que o gancho do arquivo "
			       + $"principal rotulou `corpo novo na zona` ({porQuadro.Sum()} de {n} em {quadros.Length} quadro(s): {levas}; o rotulo do primeiro: {(rotulo.Length > 0 ? rotulo : "nenhum")})");

			// A FILA DE NASCIMENTO: no maximo quatro por quadro, em quadros seguidos, os mais perto primeiro -- a ordem e a das linhas de log
			int[] comFila = [.. Enumerable.Repeat(PorQuadroNaFila, n / PorQuadroNaFila), .. Enumerable.Repeat(n % PorQuadroNaFila, n % PorQuadroNaFila > 0 ? 1 : 0)];
			bool quatroPorQuadro = porQuadro.SequenceEqual(comFila);
			int[] ordem = [.. quadros.SelectMany(f => IdsDitosNo(f))];
			var distanciaDe = new Dictionary<int, float>();
			for (int i = 0; i < ids.Length && i < distancias.Length; i++) distanciaDe[ids[i]] = distancias[i];
			bool todosDitos = ordem.Length == n && ids.All(ordem.Contains) && distancias.Length == n && distancias.All(d => d >= 0f);
			// (2026-12-23, o pedido 481) POR QUADRO: os que nascem no mesmo quadro aparecem juntos, e a ordem entre eles nao chega a tela. A folha nova
			// se monta noutra thread, e a vez do mais perto as vezes sai no mesmo quadro, depois da de quem ja estava com a roupa pronta. Com a fila
			// desligada todos nascem num quadro so, e a mesma regua le a ordem deles de quatro em quatro.
			float maisLongeAteAqui = -1f;
			bool doMaisPerto = todosDitos;
			foreach (int[] vez in semFila ? ordem.Chunk(PorQuadroNaFila) : quadros.Select(f => IdsDitosNo(f)))
			{
				var doQuadro = vez.Select(id => distanciaDe.GetValueOrDefault(id, -1f)).ToList();
				if (doQuadro.Count == 0) continue;
				doMaisPerto &= doQuadro.Min() >= maisLongeAteAqui - FolgaDaOrdem;
				maisLongeAteAqui = Math.Max(maisLongeAteAqui, doQuadro.Max());
			}
			string comoNasceram = $"{levas}; com a fila sao {string.Join("+", comFila)}; a distancia de cada um ao corpo local, em px, na ordem em que nasceram: "
			                    + string.Join(" ", ordem.Select(id => distanciaDe.TryGetValue(id, out float d) ? d.ToString("0") : "?"));
			if (!semFila)
			{
				Conferir(quatroPorQuadro, $"a CHEGADA, {nome}: os corpos nascem no maximo {PorQuadroNaFila} por quadro, em quadros SEGUIDOS ({comoNasceram})");
				if (n > PorQuadroNaFila)
					Conferir(doMaisPerto, $"a CHEGADA, {nome}: os MAIS PERTO do corpo local nascem primeiro ({comoNasceram})");
				// O RETRATO PEQUENO NASCE COMO SEMPRE: dentro da chamada, na ordem em que o retrato traz os corpos (a do palco do servidor, que e
				// a dos ids dos figurantes), e nao na da fila. E a regua do corpo LOCAL na conta do retrato: o retrato de verdade sempre o
				// traz, e contado como "sem boneco" ele faria o grupo de quatro ir pela fila.
				else
					Conferir(todosDitos && ordem.SequenceEqual(ids),
					         $"a CHEGADA, {nome}: os corpos do retrato pequeno nascem na ordem do RETRATO, e nao na da fila ({comoNasceram})");
			}
			else
			{
				Conferir(n > 2 * PorQuadroNaFila, $"(montagem) o grupo que chega com a fila de nascimento desligada tem mais de {2 * PorQuadroNaFila} corpos ({n}: {nome})");
				Conferir(!quatroPorQuadro && quadros.Length == 1,
				         $"(defeito injetado: a fila de nascimento DESLIGADA -- o jogo de antes) a CHEGADA, {nome}: a mesma regua REPROVA -- os {n} nascem num quadro so ({comoNasceram})");
				Conferir(todosDitos && !doMaisPerto,
				         $"(defeito injetado) ...e a da ordem tambem: eles nascem na ordem do retrato, e nao do mais perto pro mais longe ({comoNasceram})");
			}

			// OS TEMPOS, em cada quadro da chegada: o que se cobra e o PIOR
			double fila = quadros.Max(f => FilaAdiadaMs(f)), menorFila = quadros.Min(f => FilaAdiadaMs(f)), preparo = quadros.Max(f => Partido(f + 1).Preparo),
			       quadro = quadros.Max(f => TotalLiquido(f)), script = quadros.Max(f => ScriptMs(f) - ColetorNoScript(f));
			long textura = ((long)ChegadaNo(ultimo + 1).TexturaMem - (long)ChegadaNo(q).TexturaMem) / 1024;
			string numeros = $"{n} corpo(s) em {quadros.Length} quadro(s) ({levas}); o PIOR quadro da chegada: script {script:0.0} ms | fila adiada {fila:0.0} | preparo {preparo:0.0}"
			               + $" | tela {quadros.Max(f => Partido(f + 2).Tela):0.0} | quadro inteiro {quadro:0.0} | textura {textura:+0;-0;0} KiB"
			               + $"; o quadro inteiro, quadro a quadro: {string.Join(" ", quadros.Select(f => TotalLiquido(f).ToString("0.0")))}"
			               + $"; o script, quadro a quadro: {string.Join(" ", quadros.Select(f => (ScriptMs(f) - ColetorNoScript(f)).ToString("0.0")))}";
			double quadroDoMeio = Mediana([.. quadros.Select(f => TotalLiquido(f))]);
			medidas.Add((nome, n, semFila, quadros.Length, quadro, script, Mediana([.. quadros.Select(f => ScriptMs(f) - ColetorNoScript(f))])));
			if (semFila) Nota($"a chegada, {nome}: a fila DESLIGADA, o jogo de antes -- os tempos sao so numero ({numeros})");
			else
			{
				Conferir(menorFila >= 0 && fila <= TetoForaDoScriptNaChegada,
				         $"a CHEGADA, {nome}: o que fica pra DEPOIS DOS SCRIPTS -- a fila de chamadas adiadas, sem o coletor -- custa menos de {TetoForaDoScriptNaChegada:0.0} ms em cada quadro da chegada ({numeros})");
				Conferir(preparo <= TetoForaDoScriptNaChegada,
				         $"a CHEGADA, {nome}: o PREPARO do desenho custa menos de {TetoForaDoScriptNaChegada:0.0} ms em cada quadro da chegada -- nenhuma textura de luz nova entra no atlas ({numeros})");
				Conferir(quadro <= _tetoDoQuadroDaBase,
				         $"a CHEGADA, {nome}: o QUADRO INTEIRO de cada quadro da chegada cabe no teto do quadro ({quadro:0.0} ms o pior, contra {_tetoDoQuadroDaBase:0.0}; {numeros})");
				// (2026-11-23, o pedido 242) ...E O QUADRO DO MEIO DAS LEVAS GRANDES CABE NO TETO DA CHEGADA, que e a metade daquele. No do MEIO, e
				// nao em cada um: o pior quadro de uma leva de dezoito e o quarto, o que leva o tique do servidor (nesta bancada ele roda no
				// mesmo processo: 10,2 a 11,1 ms nas rodadas `sc1` e `sc2`, contra 8,0 a 8,6 nos outros), e um quadro PARADO da base ja chega a
				// 16,7 ms de trabalho -- a regua justa em cada quadro reprovaria por acaso. E so nas levas grandes: e nelas que a chegada tem
				// quadros bastantes pra um meio, e e nelas que a fila muda o quadro (19,3 ms com os dezoito de uma vez).
				if (n > 2 * PorQuadroNaFila)
					Conferir(quadroDoMeio <= TetoDoQuadroDaChegada,
					         $"a CHEGADA, {nome}: o quadro inteiro do MEIO da chegada (a mediana dos {quadros.Length}) cabe no teto da chegada ({quadroDoMeio:0.0} ms contra {TetoDoQuadroDaChegada:0.0}; {numeros})");
			}
			// (2026-12-23, o pedido 481) A folha nova e montada quando o primeiro corpo a veste, e fica na prateleira pra todos: ela conta uma vez por
			// FOLHA, medida na criacao de cada textura. O que se cobra por corpo e o resto, com o mesmo teto de antes.
			long folhas = ChegadaNo(ultimo + 1).FolhasKiB - ChegadaNo(q).FolhasKiB;
			Conferir(textura - folhas <= (long)TexturaPorCorpoNaChegada * n,
			         $"a CHEGADA, {nome}: a memoria de textura do renderizador nao cresce mais que {TexturaPorCorpoNaChegada} KiB por corpo"
			       + $" (fora {folhas} KiB de folha nova; {numeros})");
			Conferir(texturas == 1,
			         $"a CHEGADA, {nome}: a luz da aura de todo figurante usa a MESMA textura do corpo local ({texturas} textura(s) distinta(s) nas {n + 1} auras)");
			// (2026-11-22, o pedido 241) O QUE CADA CORPO MONTA AO NASCER: nem o recheio dos raios, nem o da nebulosa, e no maximo 16 nodes
			Conferir(comRaios == 0,
			         $"a CHEGADA, {nome}: nenhum figurante nasce com o recheio dos RAIOS montado -- o emissor e os materiais so nascem quando a forma acende ({comRaios} de {n} com ele)");
			Conferir(comNebulosa == 0,
			         $"a CHEGADA, {nome}: nenhum figurante nasce com o recheio da NEBULOSA montado -- o quad e o material so nascem quando a nuvem acende ({comNebulosa} de {n} com ele)");
			// (2026-11-23) contados DEBAIXO DE CADA FIGURANTE, no fecho do grupo -- e nao pelo contador de nodes do processo inteiro, que sobe
			// e desce com qualquer node alheio que nasca ou morra nos quadros da chegada (ele continua na frase, como numero)
			int nos = ChegadaNo(ultimo).Nos - ChegadaNo(q - 1).Nos, objetos = ChegadaNo(ultimo).Objetos - ChegadaNo(q - 1).Objetos;
			int menosNos = nosDosCorpos.DefaultIfEmpty(999).Min(), maisNos = nosDosCorpos.DefaultIfEmpty(999).Max();
			Conferir(nosDosCorpos.Length == n && maisNos <= NosPorCorpoNaChegada,
			         $"(guarda) a CHEGADA, {nome}: cada corpo nasce com no maximo {NosPorCorpoNaChegada} nodes (contados debaixo de cada figurante no fecho do grupo: de {menosNos} a {maisNos};"
			       + $" nos quadros da chegada o processo inteiro ganhou {nos:+0;-0;0} nodes e {objetos:+0;-0;0} objetos do motor, {objetos / (double)n:0.0} objeto(s) por corpo)");
			// ...E UMA LINHA DE LOG POR LEVA DE NASCIMENTOS, com o id de cada um -- ouvida no log do motor (`OuvidoDoLog`), e nao contada ao lado do print
			int linhas = quadros.Sum(f => LinhasNo(f));
			bool umaPorLeva = quadros.All(f => LinhasNo(f) == 1 && IdsDitosNo(f).Length == NascidosNo(f));
			Conferir(umaPorLeva && todosDitos,
			         $"a CHEGADA, {nome}: os {n} corpos entram no log numa linha por LEVA de nascimentos, e nao numa por corpo, com o id de cada um ({linhas} linha(s) `campo de visao` "
			       + $"nos {quadros.Length} quadro(s) da chegada; {ids.Count(ordem.Contains)} de {n} ids nela(s))");
			int foraDaChegada = ChegadaNo(fecho).Linhas - ChegadaNo(posto - 1).Linhas - linhas;
			Conferir(foraDaChegada == 0,
			         $"a CHEGADA, {nome}: FORA dos quadros da chegada nenhuma linha `campo de visao` sai, do quadro em que o grupo e posto ao do fecho ({foraDaChegada} linha(s) a mais em {fecho - posto + 1} quadros)");

			// A MEMORIA DA ABA PEOPLE, do quadro em que o grupo foi posto ao do fecho: entre o fim do script de um quadro e o do seguinte cabem
			// a gravacao adiada do primeiro e as anotacoes do segundo -- uma gravacao, no maximo.
			int maisAnotadas = 0, maisGravadas = 0, anotadas = 0, gravadas = 0;
			for (int f = Math.Max(posto, _primeiroQuadroPartido + 1); f <= fecho && f - _primeiroQuadroPartido < _chegadaPorQuadro.Count; f++)
			{
				int a = ChegadaNo(f).Anotacoes - ChegadaNo(f - 1).Anotacoes, gr = ChegadaNo(f).Gravacoes - ChegadaNo(f - 1).Gravacoes;
				(maisAnotadas, maisGravadas, anotadas, gravadas) = (Math.Max(maisAnotadas, a), Math.Max(maisGravadas, gr), anotadas + a, gravadas + gr);
			}
			string memoria = $"{anotadas} aparencia(s) anotada(s), {maisAnotadas} no quadro mais cheio; {gravadas} gravacao(oes) do arquivo, {maisGravadas} no quadro que mais gravou";
			// (so numero) O QUADRO DAS APARENCIAS: o que mais anotou -- e nele que a gravacao por pessoa pesava no script
			for (int f = Math.Max(posto, _primeiroQuadroPartido + 1); f <= fecho && f + 1 < _quadros.Count && f - _primeiroQuadroPartido < _chegadaPorQuadro.Count; f++)
				if (maisAnotadas > 0 && ChegadaNo(f).Anotacoes - ChegadaNo(f - 1).Anotacoes == maisAnotadas)
				{
					Nota($"a chegada, {nome}: o quadro das APARENCIAS ({maisAnotadas} anotada(s) nele, "
					   + $"{(f == q ? "o mesmo do primeiro nascimento" : f < q ? $"{q - f} quadro(s) antes do primeiro nascimento" : $"{f - q} quadro(s) depois do primeiro nascimento")}): "
					   + $"script {ScriptMs(f) - ColetorNoScript(f):0.0} ms | fila adiada {FilaAdiadaMs(f):0.0} | quadro inteiro {TotalLiquido(f):0.0}");
					break;
				}
			// (so numero) A SAIDA: o primeiro quadro, do fecho em diante, em que a conta de corpos da tela do cliente cai
			int saida = -1;
			for (int f = fecho; saida < 0 && f < fecho + QuadrosAteASaida && f + 2 < _quadros.Count && f - _primeiroQuadroPartido < _chegadaPorQuadro.Count; f++)
				if (ChegadaNo(f).Remotos < ChegadaNo(f - 1).Remotos) saida = f;
			Nota(saida < 0 ? $"a chegada, {nome}: a rodada nao viu os figurantes sairem da tela do cliente em {QuadrosAteASaida} quadros depois do fecho"
			     : $"a chegada, {nome}: a SAIDA ({ChegadaNo(saida - 1).Remotos - ChegadaNo(saida).Remotos} corpo(s) saem da tela, {saida - fecho} quadro(s) depois do fecho): script "
			       + $"{ScriptMs(saida) - ColetorNoScript(saida):0.0} ms | fila adiada {FilaAdiadaMs(saida):0.0} | preparo {Partido(saida + 1).Preparo:0.0} | quadro inteiro "
			       + $"{TotalLiquido(saida):0.0} | textura {TexturaNovaKiB(saida):+0;-0;0} KiB");
			Conferir(maisAnotadas >= 2, $"(montagem) a CHEGADA, {nome}: as aparencias do grupo chegam juntas -- ha quadro com mais de uma anotada ({memoria})");
			Conferir(gravadas >= 1 && maisGravadas <= 1,
			         $"a CHEGADA, {nome}: a memoria da aba People (`VistosDeGente`) grava o arquivo UMA vez por quadro, e nao uma por pessoa ({memoria})");
		}

		// (2026-11-23, o pedido 242) O ANTES E O DEPOIS NA MESMA CORRIDA: a leva que chegou com a fila desligada contra as do mesmo tamanho que
		// chegaram com ela. Pelo SCRIPT, e nao pelo quadro inteiro: o quadro inteiro tem a espera do monitor dentro, e num monitor lento os
		// dezoito de uma vez caberiam nele. E pela MEDIANA dos quadros da chegada, e nao pelo pior: o pior de uma leva de dezoito e o quarto
		// quadro, e nele cai o tique do SERVIDOR, que nesta bancada (`--host`) roda no mesmo processo -- o retrato chega no quadro seguinte ao
		// do tique, e o tique seguinte cai tres quadros depois (medido na rodada `sc1`: 8,6 e 6,9 ms de script no quarto quadro das duas
		// levas com fila, contra 15,7 no quadro unico da leva sem ela). O pior fica na frase, como numero.
		(string Nome, int N, bool SemFila, int Quadros, double PiorQuadro, double PiorScript, double ScriptDoMeio) sem = medidas.Find(m => m.SemFila);
		if (sem.N > 0)
		{
			foreach ((string nome, int n, bool _, int quadros, double piorQuadro, double piorScript, double scriptDoMeio) in medidas.Where(m => !m.SemFila && m.N == sem.N))
				Conferir(scriptDoMeio < sem.PiorScript / 2,
				         $"a FILA, {nome}: o script de um quadro da chegada (a mediana dos {quadros}) custa menos da METADE do script do quadro em que os {sem.N} da leva sem fila "
				       + $"nascem juntos ({scriptDoMeio:0.0} ms contra {sem.PiorScript:0.0}; o pior script da chegada: {piorScript:0.0}; o quadro inteiro: {piorQuadro:0.0} ms o pior "
				       + $"de {quadros} quadros, contra {sem.PiorQuadro:0.0} num quadro so)");
		}
		else if (_chegadas.Count > 0)
			Conferir(false, "(montagem) um grupo do desfile chegou com a fila de nascimento desligada, pra servir de contra-exemplo e de medida do antes");

		if (_chegadas.Count > 0)
			Conferir(VistosDeGente.RacaNoDiscoDeTeste(NomeDaMarcaDaMemoria) == _marcaDaMemoria,
			         "(guarda do conserto) a memoria da aba People CHEGA AO DISCO: a marca que a bancada pos so na memoria, antes do desfile, esta no arquivo no fim da corrida "
			       + $"(no arquivo: `{VistosDeGente.RacaNoDiscoDeTeste(NomeDaMarcaDaMemoria) ?? "nada"}`; na memoria: `{_marcaDaMemoria}`)");
	}

	/// <summary>
	/// O FECHO DA RODADA (quem chama e o <see cref="Relatar"/>): as pernas que sao so dela -- o arquivo ja na memoria, o
	/// item na tela, o controle do estouro no espaco e a rodada ter chegado em cada quadro -- e a tabela, com o quadro
	/// de cada uso e o seguinte partidos. (A perna das pipelines e do desenho ja saiu com os primeiros desenhos, e a do
	/// tempo com os eventos.) E, desde 2026-11-19, as dos gestos novos: a fila do lobby segurando os shaders das estreias divinas e
	/// as folhas de bicho, o numero do tempo parado e o zoologico. E, desde 2026-11-20, as do pedido 239: a fila segurando o shader
	/// do vento, as folhas das esferas e as de corpo, as duas montagens da arvore, o desfile grupo a grupo, a guarda do elenco e a
	/// porta das folhas nas esferas do ultimato.
	/// E, desde 2026-11-21, as do pedido 240: a chegada de cada grupo do desfile (<see cref="RelatarAsChegadas"/>).
	/// </summary>
	private void RelatarOsAvulsos()
	{
		if (_raiosComLuz) Nota("`--raioscomluz` junto: a luz dela acende antes da primeira passada, e os usos \"sem luz\" desta corrida sairam iluminados");

		// ---- O ARQUIVO JA NA MEMORIA: os quatro shaders que o jogo lia do disco na hora do primeiro uso ----
		foreach (Avulso qual in new[] { Avulso.Gota, Avulso.Estouro, Avulso.Nevoa, Avulso.Planeta })
		{
			string caminho = ShaderDoAvulso(qual);
			bool tinha = _avulsoNaMemoria.GetValueOrDefault(caminho);
			string oque = $"o `{caminho.GetFile()}` ja estava na memoria antes do primeiro gesto da rodada -- veio do lobby, numa thread, e a thread principal nao le o arquivo no meio do jogo";
			string achado = tinha ? "`ResourceLoader.HasCached` disse SIM" : "`ResourceLoader.HasCached` disse NAO: quem le o arquivo e o primeiro uso";
			string? defeito = DefeitoQueReprova(AtoDoAvulso(qual));
			if (_semEnsaio != null) Nota($"{oque}: {achado} (nesta rodada o aquecimento nao e o do jogo)");
			else if (defeito != null) Conferir(!tinha, $"(defeito injetado: {defeito}) a mesma regua REPROVA: {oque} ({achado})");
			else Conferir(tinha, $"{oque} ({achado})");
		}
		if (_carregadosPraOSal.Count > 0)
			Nota($"depois do fato de partida a bancada carregou {_carregadosPraOSal.Count} shader(s) pra o sal do driver frio entrar ({string.Join(", ", _carregadosPraOSal.Select(s => s.ResourcePath.GetFile()))}): a leitura deles nao esta no quadro medido");

		// ---- A RODADA CHEGOU EM CADA QUADRO: quem nao chegou num gesto fecharia sem ter cobrado nada dele ----
		foreach ((Avulso qual, bool comLuz) in new[]
				 {
					 (Avulso.Gota, false), (Avulso.Estouro, false), (Avulso.Nebulosa, false), (Avulso.Nevoa, false),
					 (Avulso.Gota, true), (Avulso.Estouro, true), (Avulso.Nebulosa, true), (Avulso.Nevoa, true),
					 (Avulso.Embate, false),
					 (Avulso.Coluna, false), (Avulso.Branco, false), (Avulso.Galaxia, false), (Avulso.Fogo, false), (Avulso.TempoParado, false),
					 (Avulso.Arvore, false), (Avulso.Arvore, true), (Avulso.Sol, false), (Avulso.DeathBall, false), (Avulso.EsferaRosa, false),
					 (Avulso.Planeta, false), (Avulso.Planeta, true), (Avulso.EstouroNoEspaco, true),
					 (Avulso.ChamaDivina, true), (Avulso.ChamaDivina, false),
				 })
			if (!_usosAvulsos.Exists(u => u.Qual == qual && u.ComLuz == comLuz))
				Conferir(false, $"a rodada chegou no quadro de: {NomeDoAvulso(qual)}{(comLuz ? ", com luz" : ", sem luz")}");

		// ---- (2026-11-19, o pedido 238) A FILA DO LOBBY SEGURA os quatro shaders das estreias divinas e as folhas de bicho ----
		// `Aquecimento.SeguraDeTeste`, e nao o cache do Godot: quem carrega o arquivo por fora (o ato do ensaio) tambem o deixa no cache
		// por um tempo, e so a fila o segura ate o fim do processo.
		if (_semEnsaio != null)
			Nota("a fila do lobby segura os shaders das estreias divinas e as folhas de bicho: nao conferido (nesta rodada o aquecimento nao e o do jogo)");
		else
		{
			AFilaDoLobbySegura("os quatro shaders das estreias divinas (a coluna, o branco, a galaxia e o fogo)",
							   new[] { Avulso.Coluna, Avulso.Branco, Avulso.Galaxia, Avulso.Fogo }.Select(ShaderDoAvulso),
							   "nenhum volta do disco no beat que o acende");
			AFilaDoLobbySegura("as folhas de bicho", FolhasDeBicho(), "o primeiro bicho de cada especie nao le a folha do disco");
			// (2026-11-20, o pedido 239) ...e o shader do vento, as duas folhas das esferas do ultimato, e as de corpo de fora do catalogo (as
			// do desfile, menos as do grupo de controle, que sao do catalogo de aparencia)
			AFilaDoLobbySegura("os arquivos do vento nas copas (o `VentoNaCopa.gdshader`)", [VentoNaVegetacao.CaminhoDoShader],
							   "o ensaio do lobby desenha o tile de vegetacao antes de a primeira arvore entrar na tela");
			AFilaDoLobbySegura("as duas folhas das esferas do ultimato (a do sol e a da Death Ball)",
							   [SupernovaDesenhada.FolhaDoSol, SupernovaDesenhada.FolhaDaDeathBall], "a esfera que o chefe ergue nao le a folha do disco");
			if (_desfile.Count > 1)
				AFilaDoLobbySegura("as folhas de corpo de fora do catalogo (as do desfile)", _desfile.Skip(1).SelectMany(d => d.Folhas).Distinct(),
								   "o primeiro corpo de cada uma nao le a folha do disco");
		}

		// ---- (2026-11-19, o pedido 238) O MARROM DO TEMPO PARADO: na perna das pipelines, so numero ----
		if (_usosAvulsos.FindIndex(u => u.Qual == Avulso.TempoParado) is >= 0 and int tempoParado && _usosAvulsos[tempoParado].Quadro + 2 < _quadros.Count)
		{
			int q = _usosAvulsos[tempoParado].Quadro;
			Nota("o MARROM do tempo parado nao tem ato no ensaio do lobby, e a pipeline dele nasce no primeiro tempo parado do processo: "
				 + $"{_quadros[q + 2].Canvas - _quadros[q].Canvas} pipeline(s) 2D e um quadro inteiro de {TotalLiquido(q):0.0} ms nesta corrida. Medido em 2026-11-19, duas "
				 + "corridas de cada: 8,4 e 9,8 ms com o driver de video quente, 17,7 e 19,1 com ele frio, contra um teto de 26,6 -- nao engasga, e por "
				 + "isso ficou sem ensaio. A regua dele e a do quadro (\"custa um quadro normal\"), que reprova no dia em que isso mudar");
		}

		// ---- (2026-11-19, o pedido 238) O ZOOLOGICO: a thread principal nao espera pela folha de bicho nenhum ----
		if (_esperaDoZoo < 0) Conferir(false, "a rodada chegou no gesto do ZOOLOGICO (um bicho de cada especie em volta do corpo)");
		else
		{
			int especies = Jandirus.Core.Npc.Animais.Folhas.Length;
			Conferir(_zoo.Count == especies && _bichosVestidos == especies,
					 $"o ZOOLOGICO apareceu inteiro na tela do cliente, cada bicho vestido da folha da especie dele ({_bichosVestidos} vestido(s) de {_zoo.Count} "
				   + $"que o servidor pos; as especies sao {especies})");
			string medida = $"esperou {_esperaDoZoo:0.0} ms contra {EsperaPorFolhas:0.0}; {_folhasDeBichoFrias} das {especies} folhas fora da memoria antes do gesto";
			// SO COM `--semfauna` A ESPERA E REGUA: com a fauna ligada os bichos do planeta ja vestiram a folha da especie deles antes do
			// gesto, e a espera medida e so a das folhas que faltavam -- passaria com o defeito.
			if (_semEnsaio != null) Nota($"o zoologico: a thread principal {medida} (nesta rodada o aquecimento nao e o do jogo)");
			else if (!Tem("--semfauna")) Nota($"o zoologico: a thread principal {medida} (sem `--semfauna` na linha a fauna do planeta veste bicho antes do gesto: so numero)");
			else Conferir(_esperaDoZoo <= EsperaPorFolhas, NaHora481() +
						  $"um bicho de cada especie aparece ao lado do corpo, e a thread principal NAO ESPERA pela folha de nenhum ({medida})");
		}

		// ---- (2026-11-20, o pedido 239) A ARVORE: as duas montagens que fazem os quadros dela provarem alguma coisa ----
		if (_arvoreVista)
		{
			Conferir(!_arvoreAntesDaHora, "(montagem) nenhuma arvore entrou na tela antes do gesto dela, do preparo da rodada em diante: o quadro medido e o do primeiro tile de vegetacao que ela desenha"
										  + $" (vigiadas as {_arvores.Count} celula(s) de vegetacao a ate {RaioDasArvores} celulas do campo da bancada)");
			if (_usosAvulsos.Exists(u => u.Qual == Avulso.Arvore && u.ComLuz))
				Conferir(_arvoreDebaixoDaLuz, "(montagem) ha arvore na tela dentro do retangulo da luz da bancada quando ela acende: o quadro com luz desenha a gemea iluminada do tile");
		}

		// ---- (2026-11-20, o pedido 239) O DESFILE: a thread principal nao espera pela folha de corpo nenhum ----
		if (_gruposDoDesfile.Length == 0 || _desfile.Count < _gruposDoDesfile.Length)
			Conferir(false, $"a rodada fechou todos os grupos do DESFILE (os corpos de folha propria em volta do corpo): fechou {_desfile.Count} de {_gruposDoDesfile.Length}");
		for (int g = 0; g < _desfile.Count; g++)
		{
			(string nome, string[] folhas, int postos, int vestidos, double espera, string[] frias) = _desfile[g];
			string medida = $"esperou {espera:0.0} ms contra {EsperaPorFolhas:0.0}; {frias.Length} das {folhas.Length} folha(s) fora da memoria antes do gesto"
							+ (frias.Length > 0 ? $": {string.Join(", ", frias.Select(c => c.GetFile()))}" : "");
			Conferir(postos > 0 && vestidos == postos,
					 $"o DESFILE, {nome}: os figurantes aparecem na tela do cliente, cada um vestido da folha dele ({vestidos} vestido(s) de {postos} que o servidor pos)");
			// O PRIMEIRO GRUPO E O CONTROLE: dois humanos de corpo de catalogo. A espera dele e a das folhas de catalogo que todo figurante
			// puxa, e que a bancada (um login de um segundo) nunca traz do lobby -- so numero.
			if (g == 0) Nota($"o desfile, {nome}: a thread principal {medida}");
			else if (_semEnsaio != null) Nota($"o desfile, {nome}: a thread principal {medida} (nesta rodada o aquecimento nao e o do jogo)");
			else Conferir(espera <= EsperaPorFolhas, $"o DESFILE, {nome}: a thread principal NAO ESPERA pela folha de nenhum ({medida})");
		}
		if (_desfile.Count > 1) ConferirOElencoDoDesfile();
		RelatarAsChegadas();
		RelatarOsControlesDoRecheio();
		RelatarOsControlesDaFila();

		// ---- (2026-11-20, o pedido 239) O PALCO SEM POVO: a espera por folha medida no zoologico e no desfile e so a dos corpos do palco ----
		if (_zonaVazia)
			Conferir(_alheiosNoPalco == 0 && _voltaramPraZona == 0,
					 "(montagem) a zona foi esvaziada antes do zoologico e ficou vazia ate o fim do desfile -- nenhum corpo alheio entrou na tela do cliente com um grupo no "
				   + $"palco, e a limpeza repetida no fim nao achou ninguem: a espera por folha medida e so a dos corpos do palco ({_sairamDaZona} corpo(s) sairam na "
				   + $"primeira limpeza; {_alheiosNoPalco} alheio(s) nos grupos; {_voltaramPraZona} na limpeza do fim)");

		// ---- (2026-11-20, o pedido 239) AS ESFERAS DO ULTIMATO: a folha entra pela porta de toda folha, e a thread principal nao a espera ----
		if (_usosAvulsos.Exists(u => u.Qual == Avulso.EsferaRosa))
		{
			Conferir(_folhasDoUltimatoPelaPorta == 2,
					 "as duas folhas das esferas do ultimato entram pela porta de toda folha do cliente (`FolhasPresas`), que as segura pelo resto do processo "
				   + $"({_folhasDoUltimatoPelaPorta} folha(s) entraram nela nos tres gestos; sao 2 -- a do sol, e a da Death Ball, que a esfera rosa repete)");
			string medida = $"esperou {_esperaDoUltimato:0.0} ms contra {EsperaPorFolhas:0.0}";
			// (a espera so e regua com as duas folhas passando pela porta: e ela quem cronometra a carga)
			if (_semEnsaio != null) Nota($"as esferas do ultimato: a thread principal {medida} (nesta rodada o aquecimento nao e o do jogo)");
			else if (_folhasDoUltimatoPelaPorta < 2) Nota($"as esferas do ultimato: a porta das folhas {medida} -- mas nao foi por ela que as folhas entraram, e ela nao viu a carga");
			else Conferir(_esperaDoUltimato <= EsperaPorFolhas, $"o chefe ergue a esfera do ultimato, e a thread principal NAO ESPERA pela folha de nenhuma das tres ({medida})");
		}

		// ---- O ITEM NA TELA ----
		var fora = _usosAvulsos.Where(u => !u.NaTela).Select(u => $"{u.Qual}{(u.ComLuz ? " com luz" : "")} ({u.Nota})").ToList();
		Conferir(fora.Count == 0, $"o item de cada um dos {_usosAvulsos.Count} usos estava NA TELA no quadro dele -- fora dela, ou invisivel, o motor nao o desenha, e a regua passaria sem provar nada"
								  + (fora.Count > 0 ? $" ({fora.Count} fora: {string.Join("; ", fora)})" : ""));

		if (_planetaVisto)
			Nota((_noiteNoEspaco < 0 ? "a rodada nao chegou no ultimo gesto do espaco, e a escuridao de la nao foi lida"
					 : $"no espaco, com a zona assentada, a escuridao vale {_escuridaoNoEspaco:0.00} e a forca da noite {_noiteNoEspaco:0.00} (`Iluminacao.ForcaDaNoite`): "
					   + (_noiteNoEspaco > 0.01f ? "HA luz de efeito la (a aura de uma forma, um tiro de ki), e ela alcanca o disco de um planeta que esteja perto" : "nao ha luz de efeito la"))
				 + $" | quando o planeta apareceu a cobertura de carregamento {(_coberturaNoPlaneta ? "ESTAVA no ar" : "nao estava no ar")}");

		Nota("OS AVULSOS, QUADRO A QUADRO -- o SCRIPT, e o desenho partido em PREPARO (os recursos sujos do quadro: e onde a thread principal espera um shader"
			 + " que ainda esta compilando) e TELA (o desenho da janela: e onde a pipeline e montada); `q0` e o quadro do uso, `q+1` o seguinte:");
		foreach ((Avulso qual, bool comLuz, int q, bool antes, bool naTela, string nota) in _usosAvulsos)
		{
			if (q + 4 >= _quadros.Count) { Conferir(false, $"{NomeDoAvulso(qual)}: a corrida gravou os 4 quadros seguintes"); continue; }
			ulong nascidas = _quadros[q + 2].Canvas - _quadros[q].Canvas;
			double desenho = Math.Max(DesenhoMs(q + 1), DesenhoMs(q + 2));

			// O CONTROLE: o estouro do planeta no espaco e o mesmo quad do estouro no mundo. Vale com o conserto e sem ele.
			if (qual == Avulso.EstouroNoEspaco)
				Conferir(nascidas == 0, "o estouro do planeta no ESPACO usa as mesmas pipelines do estouro no MUNDO (os gestos 2 ja as montaram, ou o ensaio): nenhuma nasce no quadro dele"
										+ $" ({nascidas} nascida(s) nele e no seguinte; o desenho custou {desenho:0.0} ms)");

			_linhas.Add($"           AVULSO {qual}{(comLuz ? " COM LUZ" : " sem luz")}: {nascidas} pipeline(s) 2D nele e no seguinte; desenho {desenho:0.0} ms; quadro inteiro {Math.Max(TotalLiquido(q), TotalLiquido(q + 1)):0.0} ms"
						+ $" | shader na memoria antes? {(antes ? "sim" : "NAO")} | item na tela? {(naTela ? "sim" : "NAO")}{(nota.Length > 0 ? $" ({nota})" : "")}");
			_linhas.Add("               q0   " + LinhaDoAvulso(q));
			_linhas.Add("               q+1  " + LinhaDoAvulso(q + 1));
		}
	}
}

/// <summary>
/// (2026-11-22, o pedido 241) O OUVIDO DO LOG: um registrador posto no log do motor (`OS.AddLogger`) que guarda as linhas `entrou no meu campo
/// de visao` do jeito que elas SAEM -- e o que a bancada conta. Um contador escrito ao lado do `GD.Print` contaria o contador: a linha a
/// mais, a linha a menos e a lista que nunca esvazia passariam por ele. O motor pode chamar daqui de outra thread; ele so enfileira.
/// </summary>
public partial class OuvidoDoLog : Logger
{
	public readonly System.Collections.Concurrent.ConcurrentQueue<string> CampoDeVisao = new();

	public override void _LogMessage(string message, bool error)
	{
		if (!error && message.StartsWith("[world] entrou no meu campo de visao", StringComparison.Ordinal)) CampoDeVisao.Enqueue(message);
	}
}
