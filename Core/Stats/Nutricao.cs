namespace Jandirus.Core.Stats;

/// <summary>
/// O ESTOMAGO -- `Stomach.dm` e `StaminaDrain.dm` do original.
///
/// ============================ O QUE FALTAVA ============================
/// O port ja tinha VIGOR (`stamina`), e ele ja caia ao correr, socar e juntar Ki. O que nao havia
/// era de onde ele VOLTA: a barra subia sozinha, por nada, e comer nao existia. No original o
/// folego nao se recupera do ar -- ele e comprado com COMIDA, e a nutricao e o tanque que paga.
///
/// A cadeia inteira do DM e esta:
///
///     comida  ->  nutricao  ->  vigor (e Ki)  ->  poder de luta
///
/// O ultimo elo ja existia aqui (`staminaratio` entra no `statusBuff`, que multiplica o BP
/// expresso). Os dois primeiros sao o que este arquivo traz. (O ultimo existia so na CONTA: nada
/// escrevia o `staminadeBuff` que ela le, e o vigor no fundo nao pesava no poder ate 2026-10-24 --
/// ver <see cref="FolegoNoPoder"/>.)
/// =======================================================================
///
/// ============================ O QUE NAO VEIO, E POR QUE ============================
/// O DM MATA DE FOME -- ou melhor, matava: o bloco de KO e morte por inanicao esta COMENTADO no
/// original, com a anotacao "Trying rebalanced stamina with no death". O que sobrou la e dano
/// continuo com vigor zerado. Portei o que esta LIGADO, e nao o que esta comentado: reviver uma
/// regra que o proprio autor desligou seria portar a intencao dele ao contrario.
/// ===================================================================================
/// </summary>
public static class Nutricao
{
	/// <summary>
	/// O TANQUE CHEIO. `maxNutrition = 50` no DM, e o metabolismo estica: quem digere rapido
	/// carrega mais.
	/// </summary>
	public const double TanqueBase = 50;

	/// <summary>Quanto do tanque um personagem novo ja traz. O DM nasce com ele cheio.</summary>
	public const double TanqueInicial = 50;

	/// <summary>
	/// COM QUE FREQUENCIA O ESTOMAGO TRABALHA, em segundos.
	///
	/// O DM roda `CheckStomach` a cada `30 / Metabolism` ticks, e um tique de BYOND e 0,1 s -- ou
	/// seja tres segundos com metabolismo 1. Manter a cadencia importa: todas as constantes abaixo
	/// sao POR PASSADA, e rodar isto no tique de 30 Hz multiplicaria a digestao por noventa.
	/// </summary>
	public const double SegundosPorPassada = 3;

	/// <summary>
	/// A FOME BATE quando o vigor cai a um quarto -- e o `stamina/maxstamina <= 0.25` do DM, que e
	/// onde o barrigao ronca na tela.
	/// </summary>
	public const double LimiarDeFome = 0.25;

	/// <summary>Acima disto o estomago para de converter: o corpo esta satisfeito.</summary>
	public const double LimiarDeSaciedade = 0.96;

	/// <summary>
	/// O PINGO DE VIGOR DE CADA PASSADA, em fracao do tanque (dividida pelo metabolismo): `0.005*globalfoodmod*maxstamina/Metabolism`
	/// (`Stomach.dm:22`). E por ele que o vigor volta -- e so por ele: meditar nao o acelera. Ver <see cref="VigorQueVoltaPorSegundo"/>.
	/// </summary>
	public const double PingoDeVigorPorPassada = 0.005;

	/// <summary>
	/// O TETO DO TANQUE deste personagem. Metabolismo alto = estomago maior.
	/// `maxNutrition = 50 * Metabolism` (Stomach.dm).
	/// </summary>
	public static double Tanque(double metabolismo) => TanqueBase * Math.Max(metabolismo, 0.1);

