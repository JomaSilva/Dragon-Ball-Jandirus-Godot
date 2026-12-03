using System.Text.Json;

namespace Jandirus.Core.Npc;

/// <summary>
/// UM DEGRAU DA FICHA PRONTA DE UM CHEFE -- o `BEV_FREEZA2_BPS[i]` do original.
///
/// ============================ O CHEFE NAO TEM UM BP: TEM UMA LISTA ============================
/// A pergunta do dono era exatamente esta -- *"o freeza do planeta vegeta nao transforma enquanto o
/// freeza de namek transforma"* -- e a resposta do DM nao esta na IA: os dois sao o MESMO mob
/// (`mob/npc/Enemy/EventBoss`), pela MESMA fabrica (`init_event_boss`, BossEvents.dm:205), com o
/// MESMO `ai_no_powerup = 1` (BossEvents.dm:181) e o mesmo cerebro. O que difere e o DADO:
///
///   Vegeta -- `#define BEV_FREEZA1_BP 530000`                        (BossEvents.dm:53) um ESCALAR
///   Namek  -- `BEV_FREEZA2_BPS = list(530000, 1e6, 2e6, 3e6, 4e6)`   (BossEvents.dm:54) uma LISTA
///
/// O Freeza de Vegeta nao transforma porque **a lista dele tem um item so**. E por isso este tipo
/// existe: com ele, "transforma" e "nao transforma" sao o mesmo campo com tamanhos diferentes, e
/// nao dois caminhos de codigo que alguem tem que lembrar de manter iguais.
/// ==========================================================================================
/// </summary>
public sealed class EstagioDeChefe
{
	/// <summary>O BP PINADO deste degrau. E promessa, nao media: ver <see cref="MoldeDeNpc.AscendePorDecisao"/>.</summary>
	public double Bp;

	/// <summary>
	/// A forma do <see cref="Forms.Catalogo"/> em que o corpo entra ao chegar neste degrau. Vazio =
	/// o degrau nao mexe na escada (e o caso do Freeza, cuja "forma" no DM e a troca de ICONE --
	/// `BEV_FREEZA2_ICONS`, BossEvents.dm:79).
	/// </summary>
	public string Forma = "";

	/// <summary>
	/// A APARENCIA deste degrau (caminho de sprite de corpo). O `boss2.icon = BEV_FREEZA2_ICONS[s2_form]`
	/// de `freeza_transform` (BossEvents.dm:668). Vazio = nao troca de corpo.
	/// </summary>
	public string Corpo = "";

	/// <summary>
	/// A FRACAO DE VIDA DO PIOR MEMBRO que faz este degrau ACABAR -- `BEV_FREEZA2_THRESHOLDS`
	/// (BossEvents.dm:67), lido com o indice do degrau ATUAL (`THRESHOLDS[s2_form]`, :590).
	///
	/// Negativo = degrau final: nada o encerra. E o unico jeito de a lista acabar.
	///
	/// ============================ O GATILHO E DE DANO, NAO DE DECISAO ============================
	/// Quem le isto e o <c>TickDoRoteiro</c> do servidor, nao o cerebro. A transformacao de chefe no
	/// original NAO e uma escolha da IA: e um estagio disparado pelo membro mais ferido e executado
	/// pelo controlador do evento (BossEvents.dm:588-590), que tambem CURA e reancora o gatilho.
	/// ==========================================================================================
	/// </summary>
	public double GatilhoMembro = -1;

	/// <summary>
	/// Quanto do dano ja levado o corpo recupera ao ENTRAR neste degrau -- `BEV_FREEZA2_TRANSFORM_HEAL`
	/// (BossEvents.dm:69, 0,5 = "um membro a 80% volta pra 90%").
	/// </summary>
	public double Cura = 0.5;

	/// <summary>O que a zona ouve quando o degrau vira. Vazio = silencio.</summary>
	public string Anuncio = "";

	/// <summary>
	/// (v0.3.0) A CENA deste degrau, quando ele NAO entra numa forma do catalogo -- o `"cena"` do `npcs.json`
	/// (`Forms.Cinematicas.CenaDeChefePorNome`). O degrau de forma toca a cena da forma; o de corpo novo (o Freeza) e o que nao
	/// trocava nada visivel (o Cell) eram mudos. O primeiro degrau (o nascimento) nunca a toca: quem chega tem a cena da
	/// chegada (`GameServer.AnunciarChegadaDoChefe`).
	/// </summary>
	public Forms.Cinematicas.CenaDeChefe Cena;

	/// <summary>O nome da cena como esta escrito no arquivo -- so pra o <see cref="MoldeDeNpc.Problemas"/> acusar o que nao existe.</summary>
	public string NomeDaCena = "";

	/// <summary>
	/// (v0.3.0) O CORPO DE BIO-ANDROIDE deste degrau (`Races.BioAndroids`: 2 imperfeito, 3 semi-perfeito, 4 perfeito; 0 = nao
	/// mexe) -- o `"degrauDoBio"`. O Cell veste o corpo do degrau como o jogador bio veste o dele (`GameServer.SubirDegrauDoBio`):
	/// sem isto a cena de evolucao acabaria no corpo de antes. So o DESENHO: o BP do chefe e o pinado.
	/// </summary>
	public int DegrauDoBio;

	/// <summary>
	/// (2026-11-02, o pedido 229) O CORPO DO MAJIN BOO deste degrau -- o `"corpoDoBoo"`: 1 = Fat Boo, 2 = Super Boo, 3 = Kid Boo (as folhas
	/// da saga do Majin jogador e a da Forma Pura, `SagaDoBuu.IndiceDoCorpoDoBoo`); 0 = nao mexe. Como o <see cref="DegrauDoBio"/>, so o
	/// DESENHO (a folha, a cor dela e sem roupa): o que cada degrau FAZ (o Super nocauteia e absorve) continua na saga
	/// (`GameServer.AjustarOBooAoDegrau`).
	/// </summary>
	public int CorpoDoBoo;

	/// <summary>
	/// (2026-10-21) O NOME QUE O JOGADOR LE ao escolher esta etapa na mente ("Forma Final", "Perfeito").
	/// Vazio = "Etapa N". Nao muda o anuncio da saga.
	/// </summary>
	public string Nome = "";
}

