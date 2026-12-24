using Godot;
using Jandirus.Core.Combat;
using Jandirus.Core.Skills;
using Jandirus.Core.Stats;
using Jandirus.Net;

namespace Jandirus.Server;

/// <summary>
/// LOTE G2 -- FORMAS E TEMPO.
///
/// Seis tecnicas do DM que tem em comum a forma de agir sobre o PROPRIO corpo (ou, no caso do
/// Time Touch, sobre o corpo de quem esta do lado): multiplicam poder, somam stat, envelhecem,
/// ou trocam folego por um soco. Nenhuma delas atira nada.
///
/// TRES COISAS QUE VALE LER ANTES DE MEXER AQUI:
///
/// 1. A CADENCIA DO DM NAO E 1 SEGUNDO. O `Loop()` de todo `/obj/buff` roda dentro do
///    `BuffLoop()` (buffs.dm:139), que so dispara a cada 5 voltas do `GlobalStats()`, e o
///    GlobalStats dorme 3 ticks (Stats.dm:69). Isso da 5 x 0,3s = ~1,5 SEGUNDO por volta de
///    buff. Todas as contas de dreno abaixo estao escritas com o numero LITERAL do DM e
///    divididas por <see cref="LoopDmG2"/> pra virarem taxa por segundo -- que e a cadencia do
///    tick do servidor daqui. Copiar o numero do DM direto num tick de 1 Hz cobraria 50% a mais.
///
/// 2. O ALICERCE FAZ O DESFAZER. Tudo que soma stat passa por `LigarBuff`/`DesligarBuff`
///    (GameServer.Buffs.cs), que guarda o que foi aplicado. O DM desfaz recalculando
///    (`Tphysoff -= 1.5`) e por isso funciona so por sorte -- basta a constante mudar entre o
///    ligar e o desligar pra o stat sair negativo. Aqui nao existe essa porta.
///
/// 3. O NOCAUTE DERRUBA TUDO SOZINHO. `TickDosBuffs` chama `DerrubarBuffs` em quem caiu, entao
///    um buff meu pode sumir por baixo do meu proprio dicionario. Quem depende disso (o
///    Kaio-ken) RECONCILIA no tick em vez de confiar na ordem em que os ticks foram ligados.
/// </summary>
public partial class GameServer
{
	// =====================================================================
	// CONSTANTES DO DM
	// =====================================================================
	/// <summary>Segundos entre duas voltas de `Loop()` de buff no DM (buffs.dm:139 + Stats.dm:69).</summary>
	private const double LoopDmG2 = 1.5;

	/// <summary>`var/trans_drain = 0.2` (buffs.dm:160) -- o dreno de folego de toda forma.</summary>
	private const double TransDrainG2 = 0.2;

	private const string BuffKaiokenG2 = "Kaioken";
	private const string BuffGiganteG2 = "Giant_Form";
	private const string BuffElementalG2 = "Elemental";
	private const string BuffTimeTouchG2 = "Time_Touch";

	// =====================================================================
	// ESTADO DE SESSAO (nada disto entra no Fighter nem no ServerPlayer)
	// =====================================================================
	/// <summary>Multiplo de Kaio-ken escolhido por quem esta com ele ligado (o `kaioamount`).</summary>
	private readonly Dictionary<int, double> _kaiokenAmtG2 = [];

	// O `KaiokenMastery` MORAVA AQUI, num dicionario de sessao ("nao ha onde guardar sem inventar
	// campo") -- e quem passava horas segurando x20 perdia a maestria ao deslogar. Agora e
	// `Fighter.KaiokenMastery`, que vai pro disco com a ficha; a skill soma os +3 do `after_learn`
	// (kaioken.dm:93) pelo canal normal dos buffs. Ver `MaestriaKaiokenG2`.

	/// <summary>`bigforming` -- a trava de 1s entre dois toques no Giant Form.</summary>
	private readonly Dictionary<int, long> _giganteTravaG2 = [];

	/// <summary>O `demi_element_type` escolhido. Ver <see cref="Elemental"/> sobre por que mora aqui.</summary>
	private readonly Dictionary<int, string> _elementoG2 = [];

	private readonly Dictionary<int, long> _prontoTimeTouchG2 = [];
	private readonly Dictionary<int, long> _prontoGrowthG2 = [];

	// =====================================================================
	// REGISTRO
	// =====================================================================
	private void RegistrarTecnicasG2()
	{
		// KAIO-KEN. O DM pergunta o multiplo num `input()` (kaioken.dm:102); aqui a pergunta e a tela de escolha do
		// cliente (`Client/TelaDeKaioken`, v0.3.0), e o NUMERO VEM NO PROPRIO ID: `Kaioken_37` e o x37, e a familia inteira
		// e atendida pelo `VivoPorPrefixo` logo abaixo. O id nu acende no ultimo multiplicador (`Fighter.KaiokenVezes`).
		//
		// DESVIO CONSCIENTE: no DM `Kaioken_1/2/3` sao ATALHOS configuraveis (Kaioken1Set...), nao
		// multiplos -- o jogador escolhia o valor de cada slot no `Kaioken_Settings`. Aqui o numero
		// do id E o multiplo, e o "atalho" e o ultimo aceso, que a tela propoe e vai pro disco.
		//
		// OS SETE PRESETS SAO DESCRITOR PURO e por isso moram SO no espelho do Core
		// (`Tecnicas.Portadas.cs`), escritos linha a linha: dado que sai de um laco nao da pra ler
		// nem pra conferir. Aqui ficou so o CORPO, que e um so pra familia toda.
		IniciarLote("G2");
		// `Kaioken_20`, `Kaioken_Settings`: uma FAMILIA de ids, destravada pelo verb `Kaioken`. O menu de
		// atalhos do DM (`Kaioken_Settings`) virou a tela de escolha do cliente, que o abre sem passar por aqui;
		// quem mandar o id mesmo assim recebe a explicacao em vez de um botao mudo. O portao vem ANTES: quem
		// nao sabe Kaio-ken nao ouve nem a explicacao (achado pela `--formasteste` [cargo]).
		VivoPorPrefixo("Kaioken", gate: "Kaioken", (pl, id) =>
		{
			if (id.Equals("Kaioken_Settings", StringComparison.OrdinalIgnoreCase))
			{
				Avisar(pl, "o multiplicador do Kaio-ken se escolhe na tela dele: aperte o Kaio-ken (de x2 a x100).");
				return;
			}
			Kaioken(pl, NumeroDoIdG2(id));
		});
		VivoPorPrefixo("Elemental", gate: "Elemental", (pl, id) => Elemental(pl, SufixoDoIdG2(id)));
		Vivo("Giant_Form", FormaGigante);
		Vivo("Time_Touch", ToqueDoTempo);
		Vivo("Growth_Spurt", Estirao);
		Vivo("Spirit_Fist", PunhoEspiritual);
	}

	/// <summary>"Kaioken_20" -> 20. Zero quando nao ha numero (o id nu).</summary>
	private static double NumeroDoIdG2(string id)
		=> double.TryParse(SufixoDoIdG2(id), System.Globalization.NumberStyles.Float,
						   System.Globalization.CultureInfo.InvariantCulture, out double v) ? v : 0;

	/// <summary>"Elemental_Fire" -> "Fire". Vazio quando o id nao tem sufixo.</summary>
	private static string SufixoDoIdG2(string id)
	{
		int i = id.IndexOf('_');
		return i < 0 || i + 1 >= id.Length ? "" : id[(i + 1)..];
	}

