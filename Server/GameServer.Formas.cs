using Godot;
using Jandirus.Core.Forms;
using Jandirus.Net;
using LiteNetLib;
using LiteNetLib.Utils;

namespace Jandirus.Server;

/// <summary>
/// TRANSFORMACOES, LADO DO SERVIDOR.
///
/// Aqui e onde o multiplicador da forma vira poder de verdade: o <c>Fighter.ssjBuff</c> ja existia
/// no port da Etapa 3b (ele alimenta `formBuff` e o `tempBP *= BPBoost * formBuff` do
/// `powerlevel()`), e o que faltava era alguem escrever nele. Quem escreve e este arquivo, e so
/// ele -- o cliente nunca manda multiplicador nenhum, so pede "subir" ou "descer".
///
/// O CICLO DE UMA FORMA, por tick:
///   1. cobra o Ki (fracao do MaxKi por segundo, ver <see cref="Catalogo.DrenoPorSegundo"/>);
///   2. sobe a maestria (so se ganha DENTRO da forma -- e o unico eixo que nao se compra);
///   3. recalcula o multiplicador (maestria muda ele em degraus, ao vivo);
///   4. se o Ki acabou, DERRUBA pra base.
/// </summary>
public partial class GameServer
{
	/// <summary>
	/// QUEM E ESTE PERSONAGEM PARA O CATALOGO -- e o funil UNICO dos gates.
	///
	/// ============================ POR QUE UM PERFIL E NAO SEIS PARAMETROS ============================
	/// Antes do rework o gate perguntava duas coisas (BP e maestria) e o resto era `if` de raca
	/// espalhado. Com nove linhas de transformacao seriam nove condicoes em cada um dos tres lugares
	/// que decidem forma (subir, DirectSSJ do admin, aba Formas do cliente) -- e o jeito de errar e
	/// classico: acrescentar a linha nova em dois dos tres e passar meses sem notar o terceiro.
	///
	/// Com o perfil, quem sabe responder "de quem e esta linha" e o <see cref="Catalogo"/>, uma vez.
	/// ============================================================================================
	/// </summary>
	private static PerfilDeFormas Perfil(ServerPlayer pl) => new(
		Raca: pl.Race,
		Classe: pl.Ficha.Class,
		Linhagem: pl.Ficha.SaiyanLineage,
		Diluido: SangueDiluido(pl),

		// `legendary` no DM e a CLASSE do Saiyajin (Birth.RollClass a sorteia do spread). O
		// "Legendary Primal Saiyan" NAO entra aqui de proposito: ele tem ladder proprio, e o
		// Catalogo desempata pela classe exata.
		Legendary: pl.Ficha.Class.Contains("Legendary", StringComparison.OrdinalIgnoreCase)
				   && !pl.Ficha.Class.Contains("Primal", StringComparison.OrdinalIgnoreCase),

		// `stathalfbreed.dm:73`: `if(Class == "Future Lineage") FutureLineage = 1`. E classe de
		// meio-Saiyajin, nao linhagem de Saiyajin puro -- por isso le o Class e nao o SaiyanLineage.
		Futuro: pl.Ficha.Class.Equals("Future Lineage", StringComparison.OrdinalIgnoreCase),

		// -1 = NAO DESPERTOU. O zero seria "despertou com 0% de maestria", que e outra coisa: o SSG
		// pede exatamente 0%, entao confundir os dois daria a forma divina pra quem nunca a viu.
		// (2026-10-29, o pedido 163) ...e o ritual dos cinco Saiyajins empresta o 0% enquanto dura: o SSG, e so ele, abre -- ver `GameServer.GodKi.cs`
		GodKi: pl.Ficha.godki is { awakened: true } g ? g.mastery : pl.RitualDeusAte > 0 ? 0 : -1,
		// AS DUAS ENERGIAS SAO A **REAL**, e nao a atual: o catalogo pergunta "esta forma esta
		// destravada?", e destravar e permanente. A precisao atual escala BONUS, nao abre portas --
		// senao a forma cairia sozinha quando a energia drenasse no meio da luta.
		EnergiaUe: pl.PoderDaDestruicao.Aprendida ? pl.PoderDaDestruicao.Real : 0,
		ProficienciaUi: pl.UltraInstinct.Aprendida ? pl.UltraInstinct.Real : 0,

		// A UNICA LINHA DESTE PERFIL QUE OLHA O RELOGIO -- e o oposto das duas de cima: as duas
		// energias sao a REAL porque destravar e permanente, e a raiva e um INSTANTE que expira.
		// Derivada do prazo e nao de um campo guardado: um campo precisaria de alguem pra apaga-lo,
		// e o alguem seria um tick -- que e onde uma raiva esquecida ficaria acesa pra sempre.
		// Passado o prazo, isto ja e `Nenhuma` sem ninguem fazer nada.
		Raiva: NivelDaRaivaDe(pl),

		// ============================ AS FLAGS QUE AS SKILLS ESCREVERAM NESTE CORPO ============================
		// O quarto canal do `EfeitosDeSkill` -- ATRIBUICAO -- ja depositava tudo aqui e **ninguem lia**:
		// `Fighter.FlagsDeSkill` guarda ate os nomes que o `Fighter` nao tem como campo, e `snamek` e
		// `hasayyform` sao exatamente esses dois. Ver `FormaDef.PedeFlag`.
		//
		// PASSA-SE O DICIONARIO INTEIRO e nao dois booleanos, e a razao e a mesma do perfil existir: a
		// proxima forma comprada nao vai precisar de campo novo aqui. E ele e o objeto VIVO do lutador
		// -- `Aplicar` o TROCA por um novo a cada recalculo em vez de mutar o antigo (`EfeitosDeSkill`,
		// ultima linha), entao o perfil nao guarda referencia pra nada que mude debaixo dele.
		// ====================================================================================================
		FlagsDeSkill: pl.Ficha.FlagsDeSkill,

		// O DEGRAU DO BIO-ANDROIDE -- a metade "forma perfeita" do gate da Super Perfeita. Zero pra
		// todo mundo que nao saiu de um tanque, que e o lado seguro (ver `PerfilDeFormas.EstagioBio`).
		EstagioBio: pl.Ficha.bio_stage,
		// (2026-10-17) E O MARCO DELE: as divinas do bio valem o absoluto delas sobre o degrau que ja mora no BP base -- `FormaDef.SobreOImperfeito`.
		MarcoBio: pl.Ficha.bio_marco,
		// (2026-10-17) A LARVA ESTA SELADA: nenhuma forma por cima da carapaca (`EstadoDeForma.Avaliar`).
		EmLarva: Jandirus.Core.Races.BioAndroids.EmLarva(pl.Ficha),
		// (2026-12-06, o pedido 301) E O MACACO GIGANTE TAMBEM: de fera nao se sobe a escada (`EstadoDeForma.Avaliar`).
		EmFera: pl.Oozaru != FormaOozaru.Nao,

		// E O BYPASS DE SUPER SAIYAJIN. Ele nao e "tem sangue Saiyajin": e o `canSSJ` do DM, que hoje
		// so o bio nascido de DNA Saiyajin recebe. Um Saiyajin de verdade continua entrando pela
		// raca, duas linhas acima do consumidor disto.
		CanSsj: pl.Ficha.canSSJ,

		// (2026-10-16) O REPOUSO QUE A SAGA DO CORRUPTED MAJIN IMPOE -- a Forma Pura, quando ela e o corpo dele. Ver
		// `ServerPlayer.PisoDoMajin` e `PerfilDeFormas.PisoProprio`.
		// (2026-10-22) ...OU O QUE O MOLDE DO CHEFE DECLARA -- o Freeza Mutante na forma base. Ver `RepousoDoMolde`.
		PisoProprio: !PuraSemPisoDeTeste && pl.PisoDoMajin is { Length: > 0 } puro ? puro : RepousoDoMolde(pl));

	/// <summary>
	/// (2026-10-22) O REPOUSO QUE O MOLDE DESTE CORPO IMPOE (`MoldeDeNpc.Repouso`), ou vazio. O dono: *"o boss freeza (namek e vegeta) a classe
	/// dele ta como frost demon sendo q deveria ser mutante e ele deveria usar as skills de mutante dele"* -- e, perguntado, o Mutante completo
	/// com a escada de chefe de hoje. O Mutante jogador NASCE na 1a supressao (0,25x, `Catalogo.PisoDaEscada`): sem o repouso do molde o
	/// Freeza lutaria com um quarto do BP que o degrau anuncia. Vale onde o repouso e perguntado -- o nascimento (`NascerNpc`), o recuo, o
	/// cadaver.
	/// </summary>
	private static string RepousoDoMolde(ServerPlayer pl) => ChefeNaSupressaoDeTeste ? "" : pl.Papel?.Molde.Repouso ?? "";

	/// <summary>
	/// DEFEITO INJETADO (`--iaraciaisteste`, familia A): o molde sem repouso -- o Freeza Mutante nasce na 1a supressao, como o Mutante jogador.
	/// Falso em jogo, sempre.
	/// </summary>
	internal static bool ChefeNaSupressaoDeTeste;

	/// <summary>
	/// EM QUE RAIVA ESTE CORPO ESTA -- a mais alta das duas janelas que ainda estiver aberta.
	///
	/// A ORDEM DOS DOIS `if` E A REGRA: a furia extrema vem primeiro porque ela SATISFAZ a comum
	/// (ver <see cref="NivelDeRaiva"/>). Invertidos, um corpo com as duas acesas se anunciaria
	/// `Comum` -- e quem acabou de ver um amigo morrer pagaria o agio da raiva comum pelo SSJ1, e
	/// ficaria sem o Beast.
	/// </summary>
	private static NivelDeRaiva NivelDaRaivaDe(ServerPlayer pl)
	{
		long agora = NowMs();
		if (pl.FuriaExtremaAte > agora) return NivelDeRaiva.Extrema;
		if (pl.RaivaComumAte > agora) return NivelDeRaiva.Comum;
		if (pl.IrritadoAte > agora) return NivelDeRaiva.Irritado;
		return NivelDeRaiva.Nenhuma;
	}

	/// <summary>
	/// QUANTO TEMPO A FOLGA INTEIRA DE RAIVA LEVARIA PRA ESCORRER -- 1600 segundos.
	///
	/// `Stats.dm:443` tira `((MaxAnger-100)/8000)` por volta do laco `mob/proc/Stats()`, e aquele
	/// laco dorme `sleep(sleep_tiem)` com `sleep_tiem = 2` (`Stats.dm:125` e `:511`), ou seja 0,2 s
	/// por volta -- **nao** e o `GlobalStats()` de `sleep(3)`. 8000 voltas x 0,2 s = 1600 s.
	///
	/// E E DE PROPOSITO QUE ISTO SEJA MUITO MAIOR QUE <see cref="SegundosDeRaiva"/>: no DM o
	/// gotejamento quase nao aparece (26,7 min contra 2 min de prazo), e quem realmente derruba a
	/// raiva e o `rageExpire`. Portar so o gotejamento e esquecer o prazo daria uma raiva que dura
	/// meia hora; portar so o prazo e esquecer o gotejamento daria um degrau perfeitamente reto que
	/// cai de 2x pra 1x sem aviso. Os dois estao aqui, e o prazo continua mandando.
	/// </summary>
	private const double SegundosDeGotejamento = 1600;

	/// <summary>
	/// ============================ A RAIVA COMO **NUMERO** -- E ELA E DERIVADA DAS JANELAS ============================
	/// <see cref="NivelDaRaivaDe"/> devolve o DEGRAU (quem pode virar o que); isto devolve a
	/// MAGNITUDE (quanto de poder a raiva vale), que e o `Anger` do DM e a unica entrada do
	/// `angerBuff` (`Fighter.Power.cs:56`). As duas leem exatamente o mesmo estado -- as duas
	/// janelas --, e por isso nao ha como uma dizer "calmo" enquanto a outra da 2x.
	///
	/// ============================ POR QUE A SETA APONTA **DESTE** LADO ============================
	/// A pergunta que sobrou desta sessao foi: as janelas viram derivadas do `Anger`, ou o `Anger`
	/// vira derivado das janelas? Tem que ser este lado, por duas razoes que nao sao de gosto:
	///
	///   1. **O DEGRAU NAO CABE NUM NUMERO.** No DM `Do_Anger_Stuff(0)` e `Do_Anger_Stuff(1)`
	///      escrevem o MESMO `Anger = max(Anger, MaxAnger)` (`Murder.dm:112`) -- o que muda entre
	///      "vi um amigo cair" e "vi um amigo morrer" e a FONTE, nao a intensidade. Derivar o degrau
	///      de um limiar (`Anger >= X` = Extrema) seria reintroduzir a regua de cinco degraus do
	///      `Emotion` (`Stats.dm:445-449`), que e justamente o que o <see cref="NivelDeRaiva"/>
	///      substituiu a pedido do dono (dois degraus em vez de cinco humores, e cada forma cobra de
	///      cada um o seu preco -- ver <see cref="Catalogo.RaivaExigida"/>). Ou seja: derivar pro outro
	///      lado nao unificaria nada -- desfaria uma decisao ja tomada.
	///
	///   2. **O `Fighter` NAO TEM RELOGIO.** O Core nao conhece `NowMs()` nem o `ServerPlayer`. Um
	///      `Anger` autoritativo teria que ser BAIXADO por alguem, e esse alguem seria um tique --
	///      que e exatamente onde uma raiva esquecida fica acesa pra sempre. Foi por isso que a
	///      versao anterior deste arquivo se RECUSOU a escrever `Anger` (o paragrafo esta preservado
	///      no cabecalho do <see cref="AmigoAbatido"/>), e a recusa estava certa. O que mudou nao foi
	///      a coragem: e que agora o numero **nao e guardado** -- ele e recalculado do prazo. Uma
	///      janela vencida devolve 100 sem ninguem apagar nada, que e a mesma propriedade pela qual o
	///      <see cref="Perfil"/> ja lia o degrau do relogio.
	///
	/// FUNCAO PURA DO RELOGIO, e isso importa alem da elegancia: como o resultado nasce do PRAZO e
	/// nao de uma subtracao acumulada, chamar isto a 5 Hz, a 30 Hz ou duas vezes no mesmo quadro da
	/// o mesmo numero. Um decaimento por acumulacao (`Anger -= passo`) mudaria de velocidade com a
	/// cadencia de quem chama -- e este port ja pagou esse preco uma vez (ver a nota de unidade de
	/// tempo do `sleep(N)`).
	///
	/// ============================ E CADA JANELA VALE O NUMERO DO DEGRAU DELA (dono, 2026-10-11) ============================
	/// A seta continua apontando daqui pro numero; o que mudou e que os dois degraus deixaram de valer o
	/// mesmo. O dono: *"amigo quando e nocauteado vc n fica com o mais alto nivel de raiva, vc fica angry
	/// apenas, o very angry e so em morte e absorcao"*. A janela do nocaute rende o "Angry" do DM e a do
	/// luto rende o topo -- os dois numeros, e a divergencia declarada, moram em
	/// `Core.Combat.RaivaEmDegraus.Topo`. Daqui sai so o relogio.
	/// ==================================================================================================================
	/// </summary>
	private static double RaivaComoNumero(ServerPlayer pl)
	{
		long agora = NowMs();

		// A folga e `MaxAnger - 100` porque 100 e o piso (`Stats.dm:444`) e tambem o "1,0x" do
		// `angerBuff` -- raiva nenhuma nao e zero, e 100.
		double folga = Math.Max(0, pl.Ficha.MaxAnger - 100);

		double DaJanela(NivelDeRaiva grau, long ate)
		{
			// PRAZO VENCIDO = CALMA SECA, e nao um decaimento suave ate la. E literalmente
			// `Stats.dm:438-441`: `rageExpire = 0; Anger = 100`. O corte e do DM, e ele e o que impede
			// que "ver um amigo morrer" vire 2x de BP permanente -- o motivo pelo qual este sistema
			// ficou parado.
			if (ate <= agora) return 100;

			// E O GOTEJAMENTO POR CIMA (`Stats.dm:443`), contado do instante em que ESTA janela acendeu
			// e na mesma taxa pros dois degraus (la a queda e `(MaxAnger-100)/8000` por volta, seja qual
			// for o `Anger`).
			double decorrido = Math.Max(0, SegundosDeRaiva - (ate - agora) / 1000.0);
			double topo = Jandirus.Core.Combat.RaivaEmDegraus.Topo(grau, pl.Ficha.MaxAnger);
			return Math.Max(100, topo - folga * decorrido / SegundosDeGotejamento);
		}

		// A MAIOR DAS DUAS, pelo mesmo motivo do `NivelDaRaivaDe`: um nocaute chegando no meio de um
		// luto nao pode ENCURTAR nem REBAIXAR o luto, e a raiva que vale e a mais alta que ainda corre.
		return Math.Max(DaJanela(NivelDeRaiva.Extrema, pl.FuriaExtremaAte),
						Math.Max(DaJanela(NivelDeRaiva.Comum, pl.RaivaComumAte),
								 DaJanela(NivelDeRaiva.Irritado, pl.IrritadoAte)));
	}

	/// <summary>
	/// ESCREVE A RAIVA NA FICHA -- **o unico lugar do jogo que toca o `Fighter.Anger`**.
	///
	/// O Core precisa do numero em campo porque e la que a conta de poder mora
	/// (`Fighter.Power.cs:56`), e o Core nao pode perguntar as horas. Entao este metodo e a ponte:
	/// ele copia a funcao pura de <see cref="RaivaComoNumero"/> pra dentro da ficha, e nada mais.
	/// Ninguem "acumula" raiva aqui; sobrescrever com o valor derivado e o ponto.
	///
	/// ONDE ELE E CHAMADO, e por que sao esses dois lugares:
	///   * <see cref="TickFichas"/>, a 5 Hz -- que e exatamente a cadencia do `Stats()` do DM
	///     (`sleep(2)`), e o tique que roda `Statify` + `PowerLevel`;
	///   * <see cref="RepercutirPoder"/> -- o funil que recalcula o poder FORA do tique (toda
	///     transformacao passa por ele). Sem isto, quem se transformasse no instante seguinte a um
	///     luto calcularia o `expressedBP` com a raiva de antes, por ate 200 ms -- a mesma familia de
	///     defeito que aquele metodo existe pra fechar.
	/// E o <see cref="AmigoAbatido"/> chama tambem, pra a raiva valer NO INSTANTE do luto: no DM o
	/// `Anger` e escrito dentro do proprio `Do_Anger_Stuff` (`Murder.dm:112`), antes mesmo de o
	/// `anger_will_transform()` da linha seguinte ler o resultado.
	///
	/// A FRASE DA CALMA SAI NA **BORDA**, e a borda e detectada sem campo novo: o valor que ainda
	/// esta na ficha e o da ultima passada. `Stats.dm:441` so imprime no tique em que o prazo vence,
	/// e nao em todo tique de calma -- imprimir por estado encheria o chat de "voce se sente calmo"
	/// pra sempre.
	/// </summary>
	private void ProjetarRaiva(ServerPlayer pl)
	{
		double antes = pl.Ficha.Anger;
		double depois = RaivaComoNumero(pl);
		pl.Ficha.Anger = depois;

		if (antes > 100 && depois <= 100)
			Avisar(pl, "sua fúria se apaga e você se sente calmo de novo.");
	}

	/// <summary>
	/// Quem tem ALGUMA escada de transformacao. Era `pl.Race is "Saiyan" or "Halfbreed"`, e passou a
	/// ser derivado: quem tem linha aberta no catalogo tem escada, inclusive o nao-Saiyajin que
	/// despertou o ki divino -- que antes ouvia "sua raca nao tem essa escada" com o SSG na mao.
	///
	/// (2026-10-23) ...OU UMA FORMA CONCEDIDA (`FormaDef.SoPorConcessao`): o Potential Unleashed do Ritual Mistico do Velho
	/// Kaiohshin vale pra QUALQUER raca, e o `Avaliar` ja pula a pergunta da linha pra ele -- mas o C, o X e a tecla de forma
	/// perguntavam AQUI antes, e o Kai, o androide ou o Tsufurujin que recebia o ritual ouvia "sua raca nao tem essa escada" com a
	/// forma na mao. Ver `GameServer.RitualDoKaioshin.cs`.
	/// </summary>
	private static bool TemEscada(ServerPlayer pl) =>
		Catalogo.LinhasAbertas(Perfil(pl)).Count > 0
		|| (!ConcedidaSemEscadaDeTeste && Catalogo.Todas.Any(d => d.SoPorConcessao && pl.Forma.Despertou(d.Id)));

	/// <summary>
	/// DEFEITO INJETADO (bancada `--ritualkaiteste`): a forma concedida nao conta como escada -- o Kai que recebeu o ritual ouve "sua
	/// raca nao tem essa escada" no C, o jogo de antes de 2026-10-23. Lido pelo <see cref="TemEscada"/>. Falso em jogo, sempre.
	/// </summary>
	internal static bool ConcedidaSemEscadaDeTeste;

	/// <summary>
	/// Sangue diluido puxa a base do SSJ1 de 2 pra 1,35 (`ssj1base` nerfado).
	///
	/// PELA CONSTANTE DO CATALOGO e nao pelo literal: a grafia `"Halfbreed"` ja custou a escada
	/// inteira do meio-Saiyajin uma vez (ver `Catalogo.EhSaiyajin`), e duas copias dela sao duas
	/// chances de a proxima pessoa escrever "Half-Saiyan" num dos dois lugares e diluir metade das
	/// contas de metade dos personagens.
	/// </summary>
	/// <remarks>
	/// ============================ O `canSSJ` ENTRA AQUI, E ISTO E UMA DECISAO DECLARADA ============================
	/// `nerfSSJ()` (`Transformation Controls.dm:108-117`) e o que o DM roda em TODA passada da escada
	/// quando a via e `canSSJ`, e ele rebaixa os multiplicadores base: `ssjmult = 1.35`,
	/// `ultrassjmult = 1.45`, `ssj2mult = 1.75`, `ssj3mult = 2`, `ssj4mult = 1.75`. O comentario da
	/// linha 2 daquele arquivo diz o proposito numa frase: *"If this is ticked to 1, SSJ is weaker."*
	///
	/// **O PRIMEIRO NUMERO DELE E EXATAMENTE O `Ssj1BaseDiluido` QUE ESTE PORT JA TEM: 1,35.** Nao e
	/// coincidencia -- o meio-Saiyajin do DM e nerfado pelo mesmo mecanismo (`stathalfbreed.dm`
	/// reescreve os mesmos `mob/var`), e o `FormaDef.MultDiluido` do catalogo nasceu pra ele. Entao o
	/// bio via `canSSJ` percorre a linha DILUIDA: o SSJ1 e os dois grades saem em 1,35 / 2,03 / 2,70
	/// em vez de 2 / 3 / 4, com uma linha em vez de uma segunda tabela de nerf.
	///
	/// **O QUE ISSO CUSTA, DITO EM VOZ ALTA:** do SSJ2 pra cima o port nao tem multiplicador
	/// diluido em entrada nenhuma -- os valores sao fixos pra todo mundo (SSJ2 4-10x, SSJ3 16x, SSJ4
	/// 20-40x) porque foi assim que a escada foi portada, ANTES desta sessao e pra todas as racas.
	/// Um `MultCanSsj` proprio so pro bio seria uma terceira tabela paralela a duas que ja divergem
	/// do DM do mesmo jeito, e valeria pra uma forma (o SSJ2 do bio) que so se alcanca morrendo com
	/// a forma perfeita e o SSJ1 100% dominado. Fica anotado como divida, e nao fingido como porte.
	/// ==========================================================================================================
	/// </remarks>
	private static bool SangueDiluido(ServerPlayer pl) =>
		string.Equals(pl.Race, Catalogo.RacaMeioSaiyajin, StringComparison.OrdinalIgnoreCase)
		|| pl.Ficha.canSSJ;

