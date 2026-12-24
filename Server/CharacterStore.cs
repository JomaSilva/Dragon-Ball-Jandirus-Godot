using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Jandirus.Core.Appearance;
using Jandirus.Core.Stats;
using Jandirus.Core.World;

namespace Jandirus.Server;

/// <summary>
/// O CORPO LARGADO de quem estava na meditacao profunda quando o save foi escrito: onde ele esta e como ele
/// esta. Ver <see cref="CharacterSave.Transe"/>.
/// </summary>
public sealed class TranseSalvo
{
    public string Zona = "";
    public byte ZonaTipo;
    public ulong ZonaSeed;
    public float X, Y;

    /// <summary>Vida e "esta decepado" por membro, no formato do `CharacterSave.Membros`.</summary>
    public Dictionary<string, double[]> Membros = [];

    public double Ki, Vigor;
    public bool Morto;
}

/// <summary>
/// (2026-10-30, o pedido 180) A COPIA DO HOSPEDEIRO PERMANENTE de quem saiu do jogo dentro dela -- o Neo Tuffle volta DENTRO dela. O resto
/// do save e o corpo DELE (como a posse o guarda); este bloco e o da copia que ele dirige: a ficha, os membros, a raca, a classe, as tecnicas
/// e as formas dela, e o que o mundo ve (o nome, a raca, o genero e a cara do hospede). Ver <see cref="CharacterSave.Hospedeiro"/>.
/// </summary>
public sealed class HospedeiroSalvo
{
    public DisfarceG12 Corpo = new();
    public string Raca = "", Classe = "";

    /// <summary>A conta do hospede: a tech dele responde ao Tuffle dentro da copia (`EDaContaDona`).</summary>
    public string ContaDoHospede = "";

    public Fighter Ficha = new();

    /// <summary>No formato do `CharacterSave.Membros`.</summary>
    public Dictionary<string, double[]> Membros = [];

    public List<string> Skills = [], SkillsEnsinadas = [], SkillsCompradas = [];
    public Dictionary<string, int> SkillsEscolhas = [];
    public Dictionary<string, Dictionary<string, double>> SkillsGanhos = [];
    public int MarcosTotais, MarcosLivres, MarcosPorBp;
    // (2026-12-15, o pedido 396) Ausente nos saves que misturavam saldo e compras do hospede com os da copia.
    public bool MarcosDaPosse;

    public Jandirus.Core.Forms.LimiaresPessoais? Limiares;
    public List<int> FormasDespertadas = [], FormasEstreadas = [], PortasCortadas = [];
    public Dictionary<string, double> Maestrias = [];
    public bool? GradesLigados, CPelasDivinas, CPeloMistico;

    /// <summary>(2026-12-24, o pedido 483) Os niveis das tecnicas da copia. Nulo no save de antes, que os misturava com os do proprio Tuffle.</summary>
    public Jandirus.Core.Skills.NivelSave? Niveis;
}

/// <summary>Tudo que sobrevive ao logout de um personagem.</summary>
public sealed class CharacterSave
{
    public Alma417 Alma417 = new();
    public string Nome = "";
    public string Raca = "";
    public string Planeta = "";
    public string Genero = "Male";
    public string Linhagem = "";
    public int Idade = 18;

    /// <summary>
    /// (2026-10-17) OS MESES DA IDADE -- ver `ServerPlayer.MesesDaIdade`. (2026-12-02, o pedido 281) E O CARIMBO DO RELOGIO DA IDADE e o
    /// relogio do sorteio da velhice -- ver `ServerPlayer.IdadeContadaAteMs` e `MsDeVelhice`. O save de antes do pedido 281 volta com zero
    /// e zero: a idade comeca a contar no primeiro login, com a que tem (o `MesDaIdade` do calendario que ele trazia e ignorado na leitura).
    /// </summary>
    public int MesesDaIdade;
    public long IdadeContadaAteMs;
    public long MsDeVelhice;

    /// <summary>
    /// (2026-10-18) O QUE FALTA DA HORA DE BEBE, em segundos de jogo -- ver `ServerPlayer.BebeRestanteS`. O save de antes volta com zero:
    /// ninguem que ja existia vira bebe.
    /// </summary>
    public double BebeRestanteS;

    /// <summary>
    /// A HISTORIA que o jogador escreveu na criacao. Sem efeito mecanico -- e identidade, e o verb
    /// `Backstory` do original existia justamente pra ela poder ser LIDA depois.
    /// </summary>
    public string Historia = "";

    /// <summary>
    /// O PORTE DO CORPO (Small/Medium/Large). Diferente da historia, este MEXE EM STAT e e
    /// permanente -- por isso e salvo: recalcular a ficha sem ele devolveria outro personagem.
    /// </summary>
    public string Porte = "Medium";

    /// <summary>O que o personagem carregava ao sair. Ver `Core.Items.Inventario`.</summary>
    public Jandirus.Core.Items.Inventario Mochila = new();

    /// <summary>
    /// ATE QUE VERSAO DA LISTA DE ITENS APOSENTADOS ESTA MOCHILA JA FOI LIMPA (`ItensAposentados.VersaoAtual`).
    /// Save de antes do campo chega com zero, e o login passa a limpeza inteira UMA vez (`ParaJogador`); dai em
    /// diante ele sai gravado na versao atual. Existe por causa do `Staff`, cujo id continua no catalogo como
    /// OUTRO item -- sem a versao, o cajado comprado depois seria confiscado a cada login. Mesmo padrao do
    /// <see cref="RazaoVersao"/>.
    /// </summary>
    public int ItensVersao;

    /// <summary>
    /// (2026-10-18) ATE QUE VERSAO DAS LISTAS DE CORPOS POR RACA ESTE VISUAL JA FOI ACERTADO (`VersaoDosCorpos`). Zero = save de antes das
    /// listas de 2026-10-18 -- em que o Androide nao tinha lista e caia no corpo padrao humano. O login acerta UMA vez (`ParaJogador`): o humano
    /// convertido no laboratorio guardava o indice da lista HUMANA, e a do Androide agora comeca pelo `GochekAndroid`. Mesmo padrao do
    /// <see cref="ItensVersao"/>.
    /// </summary>
    public int CorposVersao;

    /// <summary>
    /// (2026-10-18) A versao das listas de corpos que este servidor grava. Ver <see cref="CorposVersao"/>. (2026-10-19) 2: a lista de
    /// corpos do Frost Demon Mutante criado antes do `FormasDeFrost.Sanear` casar por degrau -- ver `ParaJogador`.
    /// </summary>
    public const int VersaoDosCorpos = 2;

    /// <summary>
    /// A versao de cada migracao, e nao a de agora: quem ja passou da 1 (o Androide acertado) NAO pode passar por ela de novo quando a
    /// versao do servidor sobe pra 2 -- o `Corpo += 1` dele andaria mais um.
    /// </summary>
    public const int VersaoDasListasPorRaca = 1, VersaoDaListaDoMutante = 2;

    /// <summary>
    /// (2026-10-18) ATE QUE VERSAO A INTELIGENCIA DA RACA JA ENTROU NESTA FICHA (`VersaoDaInteligencia`). Zero = save de antes, em que o `techmod`
    /// nascia 1 pra toda raca: o login soma a diferenca UMA vez (`GameServer.MigrarInteligencia`). Mesmo padrao do <see cref="CorposVersao"/> --
    /// so que quem a escreve no disco e o JOGADOR (`DeJogador` grava a dele), porque so o servidor de jogo tem o catalogo de racas pra migrar.
    /// </summary>
    public int InteligenciaVersao;

    /// <summary>(2026-10-18) A versao da inteligencia da raca que este servidor grava. Ver <see cref="InteligenciaVersao"/>.</summary>
    public const int VersaoDaInteligencia = 1;

    /// <summary>
    /// (2026-10-21) ATE QUE VERSAO O PODER DE LUTA DA RACA (o "Battle Power" do `races.json`, que vira o `BPMod`) JA FOI ACERTADO NESTA FICHA.
    /// Zero = save de antes do pedido do dono (Androide 2 -> 1,2; Majin 2,3 -> 1; Majin Corrompido 2,5 -> 1,3): o login troca a BASE uma vez
    /// (`GameServer.MigrarPoderDaRaca`), com o que a Saga do Majin e as skills somaram preservado. Mesmo padrao do <see cref="InteligenciaVersao"/>.
    /// </summary>
    public int PoderDaRacaVersao;

    /// <summary>(2026-10-21) A versao do poder de luta da raca que este servidor grava. Ver <see cref="PoderDaRacaVersao"/>.</summary>
    public const int VersaoDoPoderDaRaca = 1;

    public Appearance Visual = new();

    /// <summary>
    /// A ficha INTEIRA. Serializar o objeto todo em vez de listar campo a campo e deliberado:
    /// a lista manual e o lugar onde nasce o bug de "esqueci de salvar o X", que so aparece
    /// quando alguem perde progresso. Os campos derivados vao junto e sao recalculados no
    /// primeiro tick -- custa alguns bytes e economiza uma classe inteira de defeito.
    /// </summary>
    public Fighter Ficha = new();

    /// <summary>
    /// O CORPO em partes: nome do membro -> [vida, decepado].
    ///
    /// Vai a parte da ficha porque o corpo nao e do <see cref="Fighter"/> -- e do combate. E
    /// PRECISA persistir: deslogar com o braco quebrado nao pode ser a cura mais barata do
    /// jogo. Vazio (save antigo, ou personagem novo) = corpo inteiro.
    /// </summary>
    public Dictionary<string, double[]> Membros = [];

    /// <summary>
    /// O CORPO DE VERDADE DE QUEM FOI GRAVADO EM TRANSE (nulo no caso normal). O autosave pega quem esta dentro
    /// de uma mente, e os campos de cima descrevem o AVATAR -- a zona da mente, os membros feridos de mentira.
    /// Este bloco leva o endereco e o estado do corpo largado, e o login o aplica antes de ler qualquer coisa
    /// (`GameServer.TirarOSaveDoTranse`).
    /// </summary>
    public TranseSalvo? Transe;

    /// <summary>
    /// (2026-10-30, o pedido 180) A COPIA QUE O NEO TUFFLE DIRIGE, de quem foi gravado dentro do hospedeiro permanente (nulo no caso normal).
    /// Os campos de cima sao o corpo dele; o login monta esse corpo e o poe de volta dentro dela (`GameServer.RetomarOHospedeiro`).
    /// </summary>
    public HospedeiroSalvo? Hospedeiro;

    /// <summary>
    /// AS SKILLS APRENDIDAS, por typepath, e os marcos.
    ///
    /// Fora da ficha de proposito: skill nao e stat, e patrimonio de personagem -- e a lista
    /// e o que o jogador construiu escolhendo. Perder isso e perder a sessao inteira dele.
    /// </summary>
    public List<string> Skills = [];

    /// <summary>
    /// QUAIS DAS <see cref="Skills"/> ALGUEM ENSINOU A ELE -- o `wastaught` do DM
    /// (`teachable.dm:2`), que la e var do datum e viaja no savefile do mob junto com a skill.
    ///
    /// **E o unico jeito de "quem foi ensinado nao repassa" atravessar o logout.** Sem esta lista a
    /// marca some e a skill fica, ou seja: aprendeu de um mestre, deslogou, voltou podendo ensinar.
    /// A regra central do sistema viraria um deslogar.
    ///
    /// Subconjunto de <see cref="Skills"/> por construcao, e o leitor
    /// (<see cref="Jandirus.Core.Skills.SkillBook.CarregarEnsinadas"/>) descarta o que sobrar --
    /// save antigo chega com a lista vazia, que e a resposta certa: ninguem ainda foi ensinado.
    /// </summary>
    public List<string> SkillsEnsinadas = [];

    /// <summary>
    /// QUAIS DAS <see cref="Skills"/> ELE COMPROU COM MARCOS -- o `investedskills` do DM (`trees.dm:99-111`), que
    /// la mora na arvore e viaja no savefile junto com ela. **So estas devolvem marco ao ser esquecidas**: a
    /// herdada pela absorcao Namekuseijin, a que um admin deu e a que um degrau de nivel concedeu estao em
    /// <see cref="Skills"/> e nao aqui.
    ///
    /// ============================ NULO E SAVE ANTIGO; VAZIO E "NAO COMPROU NADA" ============================
    /// O campo nasceu em 2026-10-11. Save gravado antes disso chega com ele NULO, e o leitor
    /// (<see cref="Jandirus.Core.Skills.SkillBook.CarregarCompradas"/>) trata o nulo como "tudo o que esta no
    /// livro e ninguem ensinou foi comprado" -- a regra de reembolso que valia ate ali, pra ninguem perder o
    /// marco de uma compra que o save nao sabia descrever. Por isso o inicializador NAO e `[]`, ao contrario das
    /// irmas de cima: uma lista vazia aqui diria "este personagem nao comprou nada", e o save antigo perderia o
    /// reembolso inteiro, calado. Todo salvamento grava a lista (`DeJogador`), vazia que seja.
    /// ======================================================================================================
    /// </summary>
    public List<string>? SkillsCompradas;

    /// <summary>
    /// A CASA ESCOLHIDA nas skills de escolha unica (typepath -> 1, 2 ou 3). Uma skill no jogo
    /// inteiro usa isto -- a `Great Robotic Alliance` do Metamoriano (`meta.dm:104-125`), cujo
    /// `after_learn` abre um `input()` de tres casas exclusivas.
    ///
    /// **SEM PERSISTIR, A ESCOLHA MORRE NO LOGOUT** e o Metamoriano volta com a skill no livro e
    /// sem buff nenhum -- que e exatamente a falha silenciosa que o `wastaught` aqui do lado ja
    /// custou uma vez: a skill continua na lista, so o que ela VALE evapora. No DM o `chosen` e
    /// var do datum e viaja no savefile do mob junto com a skill.
    ///
    /// Save antigo chega vazio, que e a resposta certa: ninguem escolheu ainda, e o dono volta a
    /// ser perguntado.
    /// </summary>
    public Dictionary<string, int> SkillsEscolhas = [];

    /// <summary>
    /// O QUE CADA SKILL SOMOU NA FICHA AO SER COMPRADA (typepath -> campo -> quanto): o `storedBP` e o
    /// `hiddenpot` que o datum do DM guarda (Bodybuilding.dm:85-86) pra devolver no `before_forget`.
    /// Sem persistir, esquecer a One Hundred depois de um relog devolveria zero -- ou o login somaria
    /// o ganho de novo. Ver `Core.Skills.GanhoNaCompra`.
    /// </summary>
    public Dictionary<string, Dictionary<string, double>> SkillsGanhos = [];

    /// <summary>
    /// A VERSAO DO RAZAO DE BUFFS (`Ficha.BuffsDeSkill`/`FlagsDeSkill`/`MultsDeSkill`, `Niveis.Somados`).
    ///
    /// Ate a versao 1 o razao guardava campo que a ficha NAO TINHA: `KaiokenMastery=3` e `pitted=1`
    /// constavam como "ja aplicados" num lutador sem os campos. Quando os campos nasceram (este lote),
    /// o delta contra o razao dava zero e o buff nunca chegava em quem ja tinha a skill. Save com
    /// versao 0 passa por uma migracao UNICA no login (`GameServer.PrepararSkills`) que tira do razao
    /// os campos novos; a partir dai o razao so guarda o que pegou de verdade.
    /// </summary>
    public int RazaoVersao;

    /// <summary>O NIVEL de cada skill (e o que os degraus ja somaram). Ver NiveisDeSkill.</summary>
    public Jandirus.Core.Skills.NivelSave Niveis = new();

    /// <summary>
    /// QUEM ESTE PERSONAGEM CONHECE, e o que ele sente por cada um. Ver `Core.Social.Convivio`.
    ///
    /// PERSISTE PORQUE PERSISTE LA: no DM `known_contact_list`, `friendship`, `enmity` e `rivals`
    /// sao `mob/var` comuns (nao `tmp`) e o `mob/Write` nao filtra nada -- viajam no savefile do
    /// mob inteiro. O proprio `Friendship.dm:10` escreve *"persists in the save"*.
    ///
    /// E ha uma razao de jogo alem da fidelidade: a amizade e o que abre o SSJ1 (ver
    /// `GameServer.LutoNaVizinhanca`). Uma amizade que morresse no logout faria a porta do tronco
    /// Saiyajin depender de o amigo estar online -- ou seja, a mecanica emocional do jogo viraria
    /// um efeito colateral de quem entrou primeiro.
    /// </summary>
    public Jandirus.Core.Social.Convivio Social = new();

    /// <summary>
    /// O BP que ESTE personagem precisa pra cada forma. Sorteado no nascimento e nunca mais --
    /// e o `rand()` por classe do `statsaiyan.dm`, que faz o SSJ de cada um custar diferente.
    /// </summary>
    public Jandirus.Core.Forms.LimiaresPessoais Limiares = new();
    public int MarcosTotais, MarcosLivres;