	// =====================================================================
	// 1. KAIO-KEN  (kaioken.dm:98 / SetKaioken :129 / o buff :162)
	// =====================================================================
	// A TABELA DO MULTIPLICADOR REAL (o "x20" do nome e o TIER: x2 = 1,2x de poder, x20 = 1,75x, x100 = 4x) e a MAESTRIA
	// INICIAL (4: o `1` da `mob/var` mais os `+3` do `after_learn` -- comecar em 1 faria x3 explodir o corpo de um novato)
	// MORAM NO CORE desde a v0.3.0, em `Jandirus.Core.Skills.Kaioken`: a tela de escolha do multiplicador as escreve antes de
	// acender, e uma copia aqui seria a tela prometendo um poder e o servidor entregando outro.

	/// <summary>Teto do Kaio-ken empilhado sobre o Blue (`GODKI_KAIOKEN_CAP`, 1A Defines.dm:57).</summary>
	private const double KaiokenCapNoBlueG2 = 20;

	/// <summary>
	/// DEFEITO INJETADO (`--v030teste`, familia KK): o Kaio-ken volta a acender e a durar no Deus -- o jogo de antes. Lido
	/// pelo funil das tres portas (<see cref="VetoDoKaiokenG2"/>). Falso em jogo, sempre.
	/// </summary>
	internal static bool KaiokenNoDeusDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (`--v030teste`, familia KS): o Kaio-ken volta a acender e a durar em todo Super Saiyajin, e no Blue de
	/// qualquer classe e maestria e sem o teto de x20 -- o jogo de antes da v0.4.2. Lido pelo mesmo funil (<see cref="VetoDoKaiokenG2"/>),
	/// pelo teto do Blue no botao e pelo aviso dos 50% de maestria divina (`TickDaMaestriaDivina`), que volta a prometer o Kaio-ken a
	/// toda classe. Falso em jogo, sempre.
	/// </summary>
	internal static bool KaiokenNoSuperSaiyajinDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (`--v030teste`, familia KT): o Kaio-ken volta a acender e a durar nas transformacoes que nao sao Super
	/// Saiyajin nem o SSG (o Mistico, as divinas, o Oozaru, as das outras racas) -- o jogo de antes de 2026-10-21. Lido pelo mesmo
	/// funil (<see cref="VetoDoKaiokenG2"/>). Falso em jogo, sempre.
	/// </summary>
	internal static bool KaiokenNaTransformacaoDeTeste;

	/// <summary>
	/// (2026-10-21) A FORMA QUE O KAIO-KEN PERGUNTA: a de agora, e o MACACO quando ha um. O Oozaru mora fora da escada
	/// (`ServerPlayer.Oozaru`; o `VirarFera` deixa a escada na base), e o dono disse que nenhuma transformacao sustenta o Kaio-ken --
	/// o Oozaru incluso (escolha dele). E a mesma forma que a ficha lenta manda ao cliente (`AtributosState.FormaAtual`), e por isso a
	/// tela do Kaio-ken recusa no macaco pelo mesmo motivo. Quem pergunta e o botao e o tique: virar Oozaru nao passa pelo
	/// `EntrarNaForma`, e o tique seguinte apaga o Kaio-ken aceso.
	/// </summary>
	private static Jandirus.Core.Forms.FormaDef? FormaDoKaiokenG2(ServerPlayer pl) =>
		pl.Oozaru != Jandirus.Core.Forms.FormaOozaru.Nao
			? Jandirus.Core.Forms.Catalogo.Def(Jandirus.Core.Forms.Oozaru.Id(pl.Oozaru))
			: pl.Forma.Def;

	/// <summary>
	/// A FORMA SUSTENTA O KAIO-KEN DESTE CORPO? A regra do Core (`Jandirus.Core.Skills.Kaioken.VetoDaForma`) com a classe e a
	/// maestria divina da ficha (quem nunca despertou o ki divino tem zero). E o funil das TRES portas -- o botao
	/// (<see cref="Kaioken"/>), a entrada na forma (`EntrarNaForma`) e o tique (<see cref="TickKaiokenG2"/>) --, e e nele que os
	/// tres botoes de defeito desligam a regra: uma porta que perguntasse por conta propria escaparia do contra-exemplo.
	/// </summary>
	private static Jandirus.Core.Skills.Kaioken.Veto VetoDoKaiokenG2(ServerPlayer pl, Jandirus.Core.Forms.FormaDef? forma)
	{
		Jandirus.Core.Skills.Kaioken.Veto veto =
			Jandirus.Core.Skills.Kaioken.VetoDaForma(forma, pl.Ficha.Class, pl.Ficha.godki?.mastery ?? 0);
		bool desligado = veto switch
		{
			Jandirus.Core.Skills.Kaioken.Veto.Deus => KaiokenNoDeusDeTeste,
			Jandirus.Core.Skills.Kaioken.Veto.Transformacao => KaiokenNaTransformacaoDeTeste,
			_ => KaiokenNoSuperSaiyajinDeTeste,
		};
		return desligado ? Jandirus.Core.Skills.Kaioken.Veto.Nenhum : veto;
	}

	/// <summary>
	/// A MAESTRIA DE VERDADE: `Fighter.KaiokenMastery`, que persiste. O piso de 4 fica como rede de
	/// seguranca pra ficha em que a skill entrou sem o `+3` (o campo nao existia ate este lote): quem
	/// pode usar o verb nunca esta abaixo do que o `after_learn` da.
	/// </summary>
	private static double MaestriaKaiokenG2(ServerPlayer pl)
		=> Math.Max(pl.Ficha.KaiokenMastery, Jandirus.Core.Skills.Kaioken.MaestriaInicial);

