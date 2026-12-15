namespace Jandirus.Core.Stats;

/// <summary>
/// TODOS os botoes de balanceamento do ganho de BP, num lugar so.
///
/// No BYOND eles estavam espalhados por `1A Defines.dm`, `BalanceSettings.dm`, `softcap.dm`
/// e `Gravity.dm`, e alguns so existiam como numero solto dentro da formula. Juntar aqui e
/// o que permite ajustar o ritmo do jogo sem cacar formula.
///
/// Sao estaticos porque no BYOND sao globais de verdade (um admin muda e vale pra todo mundo
/// no servidor). Quem manda neles e o SERVIDOR -- o cliente so recebe o resultado.
/// </summary>
public static class GainKnobs
{
	/// <summary>
	/// A TAXA GLOBAL. Multiplica praticamente todo ganho de BP do jogo: mexer aqui acelera
	/// ou freia o servidor inteiro de uma vez.
	///
	/// (2026-10-16) VINTE VEZES MENOR QUE A DO DM -- o dono: *"o bp gain ta MUITO alto ... diminuir os ganhos em 20x do jogo em
	/// si"* (tres lutas de menos de 3 minutos na Terra, sem bonus nenhum, davam mais de 1k de BP; ele quer uns 50). DIVERGENCIA
	/// DECLARADA. Os multiplicadores (gap, mestre, troca, gravidade, peso, Sala do Tempo) continuam os mesmos, por cima dela.
	/// Passa por aqui todo ganho de BP -- treino, meditacao, luta, ki, gravidade, andar e voar, o buffer de ocio, o potencial
	/// escondido, as gotas das absorcoes -- e nada mais: desejos, itens e Zenkai nao a leem. A maestria de GRAVIDADE tambem a
	/// lia, e ela nao e BP: ficou no ritmo do DM (<see cref="BPTickDoDm"/>).
	///
	/// (2026-10-23) E AGORA SO A METADE DA DO DM -- dez vezes a de 2026-10-16. O dono, junto do peso e da gravidade que passaram a
	/// esmagar o morto: *"isso virou meta do jogo, porem pra compensar suba o bp gain em 10x (tinha dividido por 20 antes entao agr seria
	/// so dividido por 2)"*. O divisor e o dele, e por isso a `--ganhoteste` (familia 5) o confere pelo numero ESCRITO (o mesmo soco de
	/// producao na taxa do DM rende 2x o de agora), e nao lendo este campo; o contra-exemplo dela e o ritmo de 2026-10-16 (`/ 20`).
	/// </summary>
	public static double BPTick = BPTickDoDm / 2;

	/// <summary>A taxa global do DM (`BPTick = 0.000056`). So a maestria de gravidade anda nela -- ver <see cref="BPTick"/>.</summary>
	public const double BPTickDoDm = 0.000056;

	/// <summary>Base FIXA de ganho. Substituiu o `relBPmax` nas formulas de treino -- com o
	/// relBPmax ali o treino compunha como juros e a Sala do Tempo virava bilhoes.</summary>
	public static double LinearGainBase = 1000;

	// --- multiplicadores globais por atividade (knobs de admin) ---------------
	public static double GlobalTrainGain = 1;
	public static double GlobalMedGain = 1;
	public static double GlobalSparGain = 1;
	public static double GlobalGravGain = 1;

	/// <summary>
	/// **QUANTO DO GANHO DE BP A MEDITACAO REALIZA** -- dono, 2026-10-13: *"meditar e training (botao t) tao dano o
	/// mesmo bp/s oq n deveria ser assim, train por consumir vigor deveria dar mais bp/s q o meditate (o train pode
	/// manter os ganhos atuais q ja ta legal), o meditate q deveria ganhar menos bp pq ele n cansa e ainda ganha
	/// energia"*.
	///
	/// POR QUE OS DOIS RENDIAM IGUAL: o `MedGain` tem DUAS parcelas, como no DM -- a da atividade (um vinte e
	/// quatro avos da base) e a do potencial escondido virando poder (`hiddenpotential/30`). A segunda quase nao
	/// difere da do treino (`/32`), e em quem tem potencial alto ela e o ganho inteiro: sentado ou suando, o numero
	/// subia igual. O fator vale pras DUAS parcelas. DIVERGENCIA DECLARADA do DM; o treino nao muda.
	/// </summary>
	public static double MeditarRende = 0.4;

	/// <summary>
	/// A TAXA GLOBAL DO EXP DE SKILL DE KI -- `var/GlobalKiExpRate = 1` (`KiStatsModule.dm:3`).
	///
	/// Ela NAO e irma das quatro de cima: aquelas multiplicam ganho de BP, esta multiplica o exp das
	/// arvores de Ki, dentro do `KiSkillGains` (`Mind.dm:859-871`). Ficam no mesmo lugar porque as
	/// duas familias sao knobs de admin do mesmo painel (`BalanceSettings.dm:20-22`).
	///
	/// (2026-10-17) CINCO VEZES A DO DM -- o dono: *"faça as skills de ki evolurem mais rapido, estamos quase nivel super saiyajin e
	/// nem liberamos o beam ainda"*. DIVERGENCIA DECLARADA. O beam basico e o nivel 25 da Basic Ki Effusion, que so ganha exp com
	/// tiro de Ki; antes dele vem o Ki Unlocked 35 (a bola, que abre a arvore Effusive Mastery). Na taxa do DM, com pericia de Ki
	/// perto de 3: o Ki Unlocked 35 em ~3 h parado (~1,5 h meditando) e a Efusao 25 em ~3.100 bolas; aqui, ~35 min (~17 meditando)
	/// e ~630 bolas. Vale pra TODA skill de Ki (as tres familias da Mente e as maestrias de tiro), e o banco de exp adiantado
	/// (`100 * GlobalKiExpRate`, `Mind.dm:43`) cresce junto. O BP nao le esta taxa (ver <see cref="BPTick"/>).
	/// </summary>
	public static double GlobalKiExpRate = GlobalKiExpRateDoDm * 5;

