namespace Jandirus.Core.Races;

/// <summary>
/// IDADE, AUGE E VELHICE -- o `Aging.dm` do original.
///
/// ============================ POR QUE ISTO NASCEU AGORA ============================
/// A idade existia no port como um numero de 1 a 200 que o jogador digitava e que NAO FAZIA NADA:
/// `Fighter.AgeDiv` era declarado com valor 1 e nunca era calculado, entao entrava na conta de BP
/// (`netBuff = deBuff * statusBuff * AgeDiv * ...`) como multiplicador neutro pra todo mundo. Um
/// Saiyajin de 8 anos e um de 800 tinham exatamente o mesmo poder, e a caixa de idade era enfeite.
///
/// O dono pediu "idade baseada no lifespan e peak age de cada raca", e as duas coisas existiam no
/// DM -- so nao tinham vindo.
/// ===================================================================================
///
/// ============================ O QUE O `Lifespan` DO PROTO NAO E ============================
/// `races.json` tem um campo `misc.Lifespan` (Human 1, Saiyan 2, Namekian 7, Icer 10, Kai 25), e a
/// tentacao e ler aquilo como anos ou como multiplicador de anos. NAO E: o proprio DM abandonou
/// esse caminho e deixou o aviso escrito (`Genetic_Datum.dm:227-229`) -- "a formula antiga
/// 60*Lifespan^2 dava idades sem controle; o stat Lifespan segue existindo so como legado".
///
/// Quem manda e a TABELA POR RACA abaixo (`race_peak_age`, Aging.dm:50-75). O campo do proto
/// continua no JSON porque outras contas o usam, mas ele nao entra em nada daqui.
/// ===========================================================================================
/// </summary>
public static class Envelhecimento
{
	/// <summary>
	/// A idade em que o corpo para de crescer e passa a so se manter. `InclineAge` do DM
	/// (`mobvars.dm`), igual pra todas as racas: antes disso o personagem ainda esta virando gente.
	/// </summary>
	public const double IdadeAdulta = 25;

	/// <summary>
	/// De quanto o tempo de vida passa do auge. `Aging.dm:45-47`: "LIFESPAN = peak * 1.5". (2026-12-02, o pedido 281) O lifespan
	/// deixou de ser a morte certa do DM (o `Body` que zerava): e dali que comeca o sorteio de hora em hora
	/// (<see cref="ChanceDeMorrerDeVelhice"/>) e o peso no poder (<see cref="PoderNoFimDaVida"/>).
	/// </summary>
	public const double VidaAlemDoAuge = 1.5;

	// =====================================================================
	// A VELHICE DO PEDIDO 281 (dono, 2026-12-02)
	// =====================================================================
	// *"faca com q o personagem envelheca 1 ano a cada 6h ingame apos a criacao (envelhece mesmo offline)"*, *"quando ele atinge a idade de
	// lifespan ... a cada 1 hora no jogo, o server vai checar se ele vai morrer pela idade, ao atingir o lifespan ele so tem 10% de chance
	// de morrer, mas a cada 1 ano a mais essa chance sobe 5%"*, *"ao sair da idade apice, os ganhos de bp caem, porem ele ganha um desconto
	// em todos os custos de ki"* e *"um debuff no bp ... tendo o limite em 90% de debuff (x0.1 no bp)"*. As horas sao de RELOGIO de verdade
	// (UTC), nao do relogio do jogo. Cada numero mora aqui, e so aqui.
	//
	// (2026-12-03, o pedido 282) A QUEDA DE PODER PELA IDADE FOI REFEITA. O dono: *"apos passar a idade auge, o poder vai caindo lentamente a
	// cada ano do personagem, ate ele atingir a idade de lifespan, entao o humano por exemplo com 50 anos ele ainda teria 100% (1x) do bp
	// maximo dele, durante esses 25 anos ate o lifespan ele vai perdendo 0,4% ate chegar em perder 10% (0,9x) do bp maximo, ao qual seria
	// justamente na idade do lifespan (outras racas teriam quedas diferentes pq depende da distancia entre o auge pro lifespan ja q ele tem
	// q cair 10% entre essa diferenca, oq falei de 0,4% e pro caso do humano) ao atingir o lifespan ai comeca a usar a funcao nova q fizemos
	// q vai perdendo 5% ao ano"*. Do auge ao lifespan uma linha reta de 1 a 0,90 (`PoderDaVelhice`); do lifespan em diante o peso do 281
	// (`PoderNoFimDaVida`), sem mudar. A curva antiga de declinio do DM (o velho descendo ate 0,75, em `DivisorDeIdade`) saiu.