/// <summary>
/// O QUE ESTE CORPO E NO MUNDO -- e a unica pergunta que o recorte do dono precisa responder.
///
/// ============================ A TAXONOMIA E DO PROPRIO DM, E ELA JA ERA O RECORTE ============================
/// O original nao tem um campo destes, mas tem a mesma divisao escrita em TIPO DE MOB, e as tres
/// classes fazem coisas diferentes no `NPCTicker`:
///
///   `mob/npc/Citizen`          (PlanetPopulation.dm:64)  -- pacifico ate apanhar, BP FIXO
///   `mob/npc/Enemy/*`          (NPClist.dm, NPCspawner.dm) -- hostil de nascenca, BP acompanha a media
///   `mob/npc/Enemy/EventBoss`  (BossEvents.dm:170)       -- roteirizado, BP PINADO pelo evento
///
/// O pedido do dono -- *"cidadao sim, chefe de saga sim, inimigo comum nao"* -- e um corte NESTA
/// linha, e por isso ele e um CAMPO DO DADO e nao um `if` no spawner nem uma lista de ids escrita
/// no codigo: o recorte precisa ser afirmavel pela bancada (*"nenhum inimigo comum nasce hoje"*),
/// e uma lista de ids no codigo envelhece calada no dia em que alguem acrescentar um molde novo.
/// Ver <see cref="Povoamento.PodeNascer"/>.
/// ========================================================================================================
/// </summary>
public enum TipoDeNpc
{
	/// <summary>Habitante. Nasce no planeta da raca dele e **nao ataca ninguem sozinho**.</summary>
	Cidadao,

	/// <summary>Inimigo comum de ambiente. **DESLIGADO hoje** -- ver <see cref="Povoamento"/>.</summary>
	Inimigo,

	/// <summary>Chefe de saga: tem <see cref="MoldeDeNpc.Estagios"/> e quem o move e o roteiro.</summary>
	Chefe,

	/// <summary>
	/// O LUTADOR DE TORNEIO (`mob/npc/Enemy/TourneyFighter`, `Tournament.dm:66`): nasce na hora pra
	/// preencher a chave, luta so contra o oponente designado (a presa e imposta pelo torneio) e
	/// some no fim. Nao e cidadao (nao tem vida diaria) nem inimigo (o recorte do dono nao o barra)
	/// nem chefe (nao tem roteiro). O plano de povoamento tambem nao o aceita: ele so nasce pelo torneio.
	/// </summary>
	Lutador,

	/// <summary>
	/// O VILAO AVULSO das "quests de viloes" (item 12 do playtest de 2026-10-10; ver <see cref="VilaoAvulso"/>):
	/// nasce pelo EVENTO -- nunca pelo povoamento --, caca jogador como todo papel que nao e pacifico, rende
	/// karma a quem o derrota e vai embora no prazo. Nao e <see cref="Inimigo"/> de proposito: aquele e o
	/// inimigo de AMBIENTE, que o recorte do dono mantem desligado (`Povoamento.InimigoComumLigado`), e este e
	/// um evento com teto, relogio e aviso -- o proprio dono pediu. Nem <see cref="Chefe"/>: nao tem roteiro
	/// de estagios, e as sagas nao sabem que ele existe.
	/// </summary>
	Vilao,

	/// <summary>
	/// O BICHO (pedido do dono em 2026-10-10; ver <see cref="Animais"/>): lobo, leao, vaca, galinha. Nao e gente
	/// -- nao tem raca, skill, forma nem fala --, tem forca FIXA por especie, so bate corpo a corpo, MORRE quando
	/// cai e deixa uma carcaca com carne. Nasce pela fauna do planeta (`GameServer.Animais.cs`), nunca pelo
	/// povoamento. Nao e <see cref="Inimigo"/> de proposito: aquele continua desligado, e este e outra regra.
	/// </summary>
	Animal,

	/// <summary>
	/// (2026-10-18) O SOLDADO DE SAGA -- a TROPA que um chefe traz (`TropaDaSaga`): os soldados do Freeza em Namek. O pedido do dono, em
	/// resumo: com o Freeza em Namek, muitos soldados NPC de raca alienigena pelo planeta, atacando os Namekuseijins e pegando as Esferas do
	/// Dragao do chao -- que so voltam derrotando quem as pegou --, de armadura Saiyajin / do exercito do Freeza. Nasce pelo EVENTO, enquanto o
	/// chefe dele esta no planeta, e vai embora com ele -- nunca pelo povoamento. Nao e <see cref="Inimigo"/> de proposito (aquele e o inimigo de AMBIENTE, que o recorte do
	/// dono mantem desligado), nem <see cref="Vilao"/> (sem prazo nem karma): quem o dirige e `GameServer.GuiarOSoldado`.
	/// </summary>
	Soldado,
}

/// <summary>
/// O MOLDE: a receita de onde sai uma ficha de NPC. **Dado, nao codigo.**
///
/// ============================ POR QUE ISTO NAO E UMA CLASSE POR INIMIGO ============================
/// A tentacao e escrever `class Saibaman : Npc` e por os numeros no construtor. O original nao faz
/// isso e a razao aparece em `PlanetPopulation.dm:359-445`: os "tipos" de NPC de la
/// (`make_saiyan_commoner`, `make_saiyan_royal`, `make_human`, `make_namek`, `make_guru`) sao a MESMA
/// receita com faixas diferentes -- raca, classe, faixa de BP, genero, nome, cabelo, armadura. Um tipo
/// novo nao precisa de codigo novo; precisa de uma linha de dado.
///
/// E o dono afina a dificuldade sem recompilar: <c>Assets/Data/npcs.json</c> e lido no boot como o
/// `skills.json`, o `races.json` e o `niveis.json` ja sao. Trocar `bpMin`/`bpMax`/`bpRelativo` num
/// arquivo de texto e reiniciar o servidor e o ciclo inteiro.
/// ==============================================================================================
///
/// ============================ E POR QUE NAO HA "FICHA DE NPC" NENHUMA ============================
/// O molde e a RECEITA. O que ele produz e um <see cref="Stats.Fighter"/>, um
/// <see cref="Skills.SkillBook"/>, um <see cref="Skills.NiveisDeSkill"/> e um
/// <see cref="Forms.EstadoDeForma"/> -- os MESMOS quatro objetos que um jogador tem, montados pelas
/// MESMAS funcoes (`Birth.Nascer`, `SkillBook.Aprender`, `EstadoDeForma.Avaliar`). Uma segunda
/// estrutura "igual mas de NPC" divergiria no primeiro campo novo, e a divergencia apareceria em jogo
/// como "o NPC nao sente o que eu sinto".
/// ============================================================================================
/// </summary>
public sealed class MoldeDeNpc
{
	/// <summary>(2026-11-02, o pedido 227) Uma copia rasa, pro molde de um povo novo: quem a pega troca as listas que muda, nao as edita.</summary>
	public MoldeDeNpc Copiar() => (MoldeDeNpc)MemberwiseClone();