	/// <summary>
	/// UMA PASSADA DO ESTOMAGO: queima nutricao e devolve vigor e Ki.
	///
	/// ============================ A ORDEM E A DO ORIGINAL ============================
	/// Primeiro a nutricao DECAI sozinha (digestao custa, mesmo parado), depois vem o pingo de
	/// vigor que nao cobra nada, e so entao a conversao que consome o tanque. Trocar a ordem muda o
	/// saldo: o pingo gratuito antes do desconto e o que faz alguem com o tanque quase vazio ainda
	/// recuperar alguma coisa.
	///
	/// O DECAIMENTO E LOGARITMICO (`log(1.5, nutricao)`), e nao linear: tanque cheio digere mais
	/// rapido que tanque quase vazio. Sem isso, comer muito seria puro lucro -- com isso, o excesso
	/// evapora sozinho e a refeicao grande rende menos por unidade que duas pequenas.
	/// =================================================================================
	/// </summary>
	/// <returns>O quanto de vigor e de Ki esta passada devolveu.</returns>
	public static (double Vigor, double Ki) Digerir(Fighter f, double comidaGlobal = 1)
	{
		// SO DIGERE QUEM PRECISA. O DM exige tanque com algo dentro, vivo, vigor abaixo do maximo e
		// FORA DE COMBATE -- no meio da briga o corpo nao para pra processar comida.
		// (2026-11-01, o pedido 220) O MORTO DIGERE: sem o vigor infinito, e a digestao que o devolve -- ver `MortoComVigorInfinitoDeTeste`.
		// (2026-12-07, o pedido 314) ...E NAO PRECISA DE COMIDA: o tanque vazio so para o vivo -- o dono: *"faca q morto n perca fome pq la n
		// tem comida"*. O morto de tanque vazio digere como quem tem comida (logo abaixo), e ninguem fica preso exausto no Outro Mundo.
		if ((f.dead && MortoComVigorInfinitoDeTeste) || (f.CurrentNutrition <= 0 && !f.dead) || f.stamina >= f.maxstamina || f.IsInFight)
			return (0, 0);

		double metabolismo = Math.Max(f.Metabolism, 0.1);
		double tanque = Tanque(f.Metabolism);

		// (2026-12-07, o pedido 314) O MORTO NAO PERDE FOME: ele digere de um tanque CHEIO de faz-de-conta -- o vigor e o Ki saem como os de
		// quem tem comida, mesmo com o de verdade vazio -- e o de verdade volta pra onde estava depois do Ki (`tanqueDeVerdade`). No DM o
		// morto nem digere (`Stomach.dm:19`, o `!dead`): a fome dele tambem nao caia la. O vivo nao passa por estas linhas.
		double tanqueDeVerdade = f.CurrentNutrition;
		if (f.dead) f.CurrentNutrition = tanque;

		// 1. a digestao cobra o proprio custo
		f.CurrentNutrition = Math.Max(
			f.CurrentNutrition - Math.Log(Math.Max(f.CurrentNutrition, 1), 1.5) * (tanque / 100) * 0.005, 0);

		// 2. o pingo que nao cobra nada
		double vigor = PingoDeVigorPorPassada * comidaGlobal * f.maxstamina / metabolismo;

		// 3. a conversao de verdade, que come o tanque
		double custoDeVigor = 0.025 * comidaGlobal * f.maxstamina / 100 / metabolismo;
		if (f.CurrentNutrition >= custoDeVigor) f.CurrentNutrition -= custoDeVigor;
		else
		{
			// O RESTO DO TANQUE DE UMA VEZ. E a saida do DM pra nao deixar migalha presa: com menos
			// que uma dose, gasta-se o que houver e converte-se pelo `satiationMod`.
			vigor += f.CurrentNutrition * f.satiationMod * (f.maxstamina / 100);
			f.CurrentNutrition = 0;
		}

		// 4. e o Ki, que sai do mesmo tanque
		double ki = 0;
		if (f.Ki < f.MaxKi && f.CurrentNutrition > 0)
		{
			double custoDeKi = 0.035 * comidaGlobal / metabolismo;
			if (f.CurrentNutrition >= custoDeKi)
			{
				f.CurrentNutrition -= custoDeKi;
				ki = 0.035 * comidaGlobal * f.MaxKi / 100 / metabolismo;
			}
			else
			{
				ki = f.CurrentNutrition * f.satiationMod * (f.MaxKi / 100);
				f.CurrentNutrition = 0;
			}
		}
		// (2026-12-07, o pedido 314) ...e o tanque de verdade do morto volta pra onde estava: a fome dele nao cai
		if (f.dead) f.CurrentNutrition = tanqueDeVerdade;

		// QUEM SE CONTEM DESCANSA (dono, 2026-10-12): relaxado ou usando so parte do poder, o mesmo tanque de comida
		// devolve mais vigor -- ver `PoderEmUso.FatorDeDescanso`.
		vigor *= PoderEmUso.FatorDeDescanso(f) * f.racialRegenVigor;   // (v0.4.0) e a recuperacao de vigor racial (Prideful, Warrior's Vitality)
		f.stamina = Math.Min(f.stamina + vigor, f.maxstamina);
		// ============================ NAO APARE QUEM JA ESTAVA ACIMA ============================
		// Isto era `Math.Min(f.Ki + ki, f.MaxKi)`, e o `Min` nao limitava so o que a comida
		// ACRESCENTA -- ele derrubava o Ki de quem ja estava acima do teto. Com `ki = 0` a conta
		// virava `Min(140, 100) = 100`, todo tique.
		//
		// Era o que desfazia a tecla C: o dono comprimia o Ki ate 140% e a NUTRICAO devolvia pra
		// 100 no quadro seguinte. O motor da carga estava certo o tempo todo (simulado 25 s, ele
		// segura 140 sem oscilar) -- quem aparava era outro sistema, que nem sabia da sobrecarga.
		//
		// A regra certa: a comida enche ATE o teto, e nunca TIRA. Quem passou dos 100% pela tecla
		// C so desce pelo caminho dela (o dreno, o tempo, o preco do excesso).
		// ================================================================================
		f.Ki = Math.Min(f.Ki + ki, Math.Max(f.MaxKi, f.Ki));
		return (vigor, ki);
	}

