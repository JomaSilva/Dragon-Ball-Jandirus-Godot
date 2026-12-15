namespace Jandirus.Core.Stats;

/// <summary>
/// O ESMAGAMENTO -- porte de `Code/Modules/Stats/BP/Gravity.dm:41-72` (`Grav_Handler`) mais o
/// atraso de passo do `Code/Modules/Movement Improvement/movement handler.dm:56-63`.
///
/// ============================ POR QUE ISTO PRECISAVA EXISTIR ============================
/// Ate aqui o port tinha o PREMIO da gravidade alta e nao tinha o PRECO. `GravGain` pagava BP por
/// tique proporcional a gravidade absoluta, e a unica coisa que a gravidade cobrava era o
/// `gravFelt` (uma reducao no poder EXPRESSO, que so aparece no scouter). Ou seja: um planeta de
/// gravidade 80 era ganho de graca, e a decisao "onde eu treino?" tinha uma resposta so.
///
/// O mesmo vale pro PESO. Vestir peso rendia BP (`weight` multiplica o ganho ate 8x) e nao custava
/// nada -- nem um passo mais lento. Um custo que nao existe faz do maximo a escolha obvia, e uma
/// escolha obvia deixa de ser escolha.
/// ========================================================================================
///
/// ============================ A RAZAO E A PIOR DAS DUAS ============================
/// O DM: `var/r = max(Gravity / max(GravMastered, 1), weight_ratio)`. Peso e gravidade esmagam pela
/// MESMA regra e a pior das duas manda -- e o peso ja embute a gravidade local (o `weight_ratio` e
/// `Weighted x grav / weight_cap_hw`, escrito no <see cref="Fighter.WeightTick"/>). Por isso nao ha
/// duas contas aqui: ha uma razao, e uma pergunta separada (<see cref="PorPeso"/>) que so serve pra
/// a mensagem dizer o que afrouxar.
/// ==================================================================================
///
/// TUDO AQUI E FUNCAO PURA DA FICHA. Quem aplica dano, quem trava o passo e quem desenha o aviso
/// sao tres lugares diferentes do servidor e do cliente -- e os tres precisam concordar sobre
/// quando o corpo esta sendo esmagado. Duas copias da formula divergem no dia em que alguem mexe
/// numa (PARTE 3, armadilha 4).
/// </summary>
public static class Esmagamento
{
	// ============================ OS QUATRO NUMEROS DO `1A Defines.dm` ============================
	/// <summary>`GRAVCRUSH_DMG_BASE = 0.5`: dano/segundo espalhado em TODOS os membros, na base.</summary>
	public const double DanoBase = 0.5;

	/// <summary>
	/// `GRAVCRUSH_DMG_CAP = 3`: teto do dano/segundo. O comentario do DM diz o porque, e ele e de
	/// desenho e nao de balanceamento: *"esmagado desmaia rapido mas morre DEVAGAR (da tempo de
	/// alguem resgatar)"*.
	/// </summary>
	public const double DanoTeto = 3;

	/// <summary>
	/// `GRAVCRUSH_EXPLODE_R = 4`: a razao a partir da qual o corpo fica PRESO no chao -- e, se ja
	/// estiver em farrapos, se desfaz.
	/// </summary>
	public const double RazaoQuePrende = 4;

	/// <summary>
	/// `GRAVCRUSH_SLOW = 1`: o peso da lentidao MULTIPLICATIVA. Com 1, o dobro da maestria e metade
	/// da velocidade e o quadruplo e um quarto -- e a razao de ser multiplicativo esta escrita no
	/// proprio DM: *"o -2 flat antigo sumia no ganho dos personagens rapidos"*.
	/// </summary>
	public const double PesoDaLentidao = 1;
	// ==========================================================================================

	/// <summary>A gravidade que este corpo sente agora (planeta + maquina de gravidade).</summary>
	public static double Gravidade(Fighter f) => f.Planetgrav + f.gravmult;

	/// <summary>
	/// A RAZAO DE ESMAGAMENTO: `max(gravidade / max(maestria, 1), weight_ratio)`. 1 = no limite,
	/// 2 = o dobro do que o corpo aguenta.
	/// </summary>
	public static double Razao(Fighter f) =>
		Math.Max(Gravidade(f) / Math.Max(f.GravMastered, 1), f.weight_ratio);

	/// <summary>Acima do limite do corpo? (o `if(r > 1)` do `Grav_Handler`)</summary>
	public static bool Esmaga(Fighter f) => Razao(f) > 1;

