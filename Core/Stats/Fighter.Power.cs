namespace Jandirus.Core.Stats;

/// <summary>
/// A CONTA DE PODER -- o `powerlevel()` do BYOND (Modules/Stats/BP/base.dm).
///
/// Transforma o BP REAL (o que o treino sobe, guardado no save) no BP EXPRESSO (o que um
/// scouter le, o que o dano usa, o que decide quem e mais forte). Entre um e outro passam
/// tres FAMILIAS de fator, e a familia de cada um importa mais do que o valor:
///
///  1) MULTIPLICAM        formas (SSJ, Oozaru, Blue), Ascensao, raiva, Controle de Poder,
///                        e o `nnetBuff` -- que ja e o pacote fechado de estado + debuffs.
///
///  2) SOMAM NA BASE      fusao, Mistico, Majin, gravidade, auras, Kaio-ken, paranormal.
///                        Entram como `BP*m - BP`, entao NAO se multiplicam entre si. Um
///                        valor abaixo de 1 aqui e PENALIDADE, mesmo parecendo buff.
///
///  3) APLICAM NO FIM     vazamento do Frost mutante e o corte de nocaute. (A larva bio saiu daqui
///                        em 2026-10-17: ela e RELAXADA -- 5 --, e o relaxado trava no topo, como o
///                        poder escondido. O debuff do revive por Zeni -- 25% por uma hora -- saiu em
///                        2026-10-23: so o defeito injetado da regra de antes o aplica.)
///
/// Trocar um fator de familia nao quebra compilacao e nao aparece em teste raso -- aparece
/// meses depois como numero esquisito em forma + Kaio-ken + God Ki ao mesmo tempo.
/// </summary>
public sealed partial class Fighter
{
	/// <summary>
	/// `additiveBoost` -- converte um multiplicador em SOMA sobre o BP base. E o que impede
	/// os buffs da familia 2 de se multiplicarem uns pelos outros (que era impossivel de
	/// balancear: tres buffs de 2x viravam 8x em vez de 4x).
	/// </summary>
	public double AdditiveBoost(double mult) => BP * mult - BP;

	// ============================ (2026-10-24) PERDER PODER SO ABAIXO DA METADE ============================
	// O dono: *"faça tb q perder poder seria so se o ki estiver abaixo de 50% ai começa a perder bp com o ki baixo e tb so começa a perder
	// bp quando membros começam a ficar abaixo de 50% entao tipo se o torço ta abaixo de 50% de hp vc começa a perder bp, mas se seu braço
	// estiver full e tomar dano e continuar acima de 50% vc n perde bp, somente se o membro ficar abaixo de 50%"*. No DM cada ponto de Ki e
	// cada ponto da vida (a media dos membros, aqui) custavam poder ja a partir do cheio (`base.dm:75-76`); agora as duas razoes so descem
	// abaixo da METADE -- o Ki do tanque, e a vida de CADA membro (`DebuffsDeMembro.VidaQuePesaNoPoder`). Os pisos ficaram os de sempre
	// (0,6 nos dois), e o Ki acima do cheio continua o bonus linear. Entram no poder expresso e nos atributos (`Statify`), como antes.
	// ===================================================================================================

	/// <summary>Daqui pra cima (a razao do tanque) o Ki nao tira poder. Ver <see cref="RazaoDoKiNoPoder"/>.</summary>
	public const double LimiarDoKiNoPoder = 0.5;

	/// <summary>O piso da razao do Ki -- o `max(..., 0.6)` do DM (`base.dm:75`), alcancado agora so com o tanque vazio.</summary>
	public const double PisoDoKiNoPoder = 0.6;

	/// <summary>
	/// A RAZAO DO KI NA CONTA DE PODER (o `kiratio`): da METADE do tanque ate o cheio ela e 1; abaixo da metade desce em linha reta ate o
	/// piso (0,6) no tanque vazio; ACIMA do cheio e a propria razao -- 200% = 2x, linear, como sempre.
	/// </summary>
	public static double RazaoDoKiNoPoder(double ki, double maxKi)
	{
		double r = ki / Math.Max(maxKi, 1e-9);
		if (r >= 1) return r;
		if (r >= LimiarDoKiNoPoder) return 1;
		return PisoDoKiNoPoder + (1 - PisoDoKiNoPoder) * Math.Max(r, 0) / LimiarDoKiNoPoder;
	}