	/// <summary>
	/// QUEM TEM PISO DE MEIO TANQUE: ninguem, desde a v0.3.0. O `StaminaDrain.dm:19` fala dos dois, Majin e Bio-Androide -- e
	/// o dono tirou os dois em 2026-10-15: o Majin TRAVA NO CHEIO (<see cref="VigorSempreCheio"/>), e o bio *"sozinho N tem
	/// nada"*: o vigor dele e o das racas doadoras (`Races.SangueDoBio`). O piso so volta como o jogo de antes, nas bancadas.
	/// </summary>
	public static bool TemPisoDeVigor(string raca) =>
		(raca == "Majin" && VigorDoMajinComPisoDeTeste) || (raca == Races.BioAndroids.Raca && Races.SangueDoBio.BioComOsPassivosDeAntesDeTeste);

	// =====================================================================
	// O VIGOR (E O KI) QUE NAO ACABAM -- dono, 2026-10-15
	// =====================================================================
	// *"se majin tem vigor infinito, n precisa fazer o vigor deles cair pra 50% e dps travar, trava logo no 100%, dieferenca
	// deles pros androides de energia infinita e q os androides tem vigor e ki infinitos (ou seja nunca caem pra baixo de
	// 100%)"*. DESVIO DECLARADO DO ORIGINAL: no DM o Majin cai a meio tanque e para la (`StaminaDrain.dm:19-20`), e o
	// androide perpetuo enche 2% do Ki a cada meio segundo (`DNALabs.dm:201-210`).

	/// <summary>
	/// DEFEITO INJETADO (bancada `--v030teste`): o vigor do Majin volta a cair ate meio tanque e travar la -- o jogo de
	/// antes. Lido por <see cref="TemPisoDeVigor"/> e <see cref="VigorSempreCheio"/>. Falso em jogo, sempre.
	/// </summary>
	public static bool VigorDoMajinComPisoDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (bancada `--v030teste`): o Ki do androide de energia infinita volta a nao ter piso -- o jogo de
	/// antes. Lido por <see cref="KiSempreCheio"/>. Falso em jogo, sempre.
	/// </summary>
	public static bool KiDoAndroideSemPisoDeTeste;

