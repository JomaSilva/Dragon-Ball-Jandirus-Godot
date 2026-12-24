using Jandirus.Core.Races;
using Jandirus.Core.World;

namespace Jandirus.Core.Stats;

/// <summary>
/// TUDO que entra na conta de poder de um personagem. E o `mob` do BYOND reduzido ao que
/// as duas contas grandes leem: <see cref="Statify"/> (stat cru -> stat efetivo) e
/// <see cref="PowerLevel"/> (BP base -> BP expresso).
///
/// OS NOMES SAO OS DO DM DE PROPOSITO. `ssjBuff`, `nnetBuff`, `Ephysoff`, `bp_remove` --
/// nenhum foi "arrumado" pra convencao de C#. A razao e pratica: essas duas contas tem
/// dezenas de fatores e a ordem entre eles (multiplica / soma na BASE / aplica no FIM) e
/// justamente o que nao pode sair errado. Com os nomes iguais da pra por o `base.dm` do
/// lado e conferir linha a linha; renomeando, nao da.
///
/// Fica no Core (assembly puro, sem Godot): servidor e cliente rodam a MESMA conta, que e
/// o que "cliente calcula, servidor valida" exige.
/// </summary>
public sealed partial class Fighter
{
	// =====================================================================
	// IDENTIDADE
	// =====================================================================
	public string Name = "";
	public string Race = "";
	public string Class = "None";
	public string SaiyanLineage = "";

	// =====================================================================
	// BP e vida
	// =====================================================================
	public double BP = 1;             // o poder REAL, o que o treino aumenta
	// (2026-12-08, o pedido 325) O BP COM QUE O PERSONAGEM ENTROU NO MUNDO -- a semente da raca e da classe, a heranca dos pais e o eco
	// da reencarnacao --, gravado no `GameServer.CreateChar`. O marco das sagas conta o que ele GANHOU depois (o BP menos este). -1 = o
	// personagem de antes do pedido (o save nao tinha o campo): o marco usa o teto do nascimento da raca e da classe dele. Ver
	// `GameServer.Sagas.cs`, `BpGanhoProMarco`.
	public double bpDeNascimento = -1;
	public double BPMod = 1;          // multiplicador racial/de classe (vem do proto)
	public double BPadd = 0;          // soma que nao vira BP real
	public double HP = 100;
	public double Ki = 100;
	public double MaxKi = 100;
	public double stamina = 100;
	public double maxstamina = 100;
	public double staminadeBuff = 100;
	public bool dead, KO, IsInFight, dashing, isconcealed;

	/// <summary>
	/// MORREU DE VELHICE -- `mob/var/aged_out` (`Aging.dm:177`, `Death.dm:144`).
	///
	/// Nao e "esta morto" (isso e o <see cref="dead"/>): e COMO se morreu, e serve a uma regra so,
	/// que o proprio DM escreve em comentario na linha em que liga a marca -- "morte de VELHICE: sem
	/// revive por NENHUM meio, so a reencarnacao do Enma". O `ReviveMe()` do original testa este
	/// campo antes de qualquer coisa (`Death.dm:144`).
	///
	/// PERSISTE porque a ficha inteira vai pro disco (ver `CharacterSave.Ficha`), e tem que
	/// persistir: se ele se perdesse no logout, deslogar e voltar seria o jeito barato de
	/// transformar uma morte definitiva numa morte comum.
	/// </summary>
	public bool aged_out;

	/// <summary>
	/// QUANTAS VEZES ESTA ALMA JA VOLTOU DOS MORTOS -- `mob/var/ResurrectedCount`
	/// (`Ranks/rankSkills/OtherworldRankSkills.dm:269-270`).
	///
	/// ============================ ELE E O PRECO INTEIRO DO `Revive` DE CARGO ============================
	/// O verb de cargo (`OtherworldRankSkills.dm:217-267`) nao cobra Ki nenhum. O unico preco esta em
	/// duas linhas (`:237` e `:241-245`): ele soma 1 aqui e, **se o numero passar de 1**, quem
	/// ressuscitou cai morto no lugar -- *"[usr] trades [usr]'s life for the resurrection!"*.
	///
	/// A contagem e do RESSUSCITADO e nao de quem ressuscita, e essa e a regra: a primeira volta de
	/// uma alma e de graca pra qualquer Kaio; a segunda custa uma vida, seja qual for o Kaio. O DM
	/// tambem nunca zera este campo -- nem no `ReviveMe()`, nem na reencarnacao --, entao ele e a
	/// memoria permanente de quantas vezes o mundo ja abriu excecao pra esta pessoa.
	///
	/// PERSISTE de graca (a ficha inteira vai pro disco, ver `CharacterSave.Ficha`), e tem que
	/// persistir pelo mesmo motivo do <see cref="aged_out"/>: se morresse no logout, deslogar seria o
	/// jeito barato de comprar mais uma ressurreicao gratuita.
	/// ================================================================================================
	/// </summary>
	public int ResurrectedCount;

	// (2026-10-29) OS MUNDOS QUE ESTE PERSONAGEM DESTRUIU (o pedido 150): somado no fim de cada destruicao em que ele foi o algoz
	// (`GameServer.ConsumarDestruicao`). Com `MissoesDeCargo.MundosDoDestruidor` ou mais, ele vira ameaca pro Deus da Destruicao.
	public int planetasDestruidos;

	// ============================ AS TRES MARCAS QUE AS ESFERAS DEIXAM NA ALMA ============================
	// Elas moram aqui, ao lado do `aged_out`, porque sao a mesma classe de coisa: fatos PERMANENTES de
	// um personagem, que persistem de graca (a ficha inteira vai pro disco) e que **tem que**
	// persistir -- se qualquer uma se perdesse no logout, deslogar seria o jeito barato de burlar a
	// regra que ela existe pra impor. O DM as declara juntas, num bloco `mob/var` so
	// (`WishTable.dm:22-25`), e pelo mesmo motivo.
	// ==================================================================================================

	/// <summary>
	/// **FALA A LINGUA DOS DEUSES** -- `mob/var/godtongue` (`WishTable.dm:23`).
	///
	/// Booleano cru, e nao skill nem no de arvore nem campo de raca: e assim no original, e copiar a
	/// FORMA dele e o que a tarefa pediu. Ver <see cref="Magic.LinguaDosDeuses"/> pros eixos que o ligam: cargo
	/// divino, sangue Kai/Demigod e (2026-12-07, o pedido 306) a lingua dos Deuses aprendida inteira, ouvindo.
	///
	/// **ELE NUNCA VOLTA A ZERO.** `if(godtongue) return 1` e a primeira linha do `godtongue_check`
	/// (:38): perder o cargo nao tira a lingua. Nao ha, em lugar nenhum deste port, uma linha que
	/// escreva `false` aqui -- e essa ausencia e a regra, nao um esquecimento.
	/// </summary>
	public bool godtongue;

	/// <summary>
	/// (2026-10-27) AS LINGUAS QUE ESTE CORPO ESTA APRENDENDO, de 0 a 1 (o pedido 118) -- so as aprendidas ouvindo ou ensinadas; a nativa, a
	/// Galactica e a dos Deuses de quem tem a marca valem 1 sem estar aqui. Ver `Races.Linguas`.
	/// </summary>
	public Dictionary<string, double> Linguas = new(StringComparer.Ordinal);

	/// <summary>(2026-10-27) As linguas que alguem ENSINOU a este corpo: ele as aprende 2x mais rapido, e elas nao se ensinam de novo.</summary>
	public HashSet<string> LinguasEnsinadas = new(StringComparer.Ordinal);

	/// <summary>
	/// **A DIVIDA DO "MAIS FORTE DO UNIVERSO"** -- `mob/var/sw_doom_year` (`WishTable.dm:25`), em
	/// segundos do relogio do mundo. Zero = sem divida.
	///
	/// ============================ O DESEJO NAO E UM BUFF: E UMA SENTENCA ============================
	/// `sw_strongest_wish` (:102-113) poe o BP no DOBRO do maior do jogo **e** marca o vencimento um ano
	/// depois. Quando ele chega (`Aging.dm:114-122`), o personagem recebe `aged_out = 1` e morre -- a
	/// unica morte que **nem as Super Esferas desfazem** (seis guardas no DM, ver `aged_out`).
	///
	/// Portar o multiplicador sem portar este campo transformaria o desejo mais caro do jogo num buff
	/// gratuito. E o bloco do DM roda **antes** de qualquer guarda de nao-envelhecer (o comentario da
	/// :114 diz isso com todas as letras): imortal, vampiro e Deus da Destruicao morrem igual no
	/// vencimento.
	///
	/// EM SEGUNDOS E NAO EM `Year`: este port nao tinha calendario quando isto foi escrito (ver
	/// `GameServer.Calendario.cs`), e o unico relogio que anda sozinho e o do ceu. Guardar `Year` exigiria
	/// um calendario so pra ler este campo; guardar o INSTANTE deixa a cobranca ser uma comparacao. A
	/// conversao usa `Esferas.SegundosDe`, que ja deriva o ano do DM do dia deste jogo.
	/// ==========================================================================================
	/// </summary>
	public double sw_doom_year;

	/// <summary>
	/// **JA PEDIU MARCOS AO DRAGAO** -- `mob/var/wishedpoints` (`WishTable.dm:361`).
	///
	/// O desejo "Milestones" da 2 Marcos e so pode ser pedido UMA VEZ por personagem, pra sempre --
	/// `if(originator.wishedpoints)` recusa e ainda cancela a invocacao. Sem este campo o desejo seria
	/// uma torneira de pericia aberta, e Marcos sao a moeda de skill inteira deste jogo.
	/// </summary>
	public int wishedpoints;

	/// <summary>
	/// ESTA PESSOA FICA COM O CORPO QUANDO MORRE -- `mob/var/KeepsBody` (`Death.dm:3`).
	///
	/// ============================ O QUE ELE MUDA, LIDO NAS TRES BOCAS DO DM ============================
	///   1. `Stats.dm:275-292` -- o morto comum e ARRANCADO do mundo dos vivos ("cannot exist outside
	///      of the Afterlife"); com `KeepsBody` ele FICA, e so e chamado de volta quando o Ki dele cai
	///      abaixo de `MaxKi/6`. E a coisa toda: o morto continua andando entre os vivos enquanto
	///      tiver energia pra se sustentar;
	///   2. `Gravity.dm:47` -- `if(r > 1 && (!dead || KeepsBody))`: e a UNICA excecao a regra de que
	///      cadaver nao e esmagado. Quem tem corpo tem peso;
	///   3. `OtherworldRankSkills.dm:195-202` -- o verb `Keep_Body` do cargo, que liga e desliga isto
	///      em outra pessoa. **Nao ha nenhum outro produtor** alem do ritual de manipulacao
	///      (`Rituals_Manipulation.dm:387`).
	///
	/// A AUREOLA CONTINUA ACESA, e o proprio DM faz piada com isso na descricao da skill vizinha:
	/// *"Or, you could, y'know, look at their goddamn Halo."* (`OtherworldRankSkills.dm:45`). E por
	/// isso que `Alem.TemAureola` pergunta QUANDO (ja viajou?) e nao ONDE -- o comentario de la ja
	/// tinha previsto este dia por escrito.
	/// ================================================================================================
	/// </summary>
	public bool KeepsBody;