	private void Kaioken(ServerPlayer pl, double pedido)
	{
		// TOGGLE: com o Kaio-ken de pe, qualquer botao da familia DESLIGA. E o que o DM faz na
		// primeira linha de todos os cinco verbs (`if(usr.KaioPcnt != 1) usr.KaiokenRevert()`).
		if (TemBuff(pl, BuffKaiokenG2)) { ReverterKaiokenG2(pl, porKO: false); return; }

		if (pl.Ficha.KO || EhCadaver(pl)) { Avisar(pl, "caído não se acende Kaio-ken."); return; }

		// `if(src.powerMod>1)` -- SetKaioken:135. Carregar Ki e Kaio-ken sao a mesma tomada.
		if (pl.Ficha.powerMod > 1)
		{
			Avisar(pl, "solte os aumentos de poder antes: o Kaio-ken não empilha em cima deles.");
			return;
		}

		// A FORMA QUE NAO SUSTENTA O KAIO-KEN NAO O ACENDE: o Deus (v0.3.0, *"o god n pode usar kaioken junto"*), todo Super
		// Saiyajin menos o Blue de classe baixa ou media com 50% de maestria divina (v0.4.2) e, desde 2026-10-21, toda transformacao
		// (o Oozaru incluso). A regra, e a divergencia do DM, estao em `Jandirus.Core.Skills.Kaioken.VetoDaForma`; as outras duas
		// portas sao a entrada na forma (`EntrarNaForma`) e o tique.
		Jandirus.Core.Forms.FormaDef? forma = FormaDoKaiokenG2(pl);
		Jandirus.Core.Skills.Kaioken.Veto veto = VetoDoKaiokenG2(pl, forma);
		if (veto != Jandirus.Core.Skills.Kaioken.Veto.Nenhum)
		{
			Avisar(pl, Jandirus.Core.Skills.Kaioken.FraseDoVeto(veto, forma));
			return;
		}

		// O ID NU ("Kaioken") ACENDE NO ULTIMO MULTIPLICADOR ACESO (`Fighter.KaiokenVezes`, v0.3.0) -- e no x2 nativo da
		// tecnica pra quem nunca escolheu. O botao do jogador nao manda o id nu com ele apagado: abre a escolha
		// (`Client/TelaDeKaioken`) e manda `Kaioken_N`.
		double amt = pedido > 0 ? pedido : pl.Ficha.KaiokenVezes >= 2 ? pl.Ficha.KaiokenVezes : 2;

		// O TETO DO BLUE (`GODKI_KAIOKEN_CAP`, SetKaioken:145-147): quem chega aqui no Blue ja passou pela classe e pela maestria
		// (o veto logo acima), e o Kaio-ken por cima dele vai ate x20. Era um bloco que perguntava pelo `Fighter.ssj` e pelo
		// `godki.usage` -- que ninguem escreve neste port -- e nunca rodou: o Blue acendia ate x100.
		if (!KaiokenNoSuperSaiyajinDeTeste && forma?.Id == Jandirus.Core.Forms.Catalogo.IdBlue && amt > KaiokenCapNoBlueG2)
		{
			amt = KaiokenCapNoBlueG2;
			Avisar(pl, $"sobre o Blue, o Kaio-ken vai até x{KaiokenCapNoBlueG2:0} -- além disso o corpo se despedaça.");
		}

		// (2026-10-30, o pedido 183) E A RACA QUE ASCENDE VAI ATE O MESMO x20, EM TODO NIVEL DA ASCENSAO -- o dono: *"o kaioken fica limitado
		// a 20x ao chegar nesse nivel [o do Blue], pra assim igualar ao ssj blue kaiokenx20"*, e logo depois *"limite o kaioken pra racas de
		// ascension pra 20x em todas os niveis de ascension pra balancear"*. Pela raca (`Races.Ascensao.Ascende`): o NPC dela tambem.
		if (Jandirus.Core.Races.Ascensao.Ascende(pl.Race, pl.Ficha.Class) && amt > KaiokenCapNoBlueG2)
		{
			amt = KaiokenCapNoBlueG2;
			Avisar(pl, $"na Ascensão, o Kaio-ken vai até x{KaiokenCapNoBlueG2:0} -- além disso o corpo se despedaça.");
		}

		// `if(src.kaioamount<2) src.kaioamount=2`, o `round()` (PISO no DM) e o teto de 100 (SetKaioken:148-150) -- no Core.
		amt = Jandirus.Core.Skills.Kaioken.Valido(amt);

		double maestria = MaestriaKaiokenG2(pl);
		double mult = Jandirus.Core.Skills.Kaioken.Multiplicador(amt);

		// KaioPcnt e da familia 2 do powerlevel (soma na BASE via additiveBoost), e vale 1 quando
		// desligado. Por isso o buff soma (mult - 1): ligado vira `mult`, desligado volta a 1.
		if (!LigarBuff(pl, BuffKaiokenG2, "Kaio-ken", new() { ["KaioPcnt"] = mult - 1 }))
		{
			Avisar(pl, "o Kaio-ken já está aceso.");
			return;
		}

		_kaiokenAmtG2[pl.Id] = amt;
		pl.Ficha.KaiokenMastery = maestria;
		pl.Ficha.KaiokenVezes = amt;   // (v0.3.0) o ultimo aceso: o id nu e a tela de escolha partem dele

		Falar(pl, Protocol.Fala.Diz, amt < 3 ? "KAIOKEN!!" : $"KAIOKEN TIMES {amt:0}!!");
		Avisar(pl, $"uma aura vermelha estoura em volta de você (x{mult:0.##} de poder).");

		// O DM nao avisa: ele so explode voce quando o Ki acaba (o buff Loop:199). Avisar nao muda
		// regra nenhuma -- so evita que a unica forma de descobrir a regra seja perder o corpo.
		if (amt > maestria * Jandirus.Core.Skills.Kaioken.RazaoQueEstouraSemKi)
			Avisar(pl, $"x{amt:0} está acima do dobro da sua maestria (x{maestria:0.#}): se o Ki acabar, "
					 + "seu corpo se despedaça.");

		GD.Print($"[server] {pl.Name}: Kaio-ken x{amt:0} (x{mult:0.##} de poder, maestria {maestria:0.##})");
	}

	/// <summary>
	/// DESLIGA e cobra a conta de desligar (`KaiokenRevert`, kaioken.dm:233).
	///
	/// Duas saidas diferentes, e a diferenca importa: sair por vontade propria e de graca; sair
	/// CAIDO com um multiplo acima de 1,6x a maestria arrebenta o corpo.
	/// </summary>
	private void ReverterKaiokenG2(ServerPlayer pl, bool porKO)
	{
		double amt = _kaiokenAmtG2.GetValueOrDefault(pl.Id, 0);
		double maestria = MaestriaKaiokenG2(pl);
		_kaiokenAmtG2.Remove(pl.Id);
		DesligarBuff(pl, BuffKaiokenG2);   // idempotente: pode ja ter caido no DerrubarBuffs

		if (!porKO) { Avisar(pl, "você para de usar o Kaio-ken."); return; }

		Avisar(pl, "você está cansado demais pra continuar no Kaio-ken.");
		// (v0.3.0) A RAZAO E A DO CORE, a mesma que a tela da escolha escreve (`Kaioken.FraseDoRisco`).
		if (amt > maestria * Jandirus.Core.Skills.Kaioken.RazaoQueEstouraNoNocaute) EstourarG2(pl, "seu corpo se despedaça de dentro pra fora.");
	}

	// =====================================================================
	// 2. FORMA GIGANTE  (Giant Form.dm:50)
	// =====================================================================
	/// <summary>`spawn(10) bigforming = 0` -- 10 ticks do BYOND, um segundo.</summary>
	private const long GiganteTravaMsG2 = 1000;

	/// <summary>
	/// `giant_form_efficiency` (Giant Form.dm:49) -- a da ficha (`Fighter.giant_form_efficiency`), que os degraus 1 e 2 da skill
	/// baixam pra 0,5 e 0,15 (2026-10-16: o nivel da forma passou a subir, ver `GameServer.NiveisQueNaoSubiam.cs`).
	/// </summary>
	private static double EficienciaDoGigante(ServerPlayer pl) => EfeitosDeNivelCravadosDeTeste ? 1 : pl.Ficha.giant_form_efficiency;

	/// <summary>
	/// Segundos medios entre dois drenos de folego do gigante.
	///
	/// O DM enche um `drainbuffer += rand(1,5)` por volta e so cobra quando passa de 20 (Giant
	/// Form.dm:80). Media de 3 por volta = 6,67 voltas = ~10 segundos. Cobrar a fracao equivalente
	/// todo segundo da a MESMA taxa media sem carregar um sorteio por jogador por tick.
	/// </summary>
	/// <summary>
	/// Quantas voltas do Loop do DM cabem numa cobrança de folego do Gigante: o `drainbuffer`
	/// passa de 20 somando ~3 por volta (Giant Form.dm), logo ~6,67 voltas -- e o Loop e de um
	/// segundo. Estava 10 aqui, e por isso o dreno saia 1,5x mais lento que o do original.
	/// </summary>
	private const double VoltasPorCobrancaG2 = 20.0 / 3.0;