	/// <summary>
	/// DEFEITO INJETADO (`--membrosteste`, e as reguas do Ki da `--g12teste` e da `--formasteste`): a perda de poder de antes de 2026-10-24
	/// -- o Ki tirando poder desde o cheio (`max(Ki/MaxKi, 0.6)`) e a vida pela MEDIA dos membros (`max(HP/100, 0.6)`). Falso em jogo, sempre.
	/// </summary>
	public static bool PerdaDePoderComoAntesDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (`--diagbioabsorve`): a media do absorvido de antes do pedido 203 -- `(tempBP + AbsorbBP) / 2` sempre, que derrubava
	/// o corpo cujo poder passou do que ele absorveu (o Bio-Androide da VPS preso em 0,55x). Falso em jogo, sempre.
	/// </summary>
	public static bool MediaDoAbsorvidoComoAntesDeTeste;

	// (2026-12-16, o pedido 412) So a expressao durante a luta muda. O BP base e o teto nunca viram premio da liga.
	[System.Text.Json.Serialization.JsonIgnore]
	public double PoderDaLiga412;

	public void PowerLevel(double gravBalance = 1, long agoraMs = 0)
	{
		if (BP == 0) return;

		// --- estado do corpo: pisos generosos pra ferimento nao virar espiral ----------
		// (2026-10-24) so abaixo da METADE -- do tanque e de cada membro. Ver o bloco acima.
		// (2026-12-10, o pedido 378) O KI DA RESERVA DO DEMONIC SAIYAN ENTRA AQUI COMO O DA TECLA C: 300% = 3x, linear. O dono, perguntado se o
		// Ki acima de 100% do Demonic "aumenta o poder ou e so combustivel": "Aumenta o poder". A razao e contra o `MaxKi`, e nao contra a
		// reserva (`racialReservaDeKi`): a reserva muda so o preco do excesso (`CargaDeKi.Reserva`), e nao a conta do poder.
		kiratio = PerdaDePoderComoAntesDeTeste ? Math.Max(Ki / Math.Max(MaxKi, 1e-9), 0.6) : RazaoDoKiNoPoder(Ki, MaxKi);
		double vidaQueConta = PerdaDePoderComoAntesDeTeste ? HP
							: vidaQuePesa >= 0 ? vidaQuePesa
							: 100 * (1 - Jandirus.Core.Combat.DebuffsDeMembro.PesoDoMembroNoPoder(HP));
		hpratio = Math.Max(vidaQueConta / 100, 0.6);
		staminaratio = Math.Max(staminadeBuff / 100, 0.3);

		buffBuff = expandBuff * giantFormbuff * ArtifactsBuff * eyeBuff;
		formBuff = ssjBuff * transBuff * formsBuff * gateBuff * HellstarBuff * Math.Max(ue_ego_mult, 1);
		// ==================== O CORTE POR COPIA VIVA SAIU DE DENTRO DO `max(...,1)` ====================
		// DIVERGENCIA DECLARADA DO DM (`Modules/Stats/BP/base.dm:84`) -- nao e correcao de port. La esta
		// escrito `1/max((weight*BPrestriction*splitformdeBuff),1)`, com o fator da copia DENTRO da
		// guarda, e este port copiou aquilo letra por letra ate 2026-09-02. O defeito e do original.
		//
		// O ERRO E DE FAMILIA (ver o cabecalho desta classe). O `splitformdeBuff` nasce em
		// `min((1+splitformMastery)/(1+splitformCount),1)`: por CONSTRUCAO ele e <= 1. E a guarda
		// `max(...,1)` existe pros OUTROS dois fatores, que sao divisores e entram acima de 1 -- peso e
		// `max(min(weight_ratio*2, WEIGHT_GAIN_MAX),1)` e restricao e `= weight`, 1, ou os 100 da larva
		// bio (`Stats.dm:373-388`, `DNALabs.dm:494`). A guarda so impede que um divisor abaixo de 1 vire
		// buff. Um fator <= 1 metido nesse mesmo produto nao tem como sobreviver a ela:
		//   - corpo sem peso vestido (`weight = 1`, `BPrestriction = 1`), que e o caso comum: o produto
		//     da <= 1, a guarda devolve 1, o `deBuff` sai 1 -- a copia viva NAO cobra nada;
		//   - corpo com peso (`weight*BPrestriction > 1`): ele DIVIDE o divisor, isto e, ALIVIA a
		//     penalidade do chumbo. Dividir o corpo deixava o jogador com MAIS poder expresso.
		// Em nenhum ramo ele cortou coisa alguma, e a guarda nunca teve outro efeito real alem de
		// mata-lo: os dois operandos que ela protege ja nascem >= 1 sozinhos.
		//
		// AQUI ELE VIRA O QUE O PROPRIO DM DIZ QUE ELE E. O comentario da declaracao (`base.dm:23`) le
		// "debuffs player depending on splitform count", e `splitformCount`/`splitformMastery` nao tem
		// NENHUM outro consumidor no jogo inteiro -- os dois existem so pra alimentar este corte.
		// Multiplicando o `deBuff` por fora da guarda ele finalmente cobra: uma copia sem maestria custa
		// metade do poder expresso ((1+0)/(1+1) = 0,5) e cada 0,2 de maestria (uma subida do
		// `Splitformskill`) devolve um pedaco, ate a maestria 1 anular o custo de uma copia.
		//
		// SEM COPIA NADA MUDA -- e e isso que torna a divergencia segura. Com `splitformCount = 0` o
		// fator vale exatamente 1 e a linha devolve `1/max(weight*BPrestriction,1)`, o mesmo numero do
		// DM pra todo corpo que nao dividiu (a esmagadora maioria deles).
		//
		// E FICA NO `deBuff`, NAO NUMA FAMILIA NOVA, porque e fator de CONDICAO: "estou espalhado em
		// duas carcacas" e da mesma natureza que peso e ferimento, e e assim que a `Inteireza` e o
		// `peakexBP` precisam enxerga-lo. Na familia 1 (multiplicando `tempBP`) ele sumiria da % de
		// poder efetivo; na familia 3 (no fim) passaria por cima do teto duro da larva bio.
		// ==============================================================================================
		deBuff = splitformdeBuff / Math.Max(weight * BPrestriction, 1);

		// Ki acima de 100% e LINEAR: 200% = 2x, 300% = 3x. A versao antiga inflava a faixa
		// 100-200% (150% virava 1,66x) antes de virar linear.
		statusBuff = kiratio * hpratio * staminaratio;

		fusionBuff = Math.Max(FuseDanceMod * FPotaraMod, 1);

		// raiva com TETO de 2x (3x pra Legendary com a skill). Sem teto ela empilhava com o
		// Ki carregado e virava ~4x -- era a raiva, nao o Ki, no "10x" que o jogador via.
		angerBuff = Math.Min(Anger / 100, 2 + legendaryAngerBonus / 100);

		expressedAdd = HVBPExpAdd + MagAdd + TMagAdd;

		gravFelt = StatCurves.GravFelt(GravMastered, Planetgrav + gravmult, gravBalance);
		// (2026-11-27, o pedido 261) QUEM TEM A MARCA `SemBonusDeAclimatacao` (o chefe de saga) NAO GANHA PODER DA MAESTRIA: sai o bonus,
		// que e o que passa de 1; a penalidade de um chao mais pesado do que a maestria fica como a de todo corpo. O `gravFelt` segue cru.
		gravBuff = SemBonusDeAclimatacao ? Math.Min(gravFelt, 1) : gravFelt;

		// A IDADE ENTRA AQUI, e ate hoje nao entrava em lugar nenhum. A crianca bate com ate 3/4 do
		// que o BP diria (o velho, desde o pedido 281, ate x0,10); o adulto no auge nao sente nada. Ver `Envelhecimento`.
		//
		// O SSJ4 E OS IMORTAIS PASSAM DIREITO no original (`Stats.dm:230` testa `ssj<4`, vampiro e
		// `biologicallyimmortal`). Aqui a excecao que ja da pra fazer honestamente e a da RACA que
		// nao envelhece -- e a propria funcao trata dela. As outras ficam pra quando o port tiver
		// vampirismo e imortalidade de verdade, e nao fingidas com um `if`.
		//
		// (2026-12-02, o pedido 281) O MORTO sem os debuffs da velhice: a idade dele conta no maximo como o auge. (2026-12-03, o pedido
		// 282) A curva da crianca vezes a velhice (1 ate o auge, reta ate x0,90 no lifespan, dali 5% a menos por ano, piso x0,10). Ver
		// `Envelhecimento.PoderDaIdade`.
		AgeDiv = Races.Envelhecimento.PoderDaIdade(Race, Idade, dead);

		// O PACOTE FECHADO: estado, idade, buffs de corpo e os divisores. Vale como UM fator
		// -- abrir os membros dele numa UI e contar duas vezes.
		netBuff = deBuff * statusBuff * AgeDiv * buffBuff * Math.Max(bp_remove, 0.01);
		nnetBuff = StatCurves.NetCap(netBuff);

		// --- base: BP real mais as somas de zeni cru ----------------------------------
		double tempBP = BP + BPadd + FuseBuff + HVBPAdd + CooldownAmount + majin_absorb_bp;
		// (2026-10-31, o pedido 203) A MEDIA DO ABSORVIDO SO PODE AJUDAR. O DM tira a media `(tempBP + AbsorbBP) / 2` de quem absorve
		// (`base.dm:110-111`, o "absorb to compensate"), e ela DERRUBAVA o corpo cujo poder passou do total que ele ja absorveu: o
		// Bio-Androide da VPS, depois do desejo de poder (o banco do potencial solto no BP), ficou preso em 0,55x -- o absorvido em 10% do
		// BP --, e quanto mais treinasse, mais perto de 0,5x ia, pra sempre (a media nao desliga). Ela continua puxando pra CIMA quem
		// absorveu mais do que tem; pra baixo, nunca.
		if (AbsorbDeterminesBP && AbsorbBP != 0)
			tempBP = MediaDoAbsorvidoComoAntesDeTeste ? (tempBP + AbsorbBP) / 2 : Math.Max(tempBP, (tempBP + AbsorbBP) / 2);
		else tempBP += AbsorbBP;

		// A GRAVIDADE SAI DAQUI COMO DIVISOR DE CONDICAO. Ver o bloco que a calcula la embaixo --
		// nasce em 1 porque o ramo do poder escondido nao passa pelas somas da familia 2.
		gravDiv = 1;

		if (PoderEmUso.Escondido(this) && expressedBP >= 5)
		{
			// poder escondido -- por uma tecnica de sumir (`isconcealed`, `base.dm:114-115`) ou por RELAXAR (regra
			// do dono de 2026-10-12, que da ao relaxar a trava que no DM e so do `Conceal_Power`): trava em 5 e
			// ATROPELA tudo acima. Uma UI que liste os fatores sem avisar disso vai se contradizer com o total.
			expressedBP = 5;
		}
		else
		{
			// familia 2 -- somam na base
			tempBP += AdditiveBoost(fusionBuff);
			tempBP += AdditiveBoost(MysticPcnt);
			// (O UNBOUND EGO NAO ESTA NESTA FAMILIA: ele e fator do `formBuff`, la em cima -- `base.dm:82`,
			// `... * HellstarBuff * max(ue_ego_mult,1)`. Ate 2026-10-11 ele entrava DUAS vezes, la e aqui como soma
			// na base: um Unbound Ego de 1,2 rendia 1,2 x (1 + 0,2) em vez de 1,2.)
			tempBP += AdditiveBoost(MajinPcnt);
			tempBP += AdditiveBoost(gravBuff);
			tempBP += AdditiveBoost(aurasBuff);
			tempBP += AdditiveBoost(KaioPcnt);
			tempBP += AdditiveBoost(ParanormalBPMult);

			// ============================ A GRAVIDADE VIRA DIVISOR DE CONDICAO ============================
			// O `peakexBP` la embaixo divide o poder pelos fatores de CONDICAO pra responder "quanto do
			// meu pico eu estou expressando". So que ele so sabia dividir por fator MULTIPLICATIVO, e a
			// gravidade e familia 2 -- soma na base. Resultado medido: com gravidade 100 o poder cai pra
			// 46% e a conta continuava dizendo "100% inteiro".
			//
			// O dono citou gravidade junto de peso e Ki ao definir a %, e ele esta certo. Aqui ela vira
			// uma RAZAO entre a base real e a base que este mesmo corpo teria sem o peso do planeta --
			// exata, porque tudo que vem depois (familia 1, `nnetBuff`, raiva, `powerMod`) e
			// multiplicativo e se cancela na divisao.
			//
			// SO QUANDO ELA PESA (`gravBuff < 1`). Gravidade dominada e bonus de verdade e entra dos DOIS
			// lados, deixando a razao onde estava: quem treinou pra aguentar 100g nao esta "machucado".
			double baseSemGrav = tempBP - AdditiveBoost(gravBuff) + AdditiveBoost(Math.Max(gravBuff, 1));
			gravDiv = baseSemGrav > 0 ? Math.Min(tempBP / baseSemGrav, 1) : 1;

			// familia 1 -- multiplicam
			// (v0.4.0) O FATOR RACIAL entra na familia 1, junto da forma: Seasoned Warrior, Escalating Power, Overflowing Power, a ira do
			// Frost, e a SOMA na forma (False Advantage, Prodigy) convertida em razao -- ver `Fighter.racialBp`.
			tempBP *= BPBoost * formBuff * racialBp;
			tempBP *= GodKiFactor();

			expressedBP = (DmMath.Round(Math.Max(tempBP, 1) * nnetBuff * angerBuff) + expressedAdd) * powerMod;

			// familia 3 -- no fim de tudo
			// (2026-10-23) O DEBUFF DO REVIVE POR ZENI SAIU (o dono): o prazo que o save de quem pagou o Enma ate a v0.4.4 ainda traz
			// nao corta mais nada. So o defeito injetado da regra de antes o aplica (`Alem.DebuffDoEnmaComoAntesDeTeste`).
			if (Jandirus.Core.World.Alem.DebuffDoEnmaComoAntesDeTeste && zeni_revive_debuff_until != 0 && agoraMs < zeni_revive_debuff_until)
				expressedBP = DmMath.Round(expressedBP * 0.25);

		}

		// Frost mutante sem controle: o poder VAZA ate o piso enquanto a supressao nao firma.
		if (fd_release < 1) expressedBP = DmMath.Round(Math.Max(expressedBP * fd_release, 1));

		// O RABO PRESO (dono, 2026-10-12): segurado pelo rabo, o Saiyajin perde grande parte do poder. No fim de
		// tudo, como o vazamento acima: forma, raiva e Ki alto nao compensam a mao no rabo. O "% efetivo" do HUD
		// cai junto -- o pico (`peakexBP`) nao leva este corte. Ver `Core/Combat/RaboPreso.cs`.
		if (raboPresoMod < 1) expressedBP = DmMath.Round(Math.Max(expressedBP * raboPresoMod, 1));

		// (2026-11-01, o pedido 219) A GOSMA NO CHAO: o Majin que a largou fica com 73% enquanto ela esta no mapa -- no fim de tudo, como o rabo
		// preso, e condicao do corpo como ele (sai do pico pela mesma divisao). Ver `Races.GosmaDoMajin`.
		if (gosmaNoMapaMod < 1) expressedBP = DmMath.Round(Math.Max(expressedBP * gosmaNoMapaMod, 1));

		// Nocauteado = COMPLETAMENTE exposto: 10% do BP base, e nada acima disso conta.
		if (KO) expressedBP = DmMath.Round(Math.Max(BP * 0.1, 1));

		// --- teto pessoal de treino ---------------------------------------------------
		// E do PROPRIO personagem: nao existe mais media de servidor puxando ninguem.
		relBPmax = BP * (1 + UPMod) * relcaprate * BPMod;
		if (HVBPAddEnd) relBPmax = BP;

		// O QUE O PERSONAGEM SERIA SEM IDADE, PESO, FERIMENTO, COPIA VIVA E GRAVIDADE -- o "poder de
		// pico". (A COPIA entrou nesta lista em 2026-09-02, junto com o corte que passou a existir de
		// verdade: ela chega aqui dentro do `deBuff`, que e por onde peso e restricao ja entravam.)
		//
		// A DIVISAO E O QUE FAZ A FORMA SUMIR DA CONTA, e e essa a propriedade que interessa: SSJ,
		// God Ki e raiva multiplicam os DOIS lados, entao a razao `expressedBP / peakexBP` nao se
		// mexe ao transformar. So os fatores de condicao ficam de pe -- que e exatamente como o dono
		// definiu a "% de BP efetivo".
		//
		// ============================ O PISO FICA, MAS A % NAO SAI MAIS DAQUI ============================
		// O `Math.Max(..., expressedBP)` e HERANCA FIEL DO DM e tem consumidor la: `buudead` e
		// `peakexBP/expressedBP` (`misc.dm:194/204/212`) -- um multiplicador de recuperacao de Buu que
		// TEM que ser >= 1, e o zumbi nasce com este numero (`Death.dm:44/63`). Tirar o piso plantaria
		// um `buudead < 1` pra quando essas duas vias forem portadas.
		//
		// SO QUE ELE ESTRANGULAVA A % DE BP EFETIVO, e o dono esta certo na queixa: a partir de
		// `statusBuff > 1` (Ki acima de 100%) o `Math.Max` troca de ramo, o pico vira o proprio
		// expresso e `expressedBP / peakexBP` sai 1,0000 EXATO -- por construcao, nao por
		// arredondamento. Medido: 110%, 118%, 150% e 200% de Ki davam todos "100% efetivo".
		//
		// A % MUDOU DE CONTA em vez de o piso sair (ver `Inteireza`): o pico continua sendo o pico do
		// DM, e a % passou a ser o produto dos fatores de condicao, que e o que ela sempre VALEU.
		// ================================================================================================
		// (o RABO PRESO e condicao do corpo como as outras: sai do pico pela mesma divisao -- `raboPresoMod`)
		peakexBP = Math.Max(expressedBP / Math.Max(AgeDiv * deBuff * statusBuff * gravDiv * raboPresoMod * gosmaNoMapaMod, 1e-9), expressedBP);

		if (PoderDaLiga412 > 0 && !KO) expressedBP = peakexBP = PoderDaLiga412;
		Egains = HBTCMod * Trainmult * bgains * tgains * tailgain;
		if (isHV && BoostActive && BoostMult != 0) Egains *= BoostMult;
	}