	/// <summary>
	/// `mob/var/isVillain` -- **designado por ADMIN**, e nao conquistado.
	///
	/// A skill que o le e uma so no catalogo inteiro (Planet Destroy, `vilao: 1` -- medido: 1 de 366
	/// entradas do `skills.json`), e o proprio original diz como o bit e escrito: *"only an
	/// admin-designated Villain can learn it"* (`Planets.dm:382`).
	///
	/// MORA NA FICHA porque a ficha inteira e serializada no save: sem isto, ser vilao morreria no
	/// logout e a arma se destrancaria a cada sessao. Ver `GameServer.EhVilao`.
	/// </summary>
	public bool isVillain;

	/// <summary>
	/// `flightability`: a proficiencia de voo, 1 a 100. DIVIDE o custo de Ki de voar.
	///
	/// MORA NA FICHA e nao no <c>ServerPlayer</c> por um motivo so: a ficha inteira e serializada
	/// no save (ver <c>CharacterSave.Ficha</c>), entao um numero que o jogador CONQUISTA voando
	/// persiste de graca. Deixado no jogador vivo, ele zeraria no logout -- e a familia de defeito
	/// de "buff persistente que morre no relog" ja custou caro neste projeto.
	///
	/// Comeca em 1, que no original nao e "1% de pericia": e a sentinela de quem NUNCA aprendeu
	/// (ver <c>Voo.HabilidadeSemVoo</c>).
	/// </summary>
	public double flightability = 1;

	/// <summary>
	/// `swimmastery`: a maestria de NADO (`mobvars.dm:59`, comeca em 0,01). DIVIDE o custo de Ki de
	/// nadar -- ver <see cref="Jandirus.Core.World.Nado"/>.
	///
	/// MORA NA FICHA pelo mesmo motivo do <see cref="flightability"/> logo acima: a ficha inteira e
	/// serializada no save, entao um numero que o jogador conquista nadando persiste de graca. No
	/// original ela e `mob/var` sem `tmp`, ou seja, tambem vai pro save de la.
	///
	/// SAVE ANTIGO CHEGA COM ZERO (o campo nao existia), e zero e proibido: ele esta no DENOMINADOR
	/// do custo. Quem le trata isso -- ver `Nado.CustoPorTiqueDoDm` e `Nado.SubirMaestria`, que
	/// caem no valor de nascenca quando recebem <= 0.
	/// </summary>
	public double swimmastery = Jandirus.Core.World.Nado.MaestriaInicial;

	// O `Apeshitskill` (dominio sobre o Oozaru, 0 a 10) MORAVA AQUI e foi deletado: o Oozaru passou
	// a usar o livro de maestrias das outras formas, por id de catalogo. Ver o bloco "O
	// `Apeshitskill` FOI DELETADO" em `Core/Forms/Oozaru.cs`.

	// =====================================================================
	// STATS CRUS (vem do genoma) e seus tres canais de modificacao
	//   Mod  = MULTIPLICA (transformacoes, itens permanentes)
	//   Buff = SOMA (efeitos que ligam e desligam)
	//   T*   = SOMA temporaria, morre no logout
	// O DM separa os tres justamente pra um "x2 depois +5 depois /2" nao virar perda liquida.
	// =====================================================================
	public double physoff = 1, physdef = 1, technique = 1;
	public double kioff = 1, kidef = 1, kiskill = 1, speed = 1, magiskill = 1;

	public double physoffMod = 1, physdefMod = 1, techniqueMod = 1;
	public double kioffMod = 1, kidefMod = 1, kiskillMod = 1, speedMod = 1, magiMod = 1;

	public double physoffBuff = 0, physdefBuff = 0, techniqueBuff = 0;
	public double kioffBuff = 0, kidefBuff = 0, kiskillBuff = 0, speedBuff = 0, magiBuff = 0;

	public double Tphysoff = 1, Tphysdef = 1, Ttechnique = 1;
	public double Tkioff = 1, Tkidef = 1, Tkiskill = 1, Tspeed = 1, Tmagi = 1, Tmagimon = 1;

	/// <summary>Estilo de luta ativo: multiplica cada stat (Style.dm, tudo 1 sem estilo).</summary>
	public double physoffStyle = 1, physdefStyle = 1, techniqueStyle = 1;
	public double kioffStyle = 1, kidefStyle = 1, kiskillStyle = 1, speedStyle = 1, magiStyle = 1;
	public double kiregenStyle = 1, staminadrainStyle = 1;

	// =====================================================================
	// OS STATS QUE A **FORMA** MEXE
	// =====================================================================
	/// <summary>
	/// ============================ O CANAL DE STAT DA FORMA ATIVA ============================
	/// Uma forma nao muda so o BP. No DM ela mexe em stat, e mexe em varias:
	///
	///   * Oozaru  -- `Tphysoff += 1.2`, `Tspeed -= 1.5`, `Ttechnique -= 1.5`  (`Oozaru.dm:127-129`)
	///   * Gray Full Power -- `Tphysoff/Tkioff/Tspeed += 1.2`                  (`grays.dm:90-92`)
	///   * Icer Full Power -- `Tphysoff += 1.3`, `Tkioff += 1.2`, `Tspeed += 1.3` (`IcerTransform.dm:292-294`)
	///   * Giant Form -- `Tphysoff/Tphysdef += 1.5`, `Tspeed -= 0.5`  (`Giant Form.dm:72-74`)
	///   * Majin -- `physoffMod *= 1.3`  (`Majin.dm:37`)  -- o DM usa OS DOIS canais
	///
	/// O port so tinha isso pro Oozaru, escrito a mao no servidor (`GameServer.Oozaru.cs:211-213`).
	/// O catalogo de formas -- 40 campos -- nao tinha campo nenhum de stat, entao NENHUMA das outras
	/// formas tinha os stats dela. Estes campos sao a casa que faltava, e servem a QUALQUER entrada
	/// do catalogo (ver `FormaDef.Mods`).
	///
	/// ---- POR QUE MULTIPLICATIVO, E NAO SOMA NO CANAL `T*` COMO O DM ----
	/// Porque o `T*` NAO FUNCIONA PRA VELOCIDADE, nem aqui nem la. Repare na linha do `Rspeed`
	/// (`Fighter.Statify.cs`, portada literal de `master.dm:144`): todos os stats somam
	/// `buff + T<stat>`, mas a velocidade faz `speedBuff * Tspeed` -- e `speedBuff` NASCE EM ZERO e
	/// so skill escreve nele. Zero vezes qualquer coisa e zero: o `Tspeed -= 1.5` do Oozaru nao tem
	/// efeito nenhum num personagem sem as skills de `Body.dm`, e tem efeito ALEATORIO num que as
	/// tenha. O dono pediu "debuff de velocidade" -- pelo `Tspeed` ele nao chegaria.
	///
	/// Multiplicativo tambem e o que faz o buff dizer a mesma coisa a vida inteira: uma SOMA de 1,2
	/// e +20% num stat cru 6 e +2% num stat cru 60, entao a mesma forma seria transformadora no
	/// comeco e decorativa no fim.
	///
	/// ---- ONDE ELES ENTRAM ----
	/// Como fator do R INTEIRO, no mesmo lugar do `*Style` (o canal de estilo de luta do DM), e
	/// ANTES do `StatCap`. Ou seja: sao stat, e nao poder -- **nenhum deles entra no
	/// `powerlevel()`**. Isso e deliberado e e o desenho do DM: `Tphysoff` e `physoffMod` nao
	/// aparecem em lugar nenhum daquela conta. Um debuff de velocidade que descesse o BP nao seria
	/// "lento", seria "mais fraco", que e outra coisa. O preco em BP de uma forma ja tem canal
	/// proprio (`Mult`/`MultDiluido` -> `ssjBuff` -> familia 1, e `Dreno`).
	///
	/// SAO ESCRITOS, NUNCA ACUMULADOS: `AplicarForma` os afirma do catalogo a cada chamada -- a
	/// mesma regra do `ssjBuff` e do `trueKiMod`, que moram no mesmo metodo. Nao existe "desfazer"
	/// pra dar errado, e o tique pode reescrever mil vezes sem deriva.
	/// ========================================================================================
	/// </summary>
	public double formaPhysoff = 1, formaPhysdef = 1, formaKioff = 1, formaKidef = 1;
	public double formaTecnica = 1, formaSpeed = 1;

	/// <summary>
	/// A CADENCIA que a forma impoe -- irma dos seis acima, mas fora do `Statify`: quem a le e
	/// `CombatMath.Cadencia`. Divide como o <see cref="hitspeedMod"/> do DM: 0,60 = soca 1,67x mais
	/// devagar. Fica em campo SEPARADO do `hitspeedMod` de proposito -- aquele e do equipamento, e
	/// como a forma AFIRMA o valor dela a cada `AplicarForma`, escrever no mesmo campo apagaria a
	/// espada do sujeito toda vez que ele transformasse.
	/// </summary>
	public double formaCadencia = 1;

	/// <summary>
	/// `hitspeedMod` -- A CADENCIA DO SOCO, e ela e um canal SEPARADO da velocidade.
	///
	/// O dono pediu que o Grade 3 "soque mais devagar", e isso NAO sai do `Espeed`: medido, mexer o
	/// `speedMod` de 1,00 a 0,50 deixa a cadencia parada em 0,333 s. A causa e que o `Eactspeed`
	/// esta cravado em 20 pra todo mundo -- o denominador dele so sai do piso 1 com o argumento
	/// interno acima de ~2154, e o `StatCap` o segura em ~2,96. O comentario de `CombatMath.Cadencia`
	/// dizia que o `Eactspeed` "cai quando o personagem carrega Ki"; ele nao cai nunca.
	///
	/// O lever de cadencia POR PERSONAGEM do DM sempre foi este campo:
	/// `testactspeed /= 3 * globalmeleeattackspeed * hitspeedMod` (`attack cmn.dm:100/137`), escrito
	/// pelo equipamento (`Equipment.dm:289/307/329/349/387`). Ele nunca tinha sido portado. Divide,
	/// entao **acima de 1 e mais rapido, abaixo de 1 e mais lento** -- a mesma orientacao do DM, de
	/// proposito, pra o dia em que o equipamento chegar e usar o numero do original sem traduzir.
	/// </summary>
	public double hitspeedMod = 1;

	// =====================================================================
	// SAIDA de Statify -- R = cru composto, E = depois da curva de retorno decrescente
	// =====================================================================
	public double Rphysoff = 1, Rphysdef = 1, Rtechnique = 1;
	public double Rkioff = 1, Rkidef = 1, Rkiskill = 1, Rmagiskill = 1, Rspeed = 1;

	public double Ephysoff = 1, Ephysdef = 1, Etechnique = 1;
	public double Ekioff = 1, Ekidef = 1, Ekiskill = 1, Emagiskill = 1, Espeed = 1;
	public double Epspeed = 1, Eactspeed = 20, Esuperkiarmor;
	public double speedDIFF = 1, dashingMod = 1, staminapercent = 1, statstamina = 1;
	public double Ewillpower = 1, Estaminamod = 1, MagicCap = 2000, KIregen;
	public double MaxAnger = 120, kicapacity = 1.25, powerupcap = 1.6, baseKiMax = 100;