	/// <summary>A taxa do DM (`GlobalKiExpRate = 1`). A `--niveisteste` mede a de agora contra ela, pela bola de producao.</summary>
	public const double GlobalKiExpRateDoDm = 1;

	/// <summary>
	/// O PESO DA MEDITACAO NO EXP DAS SKILLS DE KI (a arvore da Mente). **1 = o original, sem tirar nem por.**
	///
	/// O item 4 do playtest de 2026-10-10: *"meditar deveria fazer Ki Unlocked e outras skills de ki subirem
	/// mais rapido"*. O bonus EXISTE e e aplicado -- e do DM e esta nos dados (`niveis.json`): Ki Unlocked rende
	/// 2 por tique meditando contra 1 parado (`Mind.dm:126-131`), as tres basicas rendem 2 nos primeiros niveis
	/// (`:189-192`, `:242-247`, `:301-305`), e toda skill da Mente junta exp adiantado enquanto o dono medita
	/// (`:41-48`). O que o jogador nao via era o PROGRESSO (o nivel e o exp nao aparecem em lugar nenhum) e o
	/// tamanho da curva do recem-nascido (`KiSkillGains`: com Ki maximo ate 300 o ganho e multiplicado por
	/// Ki maximo / 3000 -- trinta vezes mais lento com 100 de Ki, como no original).
	///
	/// Este numero multiplica o ganho de curva de uma skill da Mente ENQUANTO O DONO MEDITA, por cima do que o
	/// dado ja diz. Deixado em 1 nada muda; e o botao que o dono pediu pra poder afinar.
	/// </summary>
	public static double MeditacaoNasSkillsDeKi = 1;

	/// <summary>
	/// DEFEITO INJETADO (bancada `--ganhoteste`, familia 6): a gravidade nao multiplica o ganho -- o jogo de antes de 2026-10-16, em
	/// que treinar em 10x rendia o mesmo que em 1x (a parcela que ela somava era ~2% do treino) com o painel dizendo "10x". Lido por
	/// `Fighter.FatorDaGravidade`. Falso em jogo, sempre.
	/// </summary>
	public static bool GravidadeNaoMultiplicaDeTeste;

	// --- (2026-10-26) O BANCO DO POTENCIAL, COMO NO DU -------------------------
	/// <summary>
	/// O BANCO DO POTENCIAL (o pedido 95 do dono, 2026-10-25/26): *"o potencial crescia quando vc treinava e ele n pingava no seu bp ele
	/// acumulava"* -- o `unusedPotential` do DU (`Train New 2021.dm:89`: `unusedPotential += gain * Math.Rand(0.2, 0.4)`). O banco e o
	/// proprio `hiddenpotential` (o dono: *"o hidden potential meio q pode ser usado como essa pool, so pra manter a variavel"*). Cada ganho
	/// de ATIVIDADE (treino, meditacao, luta, ki, voo, nado) guarda nele de 20 a 40% de si (`Fighter.GanhoDeAtividade`), e o banco NAO
	/// pinga mais no BP: so os liberadores o soltam, cada um pelo multiplicador dele (`LiberaOGuru` e os outros).
	///
	/// O QUE SAIU, e era o que fazia a Agua e o Unlock darem bilhoes a quem ja tinha bilhoes: o pingo do potencial no treino, na
	/// meditacao e no soco (`hiddenpotential*BPTick*(1/N)`, do DM), o ano que somava `BP*Potencial` no banco, a heranca do BP dos pais, e
	/// as liberacoes que liam o proprio BP (`BP*0,25*Potencial` no Unlock, um quinto do teto pessoal na Agua).
	/// </summary>
	public const double PotencialDoGanhoMin = 0.2, PotencialDoGanhoMax = 0.4;

	/// <summary>A classe Prodigial ENCHE o banco 1,5x mais depressa -- o dono, 2026-10-26: *"faz ele encher o banco 1,5x ao inves de 1,8x"*
	/// (era o `awaken` 1,8 do Unlock do DM, que multiplicava a liberacao). Sem bonus de raca nenhum: o Potencial da raca nao mexe no banco.</summary>
	public const double BancoDoProdigial = 1.5;