	private void FormaGigante(ServerPlayer pl)
	{
		if (EmEspera(pl, _giganteTravaG2, "seu corpo ainda está mudando de tamanho")) return;
		long agora = NowMs();
		_giganteTravaG2[pl.Id] = agora + GiganteTravaMsG2;

		if (DesligarBuff(pl, BuffGiganteG2))
		{
			Avisar(pl, "você solta a energia... e o tamanho.");
			return;
		}

		if (pl.Ficha.KO || EhCadaver(pl)) { Avisar(pl, "caído não se cresce."); return; }

		// Os numeros sao os do `obj/buff/Giant_Form.Buff()` (Giant Form.dm:67-77):
		//   giantFormbuff = 1.55  -> multiplica BP (entra no buffBuff do powerlevel)
		//   Tphysoff += 1.5 / Tphysdef += 1.5 / Tspeed -= 0.5
		// giantFormbuff vale 1 desligado, entao o buff soma 0,55 e o desligar devolve.
		//
		// O SPRITE DOBRANDO -- `animate(container, transform = matrix()*2, time = 5)` -- e da TELA, e chega a quem ve
		// pelo bit da Forma Gigante nas marcas do corpo (`PacoteDeAparencia`, reenviado pelo `SincronizarPorte` a cada
		// virada do buff); o boneco dobra pelo `CharacterVisual.PorteDoGigante`. Dono, 2026-10-15: *"namek gigante n ta
		// deixando o sprite gigante, resolva isso"*.
		LigarBuff(pl, BuffGiganteG2, "Forma Gigante", new()
		{
			["giantFormbuff"] = 0.55,
			["Tphysoff"] = 1.5,
			["Tphysdef"] = 1.5,
			["Tspeed"] = -0.5,
		});

		Avisar(pl, "você concentra a energia e cresce -- muito.");
		GD.Print($"[server] {pl.Name}: Forma Gigante ligada");
	}

	// =====================================================================
	// 3. ELEMENTAL  (demigod.dm:124, o buff em :129)
	// =====================================================================
	/// <summary>
	/// O QUE CADA ELEMENTO SOMA -- tabela literal de `obj/buff/elemental.Buff()` (demigod.dm:136-172).
	///
	/// STEAM E CLOUD SAO IDENTICOS no DM (+0,5 Tspeed, +0,5 Ttechnique), apesar de o texto do
	/// Cloud dizer que ele esta "acima de todos". E copia-e-cola no original, nao desenho -- fica
	/// portado como esta pra nao mudar balanceamento por conta propria.
	/// </summary>
	private static readonly Dictionary<string, Dictionary<string, double>> ElementosG2 =
		new(StringComparer.OrdinalIgnoreCase)
		{
			["Fire"] = new() { ["Tphysoff"] = 1 },
			["Earth"] = new() { ["Tphysdef"] = 1 },
			["Air"] = new() { ["Tspeed"] = 1 },
			["Water"] = new() { ["Ttechnique"] = 1 },
			["Lightning"] = new() { ["Tphysoff"] = 0.5, ["Tspeed"] = 0.5 },
			["Mud"] = new() { ["Ttechnique"] = 0.5, ["Tphysdef"] = 0.5 },
			["Lava"] = new() { ["Tphysoff"] = 0.5, ["Tphysdef"] = 0.5 },
			["Sand"] = new() { ["Tphysdef"] = 0.5, ["Tspeed"] = 0.5 },
			["Steam"] = new() { ["Tspeed"] = 0.5, ["Ttechnique"] = 0.5 },
			["Cloud"] = new() { ["Ttechnique"] = 0.5, ["Tspeed"] = 0.5 },
		};

	/// <summary>
	/// LIGA (ou desliga) o elemento.
	///
	/// DUAS DECISOES QUE PRECISAM ESTAR ESCRITAS:
	///
	/// 1. O ELEMENTO E ESCOLHIDO PELO ID. No DM ele e perguntado num `input()` dentro do
	///    `after_learn` (demigod.dm:81) e guardado em `mob/var/demi_element_type`. O port nao tem
	///    nem popup nem esse campo -- entao a escolha chega como `Elemental_Fire`, `Elemental_Mud`,
	///    e mora num dicionario de SESSAO. NAO existe elemento padrao: sem escolher, a tecnica
	///    recusa e lista as dez opcoes. Inventar um elemento fixo daria stat de graca pra metade
	///    dos Demigods e nenhum pra outra metade, sem ninguem saber por que.
	///
	/// 2. VIROU TOGGLE. O DM so tem `startbuff` (demigod.dm:127) -- nao havia como desligar a nao
	///    ser pelo verb global `Clear_Buffs` ou ficando sem folego. Um buff que drena Ki e nao
	///    desliga e armadilha; aqui apertar de novo desliga.
	///
	/// FORA: o `demi_true_type` (Hellfire/Steel Ice/Atmosphere/Primordial, +1 em dois stats e
	/// `aurasBuff = 1.5`). Ele so e escolhido quando a ASCENSAO comeca (demigod.dm:87), e o port
	/// nao tem Ascensao -- portar o efeito sem a porta que o abre seria dar de graca.
	/// </summary>
	private void Elemental(ServerPlayer pl, string escolha)
	{
		if (escolha.Length > 0)
		{
			if (!ElementosG2.ContainsKey(escolha))
			{
				Avisar(pl, $"'{escolha}' não é um elemento. Escolha entre: {string.Join(", ", ElementosG2.Keys)}.");
				return;
			}
			_elementoG2[pl.Id] = escolha;
			Avisar(pl, $"o elemento que dormia em você tinha nome: {escolha}.");
		}

		if (DesligarBuff(pl, BuffElementalG2)) { Avisar(pl, "o elemento recua."); return; }

		if (pl.Ficha.KO || EhCadaver(pl)) { Avisar(pl, "caído não se chama elemento nenhum."); return; }

		if (!_elementoG2.TryGetValue(pl.Id, out string? elem))
		{
			Avisar(pl, "você ainda não lembrou qual é o seu elemento. Escolha um: "
					 + string.Join(", ", ElementosG2.Keys) + ".");
			return;
		}

		LigarBuff(pl, BuffElementalG2, $"Elemental ({elem})", new(ElementosG2[elem]));
		Avisar(pl, $"o elemento {elem} envolve seu corpo.");
		GD.Print($"[server] {pl.Name}: Elemental ({elem}) ligado");
	}

	// =====================================================================
	// 4. TOQUE DO TEMPO  (kanassa-jin.dm:79)
	// =====================================================================
	/// <summary>
	/// `m.TempBuff("Tspeed"=2, 30)` -- 30 e em ticks do BYOND (deciSEGUNDOS), ou seja TRES
	/// SEGUNDOS. Parece pouco e e pouco mesmo: no DM o Time Touch e um empurrao de um lance, nao
	/// um buff de luta.
	/// </summary>
	private const long TimeTouchDuracaoMsG2 = 3000;

	/// <summary>
	/// RECARGA QUE NAO EXISTE NO DM, e por que ela existe aqui.
	///
	/// La o freio e o `stored_time`: cada toque gasta 1, e o estoque so enche 10 por ANO de jogo
	/// (kanassa-jin.dm:63). O port nao tem calendario nem esse estoque -- sem nenhum freio a
	/// tecnica viraria +2 de velocidade permanente pra um grupo inteiro, bastando marteria-la.
	/// 30 segundos e numero MEU, escolhido pra o buff (3s) ser um lance e nao um estado.
	/// </summary>
	private const long TimeTouchRecargaMsG2 = 30_000;