	/// <summary>
	/// QUAO INTEIRO ESTE CORPO ESTA. A "% de BP efetivo" que o dono pediu -- e ELA PASSA DE 100%.
	///
	/// ============================ POR QUE ELA DEIXOU DE SAIR DE `expressedBP / peakexBP` ============================
	/// Era essa a conta, e ela batia num TETO DURO: o `peakexBP` tem um `Math.Max(..., expressedBP)`
	/// que e do DM e que la tem consumidor (ver o comentario dele em `PowerLevel`). Com Ki acima de
	/// 100% o `statusBuff` passa de 1, o `Math.Max` troca de ramo e a razao devolve 1,0000 exato --
	/// medido em 110%, 118%, 150% e 200% de Ki, todos "100% efetivo".
	///
	/// O dono: *"o bp efetivo pode SUBIR caso eu tenha um ki acima de 100%"*. Entao a % passou a sair
	/// do PRODUTO DOS FATORES DE CONDICAO -- que e literalmente o que a razao antiga VALIA quando o
	/// piso nao mordia (o comentario antigo ja dizia isso: `min(..., 1)`). Tirou-se o `min`, e mais
	/// nada mudou de significado. O `peakexBP` ficou intacto pro consumidor do DM.
	///
	/// DE QUEBRA A CONTA FICOU EXATA: a razao passava pelo `DmMath.Round` do `expressedBP`, e por
	/// causa dele um corpo perfeitamente inteiro com Ki cheio media 98,0% em vez de 100%.
	/// =============================================================================================================
	///
	/// Ki, vida, estamina, idade, peso/restricao, COPIA VIVA (divisao do corpo) e gravidade -- e mais
	/// nada. TRANSFORMAR NAO A MEXE,
	/// porque nenhum fator de forma entra neste produto; e essa invariancia e a definicao que o dono
	/// deu, de graca.
	///
	/// DUAS COISAS QUE ELA NAO ENXERGA, e e honesto dize-las:
	///   - a perna da ESTAMINA esta morta na conta do jogo (`staminaratio` le `staminadeBuff`, que
	///     nasce em 100 e nada abaixa hoje) -- quando alguem a acordar, ela entra aqui sozinha;
	///   - o que multiplica o poder DEPOIS (nocaute, vazamento do Frost) some na
	///     divisao de proposito: aquilo nao e "estar inteiro", e estar cortado. O nocaute ja tem
	///     linha propria na tela.
	///
	/// DIVULGAVEL SEM SCOUTER: e RAZAO, nao poder. Ver o cabecalho de `GameServer.Sigilo`.
	///
	/// O PISO EM ZERO FICA (nenhum fator e negativo, mas um `weight` absurdo levaria o `deBuff` a
	/// zero e a % nao deve virar numero negativo). O TETO SAIU -- era ele a queixa.
	/// </summary>
	/// <remarks>
	/// O `statusBuff > 0` E SENTINELA DE "JA RODOU", nao paranoia: ele e produto de tres razoes com
	/// piso positivo (0,6 x 0,6 x 0,3), entao NUNCA vale zero depois de um `PowerLevel`. Zero so
	/// existe num lutador recem-criado que nunca tiquou -- e pra esse a resposta honesta e 1
	/// (corpo inteiro), que era o que a razao antiga tambem devolvia com `peakexBP` zerado.
	/// </remarks>
	// (O RABO PRESO entra no produto: e o corte que o Saiyajin segurado pelo rabo LE na tela -- o "% efetivo" despenca.)
	public double Inteireza => statusBuff > 0 ? Math.Max(AgeDiv * deBuff * statusBuff * gravDiv * raboPresoMod * gosmaNoMapaMod, 0) : 1;