	/// <summary>Chave do molde. E por ela que o mundo, o admin e o save pedem um NPC.</summary>
	public string Id = "";

	/// <summary>Nome de exibicao quando <see cref="Nomes"/> esta vazio.</summary>
	public string Nome = "";

	/// <summary>Nomes possiveis (o `npc_random_name`, PlanetPopulation.dm:349). Sorteado.</summary>
	public string[] Nomes = [];

	/// <summary>
	/// NOMES POR RACA -- o `npc_random_name(race)` do original inteiro, e nao so uma das pools.
	///
	/// ============================ O MOLDE DO CIDADAO NAO SABE DE QUE RACA ELE E ============================
	/// Um molde de inimigo crava a raca (`racas: ["Saiyan"]`) e por isso a lista plana
	/// <see cref="Nomes"/> basta pra ele. O molde de CIDADAO nao crava: a raca so e conhecida depois
	/// do sorteio, porque ela vem do berco do planeta onde o corpo esta nascendo. Uma lista plana ali
	/// daria nome de Saiyajin a um Namekuseijin.
	///
	/// E o original tem exatamente esta forma -- um `switch(race)` com uma pool por raca
	/// (PlanetPopulation.dm:349-354) --, so que como codigo. Aqui e dado, e por isso o dono acrescenta
	/// nomes de uma raca nova sem recompilar.
	/// ==================================================================================================
	///
	/// Raca sem pool cai no <see cref="Nomes"/>, e depois no <see cref="Nome"/> -- que e o
	/// `return "Stranger"` do original com outro texto.
	/// </summary>
	public Dictionary<string, string[]> NomesPorRaca = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>
	/// O QUE ELE E NO MUNDO -- ver <see cref="TipoDeNpc"/>. Escrito no `npcs.json` como
	/// `"tipo": "cidadao" | "inimigo" | "chefe"`, e **obrigatorio**: o padrao do C# seria
	/// `Cidadao`, e um molde de inimigo que esquecesse a linha passaria pelo recorte do dono
	/// disfarcado de habitante. `Problemas()` recusa o molde sem tipo declarado.
	/// </summary>
	public TipoDeNpc Tipo = TipoDeNpc.Cidadao;

	/// <summary>O `tipo` estava escrito no arquivo? So pra `Problemas()` poder exigir. Ver acima.</summary>
	public bool TipoDeclarado;

	/// <summary>
	/// O bloco `"animal": { ... }` -- so os moldes do tipo <see cref="TipoDeNpc.Animal"/> o tem. Nulo nos outros.
	/// Ver <see cref="FichaDeAnimal"/>.
	/// </summary>
	public FichaDeAnimal? Animal;

	/// <summary>
	/// ============================ UMA ALMA DO OUTRO MUNDO (dono, 2026-10-16) ============================
	/// *"colocar npcs no outro mundo, npcs mortos com a aureula etc, no inferno tb"*. O corpo nasce MORTO, de AUREOLA e DE PE
	/// (`GameServer.FazerMortoDoAlem`) e continua sendo um habitante como outro qualquer: passeia, conversa -- com as frases do lugar
	/// (`rotina.json`, `conversaDoAlem` e `conversaDoInferno`) --, treina e chama pra spar. A segunda morte dele nao o leva a mesa do
	/// Enma como a de um jogador: ele se recompoe ali mesmo (`GameServer.AlmaSeRecompoe`). Escrito `"alma": true` no molde.
	///
	/// SO HABITANTE E ALMA (`Problemas`): o chefe que volta no Inferno nasce por outra porta (<see cref="ViloesDoInferno"/>), e os
	/// outros tipos nao nascem pelo povoamento.
	/// ===============================================================================================
	/// </summary>
	public bool Alma;

	/// <summary>
	/// (2026-10-16) NOMES QUE NAO SE REPETEM (`"nomesUnicos": true`): cada corpo vivo do molde tem um nome da lista que nenhum outro
	/// usa (`GameServer.NomeLivre`). Os cinco Supremos Kaiohs do Ceu sao cinco pessoas -- o sorteio puro daria dois "Shin" em 96 de
	/// cada 100 povoamentos.
	/// </summary>
	public bool NomesUnicos;

	/// <summary>
	/// (2026-10-19) ELE SAI VAGANDO? -- o `idle_wandering` do `mob/npc/Citizen` (PlanetPopulation.dm:79, ligado em todo habitante),
	/// escrito `"vagueia": false` no molde de quem NAO sai do lugar: o Grande Patriarca de Namek (`idle_wandering = 0`, :219 -- ver
	/// <see cref="Patriarca"/>). Falso, a vida diaria nao passeia nem entra em spar -- conversa e treina ali mesmo (`Ai.Rotina.Parado`)
	/// -- e o embaralho do planeta vazio o deixa onde esta (`GameServer.PasseiaSozinho`): o lugar dele e o papel dele.
	/// </summary>
	public bool Vagueia = true;

	/// <summary>
	/// (2026-11-01, o adendo 210l) DE SCOUTER EQUIPADO (`"scouter": true`): o corpo nasce com o scouter LIGADO no rosto -- o mesmo bit que o
	/// equipar do jogador acende (`Poder.Scouter`), que o pacote da aparencia le pra desenhar a folha do item (`Items.EquipamentoNoCorpo`). O
	/// dono, dos tres da saga Saiyajin: *"Os 3 usam scouter tb equipado"*. Falso, o NPC sem scouter de sempre.
	/// </summary>
	public bool Scouter;

	// =====================================================================
	// QUEM ELE E
	// =====================================================================

	/// <summary>
	/// Pool de racas. Vazio = as racas jogaveis do planeta do spawn
	/// (<see cref="Races.CharacterDraft.RacasDoPlaneta"/>) -- a MESMA tabela que a criacao de
	/// personagem oferece, e nao uma segunda lista pra manter em dia.
	/// </summary>
	public string[] Racas = [];

	/// <summary>
	/// A CLASSE/LINHAGEM CRAVADA. Vazio = sorteada pelo `Class_Spread` do proto, como a de jogador.
	///
	/// O DM crava a classe nos NPCs por um motivo tecnico que este port nao tem (`Class` != "None"
	/// faz o `stat&lt;Raca&gt;()` pular um `input()` que TRAVA mob sem client -- PlanetPopulation.dm:314),
	/// mas o efeito de desenho vale aqui tambem: um chefe nao pode sortear a propria classe, porque
	/// a classe muda o poder e o BP dele e promessa.
	/// </summary>
	public string Classe = "";