	/// <summary>
	/// QUANTO DO BANCO CADA LIBERADOR SOLTA (o dono, 2026-10-25): o Grande Patriarca 1,25x, a Agua Ultra Divina 1x, o ritual do Kaioshin 2x
	/// (alem do Potential Unleashed), o desejo ao dragao 1,5x e o Unlock Potential de um jogador em outro 1x. O que sai vai pro BP base e
	/// fica. (2026-10-26) E o Android Upgrade, a porta do androide de absorcao (o pedido 95c): 1x, a escolha do dono.
	/// (2026-10-29) E O DESEJO DE PODER, QUE VIROU ESTA LIBERACAO (o pedido 156 -- o dono: *"esfera do dragao normal daria 1,5x a pool do
	/// potencial, black star 2x e super esfera 3x sendo a melhor"*): `LiberaODesejo` no Shenlong, no Porunga e nos sets de jogador,
	/// `LiberaABlackStar` nas Black Star, `LiberaOSuper` no Super Shenlong -- ver `Desejos.LiberacaoDoPoder`.
	/// </summary>
	public const double LiberaOGuru = 1.25, LiberaAAgua = 1, LiberaORitual = 2, LiberaODesejo = 1.5, LiberaOJogador = 1, LiberaOUpgrade = 1;
	public const double LiberaABlackStar = 2, LiberaOSuper = 3;

	/// <summary>
	/// A RECARGA ENTRE DUAS LIBERACOES DO MESMO CORPO: uma hora de relogio real -- o `nextUnlockUse` do DU (`Skills.dm:2280`); o dono:
	/// *"repetiveis, 1h de recarga ... potential unlocked pode a cada 1 hora"*. Vale pro Guru, pra Agua e pro Unlock de jogador; o ritual do
	/// Kaioshin e uma vez por personagem, e o desejo e o dragao (nenhum dos dois a pede nem a marca).
	/// </summary>
	public const long RecargaDaLiberacaoMs = 3_600_000;

	/// <summary>O que a Agua POE no banco depois de solta-lo: 10% do BP base, minguando a cada gole -- `(base_bp * 0.1) / (sacredWaterUses + 1)`
	/// (`Skills.dm:2772`).</summary>
	public const double AguaPoeNoBanco = 0.1;

	/// <summary>
	/// O SORTEIO DOS 20 A 40%: um gerador SO DO BANCO, pra o guardar nao gastar numeros do gerador que a bancada semeia pro ganho (as
	/// medidas de BP continuam as mesmas, com ou sem o banco). A bancada o troca por um semeado quando precisa.
	/// </summary>
	public static Random SorteioDoBanco = new();


	/// <summary>
	/// O TOPO DA CURVA DA ACLIMATACAO (`StatCurves.GravFelt`: a razao maestria/chao para aqui, e e aqui que o bonus chega a +25%) -- 500x,
	/// o mesmo teto da maquina de gravidade (`Interacoes.TetoDeGravidade`). Ate o pedido 146 era tambem o teto da MAESTRIA; hoje esse e o
	/// <see cref="MaestriaMaximaDaGravidade"/>.
	/// </summary>
	public static double GravityCap = 500;

	/// <summary>
	/// (2026-10-28, o pedido 146) O TETO DA MAESTRIA DE GRAVIDADE: 300x. O dono: *"Faça o limite de maestria q alguem pode ter na gravidade ser
	/// 300x, mas mantenha o cap de gravidade em si em 500x, assim sempre q for usar 500x o cara vai sofrer dano"*. O treino (`Fighter.GravGain`
	/// e `Fighter.AttackGain`) nao passa daqui; a maquina continua ate 500x, e a 500x a razao fica em 500/300 -- esmaga sempre (a conta do
	/// DM, ~0,2 por segundo, abaixo dos degraus do pedido 143). O nativo de um mundo mais pesado (`Birth.AclimatarAoBerco`) nao e treino.
	/// </summary>
	public const double MaestriaMaximaDaGravidade = 300;

	/// <summary>
	/// (2026-10-28, o pedido 143) A MAESTRIA DE GRAVIDADE 3x MAIS LENTA: *"triplique o tempo da maestria"*. Divide o que cada passe de
	/// ficha (`Fighter.GravGain`) e cada golpe (`Fighter.AttackGain`) somam na maestria. (2026-12-07, o pedido 311) Abaixo de
	/// <see cref="MaestriaRapidaAte"/> esse passo dividido ainda vale <see cref="PressaDaMaestria"/> vezes; de 10x pra cima e so ele.
	/// </summary>
	public const double LentidaoDaMaestria = 3;

	/// <summary>
	/// (2026-12-07, o pedido 311) ATE ONDE A MAESTRIA DE GRAVIDADE SOBE DEPRESSA: 10x. O dono: *"Faca com q ganho de maestria de gravidade
	/// seja bem mais rapido quando for masterizar ate gravidade 10x, acima de 10x fica a velocidade lenta atual"*. Com a maestria ABAIXO
	/// disto (estrito: quem tem 10,0 ja anda no lento), o passo do `Fighter.GravGain` e o do `Fighter.AttackGain` valem
	/// <see cref="PressaDaMaestria"/> vezes o de hoje, e o pedaco que passaria de 10,0 volta ao lento. Vale pelo NIVEL da maestria, em
	/// qualquer gravidade. Ver `Fighter.MaestriaDepoisDoPasso`.
	/// </summary>
	public const double MaestriaRapidaAte = 10;