	/// <summary>
	/// O vigor deste corpo nunca sai do cheio: o do Majin (vivo ou fantasma) e o do androide de energia infinita (vivo ou morto: o motor
	/// nao para com a morte, <see cref="KiSempreCheio"/>) -- e, desde a v0.3.0, o do bio com o sangue de um deles (`Races.SangueDoBio`:
	/// *"o gasto de vigor/ki das racas q foram usadas pra criar ele"*).
	/// (2026-11-01, o pedido 220) O MORTO COMUM SAIU DAQUI -- ver <see cref="MortoComVigorInfinitoDeTeste"/>.
	/// </summary>
	public static bool VigorSempreCheio(Fighter f) =>
		VigorDeMajin(f) || EnergiaInfinita(f) || (f.dead && MortoComVigorInfinitoDeTeste);

	/// <summary>
	/// O VIGOR QUE NUNCA ACABA PELA RACA, e nao pelo estado: o do Majin (vivo ou fantasma), o do androide de energia infinita e o do bio com o
	/// sangue de um deles -- desde 2026-11-01 (o pedido 220) o proprio <see cref="VigorSempreCheio"/>, que perdeu o MORTO comum. E a quem a
	/// mesa de tecnicas nao paga ponto pelo folego (`Skills.TecnicaCustomizada.VendeFolego`); o dono, 2026-10-19: *"só as raças com vigor
	/// infinito perdem a opção de fôlego"*. O androide conta MESMO MORTO: o motor nao para com a morte (<see cref="KiSempreCheio"/>), e
	/// o vigor dele tambem nao -- vivo ou morto, ele nunca paga folego.
	/// </summary>
	public static bool VigorInfinitoDaRaca(Fighter f) => VigorDeMajin(f) || EnergiaInfinita(f) || (f.dead && MortoComoRacaDeTeste);

	/// <summary>
	/// DEFEITO INJETADO (bancada `--tecnicateste`): o morto volta a contar como raca de vigor infinito -- a primeira versao da regra da mesa
	/// (2026-10-19, antes de o dono escolher so as racas). Lido por <see cref="VigorInfinitoDaRaca"/>. Falso em jogo, sempre.
	/// </summary>
	public static bool MortoComoRacaDeTeste;

	/// <summary>
	/// ============================ O MORTO GASTA E RECUPERA VIGOR COMO O VIVO (dono, 2026-11-01, o pedido 220) ============================
	/// *"faça com q pessoas mortas nao tenham mais stamina infinita, mas tenha uma reduçao de 25% do uso de ki (de tudo, ate de gasto de
	/// formas)"*. De 2026-10-15 ate aqui o morto tinha o vigor travado no cheio (*"mortos tem vigor infinito"*), e o DM o cravava em meio
	/// tanque (`else if(dead) stamina = 0.5*maxstamina`, `StaminaDrain.dm:35-36`). Agora ele QUEIMA (<see cref="QueimarVigor"/>) e o
	/// estomago o DEVOLVE (<see cref="Digerir"/>, que no DM pedia o corpo vivo -- desvio declarado: sem o cadeado, sem digerir o morto
	/// nunca mais sairia do zero). Em troca, ele paga 25% menos Ki em tudo (`Fighter.FatorDeKiDoEstado`). O vigor infinito de RACA
	/// continua, vivo ou morto (o Majin, o androide de energia infinita, o bio com o sangue deles). Fome nao o machuca (<see cref="DanoDaFome"/>).
	///
	/// DEFEITO INJETADO (bancadas `--v030teste` e `--alemteste`): o morto volta a ter o vigor infinito -- o jogo de antes. Falso em jogo,
	/// sempre.
	/// ====================================================================================================
	/// </summary>
	public static bool MortoComVigorInfinitoDeTeste;