	/// <summary>Generos possiveis. O `pick("male","male","male","female")` do DM e uma lista com repeticao.</summary>
	public string[] Generos = ["Male"];

	/// <summary>
	/// ============================ A ROUPA CRAVADA -- E O JEITO DE UM CHEFE SE VESTIR ============================
	/// Nomes de ARQUIVO de peca ('Clothes_LongSleeveShirt', 'Armor_Elite'), como o DM os escreve.
	/// Vazio = o corpo se veste pela raca (<see cref="RoupaDeNpc"/>); preenchido, isto VENCE o
	/// sorteio racial inteiro.
	///
	/// E ele existe porque o original faz exatamente isto e nao outra coisa: a roupa de chefe la e
	/// escrita A MAO, boss por boss, dentro da fabrica de cada um --
	///
	///   Androide 17 -- `npc_wear_simple(M17, /obj/items/clothes/LongSleeveShirt)`   BossEvents.dm:499
	///   Androide 18 -- `npc_wear_simple(M18, /obj/items/clothes/ShortSleeveShirt)`  BossEvents.dm:508
	///
	/// -- e o comentario da primeira diz por que a tabela racial nao serve pra eles: *"roupa casual
	/// (nada de Namek/armadura Saiyajin)"*. Freeza, Cell e Boo nao aparecem nessa lista porque o DM
	/// **nao os veste**: o corpo deles E o desenho.
	///
	/// ISTO E O QUE TIRA O CHEFE DO SORTEIO, e por construcao e nao por regra escrita: quem tem
	/// roteiro nao chega ao `switch` da tabela racial (ver `GameServer.AparenciaDeNpc`). Um chefe sem
	/// esta linha nasce com o corpo dele e mais nada -- que e o certo pra quem o sprite ja veste.
	/// ========================================================================================================
	/// </summary>
	public string[] Roupa = [];

	/// <summary>
	/// (v0.3.0) O CABELO CRAVADO, pelo nome do catalogo ("Vegeta") -- o `npc_apply_hair(M, "Vegeta", ...)` do
	/// `make_saiyan_elite` (PlanetPopulation.dm:379). Vazio (ou um nome que o catalogo nao tem), o cabelo e sorteado como
	/// o de todo NPC.
	/// </summary>
	public string Cabelo = "";

	/// <summary>
	/// (2026-10-24) A COR CRAVADA DO CABELO, em [r, g, b] -- os tres numeros do `npc_apply_hair(M, "Long", r, g, b)` dos androides do DM
	/// (BossEvents.dm:497 e :506: o 17 preto, a 18 "loira via codigo"). SOMADA na arte, como no original (a tinta de soma do cliente). Nula,
	/// a cor de fabrica da folha.
	/// </summary>
	public Appearance.Rgb? CorDoCabelo;

	/// <summary>
	/// (2026-10-24) O CORPO CRAVADO, pelo nome da folha -- o `icon` que a fabrica do DM escreve (`BEV_A17_ICON = 'NewPaleMale.dmi'`,
	/// BossEvents.dm:81). Uma folha da lista da raca vira o indice dela; a FOLHA PROPRIA de um personagem, que ninguem escolhe na criacao
	/// (a da Androide 18), viaja num indice reservado -- ver `Npc.Androides`. Vazio (ou um nome que nenhum dos dois tem), sorteado.
	/// </summary>
	public string Corpo = "";

	/// <summary>
	/// (2026-11-05, o pedido 230h) A COR CRAVADA DA PELE, em [r, g, b] -- o Jeice, de corpo de humano e pele vermelha (o dono: *"usa o body de
	/// um humano mas com pele vermelha"*). Numa raca de cor livre (Majin, Kai) e a cor dela, SOMADA; numa raca sem cor livre a tela a pinta em
	/// MATIZ sobre a folha (`VisualCatalog.PeleEmMatiz`). Escrita depois do saneamento (`GameServer.AparenciaDeNpc`). Nula, a pele da folha.
	/// </summary>
	public Appearance.Rgb? CorDaPele;

	/// <summary>
	/// (2026-11-05, o pedido 230i) O CORPO 20% MAIOR que o de uma pessoa normal -- o Recoome (o dono: *"com escala de tamanho 20% maior q uma
	/// pessoa normal"*). Vai no bit 3 do segundo byte de marcas do `S2C.PeerLook`; a tela o desenha pelo `CharacterVisual.PorteDoCorpulento`.
	/// </summary>
	public bool Corpulento;

	/// <summary>
	/// (2026-11-05, o pedido 230f) A VELOCIDADE DO PASSO, sobre a do corpo -- o Burter, *"veloz"* (o dono). 1 = a de sempre. Lida no passo da
	/// IA (`GameServer.PassoDaIa`).
	/// </summary>
	public double Velocidade = 1;

	/// <summary>
	/// (2026-11-05, o pedido 230g) QUEM PARA O TEMPO -- o Guldo, *"ele para o tempo no planeta [...] so ele pode se mover"* (o dono): no tique da
	/// IA dele, com um jogador perto e o folego de volta, ele para o tempo do planeta por 3 s (`GameServer.TempoParado.cs`).
	/// </summary>
	public bool ParaOTempo;

	/// <summary>
	/// (v0.3.0) AS RACAS DOADORAS de um molde Bio-Androide (`"sangueDoBio"`) -- o Cell do anime foi feito do sangue de Goku e
	/// Vegeta, Piccolo, Freeza e dos humanos. Sozinho um bio nao tem dom nenhum (`Races.SangueDoBio`); e daqui que o NPC
	/// tira os dele. Vazio em todo molde que nao e bio.
	/// </summary>
	public string[] SangueDoBio = [];

	// =====================================================================
	// PODER
	// =====================================================================

	/// <summary>Faixa de BP sorteada (linear, como o `rand(2000,5000)` do DM). Ignorada se ha estagios.</summary>
	public double BpMin, BpMax;

	/// <summary>
	/// MULTIPLO DA MEDIA DO SERVIDOR. Zero = usa a faixa fixa.
	///
	/// E o `NPCTicker` base (NPClist.dm:72): `BP = max(BP, rand(AverageBP * 0.5 * quality, ...))` --
	/// o bicho de mundo ACOMPANHA os jogadores, e o `Bosses.dm:19` faz o mesmo pra cima
	/// (`max(AverageBP*2.8, BP)`).
	///
	/// **ESTE CAMPO TROCA DETERMINISMO POR DIFICULDADE, e a troca e por molde**: um molde com faixa
	/// fixa da o mesmo NPC em qualquer servidor com a mesma semente; um molde relativo da um NPC que
	/// depende de quem esta online. As duas coisas sao desejaveis em lugares diferentes, e por isso
	/// sao dois campos e nao um interruptor global.
	/// </summary>
	public double BpRelativo;