	// =====================================================================
	// KI e vontade
	// =====================================================================
	public double baseKi = 100, KiMod = 1, kiAmp = 1, trueKiMod = 1, TMaxKi = 1;

	/// <summary>
	/// ============================ O TETO DE KI QUE CADA FORMA DA ============================
	/// No BYOND a escada inteira levanta o teto de Ki enquanto esta ativa, via `trueKiMod`
	/// (`supersaiyanbuff.dm:69-73`, `lssjbuff.dm:151-153`). O port nao tinha nada disso: as 36
	/// entradas do catalogo valiam 1,0x.
	///
	/// SAO CAMPOS, E NAO CONSTANTES NO `FormaDef`, porque no original eles sao `mob/var` que SKILLS
	/// reescrevem -- `heran.dm:135-136` poe `ssjenergymod = 3` e `ssj2energymod = 4`;
	/// `saiyan legendary.dm:57` faz `lssjenergymod *= 1.5`, levando LSSJ3/4 a 6x. Congelar o numero
	/// no catalogo desligaria essas skills EM SILENCIO, que e o pior modo de falha deste projeto.
	///
	/// Quem escolhe qual deles vale pra cada forma e `Catalogo.TetoDeKi`, derivado de (Linha,
	/// Ordem) -- irmao de `Folha` e `NasceDaRaiva`.
	/// ================================================================================
	/// </summary>
	public double ssjenergymod = 2, ssj2energymod = 3, ssj3energymod = 3.5, ssj4energymod = 4.5;

	/// <summary>Os tres da linha Legendary: Wrathful, C-Type e Legendary pra cima.</summary>
	public double rssjenergymod = 1.3, ussjenergymod = 2, lssjenergymod = 4;
	public double KiUnlockPercent = 0.1, kicapacityMod = 1, kicapacity_remove = 1;
	public double kiregenMod = 1, basekiregen = 1, Tkiregen = 1;
	public double kicirculationskill, kigatheringskill, kicontrolskill;
	public double TwillpowerMod = 1, willpowerMod = 1;

	/// <summary>
	/// AS DUAS CHAVES DA TECLA C, e elas sao DIFERENTES -- e o dono chamou a atencao pra isso.
	///
	///   <c>MeditateGivesKiRegen</c>  Ki Unlocked (`Mind.dm:79`). Sem ela, segurar C nao faz NADA:
	///                                quem nunca sentiu o proprio ki nao tem o que reunir. E a
	///                                unica das duas que nasce ligada -- a criacao a DESLIGA
	///                                (`CharacterCreation.dm:87`), entao todo mundo comeca sem.
	///   <c>canPower</c>              Basic Ki Control NIVEL 5 (`Mind.dm:281`), o "controle de ki
	///                                bom". E ela que libera o power-up de verdade: carga mais
	///                                rapida, `powerMod` de volta a 1 e -- so ela -- passar dos
	///                                100% de Ki, que e de onde sai o buff de BP.
	///
	/// SAO `double` PORQUE O CANAL DE EFEITO E DOUBLE. Todo efeito de skill entra por reflexao
	/// (<c>EfeitosDeSkill</c> / <c>NiveisDeSkill</c>) e escreve `double`; um `bool` aqui seria um
	/// campo que o extrator ENXERGA no DM e nao consegue escrever -- e falharia calado, que e o
	/// pior jeito de falhar. `!= 0` e ligado.
	/// </summary>
	public double MeditateGivesKiRegen, canPower;

	/// <summary>
	/// Ja passou do teto seguro e ESTA pagando por isso. No DM (`Power Control.dm:118-130`) esta
	/// var desarma o dano enquanto o Ki desce sozinho: sem ela, quem ultrapassa leva dano em todo
	/// tick ate voltar, em vez de vazar energia e se estabilizar.
	/// </summary>
	public bool overcharge;
	public double staminagainMod = 1, satiationMod = 1;

	/// <summary>
	/// O TANQUE DE COMIDA -- `currentNutrition` do DM. E daqui que o vigor volta.
	///
	/// Ver <see cref="Nutricao"/>: o port tinha o vigor caindo e subindo do nada, porque a metade
	/// do sistema que o ALIMENTA nunca foi portada.
	/// </summary>
	public double CurrentNutrition = Nutricao.TanqueInicial;

	/// <summary>
	/// QUAO RAPIDO ESTE CORPO DIGERE. Estica o tanque e acelera as passadas do estomago; Namekuseijin
	/// e Saiyajin Primal tem 2 no original.
	/// </summary>
	public double Metabolism = 1;

	/// <summary>O corpo ja avisou que precisa comer? So pra o aviso nao repetir a cada passada.</summary>
	public bool Hungry;

	/// <summary>
	/// OS DOIS CONTADORES QUE ABREM ARVORE. Cada skill de base do corpo soma 1 em um deles, e e a
	/// SOMA que destrava arvore nova (`Body.dm:24-32`): mais de 2 de `bodyreadiness` abre
	/// Bodybuilding, mais de 2 de `bodyskill` abre Martial Skill (e Weapons Expert com arma), e 2
	/// de cada abre Cultivation.
	///
	/// EU JA DEI ESTES DOIS COMO CODIGO MORTO -- e estava errado. A varredura que fiz filtrava as
	/// linhas com `savant.` pra separar escrita de leitura, e com isso apagou justamente as
	/// leituras (`if(savant.bodyskill>2)`). Sao o gate de QUATRO arvores: sem eles, metade da
	/// progressao fisica do jogo fica inalcancavel e nada na tela diz por que.
	/// </summary>
	public double bodyskill, bodyreadiness;

	/// <summary>O estilo de luta ATIVO, pelo id do catalogo. Vazio = nenhum.</summary>
	public string EstiloAtual = "";

	/// <summary>Maestria por estilo, e o teto pessoal de cada um. Persistem no save.</summary>
	public Dictionary<string, double> MaestriaDeEstilo = new(StringComparer.Ordinal);
	public Dictionary<string, double> TetoDeEstilo = new(StringComparer.Ordinal);

	/// <summary>Sabe usar arma -- com `bodyskill` acima de 2, e o que abre a arvore de armas.</summary>
	public double weaponeq;

	/// <summary>
	/// A ESCOLHA EXCLUSIVA DAS ARVORES RACIAIS -- `mob/var/pitted = 0` (tsujin.dm:26). Cada par de
	/// skills irmas escreve 1 ou 2 no `after_learn` (Stick = 1 / Supa = 2, arlian.dm:88/110;
	/// DollRegen / Play, spirit-doll.dm:34/52; Against / Biggest_Brain, tsujin.dm:40/62; Light /
	/// Telespeed, yardrat.dm), e o `treegrow()` da arvore APAGA a irma: `if(savant.pitted==1)
	/// disableskill(Supa)` (arlian.dm:13-16). Nove skills escreviam isto em `flags` e o campo nao
	/// existia: a flag caia em `Desconhecidos` e as duas irmas ficavam compraveis juntas.
	/// </summary>
	public double pitted;

	/// <summary>
	/// `mob/var/HPregenbuff = 1` (master.dm:60): multiplica a cura passiva do canal 4
	/// (`SpreadHeal(0.001 * Ephysdef * ... * HPregenbuff * THPregen)`, master.dm:185). Quem escreve e a
	/// `Supa` do Arlian (`+= 0.1`, arlian.dm:108) e o virus de regeneracao (Viruses.dm:379, `+= 2`).
	/// Consumido em <see cref="Combat.Regeneracao"/>.
	/// </summary>
	public double HPregenbuff = 1;

	/// <summary>
	/// A PARTE DAS SKILLS no `misc_stats["Regeneration"]` do genoma -- `add_to_stat("Regeneration", N)`
	/// (spirit-doll.dm:33 = 10, alien.dm:65 = 5, Bodybuilding.dm:254 = 1). A parte da RACA continua no
	/// `races.json`; as duas se somam no `GameServer.EixoDeRegen`, que refaz o <see cref="Combat.PerfilDeRegen"/>
	/// do corpo. Separado da raca de proposito: a raca e dado do catalogo, isto e progresso do personagem.
	/// </summary>
	public double RegenerationDeSkill;

	/// <summary>
	/// O QUE AS SKILLS APRENDIDAS ESTAO SOMANDO AGORA (campo -> quanto). Guardado pra que
	/// reaplicar seja idempotente: <see cref="Skills.EfeitosDeSkill.Aplicar"/> desconta isto
	/// antes de somar de novo, senao cada login empilharia os buffs mais uma vez.
	/// </summary>
	public Dictionary<string, double> BuffsDeSkill = new(StringComparer.Ordinal);

	/// <summary>Os fatores MULTIPLICATIVOS aplicados agora. Desfeitos por divisao, nao subtracao.</summary>
	public Dictionary<string, double> MultsDeSkill = new(StringComparer.Ordinal);

	/// <summary>As flags/contadores ESCRITOS agora. Voltam a zero quando a skill sai.</summary>
	public Dictionary<string, double> FlagsDeSkill = new(StringComparer.Ordinal);
	public double concealeddeBuff = 1, concealedBuff = 1;
	public double kiarmor, superkiarmor, superkiarmorMod = 1;
	public double actspeed = 20, mana_cap_mod = 1;
	public double phys_remove = 1, bp_remove = 1;

	// =====================================================================
	// RAIVA
	// =====================================================================
	/// <summary>
	/// A RAIVA COMO NUMERO -- 100 e "calmo" (1,0x), e o teto e o <see cref="MaxAnger"/>. Unica
	/// entrada do `angerBuff` (`Fighter.Power.cs`), e o `Anger` do DM (`base.dm:88`).
	///
	/// **CAMPO DERIVADO, E NAO ESTADO.** Quem o escreve e UM lugar so, o `GameServer.ProjetarRaiva`,
	/// e ele nao acumula: copia pra ca uma funcao pura das duas janelas de raiva do `ServerPlayer`
	/// (`GameServer.RaivaComoNumero`, que porta `Stats.dm:438-443`). Ele mora aqui, e nao la, porque
	/// a conta de poder e do Core e o Core nao tem relogio -- nao porque alguem seja dono dele.
	///
	/// SOMAR OU MULTIPLICAR NISTO E O BUG DO 20x, literalmente: o DM ja pagou por ele e escreveu o
	/// remedio no proprio codigo (`Murder.dm:112`, *"never stack, sum, or multiply"*). Quem quiser
	/// enfurecer alguem chama `GameServer.AmigoAbatido`, que mexe na JANELA. Nao ha caminho legitimo
	/// que escreva este campo direto -- e a bancada `raiva` [8] varre os fontes atras de um.
	///
	/// O 100 do valor inicial e o que sobra depois de todo prazo vencer, e tambem o que um corpo
	/// recem-carregado tem: raiva **nao persiste** (a janela nao vai pro save, e este campo nao esta
	/// no `CharacterStore`).
	/// </summary>
	public double Anger = 100;
	public double baseAnger = 100, angerMod = 1;
	/// <summary>Skill Legendary Anger: +100 aqui = +1x no teto de raiva (2x -> 3x).</summary>
	public double legendaryAngerBonus = 0;