	/// <summary>
	/// O MULTIPLICADOR TOTAL sobre o BP base -- o que o treino virou depois de TUDO.
	///
	/// SAI DO RESULTADO (`expressedBP / BP`) E NAO DA SOMA DAS PARTES, e a diferenca nao e de
	/// arredondamento: neste jogo os fatores tem tres FAMILIAS (ver o cabecalho desta classe), e
	/// so a primeira multiplica. Medido: Kaio-ken 2x com Mistico 2x da 3x de verdade (os dois
	/// SOMAM na base) e o produto ingenuo diria 4x -- 33% de erro; com forma, raiva e gravidade
	/// juntos o erro medido passa de 126%; e um corte do fim da conta (o vazamento do Frost mutante)
	/// nao tem campo nenhum onde caber num produto de fatores.
	///
	/// Uma quebra por fator na tela e ilustracao bem-vinda, mas o TOTAL sai daqui. Se as duas
	/// discordarem, e a quebra que esta incompleta.
	///
	/// DIVULGAVEL SEM SCOUTER pelo mesmo motivo da <see cref="Inteireza"/>: e razao.
	/// </summary>
	public double MultiplicadorTotal => BP > 0 ? expressedBP / BP : 1;

	/// <summary>
	/// O fator de God Ki. Fica separado porque e o unico ponto da conta onde um
	/// multiplicador SUBSTITUI outro em vez de se somar a ele.
	///
	/// A forma divina define o multiplicador TOTAL de forma (22x God, 32x Blue/Rose, 56x
	/// Royale/Beast). Como o `ssjBuff` ja foi multiplicado la em cima dentro do formBuff, a
	/// divisao por ele aqui CANCELA a escada Super Saiyajin e o produto reconstroi o numero
	/// divino cru. Mostrar "Forma 6x" e "God Ki 3,66x" lado a lado nao e contar duas vezes.
	/// </summary>
	private double GodKiFactor()
	{
		if (godki_gt_mode)
		{
			double f = godki_boost * gt_boost;
			if (godki != null && godki.adjust_me) f *= godki.transform_adjust;
			return f;
		}

		double fator = 1;
		if (godki != null && godki.usage)
		{
			double gfm = GodFormMult();
			fator *= gfm != 0 ? gfm / Math.Max(ssjBuff, 1) : godki.godki_mult;
		}

		// (2026-10-23) O DESPERTAR NAO MULTIPLICA MAIS O PODER. O DM dava 2,5x PRA SEMPRE a quem despertava, transformado ou nao
		// (`godki_give_mult = godki_boost`, `godkiattain.dm:37`, aplicado aqui como em `base.dm:134`; o Primal nunca, `:38`), e o dono:
		// *"o god ki dobrar o bp quando pega n achei mt legal nao, so as formas e as passivas de god ki ja estao bons"*. Ficam as formas
		// divinas (acima) e as passivas. O campo saiu da ficha: o save de quem ja tinha o bonus ainda o traz, a leitura o ignora, e ele
		// some no login. So o defeito injetado da bancada devolve o fator (a todo desperto que nao e Primal, como no jogo da v0.4.4).
		if (BonusDoGodKiPraSempreDeTeste && godki is { awakened: true } && SaiyanLineage != "Primal Saiyan") fator *= godki_boost;
		return fator;
	}