    /// <summary>Quantos marcos o BP ja deu (`SkillBook.MarcosPorBp`). Zero em save antigo: a escada e retroativa.</summary>
    public int MarcosPorBp;

    /// <summary>
    /// A FORMA e a MAESTRIA de cada uma (chave = o id numerico da forma).
    ///
    /// Maestria e a coisa mais cara do jogo: so se ganha DENTRO da forma, gastando Ki, ~3h
    /// por forma. Perder isso num save e apagar semanas de alguem.
    /// </summary>
    public Dictionary<string, double> Maestrias = [];

    /// <summary>Formas LIBERADAS (o que os gates leem). Ver <see cref="Jandirus.Core.Forms.EstadoDeForma"/>.</summary>
    public List<int> FormasDespertadas = [];

    /// <summary>
    /// Formas cuja ESTREIA ja foi assistida -- e a outra metade do antigo `JaDespertou`.
    ///
    /// NULAVEL DE PROPOSITO, e e a unica coisa que separa "save de antes desta separacao" de
    /// "personagem que nunca se transformou": os dois teriam a lista vazia, e so o primeiro pode
    /// herdar as liberadas. Ver a migracao em `GameServer.cs`.
    /// </summary>
    public List<int>? FormasEstreadas;

    /// <summary>
    /// FORMAS QUE ESTE PERSONAGEM JA VIU ALGUEM USAR -- o `mst_seen_forms` do DM
    /// (`MasterStudent.dm:36`), que la e var comum do mob e por isso entra no savefile sozinha.
    ///
    /// E o pre-requisito da transformacao assistida: **o aluno tem que ter visto a forma**, ou o
    /// mestre tem que conhece-la. Guardado por <see cref="Jandirus.Core.Forms.FormaDef.IdRede"/>,
    /// no mesmo formato dos dois vizinhos de cima -- o DM guarda tambem DE QUEM se viu, e isso
    /// aqui e sabor: o portao le a existencia da chave.
    ///
    /// NAO CONFUNDIR COM `FormasEstreadas`: aquela e *"a MINHA estreia nesta forma ja rolou"* (o
    /// gate da cinematica), esta e *"eu vi OUTRA PESSOA nesta forma"*. Perguntas opostas, nomes
    /// parecidos -- este arquivo ja pagou uma vez por dois conceitos num nome so.
    /// </summary>
    public List<int> FormasVistas = [];

    /// <summary>
    /// OS CHEFES QUE ESTE PERSONAGEM JA VIU DE PERTO, por id de molde do `npcs.json`.
    ///
    /// E o pre-requisito da luta simulada na mente (*"enfrentar NPCS BOSS Q VC JA VIU ANTES"*), e
    /// nao ha nada disso no original -- la a dimensao mental so tem o proprio reflexo.
    ///
    /// POR ID DE MOLDE E NAO POR NOME: dois Freezas do mesmo molde sao a mesma lembranca, e o nome
    /// que o corpo carrega e sorteado. Molde que sumir do JSON continua na lista (o dono pode estar
    /// so renomeando uma saga) -- quem recusa e a convocacao, que pergunta ao catalogo.
    /// </summary>
    public List<string> ChefesVistos = [];

    /// <summary>
    /// AS ETAPAS VISTAS DE CADA CHEFE, uma linha por molde: "freeza_namek:0,2". O indice e o
    /// <c>PapelDeNpc.Estagio</c>. Lista vazia num save de antes deste campo: a carga da a etapa 1
    /// a todo chefe que ja estava em <see cref="ChefesVistos"/>.
    /// </summary>
    public List<string> EtapasDeChefe = [];

    /// <summary>
    /// AS PORTAS QUE UM MESTRE CORTOU PELA METADE. Ver
    /// <see cref="Jandirus.Core.Forms.EstadoDeForma.PortasCortadas"/> -- no DM isto e o `ssjat /= 2`
    /// gravado no proprio limiar; aqui o limiar sorteado no nascimento fica intacto e o que
    /// persiste e o corte.
    ///
    /// **Persistir e obrigatorio, nao enfeite**: sem esta linha o aluno desperta com o mestre,
    /// desloga, e volta sem conseguir reentrar na propria forma.
    /// </summary>
    public List<int> PortasCortadas = [];

    /// <summary>
    /// ATE QUANDO A RECARGA DE ENSINO DESTE MESTRE CORRE (relogio de parede, ms de Unix).
    ///
    /// PERSISTE porque no DM tambem persiste: `mst_teach_cd` (`MasterStudent.dm:37`) e var comum do
    /// mob, e o comentario de la diz em voz alta que *"relogar nao zera"*. Sem isso a recarga de 5
    /// minutos viraria "aperte alt+F4 entre um ensino e outro".
    ///
    /// UNIX MS E NAO O RELOGIO DO PROCESSO: o `NowMs()` do servidor ja e
    /// `DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()`, entao o prazo atravessa reboot do servidor
    /// sem virar um numero do passado (ou do futuro distante) por acidente.
    /// </summary>
    public long MestreRecargaAte;

    /// <summary>
    /// A DISCIPLINA DIVINA: 0 = nenhuma, 1 = Ultra Instinto, 2 = Poder da Destruicao.
    ///
    /// As tres coisas persistem no DM (`ui_learned`/`ui_prof_real`/`ui_prof` sao vars normais do
    /// mob) e aqui tambem. A ATUAL persiste junto da REAL de proposito: quem desloga com a precisao
    /// no chao volta com ela no chao -- deslogar nao pode ser um jeito de descansar o instinto.
    /// </summary>
    public int Disciplina;
    public double DiscReal, DiscAtual;

    /// <summary>
    /// ============================ O ALINHAMENTO MORAL -- e a metade do buraco que era o DISCO ============================
    /// **ESTE CAMPO FALTAVA, E A FALTA ERA INVISIVEL.** `ServerPlayer.Karma` existia, tinha tres
    /// leitores (os requisitos de nove cargos, a escolha de alvo das tarefas e o duelo de titulo) e
    /// nunca foi escrito aqui -- ou seja, o pouco que se ganhava em jogo morria no logout, calado.
    /// Ninguem ia ligar "o Guardiao me recusa" a "o save nao tem o campo".
    ///
    /// **NO ORIGINAL A PERSISTENCIA E DITA EM VOZ ALTA**, e o comentario existe porque ao lado dele
    /// ha tres campos que sao `tmp`: `karma = 0 //alinhamento moral (PERSISTENTE: sem tmp)`
    /// (`SkyNPCs.dm:100`). Os `tmp` vizinhos -- `pk_karma_taken`, `lastGateMsg` -- continuam fora
    /// daqui de proposito: eles descrevem UMA morte, e uma morte nao atravessa reinicio.
    ///
    /// `int` e nao `double`: a escala e de -100 a +100 em passos inteiros (5, 20, 30), e o DM nunca
    /// escreve fracao nela. Ver `Core/Social/Karma.cs`.
    /// ==================================================================================================================
    /// </summary>
    public int Karma;

    // onde estava quando saiu
    public string Zona = "Earth";

    /// <summary>
    /// O TIPO e a SEED da zona -- sem eles a `ZoneKey` nao se remonta.
    ///
    /// ============================ POR QUE O NOME NAO BASTA ============================
    /// Uma `ZoneKey` tem tres partes (tipo, nome, seed) e o save guardava so o nome. Na volta o
    /// servidor reconstruia com `ZoneKey.Premade(nome)`, o que quer dizer: quem deslogou num
    /// planeta GERADO voltava numa zona pre-feita de mesmo nome -- que nao existe no catalogo --,
    /// e quem deslogou no ESPACO voltava numa zona fantasma. Sem cena, sem colisao, sem chao.
    ///
    /// A seed importa tanto quanto o tipo: dois planetas gerados podem ter o mesmo nome e mundos
    /// completamente diferentes. Voltar sem ela e voltar pra outro planeta.
    /// =================================================================================
    /// </summary>
    public byte ZonaTipo;
    public ulong ZonaSeed;

    /// <summary>
    /// A SEMENTE DO BERCO -- de onde sai o planeta em que este corpo nasce e RENASCE.
    ///
    /// Ver <see cref="Jandirus.Core.Races.Bercos.SementeDoBerco"/>: **zero quer dizer "deriva"**, e
    /// e assim que o personagem criado antes desta regra ganha um berco sem ramo de migracao e sem
    /// flag de "ja escolheu" -- exatamente como a cor da aura fez. Quem nasce a partir de hoje leva
    /// o numero gravado, pra que o berco nao ande no dia em que existir um verb de renomear.
    ///
    /// NAO SE GUARDA O PLANETA, e isso e a regra e nao economia: o endereco `(Sx, Sy, K)` e o nome
    /// e a seed do mundo sao todos DERIVAVEIS desta semente mais a raca, a classe e a linhagem, que
    /// ja estao aqui do lado. Gravar o resultado seria uma segunda verdade sobre o mesmo lugar --
    /// e a pergunta "e se as duas divergirem?" nao tem resposta boa (ver o cabecalho do `Berco`).
    /// </summary>
    public ulong SeedDoBerco;

    /// <summary>
    /// O jogador pediu, na criacao, pra nascer num mundo qualquer perto de casa. Ver
    /// <see cref="Jandirus.Core.Races.CharacterDraft.PertoDeCasa"/>.
    ///
    /// PERSISTE PORQUE O RENASCIMENTO USA A MESMA FUNCAO DO NASCIMENTO: sem este bit no disco,
    /// quem escolheu o vizinho nasceria la e ressuscitaria no natal -- os dois caminhos sairiam da
    /// mesma funcao com argumentos diferentes, que e o jeito mais silencioso de a regra divergir.
    /// </summary>
    public bool PertoDeCasa;

    public float X, Y;

    public long CriadoEm, VistoEm;

    /// <summary>
    /// AS TECNICAS DE KI QUE ESTE PERSONAGEM INVENTOU (ate 10). Ver `Core.Skills.TecnicaCustomizada`.
    ///
    /// ============================ NULAVEL, E NO FIM, E ISSO E MEDIDO ============================
    /// No original elas persistem porque `mob/var/list/customattacks` nao e `tmp` e o `mob/Write`
    /// nao filtra nada -- viajam no savefile do mob. Aqui a mesma coisa precisa de um campo, e a
    /// forma dele nao e gosto: **campo NOVO, ANULAVEL, no FIM da classe e seguro**; o que apaga
    /// conta e mudar o TIPO de um item de lista que ja esta no disco (foi o que quase aconteceu com
    /// a cor de roupa -- ver o registro `dbclimax-port-cor-de-roupa`).
    ///
    /// Nulo quer dizer "save escrito antes disto existir", e ele cai no mesmo lugar que uma lista
    /// vazia: ninguem inventou tecnica nenhuma. Nao ha ramo de migracao, pela mesma razao da cor de
    /// aura e do berco -- os dois casos sao indistinguiveis E devem ser tratados igual.
    ///
    /// E ELA E GRAVADA EM `DeJogador`. Escrever o campo aqui e esquecer a linha de la e como os
    /// `Limiares` sumiram do disco por meses: o metodo monta o save do ZERO a cada `Persistir`, e
    /// campo nao escrito e campo apagado.
    /// ==========================================================================================
    /// </summary>
    public List<Jandirus.Core.Skills.TecnicaCustomizada>? Customizadas;

    // ============================ A SALA DO TEMPO ============================
    // Tres campos NOVOS, no FIM da classe e de tipo de VALOR -- a forma segura descrita no bloco
    // das `Customizadas` logo acima. Um save gravado antes disto existir chega com 0/false, e os
    // tres defaults sao exatamente a resposta certa pra "este personagem nunca entrou na sala":
    // nunca visitou, nao tem chave, nao esta preso. Nao ha ramo de migracao porque nao ha nada
    // que distinguir.
    //
    // O QUE CADA UM SEGURA, e o motivo de nenhum poder morrer no logout, esta em `ServerPlayer`
    // (`GameServer.cs`) e em `GameServer.SalaDoTempo.cs`.

    /// <summary>`htc_last_visit`: quando entrou na Sala do Tempo pela ultima vez (Unix ms).</summary>
    public long SalaUltimaEntrada;

    /// <summary>`permission`: a chave do Guardiao da Terra, boa por UMA entrada.</summary>
    public bool SalaAutorizada;

    /// <summary>Ficou preso na sala. Regra do dono (13.6c): relogar NAO solta.</summary>
    public bool SalaPreso;

    /// <summary>
    /// SELADO -- e ele vai pro DISCO porque no DM tambem vai.
    ///
    /// As seis variaveis do selo (`Sealing.dm:22-28`) **nao sao `tmp`**, e o `Login.dm:258` re-dispara
    /// o teste de fuga quando a pessoa entra. Deixar o selo so na memoria faria do logout a chave
    /// mestra de qualquer prisao do jogo -- e prisao com porta giratoria nao e prisao.
    ///
    /// NULO NUM SAVE ANTIGO E A RESPOSTA CERTA e nao precisa de migracao: quem nunca foi selado nao
    /// esta selado. O `Entrar` troca nulo por um selo vazio, que responde `Preso == false`.
    /// </summary>
    public Jandirus.Core.Combat.Selo? Selo;

    /// <summary>
    /// `htc_session_years`: quantos DIAS IN-GAME esta sessao ja gastou. O DM guarda isto no save
    /// pelo mesmo motivo, e escreve o motivo do lado ("relogar la dentro NAO zera a conta e
    /// re-ganha 2 anos"). Zero num save antigo = "sessao nenhuma", que e a resposta certa.
    /// </summary>
    public double SalaDiasDaSessao;

    // ============================ AS SALAS DE PLANETA (dono, 2026-10-11) ============================
    // Dois campos NOVOS, na forma segura das `Customizadas`: valor e anulavel, e o que um save antigo traz
    // (0 e nulo) e a resposta certa -- "a ultima sala em que ele entrou foi a da Terra" (a unica que existia) e
    // "ele nao esta em sessao numa sala de planeta". Nao ha ramo de migracao. Os dois sao GRAVADOS em `DeJogador`.

    /// <summary>
    /// Quantos anos por dia dilatava a sala da ULTIMA entrada (0 = save antigo = a da Terra, 1). Com o
    /// <see cref="SalaUltimaEntrada"/> ele e o relogio UNICO da recarga: `entrada + 24 h x dilatacao`.
    /// </summary>
    public double SalaDilatacao;

    /// <summary>
    /// A PORTA por onde ele entrou numa Sala do Tempo, enquanto a sessao esta aberta (nulo ou vazio = nenhuma): o nome
    /// do MUNDO numa sala de planeta (e pra la que ela o devolve; a seed e a da zona em que ele esta), ou
    /// `SalaDoTempo.PortaDaTerra` na do Templo. Save de antes de 2026-10-11 gravado DENTRO da Sala da Terra nao a tem:
    /// acorda la sem sessao (rende 1x, livre pra sair).
    /// </summary>
    public string? SalaPlaneta;

    /// <summary>
    /// A TECLA C DESTE PERSONAGEM PASSA PELOS GRADES DO SSJ1? Ver
    /// <see cref="Jandirus.Core.Forms.EstadoDeForma.GradesLigados"/> e o verb `graus`.
    ///
    /// ============================ CAMPO NOVO, ANULAVEL E NO FIM -- A FORMA SEGURA ============================
    /// A mesma receita das `Customizadas` la em cima, e pelo mesmo motivo: o que apaga conta e mudar
    /// o TIPO de um item de lista que ja esta no disco; campo novo no fim so chega ausente. Aqui o
    /// nulo AINDA por cima diz alguma coisa -- "este save e de antes do verb existir" --, e quem le
    /// (`GameServer.RestaurarFormaEDisciplina`) o traduz pra LIGADO, que e o comportamento que aquele
    /// personagem ja tinha ontem. Um `bool` cru chegaria `false` e teria DESLIGADO os grades de todo
    /// mundo do servidor calado, no primeiro login depois desta linha.
    /// =======================================================================================================
    ///
    /// E ELE E GRAVADO EM `DeJogador`: este arquivo ja explicou duas vezes (nas `Customizadas` e nos
    /// `Limiares`) que o metodo monta o save do ZERO e campo nao escrito e campo APAGADO.
    /// </summary>
    public bool? GradesLigados;