	/// <summary>
	/// O Ki deste corpo nunca fica abaixo de 100%: o do androide de energia infinita (e o do bio que tem o motor dele no sangue), vivo
	/// OU MORTO, e, desde a v0.3.0, o do CHEFE DE SAGA (`Fighter.KiDeChefe`: *"faça boss de saga de ki infinito pra deixar mais
	/// desafiador"*). ACIMA de 100% ele carrega, escorre e para no teto de carga como o de qualquer um -- o cadeado so segura o
	/// piso.
	///
	/// O MOTOR NAO PARA COM A MORTE (dono, 2026-10-20: *"eles mortos ficam sem energia infinita"* -- era um bug pra ele). Aqui morava um
	/// `!f.dead` -- o laco do DM (`dnl_start_infinite`, `DNALabs.dm:201-210`) morre com o corpo --, e o morto ficava com o vigor cheio pela
	/// regra de todo morto e o Ki drenando como o de qualquer um. O bio com o motor no sangue vai junto (a mesma escolha do dono).
	/// </summary>
	public static bool KiSempreCheio(Fighter f) =>
		(EnergiaInfinita(f) && !(f.dead && MotorParaNaMorteDeTeste) && !KiDoAndroideSemPisoDeTeste) || (f.KiDeChefe && !KiDoChefeFinitoDeTeste);

	/// <summary>
	/// DEFEITO INJETADO (bancada `--v030teste`): o motor do androide de energia infinita volta a parar com a morte -- o Ki do morto
	/// solto, o jogo de antes de 2026-10-20. Lido pela propria linha do <see cref="KiSempreCheio"/>. Falso em jogo, sempre.
	/// </summary>
	public static bool MotorParaNaMorteDeTeste;

	/// <summary>DEFEITO INJETADO (`--v030teste`): o Ki do chefe de saga volta a acabar -- o jogo de antes. Falso em jogo, sempre.</summary>
	public static bool KiDoChefeFinitoDeTeste;

	/// <summary>O vigor do Majin, e o do bio com o sangue dele -- vivo ou fantasma. Ver <see cref="VigorDoMajinComPisoDeTeste"/>.</summary>
	private static bool VigorDeMajin(Fighter f) =>
		(f.Race == "Majin" || Races.SangueDoBio.Carrega(f, "Majin")) && !VigorDoMajinComPisoDeTeste;

	/// <summary>O motor de energia infinita: o androide que o tem, e o bio que o herdou (`Races.SangueDoBio.InfinitoNoSangue`).</summary>
	private static bool EnergiaInfinita(Fighter f) => f.AndroideInfinito || Races.SangueDoBio.InfinitoNoSangue(f);

	/// <summary>
	/// O CADEADO: poe o vigor (e o Ki) de volta onde a regra manda. Chamado POR ULTIMO no tique do corpo
	/// (`GameServer.TickDosRelogiosDoCorpo`), depois de todo relogio que gasta -- o que eles cobraram volta no mesmo tique.
	/// </summary>
	public static void ManterOsInfinitos(Fighter f)
	{
		if (VigorSempreCheio(f)) f.stamina = f.maxstamina;
		if (KiSempreCheio(f) && f.Ki < f.MaxKi) f.Ki = f.MaxKi;
	}