	/// <summary>
	/// PRESO NO CHAO -- o `gravParalysis = 1` do DM (`Gravity.dm:66-67`), que la vira `mobTime = 0`
	/// no `movement handler.dm:132`.
	///
	/// Nao ha campo guardado pra isto de proposito: e uma pergunta sobre o estado ATUAL, e um bit
	/// guardado seria mais um "ligou e esqueceu de desligar" -- exatamente o que o proprio DM tem que
	/// desfazer a mao em `Grav_Gain` (`if(testgrav != 3) gravParalysis = 0`) e no `MajinSaga.dm:196`.
	///
	/// (2026-10-23) PRESO NAO E MAIS PARADO pro corpo que o jogador dirige: ele se ARRASTA a <see cref="FracaoDoRastejo"/> do
	/// passo (regra do dono, ver <see cref="PassoDoRastejo"/>). A IA continua presa como no DM.
	/// </summary>
	public static bool Prende(Fighter f) => Razao(f) >= RazaoQuePrende;

	/// <summary>
	/// QUEM MANDA NO ESMAGAMENTO: o PESO ou a GRAVIDADE? (`var/porpeso` do DM.)
	///
	/// So serve pra mensagem, e a mensagem e o sistema: "seu corpo range" sem dizer se a saida e
	/// tirar os pesos ou sair do planeta e um aviso que nao ensina nada.
	/// </summary>
	public static bool PorPeso(Fighter f) => f.weight_ratio > Gravidade(f) / Math.Max(f.GravMastered, 1);

	/// <summary>
	/// DANO POR SEGUNDO, quadratico no excesso e com teto:
	/// `min(GRAVCRUSH_DMG_BASE * excess * max(excess, 0.2), GRAVCRUSH_DMG_CAP)`.
	///
	/// **A defesa NAO divide isto**, e o DM registra por que: a formula antiga era
	/// `/(1 + Ephysdef*Ekidef)` e pra qualquer personagem forte o dano virava ~0 -- ou seja
	/// "gravidade nao fazia nada" justamente pra quem podia encarar gravidade alta.
	///
	/// O `max(excess, 0.2)` e um PISO no segundo fator, nao no primeiro: logo acima do limite o dano
	/// e linear e pequeno (razao 1,1 da 0,01/s), e so vira castigo de verdade acima do dobro.
	///
	/// (2026-10-28, o pedido 143) ACIMA DOS DEGRAUS DA GRAVIDADE o teto cai: a <see cref="RazaoQueDerruba"/> o dano e o
	/// <see cref="DanoDosTresX"/>, e acima da <see cref="RazaoQueNocauteia"/> o <see cref="DanoDosCincoX"/>. Abaixo deles, a conta do DM.
	///
	/// (2026-12-07, o pedido 311) E O NOVATO DE JOGADOR num chao de ate 10x (<see cref="AliviaONovato"/>) toma, da parte da GRAVIDADE, no
	/// maximo `GainKnobs.DanoMaximoDoNovato * (1 - maestria/gravidade)` -- `min(o de hoje, isso)`, sem os degraus --; a parte do PESO e a
	/// conta de sempre, e manda a maior das duas. <paramref name="deJogador"/>: o corpo e de jogador (`GameServer.EhJogador`; quem pergunta sabe).
	/// </summary>
	public static double DanoPorSegundo(Fighter f, bool deJogador)
	{
		double rg = RazaoDaGravidade(f);
		// (2026-12-07, o pedido 311) *"caso o jogador n tenha 10x masterizada ele n sofra tanto dano ao entrar nela"*
		if (AliviaONovato(f, deJogador))
			return Math.Max(Math.Min(DanoDasRazoes(rg, rg), GainKnobs.DanoMaximoDoNovato * (1 - 1 / rg)), DanoDasRazoes(1, f.weight_ratio));
		return DanoDasRazoes(rg, Razao(f));
	}

	/// <summary>
	/// O DANO POR SEGUNDO DE HOJE pela razao da gravidade (<paramref name="rg"/>: os degraus) e pela razao que manda (<paramref name="razao"/>:
	/// o pior entre a gravidade e o peso, a conta do DM). (2026-12-07, o pedido 311) Saiu do <see cref="DanoPorSegundo"/> sem mudar uma conta:
	/// o novato le a parte da gravidade (`rg, rg`) e a do peso (`1, weight_ratio`) separadas.
	/// </summary>
	private static double DanoDasRazoes(double rg, double razao)
	{
		if (rg > RazaoQueNocauteia) return DanoDosCincoX;
		if (rg >= RazaoQueDerruba) return DanoDosTresX;
		double excesso = razao - 1;
		if (excesso <= 0) return 0;
		return Math.Min(DanoBase * excesso * Math.Max(excesso, 0.2), DanoTeto);
	}