	// =====================================================================
	// BUFFS QUE MULTIPLICAM (o "formBuff" e o "buffBuff" do powerlevel)
	// =====================================================================
	public double ssjBuff = 1;        // escada Super Saiyajin
	public double transBuff = 1;      // Oozaru, formas de Icer, etc
	public double formsBuff = 1;      // slot generico de forma
	public double gateBuff = 1;       // Portao do Inferno
	public double HellstarBuff = 1;   // Estrela Makyo
	/// <summary>
	/// O UNBOUND EGO (`ue_ego_mult`): multiplicador de BP pelos membros FERIDOS.
	///
	/// ============================ ELE ESTAVA DECLARADO E ORFAO ============================
	/// O campo nasceu no porte da ficha e NINGUEM o lia -- nem o `PowerLevel()`, nem o servidor.
	/// Um multiplicador que nunca entra na conta e indistinguivel de multiplicador nenhum: o
	/// Unbound Ego "existia" e valia exatamente 1x. Agora o `PowerLevel()` o multiplica dentro do
	/// `formBuff` -- e so la, como no DM (`Stats/BP/base.dm:82`) --, e quem o escreve e o `TickDoUnboundEgo`.
	/// ==================================================================================
	///
	/// Campo PROPRIO e nao um dos `*Pcnt` porque ele e reescrito por INTEIRO a cada tique (o corpo
	/// muda o tempo todo): somar num campo compartilhado o faria empilhar consigo mesmo, e
	/// colidiria com o Mistico, que e de outra linhagem e pode coexistir.
	///
	/// 1 = sem bonus. Ver `Disciplinas.UnboundEgo`.
	/// </summary>
	public double ue_ego_mult = 1;
	public double expandBuff = 1, giantFormbuff = 1, ArtifactsBuff = 1, eyeBuff = 1;
	public double BPBoost = 1;        // Ascensao
	public double powerMod = 1;       // Controle de Poder (pode ser < 1)

	/// <summary>
	/// RELAXADO (regra do dono, 2026-10-12): o corpo soltou o proprio poder -- o expresso trava em 5, o Sense e o
	/// scouter nao o acham, e o vigor volta o mais depressa que ha. Quem escreve e `PoderEmUso` (relaxar, ficar
	/// pronto, a raiva e a carga que acordam); o login o apaga junto do `powerMod`
	/// (`GameServer.AcordarComOPoderInteiro`).
	/// </summary>
	public bool relaxado;

	/// <summary>
	/// O RABO PRESO: quanto do poder expresso sobra enquanto alguem segura este corpo pelo rabo (1 = solto).
	/// Escrito pelo servidor a cada tique do agarrao (`RaboPreso.FatorDePoder` da maestria) e devolvido a 1 quando
	/// o aperto acaba e quando o personagem entra no jogo -- e estado de UM aperto, nao do personagem.
	/// </summary>
	public double raboPresoMod = 1;

	/// <summary>
	/// (2026-11-01, o pedido 219) A GOSMA NO CHAO: quanto do poder expresso sobra enquanto a gosma deste Majin esta no mapa (1 = nenhuma) --
	/// o `goo_trap_bp_mult` de 0,73 do DU (`Stat Loop.dm:192`). Escrito pelo servidor quando ele a larga e devolvido a 1 quando ela some e
	/// quando o personagem entra no jogo (`GameServer.GosmaDoMajin.cs`): e estado de UMA gosma, nao do personagem.
	/// </summary>
	public double gosmaNoMapaMod = 1;

	/// <summary>
	/// A MAESTRIA DO RABO, de 0 a 100: quanto este corpo ja aprendeu a aguentar o rabo preso. Sobe a cada pegada e
	/// a cada segundo segurado; aos 100 e imune. Vai pro save com a ficha. Ver `Core/Combat/RaboPreso.cs`.
	/// </summary>
	public double maestriaDoRabo;
	public double OozaruBuff = 1;

	// =====================================================================
	// BUFFS QUE SOMAM NA BASE (additiveBoost) -- ver o comentario em PowerLevel
	// =====================================================================
	public double FuseDanceMod = 1, FPotaraMod = 1;
	public double MysticPcnt = 1, MajinPcnt = 1, aurasBuff = 1;

	public double KaioPcnt = 1;             // o Kaio-ken VIVO (a maestria e outro numero)

	/// <summary>
	/// `mob/var/KaiokenMastery = 1` (kaioken.dm:3) -- a maestria do Kaio-ken, que PERSISTE no save do
	/// DM e vivia num dicionario de sessao do servidor (a divida anotada em `GameServer.Tecnicas.G2`).
	/// Aprender a skill soma 3 (`savant.KaiokenMastery += 3`, kaioken.dm:93) pelo canal normal dos
	/// buffs, e segurar a aura sobe devagar (`+= 0.001 * amt` por volta ate 20). Mora na ficha
	/// porque a ficha e o que vai pro disco inteira.
	/// </summary>
	public double KaiokenMastery = 1;

	/// <summary>
	/// (v0.3.0) O ULTIMO MULTIPLICADOR DE KAIO-KEN ACESO -- o `kaioamount` do DM (`kaioken.dm:7`, la `tmp`); zero = nunca acendeu.
	/// Vai pro disco porque e de onde a tela de escolha parte (`Client/TelaDeKaioken`) e o que o id nu acende: o DM guardava tres
	/// atalhos configuraveis (`Kaioken1Set`...`3Set`, `kaioken.dm:211-214`), e aqui o atalho e o ultimo.
	/// </summary>
	public double KaiokenVezes;
	public double ParanormalBPMult = 1;     // Vampiro / Lobisomem

	// =====================================================================
	// DEBUFFS e estado
	// =====================================================================
	public double weight = 1, BPrestriction = 1, splitformdeBuff = 1;
	public double splitformMastery = 0, splitformCount = 0;

	/// <summary>
	/// A IDADE EM ANOS. Mora na ficha porque e a ficha que calcula poder.
	///
	/// Ela ja existia no `ServerPlayer.Idade`, mas so pra ser mostrada e salva -- a conta de BP
	/// nao a alcancava, e por isso <see cref="AgeDiv"/> ficava em 1 pra sempre.
	/// </summary>
	public double Idade = 18;

	/// <summary>
	/// O MULTIPLICADOR DE PODER POR IDADE, recalculado a cada `PowerLevel`.
	///
	/// ============================ ELE ERA UM 1 DECORATIVO ============================
	/// O campo existia, entrava no `netBuff` e NUNCA era escrito: nascia 1 e morria 1. O efeito
	/// pratico e que a idade nao fazia nada -- um Saiyajin de 8 anos e um de 800 batiam igual, e a
	/// caixa de idade da criacao era enfeite. Ver `Envelhecimento.DivisorDeIdade`.
	/// =================================================================================
	///
	/// (2026-12-02, o pedido 281) Vale `Envelhecimento.PoderDaIdade`, com o morto sem os debuffs da velhice. (2026-12-03, o pedido 282) E a
	/// curva da crianca vezes a velhice (`Envelhecimento.PoderDaVelhice`: 1 ate o auge, linha reta ate 0,90 no lifespan, dali 5% a menos
	/// por ano, piso x0,10). Humano vivo de 60: 0,96; de 75: 0,90.
	/// </summary>
	public double AgeDiv = 1;

	/// <summary>
	/// (2026-12-02, o pedido 281) OS GANHOS DE BP PELA IDADE: x0,75 depois do auge (*"ao sair da idade apice, os ganhos de bp caem"*). O
	/// morto nao sente (*"enquanto morto ele perde os debuffs de idade"*). Entra no `CapCheck` e no painel (`MultiplicadorDeGanho`).
	/// </summary>
	public double GanhoDaIdade => dead ? 1 : Races.Envelhecimento.GanhoDaIdade(Race, Idade);

	/// <summary>
	/// (2026-12-02, o pedido 281) O PODER EXPRESSO SEM A VELHICE -- pra copia que leva o expresso do dono E a idade dele (o reflexo da
	/// Mente, o clone, o makeCopy do G12): a copia sente a velhice pela propria idade, e sem esta divisao ela contaria duas vezes (x0,1
	/// viraria x0,01). (2026-12-03, o pedido 282) Divide pela velhice INTEIRA (`Envelhecimento.PoderDaVelhice`), que agora comeca a
	/// descer logo depois do auge: o Humano vivo de 60 (0,96) divide por 0,96. Igual ao `expressedBP` pra quem esta no auge ou antes, ou
	/// morto.
	/// </summary>
	public double ExpressoSemAVelhice => expressedBP / (dead ? 1 : Races.Envelhecimento.PoderDaVelhice(Race, Idade));

	/// <summary>
	/// (2026-12-02, o pedido 281) A IDADE QUE A FICHA DE UMA COPIA VIVA LEVA DESTE CORPO (o reflexo da Mente, o clone, a copia da tecnica):
	/// a dele -- menos a do MORTO, que nao sente a velhice (<see cref="Races.Envelhecimento.PoderDaIdade"/>) e cuja copia, nascendo viva com a
	/// idade inteira, bateria com um decimo do expresso que copiou. A copia do morto conta a idade como ele a conta: no maximo o auge.
	/// </summary>
	public double IdadeDaCopia => dead ? Races.Envelhecimento.NoMaximoOAuge(Race, Idade) : Idade;

	// =====================================================================
	// GRAVIDADE
	// =====================================================================
	public double GravMastered = 1, Planetgrav = 1, gravmult = 0;
	public double gravFelt = 1, gravBuff = 1;

	/// <summary>
	/// (2026-11-27, o pedido 261) ESTE CORPO NAO GANHA O BONUS DE ACLIMATACAO: a maestria acima da gravidade do chao nao vira poder nele
	/// (o `gravBuff` nao passa de 1). E a marca do chefe de saga, que nasce com 300x de maestria SO pra nao ser esmagado no mundo pesado
	/// que invade -- o dono, no pedido 227n: *"boss de saga devem todos ter maestria de 300x gravidade (eles n tem bonus de
	/// acllimacao)"*. A PENALIDADE continua: num chao mais pesado do que domina ele perde poder como todo corpo. Acesa no
	/// `GameServer.NascerNpc`, junto dos 300x; lida pelo `PowerLevel`. E de corpo de NPC: jogador nenhum nasce com ela.
	/// MEDIDO ANTES (2026-11-27, a `--billsteste` no jogo intocado, 13 reguas vermelhas desde 2026-11-02): os 300x davam +21,06% de poder
	/// expresso num chao de 1x e +1,13% num de 80x -- o Bills em repouso na Terra expressava 363.177.098.877 onde o dono mandou 300
	/// bilhoes, na Fury 77.870.774.527.856 onde mandou 77 trilhoes, e o Whis 3,034x o aluno onde mandou 3x.
	/// </summary>
	public bool SemBonusDeAclimatacao;

	/// <summary>
	/// (2026-10-28, o pedido 143) A MAESTRIA JA FOI PODADA nesta ficha? Vai pro save com a ficha inteira: o save de antes chega falso, e
	/// o login poda UMA vez (<see cref="PodarAMaestria"/>) -- dai em diante a maestria sobe de novo sem ser podada outra vez.
	/// </summary>
	public bool MaestriaPodada;

	/// <summary>
	/// (2026-12-08, o pedido 327) O Kai Kai do Saiyan Kai ja foi devolvido (ou ele nunca o perdeu): o login de quem tem a classe do corpo
	/// roubado devolve UMA vez o Kai Kai que a regra do pedido 125 tirava. Ver `GameServer.PrepararSkills`.
	/// </summary>
	public bool KaiKaiDoCorpoDevolvido;