	/// <summary>
	/// (2026-12-07, o pedido 311) QUANTAS VEZES MAIS DEPRESSA a maestria de gravidade sobe abaixo de <see cref="MaestriaRapidaAte"/>: 10 --
	/// o *"bem mais rapido"* do dono; o numero e meu (a confirmar). A conta: o Humano parado num chao de 10x ia de 1x a 10x em 24.281 passes
	/// de 0,00037 (5 por segundo), ~81 min; agora em ~8,1 min. Com 3 seriam ~27 min, com 5 ~16 min (o ritmo do DM original, ~17,6), com 20 ~4.
	/// </summary>
	public const double PressaDaMaestria = 10;

	/// <summary>
	/// (2026-12-07, o pedido 311) A GRAVIDADE DO NOVATO: num chao de ATE isto (o total, planeta mais maquina: 10x de planeta sim, a maquina
	/// em 10 na Terra -- 11x -- nao), o corpo de JOGADOR esmagado pela gravidade tem o alivio de <see cref="DanoMaximoDoNovato"/>. O dono:
	/// *"caso o jogador n tenha 10x masterizada ele n sofra tanto dano ao entrar nela, pq a galera ta levando HORAS pra masterizar 10x pq
	/// ficam morrendo"*. Ver `Esmagamento.AliviaONovato`.
	/// </summary>
	public const double GravidadeDoNovato = 10;

	/// <summary>
	/// (2026-12-07, o pedido 311) O DANO MAXIMO DO NOVATO, por segundo e por membro, da parte da GRAVIDADE: `min(o de hoje, isto * (1 -
	/// maestria/gravidade))`, sem o nocaute na hora. Num chao de 10x: dominando 1x, 0,225/s (eram 20); 2x, 0,2 (17); 3x, 0,175 (17); 5x,
	/// 0,125 (0,5); 9x, a conta do DM (0,011). Com a <see cref="PressaDaMaestria"/> de 10, o Humano parado em 10x desde 1x domina 10x em
	/// ~8,1 min com ~47 de vida no nucleo, sem desmaiar (o maior numero que ainda nao o derruba e ~0,39). O numero e meu (a confirmar).
	/// </summary>
	public const double DanoMaximoDoNovato = 0.25;

	/// <summary>
	/// (2026-10-28, o pedido 143) A PODA DE UMA VEZ: quem tinha mais que isto de maestria (subida no ritmo de antes) volta pra isto no
	/// proximo login, uma vez so -- ver `Fighter.PodarAMaestria`. Depois a maestria volta a subir, no ritmo novo.
	/// </summary>
	public const double MaestriaDaPoda = 50;

	/// <summary>
	/// O BONUS MAXIMO DA ACLIMATACAO, em fracao do BP base: +25% (dono, 2026-10-23: *"o buff de bp do aclimado deveria ser no maximo 25%
	/// quando vc tem 500x gravidade masterizada e nao 100% , ta mt op"*). E o PODER de quem domina mais gravidade do que o chao puxa (o
	/// `gravFelt` do DM, `base.dm:89-99`, que soma na base). A curva continua a do DM -- `ln(maestria/gravidade)^2` --, com o divisor
	/// tirado DESTE numero (a razao no teto da maestria, <see cref="GravityCap"/>, rende exatamente ele) e a razao TRAVADA nesse teto:
	/// o planeta mais a maquina chegam a ~501x, e a maestria pela luta (`Fighter.AttackGain`) nao tem teto. Com 0,25: 10x +3,4%, 100x
	/// +13,7%, 500x +25% (no DM, divisor 40: +5,3%, +53%, +96,6%). DIVERGENCIA DECLARADA. Ver `StatCurves.GravFelt`.
	/// </summary>
	public static double AclimatacaoMaxima = 0.25;

	/// <summary>Teto do multiplicador de ganho que o PESO da (razao 1 = 2x, 2 = 4x, 4 = 8x).</summary>
	public static double WeightGainMax = 8;

	/// <summary>
	/// PESO DEMAIS PRA TREINAR: com a razao do peso (`Fighter.weight_ratio` -- o peso vestido vezes a gravidade, contra o limite do corpo)
	/// ACIMA disto, o treino nao rende nada. O dono (2026-10-23): *"usar pesos acima de 8x seu limite corporal, vc nem conseguiria treinar
	/// assim n valendo a pena a usar pesos mt mt mt altos"*. Ate aqui o ganho travava em <see cref="WeightGainMax"/> a partir da razao 4, e
	/// 8x, 20x ou 100x o limite rendiam o mesmo que 4x. NAO EXISTE NO DM. So o GANHO zera (o T, a luta, a meditacao e o ki, e o servidor
	/// recusa ou derruba o treino e a meditacao com o aviso); o resto do peso continua como era: o esmagamento, o vigor que o treino cobra e
	/// o poder dividido pelo `weight`. Ver `Fighter.PesoDemaisPraTreinar`.
	/// </summary>
	public static double RazaoQueImpedeOTreino = 8;

	/// <summary>
	/// DEFEITO INJETADO (bancada `--gravmetateste`): o peso acima de 8x o limite do corpo volta a render -- o jogo de antes de 2026-10-23, em
	/// que a razao 20 treinava como a 4 (8x). Lido por `Fighter.PesoDemaisPraTreinar`. Falso em jogo, sempre.
	/// </summary>
	public static bool PesoDemaisTreinaDeTeste;