	/// <summary>(2026-12-02, o pedido 281) Um ano de idade a cada 6 horas de relogio de verdade, com o personagem dentro ou fora do jogo.</summary>
	public const long MsPorAno = 6L * 60 * 60 * 1000;

	/// <summary>
	/// (2026-12-02, o pedido 281) O "mes" da idade -- o decimo de ano que `ServerPlayer.MesesDaIdade` ja guardava (0 a 9) -- em relogio de
	/// verdade: 36 minutos.
	/// </summary>
	public const long MsPorMes = MsPorAno / World.Calendario.MesesPorAno;

	/// <summary>(2026-12-02, o pedido 281) De quanto em quanto tempo NO JOGO quem chegou ao fim da vida e sorteado: uma hora de relogio.</summary>
	public const long MsEntreSorteios = 60L * 60 * 1000;

	/// <summary>
	/// (2026-12-02, o pedido 281) O MAIOR PASSO que o relogio do sorteio aceita de uma vez: um minuto. O tique que o conta roda a 5 Hz; um
	/// passo maior que isto e o servidor PARADO (o PC do anfitriao que dormiu, o processo suspenso), e servidor parado nao e tempo no jogo
	/// -- sem o teto, a volta dele sortearia de uma vez todas as horas que passou dormindo.
	/// </summary>
	public const long MaiorPassoDoSorteioMs = 60L * 1000;

	/// <summary>(2026-12-02, o pedido 281) A chance de morrer em cada sorteio no ano em que chega ao lifespan: *"so tem 10% de chance"*.</summary>
	public const double ChanceNoFimDaVida = 0.10;

	/// <summary>(2026-12-02, o pedido 281) Quanto a chance sobe por ano inteiro alem do lifespan: *"a cada 1 ano a mais essa chance sobe 5%"*.</summary>
	public const double ChancePorAnoAlem = 0.05;

	/// <summary>
	/// (2026-12-02, o pedido 281) O peso no poder no ano em que chega ao lifespan (10% a menos), e quanto ele sobe por ano inteiro alem
	/// (*"tb vai subindo com cada ano acima do lifespan"* -- o mesmo passo da chance, leitura de quem desenhou, a confirmar com o dono).
	/// (2026-12-03, o pedido 282) Os 10% sao tambem o TOTAL que a queda lenta entre o auge e o lifespan alcanca no lifespan (*"ate chegar em
	/// perder 10% (0,9x) do bp maximo"*): repartidos pelos anos da raca (<see cref="QuedaPorAnoNoDeclinio"/>), as duas pontas se encontram.
	/// </summary>
	public const double DebuffNoFimDaVida = 0.10;
	public const double DebuffPorAnoAlem = 0.05;

	/// <summary>
	/// (2026-12-02, o pedido 281) O MENOR poder que a idade deixa: *"tendo o limite em 90% de debuff (x0.1 no bp)"*. (2026-12-03, o pedido
	/// 282) Mora dentro do <see cref="PoderNoFimDaVida"/>: so ele desce tanto, e a velhice nao se multiplica mais por outra curva.
	/// </summary>
	public const double PisoDoPoderNaVelhice = 0.10;