	/// <summary>
	/// Alcance do toque, em pixels. `view(1)` no DM e o anel de 1 tile em volta -- ate ~1,41 tile
	/// na diagonal. 1,5 tile e o equivalente honesto num mundo de posicao livre.
	/// </summary>
	private const float TimeTouchAlcanceG2 = 48f;

	private void ToqueDoTempo(ServerPlayer pl)
	{
		if (EmEspera(pl, _prontoTimeTouchG2, "o tempo ainda não voltou pra sua mão")) return;
		long agora = NowMs();
		if (pl.Ficha.KO || EhCadaver(pl)) { Avisar(pl, "você não está em condições."); return; }

		ServerPlayer? alvo = AlvoDeTecnica(pl, TimeTouchAlcanceG2);
		if (alvo == null) { Avisar(pl, "não há ninguém ao seu alcance pra tocar."); return; }

		if (!LigarBuff(alvo, BuffTimeTouchG2, "Toque do Tempo",
					   new() { ["Tspeed"] = 2 }, duracaoMs: TimeTouchDuracaoMsG2))
		{
			Avisar(pl, $"{alvo.NomeVisto} ainda está carregando o seu último toque.");
			return;
		}

		// O PRECO SAI EM IDADE, no ALVO (`m.Age += 0.1`): um mes, nos meses da idade dele, que viram ano quando fecham (2026-10-17, o
		// calendario -- ver `EnvelhecerMeses`).
		EnvelhecerMeses(alvo, 1);

		_prontoTimeTouchG2[pl.Id] = agora + TimeTouchRecargaMsG2;
		Avisar(pl, $"você toca {alvo.NomeVisto} e empurra o tempo dele.");
		Avisar(alvo, $"{pl.NomeVisto} te toca: o mundo desacelera em volta -- e você envelhece um pouco.");
		GD.Print($"[server] {pl.Name}: Time Touch em {alvo.Name}");
	}

	/// <summary>
	/// QUEM SAIU LEVA O ESTADO DELE JUNTO -- inscrito no `EsquecerTecnicas`, porque id se reusa e
	/// nenhum destes dicionarios vai pro disco: o estado nao pode renascer em cima do proximo dono do id.
	/// </summary>
	private void EsquecerG2(int id)
	{
		_kaiokenAmtG2.Remove(id);
		_giganteTravaG2.Remove(id);
		_elementoG2.Remove(id);
		_prontoTimeTouchG2.Remove(id);
		_prontoGrowthG2.Remove(id);
	}

	// =====================================================================
	// 5. ESTIRAO  (saibaman.dm:53)
	// =====================================================================
	/// <summary>
	/// RECARGA QUE NAO EXISTE NO DM. La o unico freio e o `Age += 0.1` -- e envelhecer custa caro
	/// num jogo com morte por velhice. O port nao tem morte por idade, entao sem recarga isto
	/// seria `Ki += MaxKi*2` infinito -- e o Ki acima de 100% entra LINEAR no BP expresso
	/// (`kiratio`, Fighter.Power.cs:40), ou seja: BP infinito com dois cliques.
	/// 120 segundos e numero MEU, e existe so pra tapar esse buraco.
	/// </summary>
	private const long GrowthRecargaMsG2 = 120_000;

	private void Estirao(ServerPlayer pl)
	{
		if (EmEspera(pl, _prontoGrowthG2, "seu corpo ainda está assentando o último estirão")) return;
		long agora = NowMs();

		// `if(IsAVampire||immortal||biologicallyimmortal||dead||DeathRegen<2)` (saibaman.dm:57).
		//
		// DEFEITO DO DM, NAO PORTADO: a mensagem diz que "grandes quantidades de Regeneração de
		// Morte" bloqueiam, mas a condicao testa `DeathRegen<2` -- ou seja, bloqueia quem tem
		// POUCA. Esta invertida. Como nem DeathRegen nem imortalidade nem vampirismo existem no
		// port, sobra o unico gate que da pra checar: estar morto.
		if (pl.Ficha.dead) { Avisar(pl, "um cadáver não cresce."); return; }

		EnvelhecerMeses(pl, 1);         // "um mês de idade" -- o texto do proprio verb
		pl.Ficha.Ki += pl.Ficha.MaxKi * 2;
		pl.Ficha.AttackGain(_rng, 5);   // `Attack_Gain(5)`

		_prontoGrowthG2[pl.Id] = agora + GrowthRecargaMsG2;
		pl.Ficha.Statify();
		Avisar(pl, $"você cresce de uma vez: a energia transborda ({pl.Ficha.Ki:0} de {pl.Ficha.MaxKi:0}).");
		GD.Print($"[server] {pl.Name}: Growth Spurt (Ki {pl.Ficha.Ki:0})");
	}

	// =====================================================================
	// 6. PUNHO ESPIRITUAL  (Spirit.dm:441)
	// =====================================================================
	// `SpiritFistCost` e `SpiritFistDamage` ERAM DUAS CONSTANTES AQUI ("sem niveis no port, fica 2").
	// Agora sao `Fighter.SpiritFistCost` / `SpiritFistDamage` (Spirit.dm:436-439), que os degraus 1 e 2
	// da skill dividem e multiplicam pelo canal multiplicativo do `niveis.json`. O dano plano do DM e
	// `MeleeAttack(SpiritFistDamage*3, TRUE)` (:446): 3x o campo, e nao 3 cravado.

	/// <summary>`usr.basicCD += 45` -- 45 ticks do BYOND, 4,5 segundos.</summary>
	private const double SpiritFistRecargaSG2 = 4.5;