    /// <summary>
    /// (2026-10-23) O C DUPLO DESTE PERSONAGEM VAI PRIMEIRO PELAS FORMAS DIVINAS (`true`) OU PELAS MORTAIS (`false`)? Ver
    /// <see cref="Jandirus.Core.Forms.EstadoDeForma.CPelasDivinas"/> e o verb `divinas_c`. A receita do <see cref="GradesLigados"/> logo
    /// acima, pelos mesmos motivos: ANULAVEL (o nulo e "save de antes do botao", e o login o traduz pro lado de fabrica -- um `bool` cru
    /// chegaria `false` e mudaria o C de todo mundo que tem ki divino, calado) e GRAVADO em `DeJogador`.
    /// </summary>
    public bool? CPelasDivinas;

    /// <summary>
    /// (2026-10-29) O C DUPLO DESTE PERSONAGEM PASSA PELO POTENTIAL UNLEASHED? Ver <see cref="Jandirus.Core.Forms.EstadoDeForma.CPeloMistico"/> e o
    /// verb `mistico_c`. A receita do <see cref="CPelasDivinas"/>: anulavel (o nulo e "save de antes do botao") e gravado em `DeJogador`.
    /// </summary>
    public bool? CPeloMistico;

    /// <summary>
    /// (v0.3.0) O SCOUTER ESTAVA LIGADO na hora do save -- a copia em disco do bit `Poder.Scouter` de
    /// `ServerPlayer.PoderesConcedidos`, que nao vai pro disco. O dono: *"ao sair do server usando scouter, e dps entrar, o
    /// scouter e desequipado"*. No DM o `scouteron` e variavel do mob sem `tmp` (`Inventory.dm:155`) e viaja no save.
    /// Lido no `ParaJogador`; save antigo chega `false` e acorda desligado, como acordava.
    ///
    /// E ELE E GRAVADO EM `DeJogador` (campo nao escrito e campo apagado).
    /// </summary>
    public bool ScouterLigado;

    /// <summary>
    /// (v0.3.0) A ESCOLHA DO REFUGIO PELA TERRA -- a copia em disco de `ServerPlayer.RefugioNaTerra` (o ponto de encontro,
    /// pra quando o planeta natal nao existir). Save antigo chega `false`: a vizinhanca de casa, o padrao de sempre.
    ///
    /// E ELE E GRAVADO EM `DeJogador` (campo nao escrito e campo apagado).
    /// </summary>
    public bool RefugioNaTerra;

    /// <summary>
    /// (v0.3.0) A TELA DO REFUGIO JA FOI EMPURRADA nesta catastrofe -- a copia em disco de `ServerPlayer.RefugioPerguntado`
    /// (o dono: a pergunta aparece UMA vez, e mudar depois e pelo menu P). Save antigo chega `false`: pergunta uma vez mais.
    ///
    /// E ELE E GRAVADO EM `DeJogador` (campo nao escrito e campo apagado).
    /// </summary>
    public bool RefugioPerguntado;

    /// <summary>
    /// (2026-11-01, o pedido 216) OS KAIOSHINS QUE CAIRAM COM ESTE DEUS DA DESTRUICAO FORA DO JOGO -- os nomes, pro aviso urgente da
    /// entrada. Escrito pelo servidor no save de quem esta fora (`GameServer.VidaLigada.cs`), lido no login e NAO gravado em `DeJogador`:
    /// entregue uma vez, ele morre no proximo save, de proposito.
    /// </summary>
    public List<string>? KaioshinsQueCairam;

    /// <summary>
    /// (2026-11-01, o pedido 216) ...e a MORTE QUE ELE DEVE: o ultimo Kaioshin de jogador caiu com ele fora. Cobrada no login (se nenhum
    /// Kaioshin voltou a vida nesse meio tempo) e, como o de cima, nao gravada em `DeJogador`.
    /// </summary>
    public bool DeveAMorteDosKaioshins;

    /// <summary>
    /// (2026-12-11, o pedido 372) A CLASSE DESTE PERSONAGEM VEIO DO ADMIN: ele nasceu da garantia de classe rara (`admin_classe_rara`, gasta
    /// no `CreateChar`). O dono: *"por ser coisa de adm libera ter mais um lssj"* -- o Lendario e o Corrupted Majin marcados NAO ocupam a
    /// vaga unica do servidor (`GameServer.DonoDaClasseUnica`), e nada os veda. Escrito so pelo `CreateChar`
    /// (`GameServer.MarcarAClasseDoAdmin`); a copia viva e `ServerPlayer.ClasseRaraDoAdmin`, e o `DeJogador` a devolve ao disco. O save
    /// de antes do pedido abre sem a marca: o Lendario que o admin deu antes dele conta como natural.
    /// </summary>
    public bool ClasseRaraDoAdmin;

    // (2026-12-16, o pedido 412) O recibo do comercio acompanha a mesma gravacao do saldo e do estoque.
    public string? ReciboCidade412;
    public RegistroDeViagem417? Viagens417;
    public int Tregua412;
}

/// <summary>
/// Uma CONTA no servidor. Guarda a credencial e ate tres personagens.
///
/// O modelo e o do Project Zomboid, e foi decisao do dono: nao existe conta global -- em cada
/// servidor voce tem um perfil proprio, e nele cabem tres personagens. E tambem o que o BYOND
/// fazia (`Save/&lt;ckey&gt;/save1..3.dbcsav`).
/// </summary>
public sealed class AccountSave
{
    public string Conta = "";

    /// <summary>Sal e hash da senha. A senha em si NUNCA e gravada.</summary>
    public string Sal = "";
    public string Hash = "";

    public long CriadaEm, VistoEm;

    /// <summary>
    /// ESTA CONTA E DE ADMINISTRADOR.
    ///
    /// ============================ POR QUE NA CONTA, E NAO NO PERSONAGEM ============================
    /// O original amarra admin ao `ckey` -- a IDENTIDADE de quem joga -- e nao ao mob
    /// (`Admin_Check.dm`: `Admin1s.Add(trueckey)`, `world.SetConfig("APP/admin", "[ckey]", ...)`).
    /// Faz sentido: promover alguem e dizer "confio nesta PESSOA", e a pessoa tem tres personagens.
    /// Amarrar ao slot obrigaria a promover tres vezes e deixaria um buraco na hora em que ela
    /// criasse o quarto.
    ///
    /// Vai no arquivo da conta, ao lado do hash da senha, porque e a mesma coisa que ele guarda:
    /// quem e voce neste servidor. Assim promover alguem OFFLINE e so carregar, marcar e gravar.
    /// ==============================================================================================
    ///
    /// O HOST NAO PRECISA DISTO. Quem conecta da propria maquina do servidor ja entra admin por
    /// endereco (ver `GameServer.EhHost`) -- este campo e pra dar admin a OUTRA pessoa.
    /// </summary>
    public bool Admin;

    /// <summary>
    /// BANIDA: nao entra mais. O `Ban()` do original (`Punishments.dm`) guardava numa lista de
    /// ckeys em savefile; aqui mora na propria conta, que e onde a identidade ja esta.
    /// </summary>
    public bool Banida;
    public string MotivoDoBanimento = "";

    /// <summary>
    /// CALADA: nao fala em canal nenhum. O `Mute` do original.
    ///
    /// Mora aqui, e nao num conjunto em memoria, pelo mesmo motivo do banimento: a punicao tem que
    /// sobreviver ao reinicio do servidor. Com o mute so na RAM bastava o dono fechar o jogo (o que
    /// derruba o servidor no fluxo "Hospedar") pra o spammer voltar a falar -- e nem log ficava.
    /// Estando na conta, tambem da pra calar e descalar quem esta OFFLINE.
    /// </summary>
    public bool Calada;

    /// <summary>Os tres slots. Nulo = vazio.</summary>
    public CharacterSave?[] Slots = new CharacterSave?[AccountStore.Slots];

    /// <summary>
    /// (v0.3.0) O ECO DE UMA REENCARNACAO QUE AINDA NAO NASCEU: o proximo personagem criado nesta conta, em qualquer vaga,
    /// leva a fracao do poder de quem reencarnou. Nulo = nenhum. Ver <see cref="Reencarnacao"/>.
    /// </summary>
    public Reencarnacao? Reencarnacao;

    /// <summary>
    /// (v0.3.0) A RACA SORTEADA DE CADA VAGA VAZIA, no modo de racas aleatorias do servidor -- uma por vaga, nula na vaga
    /// ocupada e no modo padrao. Gravada na conta pra que sair e entrar nao sorteie de novo. Ver `GameServer.ModoDeRacas.cs`.
    /// </summary>
    public RacaSorteada?[] Sorteios = new RacaSorteada?[AccountStore.Slots];

    /// <summary>
    /// (2026-10-16) O PROXIMO PERSONAGEM DESTA CONTA NASCE COM A CLASSE MAIS RARA DA RACA -- o verb de admin `admin_classe_rara` (o
    /// dono: *"o proximo personagem criado por essa conta vai garantidamente ser da classe mais rara dessa raça, no modo aleatorio a
    /// raça vem aleatoria mas sempre da classe mais rara, e no modo q escolhe a raça a classe tb vem a mais rara"*). Gasto no
    /// nascimento que o aplicou (`GameServer.CreateChar`); uma raca sem classe rara nao o gasta. Ver `Birth.ClasseMaisRara`.
    /// </summary>
    public bool ProximaClasseRara;

    /// <summary>(v0.3.0) Quantos sorteios esta conta ja fez -- entra na semente, pra vaga esvaziada nao repetir o sorteio velho.</summary>
    public int SorteiosFeitos;

    /// <summary>
    /// (2026-10-19) A CLASSE DE FROST DEMON DE CADA VAGA VAZIA -- `"Frost Demon"` ou `"Mutant Frost Demon"` --, sorteada quando a
    /// lista de vagas sai e GRAVADA aqui pra que reabrir a criacao, sair ou reiniciar o servidor nao sorteie de novo. Nula = ainda
    /// nao sorteada; gasta quando um Frost Demon nasce na vaga. Ver `GameServer.ClasseDoFrost.cs`.
    /// </summary>
    public string?[] ClassesDoFrost = new string?[AccountStore.Slots];

    /// <summary>
    /// (2026-12-11, o pedido 371) OS INSTANTES DAS CRIACOES DE PERSONAGEM DA ULTIMA HORA (o `NowMs` de cada uma), que o limite de criacao
    /// conta -- o dono: *"cada conta pode so criar 3 personagens a cada 1hora"* (a nao ser o adm). Escrito so pelo `CreateChar`, no mesmo
    /// gravar da vaga; apagar um personagem nao tira nada daqui. A conta gravada antes deste pedido abre com a lista vazia. Ver
    /// `GameServer.CriacaoRecusada.cs`.
    /// </summary>
    public List<long> CriacoesRecentes = [];
}

/// <summary>(v0.3.0) O sorteio de uma vaga vazia: a raca e a sub-raca (Primal Saiyan, o cla do Namekuseijin; vazia nas outras).</summary>
public sealed class RacaSorteada
{
    public string Raca = "";
    public string Linhagem = "";
}

/// <summary>
/// (v0.3.0) O ECO DE UMA REENCARNACAO -- o `Reincarnator` do DM (`Reincarnation.dm:58-63`), guardado na CONTA (e nao na
/// sessao, como la) ate o proximo personagem nascer. Quem escreve e o Enma (`GameServer.EnmaReencarnar`); quem consome e
/// a criacao (`GameServer.AplicarOEcoDaReencarnacao`).
/// </summary>
public sealed class Reencarnacao
{
    /// <summary>Quem reencarnou -- so pro log.</summary>
    public string De = "";

    /// <summary>O BP BASE de quem reencarnou (o `oldBP`). (2026-10-26) Uma fracao dele SOMA no BP do novo (<see cref="BPDoNovo"/>).</summary>
    public double BPAntigo;

    /// <summary>A fracao do BP antigo que o novo leva (o `startBPMult`: 0,1 pelo Enma -- o `Reincarnation BP Limit Multiplier` do DU).</summary>
    public double Fracao;

    /// <summary>
    /// (2026-10-26) O BANCO DO POTENCIAL de quem reencarnou: vem inteiro com o novo -- no DU a reencarnacao e da MESMA pessoa e o banco
    /// dela (o `unusedPotential`) fica. Zero num eco gravado antes deste campo.
    /// </summary>
    public double BancoAntigo;

    /// <summary>O BP base que o novo GANHA por cima do da raca: `round(oldBP * startBPMult)` -- o `round` de um argumento do DM e o chao.</summary>
    public double BPDoNovo() => DmMath.Round(BPAntigo * Fracao);
}

/// <summary>
/// PERSISTENCIA POR SERVIDOR. Um arquivo JSON por conta, na pasta de dados do servidor.
///
/// SENHA: guardamos SAL + HASH (PBKDF2-SHA256, 100 mil rodadas). A senha em texto nunca toca
/// o disco nem o log. Nao e um sistema de contas serio -- e um cadeado pra ninguem entrar com
/// o personagem do outro, que e o que "login por servidor" precisa ser.
/// </summary>
public sealed class AccountStore(string pasta)
{
    public const int Slots = 3;

    private const int Rodadas = 100_000;
    private const int TamanhoHash = 32;
    private const int TamanhoSal = 16;

    private static readonly JsonSerializerOptions Opcoes = new()
    {
        IncludeFields = true,
        WriteIndented = true,
    };

    public string Pasta { get; } = pasta;

    private string Caminho(string conta) => Path.Combine(Pasta, Arquivo(conta) + ".json");

    /// <summary>
    /// Nome de arquivo seguro a partir do nome da conta. Sem isto, um nome com "../" ou ":"
    /// escreveria fora da pasta -- e o nome vem do cliente.
    ///
    /// PUBLICO porque a limpeza total precisa fazer a pergunta inversa ("este arquivo da pasta e a
    /// conta que ele diz ser?") pelo MESMO saneamento que gravou o nome. Uma segunda copia da regra
    /// responderia "sim" pra arquivos que este metodo nunca produziria.
    /// </summary>
    public static string NomeDeArquivo(string nome) => Arquivo(nome);

    private static string Arquivo(string nome)
    {
        var sb = new StringBuilder();
        foreach (char c in nome.Trim().ToLowerInvariant())
            sb.Append(char.IsLetterOrDigit(c) ? c : '_');
        string s = sb.ToString();
        return s.Length == 0 ? "sem_nome" : s;
    }

    public bool Existe(string conta) => File.Exists(Caminho(conta));

    /// <summary>
    /// DEFEITO INJETADO (bancada `--telacinzateste`): a carga da conta deixa o sorteio velho "Icer" como estava -- o jogo de antes, em
    /// que a vaga sorteada Frost Demon de uma conta de antes da v0.4.3 nunca nascia. Lido pelo <see cref="Carregar"/>. Falso em jogo, sempre.
    /// </summary>
    internal static bool SorteioVelhoFicaDeTeste;

    /// <summary>(2026-11-23, o pedido 244) O que o <see cref="Abrir"/> achou no disco.</summary>
    public enum Leitura { NaoExiste, Lida, Ilegivel }

    /// <summary>
    /// DEFEITO INJETADO (bancada `--loginteste`): o arquivo que nao abre como conta volta a ser "nao existe" -- o jogo de antes do pedido
    /// 244, em que o login fazia dele uma conta nova e gravava por cima. Lido pelo <see cref="Abrir"/>. Falso em jogo, sempre.
    /// </summary>
    internal static bool IlegivelViraNovaDeTeste;

    /// <summary>
    /// A CONTA OU NADA: nulo quando ela nao existe e TAMBEM quando o arquivo dela nao abre. Quem precisa separar os dois casos -- o login,
    /// que cria a conta que nao existe -- pergunta ao <see cref="Abrir"/>.
    /// </summary>
    public AccountSave? Carregar(string conta)
    {
        if (Abrir(conta, out AccountSave? a, out string porque) == Leitura.Ilegivel)
            Console.Error.WriteLine($"[store] conta ilegivel '{conta}': {porque}");
        return a;
    }

    /// <summary>
    /// (2026-11-23, o pedido 244) ABRE A CONTA E DIZ O QUE ACHOU: ela nao existe, foi lida (sai em <paramref name="a"/>) ou o arquivo
    /// existe e NAO ABRE COMO CONTA (o motivo sai em <paramref name="porque"/>) -- JSON cortado ou quebrado, arquivo vazio, `null`,
    /// erro do disco na leitura.
    ///
    /// SAO TRES RESPOSTAS porque o <see cref="Carregar"/> devolve nulo nas duas ruins, e o login lia nulo como "conta nova": a conta de
    /// arquivo ilegivel nascia de novo, com a senha de quem chegou, e era gravada por cima da antiga (medido em 2026-11-23 na
    /// `--loginteste`, com o defeito ligado: um arquivo de 16.580 bytes cortado pela metade virou uma conta nova de 562). Ver
    /// `GameServer.PortaDoLogin.cs`.
    /// </summary>
    public Leitura Abrir(string conta, out AccountSave? a, out string porque) => AbrirOArquivo(Caminho(conta), out a, out porque);