	/// <summary>Piso absoluto quando <see cref="BpRelativo"/> manda (servidor vazio nao gera NPC de BP 0).</summary>
	public double BpPiso = 1;

	// =====================================================================
	// SKILLS -- o orcamento, e nao a lista
	// =====================================================================

	/// <summary>Marcos de partida (o `MarcosIniciais` do jogador e 3).</summary>
	public int MarcosBase = 3;

	/// <summary>
	/// Marcos por POTENCIA DE DEZ de BP. E a peca que amarra poder e pericia: um bicho de 1e6 de BP
	/// tem 6 decadas, um de 1e9 tem 9 -- e a diferenca entre eles deixa de ser so o numero do soco.
	///
	/// ============================ POR QUE UMA TABELA, E NAO O ACUMULO DO JOGADOR ============================
	/// Porque o acumulo do jogador AINDA NAO EXISTE neste port: `PrepararSkills` da 3 marcos e nada
	/// mais os aumenta fora do admin (GameServer.Skills.cs:32,57). No dia em que o marco por progresso
	/// entrar, esta linha vira uma chamada aquela funcao e o NPC passa a pagar o mesmo preco que o
	/// jogador -- que e o unico jeito honesto de responder "quantas skills um BP desses compra?".
	/// ==================================================================================================
	/// </summary>
	public double MarcosPorDecada = 1.5;

	/// <summary>
	/// A VOCACAO: prefixos de typepath na ordem de preferencia. O sorteio gasta os marcos NESTA ordem,
	/// e o que sobra vai por tier crescente.
	///
	/// E o que faz um bicho ser lutador de corpo ou de Ki sem ninguem escrever a lista de skills dele:
	/// as skills continuam vindo da arvore da raca (que o `SkillBook` ja cobra), a vocacao so escolhe
	/// por onde comecar.
	/// </summary>
	public string[] Vocacao = [];

	/// <summary>
	/// Skills ENSINADAS (`SkillBook.Dar`) -- as que nao se compram. E o caminho do Kaio-ken e da
	/// Genkidama (skill solta, que nao pende de arvore nenhuma: ver SkillBook.cs:134) e o kit fixo
	/// de um chefe.
	/// </summary>
	public string[] Dadas = [];

	/// <summary>
	/// OS TALENTOS -- o que VARIA de um corpo pro outro do MESMO molde (dono, 2026-10-12: *"sinto q os npcs em geral
	/// como os viloes aleatorios q dao karma e os npcs do mundo em si n estao com mt variedade de skills, n vi nenhum
	/// com after image por exemplo, eles deveriam ter mais variedade"*).
	///
	/// A <see cref="Vocacao"/> gasta os marcos numa ordem fixa e as <see cref="Dadas"/> sao as mesmas pra todo mundo:
	/// dois viloes do mesmo molde nasciam com o MESMO kit de luta, e nenhum com a Afterimage. Esta e a lista de onde
	/// cada corpo SORTEIA, pela semente dele, <see cref="QuantosTalentos"/> skills a mais -- ENSINADAS, como as dadas.
	///
	/// Cada entrada e um typepath, com um `@nivel` opcional no fim: `/datum/skill/mind/Basic_Ki_Control@30` da a skill
	/// ja no degrau que abre o `Guided_Ball` (quando o nivel geral do molde e maior, vale o do molde).
	/// Ver <see cref="SorteioDeNpc.SortearTalentos"/>.
	/// </summary>
	public string[] Talentos = [];

	/// <summary>
	/// QUANTOS talentos cada corpo sorteia, em media: a parte inteira e garantida e a fracao e a chance de mais um
	/// (1,5 = um sempre, e um segundo em metade dos corpos). Zero = molde sem talento, que e o padrao.
	/// </summary>
	public double QuantosTalentos;

	/// <summary>
	/// O DEGRAU em que as skills deste NPC nascem (0..100), aplicado a tudo que ele sabe.
	///
	/// Nao e enfeite: e o nivel que abre capacidade. Voar pede `Ki_Unlocked` no nivel 50
	/// (`GameServer.Voo.cs:118`) -- um NPC com a skill no nivel 1 tem a skill e nao levanta do chao.
	/// </summary>
	public double NivelDasSkills;

	/// <summary>
	/// (2026-10-30, o pedido 176) TODA A VOCACAO NO LIVRO -- o Bills, o dono: *"por ser um dos chefes mais fortes skills no maximo"*. Alem do
	/// orcamento de marcos de sempre, o sorteio compra cada skill das arvores da <see cref="Vocacao"/> que a ficha puder aprender (as mesmas
	/// portas do jogador), e o <see cref="NivelDasSkills"/> as poe no nivel. Ver `SorteioDeNpc.ComprarTodaAVocacao`.
	/// </summary>
	public bool TodasDaVocacao;

	/// <summary>Degraus especificos, quando um chefe precisa de um nivel que a faixa geral nao daria.</summary>
	public Dictionary<string, double> Niveis = new(StringComparer.Ordinal);

	// =====================================================================
	// FORMAS
	// =====================================================================

	/// <summary>
	/// LIBERA A ESCADA ATE ONDE O BP ALCANCA -- subindo degrau a degrau pelo
	/// <see cref="Forms.EstadoDeForma.Proxima"/>, que e o MESMO seletor da tecla C.
	///
	/// Assim um NPC nunca tem uma forma que um jogador daquele BP nao teria, e nunca falta uma que
	/// ele teria: a coerencia nao e conferida, ela e consequencia de usar o funil de producao.
	/// </summary>
	public bool EscadaAutomatica = true;

	/// <summary>Formas cravadas (ids do <see cref="Forms.Catalogo"/>), pra quando o chefe precisa de uma que a escada nao daria.</summary>
	public string[] Formas = [];

	/// <summary>Maestria (0..100) nas formas liberadas. E ela que abre o degrau seguinte da escada.</summary>
	public double Maestria;

	/// <summary>
	/// (2026-10-22) O REPOUSO QUE O MOLDE IMPOE (um id do <see cref="Forms.Catalogo"/>; vazio = o que a escada da raca e da classe derivaria,
	/// `Catalogo.PisoDaEscada`). O Freeza das sagas virou Frost Demon MUTANTE, e o Mutante jogador nasce na 1a supressao (0,25x): o chefe
	/// repousa na forma base (`frost5`, 1x), como repousava quando era Frost Demon comum, e expressa o BP pinado do degrau. Quem o le e o
	/// `Perfil` do servidor, que o entrega ao catalogo como `PerfilDeFormas.PisoProprio`.
	/// </summary>
	public string Repouso = "";