	/// <summary>
	/// CONCEDE O MISTICO -- que na tela se chama POTENTIAL UNLEASHED desde 2026-10-23 (o dono). **E ESTE O GANCHO DO RITUAL DO
	/// KAIOSHIN**, e o ritual existe desde o mesmo dia: o Ritual Mistico do Velho Kaiohshin chama isto no fim
	/// (`GameServer.RitualDoKaioshin.cs`), e o desejo do Namekuseijin tambem. O cargo nao chama mais.
	///
	/// ============================ O QUE O RITUAL VAI PRECISAR FAZER, INTEIRO ============================
	/// Chamar isto. So isto. A forma e `SoPorConcessao` (ver `FormaDef`), entao ela e recusada com
	/// `RecusaForma.NaoConcedida` por qualquer caminho -- tecla C, aba Formas, `Proxima` -- ate esta
	/// linha rodar, e passa a ser oferecida no instante seguinte, pra QUALQUER raca. Nao ha porta de
	/// BP, nem maestria, nem degrau anterior: e um dom.
	///
	/// E ele nao precisa de campo novo no save: `Liberadas` ja vai pro disco (`CharacterStore`,
	/// `FormasDespertadas`) e ja volta na carga. E o MESMO caminho que o Oozaru Dourado dominado usa
	/// pra abrir o SSJ4, e foi escolhido por isso -- um jeito so de "esta forma e sua" no projeto.
	///
	/// `Liberar` E NAO `Entrar`, e a diferenca importa: `Entrar` poria o corpo na forma na hora e
	/// **queimaria a estreia** (o `EstreiaVista`), ou seja o jogador perderia a cinematica do
	/// Mistico no proprio ritual que a merece. Concedido, ele assume quando quiser -- e a cena roda
	/// na primeira vez que ele subir sozinho.
	///
	/// Devolve FALSE quando o alvo ja tinha o dom, pra o ritual nao anunciar duas vezes.
	/// ================================================================================================
	/// </summary>
	internal bool ConcederMistico(ServerPlayer alvo, string dequem)
	{
		if (!alvo.Forma.Liberar(Catalogo.IdMistico)) return false;
		ReapresentarOCorpo(alvo);   // (2026-10-13) quem TEM o Mistico o mostra na pele -- `Catalogo.PotencialMarcaAPele`

		GD.Print($"[server] {alvo.Name} recebeu o POTENTIAL UNLEASHED (o mistico; {dequem})");
		Avisar(alvo, "algo em você se abre: o Potential Unleashed é seu -- todo o potencial, de uma vez.");
		return true;
	}

	/// <summary>
	/// Quanto tempo uma janela de raiva dura -- as DUAS, e o mesmo prazo. O `rageExpire` do DM
	/// (`Murder.dm:113`): 1200 decimos de segundo. La o prazo tambem nao muda com o `extreme`; o
	/// que o parametro muda e o `Emotion` que sai e a cinematica. Constante e nao numero solto
	/// porque a bancada precisa dizer o mesmo prazo.
	/// </summary>
	internal const double SegundosDeRaiva = 120;

	/// <summary>
	/// ============================ UM AMIGO FOI ABATIDO -- **E ESTE E O GANCHO DA AMIZADE** ============================
	/// Este metodo e o ponto UNICO por onde a raiva entra no jogo, e desde a sessao do Known-People
	/// ele tem dono: quem o chama e o <see cref="LutoNaVizinhanca"/> (`GameServer.Convivio.cs`), a
	/// partir do funil `AoPerderALuta` -- ou seja, de dentro da resolucao de um golpe que derrubou ou
	/// matou alguem. Quem responde "e amigo?" e o `Core.Social.Convivio`.
	///
	/// Os paragrafos abaixo foram escritos quando ele ainda era mudo, e continuam valendo: eles
	/// explicam por que ele e UM gancho com o grau como parametro, e por que ele NAO mexe no BP.
	///
	/// ============================ UM GANCHO SO, COM O GRAU COMO PARAMETRO ============================
	/// Porque no DM tambem e um so: `mob/proc/Do_Anger_Stuff(var/extreme = 0)` (`Murder.dm:110`).
	/// Dois metodos (`AmigoMorreu` / `AmigoCaiu`) seriam dois lugares pra o prazo divergir e dois
	/// lugares pra a amizade lembrar de ligar -- e o modo de falha deste port, repetido em varias
	/// sessoes, e exatamente esse: ligar num chamador e esquecer do outro.
	///
	/// ============================ O QUE FOI LIGADO, EXATAMENTE ============================
	/// Duas chamadas, as duas dentro do <see cref="LutoNaVizinhanca"/>, e as duas nascendo do funil
	/// unico da derrota (`AoPerderALuta`, que os quatro pontos de "fulano perdeu pra beltrano"
	/// chamam):
	///
	///   * um jogador MORREU: <see cref="NivelDeRaiva.Extrema"/> pra cada amigo que estava vendo.
	///     No DM e `Death.dm:73-85` (`M.Do_Anger_Stuff(1)`, *"friend was KILLED by an enemy ->
	///     EXTREMELY enraged"*);
	///   * um jogador foi NOCAUTEADO: <see cref="NivelDeRaiva.Comum"/>. No DM e `KO.dm:29-41`.
	///
	/// **OS DOIS DEGRAUS NAO VALEM O MESMO (dono, 2026-10-11).** O do nocaute e a raiva COMUM ("angry"): um
	/// numero menor, sem cinematica, sem tema e sem mexer no Ki. O da morte e o mais alto ("very angry" =
	/// furia extrema): o topo do numero, a cena, o tema e -- pra quem tem controle de ki -- o Ki no teto de
	/// carga. A regra e os numeros moram em `Core.Combat.RaivaEmDegraus`; o que e do servidor, em
	/// `GameServer.Raiva.cs`.
	///
	/// E A TERCEIRA, que este cabecalho esperava: o `MajinSaga.dm:173` (ver um amigo ser ABSORVIDO
	/// vale o mesmo que ve-lo morrer). Quem chama e o `LutoPelaAbsorcao`
	/// (`GameServer.AbsorcaoMajin.cs`), com `Extrema` -- e por fora do `LutoNaVizinhanca`, porque as
	/// condicoes dela sao outras (esta escrito la).
	///
	/// Quem responde "e amigo?" e o `Core.Social.Convivio`, e desde 2026-10-10 (pedido do dono) a
	/// resposta e a DECLARACAO de quem assiste: amigo e quem o jogador DISSE que e amigo, na aba People.
	/// **O PRECO DA PORTA CONTINUA O MESMO** -- a declaracao pede 50 de convivio, e 25 minutos ao lado de
	/// alguem rendem os 50 --, mas a convivencia sozinha nao acende mais nada: sem o clique do jogador, a
	/// morte de quem conviveu com ele nao o enfurece. Ver o cabecalho do `Convivio`.
	///
	/// ============================ E O QUE **NAO** DISPARA ISTO ============================
	/// Morte sem algoz. O DM so enfurece com um `deathKiller` de combate na mao (`Death.dm:75`,
	/// *"no rage for friendly duels or environmental death"*), e aqui a guarda e o proprio ponto de
	/// chamada: quem cai de fome, por gravidade ou na propria explosao nao passa pelo
	/// `AoPerderALuta`. Nem duelo entre amigos: a vitima e quem diz se aquilo foi um assassinato
	/// (`Convivio.AlgozEhInimigo`), e sem isso o treino viraria fabrica de Super Saiyajin.
	///
	/// A bancada `raiva` [8] continua VARRENDO OS FONTES, agora pro avesso: ela reprova se o gancho
	/// ficar sem chamador de producao, ou se aparecer um segundo. E o `OConvivioAoVivo`
	/// (`GameServer.ConvivioTeste.cs`) percorre a corrente inteira, do convivio ate a tecla C.
	///
	/// ============================ O BUFF DE BP DA RAIVA -- A DIVIDA QUE ESTE CABECALHO ANUNCIAVA ============================
	/// O paragrafo que ficou aqui por varias sessoes dizia, com razao, que este gancho abria a
	/// janela mas **nao** dava o buff: o `Do_Anger_Stuff` do DM faz as duas coisas
	/// (`Murder.dm:112-113`, `Anger = max(Anger, MaxAnger)` + `rageExpire`), e escrever `MaxAnger`
	/// aqui daria ate 2x de BP PERMANENTE ao primeiro enlutado da historia do servidor, porque
	/// **o port nao tinha decaimento de raiva**. A recusa estava certa.
	///
	/// **A divida esta fechada, e o que faltava era menor do que aquele paragrafo supunha.** O
	/// decaimento do DM nao e um sistema: e `Anger = 100` no instante em que o prazo vence
	/// (`Stats.dm:438-441`) -- e o prazo ja estava portado aqui, com a mesma constante
	/// (<see cref="SegundosDeRaiva"/>). O que o gotejamento de `Stats.dm:443` faz por cima leva
	/// 26,7 min pra drenar a folga inteira, contra 2 min de janela; ele arredonda a curva e nunca
	/// decide nada. Hoje os dois estao em <see cref="RaivaComoNumero"/>, e o `Anger` **nao e
	/// guardado**: ele e recalculado do prazo a cada leitura, entao a janela vencida devolve 100
	/// sozinha. Nao ha 2x permanente possivel -- nao ha onde ele ficaria guardado.
	///
	/// Por isso a linha do <see cref="ProjetarRaiva"/> logo abaixo NAO e um segundo caminho de
	/// poder: ela nao soma nada, so faz o numero derivado chegar a ficha no MESMO instante em que a
	/// janela abriu (no DM o `Anger` ja esta escrito quando a linha seguinte, o
	/// `anger_will_transform()`, o le). Sem ela o buff so apareceria no proximo tique de ficha.
	/// ==================================================================================================================
	/// </summary>
	/// <param name="enlutado">Quem viu. E ele que entra em raiva -- nao quem caiu.</param>
	/// <param name="nomeDoAmigo">Nome do amigo, so pra mensagem.</param>
	/// <param name="grau">
	/// <see cref="NivelDeRaiva.Extrema"/> pra morte/absorcao, <see cref="NivelDeRaiva.Comum"/>
	/// pra nocaute. <see cref="NivelDeRaiva.Nenhuma"/> nao faz nada -- e o `return` que impede um
	/// chamador distraido de "acender" calma e zerar a janela de quem estava em luto.
	/// </param>
	/// <returns>
	/// TRUE quando a raiva daquele grau acabou de ERUPCIONAR; FALSE quando ela ja estava acesa e
	/// isto foi so um prolongamento (ou quando o grau foi `Nenhuma`). E a distincao do `wasRaging`
	/// do DM (`Murder.dm:112`), que existe pra a cinematica de raiva nao tocar duas vezes seguidas
	/// -- quem ligar a cena que leia isto.
	/// </returns>
	internal bool AmigoAbatido(ServerPlayer enlutado, string nomeDoAmigo, NivelDeRaiva grau)
	{
		if (grau == NivelDeRaiva.Nenhuma) return false;

		long agora = NowMs();
		NivelDeRaiva antes = NivelDaRaivaDe(enlutado);
		bool jaEstava = antes >= grau;

		// ============================ O `wasRaging` DO DM E OUTRA PERGUNTA -- E ELA E DA CENA ============================
		// `jaEstava` logo acima e "ja estava neste GRAU" e serve ao valor de retorno (erupcao deste
		// grau x prolongamento dele). A cena pergunta outra coisa: "ja estava no degrau que ELA mostra?".
		//
		// No DM essa pergunta e `wasRaging` (`Murder.dm:111`: `rageExpire > world.time`, QUALQUER raiva
		// aberta), e ate 2026-10-11 era assim aqui. Deixou de ser -- e a divergencia esta declarada, com
		// o caso que a decide (o amigo que CAI e so depois morre), em `JaEstavaNaFuriaDaCena`
		// (`GameServer.Raiva.cs`). As duas leituras saem do mesmo estado, tirado ANTES de a janela ser
		// escrita, e nenhuma e guardada.
		// =========================================================================================================
		bool jaNaFuriaDaCena = JaEstavaNaFuriaDaCena(antes);

		// `=` E NAO `max(...)`: o prazo REINICIA a cada evento, e nunca soma. Somar era a anomalia
		// do 20x que o DM ja pagou uma vez (`Murder.dm:112`, *"never stack, sum, or multiply"*).
		//
		// E CADA GRAU MEXE **SO NA PROPRIA JANELA**: um nocaute nao encurta nem prolonga um luto em
		// andamento, e uma morte nao precisa reacender a janela comum porque a extrema ja a
		// satisfaz (`NivelDeRaiva` e ordenado). Sem essa separacao, "um amigo caiu" logo depois de
		// "um amigo morreu" rebaixaria a raiva de quem esta de luto.
		AcenderJanelaDeRaiva(enlutado, grau, agora + (long)(SegundosDeRaiva * 1000));

		GD.Print($"[server] {enlutado.Name}: RAIVA {grau} ({nomeDoAmigo})"
				 + (jaEstava ? "  <- prolongada" : ""));
		Avisar(enlutado, grau == NivelDeRaiva.Extrema
			? $"{nomeDoAmigo} se foi. Alguma coisa dentro de voce se PARTE."
			: $"{nomeDoAmigo} cai na sua frente, e voce nao chegou a tempo.", Jandirus.Net.Protocol.Fala.AvisoDeRaiva);

		// (2026-10-18) E ELE GRITA -- o dono: *"caso um jogador sinta raiva ele fale no chat algo do tipo como : "miseravel", "seu desgraçado",
		// "vou acabar com vc" etc"*. So na ERUPCAO (a renovacao do prazo nao grita de novo), pela boca dele (`Fala.Diz`: quem esta a vista ouve). As
		// falas sao do Core (`RaivaEmDegraus.GritosDaErupcao`); a da morte, aos berros. E O NOME DO AMIGO VAI JUNTO (o dono, no mesmo dia): numa chance
		// na raiva comum, e na furia o nome com o "NAO" e a frase logo em seguida. O nome e o desta mensagem logo acima -- o que quem grita conhece.
		if (!jaEstava && !RaivaMudaDeTeste) GritarNaErupcao(enlutado, nomeDoAmigo, grau);

		// A CENA, DEPOIS DO AVISO -- a ordem e a do DM (`Murder.dm:119` vem depois das tres escritas
		// de `:112-114`), e ela importa por um motivo so: a `AFuriaVaiVirarForma` la dentro le a raiva
		// que acabou de ser escrita, exatamente como o `anger_will_transform()` do original.
		TalvezACenaDaFuria(enlutado, grau, jaNaFuriaDaCena, agora);

		// E O KI, que so o degrau mais alto mexe (dono, 2026-10-11): quem tem controle salta pro teto de
		// carga dele. Fora da cena de proposito -- a furia que cede o momento a uma transformacao salta
		// do mesmo jeito. Ver `SaltoDeKiDaFuria` (`GameServer.Raiva.cs`).
		SaltoDeKiDaFuria(enlutado, grau);

		return !jaEstava;
	}

	/// <summary>
	/// ACENDE A JANELA DE RAIVA. **E O UNICO LUGAR DO SERVIDOR QUE ACENDE ESSES DOIS PRAZOS** -- e quem os
	/// apaga antes da hora e a irma logo abaixo (<see cref="AcalmarPelaMeditacao"/>). Fora das duas, ninguem
	/// escreve os campos (a bancada `raiva` [8] varre os fontes atras disso).
	///
	/// ============================ POR QUE ISTO VIROU FUNCAO ============================
	/// Ate aqui as duas linhas moravam soltas dentro do <see cref="AmigoAbatido"/>, e isso bastava
	/// enquanto o luto era o unico jeito de alguem se enfurecer. **O discipulado abriu o segundo**:
	/// o mestre que PROVOCA o aluno (`mst_ignite_anger`, `MasterStudent.dm:540`) acende a mesma
	/// janela sem que ninguem tenha caido -- nao ha amigo abatido, nao ha luto, nao ha cena.
	///
	/// Podiam ter virado duas escritas em dois arquivos. Nao viraram, e a razao esta no proprio
	/// <see cref="Jandirus.Core.Stats.Fighter"/> (`:225`): a raiva e **campo derivado**, e o
	/// contrato dele e "quem escreve e UM lugar so". Dois escritores e onde o
	/// <see cref="ProjetarRaiva"/> passa a ser esquecido num deles -- e uma raiva escrita sem
	/// projetar so vale no tique seguinte, o que em combate quer dizer "as vezes o SSJ1 nao vem".
	/// ==============================================================================
	/// </summary>
	/// <param name="grau">
	/// <see cref="NivelDeRaiva.Nenhuma"/> nao faz nada -- o mesmo `return` de guarda do
	/// <see cref="AmigoAbatido"/>, e aqui ele importa mais: o despertar assistido pergunta ao
	/// catalogo qual raiva a forma exige, e a maioria das formas nao exige nenhuma.
	/// </param>
	private void AcenderJanelaDeRaiva(ServerPlayer pl, NivelDeRaiva grau, long prazo)
	{
		if (grau == NivelDeRaiva.Nenhuma) return;
		if (grau == NivelDeRaiva.Extrema) pl.FuriaExtremaAte = prazo;
		else if (grau == NivelDeRaiva.Comum) pl.RaivaComumAte = prazo;
		else if (grau == NivelDeRaiva.Irritado) pl.IrritadoAte = prazo;

		// E A RAIVA VALE JA. Ver o bloco do buff no cabecalho do `AmigoAbatido`: isto nao acumula
		// nada, so traz o numero derivado (que a janela acima acabou de mudar) pra dentro da ficha
		// antes que qualquer coisa leia o poder deste corpo neste mesmo quadro.
		ProjetarRaiva(pl);
	}

	/// <summary>
	/// DEFEITO INJETADO (bancada `--raivateste`): meditar nao acalma ninguem -- o port ate 2026-10-11, em que
	/// a raiva so acabava pelo prazo de 120 s. Lido pela <see cref="AcalmarPelaMeditacao"/>.
	/// </summary>
	internal bool MeditarNaoAcalmaDeTeste;

	/// <summary>
	/// ============================ MEDITAR ACALMA -- `Meditate.dm:27-31` ============================
	/// *"Meditating immediately clears any rage, returning you to a calm 1x"*:
	/// `if(Anger &gt; 100 || rageExpire) { Anger = 100; rageExpire = 0; "You center yourself; your rage melts
	/// away." }`. O port nao tinha (aqui a raiva so acabava pelo prazo), e o dono confirmou em 2026-10-11:
	/// *"sim meditar deveria acalmar aqui tb"*.
	///
	/// OS DOIS DEGRAUS DE UMA VEZ, porque la a raiva e um numero so: fechar so a janela extrema deixaria a
	/// comum (a que um nocaute anterior acendeu) valendo por baixo, e "se acalmou" viraria "desceu um degrau".
	///
	/// QUEM CHAMA E O `DefinirAtividade` (`GameServer.Oozaru.cs`), no instante em que uma meditacao ACEITA
	/// comeca -- o `if(!med)` de la, e DEPOIS da conferencia do servidor (`AceitarTreinoOuMeditacao`).
	/// Meditacao recusada (voando, nadando, no meio de uma briga, caido) nao acalma ninguem; e quem a fera ou
	/// a furia lendaria esta dirigindo nem chega a pedir.
	///
	/// A MAO E ESTA, ao lado da que acende, pelo mesmo contrato das janelas. E o `Anger = 100` e escrito aqui
	/// (e o piso: apagar pode em qualquer lugar) pra a frase ser a da MEDITACAO, e nao a do prazo vencido que
	/// o <see cref="ProjetarRaiva"/> diz na borda.
	///
	/// ============================ O QUE ELA **NAO** DESFAZ, E OS QUATRO SAO DO ORIGINAL ============================
	///   * o KI que a furia extrema deu (o salto pro teto de carga): a energia fica, e escorre como todo excesso
	///     (desde 2026-10-13 pela taxa do `CargaDeKi.VazamentoPorSegundo`). La o `Meditate` nao toca em `Ki`;
	///   * a FORMA em que ele esta -- inclusive a que a raiva acabou de despertar. Despertou, e dele (`hasssj`);
	///   * o TEMA da raiva que estiver tocando. No DM so duas coisas calam o canal dele: um tema de
	///     transformacao (`BattleMusic.dm:138`) e outra furia (`:151`). Meditando, a faixa toca ate o fim;
	///   * a RECARGA da cena (`rageCinematicCD`, `Murder.dm:139-140`): acalmar e se enfurecer de novo dentro
	///     dos 60 s nao repete a cinematica.
	/// ======================================================================================================
	/// </summary>
	/// <returns>TRUE se havia raiva e ela acabou aqui.</returns>
	private bool AcalmarPelaMeditacao(ServerPlayer pl)
	{
		if (MeditarNaoAcalmaDeTeste) return false;
		if (NivelDaRaivaDe(pl) == NivelDeRaiva.Nenhuma && pl.Ficha.Anger <= 100) return false;

		pl.FuriaExtremaAte = 0;
		pl.RaivaComumAte = 0;
		pl.IrritadoAte = 0;
		pl.Ficha.Anger = 100;

		// O PODER CAI JA (o buff da raiva saiu da conta), e a ficha do dono mostra na hora -- sem isto o
		// "efetivo" do HUD so desceria no proximo tique de ficha.
		RepercutirPoder(pl);
		MandarFicha(pl);
		Avisar(pl, "você se centra, e a raiva se desfaz.", Jandirus.Net.Protocol.Fala.AvisoDeRaiva);
		GD.Print($"[server] {pl.Name}: a meditacao desfez a raiva");
		return true;
	}