	// ============================ OS DEGRAUS DA GRAVIDADE ALTA (dono, 2026-10-28, o pedido 143) ============================
	// *"caso o personagem esteja em uma gravidade 3 vezes acima do cap dele, tome um dano MUITO alto ao ponto de quase morrer na hora uns
	// 5 segundos ate desmaiar, passou de 5x é insta KO e se ficar la mais tempo morre"* -- e, perguntado: *"se cair em qualquer
	// multiplicador e continuar levando dano sem sair da gravidade a tempo, uma hora morre"*, e acima de 5x, cinco segundos. So a
	// GRAVIDADE (a razao gravidade/maestria): o peso esmaga pela conta de sempre. O dano e por membro, sem defesa, e o membro vai a 100:
	//   * a 3x: 17/s -- no quinto segundo o nucleo cheio passa abaixo dos 20% e o corpo desmaia (85), e no sexto zera (morre);
	//   * acima de 5x: o nocaute e NA HORA (o `GameServer.TickDoEsmagamento`), e 20/s zera o corpo caido no quinto segundo.
	// E a gravidade MATA quem hoje entra em coma ou se desfaz em vez de morrer (o Majin, o Bio-Androide, o Meta, o Tsujin, o Yardrat) --
	// o dono: "Todas essas tambem". Ver `GameServer.EspalharDanoG3` (`mataQuemRegenera`).
	// (2026-12-07, o pedido 311) NUM CHAO DE ATE 10x OS DEGRAUS NAO VALEM PRO NOVATO DE JOGADOR: nem o nocaute na hora nem os 17/20 por
	// segundo -- o dano dele vai ao teto do `GainKnobs.DanoMaximoDoNovato` (ver `AliviaONovato`). Acima de 10x, no NPC e no peso, tudo como acima.
	// ======================================================================================================================

	/// <summary>A razao que derruba: a 3x a maestria, o dano de <see cref="DanoDosTresX"/> por segundo.</summary>
	public const double RazaoQueDerruba = 3;

	/// <summary>A razao que nocauteia NA HORA: acima de 5x a maestria.</summary>
	public const double RazaoQueNocauteia = 5;

	/// <summary>O dano por segundo a partir de 3x: desmaio no quinto segundo, morte no sexto.</summary>
	public const double DanoDosTresX = 17;

	/// <summary>O dano por segundo acima de 5x: o corpo caido (nocauteado na hora) zera no quinto segundo.</summary>
	public const double DanoDosCincoX = 20;

	/// <summary>A razao SO da gravidade (gravidade / maestria), sem o peso: e ela que os degraus leem.</summary>
	public static double RazaoDaGravidade(Fighter f) => Gravidade(f) / Math.Max(f.GravMastered, 1);

	/// <summary>
	/// Acima de 5x a maestria: o nocaute e na hora -- (2026-12-07, o pedido 311) menos no novato de jogador num chao de ate 10x
	/// (<see cref="AliviaONovato"/>), que so cai se o dano o derrubar.
	/// </summary>
	public static bool NocauteiaNaHora(Fighter f, bool deJogador) => !AliviaONovato(f, deJogador) && RazaoDaGravidade(f) > RazaoQueNocauteia;

	/// <summary>
	/// (2026-12-07, o pedido 311) O ALIVIO DO NOVATO: o corpo de JOGADOR (<paramref name="deJogador"/>: o mesmo `GameServer.EhJogador` que
	/// decide quem ganha maestria parado) esmagado pela GRAVIDADE (a razao dela acima de 1) num chao de ATE `GainKnobs.GravidadeDoNovato`
	/// (10x, o total: planeta mais maquina). E o "quem nao domina 10x, na gravidade de ate 10x": quem domina 10x nunca e esmagado ali, e
	/// acima de 10x nada muda. O dono: *"caso o jogador n tenha 10x masterizada ele n sofra tanto dano ao entrar nela, pq a galera ta levando
	/// HORAS pra masterizar 10x pq ficam morrendo"*. Leem: o <see cref="DanoPorSegundo"/>, o <see cref="NocauteiaNaHora"/> e o aviso do
	/// servidor (`GameServer.AvisarDoEsmagamento`). O NPC fica como estava (ele nao ganha maestria parado). A ficha nao sabe se e de jogador:
	/// quem pergunta diz. A razao acima de 1 nao muda numero nenhum (com ela em 1 ou menos a parte da gravidade ja e zero, e o aviso so
	/// pergunta de 4 pra cima): e ela que faz a pergunta dizer o que diz -- o corpo que a gravidade esmaga --, e nao tem mutante.
	/// </summary>
	public static bool AliviaONovato(Fighter f, bool deJogador) =>
		deJogador && Gravidade(f) <= GainKnobs.GravidadeDoNovato && RazaoDaGravidade(f) > 1;