	/// <summary>(2026-12-02, o pedido 281) Os ganhos de BP de quem passou do auge: *"os ganhos de bp caem"* -- 25% a menos (a confirmar).</summary>
	public const double GanhoDepoisDoAuge = 0.75;

	/// <summary>
	/// (2026-12-02, o pedido 281) Todo custo de Ki de quem passou do auge: *"um desconto em todos os custos de ki, pra demonstrar sabedoria
	/// da idade"* -- 25% a menos (a confirmar).
	/// </summary>
	public const double KiDepoisDoAuge = 0.75;

	/// <summary>
	/// O AUGE DE CADA RACA, em anos. Tabela literal do `race_peak_age` (Aging.dm:50-75).
	///
	/// E a idade em que o declinio COMECA (o `DeclineAge`), nao a idade da morte -- e tambem o teto
	/// que a criacao de personagem oferece, que e o que o dono pediu.
	///
	/// ZERO QUER DIZER IMORTAL, e nao "auge aos zero anos": o Majin nao envelhece
	/// (`biologicallyimmortal = 1` no DM). Ver <see cref="NaoEnvelhece"/>.
	///
	/// A raca do Freeza se chama "Frost Demon". "Icer" ainda responde: e a chave dos saves de antes.
	/// </summary>
	public static double AugeDaRaca(string raca) => raca switch
	{
		"Human" => 50,
		"Saiyan" or "Legendary Saiyan" => 80,
		"Half-Saiyan" or "Halfbreed" or "Half-Breed" => 70,
		"Quarter-Saiyan" => 60,
		"Frost Demon" or "Icer" => 2000,
		"Majin" => 0,                       // nao envelhece
		"Namekian" => 200,
		"Android" => 200,
		"Kai" => 75000,
		"Demon" => 75000,
		"Demigod" => 10000,
		"Makyo" => 5000,
		"Gray" => 300,
		"Yardrat" => 150,
		"Tsujin" => 130,
		"Kanassa" or "Kanassa-Jin" => 120,
		"Alien" => 100,
		"Shapeshifter" => 100,
		"Heran" => 90,
		"Arlian" => 40,
		"Saibaman" or "Saibamen" => 10,
		"SpiritDoll" or "Spirit Doll" => 200,
		"Meta" => 200,
		_ => 100,
	};

	/// <summary>Esta raca e biologicamente imortal? (auge zero = Majin, que nunca declina.)</summary>
	public static bool NaoEnvelhece(string raca) => AugeDaRaca(raca) <= 0;

	/// <summary>
	/// O LIFESPAN desta raca, em anos: auge vezes <see cref="VidaAlemDoAuge"/>. Zero para quem nao envelhece.
	/// (2026-12-02, o pedido 281) Nao e mais a idade da morte certa: e onde comecam o sorteio e o peso no poder.
	/// </summary>
	public static double TempoDeVida(string raca)
	{
		double auge = AugeDaRaca(raca);
		return auge <= 0 ? 0 : auge * VidaAlemDoAuge;
	}

	/// <summary>
	/// (2026-12-22, o pedido 481) O CORPO E DE CRIANCA OU ADOLESCENTE, antes de completar a <see cref="IdadeDeAdulto"/> da raca. Muda o desenho e,
	/// desde o pedido 482, o tamanho (<see cref="Tamanhos"/>); o alcance e a colisao nao perguntam isto. Quem nao tem a folha de jovem conserva a
	/// de adulto (`PaletaCorpo481.TemJovem`).
	/// </summary>
	public static bool CorpoJovem(string raca, double idade) => idade < IdadeDeAdulto(raca);