	/// <summary>
	/// (2026-10-28, o pedido 143) *"faça com quem tem mais de 50x gravidade masterizada, volte pra 50x"* -- e, perguntado, uma vez so: quem
	/// subiu acima de <see cref="GainKnobs.MaestriaDaPoda"/> no ritmo de antes (o de agora e 3x mais lento) volta pra ela. Marca a ficha
	/// como podada (a de quem nao passava tambem: o proximo login nao poda mais). Devolve se desceu.
	/// </summary>
	public bool PodarAMaestria()
	{
		if (MaestriaPodada) return false;
		MaestriaPodada = true;
		if (GravMastered <= GainKnobs.MaestriaDaPoda) return false;
		GravMastered = GainKnobs.MaestriaDaPoda;
		return true;
	}

	/// <summary>(2026-12-24, o pedido 483) A defesa que o Ki Shield deixou no save ja saiu desta ficha? O save de antes chega falso.</summary>
	public bool DefesaDoEscudoTirada;

	/// <summary>
	/// (2026-12-24, o pedido 483) O KI SHIELD ACESO IA PRO SAVE: quem saia do jogo com ele voltava com o bonus na defesa e sem o escudo, e cada
	/// volta somava outro. Estes dois campos descansam em 1, e no jogo so o escudo e os buffs da sessao os escrevem. UMA VEZ, pela marca, e nao
	/// em todo login: o `/set` do admin escreve neles de proposito. Devolve se tirou alguma coisa.
	/// </summary>
	public bool TirarADefesaDoEscudo()
	{
		if (DefesaDoEscudoTirada) return false;
		DefesaDoEscudoTirada = true;
		if (Tphysdef == 1 && Tkidef == 1) return false;
		Tphysdef = Tkidef = 1;
		return true;
	}

	// =====================================================================
	// SOMAS DIRETAS (zeni cru, nao razao -- nunca vire "Nx" numa UI)
	// =====================================================================
	public double HVBPExpAdd, MagAdd, TMagAdd;
	public double FuseBuff, HVBPAdd, CooldownAmount, majin_absorb_bp, AbsorbBP;
	public bool AbsorbDeterminesBP, HVBPAddEnd;

	/// <summary>
	/// `HasSoul` (`Absorption.dm:6`): nasce com alma; o Soul Absorb (`demon.dm:41-42`) a tira, uma vez
	/// na vida. Vai pro save junto com a ficha. Ver o lote G12.
	/// </summary>
	public bool HasSoul = true;

	// =====================================================================
	// GOD KI
	// =====================================================================
	public GodKiState? godki;

	/// <summary>
	/// (2026-10-27, o pedido 124c) OS HABITANTES QUE ESTE PERSONAGEM JA VIU DE PERTO, pelo MOLDE -- a categoria "Habitantes" da lista da
	/// mente (`GameServer.MenteLista.cs`), anotada como os chefes vistos. Nulo em save de antes. Nao existe no DM.
	/// </summary>
	public HashSet<string>? HabitantesDaMente;

	/// <summary>(2026-10-27, o pedido 124c) Ate quando (ms do relogio do servidor) quem PERDEU na mente nao mergulha de novo. Zero = livre.</summary>
	public long mergulho_bloqueado_ate;
	public bool godki_gt_mode;
	public double godki_boost = 2.5, gt_boost = 3;   // (2026-10-23) o `godki_give_mult` saiu da ficha -- ver `GodKiFactor`
	public double ssj = 0, lssj = 0;
	public bool beast_form, MysticActive;

	// =====================================================================
	// CASOS ESPECIAIS DE FIM DE CONTA
	// =====================================================================
	/// <summary>
	/// Revive por Zeni: BP em 25% ate este instante (em ms de relogio real) -- A REGRA DE ANTES. Desde 2026-10-23 (o dono) a volta paga nao
	/// corta o poder: so o defeito injetado `Alem.DebuffDoEnmaComoAntesDeTeste` escreve e le o campo. Ele FICA porque o save de quem pagou o
	/// Enma ate a v0.4.4 o traz (o JSON velho carrega igual, e o prazo dele nao corta nada).
	/// </summary>
	public long zeni_revive_debuff_until;

	/// <summary>
	/// O `hell_lockout_until` do DM (`SkyNPCs.dm:101`): ate quando (ms do relogio do servidor) esta alma
	/// cumpre pena no Inferno. Zero = sem pena. Quem escreve e o julgamento do Enma
	/// (`GameServer.JulgarProInferno`); quem apaga e o tique da pena (`CumprirPenaNoInferno`).
	/// </summary>
	public long hell_lockout_until;

	/// <summary>
	/// (2026-10-19) O RESTO DA PENA DE QUEM VOLTOU A VIDA COM ELA CORRENDO, em ms -- o relogio PARADO. Zero = nada guardado. O dono:
	/// *"Vivo, ele fica livre; quando morrer de novo, volta pro Inferno pra cumprir o resto da pena"*. Vem em ms, e nao num instante
	/// como o `hell_lockout_until` logo acima, porque o tempo vivido nao conta como pena cumprida. Quem guarda e quem devolve ao
	/// relogio (na chegada da alma ao Outro Mundo) e o tique da pena (`CumprirPenaNoInferno`). Nao existe no DM.
	/// </summary>
	public long pena_do_inferno_guardada_ms;

	/// <summary>
	/// (v0.3.0) ATE QUANDO ESTE MORTO VISITA OS VIVOS -- o passe do Enma (no padrao, 100.000 zeni e um dia do jogo; eram sete ate 2026-12-06), em ms do relogio
	/// do servidor, como a pena do Inferno logo acima. Zero = sem passe. Quem escreve e o Enma
	/// (`GameServer.EnmaPasse`); quem apaga e o relogio do passe, a volta a vida e o "morrer de novo". Nao existe no DM.
	/// </summary>
	public long passe_do_enma_ate;

	/// <summary>
	/// (2026-12-09, o pedido 343) ATE QUANDO O MAJIN DIGERE O ULTIMO NPC QUE DEVOROU, em ms do relogio do servidor (`NowMs`). Zero = nada.
	/// Arma no `AbsorverMajin` ao devorar um NPC (`AbsorcaoMajin.DigestaoDoNpcMs`) e so barra OUTRO NPC: absorver jogador nao espera. Vai
	/// pro save com a ficha (o relog e a queda do servidor nao a apagam). Nao existe no DM.
	/// </summary>
	public long majin_digestao_ate;

	/// <summary>
	/// (2026-10-27, o pedido 124d) ESTE PERSONAGEM JA CORREU A SNAKE WAY -- a pe, da mesa do Enma ate o Sr. Kaioh. Uma vez na vida: deu o BP
	/// fixo da chegada, e e o que o Sr. Kaioh pede pra ensinar (Kaio-ken, Genkidama). Ver `GameServer.SnakeWay.cs`. Nao existe no DM.
	/// </summary>
	public bool SnakeWayFeita;

	/// <summary>
	/// ATE QUANDO ESTE CORPO NAO PODE FUNDIR DE NOVO -- o `fusion_cooldown_until` do DM
	/// (`Fusion.dm:28`), em ms de relogio real (a mesma unidade do
	/// <see cref="zeni_revive_debuff_until"/> logo acima).
	///
	/// ============================ ELE MORA AQUI PORQUE PRECISA ATRAVESSAR O LOGOUT ============================
	/// No original a declaracao esta dentro do bloco `mob/var` e **sem `tmp/`** -- as tres linhas
	/// vizinhas (`:26-27` e `:29`) sao `tmp/` e esta nao e. E essa ausencia que faz a recarga de 1 h
	/// viajar no savefile.
	///
	/// O port guardava isto num dicionario do servidor com o ID DE SESSAO como chave, e o apagava no
	/// logout de proposito (id se reusa). O efeito era que **Alt+F4 zerava a espera dos dois**, e a
	/// recarga -- o unico freio do sistema inteiro -- virava opcional: funde, separa, relog, funde de
	/// novo, e o `FuseBuff` de `(A+B)*2` sai de graca.
	///
	/// Aqui ele persiste sem uma linha de encanamento: o `CharacterSave.Ficha` serializa este objeto
	/// INTEIRO (ver `Server/CharacterStore.cs:37-43`), que e a mesma razao pela qual o DM o guarda no
	/// mob e nao num datum a parte.
	///
	/// **ZERO = pode fundir.** Nao ha valor "nao inicializado" a distinguir: save antigo carrega 0 e
	/// 0 e o passado, entao quem ja existia continua podendo fundir -- que e o lado certo do erro.
	/// ======================================================================================================
	/// </summary>
	public long fusion_cooldown_until;

	// =====================================================================
	// O BIO-ANDROIDE DE LABORATORIO -- `Code/Modules/Tech/DNALabs.dm`
	// =====================================================================
	/// <summary>
	/// ESTE CORPO SAIU DE UM TANQUE (`bio_lab_born`). E o que separa o bio de LABORATORIO da raca
	/// nativa: o primeiro tem escada por CONTAGEM DE ABSORCOES e SSJ2 pela morte, a segunda sobe
	/// por limiar de BP. Ver o cabecalho de <see cref="bio_stage"/>.
	/// </summary>
	public bool bio_lab_born;

	/// <summary>
	/// ============================ O DEGRAU DO BIO E ESTADO PERMANENTE, E **NAO** UMA FORMA ============================
	/// 1 larva, 2 imperfeito, 3 semi-perfeito, 4 perfeito. E a decisao de projeto mais importante
	/// deste sistema, entao ela esta escrita aqui e nao no relatorio de uma sessao:
	///
	/// No DM os degraus 2/3/4 fazem **`BP *= 2`** e **`BP *= 4`** (`DNALabs.dm:620,628`) -- eles
	/// mexem no BP BASE, de forma permanente, e trocam o `icon` E o `oicon` (o CORPO, nao um
	/// overlay). Nada disso e um buff: nao ha `Loop`, nao ha dreno, nao ha como reverter.
	///
	/// Poe-los no <see cref="Jandirus.Core.Forms.Catalogo"/> como uma linha de forma teria mentido
	/// em tres contas de uma vez -- o teto de treino (`relBPmax` le o BP base), o teto do Zenkai
	/// (`ZenkaiCeiling`) e o `CapCheck` --, porque todas elas leem o BP e nao o `expressedBP`. Um
	/// bio perfeito ficaria com 4x de poder na tela e o teto de treino de uma larva.
	///
	/// **O QUE E FORMA MESMO E SO A SUPER PERFEITA** (`Cell4()`, `CellFormBuff.dm:73`): 8x
	/// temporario, com dreno, que cai sozinho quando o Ki acaba. Essa sim tem entrada no catalogo
	/// (`super_perfect`), e e a unica.
	/// ================================================================================================================
	/// </summary>
	public int bio_stage;

	/// <summary>(2026-12-16, o pedido 403) A oferta sobrevive a queda do BP e a evolucao e definitiva.</summary>
	public bool demon_can_evolve, demon_evolved;