	/// <summary>
	/// ============================ A CINEMATICA DA FURIA EXTREMA -- `AngerCinematic()`, `Murder.dm:136` ============================
	/// Quatro condicoes, as do DM (`Murder.dm:119`):
	/// `if(extreme &amp;&amp; !wasRaging &amp;&amp; client &amp;&amp; !anger_will_transform()) AngerCinematic()`, mais a recarga
	/// que o proprio proc guarda (`:139-140`). A segunda e a quarta foram ESTREITADAS pelo dono em 2026-10-11,
	/// e cada uma declara a divergencia onde mora.
	///
	///   1. **GRAU EXTREMO.** Ver um amigo CAIR aplica o buff e nao toca cena nenhuma; o original diz
	///      isso no comentario do `Do_Anger_Stuff` -- *"A friend simply going down ('very angry')
	///      applies the rage buff but plays NO cinematic/music (extreme=0)"*.
	///   2. **NAO ESTAVA JA NA FURIA EXTREMA** (o `wasRaging`, estreitado em 2026-10-11 -- ver
	///      `JaEstavaNaFuriaDaCena`): uma briga em grupo com quatro amigos MORRENDO nao vale quatro
	///      cenas, mas a morte que vem depois do nocaute vale a dela.
	///   3. **NAO E CORPO SEM DONO.** O `client` do DM -- NPC nao assiste a cinematica. Aqui a
	///      pergunta e o `Peer` nulo, que e a mesma coisa neste port (ver o cabecalho do clone).
	///   4. **A RAIVA NAO VAI VIRAR TRANSFORMACAO** -- e so a ESTREIA de uma forma nova conta; a forma que ja
	///      e do personagem nao cala a cena. Ver <see cref="AFuriaVaiVirarForma"/>.
	///
	/// ============================ E POR QUE ELA MORA AQUI, E NAO NO CHAMADOR ============================
	/// O cabecalho do <see cref="AmigoAbatido"/> dizia *"quem ligar a cena que leia isto"*, apontando o
	/// valor de retorno. Ligar a cena LA seria o defeito que aquele mesmo cabecalho ja explica pro
	/// gancho ser um so: o `LutoNaVizinhanca` nao e o unico chamador possivel (a absorcao Majin entra
	/// por aqui no dia em que a saga vier), e cada chamador novo teria que lembrar de tocar a cena.
	///
	/// No DM ela tambem mora dentro do `Do_Anger_Stuff`, e pelo mesmo motivo.
	///
	/// O RETORNO CONTINUA VALENDO e continua sendo outra coisa: ele responde "esta raiva e nova?" pra
	/// quem chamou, e o `Convivio` o usa. Nao e o gatilho da cena -- se fosse, a condicao 2 estaria
	/// escrita com a pergunta errada (ver o bloco do `wasRaging`).
	/// ============================================================================================
	/// </summary>
	private void TalvezACenaDaFuria(ServerPlayer enlutado, NivelDeRaiva grau, bool jaNaFuriaDaCena,
									long agora)
	{
		if (grau != NivelDeRaiva.Extrema || jaNaFuriaDaCena || enlutado.Peer == null) return;

		// A RECARGA (`rageCinematicCD`). O prazo mora no Core porque e prazo de CENA -- ver
		// `Cinematicas.SegundosEntreFurias`, que explica por que ele nao e o `SegundosDeRaiva`.
		if (agora < enlutado.FuriaCenaAte) return;

		if (AFuriaVaiVirarForma(enlutado)) return;

		enlutado.FuriaCenaAte = agora + (long)(Cinematicas.SegundosEntreFurias * 1000);

		// PRA QUEM ESTA VENDO, e nao so pro enlutado: as ondas de choque, o tremor e a musica sao do
		// MUNDO em volta dele (no DM: `to_chat(view(src))`, `emit_RageMusic` pra cada `mob` do `view`, e
		// os `createShockwavemisc` sao objetos no chao). O alcance e o da vista dele, e nao a zona
		// inteira -- ver `QuemVeAFuria` (`GameServer.Raiva.cs`) e `Protocol.S2C.Furia`.
		List<ServerPlayer> quemVe = QuemVeAFuria(enlutado);
		var w = Protocol.Begin(Protocol.S2C.Furia);
		w.Put(enlutado.Id);
		foreach (ServerPlayer o in quemVe)
			o.Peer?.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);