	/// <summary>
	/// O VIGOR QUEIMA COM O TEMPO -- o dreno passivo de `CheckNutrition`.
	///
	/// Existir custa folego, e lutar custa mais. Vontade (`Ewillpower`) e o stat de aguentar: ele
	/// divide o dreno, entao quem tem cabeca-dura cansa devagar.
	/// </summary>
	public static void QueimarVigor(Fighter f, double dreno = 1)
	{
		// (2026-11-01, o pedido 220) O MORTO QUEIMA COMO O VIVO -- ver `MortoComVigorInfinitoDeTeste`, que devolve o jogo de antes.
		if (f.dead && MortoComVigorInfinitoDeTeste) return;

		// ============================ O PISO DE MEIO TANQUE DO BIO-ANDROIDE (e do Majin, ate 2026-10-15) ============================
		// `if(stamina<(maxstamina/2)&&(Race=="Majin"||Race=="Bio-Android")) stamina=(maxstamina/2)` -- a segunda
		// linha do `CheckNutrition()` (`Stamina/StaminaDrain.dm:19-20`), e ela faltava aqui.
		//
		// ERA O "VIGOR DO MAJIN QUE AS VEZES NAO REGENERA" do playtest de 2026-10-10. O CUSTO de refazer o
		// corpo foi portado (`Regeneracao.Tique`: 0,67% do tanque por segundo enquanto houver UM membro abaixo
		// do cheio -- quatro vezes o que o estomago repoe), e o piso que o original poe embaixo dele nao. Sem
		// ele o vigor ia a zero e la ficava: com zero a regeneracao para (`TemEnergia`), o corpo nunca fica
		// inteiro, e o estomago -- que nao digere em luta nem de tanque vazio -- nao o tira de la. O cerebro e
		// os orgaos, que so saram pelo canal lento, esticavam isso por dezenas de minutos.
		//
		// A CADA PASSADA DO ESTOMAGO (a cadencia do `CheckNutrition`), e ANTES do dreno, como la.
		// ====================================================================================================
		if (TemPisoDeVigor(f.Race) && f.stamina < f.maxstamina / 2)
			f.stamina = f.maxstamina / 2;

		// QUEM ESCONDE O PODER CANSA MAIS DEVAGAR PARADO: `max(200*Ewillpower*concealedBuff*Estaminamod,0.01)`
		// (`StaminaDrain.dm:30`), com o `concealedBuff` em 1,5 enquanto o sigilo esta ligado (`master.dm:136-141`).
		// O `Statify` ja calculava o campo e NINGUEM O LIA -- o mesmo defeito do `KIregen` e do `splitformdeBuff`.
		// So o primeiro termo o leva, como la: a parcela de luta, logo abaixo, nao. (A conta mora em `GastoParado`: o aviso de
		// quanto falta pra treinar, `VigorQueVoltaPorSegundo`, desconta o mesmo numero.)
		double gasto = GastoParado(f, dreno);

		// LUTAR CANSA MAIS, e por um caminho proprio: a conta do DM soma um segundo termo em vez de
		// multiplicar o primeiro, entao o combate pesa igual pra quem tem vontade alta e pra quem
		// nao tem. E o que impede o personagem de vontade alta lutar de graca.
		if (f.IsInFight)
			gasto += 2 * dreno * f.dashingMod / Math.Max(150 * f.Ewillpower * f.Estaminamod, 0.01);

		f.stamina = Math.Max(f.stamina - gasto, 0);
	}

	/// <summary>O que uma passada queima de quem esta fora da luta, em vigor absoluto -- o primeiro termo do dreno (`StaminaDrain.dm:30`).</summary>
	private static double GastoParado(Fighter f, double dreno = 1)
	{
		double folgaDoSigilo = PoderEmUso.SigiloNaoPoupaVigorDeTeste ? 1 : f.concealedBuff;
		double resistencia = Math.Max(200 * f.Ewillpower * folgaDoSigilo * f.Estaminamod, 0.01);
		return 1.5 * f.dashingMod * dreno * (Math.Max(f.Metabolism, 0.1) / 2) / resistencia;
	}

	/// <summary>
	/// QUANTO VIGOR VOLTA POR SEGUNDO AGORA, descansando: o pingo de cada passada do estomago (<see cref="Digerir"/>, o passo 2 -- com o
	/// descanso de quem se contem e a recuperacao racial) menos o que a passada queima parado (<see cref="GastoParado"/>), vezes as
	/// passadas por segundo (`Metabolism / SegundosPorPassada`: o metabolismo se cancela no pingo). Zero com o estomago vazio do vivo (o
	/// `Digerir` sai na entrada) -- desde o pedido 220 o morto digere como o vivo, e desde o pedido 314 (2026-12-07) sem precisar de comida:
	/// o tanque vazio nao zera a conta dele. So a conta do aviso de quanto falta
	/// (`Cansaco.SegundosAteAguentarTreinar`): fora da luta, e sem o
	/// pouco que a regen de Ki cobra.
	/// </summary>
	public static double VigorQueVoltaPorSegundo(Fighter f)
	{
		// (2026-11-01, o pedido 220) o morto tambem: ele digere como o vivo -- e (2026-12-07, o pedido 314) mesmo de tanque vazio, como no `Digerir`
		if ((f.dead && MortoComVigorInfinitoDeTeste) || (f.CurrentNutrition <= 0 && !f.dead)) return 0;
		double metabolismo = Math.Max(f.Metabolism, 0.1);
		double pingo = PingoDeVigorPorPassada * f.maxstamina / metabolismo * PoderEmUso.FatorDeDescanso(f) * f.racialRegenVigor;
		return Math.Max(pingo - GastoParado(f), 0) * metabolismo / SegundosPorPassada;
	}