	/// <summary>
	/// DEFEITO INJETADO (`--godkiteste`, familias 4 e 7): quem despertou o ki divino volta a valer x2,5 pra sempre, forma ou nao -- o jogo de
	/// antes de 2026-10-23. Falso em jogo, sempre.
	/// </summary>
	public static bool BonusDoGodKiPraSempreDeTeste;

	/// <summary>
	/// `god_form_mult()` -- o multiplicador CHEIO da forma divina ativa, ou 0 fora de uma.
	/// A escada e destravada pela maestria, nao por tiers: 22x de cara, 32x aos 33%, 56x aos 50%.
	/// </summary>
	public double GodFormMult()
	{
		if (godki == null || !godki.usage || !godki.awakened) return 0;

		// Prodigial nao tem SSG/Blue: o ki divino flui pelo MISTICO e culmina no Beast
		if (Class == "Prodigial")
		{
			if (beast_form) return 56;
			if (MysticActive) return godki.mastery >= GodKiState.BluePct ? 32 : 22;
			return 0;   // God Ki ligado sem Mistico: cai no godki_mult cru
		}

		if (ssj == 0 && lssj == 0) return 22;                       // Super Saiyajin Deus
		if (Math.Max(ssj, lssj) >= GodKiSsjCap) return 56;          // Royale / Rose 2
		return 32;                                                  // Blue / Rose
	}