	// =====================================================================
	// O QUE A FICHA DECLARA SOBRE O COMPORTAMENTO
	// =====================================================================

	/// <summary>
	/// ============================ "TEM A FORMA E NAO A USA" ============================
	/// Este e o campo que responde ao pedido do dono, e ele e DIFERENTE de nao ter a forma: um chefe
	/// com <see cref="Formas"/> preenchidas e este campo em `false` **conhece** a transformacao (o
	/// `Despertou()` dele devolve verdadeiro, o multiplicador existe, o sprite existe) e mesmo assim
	/// nunca sobe por conta propria. Quem o move e o roteiro (<see cref="Estagios"/>).
	///
	/// E o `ai_no_powerup` do original (NPCAI.dm:64), ligado nos quatro mobs roteirizados
	/// (Tournament.dm:78, MajinSaga.dm:303 e :480, BossEvents.dm:181) com o comentario que diz tudo
	/// numa frase: *"BP anunciado = BP real (sem surto de tier)"*.
	///
	/// NO DM ELE COBRE DUAS COISAS e aqui cobre uma: la o `npc_try_transform()` e chamado de DENTRO
	/// do `npc_power_up()` (NPCAI.dm:254), entao a mesma flag desliga o surto de BP e a transformacao.
	/// O surto de BP (`NPCAscension`, `BPBoost`) nao esta portado; quando estiver, le este campo --
	/// nao um segundo. (2026-10-23: a Ascensao que entrou e a do dono, e ela e SO DE JOGADOR -- "NPC fica
	/// como esta" --, entao o surto de NPC continua de fora; ver `Races.Ascensao`.)
	/// ================================================================================
	/// </summary>
	public bool AscendePorDecisao = true;

	/// <summary>
	/// Temperamento -- `behavior_vals` (NPCAI.dm:76) e os defaults `INT_DEFAULT 35` / `AGGR_DEFAULT 50`
	/// / `INT_BOSS 85` / `AGGR_BOSS 75` (NPCAI.dm:8-29). Escritos na ficha aqui porque sao dela; quem
	/// os LE e a decisao, que vem depois.
	/// </summary>
	public double Inteligencia = 35, Agressividade = 50, Coragem = 50, Furia = 50;

	/// <summary>
	/// O PERFIL DE COMBATE do molde -- `"perfil": { "voa": 0.5, "ki": 0.6 }`: a fracao dos corpos
	/// deste molde que saem VOANDO e a que sai USANDO KI (raio e sopro). Ausente = 1 e 1, que e o
	/// comportamento de sempre; 0 e 0 = so corpo a corpo. Sorteado por corpo pela semente dele
	/// (`PerfilDeCombate.Sortear`), como todo o resto do sorteio de NPC. Ver `Core/Ai/PerfilDeCombate.cs`.
	/// </summary>
	public double ChanceDeVoar = 1, ChanceDeKi = 1;

	/// <summary>A ficha pronta, degrau a degrau. Vazia = bicho de mundo (BP sorteado, sem roteiro).</summary>
	public EstagioDeChefe[] Estagios = [];

	/// <summary>Chefe e quem tem roteiro. DERIVADO -- um `bool Chefe` ao lado seria a mesma verdade duas vezes.</summary>
	public bool EhChefe => Estagios.Length > 0;

	/// <summary>
	/// O que ha de contraditorio neste molde. Vazio = coerente.
	///
	/// Nao e paranoia: o arquivo e editado a mao pelo dono, e um molde incoerente falha CALADO --
	/// o NPC nasce e so quem estiver olhando o combate percebe que ele nunca transforma.
	/// </summary>
	public List<string> Problemas()
	{
		var p = new List<string>();
		if (Id.Length == 0) p.Add("molde sem id");
		if (ChanceDeVoar < 0 || ChanceDeVoar > 1) p.Add($"molde '{Id}': perfil.voa = {ChanceDeVoar}, fora de [0, 1]");
		if (ChanceDeKi < 0 || ChanceDeKi > 1) p.Add($"molde '{Id}': perfil.ki = {ChanceDeKi}, fora de [0, 1]");

		// O TIPO E EXIGIDO, e nao herdado do padrao do C#: ver <see cref="Tipo"/>. Um molde de
		// inimigo sem a linha viraria "cidadao" e ATRAVESSARIA o recorte do dono -- exatamente o
		// modo de falha da armadilha 5 da PARTE 3 ("silencio no lugar de erro").
		if (!TipoDeclarado)
			p.Add($"'{Id}': sem 'tipo' -- declare \"cidadao\", \"inimigo\" ou \"chefe\". Sem ele o "
				+ "recorte do dono (inimigo comum nao nasce) nao teria como distinguir este molde.");

		// TIPO E ROTEIRO SAO A MESMA VERDADE e tem que concordar: `EhChefe` e derivado dos estagios
		// (e continua sendo a autoridade de quem tem roteiro), e o `Tipo` e o que o povoamento le.
		if (EhChefe && Tipo != TipoDeNpc.Chefe)
			p.Add($"'{Id}': tem roteiro de estagios mas o tipo e '{Tipo}' -- chefe e quem tem roteiro.");
		if (!EhChefe && Tipo == TipoDeNpc.Chefe)
			p.Add($"'{Id}': tipo 'chefe' e nenhum estagio -- um chefe sem ficha pronta nao teria BP.");

		if (EhChefe && AscendePorDecisao)
			p.Add($"'{Id}': tem roteiro de estagios E ascendePorDecisao=true -- os dois moveriam a "
				+ "mesma escada (o roteiro pelo dano, a IA pela decisao). Escolha um.");

		// (2026-10-22) um repouso que o catalogo nao conhece seria ignorado calado (o `PisoDaEscada` cai na derivacao da classe)
		if (Repouso.Length > 0 && Forms.Catalogo.Def(Repouso) == null)
			p.Add($"'{Id}': repouso '{Repouso}' nao e uma forma do catalogo");

		if (!EhChefe && BpRelativo <= 0 && BpMax <= 0)
			p.Add($"'{Id}': sem estagios, sem bpRelativo e sem bpMax -- este NPC nasceria com BP 0.");

		if (BpMax > 0 && BpMin > BpMax) p.Add($"'{Id}': bpMin maior que bpMax");
		// (2026-11-05, o pedido 230f) um passo de velocidade zero (ou negativa) deixaria o corpo parado pra sempre
		if (Velocidade <= 0) p.Add($"'{Id}': velocidade {Velocidade} -- o corpo nao andaria");

		if (Alma && Tipo != TipoDeNpc.Cidadao)
			p.Add($"'{Id}': alma=true e o tipo e '{Tipo}' -- so habitante nasce alma (o chefe que volta no Inferno nasce pelo "
				+ "evento, `ViloesDoInferno`).");

		for (int i = 0; i < Estagios.Length; i++)
		{
			if (Estagios[i].Bp <= 0) p.Add($"'{Id}': estagio {i + 1} sem bp");
			// o ULTIMO nao tem gatilho (nada o encerra) e os outros TEM: sem isso a escada trava no meio
			bool ultimo = i == Estagios.Length - 1;
			// (2026-11-01, o pedido 218) MENOS O MAJIN BOO DA SAGA: os degraus dele sobem por EVENTO (o relogio da divisao e a imagem de
			// dentro vencida), e nunca por dano -- ver `SagaDoBuu`.
			if (!ultimo && Estagios[i].GatilhoMembro < 0 && !string.Equals(Id, SagaDoBuu.Molde, StringComparison.OrdinalIgnoreCase))
				p.Add($"'{Id}': estagio {i + 1} nao e o ultimo e nao tem gatilhoMembro -- a escada pararia nele");

			// (v0.3.0) A CENA DO DEGRAU tem que existir -- e o degrau de FORMA nao a declara: a forma ja tem a dela.
			EstagioDeChefe e = Estagios[i];
			if (Forms.Cinematicas.CenaDeChefePorNome(e.NomeDaCena) == null)
				p.Add($"'{Id}': estagio {i + 1} pede a cena '{e.NomeDaCena}', que nao existe (corpo_novo, forma_final, bio_semi, bio_perfeito)");
			else if (e.Forma.Length > 0 && e.Cena != Forms.Cinematicas.CenaDeChefe.Nenhuma)
				p.Add($"'{Id}': estagio {i + 1} entra na forma '{e.Forma}' e ainda declara a cena '{e.NomeDaCena}' -- a forma ja tem a dela");
			if (e.DegrauDoBio != 0 && (e.DegrauDoBio < Races.BioAndroids.Imperfeito || e.DegrauDoBio > Races.BioAndroids.Perfeito))
				p.Add($"'{Id}': estagio {i + 1} com degrauDoBio {e.DegrauDoBio} -- o corpo de chefe bio vai de {Races.BioAndroids.Imperfeito} a {Races.BioAndroids.Perfeito}");
			if (e.CorpoDoBoo != 0 && (e.CorpoDoBoo < 1 || e.CorpoDoBoo > SagaDoBuu.UltimoCorpoDoBoo))
				p.Add($"'{Id}': estagio {i + 1} com corpoDoBoo {e.CorpoDoBoo} -- 1 = Fat Boo, 2 = Super Boo, 3 = Kid Boo");
		}

		// O BICHO tem a propria conferencia (folha de sprite, forca fixa, carne): ver `Animais.Problemas`.
		p.AddRange(Animais.Problemas(this));
		return p;
	}
}