	/// <summary>Dreno de folego por segundo: `stamina -= maxstamina * 0.002 * r`.</summary>
	public static double DrenoDeVigorPorSegundo(Fighter f) =>
		Esmaga(f) ? f.maxstamina * 0.002 * Razao(f) : 0;

	// =====================================================================
	// O PASSO
	// =====================================================================
	/// <summary>
	/// QUANTO DO PASSO SOBRA: o fator que multiplica o `SpeedStat`. 1 = passo cheio.
	///
	/// ============================ A TRADUCAO DO `mobTime`, E O QUE ELA CUSTA ============================
	/// O BYOND nao tem velocidade: ele tem um ACUMULADOR de tempo por tique (`mobTime`) e da um passo
	/// quando ele enche. As tres regras que este metodo porta sao escritas nesse acumulador:
	///
	///     mobTime += 0.3 + max(log(3.6, Epspeed), 0.1)          // o passo normal (:48-49)
	///     if(HP>0&&!undelayed) mobTime *= HP/100                // o corpo FERIDO (:55) -- o `fatorDeVida`
	///     if(weight > 1) mobTime -= weight * (1 / Espeed)       // o atraso do PESO (:56)
	///     if(mvcrush > 1) mobTime /= 1 + (mvcrush-1)*GRAVCRUSH_SLOW  // o esmagamento (:63)
	///     if(mobTime < 0.1) mobTime = 0.1                       // o piso (:70)
	///
	/// Aqui o movimento e px/s (`MoveRules.SpeedPx`), entao a traducao honesta e a RAZAO entre o
	/// acumulador com as penalidades e o acumulador sem elas -- e nao um numero novo inventado. A
	/// divisao do esmagamento atravessa a razao intacta (ela ja e multiplicativa); a subtracao do
	/// peso vira `(base - peso/Espeed) / base`, que e a MESMA fracao de passo que o BYOND perde.
	///
	/// O que se GANHA: um so numero (`SpeedStat`) carrega tudo, entao as duas pontas obedecem a mesma
	/// velocidade pelo mesmo campo -- sem cliente andando rapido e servidor corrigindo (o corpo
	/// tremendo, o defeito classico deste port).
	/// O que se PERDE: o `min(mobTime, MAXIMUM_TIME + OMEGA_RATE)` do DM, que corta o acumulador antes
	/// de dividir. Ele existe porque o `dash` do BYOND soma `0.5*Epspeed` (~55!) e a divisao sumiria
	/// no excedente descartado; numa razao normalizada nao ha excedente pra descartar, entao a
	/// divisao ja morde sempre -- que e exatamente o efeito que aquela linha existia pra garantir.
	/// ==============================================================================================
	///
	/// O PISO NAO E ZERO. `mobTime < 0.1 -> 0.1` e o "proxy nerf to fastboys" do DM, e aqui ele
	/// impede que o peso sozinho pare alguem: quem esta apenas carregado se ARRASTA. Parar de vez e
	/// outra regra, com outro gatilho e outra porta -- ver <see cref="Prende"/>.
	/// </summary>
	/// <param name="fatorDeVida">Quanto do acumulador sobra a um corpo ferido -- ver <see cref="AtrasoDoPeso"/>. 1 = inteiro.</param>
	public static double FatorDePasso(Fighter f, double fatorDeVida = 1) => AtrasoDoPeso(f, fatorDeVida) / Freio(f);