	/// <summary>
	/// (2026-12-23, o pedido 482) A IDADE EM QUE O CORPO VIRA ADULTO, por raca. O dono: *"Personagens saiyajins q tem idade entre 0-15 anos vao ter
	/// o sprite de crianca / adolescente, humanos de 0-18, namek 0-3, majins nunca ficam na forma de crianca / adolescente a nao ser q vire a pure
	/// form, bio androides sao o mesmo q majin"*. Zero = a idade nao muda o corpo: o Majin e o Bio nascem crescidos, e o Makyo so tem o de crianca
	/// (<see cref="Appearance.PaletaCorpo481.SoDeCrianca"/>). O bicho e a maquina nao estao na lista. As outras racas sao a proposta que foi ao dono
	/// no mesmo dia.
	/// </summary>
	public static int IdadeDeAdulto(string raca) => raca switch
	{
		"Saiyan" or "Legendary Saiyan" or "Halfbreed" or "Half-Saiyan" or "Half-Breed" or "Quarter-Saiyan" => 15,
		"Namekian" => 3,
		"Human" or "Demigod" or "Tsujin" or "Heran" or "Shapeshifter" or "Meta" or "Yardrat" or "Alien" or "Arlian" or "Kanassa" or "Kanassa-Jin"
			or "Gray" or "Kai" or "Demon" or "SpiritDoll" or "Spirit Doll" => MaioridadeDoCorpo,
		_ => 0,   // Majin, BioAndroid, Android, Frost Demon, Saibaman, Makyo
	};

	/// <summary>A maior idade da tabela: com ela ninguem mais e jovem.</summary>
	public const int MaioridadeDoCorpo = 18;

	/// <summary>
	/// O TETO DA CAIXA DE IDADE NA CRIACAO -- o `agemax` do formulario (CreationUI.dm:126).
	///
	/// E o AUGE, e nao o tempo de vida: o original nao deixa ninguem nascer ja em declinio, e faz
	/// sentido -- comecar velho seria escolher um personagem que so piora. Quem nao envelhece cai
	/// no mesmo 130 que o DM usa como teto de seguranca quando nao ha auge.
	/// </summary>
	public static int IdadeMaximaNaCriacao(string raca)
	{
		double auge = AugeDaRaca(raca);
		return auge > 1 ? (int)Math.Round(auge) : 130;
	}

	/// <summary>
	/// O DIVISOR DE PODER POR IDADE -- o `AgeDiv` que entra no `netBuff` (Stats.dm:230-255).
	///
	/// ============================ A CURVA DA CRIANCA ============================
	/// Ha duas faixas da vida aqui:
	///
	///   * CRIANCA (ate a idade adulta, o menor entre 25 e o auge): a razao e `idade / adulta`,
	///     entao ela sobe de 0 a 1 conforme o corpo cresce.
	///   * ADULTO (dali em diante): a razao e exatamente 1.
	///
	/// A formula `(-0,5r + 2)(0,5r + 1) - 1,25` transforma essa razao no multiplicador. Em r = 1
	/// ela vale 1 exatamente ((1,5)(1,5) - 1,25), e e por isso que o adulto nao sente nada e a
	/// emenda nao tem degrau. Em r = 0 ela vale 0,75: o recem-nascido bate com 3/4 do poder que o
	/// BP dele diria.
	///
	/// (2026-12-03, o pedido 282) O DM tinha uma terceira faixa, a do VELHO (razao `auge / idade`
	/// depois do auge, descendo ate 0,75), e ela SAIU daqui: o dono refez a queda de poder pela
	/// idade (*"Reformule essa equacao antiga e a nova tambem"*). A velhice inteira mora agora em
	/// <see cref="PoderDaVelhice"/> -- 1 ate o auge, linha reta ate 0,90 no lifespan, e dali o peso
	/// do <see cref="PoderNoFimDaVida"/> --, e o <see cref="PoderDaIdade"/> multiplica as duas.
	///
	/// O DM tem um `if(tmpdeclinediv != 1)` em volta da atribuicao. Ele nao muda resultado nenhum
	/// (a formula ja devolve 1 nesse ponto) -- e desvio pra pular conta, e aqui nao vale a pena.
	/// =========================================================================================
	/// </summary>
	public static double DivisorDeIdade(string raca, double idade)
	{
		if (NaoEnvelhece(raca)) return 1;

		double auge = AugeDaRaca(raca);
		// (2026-12-02, o pedido 281) A RACA QUE CHEGA AO AUGE ANTES DOS 25 (so o Saibaman: auge 10) ESTA CRESCIDA NO AUGE: a regua do
		// crescimento e o menor dos dois. Com os 25 de todo mundo ela nunca valia 1 em vida (0,91 no auge, e o jogador nao nasce depois
		// dele), e o NPC e o companheiro, que nasciam com 25 pra valer 1, estariam dez anos alem do lifespan dela (15) pela regra nova.
		// Eles passaram a nascer no auge (`NoMaximoOAuge`) e continuam valendo 1.
		double adulta = Math.Min(IdadeAdulta, auge);
		double razao = idade <= adulta ? idade / adulta : 1;

		return (-0.5 * razao + 2) * (0.5 * razao + 1) - 1.25;
	}