	/// <summary>
	/// (2026-10-27) GRAVIDADE DEMAIS PRA TREINAR: com a gravidade que o corpo sente (`Esmagamento.Gravidade`) ACIMA disto vezes a maestria
	/// (`Fighter.GravMastered`), o treino nao rende nada -- a regra do peso (<see cref="RazaoQueImpedeOTreino"/>) pedida pra gravidade. O dono:
	/// *"faça com q a gravidade assim como o peso, se ela for mt acima da sua maestria (4x) vc n consegue nem treinar nela"*. E a mesma razao
	/// em que o corpo fica preso no chao (`Esmagamento.RazaoQuePrende`). NAO EXISTE NO DM. Ver `Fighter.GravidadeDemaisPraTreinar`.
	/// </summary>
	public static double RazaoDaGravidadeQueImpedeOTreino = 4;

	/// <summary>
	/// `WEIGHT_ITEM_CAP_MULT = 2`: quanto peso o corpo aceita VESTIR, em multiplos do proprio limite
	/// (`weight_cap_hw`). E o teto que o Upgrade da roupa de peso destrava no DM (`Tier 1.dm:145`).
	///
	/// Ele existe pra o "100%" do verbo de peso significar alguma coisa: com 2, vestir o maximo na
	/// gravidade da Terra da razao 2 -- ganho de treino 4x e ja esmagando. Metade disso e a razao 1,
	/// que e o limite confortavel do corpo (ganho 2x, sem dano).
	///
	/// A ESCALA E O PONTO. `Weighted` esta na mesma unidade do `weight_cap_hw` (que vale
	/// `expressedBP x Ephysoff x 20`), e nao numa fracao de 0 a 1 -- guardar a fracao ali fazia a
	/// razao dar zero e o sistema de peso inteiro nao existir. Ver `GameServer.AjustarPeso`.
	/// </summary>
	public static double WeightItemCapMult = 2;

	// --- lutar com alguem mais forte ------------------------------------------
	/// <summary>Teto do bonus por encarar um oponente mais forte.</summary>
	public static double FightGainCap = 2;
	/// <summary>
	/// (2026-12-07, o pedido 309) A BARRA QUE AINDA CONTA COMO O PODER INTEIRO pro bonus de encarar alguem mais forte (`PoderEmUso.ComOPoderInteiro`,
	/// lido pelo `Fighter.FightGainMult`). O dono: *"2x bonus seria somente quando o inimigo e mais forte q o seu 100% e vc esta em 100%"* -- e,
	/// depois: *"Deixa ate 90% contar so por precaucao"*. Abaixo dela o bonus e 1; relaxado ou com tecnica de sumir tambem (nao sao barra). Na
	/// faixa que conta, o inimigo e comparado com o 100% de quem ganha (`PoderEmUso.SemABarra`), e nao com o que a barra deixa passar.
	/// (2026-12-07, o pedido 310) Tambem e o piso do surto da Heran Power (`GameServer.ZenkaiEmCombateG11`, pelo mesmo predicado) -- o
	/// dono: *"Sim, igual ao bonus"*.
	/// </summary>
	public static double BarraQueContaComoInteira = 0.9;
	/// <summary>Teto do bonus treinando com o PROPRIO mestre (o geral e 2x).</summary>
	public static double MasterGainCap = 3;

	/// <summary>
	/// O PISO DO BONUS DO MESTRE (dono, 2026-10-13: *"treinar com o seu mestre (do sistema de mestre e aluno) deveria
	/// dar um bonus de ganhos de bp, alunos treinando com alunos tb deveriam ganhar um bonus de ganho mas menor do q
	/// treinar com o mestre"*): contra o proprio mestre o ganho nunca e menor que isto -- enquanto o aluno nao o SUPERAR em
	/// BP base (dono, 2026-10-16: *"se um aluno superar o mestre ele n ganha mais o bonus de bp so ganhando a troca"*; ver
	/// <see cref="AlunoQueSuperouComBonusDeTeste"/>).
	///
	/// DIVERGENCIA DECLARADA. No DM o bonus do mestre so valia com ele pelo menos 1,2x mais forte em BP base
	/// (`MST_GAIN_FLOOR`, `combatgains.dm:98`): abaixo disso treinar com o mestre rendia o mesmo que treinar com um
	/// estranho, e o aluno que alcancava o mestre perdia o bonus calado -- e passaria a render MAIS com um colega do
	/// que com o mestre, o contrario da frase. Com ela o bonus vale SEMPRE, e fica acima do de colega
	/// (<see cref="ColegaDeMestreGain"/>) em qualquer poder. Entre o piso e o teto a escala continua a do original:
	/// linear pela razao dos BPs base.
	/// </summary>
	public static double MasterGainMin = 2;