/// <summary>
/// OS MOLDES LIDOS DO `npcs.json`. Mesmo desenho do <see cref="Races.RaceCatalog"/> e do
/// <see cref="Skills.SkillCatalog"/>: dado no disco, regra no codigo.
/// </summary>
public sealed class CatalogoDeMoldes
{
	private readonly Dictionary<string, MoldeDeNpc> _porId = new(StringComparer.OrdinalIgnoreCase);

	public IEnumerable<MoldeDeNpc> Todos => _porId.Values;
	public int Total => _porId.Count;
	public MoldeDeNpc? Get(string id) => _porId.GetValueOrDefault(id);

	/// <summary>
	/// (2026-11-02, o pedido 227) UM MOLDE QUE NAO ESTA NO ARQUIVO: o povo de um mundo com civilizacao, copiado do habitante de sempre
	/// (`GameServer.Civilizacao.cs`). Quem ja esta no catalogo nao e trocado.
	/// </summary>
	public void Registrar(MoldeDeNpc m)
	{
		if (m.Id.Length > 0) _porId.TryAdd(m.Id, m);
	}

	/// <summary>
	/// O PLANO DE POVOAMENTO, do MESMO arquivo. Mora junto porque a linha do plano so faz sentido
	/// com o molde a que ela se refere -- e um segundo arquivo seria uma segunda chance de o dono
	/// editar um e esquecer o outro. Ver <see cref="Povoamento.Problemas"/>, que cruza os dois.
	/// </summary>
	public LinhaDePovoamento[] Plano = [];

	/// <summary>
	/// A CADEIA DE SAGAS, do MESMO arquivo e pelo mesmo motivo do <see cref="Plano"/>: cada elo cita
	/// moldes pelo id, e um segundo arquivo seria uma segunda chance de renomear um molde aqui e
	/// esquecer o elo la. Ver <see cref="Sagas.Problemas"/>, que cruza os dois.
	/// </summary>
	public EloDaSaga[] Cadeia = [];