	/// <summary>Teto de SSJ dentro do God Ki (1.5 = USSJ, o Royale da elite). Knob de admin.</summary>
	public static double GodKiSsjCap = 1.5;

	/// <summary>Velocidade global de treino (era `trainmult`, knob de balanceamento).</summary>
	public static double Trainmult = 1;

	// =====================================================================
	// TETO DE TREINO
	// =====================================================================
	/// <summary>
	/// BP acima disto treina com retorno decrescente (o ganho vezes `BpGainSoftcap / BP`, na forca <see cref="BpGainSoftStrength"/>). 0
	/// desliga. (2026-10-24) DESLIGADO PELA FORCA, e nao por aqui: a tabela das estrelas (`CalorDaEstrela`, conferida na `SolBench`) se
	/// ancora neste numero.
	/// </summary>
	public static double BpGainSoftcap = 1_000_000_000;

	/// <summary>
	/// Quanto amortecer acima do softcap. 1 = o ganho para de escalar com o BP; 0 = nao amortece. (2026-10-24) ZERO -- o dono: *"tira o
	/// debuff de bp gains acima de 1b"*. Era 1: a 10B todo ganho que passa pelo <see cref="CapCheck"/> (treino, luta, meditacao,
	/// potencial, desejo, digestao) saia um decimo. A `--ganhoteste` (familia 7b) poe o 1 de volta como defeito injetado.
	/// </summary>
	public static double BpGainSoftStrength = 0;