	/// <summary>
	/// DEFEITO INJETADO (bancadas `--mestreteste` e `--v021teste`): o bonus do mestre volta a depender so do gap -- com
	/// o mestre do mesmo poder, treinar com ele nao rende nada a mais. Lido pelo `Fighter.FightGainMult`. Falso em
	/// jogo, sempre.
	/// </summary>
	public static bool MestreSemPisoDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (bancada `--mestreteste`): o aluno que superou o mestre em BP base volta a ganhar o bonus dele (o piso
	/// de <see cref="MasterGainMin"/>) -- a regra de 2026-10-13, de antes da de 2026-10-16. Lido pelo `Fighter.FightGainMult`.
	/// Falso em jogo, sempre.
	/// </summary>
	public static bool AlunoQueSuperouComBonusDeTeste;

	/// <summary>
	/// O BONUS DE TREINAR COM UM COLEGA -- outro aluno do MESMO mestre (dono, 2026-10-13: *"alunos treinando com
	/// alunos tb deveriam ganhar um bonus de ganho mas menor do q treinar com o mestre"*). Fixo, e metade do teto do
	/// mestre: os dois alunos podem ter o mesmo poder, e um bonus que dependesse do gap (como o do mestre) nao
	/// renderia nada justamente pro par mais comum. NAO EXISTE NO DM -- la o `fight_gain_mult` so conhece o mestre.
	/// </summary>
	public static double ColegaDeMestreGain = 1.5;

	/// <summary>
	/// DEFEITO INJETADO (bancada `--v021teste`): treinar com um colega de mestre volta a nao render nada a mais -- a
	/// v0.2.0. Lido pelo `Fighter.FightGainMult`. Falso em jogo, sempre.
	/// </summary>
	public static bool ColegaSemBonusDeTeste;

	// --- lutar com alguem muito mais fraco, e o inimigo no letal (dono, 2026-12-07, o pedido 308) ---------------
	/// <summary>
	/// O INIMIGO QUE RENDE O GANHO INTEIRO: com o poder expresso dele a partir desta fracao do de quem ganha, o golpe rende 1x. O dono: *"entre
	/// 90% e 100% da sua forcar os ganhos podem se manter em 1x"*. Abaixo, a reta ate <see cref="InimigoNoPiso"/> (`PoderEmUso.FatorDoInimigoFraco`).
	/// </summary>
	public static double InimigoQueRendeInteiro = 0.9;

	/// <summary>
	/// O INIMIGO NO PISO: com o poder expresso dele nesta fracao do de quem ganha, ou abaixo, o golpe rende <see cref="PisoContraInimigoFraco"/>.
	/// Escolha minha, a confirmar: o mesmo 10% do piso (a reta vai de 10% do poder, 10% do ganho, a 90% do poder, o ganho inteiro).
	/// </summary>
	public static double InimigoNoPiso = 0.1;

	/// <summary>
	/// O PISO DO GANHO CONTRA O INIMIGO MUITO MAIS FRACO, em vezes do de sempre. O dono: *"ate chegar em 10% de ganhos sendo o piso de perda de
	/// ganhos quando o inimigo e mt mais fraco"*.
	/// </summary>
	public static double PisoContraInimigoFraco = 0.1;

	/// <summary>
	/// O INIMIGO NO MODO LETAL (`CombatState.Letal`) multiplica o ganho por isto -- o golpe dado, o levado, o ki e as reservas da luta. O dono:
	/// *"caso o inimigo estaja no modo lethal de combate ou seja uma batalha de vida ou morte, os ganhos devem aumentar bastante"*. Escolha minha,
	/// a confirmar: o dobro. So o letal do INIMIGO conta (o de quem ganha, nao). As regras estao em `GameServer.Ganhos.cs`. (2026-12-08, o
	/// pedido 322) E quem ganha MORTO nao leva o dobro: o dono, *"tao abusando disso e virou meio q um meta"*.
	/// </summary>
	public static double GanhoContraInimigoLetal = 2;

	/// <summary>
	/// DEFEITO INJETADO (bancada `--ganhoteste`): o inimigo volta a nao contar -- nem o muito mais fraco nem o letal, o jogo de antes do pedido
	/// 308. Lido pelo `GameServer.FatorDoInimigo`. Falso em jogo, sempre.
	/// </summary>
	public static bool InimigoNaoContaDeTeste;

	// --- de onde o ganho da luta vem (dono, 2026-10-14) -------------------------
	/// <summary>
	/// SOCAR UM OBJETO (parede, arvore, pedra, construcao, nave, bloco) rende isto, em vezes do ganho de socar um NPC:
	/// *"objetos (e oq menos da)"*. O mesmo peso vale pro ki que acaba numa parede ou no chao de um planeta. Socar o AR
	/// e o ki que some no nada nao rendem -- as regras estao em `GameServer.Ganhos.cs`.
	/// </summary>
	public static double GanhoDeObjeto = 0.1;

	/// <summary>
	/// LUTAR COM OUTRO JOGADOR NUMA TROCA DE GOLPES rende isto, em vezes do ganho contra um NPC, POR CIMA do gap e do
	/// mestre (<see cref="Fighter.FightGainMult"/>): *"e o maior ganho do jogo"*. Sem troca -- o outro nao te atacou
	/// nos ultimos <see cref="SegundosDaTroca"/> -- bater nele (ou apanhar dele) nao rende nada.
	/// </summary>
	public static double GanhoDaTrocaPvp = 2;

	/// <summary>A JANELA DA TROCA: o outro jogador te atacou (soco ou ki, acertando, errando ou sendo bloqueado) ha no maximo isto.</summary>
	public static double SegundosDaTroca = 10;

	// --- lutar de verdade rende mais que o spar relaxado (dono, 2026-10-28, o pedido 148) ---------------
	/// <summary>
	/// O GOLPE DA TROCA COM A BARRA NO PISO -- e RELAXADO, que e o piso -- rende esta fracao do golpe com o poder inteiro (no meio, uma reta
	/// pela barra: `PoderEmUso.FatorDaTroca`). O dono: *"o treino em relaxed deveria ser nerfado bastante, pra dar mais bp q o afk no t mas
	/// beeem menos q o pvp full power"*. Escolha minha, a confirmar: um quarto (o spar relaxado de hoje rende umas seis vezes o T parado).
	/// </summary>
	public static double TrocaNoPiso = 0.25;

	/// <summary>
	/// A RESERVA DA LUTA -- o *"bp invisivel"* do dono: cada segundo de troca QUENTE guarda isto, em golpes de NPC (`AttackGain(1)`), com o
	/// poder inteiro e o knockback ligado (a barra o desce em reta; relaxado ou sem knockback, nada), e a troca seguinte o paga. Sem troca na
	/// janela (<see cref="SegundosDaTroca"/>) o que sobrou se perde. Escolha minha, a confirmar -- ver `GameServer.Ganhos.cs`.
	/// </summary>
	public static double ReservaPorSegundo = 3.5;

	/// <summary>
	/// A LUTA ESTA QUENTE enquanto houve golpe entre jogadores (dado ou levado, soco ou ki, acertando ou nao) ha no maximo isto: so ai a
	/// reserva enche. Sem esta trava, dois jogadores trocando um soco a cada 9 s encheriam a reserva quase inteira.
	/// </summary>
	public static double SegundosDeLutaQuente = 3;

	// --- a reserva da luta tambem contra NPC, mais devagar (dono, 2026-12-06, o pedido 296) -------------
	/// <summary>
	/// A RESERVA DA LUTA NO PvE enche a esta fracao da do PvP (<see cref="ReservaPorSegundo"/>). O dono: *"e faça o pve tb ter aquilo do pvp q
	/// um bp invisivel vai acumulando e libera no soco, so q ele sobe mais devagar etc ja q pve é pra dar menos poder q o pvp"*. Escolha minha,
	/// a confirmar: a METADE -- a mesma proporcao do golpe (o da troca entre jogadores vale <see cref="GanhoDaTrocaPvp"/> de NPC). Com o poder
	/// inteiro e o knockback ligado sao 1,75 golpe de NPC por segundo de luta quente. As regras estao em `GameServer.Ganhos.cs`.
	/// </summary>
	public static double ReservaNoPve = 0.5;

	/// <summary>
	/// DEFEITO INJETADO (bancada `--ganhoteste`): a luta contra NPC volta a nao guardar reserva nenhuma -- o jogo de antes do pedido 296.
	/// Lido pelo `GameServer.CuidarDaReservaDoPve`. Falso em jogo, sempre.
	/// </summary>
	public static bool PveSemReservaDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (bancada `--ganhoteste`): a reserva do PvE enche no ritmo da do PvP, sem a fracao. Lido pelo
	/// `GameServer.CuidarDaReservaDoPve`. Falso em jogo, sempre.
	/// </summary>
	public static bool ReservaDoPveNoRitmoDoPvpDeTeste;

	/// <summary>DEFEITO INJETADO (bancada `--ganhoteste`): socar o ar volta a render como um soco, a regra de antes. Falso em jogo, sempre.</summary>
	public static bool SocoNoArRendeDeTeste;

	/// <summary>DEFEITO INJETADO (bancada `--ganhoteste`): o ki volta a render no disparo, acerte ou nao. Falso em jogo, sempre.</summary>
	public static bool KiRendeNoDisparoDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (bancada `--ganhoteste`): jogador contra jogador volta a render como contra NPC, com troca ou
	/// sem, e sem o bonus dela. Falso em jogo, sempre.
	/// </summary>
	public static bool PvpSemTrocaDeTeste;

	// --- o aquecimento do self train (2026-12-10, o pedido 364) ---------------------------------------------
	// O dono: *"self train acumula uma barra de aquecimento invisivel pros jogadores, ao qual ao encher ela, o jogo avisa com uma cor amarela
	// no chat q ele esta aquecido, e apos iniciar um combate ele durante 5min vai ter 25% de ganhos a mais, tanto pve como pvp"*. Quem le e o
	// `AquecimentoDoTreino` (Fighter.Training.cs); a bancada e a familia 15 da `--ganhoteste`.

	/// <summary>(2026-12-10, o pedido 364) Quantos segundos de T pago enchem a barra do aquecimento: 5 minutos (o passe de 5 Hz soma 0,2 s).</summary>
	public static double SegundosPraAquecer = 300;

	/// <summary>(2026-12-10, o pedido 364) Quanto dura o aquecido depois que a primeira troca o arma: 5 minutos de relogio.</summary>
	public static double SegundosAquecido = 300;

	/// <summary>(2026-12-10, o pedido 364) O ganho do aquecido: 25% a mais na luta (o golpe, o levado e as reservas), no PvE e no PvP.</summary>
	public static double GanhoAquecido = 1.25;

	// --- zonas especiais -------------------------------------------------------
	/// <summary>Sala do Tempo: 1 dia la = 1 ano de treino (28 dias x 10 meses).</summary>
	public const double TimeChamberMult = 28 * 10;
	/// <summary>
	/// Dimensao Mental: ganho a 1/4 do de fora -- o `MIND_GAIN_MULT` (`MindMeditate.dm:18`).
	///
	/// ESTA CONSTANTE FICOU ORFA DESDE QUE FOI ESCRITA, e o pedido do dono a nomeia em voz alta
	/// (*"o GANHO DE BP E REDUZIDO"*). Quem a le hoje e o <see cref="World.RitmoDaZona.Aplicar"/>,
	/// pelo MESMO campo (<see cref="Fighter.zoneGainMult"/>) e no MESMO funil que a Sala do Tempo
	/// usa pro 280 -- e nao por um caminho proprio, que seria a segunda maneira de a zona mexer no
	/// treino.
	/// </summary>
	public const double MindDimensionMult = 0.25;

	/// <summary>
	/// O MAIOR BP base do servidor. Entra nas escalas de ganho (alvo de Ki, sombra de
	/// treino, blast). O servidor mantem atualizado.
	/// </summary>
	public static double TopBP = 1;

	// --- Zenkai ----------------------------------------------------------------
	/// <summary>
	/// (2026-10-26) O BANCO DO ZENKAI, como no DU (`Train New 2021.dm:92`, o `unusedZenkai`): cada ganho de atividade de quem tem sangue
	/// Saiyajin guarda de 5 a 15% de si, sem bonus (o dono: *"ja q so saiyajin e quem tem sangue saiyajin tem zenkai, n precisa multiplicar
	/// por 1,5x, apenas 1x ta bom"*). Ver `Fighter.GanhoDeAtividade`.
	/// </summary>
	public const double ZenkaiDoGanhoMin = 0.05, ZenkaiDoGanhoMax = 0.15;

	/// <summary>
	/// (2026-10-26) QUANTO DO BANCO DO ZENKAI UM NOCAUTE SOLTA: de 20 a 80% (o `rand(0.2,0.8)` do `Zenkai()` do DU, `Train New 2021.dm:211`),
	/// em todo nocaute, sem recarga -- e o que sai fica PRA SEMPRE no BP base (o dono, que viu o `activeZenkai` do DU ser comido pelo treino
	/// seguinte: *"oq sair do banco fica pra sempre"*). Ver `Fighter.SoltarOZenkai`.
	/// </summary>
	public const double ZenkaiSoltaMin = 0.2, ZenkaiSoltaMax = 0.8;

	/// <summary>
	/// (2026-10-26) A MORTE SOLTA EM DOBRO (o `Zenkai(2)` do DU, `death.dm:604`) -- e a maioria do corpo em estado critico tambem, sem
	/// precisar morrer (o dono: *"se a maioria do corpo do saiyajin estiver em estado crtico, ele ganha o boost igual da morte (2x)"*).
	/// </summary>
	public const double ZenkaiDobrado = 2;
	/// <summary>
	/// (2026-10-24) A RECARGA DA FUSAO NAMEKUSEIJIN E PROPORCIONAL AO MULTIPLICADOR: 2,5 h de relogio real por "x" do BP base de depois
	/// sobre o de antes (o passo 6 do `GameServer.AbsorverNamekuseijin`; o dono: *"o mesmo pra fusao namek"*). Nasceu pro Zenkai, que
	/// desde 2026-10-26 e um banco sem recarga (o DU) -- ela ficou so com a fusao. Ver <see cref="RecargaProporcionalMs"/>.
	/// </summary>
	public static long RecargaMsPorMultiplicador = 9_000_000;

	/// <summary>
	/// A RECARGA DE QUEM FOI DE <paramref name="antes"/> PRA <paramref name="depois"/> DE BP: 2,5 h por "x" (`depois / antes`), e nunca
	/// menos que a do "1x". Ver <see cref="RecargaMsPorMultiplicador"/>.
	/// </summary>
	public static long RecargaProporcionalMs(double antes, double depois) =>
		(long)(RecargaMsPorMultiplicador * Math.Max(depois / Math.Max(antes, 1e-9), 1));

	/// <summary>A hora fixa de antes de 2026-10-24 -- so o <see cref="RecargaFixaDeTeste"/> a usa.</summary>
	public const long RecargaFixaMs = 3_600_000;

	/// <summary>
	/// DEFEITO INJETADO (`--fusaoduplateste`): a absorcao Namekuseijin volta a deixar a hora fixa de antes, de qualquer tamanho. Lido
	/// pelo `GameServer.AbsorverNamekuseijin`. Falso em jogo, sempre.
	/// </summary>
	public static bool RecargaFixaDeTeste;

	/// <summary>
	/// APOSENTADORIA do Zenkai: teto = `ssj3at` x isto, pra quem nunca rolou o requisito
	/// pessoal. 0,25 e o ponto medio da formula que sorteia esse requisito.
	/// </summary>
	public static double ZenkaiCapSSJ3Mid = 0.25;
}