	public static CatalogoDeMoldes Parse(string json)
	{
		var cat = new CatalogoDeMoldes();
		using JsonDocument doc = JsonDocument.Parse(json);

		cat.Plano = Povoamento.Ler(doc);
		cat.Cadeia = Sagas.Ler(doc);

		if (!doc.RootElement.TryGetProperty("moldes", out JsonElement moldes)) return cat;

		foreach (JsonElement e in moldes.EnumerateArray())
		{
			var m = new MoldeDeNpc
			{
				Id = Txt(e, "id"),
				Nome = Txt(e, "nome"),
				Nomes = Lista(e, "nomes"),
				Racas = Lista(e, "racas"),
				Classe = Txt(e, "classe"),
				BpMin = Num(e, "bpMin", 0),
				BpMax = Num(e, "bpMax", 0),
				BpRelativo = Num(e, "bpRelativo", 0),
				BpPiso = Num(e, "bpPiso", 1),
				MarcosBase = (int)Num(e, "marcosBase", 3),
				MarcosPorDecada = Num(e, "marcosPorDecada", 1.5),
				Roupa = Lista(e, "roupa"),
				Vocacao = Lista(e, "vocacao"),
				Dadas = Lista(e, "dadas"),
				Talentos = Lista(e, "talentos"),
				QuantosTalentos = Num(e, "quantosTalentos", 0),
				NivelDasSkills = Num(e, "nivelDasSkills", 0),
				TodasDaVocacao = Bit(e, "todasDaVocacao", false),
				EscadaAutomatica = Bit(e, "escadaAutomatica", true),
				Formas = Lista(e, "formas"),
				Maestria = Num(e, "maestria", 0),
				Repouso = Txt(e, "repouso"),
				AscendePorDecisao = Bit(e, "ascendePorDecisao", true),
				Inteligencia = Num(e, "inteligencia", 35),
				Agressividade = Num(e, "agressividade", 50),
				Coragem = Num(e, "coragem", 50),
				Furia = Num(e, "furia", 50),
				Cabelo = Txt(e, "cabelo"),
				CorDoCabelo = Cor(e, "corDoCabelo"),
				Corpo = Txt(e, "corpo"),
				CorDaPele = Cor(e, "corDaPele"),   // (2026-11-05, o pedido 230h)
				Corpulento = Bit(e, "corpulento", false),   // (2026-11-05, o pedido 230i)
				Velocidade = Num(e, "velocidade", 1),   // (2026-11-05, o pedido 230f)
				ParaOTempo = Bit(e, "paraOTempo", false),   // (2026-11-05, o pedido 230g)
				SangueDoBio = Lista(e, "sangueDoBio"),
				Alma = Bit(e, "alma", false),
				NomesUnicos = Bit(e, "nomesUnicos", false),
				Vagueia = Bit(e, "vagueia", true),
				Scouter = Bit(e, "scouter", false),
			};

			if (e.TryGetProperty("perfil", out JsonElement perfil) && perfil.ValueKind == JsonValueKind.Object)
			{
				m.ChanceDeVoar = Num(perfil, "voa", 1);
				m.ChanceDeKi = Num(perfil, "ki", 1);
			}

			string[] generos = Lista(e, "generos");
			if (generos.Length > 0) m.Generos = generos;

			// O TIPO E LIDO COMO TEXTO e nao como numero: um `"tipo": 1` no arquivo nao diria nada a
			// quem o edita. Texto desconhecido NAO cai num padrao -- ele deixa `TipoDeclarado` falso e
			// o molde e recusado com o nome do campo, que e o unico jeito de o dono ver o erro de
			// digitacao em vez de um NPC que nasce onde nao devia.
			string tipo = Txt(e, "tipo");
			switch (tipo.ToLowerInvariant())
			{
				case "cidadao": m.Tipo = TipoDeNpc.Cidadao; m.TipoDeclarado = true; break;
				case "inimigo": m.Tipo = TipoDeNpc.Inimigo; m.TipoDeclarado = true; break;
				case "chefe": m.Tipo = TipoDeNpc.Chefe; m.TipoDeclarado = true; break;
				case "lutador": m.Tipo = TipoDeNpc.Lutador; m.TipoDeclarado = true; break;
				case "vilao": m.Tipo = TipoDeNpc.Vilao; m.TipoDeclarado = true; break;
				case "animal": m.Tipo = TipoDeNpc.Animal; m.TipoDeclarado = true; break;
				case "soldado": m.Tipo = TipoDeNpc.Soldado; m.TipoDeclarado = true; break;
			}
			m.Animal = FichaDeAnimal.Ler(e);

			if (e.TryGetProperty("nomesPorRaca", out JsonElement pools) && pools.ValueKind == JsonValueKind.Object)
				foreach (JsonProperty kv in pools.EnumerateObject())
				{
					var l = new List<string>();
					if (kv.Value.ValueKind == JsonValueKind.Array)
						foreach (JsonElement s in kv.Value.EnumerateArray())
							if (s.ValueKind == JsonValueKind.String && s.GetString() is { Length: > 0 } t) l.Add(t);
					if (l.Count > 0) m.NomesPorRaca[kv.Name] = [.. l];
				}

			if (e.TryGetProperty("niveis", out JsonElement niveis) && niveis.ValueKind == JsonValueKind.Object)
				foreach (JsonProperty kv in niveis.EnumerateObject())
					m.Niveis[kv.Name] = kv.Value.GetDouble();

			if (e.TryGetProperty("estagios", out JsonElement est) && est.ValueKind == JsonValueKind.Array)
			{
				var l = new List<EstagioDeChefe>();
				foreach (JsonElement s in est.EnumerateArray())
					l.Add(new EstagioDeChefe
					{
						Bp = Num(s, "bp", 0),
						Forma = Txt(s, "forma"),
						Corpo = Txt(s, "corpo"),
						GatilhoMembro = Num(s, "gatilhoMembro", -1),
						Cura = Num(s, "cura", 0.5),
						Anuncio = Txt(s, "anuncio"),
						NomeDaCena = Txt(s, "cena"),
						Cena = Forms.Cinematicas.CenaDeChefePorNome(Txt(s, "cena")) ?? Forms.Cinematicas.CenaDeChefe.Nenhuma,
						DegrauDoBio = (int)Num(s, "degrauDoBio", 0),
						CorpoDoBoo = (int)Num(s, "corpoDoBoo", 0),
						Nome = Txt(s, "nome"),
					});
				m.Estagios = [.. l];
			}

			if (m.Id.Length > 0) cat._porId[m.Id] = m;
		}
		return cat;
	}

	private static string Txt(JsonElement e, string chave) =>
		e.TryGetProperty(chave, out JsonElement v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

	private static double Num(JsonElement e, string chave, double padrao) =>
		e.TryGetProperty(chave, out JsonElement v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : padrao;

	private static bool Bit(JsonElement e, string chave, bool padrao) =>
		e.TryGetProperty(chave, out JsonElement v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False
			? v.GetBoolean() : padrao;

	/// <summary>Uma cor [r, g, b] do arquivo -- nula quando ausente ou fora do formato (tres numeros de 0 a 255).</summary>
	private static Appearance.Rgb? Cor(JsonElement e, string chave)
	{
		if (!e.TryGetProperty(chave, out JsonElement v) || v.ValueKind != JsonValueKind.Array || v.GetArrayLength() != 3) return null;
		var c = new byte[3];
		int i = 0;
		foreach (JsonElement x in v.EnumerateArray())
		{
			if (x.ValueKind != JsonValueKind.Number || !x.TryGetInt32(out int n) || n < 0 || n > 255) return null;
			c[i++] = (byte)n;
		}
		return new Appearance.Rgb(c[0], c[1], c[2]);
	}

	private static string[] Lista(JsonElement e, string chave)
	{
		if (!e.TryGetProperty(chave, out JsonElement v) || v.ValueKind != JsonValueKind.Array) return [];
		var l = new List<string>();
		foreach (JsonElement s in v.EnumerateArray())
			if (s.ValueKind == JsonValueKind.String && s.GetString() is { Length: > 0 } t) l.Add(t);
		return [.. l];
	}
}