	/// <summary>
	/// HAVIA DNA SAIYAJIN NA FORNADA (`bio_saiyan_dna`). Abre o <see cref="canSSJ"/> e e requisito
	/// do despertar do SSJ2 pela morte (`DNALabs.dm:650`).
	///
	/// **NAO E O QUE DA ZENKAI.** A mensagem do original promete isso (`:480`) mas o
	/// `has_zenkai()` responde TRUE na primeira linha pra qualquer bio-androide
	/// (`combatgains.dm:14`), com ou sem sangue Saiyajin. Ver <see cref="HasZenkai"/>.
	/// </summary>
	public bool bio_saiyan_dna;

	/// <summary>
	/// HAVIA, NA FORNADA, DNA DE UMA RACA QUE RESPIRA NO VACUO -- e por isso ESTE corpo respira.
	///
	/// ============================ POR QUE E UM CAMPO GRAVADO, E NAO UMA PERGUNTA ============================
	/// Porque **a fornada morre no parto**: `NascerBioAndroide` zera `lab.Fornada` na primeira linha,
	/// poe `Genoma = null` e reescreve a `ParentRace` pra "BioAndroid". Passado o nascimento nao
	/// sobrou ninguem no mundo que saiba quem foram os doadores -- ou este bit e escrito na hora e vai
	/// pro disco, ou a informacao deixa de existir. E exatamente o motivo do
	/// <see cref="bio_saiyan_dna"/>, que e o vizinho de cima justamente por isso.
	///
	/// **QUEM DECIDE O VALOR CONTINUA SENDO O <see cref="Jandirus.Core.World.Vacuo"/>.** O parto
	/// pergunta `Vacuo.RespiraNoVacuo(amostra.Raca, amostra.RacaDoPai)` a cada doador -- nao ha uma
	/// segunda lista de raca aqui, e nao pode haver: foi assim que a regeneracao por raca errou nos
	/// DOIS sentidos (deu habilidade a quem nao devia e tirou de quem devia). Mudar a lista do dono em
	/// `Vacuo.RacasQueRespiram` muda o bio junto, no mesmo dia, sem tocar neste arquivo.
	///
	/// E ele entra no funil pelo `folegoConcedido` (`GameServer.Vacuo.SufocaAgora`), no mesmo `||` do
	/// cargo e do traje: um bio que herdou o folego E veste a roupa nao respira duas vezes, e um que
	/// nao herdou continua salvo pela roupa.
	/// =====================================================================================================
	///
	/// ============================ E ISTO DIVERGE DO DM, DE PROPOSITO ============================
	/// No original o Bio-Androide respira SEMPRE, sem olhar doador nenhum: `statbiodroid.dm:51` poe
	/// `"Space Breath" = 1` no proto da raca, e o parto (`DNALabs.dm:460-465`) semeia o genoma **so**
	/// do proto Bio-Android -- quatro doadores humanos dao um bio que respira igualzinho.
	///
	/// O dono pediu outra coisa, literal: *"bio androides pegam a capacidade de respirar no espaco
	/// caso uma das racas q esta em seu dna consiga"*. Isso e MAIS RESTRITIVO que o original, e esta
	/// escrito aqui pra que ninguem "conserte" o port pro lado do DM sem perceber que estaria
	/// desfazendo um pedido.
	/// ======================================================================================
	/// </summary>
	public bool bio_dna_respira;

	/// <summary>
	/// (v0.3.0) AS RACAS DOADORAS -- o sangue que este bio carrega, gravado no parto (a fornada morre nele, pelo motivo do
	/// <see cref="bio_dna_respira"/>). E daqui que saem as passivas e as arvores raciais dele: ver
	/// <see cref="Jandirus.Core.Races.SangueDoBio"/>. Vazia no bio de antes da v0.3.0 (dele so o <see cref="bio_saiyan_dna"/>).
	/// </summary>
	public List<string> bio_racas_dna = [];

	/// <summary>
	/// (2026-12-18, o pedido 448) O motor herdado mantem o Ki. So sustenta o vigor quando nao ha DNA Majin.
	/// </summary>
	public bool bio_dna_infinito;

	/// <summary>
	/// (2026-10-17) O MARCO DO DEGRAU (0 = a propria forma; 1..5) e os PASSOS ja andados rumo ao proximo -- a escada do adendo do dono, que
	/// trocou a contagem do DM (dez jogadores ou um androide por degrau). Ver `Races.BioAndroids.Andar`.
	/// </summary>
	public int bio_marco;
	public double bio_passos;

	/// <summary>
	/// (2026-10-17) A VERSAO DA ESCADA neste save: 0 = a do DM (o perfeito multiplicado 2x e depois 4x = 8x no BP base), 1 = a dos marcos.
	/// O perfeito antigo vira o MARCO 2 do perfeito novo (que e 8x), sem mexer no BP -- `GameServer.TickDaLarva`.
	/// </summary>
	public int bio_tabela;

	/// <summary>O SSJ2 ja foi despertado PELA MORTE. Uma vez na vida (`bio_ssj2_by_death`).</summary>
	public bool bio_ssj2_by_death;

	/// <summary>
	/// (2026-10-17) A LARVA VESTIDA -- o adendo do dono: a larva e uma transformacao que o bio usa a qualquer hora. A forma
	/// de barata POR CIMA do degrau: o `bio_stage` continua sendo o degrau maduro (e o BP base, com o multiplicador dele dentro, nao se mexe), e
	/// e pra ele que o corpo volta ao amadurecer -- enterrado 5 min (`BioAndroids.SegundosEnterradoPraAmadurecer`). A larva RECEM-NASCIDA e o
	/// `bio_stage == Larva`; pras duas vale o mesmo (`BioAndroids.EmLarva`).
	///
	/// DIVERGENCIA DECLARADA do `bio_mature_realtime` do DM (`DNALabs.dm:494-518`, o relogio de um dia in-game que rompia a carapaca sozinho):
	/// pela regra do dono a larva so sai da carapaca ENTERRADA, a recem-nascida tambem.
	/// </summary>
	public bool bio_larva;

	/// <summary>
	/// (2026-10-17) O NUCLEO DO BIO-ANDROIDE (o adendo do dono): o membro onde ele mora -- braco esquerdo, braco direito, perna esquerda, perna
	/// direita ou cabeca; vazio = ainda nao escolhido, e a escolha e uma so, pra sempre -- e quantas vezes ele ja reergueu o corpo (duas no
	/// maximo: na segunda ele detona e destroi o membro). Ver `GameServer.Nucleo.cs`.
	/// </summary>
	public string bio_nucleo = "";
	public int bio_nucleo_usos;

	/// <summary>
	/// (2026-10-17) AS SKILLS RACIAIS QUE O BIO ESCOLHEU DO SANGUE -- o adendo do dono: *"o bio androide pode escolher dentre as raças de seu dna
	/// quais skills (passivas e ativas) ele quer, com limite de 6 skills"*. Os bits de `Races.SkillRacial`, ate seis, PRA SEMPRE (uma por vez,
	/// na aba Skills). O bio NPC sai do molde com a dele (`SkillsRaciais.EscolhaDoNpc`). Ver `Races.SkillsRaciais`.
	/// </summary>
	public uint bio_skills;

	/// <summary>
	/// A FORMA PERFEITA E PERMANENTE (`form3cantrevert`). No lab-bio ela vem de graca no degrau 4;
	/// na raca nativa ela vem de SOBREVIVER a propria morte. E requisito da Super Perfeita.
	/// </summary>
	public bool form3cantrevert;
	/// <summary>Vazamento do Frost mutante: abaixo de 1 o poder escapa ate o piso.</summary>
	public double fd_release = 1;

	/// <summary>
	/// O `fd_ki_locked` do original: o Mutante PERDEU o controle do ki.
	///
	/// Mora aqui, ao lado do vazamento que ele causa, porque no DM os dois sao `mob/var` vizinhos --
	/// e porque quem o LE nao e o motor de formas e sim a carga (`CargaDeKi.Passo`, o
	/// `Power Control.dm:141`): com o ki solto, a tecla C morre ate ele recuar pra uma forma que
	/// segure. Quem o ESCREVE e o motor do Mutante (`GameServer.Frost.cs`), e so ele.
	///
	/// **NAO da pra derivar de `fd_release &lt; 1`**, e a ordem do original e o motivo: o controle se
	/// perde PRIMEIRO (`fd_ki_locked = 1`, com aviso no chat) e so entao a liberacao comeca a cair,
	/// 1,2% por segundo. No instante em que ele trava, `fd_release` ainda vale 1 -- e e exatamente
	/// esse instante que precisa matar a tecla C, senao o jogador enche o tanque no unico segundo em
	/// que a regra ainda nao pegou.
	/// </summary>
	public bool fd_ki_locked;

	// =====================================================================
	// GANHOS
	// =====================================================================
	public double UPMod = 1;          // Potencial da raca: define o teto pessoal de treino
	public double relcaprate = 1, HBTCMod = 1, bgains = 1, tgains = 1, tailgain = 1;
	/// <summary>
	/// O BANCO DO POTENCIAL (o `unusedPotential` do DU) -- o nome do DM ficou, a pedido do dono: *"o hidden potential meio q pode ser
	/// usado como essa pool, so pra manter a variavel"*. Enche com uma fatia de cada ganho (`GanhoDeAtividade`) e so sai pelos que
	/// liberam (`LiberarOPotencial`). Nasce com 1, o do DM. (2026-10-26) O sistema antigo que morava aqui -- o pingo no BP, a idade que
	/// somava, a razao potencial/BP no Ki maximo e na raiva -- saiu do jogo.
	/// </summary>
	public double hiddenpotential = 1;

	/// <summary>
	/// (2026-10-26) O ESTOQUE DO SISTEMA ANTIGO JA FOI ZERADO NESTA FICHA -- o dono escolheu zerar o potencial oculto que os saves de antes
	/// do banco traziam (o 1 de nascenca, os anos, a heranca, as compras, o eco de quem reencarnou). Falso num save de antes (o campo nao
	/// existia), verdadeiro em quem nasce depois. Ver <see cref="ZerarOPotencialAntigo"/>.
	/// </summary>
	public bool potencialAntigoZerado;

	/// <summary>
	/// (2026-10-26) ZERA O ESTOQUE ANTIGO, uma vez por ficha: o login de um save de antes do banco chega aqui com o numero do sistema
	/// velho, e o banco comeca do zero. Devolve se zerou.
	/// </summary>
	public bool ZerarOPotencialAntigo()
	{
		if (potencialAntigoZerado) return false;
		potencialAntigoZerado = true;
		hiddenpotential = 0;
		return true;
	}

	/// <summary>
	/// ANOS VIVIDOS DEPOIS QUE O PERSONAGEM FOI CRIADO. Nao e a idade da ficha.
	///
	/// Quem nasce aos 18 e faz 19 tem 1 aqui. Nasce em 0 ate num Majin criado com a idade no milhao:
	/// a idade digitada na criacao, o desejo de juventude e o admin nao entram. So sobe quando um ano
	/// de vida de verdade fecha (calendario, sala do tempo, estirao), em <see cref="ContarOsAnos"/>.
	/// </summary>
	public int anosDesdeACriacao;
	public double BoostMult = 0;
	public bool isHV, BoostActive;

	/// <summary>Multiplicadores de RITMO que vem do genoma (misc_stats).</summary>
	public double TrainMod = 1, MedMod = 1, SparMod = 1, GravMod = 1;