	/// <summary>
	/// SOCO CRITICO PAGO COM FOLEGO.
	///
	/// O CRITICO E FORCADO DE VERDADE, e vale explicar como. O `MeleeResolver.Resolver` decide o
	/// crit sozinho (`ChanceCrit`) e nao tem parametro de forcar -- e o DM forca de fato aqui: o
	/// `MeleeAttack(dano, TRUE)` passa `iscrit` na posicao certa (diferente do soco comum, onde o
	/// `hitProc` recebia cinco argumentos pra seis parametros e o crit nunca chegava; e o defeito 1
	/// documentado no proprio MeleeResolver).
	///
	/// A saida foi levantar o botao global de chance de crit pra 100 em volta da UNICA chamada, com
	/// `finally` garantindo a volta. E feio, e e de proposito: a alternativa era escrever uma
	/// segunda cadeia de dano so pra esta tecnica -- que e exatamente o defeito 4 do original
	/// (`AttackMultiple` com o proprio caminho paralelo, embaralhando argumentos). Duas cadeias de
	/// dano divergem; um knob restaurado no finally, nao.
	/// </summary>
	private void PunhoEspiritual(ServerPlayer pl)
	{
		CombatState ca = pl.Combate;
		if (ca == null) return;

		// `!usr.med && !usr.train && !usr.KO && !usr.basicCD && usr.canfight` -- Spirit.dm:444.
		if (pl.Ficha.med || pl.Ficha.train) { Avisar(pl, "não dá, concentrado desse jeito."); return; }
		if (!ca.PodeAtacar())
		{
			Avisar(pl, ca.Recarga > 0
				? $"seus golpes ainda estão se recompondo ({ca.Recarga:0.#}s)."
				: "você não está em condições de golpear.");
			return;
		}

		// `var/kireq = angerBuff * usr.Ephysoff * SpiritFistCost` -- e sai da STAMINA, nao do Ki
		// (o nome da variavel no DM e "kireq", mas o desconto e `usr.stamina -= kireq`).
		double custo = pl.Ficha.angerBuff * pl.Ficha.Ephysoff * pl.Ficha.SpiritFistCost;
		if (pl.Ficha.stamina < custo)
		{
			Avisar(pl, $"isso pede {custo:0.#} de fôlego (você tem {pl.Ficha.stamina:0.#}).");
			return;
		}

		if (Marcado(pl) is { } mira)
			pl.Facing = Jandirus.Core.World.MoveRules.FacingFrom(mira.Pos - pl.Pos, pl.Facing);

		// Fechar a distancia ANTES de bater e o que o `Attack()`/`MeleeAttack` do DM faz, e e o
		// mesmo caminho do soco comum daqui -- sem isso o punho sai no vazio por meio tile.
		Aproximar(pl, longo: false);

		// A RECARGA E COBRADA SEMPRE, mesmo errando: `usr.basicCD += 45` acontece ANTES do
		// `if(MeleeAttack(...))`. So o FOLEGO e que depende de ter encontrado alguem.
		ca.Recarga = Math.Max(ca.Recarga, SpiritFistRecargaSG2);
		pl.AtaqueAte = NowMs() + (long)(SpiritFistRecargaSG2 * 1000);
		ca.Guardar(false);

		// A BUSCA DO SOCO, que pula quem esta `Intocavel`, e aqui ela e a letra do DM e nao divergencia: o
		// `MeleeAttack` desemboca no `doAttack`, que so bate se `M.attackable` (`attack cmn.dm:98`). E golpe;
		// os gestos (ensinar, convidar) e que usam o `QuemEstaNaFrente`.
		ServerPlayer? alvo = AlvoNaFrente(pl);
		if (alvo == null)
		{
			// (o punho no vazio nao rende, como o soco no ar -- ver `GameServer.Ganhos.cs`)
			ca.ZerarCombo();
			AnunciarSocoNoAr(pl);
			Avisar(pl, "o punho espiritual passa pelo vazio.");
			return;
		}

		CombatState cd = alvo.Combate;
		double angulo = MeleeArea.AnguloDeChegada(alvo.Pos, alvo.Facing, pl.Pos);

		GolpeResultado r;
		double critAntes = CombatKnobs.ChanceCrit;
		try
		{
			CombatKnobs.ChanceCrit = 100;
			r = MeleeResolver.Resolver(ca, cd, angulo, _rng, tipo: 1, addDano: pl.Ficha.SpiritFistDamage * 3);
		}
		finally { CombatKnobs.ChanceCrit = critAntes; }

		pl.Ficha.stamina -= custo;
		MarcarAgressao(alvo, pl);
		AoGolpeRacial(pl, alvo, r);   // (v0.4.0) as passivas dos dois lados
		// (2026-10-16) O PONTO DA SKILL: `if(MeleeAttack(...)) SpiritFistFireCount += 1` (`Spirit.dm:447`) -- o punho que achou alguem.
		if (!NiveisDeSkill.FontesDoAdendo18DesligadasDeTeste) pl.Niveis.Creditar(PathDoSpiritFist, 1);

		if (r.Encostou) ca.SomarCombo(); else ca.ZerarCombo();

		// O bit do mestre e o peso da luta, iguais ao soco comum -- ver o bloco em `GameServer.Combat.cs`.
		double luta = FatorDaLuta(pl, alvo);
		if (luta > 0) pl.Ficha.AttackGain(_rng, luta * pl.Ficha.FightGainMult(alvo.Ficha, EhMeuMestre(pl, alvo), EhColegaDeMestre(pl, alvo)));
		if (luta > 0 && r.Encostou)   // (2026-10-28, o pedido 148) quem apanha, pela propria barra
			alvo.Ficha.AttackGain(_rng, FatorDaLuta(pl, alvo, quemGanha: alvo) *
				alvo.Ficha.FightGainMult(pl.Ficha, EhMeuMestre(alvo, pl), EhColegaDeMestre(alvo, pl)), recebido: true);

		// O CONTRA CONTINUA VALENDO. Deixar o punho ignorar a guarda perfeita faria dele o jeito
		// de furar o sistema de contra-ataque -- e ai ninguem mais usaria soco.
		if (r.Desfecho == Desfecho.Contra)
		{
			GolpeResultado devolta = MeleeResolver.Resolver(
				cd, ca, MeleeArea.AnguloDeChegada(pl.Pos, pl.Facing, alvo.Pos), _rng, tipo: 1);
			MarcarAgressao(pl, alvo);
			ResolverDesfecho(alvo, pl, devolta);
			AnunciarGolpe(alvo, pl, devolta, 2);
		}

		ResolverDesfecho(pl, alvo, r);
		AnunciarGolpe(pl, alvo, r, 3);   // sempre o baque grande: e um golpe carregado
		Avisar(pl, $"seu punho espiritual estoura em {alvo.NomeVisto} (-{custo:0.#} de fôlego).");
	}

	// =====================================================================
	// O TICK DO LOTE -- precisa ser chamado UMA VEZ POR SEGUNDO
	// =====================================================================
	/// <summary>
	/// COBRA O ALUGUEL das tres tecnicas sustentadas do lote e derruba as que nao se pagam mais.
	///
	/// UMA VEZ POR SEGUNDO, junto de <see cref="TickDasTecnicas"/>. As contas abaixo sao as do DM
	/// divididas por <see cref="LoopDmG2"/> -- ver o comentario de cabecalho da classe.
	/// </summary>
	public void TickTecnicasG2()
	{
		TickKaiokenG2();
		TickGiganteG2();
		TickElementalG2();
	}