	// =====================================================================
	// AS PERGUNTAS DA VELHICE (2026-12-02, o pedido 281) -- todas DERIVADAS da idade, nada guardado: qualquer coisa que ponha a idade de
	// volta abaixo do auge (a juventude das Esferas, o Restore_Youth, o admin) desfaz tudo de uma vez. A raca imortal (auge 0) nunca
	// passa de nada.
	// =====================================================================

	/// <summary>
	/// (2026-12-02, o pedido 281) SAIU DO APICE? -- *"quando personagem ... sai do apice de idade dele (a depender da raca, como saiyajin q o
	/// apice sai dps dos 80)"*: aos 80 o Saiyajin ainda esta no auge, aos 81 saiu. O `>` estrito tambem deixa de fora o NPC sorteado
	/// no auge exato (`SorteioDeNpc`, que sorteia ate o auge inclusive). E a porta do cabelo branco, do ganho menor e do Ki mais barato.
	/// </summary>
	public static bool PassouDoAuge(string raca, double idade) => !NaoEnvelhece(raca) && idade > AugeDaRaca(raca);

	/// <summary>
	/// (2026-12-02, o pedido 281) A IDADE, MAS NUNCA ALEM DO AUGE da raca (a imortal fica como esta). E o teto da juventude e da idade de
	/// fabrica (o NPC sorteado, o companheiro): o Saibaman tem auge 10 e lifespan 15, e os 25 de adulto o poriam dez anos alem da vida --
	/// a 40% do poder (o peso do lifespan dez anos alem: 1 - (0,10 + 10 x 0,05); desde 2026-12-03, o pedido 282, sem a curva antiga que o
	/// levava a 36%). E tambem como o morto conta a idade no poder (<see cref="PoderDaIdade"/>).
	/// </summary>
	public static double NoMaximoOAuge(string raca, double idade) => NaoEnvelhece(raca) ? idade : Math.Min(idade, AugeDaRaca(raca));

	/// <summary>(2026-12-02, o pedido 281) CHEGOU AO LIFESPAN? -- *"quando ele atinge a idade de lifespan"*: idade >= <see cref="TempoDeVida"/>.</summary>
	public static bool ChegouAoFimDaVida(string raca, double idade) => !NaoEnvelhece(raca) && idade >= TempoDeVida(raca);

	/// <summary>(2026-12-02, o pedido 281) Quantos anos INTEIROS ele ja passou do lifespan (zero no proprio ano em que chega, e abaixo dele).</summary>
	public static int AnosAlemDaVida(string raca, double idade) =>
		ChegouAoFimDaVida(raca, idade) ? (int)Math.Floor(idade - TempoDeVida(raca)) : 0;