	// =====================================================================
	// O VIGOR NO FUNDO PESA NO PODER -- `StaminaDrain.dm:40` (dono, 2026-10-24)
	// =====================================================================
	/// <summary>
	/// O `staminadeBuff` DO DM, AGORA DE VERDADE: `if(stamina>0) staminadeBuff = min((101.047 - ((1.047^(maxstamina/stamina))*0.008*
	/// (maxstamina/stamina)/Estaminamod)),100)` (`StaminaDrain.dm:40`), a linha do `CheckNutrition` que o port nao tinha trazido. Ate
	/// 2026-10-24 o campo nascia em 100 e nada o abaixava (so a mordida do vampiro o SOBE, `GameServer.MorderG3`): a conta de poder tinha
	/// a perna da estamina MORTA -- `staminaratio = max(staminadeBuff/100, 0.3)` no `statusBuff` do BP expresso (`base.dm:78`, :85) e
	/// `statstamina = max(min(1, staminadeBuff), 0.8)` na fadiga dos quatro atributos de luta e no `KIregen` (`master.dm:133`, :154-158,
	/// :184), as tres ja portadas (`Fighter.PowerLevel`, `Fighter.Statify`). O dono: *"sem vigor o personagem tb deveria ficar nerfado
	/// igual era no dm"*.
	///
	/// A CURVA SO MORDE NO FUNDO DO TANQUE, e o numero e o do DM: com `Estaminamod` 1 ela da 100 (o poder inteiro) ate uns 3% de vigor,
	/// 97 a 2%, 90 a 1,5%, 76 a 1,25%, 22 a 1% -- o BP expresso no piso de 0,3x (o do `staminaratio`) de ~1% pra baixo, e os atributos de
	/// luta e o `KIregen` a 0,8x (o piso do `statstamina`) de ~0,96% pra baixo. `Estaminamod` alto (vontade, estilo, saciedade) empurra a
	/// curva pro fundo; baixo, pra cima. (O treino para antes, nos 5% -- `Cansaco.VigorQueParaOTreino` --: quem chega ao fundo e quem
	/// continua gastando, na luta, na carga, no corpo que se refaz, ou parado de estomago vazio.) O resto do que o vigor baixo faz no DM ja
	/// estava portado e nao passa por aqui: a velocidade
	/// (`staminapercent`, `master.dm:144`), o ganho de treino (`StamBPGainMod`, `StaminaDrain.dm:58`), a regen de Ki (`Ki.dm:27-45`,
	/// `RegenDeKi`), a de vida (`master.dm:185`, `Regeneracao`), a tecla C (`Meditate.dm:181`, `CargaDeKi`) e o agarrao (`movement
	/// handler.dm:230-231`, `Agarrao`).
	///
	/// SO DE JOGADOR, como no DM: o `CheckNutrition` abre com `if(client)` (`StaminaDrain.dm:16`), e o NPC fica no 100 da normalizacao
	/// (`SorteioDeNpc.Normalizar`, `PlanetPopulation.dm:331`). Quem chama e o estomago do servidor (`GameServer.TickDoEstomago`), a cada
	/// tique, so pra quem e jogador.
	///
	/// O PISO EM ZERO e meu: abaixo de ~0,96% a conta do DM fica negativa (a 0,5% ja da -15 mil) e perto de zero o `1.047^razao` estoura
	/// pra menos infinito -- e o campo vai pro save, onde o JSON nao grava infinito. Zero ja e mais fundo que os dois pisos que o leem (0,3
	/// e 0,8), entao nada do que ele faz muda. Vigor zero nao mexe no numero, como o `if(stamina>0)` de la: fica o ultimo.
	/// </summary>
	public static void FolegoNoPoder(Fighter f)
	{
		if (FolegoNaoPesaNoPoderDeTeste || f.stamina <= 0) return;
		double razao = f.maxstamina / f.stamina;
		double v = 101.047 - Math.Pow(1.047, razao) * 0.008 * razao / f.Estaminamod;
		if (!double.IsNaN(v)) f.staminadeBuff = Math.Clamp(v, 0, 100);
	}