	/// <summary>
	/// A fracao do passo que sobra depois do PESO -- `(base - weight/Espeed) / base`, com o piso
	/// `0.1/base` do DM.
	///
	/// `weight` so passa de 1 com peso vestido (ver <see cref="Fighter.WeightTick"/>), e o teto dele
	/// e 8. Note que quem tem `Espeed` alto perde MENOS: no DM o atraso e dividido pela velocidade,
	/// entao treinar velocidade e o que devolve o passo a quem quer carregar muito -- e isso e o
	/// original, nao uma suavizada.
	/// </summary>
	/// <param name="fatorDeVida">
	/// O `mobTime *= HP/100` do corpo ferido (`movement handler.dm:55`), que no DM vem UMA LINHA ANTES do peso: e
	/// o acumulador ja encolhido que perde `weight/Espeed`. 1 = corpo inteiro (ou raca que nao manca). Quem decide
	/// o numero e o `DebuffsDeMembro.FatorDoPasso`; aqui ele so entra na ordem do original, e o piso de `0.1`
	/// (`:70`) vale pros dois juntos -- e ele que impede um corpo quase morto de parar de vez.
	/// </param>
	public static double AtrasoDoPeso(Fighter f, double fatorDeVida = 1)
	{
		if (f.weight <= 1 && fatorDeVida >= 1) return 1;

		double baseDoPasso = 0.3 + Math.Max(DmMath.Log(3.6, Math.Max(f.Epspeed, 1e-9)), 0.1);
		double sobra = baseDoPasso * Math.Clamp(fatorDeVida, 0, 1);
		if (f.weight > 1) sobra -= f.weight * (1 / Math.Max(f.Espeed, 0.1));
		double piso = 0.1;
		return Math.Max(sobra, piso) / baseDoPasso;
	}

	/// <summary>O divisor do esmagamento: `1 + (r-1) * GRAVCRUSH_SLOW`, e 1 (sem freio) abaixo do limite.</summary>
	public static double Freio(Fighter f)
	{
		double r = Razao(f);
		return r > 1 ? 1 + (r - 1) * PesoDaLentidao : 1;
	}

	// =====================================================================
	// O RASTEJO (dono, 2026-10-23)
	// =====================================================================
	/// <summary>
	/// QUANTO DO PASSO SOBRA A QUEM SO A GRAVIDADE SEGURA: um quarto. O dono (2026-10-23): *"personagem ao cair por gravidade ainda
	/// consiga se mover lentamente se arrastando"* -- e, perguntado, "1/4 da velocidade a pe", nos DOIS estados: quem DESMAIOU pela
	/// gravidade (ou pelo peso) se arrasta deitado, e quem esta PRESO de pe (<see cref="Prende"/>) anda. So o passo: nem corrida, nem
	/// voo, nem golpe novo. REGRA NOVA: no DM nao ha rastejar (o `gravParalysis` zera o `mobTime`, `movement handler.dm:132`).
	/// </summary>
	public const double FracaoDoRastejo = 0.25;

	/// <summary>
	/// O PASSO DE QUEM SE ARRASTA: um quarto do passo que o corpo daria andando SEM a gravidade. O que e do CORPO fica -- o atraso do
	/// peso vestido e o do ferimento (<see cref="AtrasoDoPeso"/>) --; o <see cref="Freio"/> do esmagamento SAI, e o quarto entra no
	/// lugar dele e nao por cima: por cima, a razao 4 daria 1/16. A conta: `AtrasoDoPeso(f, vida) * 0,25`. Na razao 4 ela e o mesmo
	/// `AtrasoDoPeso / 4` que o freio ja dava ali (o passo nao salta quando o corpo cruza a linha da prisao); acima de 4 o freio
	/// continuaria encolhendo (1/r) e o quarto nao.
	/// </summary>
	/// <param name="fatorDeVida">O mesmo do <see cref="FatorDePasso"/>: quanto do acumulador sobra ao corpo ferido. 1 = inteiro.</param>
	public static double PassoDoRastejo(Fighter f, double fatorDeVida = 1) =>
		AtrasoDoPeso(f, fatorDeVida) * FracaoDoRastejo / (RastejoComOFreioDeTeste ? Freio(f) : 1);

	/// <summary>
	/// DEFEITO INJETADO (bancada `--rastejoteste`): o freio do esmagamento volta a valer POR CIMA do quarto -- na razao 8 o passo seria
	/// 1/32, e nao 1/4. Lido pelo <see cref="PassoDoRastejo"/>. Falso em jogo, sempre.
	/// </summary>
	public static bool RastejoComOFreioDeTeste;

	// =====================================================================
	// O QUE A TELA MOSTRA
	// =====================================================================
	/// <summary>
	/// COMO O JOGADOR LE A RAZAO. Tres faixas, e elas sao as mesmas do painel do DM
	/// (`HtmlUI.dm:648-651`): dentro do limite, esmagando, esmagamento fatal.
	/// </summary>
	public static string Rotulo(Fighter f)
	{
		double r = Razao(f);
		if (r >= RazaoQuePrende) return "ESMAGAMENTO FATAL";
		if (r > 1) return "esmagando";
		return "dentro do limite";
	}
}