	/// <summary>
	/// O `Loop()` do buff de Kaio-ken (kaioken.dm:179-204), por segundo.
	///
	/// A RECONCILIACAO NO TOPO NAO E ZELO: `TickDosBuffs` derruba TODO buff de quem caiu, e ele
	/// pode rodar antes ou depois deste tick dependendo de como o dispatch foi ligado. Se o buff
	/// sumiu por baixo do dicionario, o desligar precisa acontecer do mesmo jeito -- inclusive a
	/// explosao de quem estava acima da propria maestria.
	/// </summary>
	private void TickKaiokenG2()
	{
		foreach (int id in _kaiokenAmtG2.Keys.ToList())
		{
			if (!_players.TryGetValue(id, out ServerPlayer? pl)) { _kaiokenAmtG2.Remove(id); continue; }

			double amt = _kaiokenAmtG2[id];
			double maestria = MaestriaKaiokenG2(pl);

			if (pl.Ficha.KO || EhCadaver(pl) || !TemBuff(pl, BuffKaiokenG2))
			{
				ReverterKaiokenG2(pl, porKO: true);
				continue;
			}

			// A FORMA QUE NAO SUSTENTA O KAIO-KEN, conferida AO VIVO -- o `Loop()` do DM (:182-187) ja fazia isto pro Blue. Quem chegou
			// na forma por um caminho que nao passa pelo `EntrarNaForma` (o admin, a absorcao, a saga escrevem a forma direto) perde o
			// Kaio-ken no segundo seguinte. Era a copia da regra do Blue pelo `Fighter.ssj`, morta como a do botao. (2026-10-21) O macaco
			// tambem: virar Oozaru nao passa pelo `EntrarNaForma` -- e aqui que ele perde o Kaio-ken (`FormaDoKaiokenG2`).
			Jandirus.Core.Forms.FormaDef? forma = FormaDoKaiokenG2(pl);
			Jandirus.Core.Skills.Kaioken.Veto veto = VetoDoKaiokenG2(pl, forma);
			if (veto != Jandirus.Core.Skills.Kaioken.Veto.Nenhum)
			{
				Avisar(pl, Jandirus.Core.Skills.Kaioken.FraseDoVeto(veto, forma));
				ReverterKaiokenG2(pl, porKO: false);
				continue;
			}

			// `if(container.Ki > (100/container.KiMod))` -- o piso de folego pra sustentar.
			double piso = 100 / Math.Max(pl.Ficha.KiMod, 0.01);
			if (pl.Ficha.Ki <= piso)
			{
				// aqui o DM manda a mensagem de cansaco E explode quem passou de mastery*2
				Avisar(pl, "você está cansado demais pra continuar no Kaio-ken.");
				if (amt > maestria * Jandirus.Core.Skills.Kaioken.RazaoQueEstouraSemKi) EstourarG2(pl, "seu corpo se despedaça de dentro pra fora.");
				_kaiokenAmtG2.Remove(id);
				DesligarBuff(pl, BuffKaiokenG2);
				continue;
			}

			// `ssj` do DM = qual degrau da escada Saiyajin. O port guarda isso no `Forma`, cujo id
			// e o MESMO numero x10 (ver o comentario do enum Forma). O `Fighter.ssj` existe mas
			// ninguem escreve nele por aqui -- ler dele deixaria o termo travado em 1 pra sempre.
			// O `mob/var/ssj` do DM: o catalogo guarda o numero literal de la em `NumeroDm`, e o -1
			// das formas que o original nao numerava vira 0 -- "nenhum degrau da escada Saiyajin".
			double ssj = Math.Max(0, pl.Forma.Def?.NumeroDm ?? 0);

			double razao = amt / Math.Max(maestria, 0.01);

			pl.Ficha.Ki -= 0.05 * razao * pl.Ficha.BaseDrain() / LoopDmG2;

			// `SpreadDamage(max(kaioamount/KaiokenMastery*3, 1) * 0.1 * (ssj+1) * max(log(kaioamount),1))`
			// -- `log()` de um argumento no DM e logaritmo NATURAL.
			double dano = Math.Max(razao * 3, 1) * 0.1 * (ssj + 1)
						* Math.Max(Math.Log(Math.Max(amt, 1)), 1) / LoopDmG2;
			EspalharDanoG2(pl, dano, _rng);

			// `staminadrainMod` do DM e reescrito pra 1 todo statify (master.dm:45) -- e knob morto.
			// O equivalente VIVO daqui e o `staminadrainStyle`, que o estilo de luta escreve.
			pl.Ficha.stamina = Math.Max(0, pl.Ficha.stamina
				- razao * 0.03 * (ssj + 1) * pl.Ficha.staminadrainStyle / LoopDmG2);

			// MAESTRIA: 0,001 por volta ate x20, e cem vezes mais devagar depois (teto 50). O
			// comentario do DM e literal: "kaioken is long as fuck to master".
			// (2026-10-16) o ECHOED INSANITY do Corrupted Majin com a Forma Pura -- ver `FatorDeMaestriaDoCorpo`
			double eco = FatorDeMaestriaDoCorpo(pl);
			if (maestria < 20) maestria += 0.001 * amt / LoopDmG2 * eco;
			else maestria = Math.Min(maestria + 0.00001 * amt / LoopDmG2 * eco, 50);
			pl.Ficha.KaiokenMastery = maestria;   // na ficha: e o que vai pro disco
		}
	}

	/// <summary>O `Loop()` do Giant Form (Giant Form.dm:78-83), por segundo.</summary>
	private void TickGiganteG2()
	{
		foreach (ServerPlayer pl in _players.Values)
		{
			if (!TemBuff(pl, BuffGiganteG2)) continue;

			// O DM enche um `drainbuffer` e so cobra quando ele passa de 20, somando ~3 por volta
			// do Loop -- o que da uma cobrança a cada ~6,7 voltas, NAO a cada 10 segundos. Dividir
			// por 10 fazia o folego cair quase sete vezes mais devagar que no original, e forma
			// cara que sai barata e forma que ninguem desliga.
			//
			// Aqui a cobrança e continua e por segundo: mesma quantia no mesmo tempo, sem o
			// serrilhado do buffer. O primeiro pulso do DM demora (o buffer enche), e essa
			// carencia inicial nao existe mais -- e diferenca de um pulso, nao de escala.
			double porDreno = TransDrainG2
							* Math.Max(0.001, pl.Ficha.maxstamina * EficienciaDoGigante(pl) * 0.005) / 2;
			double porSegundo = porDreno / VoltasPorCobrancaG2;

			double minimo = pl.Ficha.maxstamina * 0.005 * TransDrainG2 * EficienciaDoGigante(pl);
			if (pl.Ficha.stamina < minimo && !EhCadaver(pl))
			{
				// O DM nao desliga o gigante por falta de folego: o `if` simplesmente para de
				// cobrar, e a forma fica de graca. Aqui ela CAI -- forma que se sustenta sozinha
				// quando o corpo desiste e forma permanente com passos extras.
				DesligarBuff(pl, BuffGiganteG2);
				Avisar(pl, "o fôlego acaba e você encolhe de volta.");
				continue;
			}

			pl.Ficha.stamina = Math.Max(0, pl.Ficha.stamina - porSegundo);
		}
	}

	/// <summary>O `Loop()` do buff elemental (demigod.dm:199-208), por segundo.</summary>
	private void TickElementalG2()
	{
		foreach (ServerPlayer pl in _players.Values)
		{
			if (!TemBuff(pl, BuffElementalG2)) continue;

			double magi = Math.Max(pl.Ficha.Emagiskill, 0.01);

			if (pl.Ficha.stamina < pl.Ficha.maxstamina * (0.001 / magi))
			{
				DesligarBuff(pl, BuffElementalG2);
				Avisar(pl, "sem fôlego, o elemento se dispersa.");
				continue;
			}

			// `if(prob(20)) container.Ki -= (0.1/Emagiskill)*BaseDrain` -- por volta de loop. Aqui
			// vale o VALOR ESPERADO (20% do custo) por volta, dividido pra virar taxa por segundo:
			// sortear a 1 Hz daria a mesma media com ruido que o jogador leria como bug.
			pl.Ficha.Ki -= 0.2 * (0.1 / magi) * pl.Ficha.BaseDrain() / LoopDmG2;

			pl.Ficha.stamina = Math.Max(0, pl.Ficha.stamina
				- TransDrainG2 * Math.Max(0.001, 0.01 / magi) / LoopDmG2);

			if (pl.Ficha.Ki <= pl.Ficha.MaxKi * (0.001 / magi))
			{
				DesligarBuff(pl, BuffElementalG2);
				Avisar(pl, "você está cansado demais pra sustentar a forma.");
			}
		}
	}