	/// <summary>Multiplicador de MARCO de poder: so sobe ao romper um patamar da propria raca.</summary>
	public double bp_milestone_mult = 1;
	public HashSet<string> bp_milestones_done = new(StringComparer.Ordinal);

	public double StamBPGainMod = 1;

	/// <summary>Ganho acumulado enquanto o personagem NAO treina, pra quem interpreta nao ficar pra tras.</summary>
	public double BPBuffer = 0;
	public int Gaintimer = 0, Buffertimer = 0;

	/// <summary>
	/// Ritmo da ZONA. Sala do Tempo multiplica por 280 (1 dia la = 1 ano), Dimensao Mental
	/// divide por 4. O servidor escreve isto na troca de zona.
	///
	/// ============================ ELE PASSOU A SER ESCRITO DE VERDADE ============================
	/// Ate a camada 2 da Sala do Tempo (13.4) este campo era lido em quatro caminhos de ganho
	/// (`TrainGain`, `AttackGain`, `BlastGain`, `GravGain`) e **o servidor nunca o escrevia** -- so a
	/// `TrainBench` do pipeline. Ou seja: a constante `GainKnobs.TimeChamberMult` existia, a
	/// multiplicacao existia, e mesmo assim a Sala rendia igual a um campo qualquer da Terra.
	///
	/// Quem escreve agora e <see cref="Jandirus.Core.World.SalaDoTempo.AplicarRitmo"/>, e ele escreve
	/// **os dois** campos de zona de uma vez, nas duas direcoes (entrando 280, saindo 1). Uma casa so
	/// pros dois porque "ligou e esqueceu de desligar" e o modo de falha obvio aqui -- um jogador que
	/// saisse da Sala com 280 no bolso treinaria a 280x na Terra pra sempre.
	/// ==========================================================================================
	/// </summary>
	public double zoneGainMult = 1;

	/// <summary>
	/// (2026-10-27, o pedido 124b) ATE QUANDO (ms do relogio do servidor) ESTE CORPO ESTA INSPIRADO: o treino com um habitante que chegou ao
	/// fim deixa o treino (a tecla T) `Amizade.MultiplicadorDoInspirado` vezes, por `Amizade.MinutosDoInspirado`. Zero = nao esta. Vai pro
	/// save como a pena do Inferno: quem sai e volta dentro do prazo segue inspirado. Quem le e o `GameServer.Treinar`. Nao existe no DM.
	/// </summary>
	public long inspirado_ate;

	/// <summary>
	/// Ritmo de MAESTRIA DE FORMA da zona -- campo separado do <see cref="zoneGainMult"/> de
	/// proposito, e o proposito e um numero diferente.
	///
	/// Dentro da Sala do Tempo o BP rende **280x** e a maestria sobe **4x**, e isso NAO e
	/// inconsistencia: o 280 e tempo comprimido (um dia la vale um ano de treino), e maestria e
	/// COSTUME COM A FORMA -- acelerar as duas no mesmo fator entregaria todas as formas dominadas
	/// numa unica sessao de 48 minutos. E regra do dono (13.6d) e esta e a razao escrita, pra ninguem
	/// "consertar" a diferenca depois.
	///
	/// Quem le e o funil de maestria do servidor (`GameServer.SubirMaestriaDaZona`), que e o unico
	/// ponto por onde os dois tiques de forma (a escada e o Oozaru) creditam maestria.
	/// </summary>
	public double zoneMasteryMult = 1;

	// --- estado do laco de treino (o que o BYOND guardava em tmp) ---------
	public bool train, med;   // (a janela do tiro, `minuteshot`, e a contagem dela moram em `Fighter.JanelaDoTiro.cs`, fora do save)
	public int missedtrain;
	// (2026-12-10, o pedido 364) O ACUMULADOR ESCONDIDO DO DM NAO RENDE MAIS NADA e saiu do save: era a "piscina" que o T e o tiro enchiam e
	// o golpe seguinte pagava ate 25x. Fica o campo, que as bancadas ainda zeram. O aquecimento de verdade e o de baixo.
	[System.Text.Json.Serialization.JsonIgnore] public double tmp_activ_gains;
	public Facing lastdir = Facing.South, dir = Facing.South;

	// --- o aquecimento do self train (2026-12-10, o pedido 364): VAI PRO SAVE ---------
	/// <summary>
	/// (2026-12-10, o pedido 364) A BARRA DO AQUECIMENTO, de 0 a 1, que o jogador nao ve: o passe de T pago a enche em
	/// `GainKnobs.SegundosPraAquecer` s, e a primeira troca de golpes depois de cheia a gasta. Ver `AquecimentoDoTreino`.
	/// </summary>
	public double aquecimento;

	/// <summary>
	/// (2026-12-10, o pedido 364) ATE QUANDO O AQUECIDO RENDE, no relogio de parede (o `NowMs` do servidor, ms Unix); zero = nunca armou.
	/// Escrito pelo `AquecimentoDoTreino.Armar` na primeira troca com a barra cheia, e corre tambem com o jogador fora do jogo.
	/// </summary>
	public long aquecidoAte;

	// --- peso ------------------------------------------------------------
	public double Weighted = 0;        // quanto de peso o personagem esta vestindo

	/// <summary>
	/// (LEGADO, ate 2026-10-18) O peso maximo dos pesos MORAVA AQUI, e era o de todo peso da mochila. Hoje ele mora no ID de cada peso
	/// (`PesoDeTreino.IdDe`): este campo so e lido UMA vez, pela migracao do login (`CharacterStore.ParaJogador`), que o passa pros pesos de
	/// fabrica da mochila e o zera.
	/// </summary>
	public double pesoMaximoKg;

	/// <summary>(LEGADO, ate 2026-10-18) A arte dos pesos -- o mesmo caminho do <see cref="pesoMaximoKg"/>: so a migracao do login a le.</summary>
	public string pesoArte = "";

	/// <summary>
	/// (2026-10-18) QUAL PESO ESTA NO CORPO -- o id inteiro dele (o maximo e a arte vao junto, `PesoDeTreino.IdDe`); vazio = nenhum. Escrito
	/// pelo "ajustar"/"equipar" e apagado pelo "tirar" (`GameServer.AjustarPeso`). Dele saem o teto do quanto se veste, a folha no corpo e o
	/// que o saque, o chao e o bau nao levam. Vai pro save com a ficha, como o `Weighted`.
	/// </summary>
	public string pesoVestido = "";

	/// <summary>
	/// (v0.3.0) A PORCENTAGEM DO PESO MAXIMO QUE O JOGADOR ESCOLHEU da ultima vez (0 a 100; zero = nunca escolheu) -- o `pounds`
	/// dos pesos do DM (`Tier 1.dm:110`), guardado: o "equipar" da mochila veste com ela (dono, 2026-10-15). Quem escreve e o
	/// "ajustar" (`GameServer.AjustarPeso`); tirar os pesos nao a apaga. Vai pro save com a ficha, como o peso maximo.
	/// </summary>
	public double pesoPct;

	/// <summary>
	/// (2026-12-11, o pedido 361) O GANHO AUTOMATICO DOS PESOS: o multiplicador de ganho que o jogador quer manter (uma casa, de 1,1 a 8; zero =
	/// desligado). Quem escreve e o "auto" da mochila (`GameServer.EscolherOAlvoDoPeso`); o ajuste a mao o desliga, e o desmaio tambem (o
	/// dono: "Sim, desliga" -- o `GameServer.ManterOPesoNoAlvo`). Quem veste e o `GameServer.AjustarPeso`, e quem acompanha a gravidade e o
	/// `GameServer.ManterOPesoNoAlvo`. Tirar os pesos nao o apaga: o "equipar" veste de novo nele. Vai pro save com a ficha, como a
	/// porcentagem guardada.
	/// </summary>
	public double pesoAlvo;

	/// <summary>
	/// (v0.3.0) O KI DE UM CHEFE DE SAGA NAO ACABA -- dono, 2026-10-15: *"faça boss de saga de ki infinito pra deixar mais
	/// desafiador"*. Ligado no nascimento do chefe (`GameServer.NascerChefeDaSaga`); quem o le e o cadeado do corpo
	/// (`Nutricao.KiSempreCheio`). E de corpo de NPC: jogador nenhum nasce com ele.
	/// </summary>
	public bool KiDeChefe;

	/// <summary>
	/// (2026-10-24) O TEMPO DE LUTA, em segundos, de todas as aulas com o Whis e com o Bills -- o que o ensino dos principios conta (o
	/// dono: *"apos alguns treinos ambos whis ou bills começam a ensinar"*). Vai pro disco com a ficha. Ver `GameServer.CreditarAAula`.
	/// </summary>
	public double aulaComWhis, aulaComBills;

	/// <summary>
	/// (2026-10-18) O PISO DO TANQUE DO CHEFE DE SAGA, em Ki -- ver o `Statify`. Com ele o tiro mais caro que um chefe sabe (o Dodon Ray,
	/// `21*29` BaseDrain por ciclo) custa perto de um terco do tanque, e o Death Beam do Freeza (`21*25`) um pouco menos.
	/// </summary>
	public const double PisoDoTanqueDeChefe = 50_000;

	/// <summary>DEFEITO INJETADO (`--chefesteste`): o chefe de saga volta ao tanque de NPC -- o jogo de antes. Falso em jogo, sempre.</summary>
	public static bool ChefeSemPisoDeTanqueDeTeste;

	/// <summary>
	/// ESTE CORPO VESTE UMA ARMADURA QUE O PROTEGE? Quem escreve e o servidor, a cada tique de ficha, olhando a roupa
	/// do corpo (`GameServer.VesteArmadura`) -- e por isso ela nao e estado de verdade: o save a leva junto, e o
	/// primeiro tique depois do login a reescreve. O que ela rende esta em `Core/Items/ArmaduraDeTech.cs`.
	/// </summary>
	public bool armadura;
	public double weight_ratio = 0;
	public double weight_cap_hw = 0;   // RECORDE do corpo: nunca cai (senao vira espiral)

	// --- Zenkai ----------------------------------------------------------
	public double ssj3at = 2e10;       // BP de referencia do SSJ3 -- teto de aposentadoria do Zenkai
	public double ssj3LearnReq = 0;    // requisito pessoal, quando ja sorteado
	public string ParentRace = "";
	public bool canSSJ;