    /// <summary>
    /// (2026-11-24, o pedido 246) O `Abrir`, PELO CAMINHO DO ARQUIVO -- o miolo dele, sem mudar uma linha. Existe pras listas de contas
    /// (<see cref="Todas(out List{ArquivoIlegivel})"/>): elas tem o arquivo na mao, e nao um nome de conta, e precisam do MESMO juizo
    /// de "nao abre como conta" que o login e os comandos de admin usam -- com um segundo juizo a lista marcaria um arquivo que o
    /// comando chama de conta, ou o contrario.
    /// </summary>
    private Leitura AbrirOArquivo(string p, out AccountSave? a, out string porque)
    {
        a = null;
        porque = "";
        if (!File.Exists(p)) return Leitura.NaoExiste;
        try
        {
            a = JsonSerializer.Deserialize<AccountSave>(File.ReadAllText(p), Opcoes);
            if (a == null) throw new JsonException("o arquivo traz `null` no lugar de uma conta");
            // save de uma versao com menos slots nao pode explodir na primeira indexacao
            if (a.Slots.Length < Slots) Array.Resize(ref a.Slots, Slots);
            // (v0.3.0) nem a de antes dos sorteios de vaga (o modo de racas aleatorias)
            a.Sorteios ??= new RacaSorteada?[Slots];
            if (a.Sorteios.Length < Slots) Array.Resize(ref a.Sorteios, Slots);
            // (2026-10-23) ...e o sorteio gravado antes da v0.4.3 ("Icer", a chave velha do Frost Demon) volta com o nome de agora, como o
            // personagem salvo volta no `ParaJogador`. Sem isto a vaga sorteada Frost Demon era recusada SEMPRE ("raca nao pertence a esse
            // planeta": `SorteioDeRaca.PlanetaDaRaca("Icer")` e vazio) -- e o jogador caia na tela cinza da criacao, sem raca pra trocar.
            foreach (RacaSorteada? s in a.Sorteios)
                if (s != null && !SorteioVelhoFicaDeTeste) s.Raca = Jandirus.Core.Races.FormasDeFrost.Canonica(s.Raca);
            return Leitura.Lida;
        }
        catch (Exception e)
        {
            // save corrompido nao pode virar conta nova por cima da antiga: e a terceira resposta, e o login a recusa
            a = null;
            porque = e.Message;
            return IlegivelViraNovaDeTeste ? Leitura.NaoExiste : Leitura.Ilegivel;
        }
    }

    /// <summary>
    /// DEFEITO INJETADO (bancada `--loginteste`): pra quem administra, o arquivo que nao abre como conta volta a ser "nao existe" -- o
    /// jogo de antes do pedido 245, em que o `--admin`, o terminal e o painel respondiam "ainda nao existe" e "nao achei conta". Lido
    /// pelo <see cref="AbrirSeForNomeDeConta"/>. Falso em jogo, sempre.
    /// </summary>
    internal static bool IlegivelSomeDoAdminDeTeste;

    /// <summary>
    /// (2026-11-24, o pedido 245) O <see cref="Abrir"/> DE QUEM ADMINISTRA -- o `--admin`, o terminal do servidor e o painel, direto ou
    /// pelo `Achar`. Eles liam o nulo do <see cref="Carregar"/> e diziam "a conta ainda nao existe" e "nao achei conta" pra conta de
    /// arquivo ilegivel, mandando o dono a um login que e recusado; por aqui a terceira resposta chega a eles.
    ///
    /// A DIFERENCA PRO `Abrir` E O NOME RESERVADO: `mundo`, `naves`... caem num arquivo do servidor que existe e nunca foi conta. Chamar
    /// esse arquivo de conta ilegivel mandaria o dono restaurar ou APAGAR o mundo -- pra quem administra, esse nome nao e de conta
    /// nenhuma. (O login recusa o nome reservado antes de perguntar.)
    /// </summary>
    public Leitura AbrirSeForNomeDeConta(string conta, out AccountSave? a, out string porque)
    {
        a = null;
        porque = "";
        if (NomeReservado(conta)) return Leitura.NaoExiste;
        Leitura achada = Abrir(conta, out a, out porque);
        return achada == Leitura.Ilegivel && IlegivelSomeDoAdminDeTeste ? Leitura.NaoExiste : achada;
    }

    /// <summary>
    /// Grava. Escreve num temporario e RENOMEIA por cima: se o processo cair no meio, a conta
    /// antiga continua inteira em vez de virar um arquivo pela metade.
    /// </summary>
    public void Gravar(AccountSave a)
    {
        if (GravarEstouraDeTeste) throw new IOException("disco de bancada: a gravacao falhou");
        Directory.CreateDirectory(Pasta);
        string destino = Caminho(a.Conta);
        string tmp = destino + ".tmp";
        long t0 = CronometroDeTeste ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
        string json = JsonSerializer.Serialize(a, Opcoes);
        long t1 = CronometroDeTeste ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
        File.WriteAllText(tmp, json, new UTF8Encoding(false));
        File.Move(tmp, destino, overwrite: true);
        ContasGravadas++;
        if (CustoAMaisPorContaDeTeste > 0)
        {
            long ate = System.Diagnostics.Stopwatch.GetTimestamp() + (long)(CustoAMaisPorContaDeTeste * System.Diagnostics.Stopwatch.Frequency / 1000.0);
            while (System.Diagnostics.Stopwatch.GetTimestamp() < ate) Thread.SpinWait(64);
        }
        if (CronometroDeTeste)
        {
            PassosSerializandoDeTeste += t1 - t0;
            PassosNoDiscoDeTeste += System.Diagnostics.Stopwatch.GetTimestamp() - t1;
            BytesGravadosDeTeste += json.Length;
        }
    }

    /// <summary>
    /// (2026-11-23, o pedido 243) QUANTAS CONTAS ESTE PROCESSO JA GRAVOU, por qualquer loja. E o que deixa a regua do tique
    /// (`GameServer.Perf.cs`) e a bancada de carga dizerem quantas gravacoes cairam dentro de UM tique.
    /// </summary>
    internal static int ContasGravadas;

    /// <summary>
    /// O CRONOMETRO DA BANCADA DE CARGA (`--cargateste`): ligado, cada <see cref="Gravar"/> soma quanto custou escrever o JSON
    /// (<see cref="PassosSerializandoDeTeste"/>) e quanto custou o disco (<see cref="PassosNoDiscoDeTeste"/>), em passos do
    /// `Stopwatch`, e o tamanho do texto. Desligado em jogo, sempre.
    /// </summary>
    internal static bool CronometroDeTeste;

    /// <summary>
    /// O DISCO QUE FALHA, da bancada de carga: ligado, todo <see cref="Gravar"/> estoura antes de escrever. E como ela prova que a
    /// gravacao da fila e o fim de um login nao derrubam o tique nem deixam o jogador sem resposta. Falso em jogo, sempre.
    /// </summary>
    internal static bool GravarEstouraDeTeste;

    /// <summary>
    /// O DISCO LENTO SIMULADO da bancada de carga: quantos ms A MAIS cada <see cref="Gravar"/> custa (uma espera ocupada, depois de
    /// gravar). E como a bancada mostra, numa maquina rapida, o que a gravacao de todos no mesmo tique faz num servidor de disco ou
    /// processador lentos. Zero em jogo, sempre.
    /// </summary>
    internal static double CustoAMaisPorContaDeTeste;
    internal static long PassosSerializandoDeTeste, PassosNoDiscoDeTeste, BytesGravadosDeTeste;

    /// <summary>
    /// OS ARQUIVOS DA PASTA QUE NAO SAO CONTA -- e esta lista **nao e escrita a mao**.
    ///
    /// ============================ POR QUE ISTO PRECISA EXISTIR ============================
    /// A pasta de saves guarda mais do que contas: o `mundo.json` (as construcoes de pe) mora ali
    /// tambem, e ele e um ARRAY -- ler como <see cref="AccountSave"/> estoura no parser.
    ///
    /// Isso ficou invisivel enquanto ninguem varria a pasta: `Carregar` sempre foi chamado com um
    /// nome de conta conhecido. Assim que o painel de admin passou a LISTAR tudo, cada abertura
    /// dele cuspia tres linhas de "conta ilegivel" no console -- e um erro que aparece toda hora
    /// e um erro que ninguem le mais, inclusive os de verdade.
    /// ======================================================================================
    ///
    /// ============================ ELA ERA UMA LISTA A MAO, E JA TINHA APODRECIDO ============================
    /// Ate aqui os quatro nomes estavam cravados neste arquivo. Tres sistemas nasceram depois e
    /// ninguem lembrou de voltar: `conquista.json`, `naves.json` e `missoes-de-cargo.json` ficaram de
    /// fora. O resultado media-se: `Todas()` tentava ler a lista de naves (um ARRAY) como conta e
    /// cuspia "conta ilegivel" a cada abertura do painel de admin -- exatamente o ruido que o
    /// paragrafo acima jura ter resolvido --, e `Quantas()` inflava a contagem de contas do boot em
    /// tres. Pior: `NomeReservado` tambem le desta lista, entao **"naves" e "conquista" eram nomes de
    /// conta alcancaveis** (o saneamento so mata o hifen), e quem logasse com um deles gravaria a
    /// propria conta por cima da frota, ou dos dominios, do servidor inteiro.
    ///
    /// Agora quem preenche e o REGISTRO DOS SISTEMAS DO MUNDO (`GameServer.Limpeza.cs`): o mesmo
    /// lugar onde um sistema declara o que ele persiste. Um arquivo novo entra aqui no dia em que
    /// entra la, sem ninguem lembrar de nada -- e a bancada `--wipeteste` reprova quando alguem
    /// grava na pasta sem se declarar.
    /// ====================================================================================================
    /// </summary>
    private static readonly HashSet<string> NaoSaoContas = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// "ESTE ARQUIVO E MEU, E NAO E CONTA." Chamado pelo registro dos sistemas do mundo, no boot.
    ///
    /// Idempotente de proposito: o registro roda uma vez por processo, mas as bancadas sobem o
    /// servidor mais de uma vez e uma segunda inscricao nao pode virar erro.
    /// </summary>
    public static void ReservarArquivo(string arquivo)
    {
        if (arquivo.Length > 0) NaoSaoContas.Add(arquivo);
    }

    /// <summary>Os nomes reservados hoje. Existe pra bancada conferir o que o registro inscreveu.</summary>
    public static IReadOnlyCollection<string> ArquivosReservados => NaoSaoContas;

    private static bool EhArquivoDeConta(string caminho) =>
        !NaoSaoContas.Contains(Path.GetFileName(caminho));

    /// <summary>
    /// ESTE NOME DE CONTA COLIDE COM UM ARQUIVO DO SERVIDOR?
    ///
    /// O arquivo de uma conta e o nome dela saneado + ".json", na MESMA pasta em que o mundo mora.
    /// Ou seja: a conta "mundo" -- ou "Mundo", ou "MUNDO" -- aponta pro `mundo.json`. Quem logasse
    /// com esse nome faria o servidor gravar uma conta por cima das construcoes de todo mundo.
    ///
    /// Confere pela forma SANEADA, e nao pelo texto cru, porque e ela que vira caminho.
    ///
    /// ============================ O QUE O SANEAMENTO FAZ, E O QUE ELE **NAO** FAZ ============================
    /// Ele TROCA cada caractere que nao e letra nem digito por '_', **um por um**. Ele nao apaga e
    /// nao junta: "mu ndo" vira `mu_ndo.json`, que e um arquivo diferente e inofensivo.
    ///
    /// Esta linha ja disse o contrario ("troca tudo por '_' e junta"), e a diferenca importa porque e
    /// dela que sai a conclusao de que o hifen protege o `planetas-mortos.json` e o
    /// `missoes-de-cargo.json`: um nome de conta nunca produz um hifen, entao esses dois sao
    /// inalcancaveis por construcao. A afirmacao errada foi pega pela bancada `--wipeteste`, que
    /// tinha acreditado nela.
    /// ====================================================================================================
    /// </summary>
    public static bool NomeReservado(string conta) =>
        NaoSaoContas.Contains(Arquivo(conta) + ".json");

    private IEnumerable<string> ArquivosDeConta() =>
        Directory.Exists(Pasta) ? Directory.GetFiles(Pasta, "*.json").Where(EhArquivoDeConta) : [];

    /// <summary>
    /// TUDO O QUE ESTA NA PASTA, caminho cheio. Sem filtro nenhum -- inclusive `.txt`, `.log` e o
    /// `.tmp` orfao de uma escrita atomica interrompida.
    ///
    /// E o crivo da limpeza total e da bancada dela: as duas precisam ver o que EXISTE, e nao o que
    /// alguem se lembrou de listar. Um filtro aqui seria a lista a mao voltando pela porta dos
    /// fundos -- o arquivo que ninguem previu e justamente o que tem que aparecer.
    /// </summary>
    public IEnumerable<string> TodosOsArquivos() =>
        Directory.Exists(Pasta) ? Directory.GetFiles(Pasta) : [];

    public int Quantas() => ArquivosDeConta().Count();

    /// <summary>
    /// TODAS AS CONTAS DO SERVIDOR, lidas do disco.
    ///
    /// Existe pro painel de admin: promover alguem exige poder VER quem existe, inclusive quem
    /// nao esta online agora -- que e o caso normal (o dono do servidor promove um amigo que
    /// jogou ontem). Le a pasta inteira a cada chamada de proposito: sao dezenas de arquivos
    /// pequenos, e um cache aqui seria uma copia pra manter em sincronia com sete pontos de
    /// gravacao. So o painel chama, e so quando o admin abre a aba.
    /// </summary>
    public List<AccountSave> Todas() => Ler(trecho: null);

    /// <summary>
    /// (2026-11-24, o pedido 246) UM ARQUIVO DE CONTA DA PASTA QUE EXISTE E NAO ABRE COMO CONTA, como as listas de contas o mostram: o
    /// nome do arquivo sem o `.json` (o nome gravado DENTRO dele nao da pra ler) e o motivo.
    /// </summary>
    public readonly record struct ArquivoIlegivel(string Nome, string Porque);

    /// <summary>
    /// DEFEITO INJETADO (bancadas `--loginteste` e `--diagadmin`): as listas de contas voltam a so deixar de fora o arquivo que nao abre
    /// -- o jogo de antes do pedido 246, em que a conta ilegivel sumia do `contas` e do `admins` do terminal e da lista do painel. Lido
    /// pelo <see cref="Todas(out List{ArquivoIlegivel})"/>. Falso em jogo, sempre.
    /// </summary>
    internal static bool IlegivelSomeDasListasDeTeste;

    /// <summary>
    /// (2026-11-24, o pedido 246) AS CONTAS, COMO O <see cref="Todas()"/> AS DEVOLVE, E TAMBEM OS ARQUIVOS QUE NAO ABREM -- pras listas
    /// que alguem le: o `contas` e o `admins` do terminal e a lista do painel de admin (`GameServer.PortaDoLogin.cs`, item 4). O
    /// `Todas()` pula calado o arquivo que nao abre: a conta sumia da lista, e quem olhava concluia que ela nao existia -- enquanto o
    /// login a recusava e os comandos de admin diziam "o arquivo existe e nao abre".
    ///
    /// E A MESMA VARREDURA: a pasta e lida uma vez, e so o arquivo que ficou de fora e aberto de novo, pelo juizo do `Abrir`. O que sai
    /// em <paramref name="ilegiveis"/> e o arquivo DE CONTA (<see cref="AlgumaContaAbre"/>) que o `Abrir` chama de ilegivel -- o que
    /// abre e nao traz nome de conta, e o que conta nenhuma abre, nao sao conta ilegivel: saem A PARTE, e so pra lista que os pede
    /// (<see cref="Todas(out List{ArquivoIlegivel}, List{ArquivoAParte}?)"/>). EM ORDEM DE NOME: a pasta nao promete ordem nenhuma (no
    /// Linux do servidor dedicado ela vem embaralhada), e a lista de quem le tem de sair igual toda vez.
    /// </summary>
    public List<AccountSave> Todas(out List<ArquivoIlegivel> ilegiveis) => Todas(out ilegiveis, aParte: null);