	// =====================================================================
	// FERRAMENTAS DO LOTE
	// =====================================================================
	/// <summary>
	/// `SpreadDamage()` (Injuries.dm:63): o mesmo dano em CADA membro sorteavel. Nao-letal de
	/// proposito -- o dano continuo do Kaio-ken nocauteia, e quem MATA e a explosao separada
	/// (`Body_Parts()`), que so dispara nas duas condicoes escritas no DM.
	///
	/// (2026-10-24) COM <paramref name="sorteio"/>, CADA MEMBRO LEVA O DANO VEZES O SEU SORTEIO (ver <see cref="VariacaoDoKaiokenG2"/>)
	/// -- o tique do Kaio-ken passa o dele. Sem sorteio, o mesmo valor em todos (as bancadas do escudo).
	/// </summary>
	private static void EspalharDanoG2(ServerPlayer pl, double dano, Random? sorteio = null)
	{
		// CORPO INTOCAVEL NAO PAGA O KAIO-KEN. O dano e AUTO-INFLIGIDO, e a decisao aqui e cobrir o
		// proprio corpo tambem: o que o dono prometeu e "durante a cinematica ninguem morre
		// transformando", e um Kaio-ken ligado que continua cozinhando o corpo pelos 140 s da estreia
		// do SSJ3 mata exatamente o jogador que o escudo existe pra proteger -- e ele nao tinha como
		// desligar nada, porque a cena prende o corpo. O dreno de Ki ja para em cena pelo mesmo motivo
		// (`TickDaForma`); isto e a mesma regra, no mesmo prazo.
		//
		// Antes do laco, e nao so no `Ferir`: o `DeveNocautear` la embaixo le o ESTADO do corpo.
		//
		// (2026-10-27) E A PERGUNTA E O `Blindado`, nao o `Intocavel`: a zona segura so barra golpe de outro corpo, e la dentro o Kaio-ken
		// drena (o pedido 113 do dono).
		if (dano <= 0 || pl.Combate is not { Blindado: false }) return;
		foreach (BodyPart p in pl.Combate.Corpo.Partes.ToList())
			if (!p.Decepado && !p.Aninhado)
				pl.Combate.Ferir(p, dano * FatorDoMembroG2(sorteio), letal: false, soNosAninhados: !RepiqueNaVirilhaDeTeste, doMundo: true);
		pl.Combate.SincronizarVida();

		if (!pl.Ficha.KO && !EhCadaver(pl) && pl.Combate.Corpo.DeveNocautear())
			pl.Combate.Nocautear(MeleeResolver.TetoDoNocaute, porVital: true);
	}

	// =====================================================================
	// O KAIO-KEN NO CORPO TODO (dono, 2026-10-24)
	// =====================================================================
	// *"o kaioken deveria dar dano no corpo todo ao mesmo tempo com pequenas variaçoes em algumas partes, pq atualmente parece q ele
	// sempre começa pela virilha e dps vai pro resto"*. DUAS coisas desigualavam um dano que era o mesmo em todo membro:
	//   * O REPIQUE (medido na r1 do `kaiokencorpo`: a virilha perdeu 28,9 contra 22,5 do resto, com a cura igual pra todos): ela mora
	//     no abdomen (`BodyPart.Dono`) sem ser aninhada, e levava o dano dela E 20% do do abdomen (`Body.Ferir`). Agora o dano espalhado
	//     do Kaio-ken so repica nos aninhados de verdade -- cerebro, orgaos, maos e pes (`soNosAninhados`).
	//   * A CURA de fora de luta, que tem um canal de cada membro (`Regeneracao.TaxaDoMembro`: o torso costura 2, a virilha 0,5): no
	//     Kaio-ken baixo de quem ja o domina, a costura do torso, da cabeca, dos bracos e das pernas dava conta do dano, e a da virilha nao.

	/// <summary>
	/// O KAIO-KEN ACESO PARA A COSTURA DE CADA MEMBRO -- o canal 1 da cura (`Regeneracao.Tique`, `costuraParada`). Os canais espalhados,
	/// iguais pra todo membro, seguem a regra de sempre: o corpo ainda se cura fora de luta, so que por igual. Lido pelo
	/// `RegenerarPassivo`.
	/// </summary>
	private bool KaiokenParaACosturaG2(ServerPlayer pl) => !KaiokenCosturaCadaMembroDeTeste && _kaiokenAmtG2.ContainsKey(pl.Id);

	/// <summary>
	/// A VARIACAO DE CADA MEMBRO, por tique: o dano vezes um sorteio entre 1 - isto e 1 + isto (<see cref="FatorDoMembroG2"/>). Na
	/// media e o mesmo dano em todos -- o corpo cai junto --, e no caminho um membro fica um pouco a frente ou atras dos outros.
	/// </summary>
	private const double VariacaoDoKaiokenG2 = 0.25;

	private static double FatorDoMembroG2(Random? sorteio) =>
		sorteio == null || KaiokenSemVariacaoDeTeste ? 1 : 1 + VariacaoDoKaiokenG2 * (2 * sorteio.NextDouble() - 1);

	/// <summary>
	/// DEFEITO INJETADO (`--v030teste`, KK f): a costura de cada membro segue com o Kaio-ken aceso -- o jogo de antes, em que so a
	/// virilha caia. Lido pelo <see cref="KaiokenParaACosturaG2"/>. Falso em jogo, sempre.
	/// </summary>
	internal static bool KaiokenCosturaCadaMembroDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (`--v030teste`, KK f): o mesmo dano em todo membro, sem o sorteio. Lido pelo <see cref="FatorDoMembroG2"/>.
	/// Falso em jogo, sempre.
	/// </summary>
	internal static bool KaiokenSemVariacaoDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (`--v030teste`, KK f): o dano espalhado volta a repicar do abdomen na virilha -- o jogo de antes. Lido pelo
	/// <see cref="EspalharDanoG2"/>. Falso em jogo, sempre.
	/// </summary>
	internal static bool RepiqueNaVirilhaDeTeste;

	/// <summary>
	/// `Body_Parts()` -- o corpo se desfaz. E o preco de usar um Kaio-ken acima do que o corpo
	/// domina e ficar sem Ki no meio.
	///
	/// Nao ha um "gib" no port, entao o equivalente honesto e zerar todo membro com dano LETAL e
	/// deixar as regras normais de corpo decidirem (nucleo zerado = morte; raca que regenera
	/// membro entra em coma em vez de morrer, que e o `canheallopped`).
	/// </summary>
	private void EstourarG2(ServerPlayer pl, string motivo)
	{
		// O CORPO NAO SE DESFAZ EM CENA -- mesma regra do `EspalharDanoG2` logo acima, e aqui ela e
		// literalmente a diferenca entre morrer e nao morrer: este e o caminho que MATA no Kaio-ken.
		// A cobranca nao some, so espera: assim que a cena acaba, o Ki abaixo do minimo estoura o
		// corpo no proximo tique, como sempre estourou. (2026-10-27) Pelo `Blindado`: a zona segura nao segura o corpo que se desfaz.
		if (pl.Combate is not { Blindado: false }) return;
		Avisar(pl, motivo);

		foreach (BodyPart p in pl.Combate.Corpo.Partes.ToList())
			if (!p.Decepado) pl.Combate.Ferir(p, p.VidaMax * 10, letal: true, doMundo: true);
		pl.Combate.SincronizarVida();

		if (pl.Combate.Corpo.DeveMorrer() && !pl.Combate.Corpo.RegeneraDecepado
			&& pl.Combate.Morrer())
		{
			GD.Print($"[server] {pl.Name} EXPLODIU com o Kaio-ken");
		}
		else if (!pl.Ficha.KO && pl.Combate.Corpo.DeveNocautear())
		{
			pl.Combate.Nocautear(MeleeResolver.TetoDoNocaute, porVital: true);
			GD.Print($"[server] {pl.Name} se despedacou com o Kaio-ken (regenera: entrou em coma)");
		}
	}
}