	/// <summary>
	/// DEFEITO INJETADO (bancada `--vigortreinoteste`): o vigor no fundo volta a nao pesar no poder -- o
	/// `staminadeBuff` fica onde estava, o jogo de antes de 2026-10-24. Lido por <see cref="FolegoNoPoder"/>. Falso em jogo, sempre.
	/// </summary>
	public static bool FolegoNaoPesaNoPoderDeTeste;

	/// <summary>O que uma refeicao deu: se foi comida, e o aviso que o jogador le (vazio se nao ha o que dizer).</summary>
	public readonly record struct Refeicao(bool Comeu, string Aviso);

	public const string AvisoDeCheio = "você já está cheio: não cabe mais nada.";
	public const string AvisoDeEncheu = "você come até ficar cheio.";

	/// <summary>
	/// COMER. O tanque e o TETO. O dono (2026-09-05): *"caso o jogador tente comer com nutrição em 100%
	/// o jogo vai falar que ele já está cheio, e caso ele coma algo que faria ele passar de 100% (estar
	/// com 90% e comer algo que dá 20%) ele vai atingir o 100% e receber uma mensagem que ele comeu até
	/// ficar cheio"*.
	///
	/// ============================ O QUE MUDOU EM RELACAO AO DM, DECLARADO ============================
	/// O DM deixava o valor passar do teto por um tique e o `CheckStomach()` (`Stomach.dm:5-7`) o cravava
	/// de volta em `maxNutrition` com o aviso de "you ate too much... and you throw up a little". A versao
	/// anterior deste metodo nem cravava (chamava isso de "punicao por gula") -- e o dono viu a nutricao
	/// acima de 100% na tela. Agora: CHEIO NAO COME, e a comida fica (quem chama nao a consome); o que
	/// passaria do teto entra so ate ele, com o aviso de que encheu. Quem chega ja ACIMA do teto (save
	/// antigo) nao e cortado aqui -- o `Digerir` desce sozinho.
	///
	/// `mesmoCheio` e a Semente Senzu: ela e cura antes de ser comida, e estar cheio nao pode impedir a
	/// cura -- so nao enche alem do teto.
	/// ================================================================================================
	/// </summary>
	public static Refeicao Comer(Fighter f, double nutricao, bool mesmoCheio = false)
	{
		double tanque = Tanque(f.Metabolism);
		double antes = f.CurrentNutrition;
		if (antes >= tanque)
		{
			if (!mesmoCheio) return new Refeicao(false, AvisoDeCheio);
			f.Hungry = false;
			return new Refeicao(true, AvisoDeCheio);
		}

		f.CurrentNutrition = Math.Min(antes + nutricao, tanque);
		f.Hungry = false;
		return new Refeicao(true, antes + nutricao > tanque ? AvisoDeEncheu : "");
	}

	/// <summary>
	/// O CORPO PEDE COMIDA? Duas portas, como no DM: vigor no chao, ou tanque vazio com vigor ja
	/// abaixo de 60%. A segunda existe pra o aviso chegar ANTES de o personagem travar.
	/// </summary>
	public static bool TemFome(Fighter f) =>
		f.stamina / Math.Max(f.maxstamina, 1) <= LimiarDeFome
		|| (f.CurrentNutrition <= 0 && f.stamina < f.maxstamina * 0.6);

	/// <summary>
	/// PASSAR FOME MACHUCA. Com o vigor no zero E o tanque vazio, o corpo comeca a se consumir --
	/// e o `SpreadDamage` do DM. Devolve quanto dano espalhar, ou zero.
	///
	/// COM TANQUE, NAO MACHUCA: o DM segura o vigor em 1 enquanto houver comida no estomago. E a
	/// diferenca entre "estou exausto" e "estou morrendo de fome".
	/// </summary>
	public static double DanoDaFome(Fighter f, ref double acumulado)
	{
		if (f.dead || f.stamina >= 1) return 0;

		if (f.CurrentNutrition > 0) { f.stamina = 1; return 0; }

		double dano = Math.Abs(f.stamina) * acumulado;
		acumulado = Math.Min(acumulado + f.stamina, 10);
		f.stamina = 0;
		return dano;
	}
}