    /// <summary>
    /// (2026-11-25, o pedido 249) UM ARQUIVO DA PASTA DE CONTAS QUE NAO E "CONTA ILEGIVEL" E QUE A LISTA MOSTRA A PARTE, pelo nome dele
    /// sem o `.json`. Sao tres tipos:
    ///   * o SOLTO (<paramref name="Solto"/>): o de nome que conta nenhuma abre (<see cref="AlgumaContaAbre"/>) -- a copia que alguem
    ///     deixou na pasta, "goku - Copia.json". Ele nao abre como conta (<paramref name="Porque"/> diz por que), ou abre sem nome de
    ///     conta, ou abre e traz uma conta dentro (<paramref name="Conta"/>): a copia saudavel;
    ///   * o SEM NOME: o arquivo que alguma conta abre e que ABRE sem nome de conta dentro (`{}`, `"Conta": null`);
    ///   * o DE OUTRO NOME: o arquivo que alguma conta abre e que traz dentro a conta de OUTRO arquivo (<paramref name="Conta"/>) -- a
    ///     copia de nome que o saneamento escreveria, "goku_backup.json" com a conta goku dentro.
    /// A COPIA SAUDAVEL (o solto e o de outro nome que trazem uma conta dentro) as listas nao contam como conta desde o pedido 250:
    /// ela so sai aqui. E desde o pedido 251 varredura nenhuma a le como conta.
    /// <paramref name="Abre"/> e o que o `Abrir` respondeu (falso: nao abre como conta) -- a lista fala por ele, e nao pelo texto do
    /// motivo. <paramref name="ODaContaNaPasta"/>, pro que traz uma conta dentro: o arquivo que a loja abre pro NOME dela esta na
    /// pasta. Sem ele (alguem renomeou o arquivo da conta), essa conta nao esta de pe: o login dela nao abre este arquivo.
    /// COM ele, nada mais e prometido: e so "o arquivo existe". Ele pode nao abrir, abrir sem nome ou trazer outra conta (a linha
    /// dele na lista diz), e com um nome reservado dentro ("mundo") e um arquivo do servidor, que nunca foi conta.
    /// </summary>
    public readonly record struct ArquivoAParte(string Nome, bool Solto, bool Abre, string Conta, bool ODaContaNaPasta, string Porque);

    /// <summary>
    /// DEFEITO INJETADO (bancada `--loginteste`): o arquivo solto, o que abre sem nome de conta e o de outro nome voltam a nao ter
    /// linha propria no `contas` do terminal -- o jogo de antes do pedido 249. Lido pelo <see cref="Todas(out List{ArquivoIlegivel}, List{ArquivoAParte}?)"/>. Falso
    /// em jogo, sempre.
    /// </summary>
    internal static bool SoltoESemNomeForaDoContasDeTeste;

    /// <summary>
    /// DEFEITO INJETADO (bancadas `--loginteste` e `--diagadmin`): o arquivo que traz dentro a conta de OUTRO arquivo (a copia
    /// saudavel) volta a ser lido como conta -- nas listas, mais uma linha dessa conta: o jogo de antes do pedido 250. Lido pelo
    /// <see cref="Ler"/>. Falso em jogo, sempre.
    /// </summary>
    internal static bool CopiaSaudavelSaiComoContaDeTeste;

    /// <summary>
    /// DEFEITO INJETADO (bancada `--loginteste`): a copia saudavel so deixa de ser conta nas LISTAS -- o jogo de antes do pedido 251,
    /// em que as outras varreduras (a da faxina da subida e da busca por personagem, a da reciclagem de vaga) a liam como a conta e
    /// quem grava de volta a gravava por cima do arquivo de verdade. Lido pelo <see cref="Ler"/>. Falso em jogo, sempre.
    /// </summary>
    internal static bool CopiaSaudavelSoSaiDasListasDeTeste;

    /// <summary>
    /// (2026-11-25, o pedido 249) AS CONTAS E OS ARQUIVOS QUE NAO ABREM, como o <see cref="Todas(out List{ArquivoIlegivel})"/> os
    /// devolve, E TAMBEM OS ARQUIVOS A PARTE (<see cref="ArquivoAParte"/>), postos em <paramref name="aParte"/> em ordem de nome -- pra
    /// lista que os pede passando uma lista pra encher: o `contas` do terminal. Sem ela (nula: o `admins` e a lista do painel), a
    /// varredura e a de sempre, e o solto nem e aberto de novo.
    /// </summary>
    public List<AccountSave> Todas(out List<ArquivoIlegivel> ilegiveis, List<ArquivoAParte>? aParte)
    {
        var achados = new List<ArquivoIlegivel>();
        List<AccountSave> contas = Ler(trecho: null, IlegivelSomeDasListasDeTeste ? null : achados, SoltoESemNomeForaDoContasDeTeste ? null : aParte);
        ilegiveis = [.. achados.OrderBy(i => i.Nome, StringComparer.Ordinal)];
        aParte?.Sort((a, b) => string.CompareOrdinal(a.Nome, b.Nome));
        return contas;
    }

    /// <summary>
    /// (2026-11-24, o pedido 246) ESTE ARQUIVO E O DE ALGUMA CONTA? -- ha nome de conta que o abre: o nome dele (sem o `.json`) e um dos
    /// que o saneamento escreve (<see cref="Arquivo"/>: letras minusculas, digitos e '_').
    ///
    /// O arquivo de OUTRO nome nao e a "conta ilegivel": a copia que o Explorer faz ("goku - Copia.json"), o nome com maiuscula no
    /// Linux. Login nenhum chega nele e comando nenhum o acha -- dizer dele "o login e recusado" ou "apagar faz a conta nascer de novo"
    /// seria falso --, e ele nao sai marcado como conta ilegivel em lista nenhuma (desde o pedido 249 o `contas` do terminal o mostra
    /// a parte, como arquivo SOLTO: <see cref="ArquivoAParte"/>). No Windows o disco junta maiusculas e minusculas: ali o
    /// `Goku.json` E o arquivo da conta goku, e o login o enxerga.
    /// </summary>
    private static bool AlgumaContaAbre(string nome) => MesmoArquivo(Arquivo(nome), nome);