	public static double GainsRate = 1;

	/// <summary>
	/// A base de ganho da vez: fixa x raca/classe x marcos. Nada de BP proprio aqui.
	/// (2026-12-06, o pedido 300) ...x O CORTE DA SAGA (<see cref="CorteDaSaga.Fator"/>): ate a derrota do Vegeta na Terra, a porcentagem que o
	/// admin escolhe (o padrao do dono, 1%), pra todo corpo -- jogador ou NPC, de qualquer raca, transformado ou nao. E por aqui que treino,
	/// luta, meditacao, ki, voo, as passivas e os bancos do potencial e do Zenkai (que guardam uma fatia de cada ganho) ficam menores juntos.
	/// O lugar e o do pedido 297; o criterio dele (ate o nivel do SSJ1 de cada personagem) saiu.
	/// </summary>
	public double BpGainBase() =>
		GainKnobs.LinearGainBase * Math.Max(BPMod, 0.1) * bp_milestone_mult * Treino417
		* CorteDaSaga.Fator;

	/// <summary>
	/// `capcheck()` -- quanto de um ganho bruto vira BP de verdade, dado o teto pessoal.
	///
	/// UM DESVIO DELIBERADO: os dois ramos do DM somam o buffer INTEIRO ao gap, mas so um
	/// deles zera o buffer -- o outro faz `BPBuffer -= gap` DEPOIS da soma, deixando o buffer
	/// NEGATIVO, e na chamada seguinte esse negativo e somado ao gap (o acumulado e dado e
	/// retomado). Como o buffer inteiro ja foi gasto, aqui ele simplesmente zera. E defeito de
	/// contabilidade, nao formula de balanco.
	///
	/// Mexer nos contadores faz parte do contrato: qualquer ganho pago RESETA o `Gaintimer`
	/// (50 ticks) e zera o `Buffertimer`, que e o que faz o acumulador de ocio so voltar a
	/// encher depois de um tempo sem ganhar nada. Ver <see cref="BufferTick"/>.
	/// </summary>
	public double CapCheck(double gap)
	{
		if (relBPmax == 0) return 0;

		Gaintimer = 50;
		Buffertimer = 0;
		gap *= StamBPGainMod;

		// retorno decrescente no topo: sem isto o ganho por tick e proporcional ao BP, e nos
		// bilhoes um unico tick adicionava bilhoes. (2026-10-24) Desligado pelo dono (a forca e 0): o
		// ganho deste port e LINEAR -- a base nao le o BP (`BpGainBase`) --, e o freio so encolhia.
		if (BpGainSoftcap > 0 && BpGainSoftStrength > 0 && BP > BpGainSoftcap)
			gap *= DmMath.Pow(BpGainSoftcap / BP, BpGainSoftStrength);

		if (BPBuffer > 0)
		{
			gap += BPBuffer;
			BPBuffer = 0;
		}
		// (2026-12-02, o pedido 281) A IDADE DEPOIS DO AUGE (x0,75) -- depois do buffer, que tambem e ganho. Ver `GanhoDaIdade`.
		gap *= GanhoDaIdade;

		double check = relBPmax - (gap + BP);
		if (check > 0) return Math.Max(Math.Min(gap * GainsRate, (relBPmax - BP) * 1.25), 0);
		return Math.Max(0, relBPmax - BP);
	}
}