	/// <summary>
	/// (2026-12-02, o pedido 281) A CHANCE DE MORRER EM CADA SORTEIO DE HORA EM HORA: 10% no lifespan, mais 5% por ano inteiro alem, ate
	/// 100% (o lifespan + 18). Zero abaixo do lifespan. Substitui a morte CERTA do DM (o `Body < 0.1` em auge x 1,5).
	/// </summary>
	public static double ChanceDeMorrerDeVelhice(string raca, double idade) =>
		ChegouAoFimDaVida(raca, idade) ? Math.Min(1, ChanceNoFimDaVida + ChancePorAnoAlem * AnosAlemDaVida(raca, idade)) : 0;

	/// <summary>
	/// (2026-12-02, o pedido 281) O PESO DO LIFESPAN NO PODER: x0,90 no ano em que chega, 5% a menos por ano inteiro alem, e nunca abaixo
	/// de x0,10 (*"tendo o limite em 90% de debuff"*). 1 abaixo do lifespan.
	/// </summary>
	public static double PoderNoFimDaVida(string raca, double idade) =>
		ChegouAoFimDaVida(raca, idade)
			? Math.Max(PisoDoPoderNaVelhice, 1 - (DebuffNoFimDaVida + DebuffPorAnoAlem * AnosAlemDaVida(raca, idade)))
			: 1;

	/// <summary>
	/// (2026-12-03, o pedido 282) QUANTO A RACA PERDE DE PODER POR ANO entre o auge e o lifespan: os 10% do lifespan
	/// (<see cref="DebuffNoFimDaVida"/>) repartidos pela distancia entre os dois -- *"outras racas teriam quedas diferentes pq depende da
	/// distancia entre o auge pro lifespan"*. Humano (50/75) 0,004 (os *"0,4%"* do dono), Saiyajin (80/120) 0,0025, Saibaman (10/15) 0,02.
	/// Zero pra raca imortal.
	/// </summary>
	public static double QuedaPorAnoNoDeclinio(string raca) =>
		NaoEnvelhece(raca) ? 0 : DebuffNoFimDaVida / (TempoDeVida(raca) - AugeDaRaca(raca));

	/// <summary>
	/// (2026-12-03, o pedido 282) A VELHICE NO PODER, inteira: 1 ate o auge (inclusive); DEPOIS do auge e antes do lifespan uma linha reta
	/// de 1 a 0,90 (*"vai caindo lentamente a cada ano do personagem, ate ele atingir a idade de lifespan"* -- Humano de 60: 0,96); do
	/// lifespan em diante o <see cref="PoderNoFimDaVida"/> (*"ai comeca a usar a funcao nova q fizemos q vai perdendo 5% ao ano"*). As duas
	/// pontas se encontram em 0,90: o Humano de 74 vale 0,904 e o de 75, 0,90. 1 pra raca imortal.
	/// </summary>
	public static double PoderDaVelhice(string raca, double idade)
	{
		if (!PassouDoAuge(raca, idade)) return 1;
		if (ChegouAoFimDaVida(raca, idade)) return PoderNoFimDaVida(raca, idade);
		return 1 - QuedaPorAnoNoDeclinio(raca) * (idade - AugeDaRaca(raca));
	}

	/// <summary>(2026-12-02, o pedido 281) O multiplicador dos ganhos de BP pela idade: <see cref="GanhoDepoisDoAuge"/> depois do auge, 1 antes.</summary>
	public static double GanhoDaIdade(string raca, double idade) => PassouDoAuge(raca, idade) ? GanhoDepoisDoAuge : 1;

	/// <summary>(2026-12-02, o pedido 281) O multiplicador de todo custo de Ki pela idade: <see cref="KiDepoisDoAuge"/> depois do auge, 1 antes.</summary>
	public static double KiDaIdade(string raca, double idade) => PassouDoAuge(raca, idade) ? KiDepoisDoAuge : 1;