	// =====================================================================
	// LOTE G11 -- os campos que as skills "mudas" do censo escreviam no DM e o port nao tinha.
	// Todos `double` de proposito: o extrator de skills (`EfeitosDeSkill`, canal ATRIBUICAO) e o
	// motor de niveis so escrevem campo `double` por reflexao, e e por eles que `partplant`,
	// `can_stretch_arms`, `psythre`, `cangivepower`, `hellstar_disabled` e `teleskill` chegam aqui
	// ao aprender a skill (`skills.json`: flags). Persistem com a ficha (a JSON inclui campos).
	// =====================================================================
	public double makyosunmastery, makyomoonmastery, makyoaamastery;   // maestria 0-100 do astro (makyo.dm:16-18)
	public double hellstar_disabled = 1;   // makyo.dm:135 (o Above_All escreve 0; a Estrela nao existe no port)
	public double teleskill = 1;           // yardrat.dm:68 -- cresce com a distancia teletransportada
	public double partplant, can_stretch_arms, psythre, cangivepower;   // alien.dm:131, namekian.dm:139, heran.dm:151, givepower.dm:13
	public double stored_time;             // kanassa-jin.dm:50 -- a moeda do tempo guardado (1 por mes)
	public double stuckage;                // kanassa-jin.dm:60 -- a idade em que o Time Store prendeu o corpo (0 = ainda nao)
	public double unlockPotential;         // UnlockPotential.dm:5 -- 1 = ja despertou, UMA vez por vida
	public double sacredwater;             // EarthRanks.dm:181 -- 1 = ja bebeu a Agua Ultra Divina do Mirante e aguentou (ver `Tech.AguaSagrada`)
	// (2026-10-26) O BANCO DO POTENCIAL, COMO NO DU (`GainKnobs.PotencialDoGanhoMin`): a hora em que o proximo liberador pode soltar o
	// banco (relogio real, ms -- o `nextUnlockUse`), os goles da Agua que deram (o `sacredWaterUses`) e o ritual do Kaioshin, que e uma
	// vez por personagem (o dono).
	public long liberarPotencialEm;
	public int golesDaAgua;
	public bool ritualDoKaioshinRecebido;
	// (2026-10-29) O PRESENTE DO DRAGAO QUE AINDA DORME (o pedido 157): o Namekuseijin que pede PODER abaixo do ki divino dele ganha o
	// Orange guardado -- aqui fica o nome do dragao que o deu ("" = nenhum). Quando o BP base alcanca o requisito pessoal, a forma
	// desperta e o chat avisa (`GameServer.ConferirOPresenteDoDragao`).
	public string orangeDoDragao = "";
	public double expandlevel;             // Body Expansion.dm:9 -- o grau atual da expansao
	public double observingnow;            // observe.dm:7/12 -- projetando a mente em alguem

	// =====================================================================
	// LOTE G13 -- a familia da MENTE (`/datum/skill/tree/Mind`, "Strength of Mind").
	//
	// Os tres sao `double` pelo mesmo motivo dos de cima: o motor de niveis so ESCREVE campo
	// `double` por reflexao, e `buffregen` chega exatamente assim -- e um `savant.buffregen=1` no
	// degrau 30 da Advanced Ki Circulation (`Mind.dm:498`). Enquanto o campo nao existia, aquele
	// degrau escrevia num campo inexistente e o relatorio nem reclamava: ninguem no port jamais
	// tinha chegado ao nivel 30 daquela skill pra a escrita ser TENTADA.
	// =====================================================================

	/// <summary>
	/// `savant.kibuffon` (Ki2.0/KiBuffs.dm:2) -- um buff de Ki de pe: Focus, Efficiency ou Energy
	/// Shield. Quem liga e desliga e o motor de buffs do servidor (`GameServer.LigarBuff`).
	///
	/// Ele e condicao de exp em SEIS skills (as tres de Circulacao x Basic/Advanced/Perfect) e o
	/// portao do <see cref="buffregen"/>.
	/// </summary>
	public double kibuffon;

	/// <summary>
	/// `savant.buffregen` (Mind.dm:498) -- a Advanced Ki Circulation no nivel 30 faz o corpo se
	/// curar enquanto um buff de Ki estiver ligado (`SpreadHeal(0.01)` por tique, `:517`).
	/// </summary>
	public double buffregen;

	/// <summary>
	/// `savant.studying` (KiStatsModule.dm:49) -- o laco do verb `Study_Other` esta de pe. Fonte de
	/// exp das tres skills de Percepcao. `tmp` no DM; aqui ele e zerado ao entrar (o laco nao
	/// sobrevive a sessao).
	/// </summary>
	public double studying;

	/// <summary>O genoma que gerou este lutador. Usado pra saber a fracao de sangue Saiyajin.</summary>
	public Races.Genome? Genoma;

	// =====================================================================
	// RESULTADO
	// =====================================================================
	public double expressedBP;        // o numero que o mundo LE (scouter, dano, ranking)
	public double relBPmax;           // teto pessoal de treino
	public double peakexBP;           // o que seria sem idade/peso/ferimento
	public double Egains = 1;         // multiplicador de ganho de treino
	public double expressedAdd;

	/// <summary>
	/// Razoes de estado do corpo. Comecam em 1 (corpo inteiro) -- no DM sao `tmp` sem valor
	/// inicial, ou seja ZERO ate o primeiro powerlevel rodar, e o Statify le elas um tick
	/// antes de existirem. Zero ali nao e valor de projeto, e variavel nao inicializada.
	/// </summary>
	public double kiratio = 1, hpratio = 1, staminaratio = 1;

	/// <summary>
	/// (2026-10-24) A VIDA QUE PESA NO PODER, 0-100 -- o `hpratio` le ESTA, e nao o `HP`. O dono: *"so começa a perder bp quando membros
	/// começam a ficar abaixo de 50%"*. Quem a escreve e o corpo, junto da vida (`CombatState.SincronizarVida`, pela
	/// `DebuffsDeMembro.VidaQuePesaNoPoder`). NEGATIVA = ainda sem corpo (a ficha solta das bancadas de conta): o `PowerLevel` le
	/// entao o `HP` como se fosse um membro so.
	/// </summary>
	public double vidaQuePesa = -1;
	public double buffBuff, formBuff, deBuff, statusBuff, netBuff, nnetBuff = 1;
	public double fusionBuff = 1, angerBuff = 1;

	/// <summary>
	/// A GRAVIDADE COMO DIVISOR DE CONDICAO -- irma de <see cref="deBuff"/>, <see cref="statusBuff"/>
	/// e <see cref="AgeDiv"/>, e ate agora a unica da familia que era VARIAVEL LOCAL do PowerLevel.
	///
	/// Ela subiu pra campo quando a <see cref="Inteireza"/> passou a sair do produto dos fatores de
	/// condicao em vez de sair da razao `expressedBP / peakexBP`: sem isto a % nao teria como
	/// enxergar a gravidade, que e justamente um dos tres fatores que o dono citou. Nasce em 1
	/// (nenhum peso de planeta) e o ramo do poder escondido a deixa assim de proposito.
	/// </summary>
	public double gravDiv = 1;

	/// <summary>
	/// Um tick completo, na ORDEM do GlobalStats do BYOND: primeiro os stats, depois o poder.
	/// A ordem importa -- o Statify recalcula MaxKi, e o PowerLevel divide o Ki por ele.
	/// </summary>
	public void Tick(double gravBalance = 1, long agoraMs = 0)
	{
		Statify();
		ClampAnger();
		PowerLevel(gravBalance, agoraMs);
		WeightTick();   // depende do expressedBP que o PowerLevel acabou de escrever
		FecharAJanelaDoTiro(agoraMs);   // (2026-10-24) o `spawn(450) minuteshot=0` do Blast_Gain -- ver `Fighter.JanelaDoTiro.cs`
	}

	/// <summary>
	/// Prende a raiva na faixa valida. No BYOND isto mora no laco Stats(), junto com o
	/// decaimento e os rotulos de humor (que sao do sistema de raiva, outra etapa) -- mas o
	/// CORTE precisa vir junto da conta de poder: sem ele, qualquer coisa que escreva um
	/// Anger alto vira multiplicador de BP direto, que foi exatamente a anomalia do 20x.
	/// Depende do MaxAnger, entao roda depois do Statify.
	/// </summary>
	public void ClampAnger() => Anger = DmMath.Clamp(Anger, 100, MaxAnger);

	// =====================================================================
	// SEMENTE
	// =====================================================================
	/// <summary>
	/// Monta um lutador a partir do genoma ja composto -- a ponte entre a Etapa 3 (racas) e
	/// esta. As chaves sao as do proto do DM; quem nao vier no bloco fica no default.
	/// </summary>
	public static Fighter FromGenome(Genome genoma, StatBlock bloco, double bp, string nome = "")
	{
		var f = new Fighter
		{
			Name = nome,
			Race = genoma.MajorityRace,
			Class = genoma.Class,
			BP = Math.Max(bp, 1),

			physoff = bloco.Stats.GetValueOrDefault("Physical Offense", 1),
			physdef = bloco.Stats.GetValueOrDefault("Physical Defense", 1),
			kioff = bloco.Stats.GetValueOrDefault("Ki Offense", 1),
			kidef = bloco.Stats.GetValueOrDefault("Ki Defense", 1),
			kiskill = bloco.Stats.GetValueOrDefault("Ki Skill", 1),
			technique = bloco.Stats.GetValueOrDefault("Technique", 1),
			speed = bloco.Stats.GetValueOrDefault("Speed", 1),
			magiskill = bloco.Stats.GetValueOrDefault("Esoteric Skill", 1),

			KiMod = bloco.Stats.GetValueOrDefault("Energy Level", 1),
			BPMod = bloco.Stats.GetValueOrDefault("Battle Power", 1),

			basekiregen = bloco.Misc.GetValueOrDefault("Ki Regeneration", 1),
			baseAnger = 100 * bloco.Misc.GetValueOrDefault("Anger", 1),

			// POTENCIAL -> teto pessoal de treino. Vale repetir porque e facil de errar: o
			// relBPmax e `BP * (1 + UPMod) * ...`, entao UPMod ZERO deixa o teto colado no BP
			// atual e o personagem NAO TREINA. O default do DM e 1, e a raca sobrescreve.
			UPMod = bloco.Misc.GetValueOrDefault("Potential", 1),

			TrainMod = bloco.Misc.GetValueOrDefault("Train Mod", 1),
			MedMod = bloco.Misc.GetValueOrDefault("Med Mod", 1),
			SparMod = bloco.Misc.GetValueOrDefault("Spar Mod", 1),
			GravMod = bloco.Misc.GetValueOrDefault("Gravity Mod", 1),

			// (2026-10-18) A INTELIGENCIA DA RACA -- o `savant.techmod = misc_stats["Tech Modifier"]` do DM (`Genetic_Datum.dm:302`), que o port nao
			// escrevia: toda raca nascia com 1. Ver `InteligenciaDaRaca`.
			techmod = InteligenciaDaRaca.DoBloco(bloco),

			Genoma = genoma,
		};

		// o DM protege o ascBPmod contra 0; o mesmo vale pros mods que dividem contas
		if (f.BPMod <= 0) f.BPMod = 1;
		if (f.KiMod <= 0) f.KiMod = 1;

		// Nasce DESCANSADO. O Ki maximo depende do "Energy Level" da raca, entao deixar o Ki
		// no 100 fixo faria um Saiyajin (KiMod 1,4) nascer com 71% de energia -- e um Ki
		// parcial derruba o BP expresso na hora (o kiratio entra no pacote de estado).
		f.Tick();
		f.Ki = f.MaxKi;
		f.Tick();
		return f;
	}
}

/// <summary>
/// O pedaco do datum de God Ki que a conta de poder LE. O motor (maestria, energia,
/// despertar) e outra etapa -- aqui so entra o que vira multiplicador.
/// </summary>
public sealed class GodKiState
{
	public bool usage;        // esta usando agora
	public bool awakened;     // ja despertou alguma vez
	public double mastery;    // 0-100%: destrava Blue (33), Royale/Beast (50), UI/Destruicao (80)
	public double godki_mult = 1;
	public double transform_adjust = 1;
	public bool adjust_me;
	public double efficiency = 1, energy = 100;

	public const double BluePct = 33;
	public const double RoyalePct = 50;
}