    /// <summary>DOIS NOMES DE ARQUIVO (sem o `.json`) SAO O MESMO ARQUIVO NESTE DISCO? -- no Windows, sem contar maiusculas.</summary>
    private static bool MesmoArquivo(string um, string outro) =>
        string.Equals(um, outro, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    /// <summary>
    /// SO BANCADA (`--loginteste`): a varredura percorre a pasta de tras pra frente. No Windows a pasta ja vem em ordem de nome, e sem
    /// isto nada provaria que a lista dos ilegiveis sai ordenada por conta propria. Falso em jogo, sempre.
    /// </summary>
    internal static bool PastaAoContrarioDeTeste;

    /// <summary>
    /// (2026-11-23, o pedido 243) AS CONTAS CUJO ARQUIVO TRAZ ESTE TEXTO, lidas do disco como o <see cref="Todas"/> le -- as outras
    /// nem sao desserializadas.
    ///
    /// Existe pra reciclagem de uma vaga (`GameServer.EsquecerAAssinaturaNoConvivio`), que roda a cada personagem criado, apagado,
    /// reencarnado ou absorvido e so quer as contas que CITAM uma assinatura: ela lia e desserializava a pasta inteira na thread
    /// do jogo -- medido em 2026-11-23 na `--cargateste` (cinco corridas), com 334 contas de 74 KB no disco: 199 a 211 ms por personagem
    /// criado ou apagado (322 a 338 quando as contas dos jogadores trazem trinta conhecidos cada); com o crivo, 42 a 50 ms.
    ///
    /// O CRIVO E SOBRE OS BYTES DO ARQUIVO, e ele so pode errar pra mais: a conta que traz o texto noutro lugar e lida a toa, e a
    /// que nao o traz nao tem como ter o que quem chama procura -- desde que o texto procurado saia no arquivo como e escrito.
    /// Vale pra assinatura (dez digitos, que o JSON nunca escapa); nao serve pra texto com acento, aspas ou barra.
    /// </summary>
    public List<AccountSave> QueCitam(string trecho) => Ler(trecho);

    /// <summary>
    /// QUANTAS CONTAS ESTE PROCESSO JA DESSERIALIZOU numa varredura da pasta (<see cref="Todas"/> e <see cref="QueCitam"/>). E a
    /// regua da bancada de carga: a reciclagem de uma vaga so pode ler as contas que citam a assinatura.
    /// </summary>
    internal static int ContasLidasEmVarredura;

    /// <summary>
    /// (2026-11-24, o pedido 246) QUANTOS ARQUIVOS UMA VARREDURA ABRIU DE NOVO pra saber se sao contas ilegiveis
    /// (<see cref="Todas(out List{ArquivoIlegivel})"/>). E a regua da `--loginteste`: so o arquivo que ficou de fora da lista e
    /// reaberto -- a lista que alguem pede nao le a pasta duas vezes. (Pedido 249: o solto que ficou de fora so e reaberto pra lista
    /// que pede os arquivos a parte.)
    /// </summary>
    internal static int ArquivosReabertosEmVarredura;

    /// <summary>
    /// SO BANCADA (`--loginteste`): chamado com o caminho do arquivo ENTRE a leitura da varredura e a reabertura dele. E como a bancada
    /// poe na mao o arquivo que muda nesse meio tempo -- o que um programa segurava e soltou, o que saiu da pasta -- sem depender de
    /// relogio. Nulo em jogo, sempre.
    /// </summary>
    internal static Action<string>? EntreALeituraEAReaberturaDeTeste;

    /// <summary>
    /// DEFEITO INJETADO (bancada `--loginteste`): a varredura das LISTAS volta a escrever na saida de erro o "[store] conta ilegivel"
    /// de cada arquivo que ela nao le -- o jogo de antes do pedido 247, em que cada `contas`, cada `admins` e cada lista do painel
    /// repetiam a linha. Lido pelo <see cref="Ler"/>. Falso em jogo, sempre.
    /// </summary>
    internal static bool AvisoACadaListaDeTeste;

    /// <summary>
    /// (2026-11-24, o pedido 248) O QUE A VARREDURA JA AVISOU: cada arquivo que ela nao leu, com o motivo dito por ultimo. O aviso
    /// "[store] conta ilegivel" sai UMA VEZ por arquivo e motivo enquanto ele continuar sem abrir; lido de novo sem erro, ou fora da
    /// pasta, o arquivo sai daqui -- e o aviso volta se ele estragar outra vez. Sem trava: so a thread do jogo varre a pasta.
    /// </summary>
    private readonly Dictionary<string, string> _avisados = [];

    /// <summary>
    /// DEFEITO INJETADO (bancada `--loginteste`): a varredura volta a avisar TODA VEZ de cada arquivo que nao le -- o jogo de antes do
    /// pedido 248, em que cada comando de admin por nome de personagem repetia as linhas. Lido pelo <see cref="Ler"/>. Falso em jogo, sempre.
    /// </summary>
    internal static bool AvisoACadaVarreduraDeTeste;

    /// <summary>SO BANCADA (`--loginteste`): a varredura esquece o que ja avisou, e a medida seguinte parte do zero.</summary>
    internal void EsquecerOsAvisosDeTeste() => _avisados.Clear();

    private List<AccountSave> Ler(string? trecho, List<ArquivoIlegivel>? ilegiveis = null, List<ArquivoAParte>? aParte = null)
    {
        byte[]? agulha = trecho == null ? null : Encoding.UTF8.GetBytes(trecho);
        var l = new List<AccountSave>();
        // (pedido 248) os arquivos que esta varredura percorreu (o crivo das que citam um texto nao tira nenhum da conta)
        var naPasta = new HashSet<string>();
        foreach (string f in PastaAoContrarioDeTeste ? ArquivosDeConta().Reverse() : ArquivosDeConta())
        {
            naPasta.Add(f);
            bool entrou = false, lido = false, deOutro = false;
            AccountSave? a = null;
            // (o NOME do arquivo: o do que ficou de fora das listas, e o do que traz dentro a conta de outro)
            string nome = Path.GetFileNameWithoutExtension(f);
            try
            {
                if (agulha != null && File.ReadAllBytes(f).AsSpan().IndexOf(agulha) < 0) continue;
                a = JsonSerializer.Deserialize<AccountSave>(File.ReadAllText(f), Opcoes);
                ContasLidasEmVarredura++;
                if (a == null || a.Conta.Length == 0) { lido = true; continue; }
                if (a.Slots.Length < Slots) Array.Resize(ref a.Slots, Slots);
                a.Sorteios ??= new RacaSorteada?[Slots];
                if (a.Sorteios.Length < Slots) Array.Resize(ref a.Sorteios, Slots);
                lido = true;
                // (2026-11-25, o pedido 250 do dono -- "Sim, tirar") NAS LISTAS, O ARQUIVO QUE TRAZ DENTRO A CONTA DE OUTRO ARQUIVO NAO E
                // UMA CONTA: a copia saudavel ("goku - Copia.json", "goku_backup.json" com a conta goku dentro). A varredura a lia como
                // mais uma conta, e ela saia no `contas`, no `admins` e na lista do painel como uma linha igual a da conta de verdade,
                // sem marca -- o admin via duas contas "goku", e a marca de administradora de uma copia velha valia na lista. Medido em
                // 2026-11-25 na `--loginteste`, com o defeito ligado e duas copias da conta da prova na pasta (uma delas marcada
                // administradora): o `contas` mostrou TRES linhas iguais da conta e contou nove contas onde ha sete, o `admins`
                // respondeu "administradores (1)" com o nome dela -- a marca era da copia -- e o pacote do painel a trouxe tres vezes.
                // Agora: uma linha, "nenhuma conta e administradora ainda", sete contas no pacote. A copia so sai a parte, marcada, pra
                // lista que pede (o `contas`: `aParte`, no `finally`).
                // (2026-11-25, o pedido 251 do dono -- "Sim, consertar") ...E EM TODA VARREDURA, nao so nas listas. As outras duas (a
                // da pasta inteira e a das contas que citam um texto) sao as de quem GRAVA DE VOLTA: a faxina da subida e a reciclagem
                // de vaga tiram fichas da lista de conhecidos de cada conta lida e a gravam pelo nome de dentro -- no arquivo da conta
                // de verdade. Medido em 2026-11-25 na `--loginteste`, com o defeito ligado e uma copia VELHA da conta da prova na pasta
                // (calada, com um conhecido a mais): as DUAS gravaram a copia no arquivo da conta de verdade -- ele deixou de ser o que
                // era e passou a trazer a marca da copia (a conta relida saiu calada). Agora a conta e a copia ficam byte a byte como
                // estavam. O "descalar todos" do painel grava do mesmo jeito (lido no codigo), e a busca por nome de personagem dos
                // comandos de admin achava a conta duas vezes e recusava por empate (medido: agora acha uma).
                deOutro = (ilegiveis != null || !CopiaSaudavelSoSaiDasListasDeTeste) && !MesmoArquivo(Arquivo(a.Conta), nome);
                if (deOutro && !CopiaSaudavelSaiComoContaDeTeste) continue;
                l.Add(a);
                entrou = true;
            }
            catch (Exception e)
            {
                // uma conta ilegivel nao pode esconder as outras do painel
                // (2026-11-24, o pedido 247) ...E A LISTA NAO REPETE ESTE AVISO. A varredura que pede os ilegiveis e a das tres listas
                // (o `contas` e o `admins` do terminal, a do painel), e desde o 246 elas mesmas dizem o que ha com o arquivo de conta
                // que nao abre: a marca na lista e a linha "CONTA ILEGIVEL" do log, uma vez por arquivo e motivo. Este aviso saia por
                // cima, a CADA lista e por arquivo -- o erro que aparece toda hora e que ninguem le mais. Medido em 2026-11-24 na
                // `--loginteste`, com o defeito ligado e quatro arquivos que a varredura nao le na pasta: o `contas`, o `admins` e a
                // lista do painel escreveram quatro linhas cada (doze nas tres); agora, nenhuma.
                // FICA DE FORA DO `admins` E DA LISTA DO PAINEL, sem aviso delas, o arquivo que elas nao mostram: o solto (de nome que
                // conta nenhuma abre) e o que abre sem nome de conta -- o `contas` do terminal os mostra a parte desde o pedido 249, no
                // `finally` abaixo. As outras varreduras (a busca por nome de personagem, a faxina da subida, as sagas...)
                // avisam de cada arquivo que leem e nao conseguem ler -- a da reciclagem de vaga, so dos que trazem a assinatura
                // procurada: ninguem mais fala por elas.
                // (2026-11-24, o pedido 248) ...MAS UMA VEZ SO por arquivo e motivo (`_avisados`), e nao a cada varredura: cada comando de
                // admin por nome de personagem repetia a linha de cada arquivo. Medido em 2026-11-24 na `--loginteste`, com o defeito
                // ligado e quatro arquivos que a varredura nao le: a segunda varredura e o comando de admin escreveram quatro linhas
                // cada; agora, nenhuma (so a primeira avisa, dos quatro).
                bool avisar = ilegiveis != null
                    ? AvisoACadaListaDeTeste
                    : AvisoACadaVarreduraDeTeste || !(_avisados.TryGetValue(f, out string? dito) && dito == e.Message);
                if (ilegiveis == null) _avisados[f] = e.Message;
                if (avisar) Console.Error.WriteLine($"[store] conta ilegivel '{f}': {e.Message}");
            }
            finally
            {
                // (pedido 248) o arquivo que foi lido sem erro deixa de estar avisado: se estragar de novo, o aviso volta
                if (lido) _avisados.Remove(f);
                // (2026-11-24, o pedido 246) ...e ela nao some das listas que pedem os ilegiveis: o arquivo DE CONTA que ficou de fora e
                // mostrado ao juizo do `Abrir`, e so o que ele chama de ilegivel entra em `ilegiveis`.
                // (2026-11-25, o pedido 249) E OS OUTROS QUE FICAVAM DE FORA SAEM A PARTE, pra lista que os pede (`aParte`: o `contas` do
                // terminal): o arquivo de conta que abre SEM NOME de conta (`{}`, `"Conta": null`) e o SOLTO, de nome que conta nenhuma
                // abre -- com o motivo, quando nao abre. Eles so ficavam de fora, sem sinal nenhum na lista. Medido em 2026-11-25 na
                // `--loginteste`, com o defeito ligado e seis contas que abrem, tres arquivos de conta que nao abrem, dois que abrem sem
                // nome e um solto na pasta: o `contas` respondeu o cabecalho "-- 6 conta(s), e 3 arquivo(s) de conta que NAO ABRE(M) (no
                // fim da lista) --", as seis contas, os tres arquivos que nao abrem e a linha do log -- os outros tres, em lugar nenhum.
                // E A COPIA SAUDAVEL -- o arquivo que traz dentro a conta de OUTRO arquivo, seja ele solto ("goku - Copia.json") ou de
                // nome que uma conta abre ("goku_backup.json") -- sai a parte tambem, dizendo que conta traz dentro e se o arquivo do
                // nome dela esta na pasta. (Ate o pedido 250 ela saia ALEM DISSO como mais uma linha da conta; ver o `try` acima.)
                // O arquivo que a varredura nao leu e que abre COM nome um instante depois (um programa o segurava), ou que saiu da
                // pasta nesse meio tempo, nao e nenhum deles: fica so de fora desta lista, como sempre.
                if (ilegiveis != null)
                {
                    if (deOutro)
                        aParte?.Add(new ArquivoAParte(nome, Solto: !AlgumaContaAbre(nome), Abre: true, a!.Conta,
                                                      ODaContaNaPasta: File.Exists(Caminho(a.Conta)), Porque: ""));
                    else if (!entrou)
                    {
                        bool deConta = AlgumaContaAbre(nome);
                        if (deConta || aParte != null)
                        {
                            ArquivosReabertosEmVarredura++;
                            EntreALeituraEAReaberturaDeTeste?.Invoke(f);
                            Leitura como = AbrirOArquivo(f, out AccountSave? aberta, out string porque);
                            if (como == Leitura.Ilegivel && deConta) ilegiveis.Add(new ArquivoIlegivel(nome, porque));
                            else if (como == Leitura.Ilegivel || aberta is { Conta: null or "" })
                                aParte?.Add(new ArquivoAParte(nome, Solto: !deConta, Abre: como != Leitura.Ilegivel, Conta: "",
                                                              ODaContaNaPasta: false, porque));
                        }
                    }
                }
            }
        }
        // (pedido 248) ...e o que saiu da pasta tambem: posto la de novo com o mesmo estrago, e avisado de novo
        foreach (string fora in _avisados.Keys.Where(k => !naPasta.Contains(k)).ToList()) _avisados.Remove(fora);
        return [.. l.OrderBy(a => a.Conta, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>
    /// Acha a conta por NOME DE CONTA ou por NOME DE PERSONAGEM.
    ///
    /// Os dois porque o admin conhece as duas coisas por caminhos diferentes: a conta ele ve no
    /// painel, o personagem ele ve andando na tela. Obrigar a traduzir um no outro seria obrigar
    /// a decorar. Personagem so casa com nome inteiro -- prefixo casaria "Go" com "Goku" e com
    /// "Gohan", e o verb que promove nao pode acertar o alvo errado.
    /// </summary>
    public AccountSave? Achar(string quem) => Achar(quem, out _, out _);

    /// <summary>
    /// Acha a conta por NOME DE CONTA ou por NOME DE PERSONAGEM, e AVISA quando ha empate.
    ///
    /// ============================ POR QUE O EMPATE IMPORTA ============================
    /// Nome de personagem NAO e unico: a criacao so recusa nome repetido entre quem esta online
    /// naquele instante. Duas contas podem ter um "Goku" cada uma.
    ///
    /// Numa busca isso seria chato; num verbo que muda PRIVILEGIO e um roubo. Bastava criar uma
    /// conta qualquer com um personagem homonimo ao de alguem que o admin fosse promover: a
    /// varredura devolve a PRIMEIRA em ordem alfabetica de conta, e a promocao (ou o banimento)
    /// cai na pessoa errada -- em silencio, porque o painel confirma pelo nome da conta que o
    /// admin nem olhou.
    ///
    /// Por isso: nome de CONTA sempre vence (e unico, e o arquivo), e nome de PERSONAGEM so
    /// resolve quando ha um candidato so. Havendo mais, quem chamou recusa e pede pra desambiguar.
    /// =================================================================================
    ///
    /// (2026-11-24, o pedido 245) E A CONTA QUE EXISTE E NAO ABRE TAMBEM VENCE: <paramref name="naoAbre"/> sai com o motivo (nulo nos
    /// outros casos) e a busca PARA ali. O arquivo ilegivel continua sendo o da conta desse nome; seguir pra busca por personagem
    /// trocaria o alvo calado -- o `banir goku` de sempre, no dia em que o `goku.json` estraga, cairia na conta de OUTRA pessoa que
    /// tem um personagem chamado Goku. Medido em 2026-11-24 na `--loginteste`, com o defeito ligado: o `banir` do terminal com o
    /// nome da conta ilegivel respondeu "conta 'bancada_login_dupla2' banida." -- a conta vizinha, dona de um personagem desse nome.
    /// </summary>
    /// <remarks>
    /// (2026-11-25, o pedido 252) Desde entao o nulo tambem vem com o <paramref name="empate"/> de UMA conta: quando o nome casa com
    /// uma copia sem o arquivo da conta dela -- ver a sobrecarga que devolve as copias.
    /// </remarks>
    public AccountSave? Achar(string quem, out List<string> empate, out string? naoAbre) => Achar(quem, out empate, out naoAbre, out _);

    /// <summary>
    /// DEFEITO INJETADO (bancada `--loginteste`, a L8oa e a L8ta): com UMA conta dona de um personagem do nome digitado, a copia que
    /// tambem casa com ele PERDE -- o jogo do pedido 251, em que o comando caia calado nessa conta. Lido pelo
    /// <see cref="Achar(string, out List{string}, out string?, out List{CopiaSemAConta})"/>. Falso em jogo, sempre.
    /// </summary>
    internal static bool CopiaPerdeProPersonagemDeTeste;

    /// <summary>
    /// O MESMO, DIZENDO TAMBEM AS COPIAS (2026-11-25, o pedido 252 do dono -- "Sim, avisar"): em <paramref name="copias"/>, os arquivos
    /// da pasta que abrem e trazem dentro a conta procurada -- pelo nome dela ou pelo de um personagem dela -- sem que o arquivo DELA
    /// esteja la (o de quem renomeou o arquivo da conta: ver o <see cref="CopiasSemAConta"/>). Duas horas:
    ///
    ///   * NINGUEM COM ESSE NOME (nem conta, nem personagem de conta nenhuma): a busca continua devolvendo nulo, e quem chama diz
    ///     "nao achei" e em que arquivo a conta esta.
    ///   * O NOME E DE UM PERSONAGEM de outra conta E TAMBEM casa com uma copia: O COMANDO NAO ESCOLHE. A busca devolve nulo, com as
    ///     donas do personagem no <paramref name="empate"/> e a copia aqui. Desde o pedido 251 a copia nao e conta em leitura nenhuma,
    ///     e com o arquivo renomeado o nome dela ficava "livre": o `banir goku` de sempre caia CALADO na conta de quem tivesse um
    ///     personagem chamado Goku. Medido em 2026-11-25 na `--loginteste` (a L8oa, com o defeito religado): o `desadmin` com o nome
    ///     da conta renomeada respondeu "a conta 'bancada_login_dupla2' nao e administradora." -- a vizinha. Antes do 251 a varredura
    ///     lia a copia como conta: o nome da conta vencia, e o personagem que a copia e outra conta tinham dava empate.
    ///
    /// CUSTA uma varredura a mais da pasta quando a conta nao foi achada pelo nome (o comando que acha o personagem tambem a paga).
    /// </summary>
    public AccountSave? Achar(string quem, out List<string> empate, out string? naoAbre, out List<CopiaSemAConta> copias)
    {
        empate = [];
        naoAbre = null;
        copias = [];
        quem = quem.Trim();
        if (quem.Length == 0) return null;

        // pelo nome da CONTA primeiro: e unico, e nao ha o que desempatar
        Leitura daConta = AbrirSeForNomeDeConta(quem, out AccountSave? direta, out string porque);
        if (daConta == Leitura.Lida) return direta;
        if (daConta == Leitura.Ilegivel)
        {
            naoAbre = porque;
            return null;
        }

        var candidatas = new List<AccountSave>();
        foreach (AccountSave a in Todas())
        {
            if (string.Equals(a.Conta, quem, StringComparison.OrdinalIgnoreCase)) return a;
            foreach (CharacterSave? s in a.Slots)
                if (s != null && string.Equals(s.Nome, quem, StringComparison.OrdinalIgnoreCase))
                {
                    candidatas.Add(a);
                    break;
                }
        }
        copias = CopiasSemAConta(quem, porPersonagem: true);
        if (candidatas.Count == 1 && (copias.Count == 0 || CopiaPerdeProPersonagemDeTeste)) return candidatas[0];
        empate = [.. candidatas.Select(a => a.Conta)];
        return null;
    }

    /// <summary>
    /// (2026-11-25, o pedido 252) UMA COPIA QUE TRAZ A CONTA QUE UM COMANDO DE ADMIN PROCUROU: o arquivo, a conta que ele traz dentro
    /// e -- quando o que casou foi um personagem dela, e nao o nome da conta -- o nome do personagem (vazio no outro caso).
    /// </summary>
    public readonly record struct CopiaSemAConta(string Arquivo, string Conta, string Personagem);

    /// <summary>
    /// DEFEITO INJETADO (bancada `--loginteste`, familia L8): a busca das copias nao acha nenhuma -- o jogo de antes do pedido 252, em
    /// que o comando de admin respondia so "nao achei conta nem personagem" (e "a conta nasce no primeiro login") pra conta de arquivo
    /// renomeado. Lido pelo <see cref="CopiasSemAConta"/>. Falso em jogo, sempre.
    /// </summary>
    internal static bool CopiaNaoEDitaDeTeste;

    /// <summary>
    /// (2026-11-25, o pedido 252) AS COPIAS QUE TRAZEM A CONTA PROCURADA. Desde o pedido 251 a copia saudavel (o arquivo que traz
    /// dentro a conta de OUTRO arquivo) nao e conta em leitura nenhuma, e a conta cujo arquivo foi RENOMEADO deixou de ser achada
    /// pelos comandos de admin: "nao achei conta nem personagem", como se nunca tivesse existido. Isto responde o que faltava dizer:
    /// os arquivos da pasta que abrem e trazem dentro a conta de nome <paramref name="quem"/> -- ou, com
    /// <paramref name="porPersonagem"/>, uma conta com um personagem desse nome -- SEM que o arquivo dessa conta esteja la.
    ///
    /// SO QUANDO O ARQUIVO DA CONTA NAO ESTA NA PASTA: com ele la a conta e a dele, e a copia e so uma copia (o `contas` do terminal
    /// a mostra, marcada). O nome casa como o login casa -- pelo ARQUIVO que o nome abre -- e o personagem como o `Achar`: inteiro,
    /// sem contar maiusculas. Ficam de fora o arquivo que abre SEM nome de conta (nao e copia de conta nenhuma) e a copia de nome
    /// RESERVADO dentro (`mundo`...): esse nome nao e de conta, e "renomeie de volta" mandaria gravar uma conta por cima de um
    /// arquivo do servidor.
    ///
    /// CUSTA uma varredura da pasta, e mais uma abertura por copia sem o arquivo da conta quando se procura personagem. Em ordem de
    /// nome de arquivo, como a varredura as entrega.
    /// </summary>
    public List<CopiaSemAConta> CopiasSemAConta(string quem, bool porPersonagem)
    {
        var achadas = new List<CopiaSemAConta>();
        quem = quem.Trim();
        if (quem.Length == 0 || CopiaNaoEDitaDeTeste) return achadas;

        var aParte = new List<ArquivoAParte>();
        Todas(out _, aParte);
        foreach (ArquivoAParte d in aParte)
        {
            if (d.Conta.Length == 0 || d.ODaContaNaPasta || NomeReservado(d.Conta)) continue;
            string personagem = "";
            if (!MesmoArquivo(Arquivo(d.Conta), Arquivo(quem)))
            {
                if (!porPersonagem || AbrirOArquivo(Path.Combine(Pasta, d.Nome + ".json"), out AccountSave? copia, out _) != Leitura.Lida) continue;
                personagem = copia!.Slots.FirstOrDefault(s => s != null && string.Equals(s.Nome, quem, StringComparison.OrdinalIgnoreCase))?.Nome ?? "";
                if (personagem.Length == 0) continue;
            }
            achadas.Add(new CopiaSemAConta(d.Nome, d.Conta, personagem));
        }
        return achadas;
    }

    // =====================================================================
    // SENHA
    // =====================================================================
    public static (string sal, string hash) Cadastrar(string senha)
    {
        byte[] sal = RandomNumberGenerator.GetBytes(TamanhoSal);
        return (Convert.ToBase64String(sal), Convert.ToBase64String(Derivar(senha, sal)));
    }

    public static bool Confere(AccountSave a, string senha) => Confere(a.Sal, a.Hash, senha);

    /// <summary>
    /// (2026-11-23, o pedido 243) A MESMA CONFERENCIA, so com o sal e o hash: e a que o login roda FORA da thread do jogo
    /// (`GameServer.LoginForaDoTique.cs`), e por isso ela nao recebe a conta -- o objeto e de quem esta na thread do jogo.
    /// </summary>
    public static bool Confere(string sal, string hash, string senha)
    {
        if (sal.Length == 0) return true;   // conta antiga, sem senha: deixa entrar
        try
        {
            byte[] esperado = Convert.FromBase64String(hash);
            byte[] veio = Derivar(senha, Convert.FromBase64String(sal));
            // comparacao em tempo FIXO: comparar byte a byte e sair no primeiro erro vaza,
            // pelo tempo de resposta, quantos bytes estavam certos
            return CryptographicOperations.FixedTimeEquals(esperado, veio);
        }
        catch { return false; }
    }

    /// <summary>
    /// A REGUA DA BANCADA DE CARGA (`--cargateste`): a thread que a bancada vigia (a do jogo; -1 = nenhuma, o padrao) e quantas
    /// contas de senha rodaram NELA. O login de producao nao pode somar aqui.
    /// </summary>
    internal static int ThreadVigiadaDeTeste = -1;
    internal static int SenhasNaThreadVigiadaDeTeste;

    private static byte[] Derivar(string senha, byte[] sal)
    {
        if (Environment.CurrentManagedThreadId == ThreadVigiadaDeTeste) SenhasNaThreadVigiadaDeTeste++;
        return Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(senha), sal, Rodadas, HashAlgorithmName.SHA256, TamanhoHash);
    }

    // =====================================================================
    // PONTE COM O JOGADOR VIVO
    // =====================================================================
    /// <summary>
    /// O QUE E SO DA SESSAO E NAO PODE VOLTAR DO DISCO, em toda ficha que sai dele: a do personagem e (2026-12-24, o pedido 483) a do corpo que ele tomou
    /// de vez (`RetomarOHospedeiro`), que so passava por uma das curas daqui.
    /// </summary>
    internal static void LimparODaSessao(Jandirus.Core.Stats.Fighter f)
    {
        // ============================ O QUE E `tmp` NO DM NAO PODE VOLTAR DO DISCO ============================
        // A ficha inteira e serializada de proposito (ver `CharacterSave.Ficha`), e o preco disso e
        // que os campos que no original sao `mob/var/tmp` -- ou seja, EXPLICITAMENTE nao salvos --
        // voltam do arquivo. O sistema de estudo da Mente (lote G13) tem dois:
        //
        //   * `studying` (`KiStatsModule.dm:49`): o save automatico roda a cada 2 minutos, entao um
        //     save gravado NO MEIO de um estudo traria o bit de volta -- e sem o laco que o sustenta
        //     (ele morre com a sessao, `EsquecerG13`) o dono ganharia o bonus de exp de "estudando"
        //     para sempre, sem estar estudando ninguem;
        //   * `kibuffon` (`Ki2.0/KiBuffs.dm:2`): o logout derruba os buffs e ele cai junto, mas um
        //     servidor que morra de pe grava com ele ligado -- e a chave sem buff nenhum de pe daria
        //     exp de Circulacao e a cura do `buffregen` de graca.
        //
        // O `buffregen` NAO entra nesta lista: la ele nao e `tmp` (`mob/var/buffregen`, `Mind.dm:497`),
        // e aqui ele e reescrito no login pelo `Niveis.Aplicar` a partir do nivel da skill.
        // ==================================================================================================
        f.studying = 0;
        f.kibuffon = 0;
        f.splitformCount = 0;   // (2026-12-24, o pedido 483) as copias somem com o dono, e cada uma contada cortava o poder dele ate a proxima divisao

        // ============================ (v0.3.1) O KAIO-KEN NUNCA ESTA ACESO NO LOGIN ============================
        // O buff e da SESSAO (`GameServer._buffs`), e o `KaioPcnt` e o numero VIVO dele (1 = apagado, `base.dm:12`), que so
        // ele escreve. Ate a v0.3.0 o save levava o buff aceso (ver `GameServer.FichaSemOsBuffs`), e quem saia com o
        // Kaio-ken de pe voltava com o numero preso e sem o buff: a ficha lenta dizia "aceso", o botao mandava apagar, o
        // servidor (sem buff) acendia OUTRO por cima, e a escolha do multiplicador nunca mais abria -- o "travado no kaioken
        // times 6" do amigo do dono (2026-10-16). Esta linha e a CURA dos saves gravados assim. O ultimo multiplicador
        // escolhido (`KaiokenVezes`) fica: e nele que a tela de escolha abre.
        //
        // SO O KAIO-KEN TEM CURA EM TODO LOGIN: o `KaioPcnt` e o unico numero de buff que nada alem do buff escreve, e por isso o
        // valor de descanso dele e sabido. (2026-12-06, o pedido 301: a fera ganhou a dela logo abaixo, pelo mesmo motivo -- o
        // `giantFormbuff` so e escrito por buff da sessao e descansa em 1. 2026-12-24, o pedido 483: e a defesa do Ki Shield, uma vez so.)
        // ====================================================================================================
        if (!GameServer.KaiokenAcesoAtravessaOLoginDeTeste) f.KaioPcnt = 1;

        // (2026-12-06, o pedido 301) A FERA NUNCA ESTA DE PE NO LOGIN: o save gravado de macaco gigante volta sem os numeros dele -- ver
        // `GameServer.CurarAFeraGravada`.
        GameServer.CurarAFeraGravada(f);

        // (2026-12-24, o pedido 483) A DEFESA QUE O KI SHIELD DEIXOU NO SAVE sai uma vez -- ver `Fighter.TirarADefesaDoEscudo`.
        f.TirarADefesaDoEscudo();
    }

    public static CharacterSave DeJogador(ServerPlayer pl, long agora) =>
        // (2026-12-17, o pedido 422) O duelo fica na sessao. No disco, guardar a porta de volta inclusive durante o combate.
        MontarSave422(pl, agora, Arenas422.Eh(pl.Zone)
            ? (ZoneKey.Premade("Earth"), pl.VoltaDaNave422 ?? default) : (pl.Zone, pl.Pos));

    private static CharacterSave MontarSave422(ServerPlayer pl, long agora, (ZoneKey Zona, Vec2 Pos) lugar) => new()
    {
        Nome = pl.Name,
        Raca = pl.Race,
        Planeta = pl.Planeta,
        Genero = pl.Genero,
        Linhagem = pl.Linhagem,
        Idade = pl.Idade,
        MesesDaIdade = pl.MesesDaIdade,
        IdadeContadaAteMs = pl.IdadeContadaAteMs,
        MsDeVelhice = pl.MsDeVelhice,
        BebeRestanteS = pl.BebeRestanteS,
        Historia = pl.Historia,
        Porte = pl.Porte,
        Mochila = pl.Mochila,
        // A MOCHILA DE QUEM ESTA EM JOGO JA PASSOU PELA LIMPEZA DO LOGIN (`ParaJogador`), entao sai gravada na
        // versao de hoje -- e e isto que impede a limpeza de rodar de novo e levar o `Staff` comprado depois.
        // Ver `CharacterSave.ItensVersao`.
        ItensVersao = Jandirus.Core.Items.ItensAposentados.VersaoAtual,
        CorposVersao = CharacterSave.VersaoDosCorpos,   // (2026-10-18) o visual de quem esta em jogo ja foi acertado no login
        InteligenciaVersao = pl.InteligenciaVersao,     // (2026-10-18) a do jogador: so o login (que tem o catalogo de racas) a sobe
        PoderDaRacaVersao = pl.PoderDaRacaVersao,       // (2026-10-21) idem, o poder de luta da raca -- ver `GameServer.MigrarPoderDaRaca`
        Visual = pl.Visual,
        Ficha = pl.Ficha,
        Alma417 = pl.Alma417,
        Membros = pl.Combate != null ? GameServer.FotografarCorpo(pl.Combate) : [],
        Skills = pl.Livro != null ? [.. pl.Livro.Aprendidas] : [],
        SkillsEnsinadas = pl.Livro != null ? [.. pl.Livro.Ensinadas] : [],
        SkillsCompradas = pl.Livro != null ? [.. pl.Livro.Compradas] : [],
        SkillsEscolhas = pl.Livro != null ? new Dictionary<string, int>(pl.Livro.Escolhas) : [],
        SkillsGanhos = pl.Livro != null
            ? pl.Livro.GanhosNaCompra.ToDictionary(kv => kv.Key, kv => new Dictionary<string, double>(kv.Value))
            : [],
        RazaoVersao = GameServer.RazaoVersaoAtual,
        Niveis = pl.Niveis?.ParaSave() ?? new(),
        Social = pl.Social ?? new(),
        Maestrias = pl.Forma?.Maestria.ParaSave() ?? [],
        Disciplina = pl.UltraInstinct.Aprendida ? 1 : pl.PoderDaDestruicao.Aprendida ? 2 : 0,
        DiscReal = pl.UltraInstinct.Aprendida ? pl.UltraInstinct.Real : pl.PoderDaDestruicao.Real,
        DiscAtual = pl.UltraInstinct.Aprendida ? pl.UltraInstinct.Atual : pl.PoderDaDestruicao.Atual,

        // O ALINHAMENTO MORAL. Ver o campo -- ele e `PERSISTENTE: sem tmp` no original e nunca
        // tinha chegado ao disco aqui.
        Karma = pl.Karma,
        // (2026-10-29) menos a forma que o ritual dos cinco Saiyajins so EMPRESTOU (o pedido 163): um logout no meio nao a deixa sua
        FormasDespertadas = pl.Forma != null ? [.. pl.Forma.Liberadas.Where(r => r != pl.FormaEmprestadaPeloRitual)] : [],
        FormasEstreadas = pl.Forma != null ? [.. pl.Forma.EstreiaVista] : [],

        // A PREFERENCIA DOS GRADES. Vai crua, INCLUSIVE o nulo: um corpo que nunca passou pelo login
        // de jogador (a bancada, o clone) nao tem opiniao, e gravar `true` no lugar dela inventaria
        // uma escolha que ninguem fez. Ver `CharacterSave.GradesLigados`.
        GradesLigados = pl.Forma?.GradesLigados,

        // (2026-10-23) A FAMILIA DO C DUPLO, crua pelo mesmo motivo (o nulo de quem nunca opinou). Ver `CharacterSave.CPelasDivinas`.
        CPelasDivinas = pl.Forma?.CPelasDivinas,
        CPeloMistico = pl.Forma?.CPeloMistico,   // (2026-10-29) o irmao, cru pelo mesmo motivo

        // (v0.3.0) O SCOUTER LIGADO -- a copia do bit que nao vai pro disco. Ver `CharacterSave.ScouterLigado`.
        ScouterLigado = (pl.PoderesConcedidos & Jandirus.Net.Protocol.Poder.Scouter) != 0,

        // (v0.3.0) A ESCOLHA DO REFUGIO PELA TERRA. Ver `CharacterSave.RefugioNaTerra`.
        RefugioNaTerra = pl.RefugioNaTerra,
        RefugioPerguntado = pl.RefugioPerguntado,

        // O DISCIPULADO. O VINCULO em si nao vem pra ca -- ele e do MUNDO e mora no
        // `mestres.txt` (mesmo ciclo de vida do `cargos.txt`); o que e do PERSONAGEM sao estas
        // tres coisas: o que ele viu, a porta que abriram pra ele e o folego de quem ensina.
        FormasVistas = [.. pl.FormasVistas],
        PortasCortadas = pl.Forma != null ? [.. pl.Forma.PortasCortadas] : [],
        MestreRecargaAte = pl.RecargaDeEnsino,

        // OS CHEFES VISTOS. Mesma disciplina dos tres de cima -- e este metodo monta o save do ZERO a
        // cada `Persistir`, entao campo nao escrito e campo APAGADO (foi assim que os `Limiares`
        // sumiram do disco por meses; ver o bloco mais abaixo).
        ChefesVistos = [.. pl.ChefesVistos],
        EtapasDeChefe = Jandirus.Core.Npc.EtapasDaMente.Gravar(pl.EtapasDeChefe),

        // A SALA DO TEMPO. As tres escritas AQUI e nao so declaradas la em cima: este metodo monta
        // o save do ZERO a cada `Persistir`, e campo nao escrito e campo APAGADO -- foi assim que
        // os `Limiares` sumiram do disco por meses (ver o bloco logo abaixo).
        SalaUltimaEntrada = pl.SalaUltimaEntrada,
        SalaAutorizada = pl.SalaAutorizada,
        SalaPreso = pl.SalaPreso,
        SalaDiasDaSessao = pl.SalaDiasDaSessao,
        SalaDilatacao = pl.SalaDilatacao,
        SalaPlaneta = pl.SalaPlaneta.Length > 0 ? pl.SalaPlaneta : null,

        // O SELO. Escrito aqui pelo mesmo motivo das tres de cima: este metodo monta o save do ZERO,
        // e campo nao escrito e campo apagado. So vai ao disco quando ha selo -- gravar um objeto
        // vazio em cada um dos saves do servidor seria seis campos por personagem pra dizer "nao".
        Selo = pl.Selo.Preso ? pl.Selo : null,

        // ============================ ESTA LINHA FALTAVA, E ELA APAGAVA OS LIMIARES ============================
        // Achado escrevendo o berco, e nao e do berco: `Limiares` esta em `CharacterSave` e em
        // `ParaJogador` (o `Entrar` le `c.Limiares`), mas NUNCA foi escrito de volta aqui. Como este
        // metodo monta o save do ZERO a cada `Persistir` -- e o `Entrar` chama `Persistir` na mesma
        // funcao em que acabou de LER os limiares --, o campo virava `new()` no primeiro login e
        // sumia do disco. Todo Saiyajin do servidor perdeu a propria porta de SSJ (o `rand(9,13)/10`
        // do `statsaiyan.dm`) e caiu na constante generica, calado: `Limiares?.Porta(d) is > 0`
        // devolve falso pro objeto vazio e o codigo escorrega pro `d.PortaBp` sem reclamar.
        //
        // E a armadilha nomeada na PARTE 3 do plano ("campo novo que se lista a mao some, calado").
        // Ela mordeu de novo, e e por isso que os dois campos de berco entram JUNTO com esta linha.
        // ==================================================================================================
        Limiares = pl.Forma?.Limiares ?? new(),

        MarcosTotais = pl.Livro?.MarcosTotais ?? 0,
        MarcosLivres = pl.Livro?.MarcosLivres ?? 0,
        MarcosPorBp = pl.Livro?.MarcosPorBp ?? 0,
        Zona = lugar.Zona.Name,
        ZonaTipo = lugar.Zona.Kind,
        ZonaSeed = lugar.Zona.Seed,
        Transe = TranseDe(pl),
        // O BERCO VOLTA PRO DISCO tal como veio. `ParaJogador` ja resolveu o "zero = deriva", entao
        // o que sai daqui e sempre um numero de verdade -- inclusive pro personagem antigo, que
        // grava hoje o berco que ele sempre teve sem nunca ter tido o campo.
        SeedDoBerco = pl.SeedDoBerco,
        PertoDeCasa = pl.PertoDeCasa,

        // AS TECNICAS INVENTADAS. Lista NOVA e nao a referencia viva: `Persistir` roda com o
        // jogador em jogo, e guardar a mesma lista que o servidor continua editando faria o JSON
        // ser serializado enquanto alguem a altera. Os itens vao por referencia de proposito --
        // eles nao mudam depois de salvos (a mesa edita uma COPIA; ver `TecnicaCustomizada`).
        Customizadas = pl.Customizadas.Count > 0 ? [.. pl.Customizadas] : null,

        X = lugar.Pos.X,
        Y = lugar.Pos.Y,
        CriadoEm = pl.CriadoEm,
        ReciboCidade412 = pl.ReciboCidade412 == "" ? null : pl.ReciboCidade412,
        Viagens417 = pl.Viagens417,
        Tregua412 = pl.Tregua412,
        VistoEm = agora,
        // (2026-12-11, o pedido 372) A MARCA DA CLASSE QUE O ADMIN DEU volta pro disco -- sem esta linha o primeiro autosave a apagaria, e o
        // Lendario do admin passaria a ocupar a vaga unica. Ver `CharacterSave.ClasseRaraDoAdmin`.
        ClasseRaraDoAdmin = pl.ClasseRaraDoAdmin,
    };

    /// <summary>O bloco <see cref="CharacterSave.Transe"/> deste corpo, ou nulo se ele nao esta numa mente.</summary>
    private static TranseSalvo? TranseDe(ServerPlayer pl)
    {
        if (pl.BonecoLargado is not { } corpo || !Jandirus.Core.World.DimensaoMental.EhAMente(pl.Zone)) return null;

        // O CORPO PROPRIO do corpo largado e o real. Se ele ainda divide o do dono (nao deveria: e o estado de
        // antes de 2026-10-10), o que se sabe do corpo de verdade e a foto da entrada.
        bool proprio = !ReferenceEquals(corpo.Combate, pl.Combate);
        var t = new TranseSalvo
        {
            Zona = corpo.Zone.Name, ZonaTipo = corpo.Zone.Kind, ZonaSeed = corpo.Zone.Seed,
            X = corpo.Pos.X, Y = corpo.Pos.Y,
            Ki = proprio ? corpo.Ficha.Ki : pl.FotoDaMente?.Ki ?? pl.Ficha.Ki,
            Vigor = proprio ? corpo.Ficha.stamina : pl.FotoDaMente?.Vigor ?? pl.Ficha.stamina,
            Morto = proprio ? corpo.Ficha.dead : pl.FotoDaMente?.Morto ?? false,
        };
        if (proprio && corpo.Combate != null) t.Membros = GameServer.FotografarCorpo(corpo.Combate);
        else if (pl.FotoDaMente is { } foto)
            foreach ((string nome, (double vida, bool decepado)) in foto.Membros) t.Membros[nome] = [vida, decepado ? 1 : 0];
        return t;
    }

    public static void ParaJogador(CharacterSave s, ServerPlayer pl)
    {
        pl.Name = s.Nome;
        pl.Race = s.Raca;
        pl.Planeta = s.Planeta;
        pl.Genero = s.Genero;
        pl.Linhagem = s.Linhagem;
        pl.InteligenciaVersao = s.InteligenciaVersao;   // (2026-10-18) a migracao e do servidor -- ver `GameServer.MigrarInteligencia`
        pl.PoderDaRacaVersao = s.PoderDaRacaVersao;     // (2026-10-21) idem -- ver `GameServer.MigrarPoderDaRaca`
        pl.Idade = s.Idade;
        pl.MesesDaIdade = s.MesesDaIdade;
        pl.IdadeContadaAteMs = s.IdadeContadaAteMs;
        pl.MsDeVelhice = s.MsDeVelhice;
        pl.BebeRestanteS = s.BebeRestanteS;
        pl.Historia = s.Historia;
        pl.Porte = s.Porte.Length > 0 ? s.Porte : "Medium";

        // SANEIA NA CARGA, e nao na hora de desenhar: um id que o catalogo nao conhece mais (item
        // renomeado, item removido) vira um slot que a tela nao sabe desenhar e o menu nao sabe
        // usar -- ocupando espaco pra sempre. Ver `Inventario.Sanear`.
        pl.Mochila = s.Mochila ?? new();

        // OS ITENS QUE SAIRAM DO JOGO saem da mochila AQUI -- e ANTES do `Sanear`, que jogaria fora calado os que
        // o catalogo nao conhece mais e deixaria ficar o `Staff` de antes. So a mochila muda: nao ha zeni de volta
        // (decisao do dono, 2026-10-11). O recado sai mais adiante no login, quando ja ha tela pra le-lo
        // (`GameServer.AvisarDosItensAposentados`). Ver `ItensAposentados`.
        pl.ItensQueSairam = Jandirus.Core.Items.ItensAposentados.Limpar(pl.Mochila, s.ItensVersao);

        pl.Mochila.Sanear();   // save antigo nao tem porte

        // (v0.3.0) O SCOUTER LIGADO VOLTA LIGADO -- ver `CharacterSave.ScouterLigado`. AQUI, com a mochila ja pronta: so com o
        // aparelho nela (um scouter que saiu do jogo nao religa sozinho). O `ConcederPoderes` do login so SOMA bits a este
        // campo, e o `AplicarPoderes` o junta aos das skills.
        if (s.ScouterLigado && !GameServer.ScouterAcordaDesligadoDeTeste
            && pl.Mochila.Quantos(Jandirus.Core.Items.CatalogoDeItens.Scouter) > 0)
            pl.PoderesConcedidos |= Jandirus.Net.Protocol.Poder.Scouter;

        // (v0.3.0) A ESCOLHA DO REFUGIO PELA TERRA volta do disco. Ver `CharacterSave.RefugioNaTerra`.
        pl.RefugioNaTerra = s.RefugioNaTerra;
        pl.RefugioPerguntado = s.RefugioPerguntado;   // (v0.3.0) a pergunta do refugio, uma vez so

        // SAVE ANTIGO NAO TEM CONVIVIO: o `?? new()` e o que separa "nunca conheceu ninguem" de
        // uma referencia nula que estouraria no primeiro tique de proximidade.
        pl.Social = s.Social ?? new();


        // ============================ O KARMA VOLTA DO DISCO, APARADO ============================
        // SAVE ANTIGO NAO TEM O CAMPO e cai em zero -- que e o NEUTRO com que toda alma nasce
        // (`Karma.Neutro`), entao a migracao e "nao fazer nada" e ninguem e punido por ter jogado
        // antes de o eixo existir.
        //
        // O `Somar(0, ...)` NAO E ZELO INUTIL: ele apara contra o piso e o teto de HOJE. Um save
        // gravado com um numero fora da escala -- por um admin, por uma bancada, por uma versao que
        // um dia mexa nos limites -- entraria em jogo como um karma impossivel, e o unico sintoma
        // seria um cargo abrindo (ou fechando) sem motivo aparente.
        // ====================================================================================
        pl.Karma = Jandirus.Core.Social.Karma.Somar(Jandirus.Core.Social.Karma.Neutro, s.Karma);

        pl.Visual = s.Visual;
        pl.Visual.SanearCoresBio448(s.Raca);
        if (!pl.Visual.TemCores481()) pl.Visual.LimparCores481();   // (2026-12-22, o pedido 481) uma lista de outro tamanho nao e desta versao
        // (2026-10-23) O BRINCO POTARA DE ROUPA SAI DO CORPO -- ele saiu do guarda-roupa (so enganava: roupa nao funde ninguem), e o da
        // mochila ja saiu no `Sanear` la de cima. Ver `Items.ParDePotara.TirarOsBrincosDeRoupa`.
        Jandirus.Core.Items.ParDePotara.TirarOsBrincosDeRoupa(pl.Visual);
        // (2026-10-18) O ANDROIDE CONVERTIDO DE ANTES DAS LISTAS POR RACA: o indice dele e da lista humana, e a do Androide agora tem o
        // `GochekAndroid` na frente -- ele anda um pra continuar com a mesma cara. Uma vez, pela versao. Ver `CharacterSave.CorposVersao`.
        if (s.CorposVersao < CharacterSave.VersaoDasListasPorRaca && s.Raca == "Android" && s.Ficha is { } fichaDeAntes
            && (fichaDeAntes.AndroideInfinito || fichaDeAntes.AndroideAbsorcao))
            pl.Visual.Corpo += 1;

        // (2026-10-19) O FROST DEMON MUTANTE QUE NASCEU COM A LISTA TORTA -- o `Sanear` antigo casava os tres corpos da criacao pela
        // POSICAO, e o da base foi parar na 1a supressao. Uma vez, pela versao; a marca e o conserto moram no Core
        // (`FormasDeFrost.ListaTortaDoMutante`). Personagem novo ja nasce na versao de agora (`GameServer.CreateChar`), e por isso a
        // lista legitima de um Mutante novo -- que pode casar com a mesma marca -- nunca passa por aqui.
        if (s.CorposVersao < CharacterSave.VersaoDaListaDoMutante && !GameServer.ListaTortaFicaDeTeste
            && Jandirus.Core.Races.FormasDeFrost.EhFrost(s.Raca)
            && s.Ficha?.Class == Jandirus.Core.Races.FormasDeFrost.ClasseMutante)
            pl.Visual.FormasDeFrost = Jandirus.Core.Races.FormasDeFrost.DesentortarDoMutante(pl.Visual.FormasDeFrost);
        // (2026-12-20, o pedido 466) A migracao da lista antiga termina antes de conferir os canais disponiveis.
        pl.Visual.SanearCoresFrost466(s.Raca);

        // ============================ A COR DA AURA: O JOGADOR NAO GUARDA, ELA VEM DO KI ============================
        // (2026-12-11, o pedido 363) O dono: "sincronize a cor da aura com a cor padrao dos ataques de ki do personagem" -- e
        // escolheu "Aura segue o ki". O campo da aura FICA NULO no jogador e quem le passa pelo funil `CorDeAura.DaFicha`: nulo, a
        // aura vem do `CorKi` (o `??=` logo abaixo), levada pra faixa da folha do DM (`CorDeAura.DoKi`).
        //
        // ANULAR, E NAO SO DEIXAR DE DERIVAR: todo save gravado ate hoje TEM o campo -- o sorteio de nome + instante
        // (`CorDeAura.De`) ia pro disco no primeiro `Persistir`. Com o `??=` de antes ele seguiria de override, e a aura de quem ja
        // existe nunca seguiria o ki. Anulando aqui, o personagem novo e o antigo caem na mesma conta, sem ramo de migracao, e o
        // proximo `Persistir` grava o nulo. VOLTAR O BINARIO DE ANTES E SEGURO: ele le o nulo e deriva o sorteio de novo.
        //
        // AQUI, E NAO NA HORA DE DESENHAR: este metodo e o funil unico "save -> jogador em jogo" (o `Entrar` e o unico chamador), e
        // dele a ficha sai pro `JoinAccepted`, pro `PeerLook` de todo mundo da zona e pro clone (que copia o `Visual` do dono e por
        // isso acende a aura do ki dele).
        // ==========================================================================================
        pl.Visual.CorAura = null;

        // A COR DO TIRO, o SEGUNDO sorteio do original (`CharacterCreation.dm:28-30`), pela MESMA
        // migracao de uma linha e pelas mesmas razoes -- e ela vale pra todo personagem que ja
        // existe, que e o ponto: eles nunca tiveram uma cor de tiro propria (o port usava a da
        // chama), e ganham a que teriam tido, igual em todo login. Ver `Appearance.CorKi`.
        // (2026-12-11, o pedido 363) A "MESMA migracao" e a de antes do pedido (o `??=` da aura, que virou o nulo acima). Esta linha
        // ficou sozinha, e e dela que a aura do jogador sai: ki trocado (o `ca_cor`), aura trocada.
        pl.Visual.CorKi ??= Jandirus.Core.Appearance.CorDoTiro.De(s.Nome, s.CriadoEm);

        // ============================ O BERCO: MESMA MIGRACAO, MESMO MOTIVO ============================
        // Zero = save de antes do berco (ou save de um personagem que nasceu na Terra cravada). A
        // conta e a MESMA dupla que a cor do ki acabou de usar logo acima (a aura nao a usa mais: o pedido 363) -- nome + instante
        // de criacao --, e ela esta em todo save desde sempre. Nao ha ramo "personagem velho": ele
        // ganha o berco que teria se nascesse hoje, e ganha o MESMO em todo login, pra sempre.
        //
        // AQUI, e nao no `BercoDe`, pelo mesmo motivo do `Mochila.Sanear` e da cor: este metodo e o
        // funil unico "save -> jogador em jogo". Derivando aqui, o resto do servidor pode ler
        // `pl.SeedDoBerco` como se ele sempre tivesse existido.
        // ==========================================================================================
        pl.SeedDoBerco = s.SeedDoBerco != 0
            ? s.SeedDoBerco
            : Jandirus.Core.Races.Bercos.SementeDoBerco(s.Nome, s.CriadoEm);
        pl.PertoDeCasa = s.PertoDeCasa;


        pl.Ficha = s.Ficha;
        // (2026-12-23, o pedido 482) O save de antes nao diz que tamanho mora nos mods: e o escolhido na criacao, sempre
        pl.Ficha.tamanhoNosMods = Jandirus.Core.Races.Tamanhos.Da(pl.Porte);

        // (2026-12-18, o pedido 430) Quem ja evoluiu apenas troca a folha. Nao executa a cena, o premio nem o desbloqueio outra vez.
        if (pl.Race == "Demon" && Jandirus.Core.Races.EvolucaoDemonio.EhCorpoEvoluido(pl.Visual.Corpo))
        {
            pl.Visual.Corpo = Jandirus.Core.Races.EvolucaoDemonio.PrimeiroCorpo;
            pl.Ficha.demon_evolved = true;
            pl.Ficha.demon_can_evolve = false;
        }

        pl.Alma417 = s.Alma417 ?? new();
        pl.Class = s.Ficha.Class;

        // (2026-10-26) O POTENCIAL OCULTO DO SISTEMA ANTIGO SAI DO SAVE, uma vez: o banco do potencial (o do DU) comeca do zero pra quem vem
        // de antes -- o dono escolheu zerar o estoque velho (o 1 de nascenca, os anos, a heranca, as compras, o eco de quem reencarnou). Ver
        // `Fighter.ZerarOPotencialAntigo`.
        pl.Ficha.ZerarOPotencialAntigo();

        // (2026-10-26) E O LSD DE QUEM SALVOU SOB EFEITO: o sintetizador saiu do jogo (o pedido 98 do dono), e com ele o relogio que tirava o
        // reforco. Ver `Fighter.TirarOLsdAntigo`.
        pl.Ficha.TirarOLsdAntigo();

        // (2026-10-28, o pedido 143) A MAESTRIA DE GRAVIDADE PODADA EM 50x, UMA VEZ: quem subiu acima no ritmo de antes (o de agora e 3x mais
        // lento) volta pra 50x. Ver `Fighter.PodarAMaestria`.
        pl.Ficha.PodarAMaestria();

        // (2026-10-18) OS PESOS DE ANTES: o maximo e a arte moravam na ficha (`Fighter.pesoMaximoKg`/`pesoArte`) -- agora moram no id de cada
        // peso (`PesoDeTreino`). Os pesos de fabrica da mochila levam o que a ficha tinha (o que o jogador pagou continua dele), e quem estava
        // vestido continua vestido com um deles. Os campos da ficha zeram: a migracao roda uma vez. AQUI, com a ficha do disco ja no corpo (a
        // mochila foi lida antes dela).
        if (pl.Ficha.pesoMaximoKg > 0 || pl.Ficha.pesoArte.Length > 0)
        {
            string migrado = Jandirus.Core.Items.PesoDeTreino.MigrarDaFicha(pl.Mochila, pl.Ficha.pesoMaximoKg, pl.Ficha.pesoArte);
            pl.Ficha.pesoMaximoKg = 0;
            pl.Ficha.pesoArte = "";
            if (pl.Ficha.Weighted > 0 && pl.Ficha.pesoVestido.Length == 0) pl.Ficha.pesoVestido = migrado;
        }
        else if (pl.Ficha.Weighted > 0 && pl.Ficha.pesoVestido.Length == 0) pl.Ficha.pesoVestido = Jandirus.Core.Items.CatalogoDeItens.Pesos;

        LimparODaSessao(pl.Ficha);

        // A IDADE PRECISA CHEGAR NA FICHA, e nao so no jogador: quem calcula poder e ela, e o
        // divisor de idade le daqui. Sem esta linha a curva de `Envelhecimento` receberia sempre o
        // 18 do valor inicial, e um ancia de 300 anos lutaria como um adulto no auge.
        pl.Ficha.Idade = s.Idade;
        pl.Race = Jandirus.Core.Races.FormasDeFrost.Canonica(pl.Race);
        pl.Ficha.Race = pl.Race;   // o mesmo motivo: o divisor de idade e por raca
        Jandirus.Core.Races.FormasDeFrost.RenomearNaFicha(pl.Ficha);
        // (2026-12-18, o pedido 448) Depois de ler a raca e os doadores, retirar o nucleo antigo apenas de quem traz sangue Majin.
        if (pl.Ficha.bio_lab_born && !Jandirus.Core.Races.BioAndroids.PodeTerNucleo(pl.Ficha))
        {
            pl.Ficha.bio_nucleo = "";
            pl.Ficha.bio_nucleo_usos = 0;
        }
        // (2026-12-08, o pedido 327) a classe do corpo roubado gravada com o nome do DM ("Kaio") volta como "Saiyan Kai" -- nos dois campos
        // da ficha e no jogador (o `Genome.Build` busca os stats da classe pelo nome exato)
        pl.Ficha.Class = Jandirus.Core.Forms.Catalogo.ClasseCanonica(pl.Ficha.Class);
        if (pl.Ficha.Genoma != null) pl.Ficha.Genoma.Class = Jandirus.Core.Forms.Catalogo.ClasseCanonica(pl.Ficha.Genoma.Class);
        pl.Class = Jandirus.Core.Forms.Catalogo.ClasseCanonica(pl.Class);
        // (2026-12-08, o pedido 327) ...e o Saiyan Kai que despertou o ki divino DEPOIS do desejo despertou sem o sangue (0%, e nao os 33%
        // do Kaioshin que ele era): a maestria sobe ao piso do sangue divino. A maestria so cresce, entao o piso nao tira nada de ninguem.
        if (pl.Ficha.godki is { awakened: true } kiDivino
            && string.Equals(pl.Ficha.Class, Jandirus.Core.Forms.Catalogo.ClasseRose, StringComparison.Ordinal))
            kiDivino.mastery = Math.Max(kiDivino.mastery, Jandirus.Core.Forms.DespertarDivino.MaestriaDoSangueDivino);
        pl.Pos = new Vec2(s.X, s.Y);
        pl.CriadoEm = s.CriadoEm;
        pl.ReciboCidade412 = s.ReciboCidade412 ?? "";
        pl.Viagens417 = s.Viagens417 ?? new();
        pl.Tregua412 = s.Tregua412;
        // (2026-12-11, o pedido 372) a marca da classe que o admin deu, do disco pro corpo (o `DeJogador` a devolve). Ver
        // `CharacterSave.ClasseRaraDoAdmin`.
        pl.ClasseRaraDoAdmin = s.ClasseRaraDoAdmin;

        // ============================ A SALA DO TEMPO ============================
        // AQUI, e nao no bloco de forma/disciplina do `GameServer`, porque este metodo se declara
        // (tres vezes, la em cima) o **funil unico "save -> jogador em jogo"** -- e a bancada
        // `--salateste` provou que a segunda casa nao basta: os tres campos eram escritos por
        // `DeJogador` e nunca voltavam por aqui, entao uma ida e volta pelo disco devolvia
        // "nunca entrou, sem chave, solto" pra quem estava preso.
        //
        // OS TRES DEFAULTS SAO A MIGRACAO INTEIRA. Save de antes disto existir chega com 0/false,
        // e 0/false e a resposta certa -- nao ha ramo de personagem velho porque nao ha nada que
        // distinguir. Ver `GameServer.SalaDoTempo.cs`.
        pl.SalaUltimaEntrada = s.SalaUltimaEntrada;
        pl.SalaAutorizada = s.SalaAutorizada;
        pl.SalaPreso = s.SalaPreso;
        pl.SalaDiasDaSessao = s.SalaDiasDaSessao;
        pl.SalaDilatacao = s.SalaDilatacao;
        pl.SalaPlaneta = s.SalaPlaneta ?? "";

        // O SELO, com o mesmo padrao de migracao das tres de cima: ausente = solto. O objeto vazio
        // (e nao `null`) porque o tique pergunta `pl.Selo.Preso` por corpo, sem `?.` -- ver o campo
        // `ServerPlayer.Selo`.
        pl.Selo = s.Selo ?? new Jandirus.Core.Combat.Selo();
    }
}