	/// <summary>
	/// (2026-12-02, o pedido 281) O EFEITO INTEIRO DA IDADE NO PODER -- o `Fighter.AgeDiv`. (2026-12-03, o pedido 282) A curva da crianca
	/// (<see cref="DivisorDeIdade"/>, que sobe ate a idade adulta e dali vale 1) vezes a velhice (<see cref="PoderDaVelhice"/>, que vale 1
	/// ate o auge e dali desce). As duas nunca se sobrepoem -- a idade adulta e no maximo o auge (o Saibaman, crescido aos 10, passa do auge
	/// aos 11) --, entao o produto e sempre uma delas e o resto 1: nao ha piso aqui (o de x0,10 mora no <see cref="PoderNoFimDaVida"/>) nem
	/// pergunta pela raca imortal (as duas ja devolvem 1 pra ela). Humano: 18 -> 0,9804; 60 -> 0,96; 75 -> 0,90; 76 -> 0,85; 91 -> 0,10.
	///
	/// O MORTO PERDE OS DEBUFFS DA VELHICE (*"enquanto morto ele perde os debuffs de idade"*): pra ele a idade conta no maximo como o auge,
	/// o que tira a velhice inteira de uma vez. O crescimento da crianca continua valendo pro morto -- nao e velhice.
	/// </summary>
	public static double PoderDaIdade(string raca, double idade, bool morto)
	{
		if (morto) idade = NoMaximoOAuge(raca, idade);
		return DivisorDeIdade(raca, idade) * PoderDaVelhice(raca, idade);
	}

	/// <summary>
	/// COMO O JOGADOR LE A PROPRIA IDADE. Serve a criacao (que precisa explicar o teto) e a ficha. (2026-12-02, o pedido 281) O declinio
	/// comeca DEPOIS do auge (<see cref="PassouDoAuge"/>), e o lifespan ganhou a fase dele.
	/// </summary>
	public static string Fase(string raca, double idade)
	{
		if (NaoEnvelhece(raca)) return "não envelhece";
		// (o fim da vida e o declinio vem ANTES do crescimento: o Saibaman passa do auge aos 11 e chega ao lifespan aos 15)
		if (ChegouAoFimDaVida(raca, idade)) return "no fim da vida";
		if (PassouDoAuge(raca, idade)) return "em declínio";
		return idade <= IdadeAdulta && idade < AugeDaRaca(raca) ? "ainda crescendo" : "no auge";
	}

	// =====================================================================
	// O RELOGIO DA IDADE (2026-12-02, o pedido 281)
	// =====================================================================
	/// <summary>
	/// (2026-12-02, o pedido 281) QUANTOS MESES DE IDADE (36 min cada, <see cref="MsPorMes"/>) correram desde o instante ja contado ate
	/// agora, em ms de relogio UTC. O relogio que volta nao desenvelhece ninguem: zero. O resto do mes fica com quem chama (o carimbo anda
	/// so os meses inteiros).
	/// </summary>
	public static long MesesCorridos(long contadoAteMs, long agoraMs) => agoraMs <= contadoAteMs ? 0 : (agoraMs - contadoAteMs) / MsPorMes;

	/// <summary>(2026-12-23, o pedido 482) A idade por extenso: a crianca de um ano nao tem "1 anos".</summary>
	public static string Anos(int idade) => idade == 1 ? "1 ano" : $"{idade} anos";

	/// <summary>(2026-12-23, o pedido 482) A idade a que se volta: "a 1 ano", "aos 25 anos".</summary>
	public static string AosAnos(int idade) => idade == 1 ? "a 1 ano" : $"aos {idade} anos";

	/// <summary>
	/// MESES DE IDADE A MAIS: os do relogio, e os de fora dele -- o `Age += 0.1` do Growth Spurt do Saibaman e do Toque do Tempo
	/// (`saibaman.dm`), que e exatamente um mes. Dez meses viram um ano.
	/// </summary>
	public static (int Idade, int Meses, int AnosFechados) MaisMeses(int idade, int meses, long quantos)
	{
		long total = Math.Max(0, meses) + Math.Max(0, quantos);
		int anos = (int)(total / World.Calendario.MesesPorAno);
		return (idade + anos, (int)(total % World.Calendario.MesesPorAno), anos);
	}
}