		EscutaDeFurias?.Add(enlutado.Id);
		EscutaDeQuemViuAFuria?.Add((enlutado.Id, [.. quemVe.Select(o => o.Id)]));
		GD.Print($"[server] {enlutado.Name}: CINEMATICA DE FURIA");
	}

	/// <summary>
	/// ESTA RAIVA VAI VIRAR TRANSFORMACAO? -- o `anger_will_transform()` do DM (`Murder.dm:124-131`).
	///
	/// Quando SIM, a cena da furia nao toca: *"if this rage can power them UP a form (SSJ/SSJ2), the
	/// transformation owns the moment"*. E o mesmo instante disputado por duas cinematicas, e o
	/// original decide pela mais rara.
	///
	/// ============================ A PERGUNTA E UMA SO: HA FORMA **NOVA** A ESTREAR? ============================
	/// A RAIVA ACABOU DE PAGAR UMA FORMA QUE ELE NUNCA DESPERTOU? Entao ele vai se transformar SOZINHO, ja
	/// (`DespertarPelaRaiva`, `GameServer.Raiva.cs` -- dono, 2026-10-11), e a cena e a da estreia. A pergunta e
	/// feita ao MESMO plano que o despertar executa (`PlanoDaRaiva`), e nao ao `Proxima`: aquele e o seletor
	/// da TECLA (com os grades ligados oferece o Grade 2 antes do SSJ2), e perguntar a ele deixaria as duas
	/// cenas tocarem juntas nesse caso. Nenhum id digitado -- um degrau novo de Legendary, o Beast e o Heran
	/// entram sozinhos (o DM enumera dois degraus a mao, `Murder.dm:129-130`).
	///
	/// ============================ DIVERGENCIA DECLARADA: A FORMA QUE JA E DELE NAO CALA A CENA ============================
	/// No DM a pergunta tem uma segunda metade: `if(ssj==0 &amp;&amp; BP&gt;=ssjat &amp;&amp; (hasssj || heran)) return TRUE`
	/// (`Murder.dm:129`, e o `hasssj2 ||` da `:130`) -- com a forma JA desbloqueada a cena da raiva tambem e
	/// calada, a espera de uma transformacao que la e MANUAL (`supersaiyan.dm:88`). Era assim aqui ate
	/// 2026-10-11, e o resultado era o pior dos dois mundos: quem ja tinha o Super Saiyajin via o amigo morrer
	/// sem cinematica de raiva, sem tema e sem transformacao nenhuma.
	///
	/// O dono (2026-10-11): *"se o personagem ja despertou a transformacao toca a cinematica da raiva
	/// normal"*. Entao a forma que ja e dele nao disputa o momento: sem forma NOVA a estrear, a cena e a da
	/// raiva, e o corpo fica na forma em que esta (a transformacao forcada e so a da ESTREIA).
	/// ====================================================================================================
	/// </summary>
	private bool AFuriaVaiVirarForma(ServerPlayer pl) =>
		!FuriaNaoCedeACenaDeTeste
		&& (PlanoDaRaiva(pl) != null
			|| (FuriaCedeAoGestoDeTeste && Catalogo.NasceDaRaiva(pl.Forma.Proxima(pl.Ficha.BP, Perfil(pl)))));

	/// <summary>
	/// DEFEITO INJETADO (`--alemteste`): a escada de formas volta a tratar TODO morto como caido -- o
	/// estado de antes de 2026-10-10, em que o fantasma de pe no Outro Mundo apertava C e lia "nao da,
	/// caido". Lido pela propria regra, em <see cref="CaidoPraForma"/>.
	/// </summary>
	internal bool MortoNaoTransformaDeTeste;

	/// <summary>
	/// ============================ CAIDO, PRA ESCADA DE FORMAS ============================
	/// O nocauteado e o CADAVER (`EhCadaver`: o corpo dos 2 s no chao dos vivos). **O FANTASMA DE PE NO
	/// OUTRO MUNDO NAO** -- o dono (2026-10-10): *"dps de morrer n da pra apertar C, diz q to caido mesmo n
	/// estando"*.
	///
	/// As quatro perguntas da escada (o toque duplo no C, a tecla de forma, a lista da aba Forms e o tique
	/// que desfaz a forma de quem caiu) liam `Ficha.dead` cru. E o mesmo defeito que a CARGA do C tinha e
	/// perdeu em 2026-09-04 (`Carregar`), e que a cura passiva tinha antes dela (`RegenerarPassivo`): morto
	/// de pe e um corpo que anda, soca e apanha -- `Death()` nao olha `dead`.
	///
	/// NO DM O MORTO TRANSFORMA, e com vantagem: a condicao de sustento do Super Saiyajin e
	/// `stamina >= maxstamina*ssjdrain || container.dead` (`supersaiyanbuff.dm:96-127`) -- morto, a forma
	/// nem cobra o vigor.
	///
	/// UMA FUNCAO PRAS QUATRO, de proposito: eram quatro copias da mesma pergunta, e a que ficasse pra
	/// tras seria a que ninguem ia achar (o tique desfazendo em silencio a forma que a tecla deixou subir).
	/// =====================================================================================
	/// </summary>
	private bool CaidoPraForma(ServerPlayer pl) =>
		pl.Ficha.KO || (MortoNaoTransformaDeTeste ? pl.Ficha.dead : EhCadaver(pl));

	// =====================================================================
	// A TECLA DE REVERTER / LIBERAR -- item 8 do playtest de 2026-10-10
	// =====================================================================
	/// <summary>
	/// DEFEITO INJETADO (bancada `--reverterteste`): a tecla de reverter volta a so mexer na forma, com o Ki
	/// acima de 100% ou nao -- o estado de antes de 2026-10-10. Lido pela propria
	/// <see cref="ReverterOuLiberar"/>.
	/// </summary>
	internal bool ReverterNaoLiberaDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (bancada `--reverterteste`): a tecla recua direto ao piso da escada, como antes
	/// (o <see cref="ParaOndeSeRecua"/> sozinho). Lido pela propria <see cref="EstagioAnterior"/>.
	/// </summary>
	internal bool ReverterVaiAoPisoDeTeste;

	/// <summary>
	/// A TECLA X -- "reverter / liberar". TRES RESPOSTAS, nesta ordem, e elas sao o pedido, literal:
	///
	///   1. **Ki acima de 100%** -- libera o excedente e o Ki volta pra 100%. *"Tem prioridade, mesmo se
	///      estiver transformado"*: neste toque a forma nao se mexe.
	///   2. **Ki em 100% ou menos, e transformado** -- volta pro ESTAGIO ANTERIOR da linha (SSJ2 -> SSJ); sem
	///      estagio anterior, pra base. Ver <see cref="EstagioAnterior"/>.
	///   3. **Ki em 100% ou menos, na base** -- nada.
	///
	/// E ANTES DAS TRES (2026-11-28, o pedido 263): **no meio da cena de ESTREIA de uma forma a tecla nao faz nada** -- nem recua, nem
	/// libera, nem apaga o Kaio-ken. O dono, perguntado se o X no meio da cutscene da primeira transformacao devia ser ignorado ou
	/// cancelar a transformacao: *"Ignorar o X"*. A transformacao segue ate o fim; solto o corpo, a tecla volta a ser a de sempre.
	/// E NAO SO NA ESTREIA (2026-11-28, o pedido 264): perguntado se o X tambem devia ser ignorado no meio da transformacao curta (a
	/// das transformacoes seguintes, ate 50% de maestria), o dono: *"Sim, em toda cena"*. A tecla fica muda em TODA cena de
	/// transformacao de forma -- a cheia, a encurtada e a do Oozaru --, enquanto ela prende o corpo. INCLUSIVE A QUE O PROPRIO X ABRE:
	/// o recuo pra uma forma com menos de 50% de maestria toca a cena curta dela (do SSJ2 pro Super Saiyajin ela prende 10 s), e o
	/// toque dado no meio dela e ignorado -- nao fica guardado: so vale o que vier depois de ela soltar o corpo. Com a forma de baixo
	/// em 50% de maestria ou mais o recuo nao tem cena, e os toques seguem um atras do outro.
	///
	/// E O `Power_Revert` DO ORIGINAL (`Power Control.dm:53-69`), com as duas metades afinadas pelo dono: la
	/// o primeiro ramo "shunta" um pedaco por toque (`Ki -= (Ki/MaxKi)*10*(MaxKi/100)`) e aqui o tanque volta
	/// a 100% de uma vez; la o segundo e o `Revert(2)` -- o `downbuff`, UM degrau --, que este port tinha
	/// achatado num salto direto ao piso.
	///
	/// SO A TECLA PASSA POR AQUI. O verbo `forma base` (nenhum botao do jogo o manda: so robo e pacote feito a mao) e o `DescerForma`
	/// da IA continuam indo ao piso pelo <see cref="Transformar"/>: la o pedido e outro ("voltar ao normal"), e nao "um passo atras".
	/// </summary>
	private void ReverterOuLiberar(ServerPlayer pl)
	{
		// (2026-11-28, o pedido 263) NO MEIO DA CENA DE ESTREIA O X NAO FAZ NADA. O pacote da tecla chegava aqui com o corpo preso pela
		// cena (o cliente so trava o andar) e nada o barrava: a forma caia NO SERVIDOR e a cena do cliente seguia sozinha.
		// MEDIDO ANTES (2026-11-28, a sonda `pe` do pedido 262, duas corridas iguais): com o X no meio da estreia do Super Saiyajin o
		// servidor estava na base, e com o corpo solto (fora de cena: tocavel, o Ki andando), aos 6,6 s da cena; o cliente a seguia
		// inteira -- preso ate os 25 s dela (mais 18,3 s), sem interface ate o fim (mais 20,7 s) -- e na virada VESTIA a forma: o
		// cabelo do Super Saiyajin num boneco que o servidor tinha na base. E NAS REGUAS NOVAS, no jogo de antes (as rodadas `qc1`
		// e `qc2`, duas corridas cada): na bancada da tecla a forma caia no toque dos 4 s, com o anuncio e o som de descer; no robo, um
		// segundo e meio depois do X o servidor estava na base e fora de cena, e a cena acabava com o cabelo da forma no boneco.
		// AS DUAS CONDICOES: a cena ainda prende o corpo (solta por fora, a tranca do X cai junto) E o prazo da transformacao ainda
		// conta -- o de toda cena de forma, desde o pedido 264 (a cena de outro dono -- a fusao, o bio, a saga do Majin -- que venha
		// depois de a transformacao acabar nao o tem). NA ENCURTADA O ANTES ERA O MESMO DEFEITO, MEDIDO NAS REGUAS NOVAS (2026-11-28,
		// as rodadas `rc5` e `rc4`, duas corridas cada): na bancada da tecla o toque aos 2 s da cena curta do Super Saiyajin recuava
		// pra base, com o anuncio e o som de descer -- e o segundo toque de quem descia do SSJ2 tambem, no meio da cena curta que o
		// primeiro tinha aberto; no robo, um segundo e meio depois do X o servidor ja estava na base, e a cena curta acabava com o
		// cabelo da forma no boneco.
		// (2026-11-29, o pedido 267) A PERGUNTA VIROU FUNCAO: o C duplo e a tecla de forma passaram a faze-la tambem.
		// (2026-11-29, o pedido 268) ...E O PRIMEIRO GESTO DE FORMA IGNORADO DE CADA CENA AVISA (um aviso pros tres gestos): o dono, *"Mostrar a frase"*.
		if (IgnoradoPelaTransformacao(pl)) return;

		Jandirus.Core.Stats.Fighter ficha = pl.Ficha;
		if (!ReverterNaoLiberaDeTeste && ficha.Ki > ficha.MaxKi)
		{
			ficha.Ki = ficha.MaxKi;
			Avisar(pl, "você libera a energia que excedia: o Ki volta a 100%.");
			SoarODescer(pl);
			return;
		}

		// ============================ (v0.3.0) O KAIO-KEN APAGA NO X ============================
		// O dono: *"apertar X n ta saindo da forma"* -- com o Kaio-ken aceso o X nao fazia nada com ele (e, pra raca sem
		// escada, respondia que ela nao tem escada). No DM o X e o `Revert` (`Power Control.dm:58-67`), que chama `Revert(2)`
		// -- e o `Revert` TERMINA em `KaiokenRevert()` (`Revert.dm:45`): o Kaio-ken apaga junto com o degrau que desce, no
		// MESMO aperto. O Ki acima de 100% continua vindo antes (o primeiro aperto so libera o excesso, como la).
		// ====================================================================================
		bool kaioken = !XNaoApagaOKaiokenDeTeste && TemBuff(pl, BuffKaiokenG2);
		if (kaioken) ReverterKaiokenG2(pl, porKO: false);

		// (2026-10-16) A FORMA PURA DO CORRUPTED MAJIN NAO SE DESFAZ NO X -- ela e o corpo dele (o repouso imposto: recuar ate o piso
		// e ficar onde esta). O aviso e o que impede o "nao funcionou" calado; a escada da raca nem chega a ser perguntada (o Majin
		// nao tem escada, e a frase de baixo diria isso de uma forma que ele TEM).
		if (Catalogo.FormaDoMajinPuro(pl.Forma.Def))
		{
			if (kaioken) SoarODescer(pl);
			else Avisar(pl, "a Forma Pura é o seu corpo agora: só absorver alguém tira você dela.");
			return;
		}

		if (!TemEscada(pl))
		{
			if (kaioken) { SoarODescer(pl); return; }
			Avisar(pl, "sua raca nao tem essa escada de transformacao.");
			return;
		}

		string antes = pl.Forma.Atual;
		RecuarPara(pl, EstagioAnterior(pl.Forma, Perfil(pl)));
		if (kaioken || pl.Forma.Atual != antes) SoarODescer(pl);
	}

	/// <summary>
	/// **O SOM DA TECLA X** -- `emit_Sound('descend.wav')` (`Power Control.dm:68`). O dono, 2026-10-13: *"apertar X
	/// pra sair de transformaçoes e voltar o ki pra 100% n tem o som q deveria ter (veja no DM o som q era tb)"*. La o
	/// arquivo so toca no ramo que reverte a forma; aqui toca nos dois gestos da tecla, que foi o que ele pediu --
	/// e so quando alguma coisa de fato desceu (apertar X na base, com o Ki em 100%, continua calado).
	/// </summary>
	private void SoarODescer(ServerPlayer pl)
	{
		if (XSemSomDeTeste) return;
		AnunciarGesto(pl, Protocol.GestoDoCorpo.Descer);
	}

	/// <summary>
	/// DEFEITO INJETADO (bancadas `--v021teste` e `--diagv021`): a tecla X volta a ser muda. Lido pela propria
	/// <see cref="SoarODescer"/>. Falso em jogo, sempre.
	/// </summary>
	internal bool XSemSomDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (`--v030teste` e `--diagv030`, familia KK): o X volta a ignorar o Kaio-ken aceso -- o jogo de antes.
	/// Lido pela propria <see cref="ReverterOuLiberar"/>. Falso em jogo, sempre.
	/// </summary>
	internal static bool XNaoApagaOKaiokenDeTeste;

	/// <summary>
	/// ============================ O ESTAGIO ANTERIOR DA LINHA -- OU A BASE ============================
	/// *"volta para o estagio anterior da linha de transformacao (ex.: SSJ2 -> SSJ). Se a forma nao tiver
	/// estagio anterior (e a primeira da linha ou nao pertence a uma), volta para a base."*
	///
	/// O RECUO DE SEMPRE VEM PRIMEIRO (<see cref="ParaOndeSeRecua"/>): ele ja responde o unico caso em que
	/// "um degrau" tinha regra propria -- as cascas do Frost Demon -- e pra todo o resto devolve o PISO. So
	/// quando ele diria "piso" e que se procura um degrau no meio do caminho.
	///
	/// O DEGRAU E O PRIMEIRO, DESCENDO O TRONCO DA LINHA, **EM QUE ESTE CORPO JA ESTEVE**
	/// (<see cref="EstadoDeForma.JaViuAEstreia"/>), e as duas metades da frase importam:
	///
	///   * o TRONCO (<see cref="Catalogo.Anterior"/>) -- "de onde se sobe pra ca". Os grades do SSJ1 sao ramo
	///     lateral: do Grade 3 volta-se ao SSJ1, nao ao Grade 2;
	///   * JA ESTEVE -- recuar nao pode ser um jeito de GANHAR forma. O SSJ4 vem do Oozaru Dourado, e quem
	///     chega nele sem nunca ter sido SSJ3 nao aprende o SSJ3 apertando X: desce ate o degrau que conhece,
	///     ou ate a base. (E `Entrar` numa forma inedita tocaria a estreia dela -- uma cinematica de subida no
	///     meio de uma descida.)
	///
	/// O Oozaru nao e degrau de ninguem (<see cref="Catalogo.NaoSeSobePraEla"/>): do Dourado desce-se como
	/// sempre se desceu.
	/// ==================================================================================================
	/// </summary>
	private string EstagioAnterior(EstadoDeForma est, PerfilDeFormas perfil)
	{
		string piso = Catalogo.IdDoPiso(perfil);
		string recuo = ParaOndeSeRecua(est, perfil);
		if (ReverterVaiAoPisoDeTeste || recuo != piso || est.Def is not { } agora) return recuo;

		for (FormaDef? d = Catalogo.Anterior(agora); d != null && d.Id != Catalogo.IdBase; d = Catalogo.Anterior(d))
			if (!Catalogo.NaoSeSobePraEla(d) && est.JaViuAEstreia(d.Id)) return d.Id;
		return piso;
	}

	/// <summary>
	/// O RECUO EM SI, pros dois gestos que descem: o "voltar ao normal" (<see cref="Transformar"/> com
	/// `subir: false` -- o verbo `forma base`, a IA) e a tecla de reverter (<see cref="ReverterOuLiberar"/>). Quem
	/// escolhe o DESTINO e quem chama; o que acontece ao chegar la e uma coisa so.
	/// </summary>
	private void RecuarPara(ServerPlayer pl, string recuo)
	{
		EstadoDeForma est = pl.Forma;
		string antes = est.Atual;
		if (recuo == antes) return;

		bool estreou = est.Entrar(recuo);
		AplicarForma(pl);
		Avisar(pl, recuo == Catalogo.IdBase
			? "voce volta ao normal."
			: $"voce recua para {Catalogo.NomeDe(Catalogo.Def(recuo), Dominou(pl, recuo), pl.Race)}.");
		AnunciarForma(pl, antes, recuo, estreou);
	}

	/// <summary>
	/// "Quero subir" (ou descer). O cliente NAO escolhe a forma -- ele pede a direcao e o servidor
	/// decide qual degrau cabe. E o comportamento da tecla "C" do original, que sobe a escada
	/// sozinha, e evita o cliente pedir SSJ3 direto.
	/// </summary>
	private void Transformar(ServerPlayer pl, bool subir)
	{
		if (!TemEscada(pl))
		{
			Avisar(pl, "sua raca nao tem essa escada de transformacao.");
			return;
		}

		EstadoDeForma est = pl.Forma;
		PerfilDeFormas perfil = Perfil(pl);

		if (!subir)
		{
			if (EhBroly(pl)) return;   // (2026-12-15, o pedido 394) quem decide a fase e o roteiro
			RecuarPara(pl, ParaOndeSeRecua(est, perfil));
			return;
		}

		if (CaidoPraForma(pl)) { Avisar(pl, "nao da, caido."); return; }
		if (LarvaRecusaAForma(pl)) return;   // (2026-10-17) a carapaca sela -- ver `GameServer.Larva.cs`
		if (FeraRecusaAForma(pl)) return;    // (2026-12-06, o pedido 301) de macaco gigante nao se sobe -- ver `GameServer.Oozaru.cs`

		// ============================ O CHEFE TEM A FORMA E NAO A USA ============================
		// Vale so pra corpo com ficha ROTEIRIZADA (`ServerPlayer.Papel`): jogador nao tem papel e
		// `AscendePorDecisao` devolve verdadeiro pra ele. Ver `GameServer.Npc.cs` -- e a resposta ao
		// *"o freeza do planeta vegeta nao transforma enquanto o freeza de namek transforma"*: ele
		// TEM a forma (o `Despertou()` dele e verdadeiro, o multiplicador existe), so nao sobe
		// sozinho. Quem o move e o `TickDoRoteiro`, pelo dano no membro mais ferido.
		//
		// A GUARDA MORA NO FUNIL, e nao no futuro cerebro. Aqui passam a tecla C, o `DirectSSJ` do
		// admin e -- quando existir -- a decisao da IA; escrever a regra so no lado de quem decide
		// seria mais uma API orfa, defeito que este projeto ja pagou inteiro (o sigilo de BP).
		// DESCER continua livre: quem barra e o `subir`, e o ramo de descida ja voltou la em cima.
		if (!AscendePorDecisao(pl)) return;

		FormaDef? alvo = est.Proxima(pl.Ficha.BP, perfil);
		if (alvo == null)
		{
			Avisar(pl, PorQueNao(est, pl, perfil));
			return;
		}

		EntrarNaForma(pl, alvo);
	}

	/// <summary>
	/// O C DUPLO -- o pedido de SUBIDA que chega pelo pacote de quem joga (`C2S.Transformar(true)`: o segundo toque do C dentro de um
	/// segundo, `LocalPlayer.LerTeclaC`). E o <see cref="Transformar"/> de sempre, com uma porta antes:
	///
	/// (2026-11-29, o pedido 267) **NO MEIO DA CENA DE TRANSFORMACAO ELE NAO FAZ NADA** -- nem sobe, nem diz por que nao sobe. O dono,
	/// perguntado o que o C duplo e a tecla de forma deviam fazer no meio da cena de transformacao: *"Ignorar, como o X"*. O toque nao
	/// fica guardado: so vale o que vier depois de a cena soltar o corpo. Quem apertava C quatro vezes seguidas pra ir da base ao Super
	/// Saiyajin 2 (as duas formas com menos de 50% de maestria) agora para no Super Saiyajin -- os dois toques dados na cena curta
	/// dele, que prende 10 s, sao ignorados -- e so sobe com um C duplo dado depois de ela soltar o corpo (a cena curta do Super
	/// Saiyajin 2 prende 6 s). A forma com 50% de maestria ou mais entra sem cena, e nela nao ha o que calar.
	/// MEDIDO ANTES (2026-11-29, a sonda do pedido 266: 16 corridas, o servidor e o cliente no mesmo processo): o servidor aceitava o
	/// pedido com o corpo preso pela cena, a cena nova TROCAVA a tranca da que estava correndo e o cliente punha uma cena por cima da
	/// outra -- o boneco terminava com o cabelo da cena que virava por ultimo. Com o segundo C duplo dado nos primeiros 2 s da cena (o C
	/// apertado quatro vezes seguidas) saia o servidor no Super Saiyajin 2 e o boneco com o cabelo do Super Saiyajin, sem as faiscas
	/// (3 de 3 corridas); dado aos 5 s, a cena nova virava por ultimo e o boneco saia certo (1 de 1).
	/// E NAS REGUAS NOVAS, no jogo de antes: (2026-11-29, as rodadas `va1` e `va2`, duas corridas de cada, iguais) -- na bancada, o
	/// pedido feito aos 2 s da cena curta do Super Saiyajin subia pro Super Saiyajin 2 e a cena passava a prender os 6 s da dele, no lugar
	/// dos 8 que restavam; sem ter pra onde subir, a frase do que falta saia no meio da cena; e na cena do Oozaru ele subia pro Super
	/// Saiyajin por cima da fera. No robo, um segundo e meio depois do pedido o servidor estava no Super Saiyajin 2, e o boneco com duas
	/// cenas.
	///
	/// SO O PACOTE PASSA POR AQUI, como so a tecla passa pelo <see cref="ReverterOuLiberar"/>: a subida que o servidor decide por conta
	/// propria -- o `SubirForma` da IA, o corpo de cena do trailer, as bancadas -- continua chamando o <see cref="Transformar"/> direto.
	/// </summary>
	private void SubirPeloCDuplo(ServerPlayer pl)
	{
		// (2026-11-29, o pedido 268) "nem diz por que nao sobe" deixou de valer: o primeiro gesto de forma ignorado de cada cena avisa (este, o X ou a tecla).
		if (IgnoradoPelaTransformacao(pl)) return;
		Transformar(pl, subir: true);
	}

	/// <summary>
	/// LIGA E DESLIGA OS GRADES NO CAMINHO DA TECLA C, e diz em que pe ficou. E o verb `graus`, da
	/// aba Other -- pedido do dono: *"um verb no OTHER q ao clicar fala se desativei ou nao os
	/// grades; com eles LIGADOS, no ssj1 (masterizado ou nao) apertar C duas vezes passa pelos grades
	/// antes do ssj2; DESLIGADOS, pula direto pro ssj2"*.
	///
	/// ============================ ELE NAO TRANSFORMA NINGUEM, NEM PRA CIMA NEM PRA BAIXO ============================
	/// O caso que obriga a decidir: **e se eu ja estiver num grade e desligar?** Fica onde esta, e o
	/// proximo C e que o tira de la (com os grades fora do caminho, o seletor pula pro SSJ2). As duas
	/// alternativas sao piores, e cada uma quebra uma regra que ja esta escrita neste arquivo:
	///
	///   * **cair pro SSJ1** seria uma transformacao que ninguem pediu. Quem transforma e o jogador
	///     apertando a tecla (a unica transformacao que vem sozinha e o DESPERTAR pela raiva,
	///     `DespertarPelaRaiva`, e ele so sobe), e alem disso o recuo tem regra propria --
	///     `ParaOndeSeRecua` --, entao um `Entrar` escrito aqui seria a segunda copia dela;
	///   * **subir pro SSJ2** seria pior ainda: a subida cobra gate (porta de BP, maestria, Ki), e um
	///     botao de preferencia que atropela isso e exatamente o "atalho que pula o portao" que o
	///     `TransformarPara` recusou ser. Sem contar que o SSJ2 pode nem estar aberto.
	///
	/// Ficar parado tambem e o unico dos tres que nao mente: a preferencia diz por onde o C ANDA, e
	/// nao onde o corpo esta. Por isso a frase avisa, quando o caso acontece -- o silencio aqui faria
	/// o jogador achar que o botao nao funcionou.
	/// ============================================================================================================
	///
	/// **A ESCRITA VAI PRO DISCO NA HORA** (`Persistir`), como as tecnicas customizadas: e uma escolha
	/// do jogador, e escolha que morre num desligamento do servidor vira "por que isso voltou sozinho?".
	/// </summary>
	private void VerboGrades(ServerPlayer pl)
	{
		// `!= false` E NAO `== true`: `null` (ninguem opinou) conta como LIGADO, que e o lado que o
		// jogo ja tinha -- ver `EstadoDeForma.GradesLigados`. O login de jogador ja resolve o nulo,
		// mas quem le esta linha nao deveria precisar saber disso pra ter certeza do que ela faz.
		bool ligados = pl.Forma.GradesLigados != false;
		pl.Forma.GradesLigados = !ligados;
		Persistir(pl);

		if (!ligados)
		{
			Avisar(pl, "os graus do Super Saiyajin voltam pro seu caminho: no Super Saiyajin, "
					 + "subir passa pelo Grade 2 e pelo Grade 3 antes do Super Saiyajin 2.");
			return;
		}

		Avisar(pl, "os graus do Super Saiyajin saem do seu caminho: no Super Saiyajin, subir vai "
				 + "direto pro Super Saiyajin 2.");

		// E SE ELA JA ESTIVER NUM GRADE -- ver o cabecalho. A pergunta e `ForaDoTronco` e nao uma
		// lista de ids pelo mesmo motivo do `NoCaminhoDoC`: quem acrescentar um ramo lateral novo nao
		// precisa vir reescrever esta frase.
		if (pl.Forma.Def is { ForaDoTronco: true } atual)
			Avisar(pl, $"voce continua em {Catalogo.NomeDe(atual, Dominou(pl, atual.Id), pl.Race)} -- isto e "
					 + "uma preferencia, nao uma transformacao. O proximo C te tira dai.");
	}

	/// <summary>
	/// (2026-10-23) TROCA A FAMILIA DO C DUPLO -- as formas DIVINAS primeiro, ou as MORTAIS -- e diz em que pe ficou. E o verb `divinas_c`,
	/// da aba Other, no molde do `graus` logo acima: o pedido do dono (*"um botao q troca entre o c duas vezes virar as formas mortais e o
	/// c duas vezes virar forma divina"*), GRAVADO no personagem. A regra mora no Core (`EstadoDeForma.CPelasDivinas`, lida pelo `Proxima`).
	///
	/// Como o `graus`, ELE NAO TRANSFORMA NINGUEM: a preferencia diz por onde o C anda, e nao onde o corpo esta. E A ESCRITA VAI PRO DISCO
	/// NA HORA (`Persistir`) pelo mesmo motivo de la: escolha que morre num desligamento do servidor vira "por que isso voltou sozinho?".
	/// </summary>
	private void VerboFamiliaDoC(ServerPlayer pl)
	{
		// O NULO (ninguem opinou) conta como o lado de fabrica -- o login de jogador ja o resolve, mas quem le esta linha nao deveria
		// precisar saber disso pra ter certeza do que ela faz. Ver `EstadoDeForma.CPelasDivinasDeFabrica`.
		bool divinas = pl.Forma.CPelasDivinas ?? EstadoDeForma.CPelasDivinasDeFabrica;
		pl.Forma.CPelasDivinas = !divinas;
		Persistir(pl);

		Avisar(pl, divinas
			? "o C duplo agora sobe pelas formas MORTAIS: as divinas só entram quando não houver uma mortal acima de você "
			  + "(a tecla de uma forma divina continua indo direto pra ela)."
			: "o C duplo agora sobe pelas formas DIVINAS: as mortais só entram quando não houver uma divina acima de você.");
	}

	/// <summary>
	/// (2026-10-29) TIRA (OU DEVOLVE) O POTENTIAL UNLEASHED DO C DUPLO e diz em que pe ficou -- o verb `mistico_c`, irmao do `divinas_c`, pelo
	/// mesmo molde (gravado no personagem, na hora). O pedido 153; a regra mora no Core (`EstadoDeForma.CPeloMistico`, lida pelo `Proxima`).
	/// </summary>
	private void VerboMisticoNoC(ServerPlayer pl)
	{
		bool comMistico = pl.Forma.CPeloMistico ?? EstadoDeForma.CPeloMisticoDeFabrica;
		pl.Forma.CPeloMistico = !comMistico;
		Persistir(pl);

		Avisar(pl, comMistico
			? "o C duplo agora sobe pelas outras formas (o Super Saiyajin...): o Potential Unleashed só entra quando nenhuma outra subir "
			  + "(a tecla dele continua indo direto pra ele)."
			: "o C duplo volta a subir pelo Potential Unleashed.");
	}

	/// <summary>
	/// "QUERO ESTA FORMA" -- o gesto que a tecla de forma do jogador estreou.
	///
	/// ============================ POR QUE ELE PRECISOU EXISTIR ============================
	/// Nao havia como PEDIR uma forma. O toque duplo no C manda uma DIRECAO (`Transformar(subir)`) e
	/// o `Proxima` escolhe sozinho o degrau MAIS FORTE que couber -- o que e certo pra escada, e
	/// deixa um buraco: quem tem SSJ2 e Blue abertos nunca consegue pedir o Blue, porque o seletor
	/// so oferece o mais forte. O unico caso que hoje escapa disso e o Blue Evolution, e escapa por
	/// acidente feliz (`PedeFormaAtual` aceita a camada de baixo, `EstadoDeForma.cs:315`).
	///
	/// O outro caminho pra uma forma nomeada era o `admin_forma`, e ele **nao serve**: o proprio
	/// arquivo dele diz que ignora todos os requisitos, porque "as formas que interessa testar SAO as
	/// trancadas" (`GameServer.Admin.cs:906`). E ferramenta de teste. Uma tecla de jogador que
	/// caisse nela seria o pior tipo de atalho: o que pula o portao.
	/// ======================================================================================
	///
	/// ============================ ERA ESCOLHA, NAO SALTO -- E DESDE 2026-10-23 PODE SER SALTO ============================
	/// O `Avaliar` cobra o degrau anterior (passo 5), e ate aqui essa cobranca ficava de pe na tecla: "Tecla 3 = SSJ3" nao levava da
	/// base ao SSJ3. O dono mudou isso em duas frases, e as duas moram no Core (`EstadoDeForma.VaiDiretoPelaTecla`, lida pelo `Avaliar`
	/// com `pelaTecla` -- e SO por este chamador):
	///
	///   * **a forma DIVINA ja usada vai direto** -- *"coloque q as transformacoes divinas podem ser colocadas em teclas assim indo direto
	///     pra elas"*: o Blue da base, o SSG de dentro do Super Saiyajin;
	///   * **a forma com 50% de maestria NELA pula os degraus de antes** -- *"um cara na base q tem 50% do ssj poderia ir da base direto
	///     pro ssj3 se ele colocou uma tecla pra ela"*. Abaixo disso a recusa e a de sempre (`ForaDeOrdem`), com a frase dizendo quanto
	///     falta (ver `FraseDaRecusa`).
	///
	/// As outras portas continuam (poder, Ki, a maestria que a forma cobra, o ki divino, a raiva de quem nunca despertou) -- o salto e
	/// so do CAMINHO. E ELE E SECO, e nao a subida pela raiva (`DegrausAte` + `EntrarNaForma(..., semCena: true)` degrau por degrau): o
	/// dono disse "direto", e o jogador ve a forma de DESTINO com a cena dela (nenhuma a partir de 50% de maestria, a curta abaixo); nas
	/// divinas nem ha um caminho unico pra repetir (da base pro Blue seria pelo SSJ1 ou pelo SSG?). O X depois do salto e o de sempre:
	/// recua pro degrau que o corpo ja viu (`EstagioAnterior`).
	/// ====================================================================================================================
	///
	/// TUDO O QUE O `Transformar` CONFERE ANTES, ELE CONFERE TAMBEM: a escada da raca, o caido, e o
	/// `AscendePorDecisao` (o chefe roteirizado que TEM a forma e nao a usa). Sao as guardas de
	/// topo, e sao do GESTO e nao do degrau -- por isso nao estao dentro do `Avaliar` e precisam
	/// estar aqui. E quem entra na forma continua sendo o `EntrarNaForma`, o mesmo do C e o mesmo do
	/// despertar assistido: escrever `pl.Forma.Atual` na mao daria uma transformacao sem buff, sem
	/// teto de Ki novo, sem cena e sem aura -- ver o cabecalho dele.
	/// ================================================================================
	/// </summary>
	private void TransformarPara(ServerPlayer pl, string id)
	{
		if (!TemEscada(pl)) { Avisar(pl, "sua raca nao tem essa escada de transformacao."); return; }

		// VOLTAR AO NORMAL E O RAMO DE DESCIDA DE SEMPRE, e nao um `Entrar(base)` escrito aqui: o
		// recuo tem regra propria (o Frost Demon recolhe a casca um degrau por vez, ver
		// `ParaOndeSeRecua`), e uma segunda escrita dela daria ao jogador com tecla um recuo
		// diferente do que a tecla X faz.
		if (id == Catalogo.IdBase) { Transformar(pl, subir: false); return; }

		if (Catalogo.Def(id) is not { } d) { Avisar(pl, "essa forma nao existe."); return; }
		if (CaidoPraForma(pl)) { Avisar(pl, "nao da, caido."); return; }
		if (LarvaRecusaAForma(pl)) return;   // (2026-10-17) a carapaca sela
		if (FeraRecusaAForma(pl)) return;    // (2026-12-06, o pedido 301) nem pela tecla de forma
		if (!AscendePorDecisao(pl)) return;

		EstadoDeForma est = pl.Forma;
		PerfilDeFormas perfil = Perfil(pl);
		double kiFracao = pl.Ficha.MaxKi > 0 ? pl.Ficha.Ki / pl.Ficha.MaxKi : 1;

		// `pelaTecla`: a forma divina ja usada e a com 50% de maestria nela vao direto (2026-10-23) -- ver o cabecalho
		RecusaForma r = est.Avaliar(id, pl.Ficha.BP, kiFracao, caido: false, perfil, pelaTecla: true);
		if (r != RecusaForma.Pode) { Avisar(pl, FraseDaRecusa(est, d, r, pl)); return; }

		EntrarNaForma(pl, d);
	}

	/// <summary>
	/// ============================ PRA ONDE ESTE CORPO RECUA -- E POR QUE NAO E SEMPRE A BASE ============================
	/// Duas respostas, e a segunda so existe por causa do Frost Demon:
	///
	///   * **UM DEGRAU**, quando o degrau imediatamente abaixo nao e mais forte que a base. E o
	///     `revertIcer()` do original (`IcerTransform.dm:116-127`, `fd_form--`): o Mutante escapa do
	///     descontrole recolhendo a casca aos poucos -- da forma base pra 4a, da 4a pra 3a --, e cada
	///     parada dessas e uma forma em que ele consegue viver enquanto a maestria nao alcanca a de
	///     cima. Saltar direto pro fundo do poco tiraria dele exatamente as tres formas que a
	///     maestria destrava (`FormasDeFrost.DegrauEstavel`);
	///   * **O PISO** (<see cref="Catalogo.PisoDaEscada"/>, que pra quase todo mundo e a propria
	///     base) em todo o resto.
	///
	/// ============================ A PERGUNTA E `PodeSerRepouso`, E ELA JA ERA UMA -- SO NAO ERA ESTA ============================
	/// Ela le como uma frase: **"o degrau de baixo e casca (ou e a propria base)? entao recuar e
	/// afrouxar um ponto. Senao, recuar e sair da transformacao."**
	///
	/// ESTA CONDICAO ERA `abaixo.Mult[0] &lt;= 1` ESCRITO A MAO AQUI, e vinha acompanhada da promessa
	/// *"conferido entrada por entrada no catalogo de hoje: nenhum deles passa"*. **A promessa
	/// envelheceu e a bancada pegou** (`GameServer.RaciaisTeste`, secao 6): o `heran1` tem
	/// `Mult[0] == 1` -- porque na linha Heran o `Mult` **nao e o multiplicador**, e a CURVA dele
	/// (`FormaDef.BaseDaClasse` e quem diz por quanto ela multiplica: 1,30x no Omega, 3x no
	/// Low-Class). Ler o array cru chamava de "casca" a forma Max Power, e recuar do True Max Power
	/// parava nela em vez de voltar ao normal -- o que o DM nao faz: o Heran usa a MESMA var `ssj`
	/// do Saiyajin (`HeranBuff.dm:97` e `:193` fazem `ssj=1` / `ssj=2`), e sair e `ssj = 0`.
	///
	/// O CONSERTO E TROCAR A COPIA PELA PERGUNTA QUE JA EXISTIA. `Catalogo.PodeSerRepouso` responde
	/// exatamente "este degrau e casca?" -- e ela nao le so o `Mult`: exige tambem que o degrau nao
	/// cobre NADA (porta de BP, maestria, ki divino, flag de skill, raiva). O `heran1` cobra
	/// `ssjat`, entao cai fora por onde deveria ter caido desde o comeco, e as quatro supressoes do
	/// Frost Demon continuam passando por serem o que sao. Duas escritas da mesma regra viraram uma.
	///
	/// Ou seja: esta funcao muda o comportamento de EXATAMENTE uma raca, sem citar raca nenhuma.
	/// ======================================================================================================================
	/// </summary>
	private static string ParaOndeSeRecua(EstadoDeForma est, PerfilDeFormas perfil)
	{
		string piso = Catalogo.IdDoPiso(perfil);
		if (est.Def is not { } agora) return piso;

		if (Catalogo.DegrauAbaixo(agora) is { } abaixo
			&& Catalogo.PodeSerRepouso(abaixo)
			&& est.Avaliar(abaixo.Id, bpBase: double.MaxValue, kiFracao: 1,
						   caido: false, perfil) == RecusaForma.Pode)
			return abaixo.Id;

		return piso;
	}

	/// <summary>
	/// ASSUMIR A FORMA -- tudo o que acontece DEPOIS de o degrau ter sido escolhido e aprovado.
	///
	/// ============================ POR QUE ISTO SAIU DO `Transformar` ============================
	/// Porque agora ha DOIS gestos que chegam ate aqui: a tecla C (`Transformar`) e o **despertar
	/// assistido por um mestre** (`GameServer.Mestre.DespertarAssistido`). O DM tem o mesmo par --
	/// la o `mst_form_apply` (`MasterStudent.dm:361`) chama a proc canonica (`SSj()`, `SSj2()`,
	/// `Restrained_SSj()`) em vez de escrever `ssj = 1` na mao, e o comentario dele diz o porque:
	/// quem seta a forma por fora perde tudo o que a proc faz.
	///
	/// Aqui o "tudo" e concreto e caro de reescrever: o Ki cheio na estreia, o multiplicador que sai
	/// pela MESMA conta do buff, o log, o nome com maestria, o anuncio pra zona (que carrega
	/// cinematica, clima, cabelo e aura). Um segundo caminho que fizesse metade disso daria um
	/// despertar assistido sem cena e sem aura -- e ninguem ligaria o defeito ao mestre.
	/// ======================================================================================
	/// </summary>
	/// <param name="semCena">
	/// Este degrau e so PASSAGEM: a raiva subindo sozinha pelas formas que ja sao do personagem ate a que ela
	/// estreia (`DespertarPelaRaiva`, `GameServer.Raiva.cs`). Tudo o mais acontece igual -- o buff, o Ki levado
	/// na razao, a frase, o anuncio que veste o corpo na tela de todo mundo --, menos a cinematica: a do
	/// instante e a da forma nova, que entra logo em seguida por este mesmo metodo.
	/// </param>
	private void EntrarNaForma(ServerPlayer pl, FormaDef alvo, bool semCena = false)
	{
		// ENTRAR NUMA FORMA QUE NAO SUSTENTA O KAIO-KEN O APAGA, de graca (a saida voluntaria, sem a conta do nocaute) -- o Deus
		// (v0.3.0, *"o god n pode usar kaioken junto"*) e todo Super Saiyajin menos o Blue de classe baixa ou media (v0.4.2; a
		// regra e `Jandirus.Core.Skills.Kaioken.VetoDaForma`). O botao recusa acender nela, e quem ja estava aceso perde o buff
		// aqui, antes de o buff da forma entrar: o Kaio-ken da base nao atravessa o SSJ1 a caminho do Blue.
		if (TemBuff(pl, BuffKaiokenG2) && VetoDoKaiokenG2(pl, alvo) is var veto && veto != Jandirus.Core.Skills.Kaioken.Veto.Nenhum)
		{
			Avisar(pl, Jandirus.Core.Skills.Kaioken.FraseDoVeto(veto, alvo));
			ReverterKaiokenG2(pl, porKO: false);
		}

		EstadoDeForma est = pl.Forma;
		string anterior = est.Atual;
		bool primeira = est.Entrar(alvo.Id);
		AplicarForma(pl);

		// A FORMA DE DISCIPLINA RENOVA A ENERGIA ATUAL (80 na primeira, 100 na segunda -- `UltraInstinct.dm:466`,
		// `UltraEgo.dm:540`). Pra toda outra forma a chamada sai na primeira linha. Ver `RenovarEnergiaNaForma`.
		RenovarEnergiaNaForma(pl, alvo.Id);

		// KI CHEIO AO DESPERTAR. E o que o original faz nas primeiras vezes e o que transforma a
		// cena: a forma nova nao pode nascer sem folego pra ser usada.
		//
		// ============================ ENCHER NAO PODE ESVAZIAR ============================
		// Isto era `pl.Ficha.Ki = pl.Ficha.MaxKi` seco, e ERA o defeito que o dono relatou: *"ao
		// travar o ki ao se transformar, ele volta pro 100%, oq n deveria acontecer"*. Medido no
		// funil, com o corpo a 190%: 266/140 antes, 532/280 depois do `AplicarForma` (a razao
		// atravessa intacta, como ele promete) e 280/280 DEPOIS DESTA LINHA. Nao "cai pra 40%",
		// nao "some" -- volta pro 100% cravado, exatamente a frase do dono. E como toda conta nova
		// estreia todo degrau, ele via em toda subida.
		//
		// A DOENCA E A MESMA DO `Nutricao.cs:134`: um PRESENTE escrito como atribuicao absoluta
		// vira um CORTE pra quem ja estava acima do teto. O original nunca corta -- `Power
		// Control.dm:151` (`Energy_Draw`) deixa o Ki passar do `MaxKi` de proposito, e o
		// `CheckPowerMod` (`Power Control.dm:113-134`) so faz o excesso VAZAR devagar, com dano
		// acima do `kicapacity`. Sobrecarga se perde pagando, nunca por decreto.
		//
		// `Math.Max` E NAO UM PORTAO `if (Ki < MaxKi)`: os dois dao o mesmo numero, mas o `Max`
		// diz a regra numa expressao so -- "o despertar nao deixa ninguem abaixo do cheio" -- em
		// vez de esconde-la num `if` que a proxima pessoa le como "as vezes nao enche".
		//
		// E O TETO ABSOLUTO CONTINUA DE PE, porque nao e este: quem limita a sobrecarga e o dono
		// dela, o `CargaDeKi.TetoDeCarga` (`MaxKi * powerupcap`) e o `PrecoDoExcesso` (que cobra
		// folego e machuca acima do `kicapacity`). 100% nunca foi teto de Ki -- e so o tamanho
		// nominal do tanque.
		// =================================================================================
		if (primeira) pl.Ficha.Ki = Math.Max(pl.Ficha.MaxKi, pl.Ficha.Ki);

		// PELO `MultiplicadorDaForma` E NAO PELO `est.Multiplicador`: o `ssjBuff` logo acima ja saiu
		// com o fator do cargo, e duas contas diferentes pro mesmo numero e como o chat passaria a
		// anunciar 60x num corpo que esta em 75x. Ver `MultiplicadorDaForma`.
		double mostrado = MultiplicadorDaForma(pl);

		// `BP x mostrado` NAO DA O `expressedBP` DA LINHA ABAIXO, e nao ha nada a consertar: um e o BP
		// base e o outro e o poder, com idade, estado do corpo, gravidade e raiva no meio (taxonomia no
		// topo do `Fighter.Power.cs`). E subir a MESMA forma duas vezes tambem nao repete o numero: o
		// `kiratio` entra na conta, a forma nao masterizada drena Ki e a razao atravessa a volta pra
		// base -- o segundo Super Saiyajin do dia sai mais fraco que o primeiro, de proposito.
		GD.Print($"[server] {pl.Name}: {anterior} -> {alvo.Id} "
				 + $"(x{mostrado:0.##}, BP {pl.Ficha.BP:N0} -> {pl.Ficha.expressedBP:N0})"
				 + (primeira ? "  <- PRIMEIRA VEZ" : ""));

		// O NOME PELO FUNIL. Este e o texto que o jogador mais le no jogo inteiro -- toda subida de
		// forma passa por aqui --, e e a segunda metade do pedido do dono: quem dominou o Super
		// Saiyajin tem que ouvir "Super Saiyajin Grade 4" no mesmo instante em que o cabelo vira o
		// `SSjFP`. Os dois saem do mesmo fato (`Dominou`), que e o mesmo que vai no `S2C.Forma`.
		// (2026-10-26) E PELA RACA: o SSJ2 e o SSJ3 do bio-androide se anunciam "Super Perfeito" e "Super Perfeito 2" (`Catalogo.NomeNoBio`).
		string nome = Catalogo.NomeDe(alvo, Dominou(pl, alvo.Id), pl.Race);
		Avisar(pl, primeira
			? $"VOCE DESPERTA: {nome}!"
			: $"{nome} (x{mostrado:0.##}).");

		AnunciarForma(pl, anterior, alvo.Id, primeira, semCena);
	}

	/// <summary>A mensagem que explica o que falta. Ver o comentario de `Avaliar`.</summary>
	// DEIXOU DE SER `static` porque a recusa `SemHabilidade` nomeia a SKILL, e o catalogo de skills
	// mora no `_skills` da instancia. Passa-lo por parametro so empurraria o mesmo acoplamento pro
	// unico chamador.
	private string PorQueNao(EstadoDeForma est, ServerPlayer pl, PerfilDeFormas perfil)
	{
		// procura o degrau mais barato a partir daqui e conta o que falta NELE
		FormaDef? candidato = null;
		RecusaForma pior = RecusaForma.JaEsta;
		foreach (FormaDef d in Catalogo.Todas)
		{
			if (d.Id == est.Atual || d.Id == Catalogo.IdBase) continue;

			// O DEGRAU QUE O JOGADOR TIROU DO CAMINHO NAO EXPLICA NADA. Com os grades desligados, o
			// Grade 2 vinha antes do SSJ2 nesta varredura (ordem 15 contra 20) e respondia por ele:
			// quem pedisse o SSJ2 sem maestria ouviria "voce precisa de 50% de maestria no Super
			// Saiyajin", que e a porta do GRADE. Mesmo funil do `Proxima` -- ver `NoCaminhoDoC`.
			if (!est.NoCaminhoDoC(d)) continue;

			// (2026-10-30, o pedido 182) A FORMA DE UMA DISCIPLINA QUE ESTE CORPO NAO APRENDEU TAMBEM NAO EXPLICA NADA, pelo argumento da
			// `NaoConcedida` aqui embaixo. Com o ki divino em 70% e nenhuma das duas escolhida, o `Catalogo.AbrirLinhas` abre o Ultra
			// Instinto E o Ultra Ego, e o C no topo de qualquer escada respondia com o Ultra Instinct -Sign- a quem nunca pegou a skill (o
			// relato do dono, num bio-androide na Super Perfeita 2). A tecla de forma, que NOMEIA a forma, continua ouvindo o que falta.
			if (DisciplinaQueNaoAprendeu(pl, d)) continue;

			RecusaForma r = est.Avaliar(d.Id, pl.Ficha.BP,
										pl.Ficha.MaxKi > 0 ? pl.Ficha.Ki / pl.Ficha.MaxKi : 1,
										CaidoPraForma(pl), perfil);
			// LinhaFechada NAO E RECUSA A MOSTRAR: aquela escada nao e desta pessoa, e dizer "voce
			// precisa ser Legendary Primal" pra um Saiyajin comum e contar de um jogo que nao e o
			// dele. ForaDeOrdem tambem sai -- e so "voce ainda nao chegou ali".
			//
			// ============================ E `Pode` NAO E UMA RECUSA ============================
			// Achado pela bancada (`--formasteste`, "a recusa manda virar OOZARU DOURADO"): esta funcao so
			// e chamada quando `Proxima` devolveu NULO, ou seja quando nada que este corpo pode assumir e
			// mais forte do que a forma em que ele ja esta. Mas `Avaliar` nao sabe disso -- ela responde
			// `Pode` pra QUALQUER degrau alcancavel, inclusive os que ficaram pra tras. Varrendo o catalogo
			// de cima, o primeiro achado a partir do SSJ3 era o proprio SSJ1: recusa nenhuma, `break`, e a
			// mensagem caia no `_ => "ainda nao."`.
			//
			// O estrago era exatamente o que o comentario do `SemFormaAnterior` la embaixo diz que a
			// mensagem existe pra evitar: quem tinha BP de sobra pro SSJ4 apertava C, ouvia "ainda nao" e
			// nao tinha como saber que o que faltava era ter virado Oozaru Dourado. A frase estava escrita,
			// testada no Core e INALCANCAVEL em jogo -- a falha assinatura deste port, mais uma vez.
			// ==============================================================================
			//
			// `NaoConcedida` SAI PELO MESMO MOTIVO DA `LinhaFechada`, e o caso e o Mistico: ele e um
			// dom que um Kaioshin da, e quem nao recebeu nao tem como saber que existe. Deixa-la
			// passar poria TODO jogador que aperta C sem ter pra onde subir a ouvir o nome de uma
			// forma que ele nao pode buscar -- e pior, a busca-la.
			if (r is RecusaForma.Pode or RecusaForma.ForaDeOrdem or RecusaForma.JaEsta
					or RecusaForma.LinhaFechada or RecusaForma.SemLinhagem or RecusaForma.SemClasse
					or RecusaForma.NaoConcedida) continue;
			candidato = d; pior = r; break;
		}
		if (candidato == null) return "nao ha mais degrau acima deste.";

		return FraseDaRecusa(est, candidato, pior, pl);
	}

	/// <summary>(2026-10-30, o pedido 182) A forma e de uma disciplina divina (Ultra Instinto, Poder da Destruicao) que este corpo nao aprendeu?</summary>
	private static bool DisciplinaQueNaoAprendeu(ServerPlayer pl, FormaDef d) =>
		(d.PedeProficienciaUi > 0 && !pl.UltraInstinct.Aprendida)
		|| (d.PedeEnergiaUe > 0 && !pl.PoderDaDestruicao.Aprendida);

	/// <summary>
	/// A FRASE DE UMA RECUSA -- o texto que o jogador le quando uma forma nao vem.
	///
	/// ============================ ELA SAIU DO `PorQueNao` PORQUE AGORA HA DOIS PERGUNTADORES ============================
	/// O `PorQueNao` responde a pergunta ABERTA da tecla C ("nao subi, por que?"): ele varre o catalogo
	/// atras do degrau mais barato e conta o que falta NELE. O `TransformarPara` responde a pergunta
	/// FECHADA da tecla de forma ("por que nao virei Blue?"), e ali o degrau ja e conhecido -- nao ha
	/// o que varrer.
	///
	/// O que os dois compartilham e exatamente isto: as frases. Duplica-las teria dado ao jogador dois
	/// textos pra a mesma falta, divergindo no primeiro ajuste -- e o pior deles seria o `SemPoder`,
	/// que e escrito SEM NUMERO de proposito (o limiar e sorteado por personagem, e dize-lo entrega de
	/// graca o que o jogo quer que se descubra tentando). Uma copia esquecida teria vazado o numero.
	/// ==============================================================================================================
	/// </summary>
	/// <param name="pl">Quem ouve: a raca (2026-10-26: o SSJ2 e o SSJ3 do bio-androide tem nome proprio, `Catalogo.NomeNoBio`) e (2026-10-30)
	/// a maestria do Ultra Instinto.</param>
	private string FraseDaRecusa(EstadoDeForma est, FormaDef candidato, RecusaForma pior, ServerPlayer pl)
	{
		string raca = pl.Race;
		string nome = Catalogo.NomeDe(candidato, est.Maestria, raca);
		string anterior = Catalogo.Anterior(candidato) is { } ant
			? Catalogo.NomeDe(ant, est.Maestria, raca) : "a forma anterior";

		// ============================ A MAESTRIA NEM SEMPRE E DO DEGRAU ANTERIOR ============================
		// `PedeMaestriaDe` existe justamente pra apontar pra OUTRA forma, e o SSJ4 e o caso: ele
		// cobra 100% no Oozaru Dourado, que nao e o degrau anterior dele (o anterior e o SSJ3).
		// A mensagem lia o anterior fixo e teria mandado o jogador dominar o SSJ3 -- horas na forma
		// errada, com o jogo dizendo que era essa. Sem esta linha o gate novo do SSJ4 nasceria
		// mentindo, que e pior que nao existir.
		// ================================================================================================
		FormaDef? cobra = Catalogo.Def(candidato.PedeMaestriaDe) ?? Catalogo.Anterior(candidato);
		string deQuem = cobra != null ? Catalogo.NomeDe(cobra, est.Maestria, raca) : anterior;
		double tenho = est.Maestria.De(cobra?.Id);

		return pior switch
		{
			// SEM NUMERO. Esta frase desfazia sozinha a reforma da aba Forms: o limiar saia da tela e
			// voltava pela mensagem de erro. E o limiar e SORTEADO por personagem -- dize-lo entrega
			// de graca o que o jogo quer que se descubra tentando.
			RecusaForma.SemPoder => $"{nome} ainda esta alem do seu alcance.",
			// (2026-10-30, o pedido 182) O `SemMaestria` DAS FORMAS DO ULTRA INSTINTO E A MAESTRIA DA DISCIPLINA (o passo 7 do `Avaliar`), e
			// nao a da forma anterior: o Sign nao tem forma anterior nem `PedeMaestria`, e a frase saia "0% de maestria em a forma anterior
			// (voce tem 0%)". Mesmo molde da linha de baixo, que e o que o dicionario de ingles ja traduz.
			RecusaForma.SemMaestria when candidato.PedeMaestria <= 0 && candidato.PedeProficienciaUi > 0 =>
				$"{nome} pede {candidato.PedeProficienciaUi:0}% de maestria em {Disciplinas.UltraInstinct.Nome} "
				+ $"(voce tem {(pl.UltraInstinct.Aprendida ? pl.UltraInstinct.Real : 0):0.#}%).",
			// (2026-10-30, o pedido 186) AS OUTRAS MAESTRIAS DO BLUE (o passo 7b do `Avaliar`): a primeira que falta, no mesmo molde -- sem esta
			// linha a frase leria o `PedeMaestria` dele, que e zero, e diria "0% de maestria em Super Saiyajin God".
			RecusaForma.SemMaestria when OutraMaestriaQueFalta(est, candidato) is { } falta =>
				$"{nome} pede {falta.Pct:0}% de maestria em "
				+ $"{(Catalogo.Def(falta.Forma) is { } outra ? Catalogo.NomeDe(outra, est.Maestria, raca) : falta.Forma)} "
				+ $"(voce tem {est.Maestria.De(falta.Forma):0.#}%).",
			RecusaForma.SemMaestria => $"{nome} pede {candidato.PedeMaestria:0}% de maestria em "
									 + $"{deQuem} (voce tem {tenho:0.#}%).",
			// ESTA E A MENSAGEM QUE MAIS ECONOMIZA TEMPO DO JOGADOR: sem ela, quem tem BP de sobra
			// pro SSJ4 treina por horas sem saber que o que falta e ter virado Oozaru Dourado.
			RecusaForma.SemFormaAnterior =>
				$"{nome} exige que voce ja tenha assumido "
				+ $"{(Catalogo.Def(candidato.PedeFormaDespertada) is { } exigida
					   ? Catalogo.NomeDe(exigida, est.Maestria, raca) : "outra forma")} ao menos uma vez.",
			// (2026-10-16) O `0` E O KI DIVINO DESPERTO (o SSG, o Limit Breaker do Primal): a frase diz isso, e nao "0% de maestria"
			RecusaForma.SemGodKi => candidato.PedeGodKi <= 0
				? $"{nome} pede o ki divino desperto."
				: $"{nome} pede {candidato.PedeGodKi:0}% de maestria no ki divino.",
			// ESTA FRASE TEM QUE DESENSINAR, e por isso ela nao diz "falta X": quem a ouve ja tem
			// tudo o que se treina (poder, degrau anterior, ki divino) e a unica coisa que falta
			// nao se busca. Dizer "voce precisa de furia" mandaria a pessoa procurar briga; dizer
			// que a forma nao se alcanca querendo e o que o despertar e no original.
			// Ela NAO e filtrada como a `NaoConcedida`: aqui o jogador ja sabe que a forma existe.
			//
			// SAO DUAS FRASES PORQUE SAO DUAS PORTAS (ver `Catalogo.RaivaExigida`), e uma frase so
			// mentiria pra metade de quem a ouve. A do Beast e a da dor que nao se busca: so a furia
			// extrema o abre. A das outras formas de raiva diz as DUAS coisas que o jogador nao tem
			// como ver na tela -- que basta alguem seu CAIR, e que a dor maior cobra menos poder (o
			// agio da raiva comum, `FormaDef.AgioNaRaivaComum`). Sem numero nenhum: o limiar e o agio
			// sao do personagem, e dize-los entregaria o BP que so o scouter mostra.
			RecusaForma.SemFuria => Catalogo.RaivaExigida(candidato) == NivelDeRaiva.Extrema
				? $"{nome} nao se alcanca querendo -- ele sai de uma dor que voce ainda "
				+ "nao teve."
				: $"{nome} nao vem de treino -- ele vem de ver alguem seu cair na sua "
				+ "frente. E quanto maior a dor, menos poder ele pede.",
			// A RAIVA ESTA ACESA E A PORTA ESTA PAGA: o que falta e a diferenca entre as duas raivas
			// (passo 9b do `Avaliar`). A frase diz as duas saidas -- mais poder, ou uma dor maior -- e
			// nao diz quanto.
			RecusaForma.SemPoderPraRaivaComum =>
				$"{nome} quase vem -- mas a raiva que voce sente pede mais poder do que voce tem. "
				+ "So uma dor maior o traria agora.",
			RecusaForma.SemPoderPraIrritado =>
				$"{nome} quase vem -- mas irritado assim ele pede bem mais poder do que você tem. "
				+ "Uma raiva de verdade o traria por menos.",
			RecusaForma.SemEnergia => $"{nome} pede mais energia de Ultra Ego.",

			// ============================ A UNICA RECUSA QUE SE RESOLVE NA LOJA ============================
			// Todas as outras mandam TREINAR, ESPERAR ou NAO PROCURAR. Esta manda gastar um ponto de
			// marco, e por isso ela nomeia a skill em vez de descrever a falta: "voce ainda nao
			// aprendeu isso" deixaria o Namekuseijin procurando na aba errada. `NomesLegiveis` ja
			// traduz o path do DM (`/datum/skill/namek/SuperNamek`) pro nome que a loja mostra, e usar
			// outra fonte aqui daria dois nomes pra a mesma compra.
			//
			// ELA NAO E FILTRADA como a `NaoConcedida` e a `LinhaFechada`: ao contrario do Mistico
			// (dom de outro jogador) e das linhas de outra raca, esta forma E deste personagem e esta
			// a um clique -- esconde-la seria esconder o proprio caminho.
			// ==========================================================================================
			RecusaForma.SemHabilidade =>
				$"{nome} pede uma habilidade que voce ainda nao comprou"
				+ (SkillDaFlag(candidato) is { } skill ? $" -- {skill}." : "."),
			RecusaForma.SemKi => "Ki baixo demais pra sustentar a forma.",
			RecusaForma.Caido => "nao da, caido.",

			// ============================ AS CINCO DE BAIXO SO SAEM PELA PERGUNTA FECHADA ============================
			// O `PorQueNao` FILTRA todas elas antes de chegar aqui (ver o `continue` la em cima), e por
			// bons motivos: `LinhaFechada` e `NaoConcedida` contariam de um jogo que nao e o desta
			// pessoa, e `ForaDeOrdem` num sorteio de degrau e so "voce ainda nao chegou ali".
			//
			// Na pergunta FECHADA elas invertem de valor, porque o jogador NOMEOU a forma: quem ligou
			// uma tecla ao Super Saiyajin 3 e apertou na base precisa ouvir que falta o degrau do meio,
			// e nao "ainda nao". E essa e a frase mais importante desta tela inteira -- ela e o que
			// diz QUANDO a tecla de forma salta (2026-10-23) e quando ainda nao. Ver `TransformarPara`.
			// ==================================================================================================
			// (2026-10-23) E A TECLA PULA DEGRAU com 50% de maestria NA PROPRIA FORMA (a divina ja usada nem pede maestria, e nem chega
			// aqui): a frase diz quanto falta. A forma que o corpo nunca assumiu ouve a outra metade da regra -- e a maestria dela nao e
			// citada, porque a barra unica do Frost Demon a daria a uma forma em que ele nunca esteve. Ver `EstadoDeForma.VaiDiretoPelaTecla`.
			RecusaForma.ForaDeOrdem => est.Despertou(candidato.Id)
				? $"{nome} vem depois de {anterior} -- a tecla só pula degrau com {EstadoDeForma.MaestriaQuePulaDegrau:0}% de maestria "
				  + $"em {nome} (você tem {est.Maestria.De(candidato.Id):0.#}%)."
				: $"{nome} vem depois de {anterior} -- a tecla só pula degrau numa forma que você já assumiu.",
			RecusaForma.JaEsta => $"voce ja esta em {nome}.",
			RecusaForma.LinhaFechada => $"{nome} nao e uma forma sua.",
			RecusaForma.NaoConcedida => $"{nome} nao se treina: alguem precisa te conceder.",
			RecusaForma.SemLinhagem or RecusaForma.SemClasse =>
				$"{nome} nao e da sua linhagem.",

			_ => "ainda nao.",
		};
	}

	/// <summary>
	/// (2026-10-30, o pedido 186) A PRIMEIRA DAS OUTRAS MAESTRIAS DA FORMA QUE ESTE CORPO AINDA NAO TEM, ou nulo -- a pergunta do passo 7b do
	/// `Avaliar`, na mesma ordem (ver `FormaDef.PedeOutrasMaestrias`).
	/// </summary>
	private static (string Forma, double Pct)? OutraMaestriaQueFalta(EstadoDeForma est, FormaDef d)
	{
		foreach ((string forma, double pct) in d.PedeOutrasMaestrias)
			if (est.Maestria.De(forma) < pct) return (forma, pct);
		return null;
	}

	/// <summary>
	/// ============================ QUE SKILL ESCREVE A FLAG QUE ESTA FORMA PEDE ============================
	/// Nulo quando a forma nao pede flag nenhuma, ou quando nenhuma skill do catalogo a escreve.
	///
	/// **E UMA BUSCA E NAO UMA TABELA**, e essa e a unica coisa interessante desta funcao. A tentacao
	/// era um `switch (flag) { "snamek" => "Super Namekuseijin", ... }` -- tres linhas, imediato, e
	/// uma SEGUNDA verdade sobre quem destrava o que. O `skills.json` sai do DM pelo pipeline: no dia
	/// em que o nome da skill mudar la, ou em que outra skill passar a escrever a mesma flag, a
	/// tabela mentiria e ninguem notaria, porque a mensagem so aparece pra quem ainda NAO tem a
	/// forma -- ou seja, pra quem nao sabe qual e o nome certo.
	///
	/// Varrer o catalogo inteiro e barato aqui: isto roda quando um jogador aperta C e nao ha degrau
	/// acima, nunca no tique.
	/// =================================================================================================
	/// </summary>
	private string? SkillDaFlag(FormaDef d)
	{
		if (d.PedeFlag is not { } flag || _skills == null) return null;

		// A MAIOR DAS CANDIDATAS, e nao a primeira: a flag do Alien vale 2 e uma skill que escrevesse
		// `hasayyform = 1` nao seria a que abre a 2a forma. `Totalizar` ja resolve empate pelo maior
		// valor (`EfeitosDeSkill`, canal de ATRIBUICAO) -- a mesma regra, aqui.
		Jandirus.Core.Skills.Skill? melhor = null;
		foreach (Jandirus.Core.Skills.Skill s in _skills.Todas)
		{
			if (!s.Flags.TryGetValue(flag.Campo, out double v) || v < flag.Minimo) continue;
			if (melhor == null || v > melhor.Flags[flag.Campo]) melhor = s;
		}
		return melhor?.Nome;
	}

	/// <summary>
	/// DEFEITO INJETADO (bancada `--formasteste`, a secao dos grades): o mod de OFENSIVA da forma vaza pro
	/// multiplicador de poder -- o Grade 3 "que soca mais forte" passaria a marcar mais BP, que e exatamente o
	/// que o canal de stats existe pra NAO fazer (stat de forma e `statify`, nao `powerlevel`). Lido pela propria
	/// <see cref="AplicarForma"/>. Falso em jogo, sempre.
	/// </summary>
	internal bool ModDeFormaVazaProPoderDeTeste;

	/// <summary>
	/// Escreve o multiplicador na ficha. E o unico lugar que mexe no `ssjBuff`.
	///
	/// INTERNAL e nao private porque a proporcao de Ki (abaixo) so se prova rodando ESTE metodo: ela
	/// nasce e morre dentro dele, e um teste que refizesse a conta provaria a conta do teste. Ver a
	/// bancada `--diagforma` (`RoboDeForma.AProporcaoDeKi`).
	///
	/// DEIXOU DE SER `static` quando o fator do cargo entrou: o multiplicador passou a depender de
	/// QUEM PORTA O TITULO (`MultiplicadorDaForma` -> `CargoDe`), e os cargos moram no `_tronos` da
	/// instancia do servidor. Reproduzir a leitura num campo do `ServerPlayer` daria uma segunda
	/// verdade sobre o trono, que e exatamente o que o `CargoDe` existe pra impedir.
	/// </summary>
	internal void AplicarForma(ServerPlayer pl)
	{
		// ============================ A PROPORCAO DE KI ATRAVESSA A TROCA DE FORMA ============================
		// Regra do dono: *"se o ki do player no ssj1 for 200/200 ou seja 100% ao voltar pra base ele vai
		// ficar com 100/100 pq ainda e 100%"*.
		//
		// A razao e lida ANTES de qualquer coisa deste metodo -- antes do `ssjBuff` inclusive --, porque
		// o `MaxKi` e derivado dos dois (`Statify` o recalcula a partir do BP e do `trueKiMod`), e ler
		// depois seria medir a razao contra um teto que ja mudou.
		//
		// `MaxKi <= 0` E CASO REAL, nao paranoia -- mas NAO pelo motivo que estava escrito aqui. Este
		// comentario dizia "um personagem que ainda nao passou por `Statify` nenhum tem teto zero", e
		// a bancada `--diagforma` reprovou em cima disso: `Fighter.MaxKi` NASCE em 100
		// (`Fighter.cs:38`), entao um lutador cru ja tem tanque.
		//
		// O caminho de verdade e outro e o projeto ja pisou nele: o `MaxKi` e um PRODUTO
		// (`Fighter.Statify.cs:118`) e basta um dos fatores zerar. O `KiMod = 0` esta documentado
		// logo abaixo daquela formula ("um KiMod zerado fazia log(8, 0) derrubar o statify a cada
		// tick"). Dividir por esse teto plantaria `NaN` no Ki -- que dali em diante contamina toda
		// comparacao (`NaN > x` e sempre falso, entao a forma nunca cairia por Ki zerado). O -1 marca
		// "nao ha razao a repor" sem inventar 0% nem 100%.
		// ================================================================================================
		double razaoDeKi = pl.Ficha.MaxKi > 0 ? pl.Ficha.Ki / pl.Ficha.MaxKi : -1;

		// O FATOR DO CARGO ENTRA AQUI, e so aqui: ver `MultiplicadorDaForma`. No DM ele e escrito no
		// mesmo campo (`container.formsBuff = ue_form_mult(...)`, `UltraEgo.dm:552`) e re-afirmado no
		// `Loop()` do buff (`:558`) -- e este metodo E o loop deste port, chamado de todo ponto que
		// muda o estado. Um Deus da Destruicao que perde o trono transformado volta a 60x no tique
		// seguinte, como la.
		// (2026-12-06, o pedido 301) O OOZARU DOURADO MORA NESTE MESMO CAMPO (18x; 20x no Lendario Primal), e este metodo e chamado de muitos
		// lugares que nao sao a escada (o cargo, a tecnologia, o admin): com o Dourado aceso e a escada na base ele reescrevia o campo com o 1x da
		// base, e o macaco ficava dourado so no desenho (medido em 2026-12-06: 18 -> 1). Enquanto o Dourado dura, o numero do campo e o dele.
		pl.Ficha.ssjBuff = pl.Oozaru == FormaOozaru.Dourado ? Oozaru.Multiplicador(pl.Oozaru, pl.Class) : MultiplicadorDaForma(pl);
		// (2026-10-23) E A ASCENSAO, NA MESMA DECISAO: a forma absoluta toma o lugar dela, e o poder que o `RepercutirPoder` la embaixo
		// calcula ja tem de sair sem ela -- ver `GameServer.Ascensao.cs`.
		AfirmarAAscensao(pl);

		// O TETO DE KI DA FORMA -- e este era o elo que faltava. O catalogo tinha a escada inteira
		// e ninguem consumia: as 36 entradas valiam 1,0x de teto, entao virar Super Saiyajin nao
		// aumentava o tanque em nada. `Statify` ja multiplica o `MaxKi` por `trueKiMod`
		// (`Fighter.Statify.cs:118`); so faltava alguem escrever nele.
		//
		// Escrito AQUI porque este e "o unico lugar que mexe no ssjBuff" -- teto e multiplicador
		// sao a mesma decisao (que forma esta ativa) e separa-los criaria duas verdades.
		Jandirus.Core.Forms.FormaDef? def = Jandirus.Core.Forms.Catalogo.Def(pl.Forma.Atual);
		pl.Ficha.trueKiMod = Jandirus.Core.Forms.Catalogo.TetoDeKi(def, pl.Ficha);

		// ============================ E OS STATS DA FORMA, PELA MESMA REGRA ============================
		// Terceira coisa que este metodo afirma, ao lado do `ssjBuff` e do `trueKiMod`, e pelo mesmo
		// motivo: forma, teto de Ki e stats sao UMA decisao so (qual entrada do catalogo esta ativa),
		// e separa-los criaria duas verdades. O dono: *"o ssj grade 2 e grade 3 n estao dando o DEBUFF
		// DE VELOCIDADE ... e tb n estao tendo os buffs de OFFENSIVE"*. Nao estavam porque o catalogo
		// nao tinha onde guardar isso -- agora tem (`FormaDef.Mods`), e vale pra qualquer entrada.
		//
		// AFIRMA, NAO ACUMULA -- e e isto que o torna seguro num metodo que roda TODO TIQUE
		// (`TickDaForma` reavalia o degrau de maestria a cada passada). Nao ha "desfazer": voltar pra
		// base escreve 1 em tudo porque `Mods` da base e nulo. Ver a regra de ouro do
		// `GameServer.Buffs` -- aqui ela nem chega a ser necessaria, porque nao existe delta guardado
		// pra divergir do estado real.
		//
		// FORA DO CANAL DE BUFF DE PROPOSITO: `DerrubarBuffs` limpa tudo no nocaute, e um buff de
		// forma limpo por ali deixaria os stats no valor da base com a forma ainda de pe -- calado,
		// e so ate o proximo tique reescrever. Campo afirmado nao tem esse estado intermediario.
		// ==============================================================================================
		Jandirus.Core.Forms.ModsDeForma m = def?.Mods ?? Jandirus.Core.Forms.Catalogo.SemMods;
		pl.Ficha.formaPhysoff = m.Physoff;
		pl.Ficha.formaPhysdef = m.Physdef;
		pl.Ficha.formaKioff = m.Kioff;
		pl.Ficha.formaKidef = m.Kidef;
		pl.Ficha.formaTecnica = m.Tecnica;
		pl.Ficha.formaSpeed = m.Speed;
		pl.Ficha.formaCadencia = m.Cadencia;
		if (ModDeFormaVazaProPoderDeTeste) pl.Ficha.ssjBuff *= m.Physoff;   // (bancada) ver o campo

		AfirmarOTamanho(pl);   // (2026-12-23, o pedido 482) a forma de corpo inchado deixa grande, e sair dela devolve o tamanho da criacao

		pl.Ficha.Statify();   // `MaxKi` e derivado: sem isto o teto novo so valeria no proximo tique

		// ============================ E A RAZAO VOLTA, CONTRA O TETO NOVO ============================
		// AQUI MORAVA UM CORTE, e ele foi DELETADO em vez de somado a isto -- acumular os dois daria
		// duas respostas pra a mesma pergunta. O corte aparava o Ki no teto da carga
		// (`MaxKi * powerupcap`) quando descer a escada derrubava o `MaxKi`; ele resolvia o sintoma
		// ("ao voltar pra base o ki fica brilhando de forma estranha") mas mentia sobre a causa: quem
		// estava com 200/200 em Super Saiyajin voltava pra base com 140/100, ou seja 140% -- ainda
		// sobrecarregado, so que menos. E quem SUBIA a escada mantinha o numero absoluto e via a barra
		// despencar de 100% pra 40% de graca.
		//
		// A regra do dono resolve os dois sentidos com uma conta so: a forma muda o TAMANHO do tanque,
		// nao o quanto dele esta cheio. 100% em SSJ1 e 100% na base; 30% subindo continua 30%.
		//
		// E DELETAR O CORTE E SEGURO PORQUE A RAZAO JA E O QUE O `powerupcap` LIMITA. O teto da carga e
		// `MaxKi * powerupcap`, ou seja ele e um teto de RAZAO disfarcado de valor absoluto -- e o
		// `powerupcap` sai das skills, nao da forma. Quem estava em 140% so pode ter chegado la porque
		// o `CargaDeKi.Passo` deixou; repor 140% do teto novo cai exatamente no mesmo lugar da regua.
		// Nao ha sobrecarga a ganhar na troca, que era tudo o que o corte protegia.
		//
		// ISTO TAMBEM RODA NO TICK (o `TickDaForma` chama este metodo todo tique pra reavaliar o
		// degrau de maestria), e ali e inofensivo de proposito: com o `MaxKi` inalterado a conta
		// devolve exatamente o Ki que entrou. O que ela faz no tique e acompanhar o teto quando a
		// maestria sobe um degrau no meio da luta -- que e a mesma regra, so que ao vivo.
		// ================================================================================================
		if (razaoDeKi >= 0) pl.Ficha.Ki = razaoDeKi * pl.Ficha.MaxKi;
		pl.SigAtributos = "";   // a aba Forms mostra maestria: forca o proximo pacote a sair

		// O PODER SAI JUNTO COM O MULTIPLICADOR -- ver `RepercutirPoder`. Depois da razao de Ki, e nao
		// antes: o `kiratio` e um dos fatores da conta (`Fighter.Power.cs:50`), e recalcular com o
		// tanque do teto ANTIGO daria o poder de um corpo que nao existe mais.
		RepercutirPoder(pl);
	}

	/// <summary>
	/// O `expressedBP` ACOMPANHA O `ssjBuff` NA HORA -- e nao no proximo tique de ficha.
	///
	/// ============================ POR QUE ISTO PRECISA EXISTIR ============================
	/// `AplicarForma` escreve o multiplicador e termina em `Statify()`, que cuida dos ATRIBUTOS e nao
	/// toca no poder. Quem transforma `ssjBuff` em `expressedBP` e o `PowerLevel()`, e ele so roda no
	/// `TickFichas` -- a cada 6 tiques, 5 Hz. Ou seja: por ate 200 ms depois de uma transformacao, o
	/// campo que o mundo inteiro le como "o poder desta pessoa" ainda era o da forma ANTERIOR.
	///
	/// Foi assim que o defeito apareceu (o `GD.Print` do `admin_forma` imprimindo o poder da forma
	/// velha), mas o print e o menor dos leitores. Nessa janela leem o mesmo campo:
	///   * o dano de soco e a guarda (`MeleeResolver` -> `BpModulus`);
	///   * o arremesso e o limiar de empurrao (`Empurrao.Limiar`, `ForcaDoVoo`);
	///   * a quebra de cenario, que e um LIMIAR (`Armadura`/`Estrago`: parede com `Resistance` acima
	///     do `expressedBP` simplesmente nao cai);
	///   * a ficha que vai pro cliente (`MandarFicha` -> HUD e aba Stats).
	/// Quem virasse SSJ e batesse no mesmo quadro batia com o punho da base. Consertar so o print
	/// deixaria os outros quatro de pe.
	///
	/// ============================ O QUE ENTRA E O QUE FICA DE FORA ============================
	/// `ClampAnger` + `PowerLevel` sao a ORDEM do `Fighter.Tick` (`Fighter.cs:392`), e e de proposito:
	/// o que este metodo promete e que o numero lido agora e IGUAL ao que o proximo tique calcularia.
	/// Uma ordem diferente daria um terceiro valor, e ai haveria duas verdades de novo.
	///
	/// `WeightTick` NAO entra, e nao por economia: ele tem marca d'agua (`weight_cap_hw = max(...)`,
	/// `Fighter.Training.cs:261`) alimentada pelo `expressedBP`. Chama-lo aqui deixaria a marca subir
	/// no pico da transformacao e ficar la -- um efeito PERMANENTE no sistema de peso a cada vez que
	/// alguem virasse Super Saiyajin. Acumulador so anda no tique dele.
	/// ======================================================================================
	/// </summary>
	private void RepercutirPoder(ServerPlayer pl)
	{
		// A RAIVA ANTES DO CORTE E DO PODER, que e a ordem do `Stats()` do DM: la o decaimento
		// (`Stats.dm:438-443`) roda no mesmo laco e ANTES de o `powerlevel()` ler o `angerBuff`.
		// Depois do `ClampAnger` o valor projetado seria usado sem teto por um quadro; depois do
		// `PowerLevel` ele so valeria no proximo. Ver `ProjetarRaiva`.
		ProjetarRaiva(pl);
		pl.Ficha.ClampAnger();
		pl.Ficha.PowerLevel(agoraMs: NowMs());
	}

	/// <summary>
	/// POR QUANTO TEMPO ESTE CORPO FICA PRESO PELA CENA QUE ACABOU DE COMECAR.
	///
	/// ============================ A MESMA CONTA DO CLIENTE, E SO ELA ============================
	/// `NoDegrau(def, degrau)` e literalmente a linha que o `World.AoMudarForma` roda pra escolher o
	/// roteiro, e `SegundosPreso` e o campo que a `Transformacao` usa pra soltar o corpo. Somar prazos
	/// aqui -- ou guardar a duracao TOTAL da cena (`Cinematica.Segundos`, que e maior) -- criaria uma
	/// segunda verdade sobre um numero que ja existe: o servidor descongelaria o Ki num instante e o
	/// cliente devolveria o controle noutro, e a diferenca so apareceria como "as vezes o Ki some".
	///
	/// ZERO EM TODO CAMINHO SEM CENA, e isso e regra e nao sobra: `DegrauDeCena.Nenhuma` (maestria
	/// >= 50%), a volta pra base, a saida do Oozaru Dourado pro SSJ4 (`semCena`) e a sincronia de quem
	/// entra na zona nao prendem corpo nenhum -- e o que nao prende nao congela.
	/// ========================================================================================
	/// </summary>
	/// (2026-10-19) <paramref name="instavel"/>: o Mutante entrando numa forma que nao segura -- a cena e a vermelha (ver
	/// `Cinematicas.NoDegrau`). O MESMO bit vai no `S2C.Forma`, e as duas pontas tiram o prazo da MESMA cena.
	private static void MarcarCena(ServerPlayer pl, FormaDef? d, DegrauDeCena degrau, bool instavel = false)
	{
		pl.CenaSegundos = d != null && Cinematicas.NoDegrau(d, degrau, instavel) is { } cena
			? cena.SegundosPreso
			: 0;
		// (2026-11-28, o pedido 264) E O PRAZO DA TRANSFORMACAO NO MESMO GESTO, EM TODA CHAMADA: toda cena de forma que nasce aqui -- a
		// cheia, a encurtada, a do Oozaru; venha da subida, do admin ou do recuo do proprio X -- cala o X enquanto prende o corpo (o
		// dono: *"Sim, em toda cena"*); a instantanea e a volta a base marcam zero, e a forma que cai no meio da cena leva a tranca
		// junto. (No pedido 263 era so a de estreia, pela `Cutscene.Vale`.) As cenas de outro dono nao passam por aqui, e por isso
		// nao tem este prazo.
		pl.FormaSegundos = pl.CenaSegundos;
		// (2026-11-29, o pedido 268) ...E O AVISO DO GESTO IGNORADO VOLTA A VALER: cada cena avisa uma vez (`IgnoradoPelaTransformacao`).
		pl.CenaAvisada = false;
	}

	/// <summary>
	/// O CORPO DESTE JOGADOR ESTA PRESO POR UMA CINEMATICA AGORA?
	///
	/// E o portao dos TRES relogios que mexem no Ki sozinhos -- o dreno da forma (aqui), a
	/// regeneracao e a carga (<see cref="TickDaCarga"/>) e o custo do voo (<see cref="TickDoVoo"/>).
	/// Os tres ja rodavam juntos no tique cheio "porque mexem no MESMO Ki"; agora eles param juntos
	/// pelo mesmo motivo.
	/// </summary>
	private static bool EmCena(ServerPlayer pl) => pl.CenaSegundos > 0;

	/// <summary>
	/// ESTE CORPO ESTA NO MEIO DA CENA DA PROPRIA TRANSFORMACAO? Enquanto esta, os TRES gestos de forma de quem joga saem calados, sem
	/// frase nenhuma: a tecla X (<see cref="ReverterOuLiberar"/> -- os pedidos 263 e 264: *"Ignorar o X"*, *"Sim, em toda cena"*), o
	/// C duplo (<see cref="SubirPeloCDuplo"/>) e a tecla de forma (o verbo `forma`, `GameServer.Verbos.cs`) -- o pedido 267: o dono,
	/// perguntado o que o C duplo e a tecla de forma deviam fazer no meio da cena de transformacao, *"Ignorar, como o X"*.
	/// (2026-11-29, o pedido 268) "CALADOS, SEM FRASE NENHUMA" DEIXOU DE VALER: o primeiro gesto de forma ignorado de cada cena avisa a
	/// quem apertou -- os tres perguntam agora pelo <see cref="IgnoradoPelaTransformacao"/>, que pergunta por aqui.
	///
	/// AS DUAS CONDICOES: a cena ainda prende o corpo (solta por fora, a tranca dos gestos cai junto) E o prazo da transformacao ainda
	/// conta (<see cref="ServerPlayer.FormaSegundos"/>: o de toda cena de forma que nasce no <see cref="MarcarCena"/> -- a cheia, a
	/// encurtada, a do Oozaru, a que o recuo do X abre; a cena de outro dono -- a fusao, o bio, a saga do Majin -- nao o tem).
	///
	/// UMA FUNCAO PROS TRES, pelo motivo do <see cref="CaidoPraForma"/>: com tres copias da mesma pergunta, a que ficasse pra tras
	/// seria a do gesto que volta a furar a cena.
	/// </summary>
	private static bool NoMeioDaTransformacao(ServerPlayer pl) => EmCena(pl) && pl.FormaSegundos > 0;

	/// <summary>
	/// (2026-11-29, o pedido 268) O GESTO DE FORMA IGNORADO NO MEIO DA CENA AVISA, UMA VEZ POR CENA. O dono, perguntado se o C duplo, a
	/// tecla de forma e o X ignorados no meio da cena deviam mostrar no chat "a transformacao ainda nao terminou." (uma vez por cena) ou
	/// ficar calados: *"Mostrar a frase"*. Os tres gestos perguntam por aqui: devolve se o gesto e ignorado
	/// (<see cref="NoMeioDaTransformacao"/>) e, no PRIMEIRO de cada cena, diz por que a quem apertou. O gesto continua descartado -- so
	/// vale o que vier depois de a cena soltar o corpo --, e os seguintes da mesma cena ficam calados: quem aperta C sem parar nao enche
	/// o chat. A cena seguinte avisa de novo (o <see cref="MarcarCena"/> devolve o aviso).
	/// MEDIDO ANTES (2026-11-29, o ciclo `vc1` do pedido 267, a bancada da tecla e o robo): os tres gestos saiam calados -- nenhuma linha
	/// no chat --, e quem apertava C quatro vezes seguidas parava na primeira forma sem saber por que.
	/// NA CENA DE ESTREIA A FRASE CHEGA COM O CHAT FORA DA TELA: a cutscene (o pedido 236) tira a interface inteira ate a cena acabar, e
	/// quem apertou so le a linha depois -- a regua C15b2 do robo `dcutscene`; na foto de depois da estreia (2026-11-29, a rodada `vd1`)
	/// ela esta no chat, acima das narracoes da cena. Na cena encurtada o chat fica na tela e a frase se le na hora. Dito ao dono no fecho
	/// do pedido 268.
	/// (2026-11-30, o pedido 269) O DONO, sobre a estreia: *"Mostrar na cena"*. A cutscene passa a escrever a frase na faixa de baixo dela
	/// (`Transformacao.Cutscene.cs`, o `AoOuvirNaCutscene`), e por isso a frase mora no Core (`Cutscene.AvisoDoGestoIgnorado`): o cliente
	/// a reconhece na chegada pela mesma constante que o servidor diz. O que sai daqui nao muda -- a mesma linha, no mesmo canal.
	/// </summary>
	private bool IgnoradoPelaTransformacao(ServerPlayer pl)
	{
		if (!NoMeioDaTransformacao(pl)) return false;
		if (!pl.CenaAvisada)
		{
			pl.CenaAvisada = true;
			Avisar(pl, Cutscene.AvisoDoGestoIgnorado);
		}
		return true;
	}

	/// <summary>
	/// QUANTO ESTE CORPO DOMINA ESTA FORMA, de 0 a 100 -- **e pras formas de disciplina a resposta e a
	/// proficiencia da DISCIPLINA**.
	///
	/// ============================ O LEITOR PERGUNTA, ELE NAO ESCOLHE ============================
	/// Desde que o livro de maestrias recusou as quatro formas divinas (ver `Maestrias.Por`), quem
	/// lesse `Maestria.De("ui_sign")` leria ZERO pra sempre -- e um leitor lendo zero pra sempre e a
	/// regra sumindo sem ninguem ver. Sao dois leitores que importam de verdade, e os dois passam por
	/// aqui:
	///
	///   * a CINEMATICA (<see cref="Cinematicas.Degrau"/>, que dispensa a cena a partir de 50%): sem
	///     este funil, toda transformacao de Ultra Instinto fora da estreia ficaria presa nos 8,8 s da
	///     cena curta ETERNAMENTE, porque o numero que a dispensa nunca mais subiria;
	///   * o bit de DOMINADA que vai pra zona (<see cref="PacoteDeForma"/>).
	///
	/// E a substituicao e honesta: a proficiencia REAL da disciplina tambem e 0-100, tambem so cresce
	/// USANDO (o `emForma` do `TickDasDisciplinas`, que e o `ui_form`/`ue_form` do DM) e tambem nao se
	/// compra. Trocou-se o que a barra mede, nao a escala.
	/// ========================================================================================
	/// </summary>
	private static double MaestriaDaForma(ServerPlayer pl, string forma) =>
		Disciplinas.DaForma(forma) is { } disc
			? EstadoDe(pl, disc.Def.Tipo).Real
			: pl.Forma.Maestria.De(forma);

	/// <summary>
	/// ESTE JOGADOR DOMINOU (100%) A FORMA <paramref name="forma"/>?
	///
	/// Uma linha, mas com nome, porque ela e lida em TRES pontos que precisam concordar -- o anuncio,
	/// a sincronia de quem chega na zona e o reanuncio do instante em que a barra cruza os 100%. Os
	/// 100 aqui sao o mesmo teto do `Maestrias.Subir`, que para de subir nesse numero.
	/// </summary>
	private static bool Dominou(ServerPlayer pl, string forma) => MaestriaDaForma(pl, forma) >= 100;

	/// <summary>
	/// O TICK DA FORMA: cobra Ki, sobe maestria, derruba quem ficou sem folego.
	/// </summary>
	private void TickDaForma(ServerPlayer pl, double dt)
	{
		EstadoDeForma est = pl.Forma;

		// O RELOGIO DE COMBATE CORRE FORA DA FORMA TAMBEM: o `combatTime` do DM e do CORPO, nao da
		// transformacao, e quem entra em Legendary no meio de uma briga longa ja entra com a rampa
		// cheia -- e o que faz a forma da furia valer a pena justamente quando a furia existe.
		est.CombateSegundos = pl.Combate is { EmCombate: > 0 }
			? est.CombateSegundos + dt
			: 0;

		// O RELOGIO DA CENA CORRE FORA DA FORMA TAMBEM, e por um motivo a mais que o de combate: a
		// cena do OOZARU prende o corpo com a ESCADA NA BASE (o `Apeshit` derruba o SSJ antes de
		// chamar a fera). Contar o prazo depois do `NaBase` logo abaixo deixaria aquele corpo
		// congelado ate o fim da sessao -- o congelamento nunca acabaria por nao ser contado.
		// (2026-12-16, o pedido 403) ANTES de descontar o tique, um prazo zerado ou cortado por fora indica cancelamento.
		if (pl.CorpoAoEvoluir != 0 && (!EmCena(pl) || pl.CenaSegundos < pl.FormaSegundos || pl.Deitado || pl.Ficha.dead != pl.MortoAoEvoluir))
			InterromperEvolucaoDoDemonio(pl);
		if (pl.CenaSegundos > 0) pl.CenaSegundos = Math.Max(0, pl.CenaSegundos - dt);
		// (2026-11-28, os pedidos 263 e 264) O PRAZO DA TRANSFORMACAO DESCE JUNTO, pelo proprio relogio (outro dono que ESTIQUE a cena nao estica a
		// tranca do X), e NUNCA PASSA DO DA CENA -- e um pedaco dele: a cena solta por fora leva a tranca junto, e a de outro dono que
		// vier depois de a transformacao acabar nao a herda. Ver `ServerPlayer.FormaSegundos`.
		pl.FormaSegundos = Math.Min(Math.Max(0, pl.FormaSegundos - dt), pl.CenaSegundos);
		// (2026-12-16, o pedido 403) A virada chega tambem na base. So o servidor concede o BP.
		if (pl.CorpoAoEvoluir != 0)
		{
			if (!EmCena(pl)) ConcluirEvolucaoDoDemonio(pl);
			return;
		}

		// A RAIVA ACESA DESPERTA SOZINHA A FORMA QUE ELA ABRIU (dono, 2026-10-11), e e aqui -- ANTES do
		// `NaBase` -- porque o primeiro Super Saiyajin nasce da base. Pra quem esta calmo isto e uma
		// comparacao de prazo e mais nada. Ver `DespertarPelaRaiva` (`GameServer.Raiva.cs`).
		DespertarPelaRaiva(pl);

		if (est.NaBase) return;

		// O NOCAUTE VEM ANTES DO CONGELAMENTO, e a ordem E a regra do item 4: cair no meio da
		// cinematica desfaz a forma como sempre desfez. O `Reverter` sai pelo `AnunciarForma`, que
		// marca a cena da BASE (zero) -- ou seja o congelamento cai junto com a forma, no mesmo gesto,
		// sem uma segunda linha pra alguem esquecer.
		// (MENOS A FURY do Deus da Destruicao, que no DM atravessa o nocaute e a morte -- ver `FuryAtravessaAQueda`.)
		// (2026-10-19) E MENOS A ESCADA DO FROST DEMON NO NOCAUTE, que no DM tambem fica -- ver `FrostAtravessaONocaute`.
		if (EhBroly(pl) && pl.Ficha.KO && !pl.Ficha.dead) return;   // (2026-12-15, o pedido 394) o nocaute nao desfaz uma fase de chefe
		if (CaidoPraForma(pl) && !FuryAtravessaAQueda(pl) && !FrostAtravessaONocaute(pl)) { Reverter(pl, "voce cai, e a forma se desfaz."); return; }

		// SSJ4 SEM RABO SE DESFAZ (`supersaiyanbuff.dm:135-162`, os tres degraus) -- ver `Ssj4SemRabo`, `GameServer.Membros.cs`.
		if (Ssj4SemRabo(pl)) { Reverter(pl, "seu rabo se foi, e o Super Saiyajin 4 se desfaz com ele."); return; }

		// ============================ EM CENA O TANQUE NAO SE MEXE SOZINHO ============================
		// O dono: *"o ki continua caindo em cinematica, faça o ki ficar parado enquanto esta na
		// cinematica"*. Com os prazos do DM de volta, o SSJ3 prende o corpo por 140 s -- tempo de
		// sobra pra o dreno esvaziar o tanque e DERRUBAR o jogador da forma no meio da estreia dela.
		// Uma transformacao que se desfaz sozinha durante a propria cinematica nao e um custo, e um
		// defeito: ninguem tinha como agir pra evitar.
		//
		// A MAESTRIA PARA JUNTO, e nao por simetria -- e a mesma transacao. O que paga a maestria e o
		// dreno ("sustentar a transformacao E o treino dela", tres linhas abaixo); congelar o preco e
		// manter o ganho daria 116 s de maestria de graca justamente na cena mais longa do jogo, e a
		// maestria e o que DISPENSA a cena (>= 50%): a estreia estaria pagando pela propria remocao.
		//
		// E `AplicarForma` nao roda: ele so existe neste tique pra acompanhar o degrau de maestria, e
		// maestria parada e multiplicador parado.
		// ========================================================================================
		if (EmCena(pl)) return;

		// (v0.4.0) vezes o dreno racial (False Advantage 0,5; Unmatched Ferocity 0; Primal Evolution; o Demonic 1,1) -- `GameServer.Passivas`
		// (2026-10-25) E PELA BARRA: abaixar o poder alivia o consumo conforme a maestria -- ver `Catalogo.DrenoPorSegundo` com a liberacao
		// (2026-10-26) E EM PONTOS DE KI, e nao mais numa fatia fixa do tanque -- o pedido 93 do dono: a forma tira os pontos que tirava de
		// quem tem o BP em que ela libera, e quem tem mais Ki paga uma fatia menor (e quem tem menos, uma maior: pontos puros, o dono). Ver
		// `Catalogo.PontosDeDrenoPorSegundo`.
		// (2026-11-01, o pedido 220) E O MORTO PAGA 25% MENOS -- *"(de tudo, ate de gasto de formas)"*. Ver `Fighter.FatorDeKiDoEstado`.
		double dreno = est.PontosDeDrenoPorSegundo(LiberacaoDoPoder(pl)) * dt * pl.Racial.Efeito.Dreno * pl.Ficha.FatorDeKiDoEstado;
		pl.Ficha.Ki -= dreno;

		// (2026-12-15, o pedido 394) O roteiro segura a forma. O Ki pode acabar, a maestria nunca cresce
		// e a rampa de combate continua na mesma curva de qualquer Lendario.
		if (EhBroly(pl))   // a fase depende do roteiro
		{
			pl.Ficha.Ki = Math.Max(0, pl.Ficha.Ki);
			AplicarForma(pl);
			return;
		}

		// (2026-10-19) A ESCADA DO FROST DEMON TAMBEM NAO CAI POR FALTA DE KI -- ver `FrostNaoCaiPorKi`.
		if (pl.Ficha.Ki <= 0 && !FuryAtravessaAQueda(pl) && !FrostNaoCaiPorKi(pl))   // a Fury nao cobra Ki, entao nao cai por falta dele
		{
			pl.Ficha.Ki = 0;
			Reverter(pl, "o Ki acaba e a forma se desfaz.");
			return;
		}

		// MAESTRIA SO CRESCE DENTRO DA FORMA. Sustentar a transformacao E o treino dela.
		//
		// **MENOS NAS FORMAS DE DISCIPLINA**, e a recusa mora no `Maestrias.Por` e nao numa guarda
		// aqui -- de proposito, porque este nao e o unico escritor (ver o cabecalho dele). Numa forma
		// de Ultra Instinto ou de Destruicao o `Subir` abaixo nao escreve nada e devolve false; quem
		// paga o uso dela e o `TickDasDisciplinas`, que credita a proficiencia REAL da SKILL pelo
		// `emForma` -- o `ui_form`/`ue_form` do DM (`UltraInstinct.dm:209-216`, `UltraEgo.dm:330`).
		// ============================ E NEM TODA FORMA SE TREINA SENDO SUSTENTADA ============================
		// A pergunta e do Core (`Catalogo.SustentarTreina`) e hoje ela recusa exatamente uma coisa: as
		// quatro SUPRESSOES do Frost Demon. Elas nao sao transformacao -- sao o corpo se recolhendo --,
		// e o original poe a barra pra andar so da forma base pra cima (`icer.dm:45`). Sem esta guarda o
		// Mutante masterizaria a propria base sentado na casca mais apertada, que e onde ele NAO corre
		// risco nenhum: o motor de instabilidade (a coisa que a maestria existe pra vencer) nunca
		// chegaria a rodar.
		//
		// No `if` e nao dentro do `Subir` porque quem sabe que este tique E o pagamento e este arquivo;
		// o livro de maestrias so guarda numero. (O caso vizinho -- forma de disciplina -- mora la
		// dentro por outro motivo: la sao TRES escritores e a recusa tem que valer pros tres.)
		// ================================================================================================
		bool dominavaAntes = Dominou(pl, est.Atual);
		// (2026-10-19) E A ESCADA DO FROST DEMON NAO TREINA COM O CORPO CAIDO -- ver `FrostNaoTreinaCaido`.
		bool treina = Catalogo.SustentarTreina(est.Def) && !FrostNaoTreinaCaido(pl);
		// (2026-10-24) NO RITMO DA FORMA: os grades sobem 3x (`FormaDef.RitmoDaMaestria`) -- ver `RitmoDaMaestriaDe`.
		if (treina && SubirMaestriaDaZona(pl, est.Atual, TaxaDeMaestriaDaForma(pl) * RitmoDaMaestriaDe(est.Def), dt, out string marco))
		{
			// O NOME SAI DO FUNIL, e aqui isso muda o texto de verdade: quem acaba de cruzar os 100%
			// no SSJ1 le "Super Saiyajin Grade 4: forma DOMINADA" -- o nome novo chega junto com o
			// marco que o criou, e nao uma transformacao depois.
			Avisar(pl, $"{Catalogo.NomeDe(est.Def, Dominou(pl, est.Atual), pl.Race)}: {marco}.");
			GD.Print($"[server] {pl.Name}: {est.Atual} -> {marco}");
		}

		// ============================ DOMINAR REDESENHA O CORPO NA HORA ============================
		// A maestria cruza os 100% DENTRO da forma -- e o unico eixo do jogo assim, porque so se
		// treina uma forma estando nela. Sem esta linha o cabelo de Grade 4 so apareceria na PROXIMA
		// transformacao: o jogador veria "forma DOMINADA" no chat e nada mudar na tela, teria que
		// voltar pra base e subir de novo pra ver o que acabou de conquistar.
		//
		// REUSA O `PacotesDeEstado` (o mesmo caminho de quem entra na zona) e nao um `AnunciarForma`:
		// nao houve mudanca de forma nenhuma, entao nao pode haver cinematica, nem estalo, nem clima,
		// nem `MarcarCena`. Aquele pacote diz "ele ESTA em" (`de == para`) e e exatamente esta a
		// frase -- o corpo e o mesmo, o que mudou foi o que ele sabe fazer com ele.
		// ======================================================================================
		if (!dominavaAntes && Dominou(pl, est.Atual))
			foreach (ServerPlayer o in ZoneList(pl.Zone.Hash)) MandarEstadoDeForma(pl, o);

		// (2026-10-24) E A FORMA DE ONDE ELA SAI TREINA JUNTO, no ritmo da escada -- os grades treinam o SSJ1 (`FormaDef.TreinaTambem`,
		// ver `TreinaTambemDe`). O marco dela (o Grade 3 liberado, o SSJ1 dominado) sai com o nome DELA.
		if (treina && TreinaTambemDe(est.Def) is { Length: > 0 } outra
			&& SubirMaestriaDaZona(pl, outra, Catalogo.MaestriaPorSegundo, dt, out string marcoDaOutra))
		{
			Avisar(pl, $"{Catalogo.NomeDe(Catalogo.Def(outra), Dominou(pl, outra), pl.Race)}: {marcoDaOutra}.");
			GD.Print($"[server] {pl.Name}: {outra} -> {marcoDaOutra} (treinado no {est.Atual})");
		}

		// o multiplicador muda EM DEGRAUS conforme a maestria sobe, e o degrau pode cair no meio da
		// luta -- por isso recalcula por tick em vez de so na transformacao
		AplicarForma(pl);
	}

	/// <summary>
	/// O FUNIL UNICO DA MAESTRIA POR TEMPO NA FORMA -- e a porta por onde o ritmo da ZONA entra.
	///
	/// ============================ POR QUE UM FUNIL, E NAO DOIS MULTIPLIQUES ============================
	/// Ha DOIS tiques que creditam maestria por sustentar uma forma: o da escada
	/// (<see cref="TickDaForma"/>) e o do Oozaru (`GameServer.Oozaru.cs`). Os dois chamavam
	/// `Maestria.Subir` direto, cada um com a propria taxa. Ligar o `zoneMasteryMult` "nos dois
	/// lugares" e exatamente a forma de falha que os comentarios deste port mais repetem: liga-se num,
	/// esquece-se do outro, e o defeito e mudo -- a maestria de macaco simplesmente nao acelerava
	/// dentro da Sala, e ninguem teria como notar sem cronometrar as duas.
	///
	/// Aqui a multiplicacao acontece UMA vez. Um terceiro tique de forma que apareça amanha ganha o
	/// ritmo de zona de graca -- ou nao compila, se chamar o `Subir` direto e alguem reparar.
	/// ==============================================================================================
	///
	/// **4x, e nao 280x** -- a razao esta escrita em <see cref="Jandirus.Core.World.SalaDoTempo.MaestriaMult"/>.
	///
	/// (2026-10-23) E A TRAVA DO SUPER MAJIN PASSA AQUI TAMBEM, pelo mesmo motivo: e o unico escritor da maestria por tempo, entao a
	/// lentidao e o teto pelo BP base valem pra todo jeito de sustentar a forma. Ver `SubirPeloPoder` (`GameServer.SuperMajin.cs`).
	/// </summary>
	private static bool SubirMaestriaDaZona(ServerPlayer pl, string id, double porSegundo, double dt,
											out string marco) =>
		SubirPeloPoder(pl, id, porSegundo * dt * Math.Max(pl.Ficha.zoneMasteryMult, 0) * FatorDeMaestriaDoCorpo(pl) * pl.Ficha.Porunga417, out marco);

	/// <summary>
	/// O RITMO PROPRIO DA FORMA (`FormaDef.RitmoDaMaestria`) -- os grades, 3x (dono, 2026-10-24: *"ainda teriam a maestria propria q
	/// subiria mais rapido q a do ssj normal"*). 1 no defeito injetado.
	/// </summary>
	private static double RitmoDaMaestriaDe(FormaDef? d) => d == null || GradeNoRitmoDaEscadaDeTeste ? 1 : d.RitmoDaMaestria;

	/// <summary>A forma que treina junto (`FormaDef.TreinaTambem`) -- os grades, o SSJ1. Vazio no defeito injetado.</summary>
	private static string TreinaTambemDe(FormaDef? d) => d == null || GradeNaoTreinaOSsj1DeTeste ? "" : d.TreinaTambem;

	/// <summary>DEFEITO INJETADO (`--formasteste`, secao 4 dos grades): a maestria do grade no ritmo da escada -- o jogo de antes. Falso em jogo, sempre.</summary>
	internal static bool GradeNoRitmoDaEscadaDeTeste;

	/// <summary>DEFEITO INJETADO (`--formasteste`, secao 4 dos grades): o tempo no grade nao treina o SSJ1 -- o jogo de antes. Falso em jogo, sempre.</summary>
	internal static bool GradeNaoTreinaOSsj1DeTeste;

	/// <summary>
	/// A FORMA SE DESFAZ (Ki zerado, nocaute). Vai direto ao PISO e nao um degrau -- ver
	/// <see cref="ParaOndeSeRecua"/> pro caminho voluntario.
	///
	/// A diferenca e a intencao: recuar e uma DECISAO (afrouxa um ponto e para onde quiser), e cair
	/// nao e -- quem desmaia larga tudo. (2026-10-19) O Frost Demon nao passa mais por aqui nem no
	/// nocaute nem no Ki zerado (ver `FrostAtravessaONocaute` e `FrostNaoCaiPorKi`, o DM nao mexe no
	/// `fd_form` nos dois): so a MORTE desfaz a escada dele, e ai o Mutante volta a primeira
	/// supressao, que e onde o corpo dele descansa.
	/// </summary>
	private void Reverter(ServerPlayer pl, string motivo)
	{
		string antes = pl.Forma.Atual;
		string piso = Catalogo.IdDoPiso(Perfil(pl));
		if (antes == piso) return;
		pl.Forma.Entrar(piso);
		AplicarForma(pl);
		Avisar(pl, motivo);
		AnunciarForma(pl, antes, piso, estreia: false);
	}

	/// <summary>
	/// Conta pra ZONA que alguem mudou de forma. E o que acende a aura e pinta o cabelo nos outros
	/// clientes -- e o que decide QUANTA cinematica o dono vai ver.
	///
	/// ============================ O DEGRAU E DERIVADO AQUI, E NAO PEDIDO AOS CHAMADORES ============================
	/// Sao SEIS chamadores hoje (subir, descer, o `Reverter` do Ki zerado, o DirectSSJ do Grade 4 nas
	/// duas pontas dele, e a saida do Oozaru Dourado). Passar o degrau como parametro seria pedir a
	/// seis lugares que lembrem da mesma regra -- e "ligar a regra num chamador e esquecer do outro" e,
	/// escrito nos comentarios deste proprio arquivo, o erro que mais se repetiu neste port.
	///
	/// Entao o que os chamadores dizem continua sendo o que eles SABEM (`estreia`: o `Entrar()` disse
	/// que e a primeira vez?), e quem cruza isso com a maestria e <see cref="Cinematicas.Degrau"/>,
	/// uma vez, aqui.
	/// ======================================================================================================
	/// </summary>
	/// <param name="estreia">O retorno do <see cref="EstadoDeForma.Entrar"/> -- a ESTREIA desta forma.</param>
	/// <param name="semCena">
	/// FORCA a transformacao a ser instantanea, ignorando maestria. Nasceu por UM caminho: sair do
	/// Oozaru Dourado dominado cai em SSJ4 sem cena nenhuma, e isso e pedido do dono ("n tem
	/// cinematica, apenas o ozaru e desfeito e o player cai no estagio de ssj4"). Nao e a porta dos
	/// fundos da regra: quem passar `true` aqui esta dizendo "esta mudanca de forma nao e um gesto do
	/// jogador". Hoje sao tres, e as tres dizem isso: aquela queda do Oozaru Dourado, o Super Saiyajin 2
	/// que o bio-androide ganha ao morrer (`GameServer.Absorcao.cs`, a cena dele e outra) e os degraus
	/// ja despertados que a RAIVA atravessa sozinha a caminho da forma que ela estreia
	/// (`DespertarPelaRaiva`, pelo `EntrarNaForma(..., semCena: true)`).
	/// </param>
	private void AnunciarForma(ServerPlayer pl, string de, string para, bool estreia,
							   bool semCena = false)
	{
		// (2026-10-25) SO SE RELAXA NUMA FORMA DOMINADA: quem estava relaxado e cai numa forma que nao domina fica pronto -- ver
		// `AcordarSeAFormaNaoDeixaRelaxar` (`GameServer.PoderEmUso.cs`)
		AcordarSeAFormaNaoDeixaRelaxar(pl);

		// (2026-10-24) A FORMA SEM VISUAL (o Ultra Instinto Perfeito do Whis -- o dono: *"sem efeito visual nenhum"*): ela vale no servidor, e
		// ninguem a ve -- nem cena (o corpo nao fica preso), nem anuncio, nem ceu. Ver `ServerPlayer.FormaSemVisual`.
		if (pl.FormaSemVisual && !Jandirus.Core.Npc.BillsEWhis.InstintoComFormaDeTeste)
		{
			MarcarCena(pl, Catalogo.Def(para), DegrauDeCena.Nenhuma, false);
			return;
		}
		// A MAESTRIA E DA FORMA ALVO, e lida AGORA -- o `Entrar()` ja rodou, mas ele nao mexe em
		// maestria (so em `Atual`, `Liberadas` e `EstreiaVista`), entao o numero aqui e o mesmo que
		// o jogador tinha um instante antes de apertar a tecla. Vale igual pras formas de disciplina:
		// o `RenovarEnergiaNaForma` mexe na energia ATUAL, e quem responde aqui e a REAL.
		DegrauDeCena degrau = semCena
			? DegrauDeCena.Nenhuma
			: Cinematicas.Degrau(Catalogo.Def(para), estreia, MaestriaDaForma(pl, para));

		// (2026-10-19) O MUTANTE SUBINDO PRA UMA FORMA QUE NAO SEGURA -- a cena vermelha do DM. Decidido AQUI, no mesmo funil do
		// degrau, e pelo mesmo motivo: subir, a tecla de forma, o mestre e a raiva passam todos por esta linha. Ver `GameServer.Frost.cs`.
		bool instavel = SobeProDescontrole(pl, de, para);
		AoMudarFormaDoFrost(pl, de, para, instavel);

		// E O SERVIDOR ANOTA O PRAZO NO MESMO GESTO. Aqui, e nao no `Transformar`, pelo motivo que o
		// bloco acima ja explica pro degrau: este e o funil unico -- subir, descer, cair por Ki zerado
		// e o DirectSSJ do admin passam todos por esta linha. Descer marca ZERO (a base nao tem cena),
		// e e assim que o congelamento acaba junto com a forma quando alguem e nocauteado no meio.
		MarcarCena(pl, Catalogo.Def(para), degrau, instavel);
		// (2026-12-15, o pedido 394) A cena do jogador fecha o canal de Ki do chefe como a do Freeza.
		if (EhBroly(pl) && ChefeParadoNaCena(pl) && _canais.TryGetValue(pl.Id, out CanalDeKi? mao)) FecharCanal(pl.Id, mao, null);

		// A BANCADA ESCUTA O DEGRAU AQUI. Ele nasce nesta linha e some no fio -- e as duas regras que
		// mais custam pra o jogador sao exatamente sobre ele: a estreia do SSJ4 que TEM que tocar, e a
		// queda do Oozaru Dourado que NAO pode ter cena. Nulo em jogo. Ver `GameServer.FormasTeste.cs`.
		EscutaDeAnuncios?.Add((pl.Id, de, para, degrau));

		// O CEU RESPONDE A ALGUMAS FORMAS. Pendurado AQUI e nao no `Transformar` porque este e o
		// funil unico -- subir, descer e cair por Ki zerado passam todos por esta linha. Ver
		// `GameServer.Clima.ClimaPorTransformacao`, que e o gancho e a tabela.
		ClimaPorTransformacao(pl, de, para);

		// A MESMA LEITURA DE MAESTRIA QUE DEU O DEGRAU, e por isso ela nao se repete: o `Degrau` acima
		// pergunta se passou de 50%, este bit pergunta se chegou a 100%. Duas faixas da mesma barra.
		NetDataWriter w = PacoteDeForma(pl.Id, de, para, degrau, Dominou(pl, para), MarcasDoFrost(pl, instavel));
		foreach (ServerPlayer o in ZoneList(pl.Zone.Hash))
		{
			// A BANCADA ESCUTA PRA QUEM O ANUNCIO FOI, e ela escuta DE DENTRO do laco de proposito.
			// O alcance da cena (musica, tremor, a cena em si) nao e uma regra do cliente: e esta
			// linha do `foreach`. Anotar os destinos de fora -- perguntando `ZoneList` de novo num
			// metodo de teste -- provaria que `ZoneList` devolve o que `ZoneList` devolve, e passaria
			// verde no dia em que alguem trocasse ESTE laco por `_players.Values`. Ver
			// `GameServer.FormasTeste.EscutaDeDestinos`.
			EscutaDeDestinos?.Add((pl.Id, o.Id));

			// QUEM ESTA PERTO O BASTANTE **VIU** ESTA FORMA, e ver e o pre-requisito de ser
			// ensinado nela. E o `mst_note_form` do DM (`MasterStudent.dm:207`), que la esta
			// repetido em sete buffs raciais e aqui e uma linha no funil. O RAIO e conferido dentro
			// do metodo -- este laco e da zona inteira. Ver `GameServer.Mestre.NotarFormaVista`.
			NotarFormaVista(o, pl, para);

			o.Peer?.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
		}
	}

	/// <summary>
	/// O PACOTE EM SI, sem decidir pra quem ele vai.
	///
	/// Extraido porque agora ha DOIS destinos possiveis: o anuncio (zona inteira, e um ACONTECIMENTO)
	/// e a sincronia de quem acaba de chegar (uma pessoa so, e um ESTADO -- ver
	/// <see cref="SincronizarFormas"/>). Montar o writer nos dois lugares seria duas verdades sobre o
	/// formato do pacote, e a segunda envelheceria calada no dia em que um campo entrasse.
	/// </summary>
	private static NetDataWriter PacoteDeForma(int id, string de, string para, DegrauDeCena degrau,
											   bool dominada, byte marcasDoFrost)
	{
		var w = Protocol.Begin(Protocol.S2C.Forma);
		w.Put(id);
		w.Put(Catalogo.Rede(de));
		w.Put(Catalogo.Rede(para));
		// O BYTE DO DEGRAU no lugar do `bool primeira`. Um bit nao comporta tres estados, e mandar um
		// segundo bool ao lado criaria a combinacao invalida "primeira E instantanea" -- ver
		// `DegrauDeCena`.
		w.Put((byte)degrau);

		// ============================ E O DOMINIO, QUE E UM BIT E NAO O NUMERO ============================
		// O cliente precisa saber se ESTE corpo dominou a forma que esta assumindo, porque o Super
		// Saiyajin a 100% troca o cabelo (`Catalogo.SufixoDoCabeloDe` -- o Grade 4). E ele nao tem como
		// deduzir: `Protocol.AtributosState.Maestrias` e a ficha PESSOAL de quem esta na frente da tela,
		// e ninguem sabe a maestria de mais ninguem.
		//
		// UM BOOL E NAO A PORCENTAGEM, e nao e economia de banda (seria um byte contra um byte): mandar
		// o numero publicaria a progressao alheia inteira -- de quanto em quanto tempo o vizinho treina
		// --, e o unico fato que a tela precisa e "cruzou os 100%". E o mesmo criterio do `BitCorrendo`
		// do snapshot: nao se manda a velocidade pra dizer o que um bit diz.
		//
		// NAO CABIA NO BYTE DO DEGRAU: o cliente valida aquele byte com `Enum.IsDefined`, entao um bit
		// alto la faria o pacote inteiro cair em `DegrauDeCena.Nenhuma`.
		// =============================================================================================
		w.Put(dominada);

		// (2026-10-19) AS MARCAS DO FROST DEMON MUTANTE, num byte proprio depois do dominio (o degrau tem o `Enum.IsDefined` do
		// cliente, ver acima): `MarcaInstavel` -- a forma em que ele ENTROU nao se segura, e a cena e a vermelha -- e
		// `MarcaDescontrolado` -- o ki dele esta fora de controle, e a aura vermelha fica colada no corpo. Zero pra todo o resto.
		// Ver `Protocol.MarcaInstavel` e `GameServer.Frost.cs`.
		w.Put(marcasDoFrost);
		return w;
	}

	/// <summary>
	/// QUEM CHEGA TEM QUE VER QUEM JA ESTA TRANSFORMADO -- e quem ja esta tem que ver o que chegou.
	///
	/// ============================ POR QUE ISTO FALTAVA, E O QUE ELE CUSTAVA ============================
	/// `S2C.Forma` e `S2C.Oozaru` sao pacotes de ACONTECIMENTO: saem uma vez, pra quem estava na zona
	/// naquele instante. Quem entra depois -- por login ou por troca de planeta -- nunca soube, e
	/// recebia so o `PeerLook`, que e a aparencia BASE. Resultado: um Super Saiyajin 3 desenhado como
	/// lutador comum, e o corpo proprio do SSJ4 (a pelagem) invisivel. E a mesma familia de defeito das
	/// construcoes, das portas e das feridas -- todas ja resolvidas por reenvio na entrada da zona.
	///
	/// O DONO RELATOU PELO SSJ4, mas o defeito nunca foi dele: vale pra toda forma que muda o desenho.
	/// ================================================================================================
	///
	/// ============================ E A CENA NAO PODE TOCAR ============================
	/// Este e o degrau perigoso. `DegrauDeCena.Nenhuma` nao e economia de banda: e a diferenca entre
	/// "voce chegou e ele ja era SSJ3" e "voce chegou e ficou preso assistindo a estreia de um
	/// desconhecido, que aconteceu antes de voce existir naquela zona". No cliente esse degrau cai no
	/// caminho direto do `World.AoMudarForma` -- cabelo, corpo proprio, contorno e raios no mesmo
	/// quadro, sem `Transformacao` nenhuma e sem prender corpo (`Cinematicas.NoDegrau` devolve nulo).
	/// ================================================================================
	///
	/// SO SAI PACOTE DE QUEM TEM O QUE DIZER: corpo em forma base e sem fera nasce certo pelo caminho
	/// normal, e mandar "voce esta na base" seria pagar banda por quadro identico.
	/// </summary>
	private void SincronizarFormas(ServerPlayer novo)
	{
		// O PROPRIO NOVO ENTRA NO LACO (o `ZoneList` ja o contem quando isto roda), e nao e detalhe:
		// relogar ou trocar de planeta transformado destroi e recria o boneco LOCAL tambem. Sem o
		// par (novo, novo) o dono do SSJ4 veria todo mundo certo e a si mesmo careca e sem pelagem --
		// que foi exatamente metade do relato.
		foreach (ServerPlayer outro in ZoneList(novo.Zone.Hash))
		{
			if (outro != novo) MandarEstadoDeForma(outro, novo);   // o que ja estava, pra quem chegou
			MandarEstadoDeForma(novo, outro);                      // e quem chegou, pra quem ja estava
		}
	}

	/// <summary>O estado (forma e fera) de <paramref name="quem"/> na tela de <paramref name="para"/>.</summary>
	private static void MandarEstadoDeForma(ServerPlayer quem, ServerPlayer para)
	{
		if (para.Peer == null) return;

		foreach (NetDataWriter w in PacotesDeEstado(quem))
		{
			// A BANCADA ESCUTA AQUI, e nao no `PacotesDeEstado`, de proposito: e este ponto que sabe as
			// tres coisas que a sincronia pode errar juntas -- QUEM ela descreve, PRA QUEM ela manda e o
			// que o pacote diz. Nulo em jogo. Ver `GameServer.FormasTeste.cs`.
			EscutaDeSincronia?.Add((quem.Id, para.Id, w));
			para.Peer.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
		}
	}

	/// <summary>
	/// O QUE HA A DIZER SOBRE O CORPO DE <paramref name="quem"/> -- os pacotes prontos, sem escolher
	/// destinatario.
	///
	/// Separado do envio porque sao duas decisoes diferentes e so uma delas depende de quem esta
	/// olhando: o CONTEUDO e do corpo descrito, o DESTINO e da zona. Juntas, a bancada teria que
	/// arrancar bytes de um `NetPeer` pra conferir a regra que mais importa aqui (o degrau).
	///
	/// ============================ `de` == `para`: "ELE ESTA EM", E NAO "ELE MUDOU PRA" ============================
	/// Nao existe forma anterior pra quem acaba de chegar, e a escolha do que por no `de` nao e
	/// decorativa: o cliente USA a diferenca. O caminho instantaneo do `World.AoMudarForma` toca o
	/// estalo do C no fim -- o que marca o instante da transformacao --, e um recem-chegado
	/// numa zona com tres transformados ouviria tres estalos de coisas que aconteceram antes de ele
	/// existir ali. E a mesma familia do erro da cinematica, so que no ouvido.
	///
	/// Escrever `IdBase` no `de` NAO resolveria: `base -> ssj1` e uma transformacao de verdade, e
	/// suprimir o som dela apagaria o estalo do jogo inteiro. Ja "de X pra X" nao e uma mudanca que
	/// existe -- e por isso ele pode significar estado sem tirar nada de ninguem.
	/// =========================================================================================================
	///
	/// SO SAI PACOTE DE QUEM TEM O QUE DIZER: corpo em forma base e sem fera devolve LISTA VAZIA. Ele
	/// nasce certo pelo caminho normal, e mandar "voce esta na base" seria pagar banda por quadro
	/// identico.
	/// </summary>
	private static List<NetDataWriter> PacotesDeEstado(ServerPlayer quem)
	{
		var saida = new List<NetDataWriter>(2);

		// (2026-10-24) a forma sem visual (o Whis) nao vai pra ninguem -- ver `ServerPlayer.FormaSemVisual`
		if (!quem.Forma.NaBase && !(quem.FormaSemVisual && !Jandirus.Core.Npc.BillsEWhis.InstintoComFormaDeTeste))
			saida.Add(PacoteDeForma(quem.Id, quem.Forma.Atual, quem.Forma.Atual, DegrauDeCena.Nenhuma,
									Dominou(quem, quem.Forma.Atual), MarcasDoFrost(quem, instavel: false)));

		// A FERA DEPOIS DA ESCADA, e a ordem e a mesma do jogo (ver `AnunciarOozaru`): o macaco cobre o
		// que a forma desenhou. Invertido, o `S2C.Forma` chegaria por cima e devolveria o lutador de
		// 32 px por baixo de um corpo que devia ter 96.
		if (quem.Oozaru != FormaOozaru.Nao)
			saida.Add(PacoteDeOozaru(quem.Id, quem.Oozaru, primeira: false, DegrauDeCena.Nenhuma));

		return saida;
	}
	/// <summary>
	/// O QUE O DISCO DEVOLVE AO CORPO: forma, maestria, limiares, o lado pessoal do DISCIPULADO e a
	/// disciplina divina. Devolve os nomes das maestrias descartadas, pra quem chamou avisar.
	///
	/// ============================ POR QUE ISTO E UM METODO ============================
	/// Era um bloco no meio do <see cref="Entrar"/>, e continua sendo chamado so de la em producao.
	/// Virou metodo porque a bancada `--mestrevivo` precisa RELOGAR de verdade (o vinculo de mestre,
	/// a porta cortada, a recarga de 5 min e o `wastaught` sao todos coisas que so o relogin prova),
	/// e um `ServerPlayer` sem `NetPeer` nao pode passar pelo `Entrar` -- ele manda pacote na
	/// primeira linha.
	///
	/// A alternativa seria a bancada reescrever estas trinta linhas. Seria a duplicata da PARTE 3
	/// ("duas casas pra uma formula"), com o agravante de que a copia estaria justamente no lugar
	/// que deveria vigiar a original: o dia em que alguem esquecesse de restaurar `PortasCortadas`
	/// no login, a bancada continuaria verde restaurando a sua.
	/// ==============================================================================
	///
	/// ============================ NOTA DE RESTAURO (2026-08-14) ============================
	/// O CORPO ABAIXO E O ORIGINAL DE 23:07, nao uma reconstrucao. A versao que estava aqui era uma
	/// reconstrucao de memoria feita depois do `git checkout` -- e ela DIVERGIA em sete pontos:
	/// nao restaurava `GradesLigados` do jeito certo, perdia `FormasVistas`, nao migrava
	/// `PortasCortadas`, esquecia `RecargaDeEnsino` e `ChefesVistos`, nao punha o corpo no PISO
	/// (`Catalogo.IdDoPiso`) e nao zerava `fd_release`/`fd_ki_locked`. O ultimo deixava o Frost Demon
	/// Mutante logar em `base`, com quatro vezes o poder devido.
	/// ======================================================================================
	/// </summary>
	private List<string> RestaurarFormaEDisciplina(ServerPlayer pl, CharacterSave? c)
	{
		// A FORMA NAO ATRAVESSA O LOGOUT: quem sai SSJ3 volta na base. O que persiste e a
		// MAESTRIA (semanas de jogo) e quais formas ja despertaram (a cinematica so roda uma vez).
		pl.Forma = new Jandirus.Core.Forms.EstadoDeForma();
		// O DESCARTE DAS FORMAS DE DISCIPLINA VOLTA NOMEADO, e e avisado pelo `Entrar` (depois do
		// `JoinAccepted`, quando o cliente ja tem chat). Ver `Maestrias.DoSave` pro porque de
		// descartar em vez de migrar -- e pro porque de nao dar pra fazer isso calado.
		List<string> maestriasDescartadas = pl.Forma.Maestria.DoSave(c?.Maestrias);
		// OS LIMIARES DESTE PERSONAGEM vem do disco -- sorteados no nascimento, nunca de novo.
		pl.Forma.Limiares = c?.Limiares;
		// (2026-10-21) ...menos o Low-Class antigo, que DESCE pra faixa nova do dono (so pra baixo: ninguem perde forma).
		// A raca e a classe sao as do proprio save, que e de onde os limiares vieram.
		if (c != null) pl.Forma.Limiares?.DescerAoSorteioDoLowClass(c.Raca, c.Ficha?.Class);
		// (2026-10-30, o pedido 178) ...e o SSJ4 de toda classe desce pros 5 bilhoes do dono (vezes a faixa da classe)
		if (c != null) pl.Forma.Limiares?.DescerOSsj4AoRequisito(c.Raca, c.Ficha?.Class);

		// ============================ A PREFERENCIA DOS GRADES, E O NULO QUE VIRA `true` ============================
		// **AQUI E QUE UM CORPO GANHA OPINIAO.** `EstadoDeForma.GradesLigados` nasce NULO de proposito
		// -- corpo sem dono (NPC sorteado, cerebro da IA) sobe a escada pela regra de sempre --, e este
		// metodo e o unico caminho "save -> JOGADOR em jogo". Quem passa por aqui tem alguem apertando
		// o C, entao a preferencia deixa de ser nula: o que o disco disser, e LIGADO quando ele nao diz
		// nada (save de antes do verb existir, ou personagem novo). Ligado e o que o jogo ja fazia.
		//
		// COMO REPROVA SE ESTA LINHA SUMIR: o verb `graus` continuaria respondendo no chat e a escolha
		// morreria no logout -- o defeito que este arquivo ja pagou com o `wastaught` e com a escolha de
		// skill do Metamoriano. A bancada `--formasteste` relogo e conferiu (ver `OsGradesNoCaminhoDoC`).
		// ========================================================================================================
		pl.Forma.GradesLigados = c?.GradesLigados ?? true;

		// (2026-10-23) A FAMILIA DO C DUPLO, pelo mesmo caminho e pelo mesmo motivo dos grades: aqui o corpo ganha opiniao, e o disco
		// que nao diz nada (save de antes do botao, personagem novo) vira o lado de fabrica -- as divinas primeiro, o que o C ja fazia.
		// Ver `EstadoDeForma.CPelasDivinas` e o verb `divinas_c` (`VerboFamiliaDoC`).
		pl.Forma.CPelasDivinas = c?.CPelasDivinas ?? Jandirus.Core.Forms.EstadoDeForma.CPelasDivinasDeFabrica;
		// (2026-10-29, o pedido 153) e o Potential Unleashed no C, pelo mesmo caminho. Ver `EstadoDeForma.CPeloMistico`.
		pl.Forma.CPeloMistico = c?.CPeloMistico ?? Jandirus.Core.Forms.EstadoDeForma.CPeloMisticoDeFabrica;

		// ============================ O NUMERO DA FORMA PASSA PELA MIGRACAO ============================
		// O disco guarda forma por `FormaDef.IdRede`, e um numero que saiu do catalogo nao casa com
		// entrada nenhuma -- vira lixo silencioso no `HashSet`. `Catalogo.RedeDoSave` traduz os que
		// mudaram de dono (hoje: o `306`, do Mistico Ascendido que virou um ponto da curva do `305`)
		// e devolve igual todo o resto. Ver o cabecalho de `RedeDoSave` pro porque de nao dar pra
		// simplesmente deixar o numero velho passar.
		//
		// E A TRADUCAO E UMA CHAMADA SO, PRAS DUAS LISTAS (`Catalogo.RedesDoSave`): a expressao estava
		// escrita duas vezes aqui, e duas copias da mesma migracao e onde a proxima fusao de formas
		// passa a valer so pra metade -- ver o cabecalho da funcao.
		if (c?.FormasDespertadas is { Count: > 0 })
			pl.Forma.Liberadas = Jandirus.Core.Forms.Catalogo.RedesDoSave(c.FormasDespertadas);

		// ============================ A MIGRACAO DOS DOIS BITS ============================
		// `FormasEstreadas` nasceu depois de `FormasDespertadas` (ver `EstadoDeForma`). Num save
		// gravado antes dela o campo NAO EXISTE no JSON e chega **null** -- e null aqui quer dizer
		// "este personagem e de antes da separacao, tudo que ele tem liberado ele ja viu".
		//
		// O teste e `is null` e nao `Count == 0` de proposito: lista VAZIA e uma resposta legitima
		// de um save novo (personagem que nunca se transformou), e trata-la como "save antigo"
		// copiaria as liberadas por cima -- exatamente no unico caso em que isso apaga uma estreia
		// devida, que e o do SSJ4 liberado pelo Oozaru Dourado e ainda nao assistido.
		// ==============================================================================
		pl.Forma.EstreiaVista = c?.FormasEstreadas is { } vistas
			? Jandirus.Core.Forms.Catalogo.RedesDoSave(vistas)
			: [.. pl.Forma.Liberadas];

		// O DISCIPULADO, LADO DO PERSONAGEM. As tres passam pela MESMA migracao de numero de forma
		// que as duas de cima -- sao ids de rede, e um id que saiu do catalogo viraria lixo mudo no
		// `HashSet`. A recarga e prazo de relogio de parede e vem crua. Ver
		// `GameServer.Mestre.cs` (o vinculo em si mora no `mestres.txt`, nao aqui).
		pl.FormasVistas = c?.FormasVistas is { Count: > 0 } vv
			? Jandirus.Core.Forms.Catalogo.RedesDoSave(vv) : [];
		pl.Forma.PortasCortadas = c?.PortasCortadas is { Count: > 0 } pc
			? Jandirus.Core.Forms.Catalogo.RedesDoSave(pc) : [];
		pl.RecargaDeEnsino = c?.MestreRecargaAte ?? 0;

		// OS CHEFES JA VISTOS -- crus, sem migracao nenhuma: sao ids de molde do `npcs.json`, e um
		// molde que saiu do arquivo continua sendo uma coisa que a pessoa VIU (o dono pode estar so
		// renomeando uma saga). Quem confere o catalogo e a convocacao. Ver `GameServer.Mente.cs`.
		pl.ChefesVistos = c?.ChefesVistos is { Count: > 0 } cv
			? new HashSet<string>(cv, StringComparer.OrdinalIgnoreCase)
			: new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		AplicarEtapasDoSave(pl, c?.EtapasDeChefe);

		// A SALA DO TEMPO **NAO ENTRA AQUI**, e a ausencia e uma decisao: os tres campos dela
		// (recarga, chave do Guardiao, prisao) sao lidos no `AccountStore.ParaJogador`, que se
		// declara o funil unico "save -> jogador em jogo". Le-los nos dois lugares seria a mesma
		// migracao escrita duas vezes -- e a segunda a envelhecer seria esta, calada.

		// A DISCIPLINA DIVINA. O toggle NAO volta ligado: uma passiva que drena e reacende sozinha
		// no login gastaria a precisao de quem so entrou pra conversar.
		if (c is { Disciplina: 1 })
		{
			pl.UltraInstinct.Aprendida = true;
			pl.UltraInstinct.Real = c.DiscReal;
			pl.UltraInstinct.Atual = Math.Min(c.DiscAtual, c.DiscReal);
			pl.Disciplina = Jandirus.Core.Forms.TipoDeDisciplina.UltraInstinct;
		}
		else if (c is { Disciplina: 2 })
		{
			pl.PoderDaDestruicao.Aprendida = true;
			pl.PoderDaDestruicao.Real = c.DiscReal;
			pl.PoderDaDestruicao.Atual = Math.Min(c.DiscAtual, c.DiscReal);
			pl.Disciplina = Jandirus.Core.Forms.TipoDeDisciplina.PoderDaDestruicao;
		}

		// ============================ E O CORPO VOLTA PRO **PISO** DELE, QUE NEM SEMPRE E A BASE ============================
		// "A forma nao atravessa o logout" continua valendo -- quem sai em 2a Evolucao volta na forma
		// de repouso. O que mudou e que repouso deixou de ser sinonimo de `IdBase`: o Frost Demon
		// descansa numa ENTRADA da escada dele (a 5 pro normal, a 1 pro Mutante, ver
		// `Catalogo.PisoDaEscada`), porque a forma de repouso dele tem sprite proprio e -- no caso do
		// Mutante -- multiplicador 0,25x sobre um BP de fabrica quadruplicado.
		//
		// Sem esta linha o Mutante logaria em `base`: 1x sobre esse BP, ou seja QUATRO VEZES o poder
		// que ele deve ter, do primeiro segundo em diante e sem nada na tela dizendo por que.
		//
		// `Atual =` E NAO `Entrar()`: entrar LIBERA a forma e QUEIMA a estreia dela (`EstadoDeForma`),
		// e nenhuma das duas coisas descreve logar. O repouso nao se conquista e nao tem cinematica.
		//
		// O VAZAMENTO E O TRAVAMENTO ZERAM JUNTO, e nao e generosidade: o piso e, por construcao, a
		// forma mais fraca que o corpo alcanca -- ou seja SEMPRE estavel (`fd_stable_gate` nunca fica
		// abaixo da primeira supressao). O motor devolveria os dois campos em ~25 s de qualquer jeito;
		// zerar aqui e so nao comecar a sessao mentindo. Ver `GameServer.Frost.cs`.
		PorNoPisoDaForma(pl);

		// (2026-10-30, o pedido 184) OS MARCOS QUE O SAVE GUARDA COM O VALOR VELHO sobem aqui, uma vez por entrada -- ver `RevisarOsMarcosNoLogin`
		RevisarOsMarcosNoLogin(pl);

		return maestriasDescartadas;
	}

	/// <summary>
	/// O CORPO NO PISO DA ESCADA DELE, com os numeros do piso -- ver o bloco do login, logo acima. (2026-12-24, o pedido 483) Tambem no corpo que o Neo
	/// Tuffle veste: a ficha copiada traz os numeros da forma em que ele estava (o multiplicador, o teto de Ki, os stats) e a forma nao vem -- na base,
	/// sem dreno e sem queda, com 10x a 72x do poder, e no hospedeiro permanente pra sempre.
	/// </summary>
	private void PorNoPisoDaForma(ServerPlayer pl)
	{
		pl.Forma.Atual = Jandirus.Core.Forms.Catalogo.IdDoPiso(Perfil(pl));
		pl.Ficha.fd_release = 1;
		pl.Ficha.fd_ki_locked = false;

		AplicarForma(pl);
	}
}
