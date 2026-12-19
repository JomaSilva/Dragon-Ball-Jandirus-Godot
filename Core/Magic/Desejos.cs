namespace Jandirus.Core.Magic;

/// <summary>O que o desejo precisa saber ANTES de acontecer -- e o que o menu tem que pedir.</summary>
public enum AlvoDoDesejo
{
	/// <summary>Cai em quem pediu. A maioria.</summary>
	Nenhum,

	/// <summary>Alguem VIVO ao alcance do dragao.</summary>
	Vivo,

	/// <summary>Alguem MORTO -- e o `for(var/mob/M) if(M.dead)` do original.</summary>
	Morto,

	/// <summary>Um planeta destruido.</summary>
	Planeta,

	/// <summary>Um Saiyajin vivo, pra servir de molde.</summary>
	Saiyajin,
}

/// <summary>
/// UMA LINHA DA TABELA DE DESEJOS. Dado puro -- o EFEITO e codigo de servidor e mora no
/// `GameServer.Desejos.cs`, pelo mesmo recorte que <see cref="Skills.Tecnicas"/> ja usa.
/// </summary>
public sealed class DesejoDef
{
	/// <summary>Id estavel, o que viaja no verbo. Nunca traduzido.</summary>
	public string Id = "";

	/// <summary>O nome do desejo no `switch` do DM -- a chave literal de `WishTable.dm:180`.</summary>
	public string Dm = "";

	/// <summary>Onde ele mora no original. Sempre preenchido: e a fonte, e ela se confere.</summary>
	public string Linha = "";

	/// <summary>Como o jogador le.</summary>
	public string Nome = "";

	public string Desc = "";

	/// <summary>
	/// O `TrueWishPower` MINIMO -- o degrau em que ele entra na lista (`WishTable.dm:125-146`).
	/// Zero = sempre aparece.
	/// </summary>
	public double Patamar;

	/// <summary>
	/// O GATE QUE **DE VERDADE** MORDE -- `if(TrueWishPower>=7 && Wishs<=2)` (:142).
	///
	/// E a UNICA diferenca mecanica entre Shenron e Porunga: o set eterno de Namek tem `Wishs = 3`,
	/// entao "Revive-All" e "Kill Somebody" **nao existem nele**. Ver <see cref="Desejos.Menu"/>.
	/// </summary>
	public bool SoAteDoisPedidos;

	/// <summary>So aparece se o criador comprou o desejo supremo (`HasStrongestWish`, :147-148).</summary>
	public bool PedeSupremo;

	/// <summary>
	/// So aparece pro Kaioshin da classe Golden Apple (`kai_body_wish_ok`). (2026-12-07, o pedido 307) So o corpo de Saiyajin do Super
	/// Shenron (<see cref="Desejos.DoSuper"/>, `ProceduralSpace.dm:1598`) o tem: o do Shenron comum (`WishTable.dm:149`) saiu da tabela.
	/// </summary>
	public bool PedeKaioshin;

	/// <summary>So aparece pra quem tem 25% ou mais de genoma Saiyajin (:141).</summary>
	public bool PedeSangueSaiyajin;

	public AlvoDoDesejo Alvo = AlvoDoDesejo.Nenhum;

	/// <summary>
	/// O EFEITO ESTA PORTADO? Falso = o desejo APARECE na lista e diz que ainda nao foi trazido, sem
	/// consumir pedido.
	///
	/// ============================ POR QUE ELE APARECE, EM VEZ DE SUMIR ============================
	/// E a mesma escolha (e o mesmo argumento) do <see cref="Skills.Modo.NaoPortada"/>: *"e tentador
	/// listar so o que funciona, mas ai o jogo fica sem como responder 'isso existe e ainda nao faz
	/// nada'"*. Sumir com a linha faria a tabela do port parecer completa -- e faria o jogador que leu
	/// o guia do jogo antigo procurar pra sempre um desejo que ele nunca vai achar.
	///
	/// E ele **nao consome o pedido**: um botao que promete e pior que um botao que nao existe, mas um
	/// botao que promete E COBRA e o pior dos tres.
	/// ========================================================================================
	/// </summary>
	public bool Portado = true;

	/// <summary>Por que nao foi portado. Obrigatorio quando <see cref="Portado"/> e falso.</summary>
	public string Falta = "";
}

/// <summary>
/// **A TABELA DE DESEJOS** -- a lista, os patamares e a conta do poder. Porte de
/// `Code/Modules/Magic/WishTable.dm`.
///
/// ============================ A CONTA DO PATAMAR E DECORATIVA, E ISSO E MEDIDO ============================
/// `TrueWishPower = log(max(WishPower/Wishs,1))^2 + 1` (:117), com `log` NATURAL. Invertendo, um
/// patamar T exige `WishPower >= Wishs * e^sqrt(T-1)`: T>=10 pede apenas **20x** o numero de pedidos.
///
/// Como `WishPower` e o BP do criador (milhoes), **todos os patamares sao trivialmente satisfeitos** --
/// ate o set eterno, com 2.000.000 e 3 pedidos, chega a T ~= 180. A escada de poder do original e
/// enfeite, e o unico gate que morde de verdade e o `Wishs<=2` do patamar 7.
///
/// A conta foi portada **assim mesmo**, exatamente como esta la. Nao por preguica: mexer nela seria
/// rebalancear um sistema inteiro por conta propria, e a regra da casa e formula 1:1. O que este
/// comentario faz e garantir que ninguem descubra isso de novo do zero daqui a seis meses.
/// ========================================================================================================
///
/// ============================ DOIS DEFEITOS DE MENU DO ORIGINAL, FECHADOS ============================
///   1. **`var/list/WishList = list()` esta FORA do `while`** (:118) e os `WishList+=` estao DENTRO.
///      No segundo pedido da mesma invocacao o menu vinha com todas as entradas DUPLICADAS, e no
///      terceiro triplicadas -- visivel pro jogador em todo Porunga. Aqui o menu e uma funcao pura
///      que devolve uma lista nova, entao o defeito nao tem onde morar.
///   2. **`WishCount += GenerateWishList(usr)`** (`Dragonballs.dm:229`) soma NULL: a proc nao tem
///      `return` e a contagem real acontece dentro dela. A soma de fora e no-op. Aqui quem conta e
///      `ContarUmDesejo`, um funil so, e ele e chamado de um lugar so.
/// ================================================================================================
/// </summary>
public static class Desejos
{
	// =====================================================================
	// A CONTA
	// =====================================================================
	/// <summary>
	/// `TrueWishPower = log(max(WishPower/Wishs,1))^2 + 1` (`WishTable.dm:117`).
	///
	/// **`log()` DO BYOND E LOGARITMO NATURAL** com um argumento so -- e nao base 10. Trocar por
	/// `Log10` faria todo patamar acima de 3 ficar inalcancavel e a tabela inteira encolheria pra tres
	/// linhas, calada. E o mesmo cuidado que o `expbarrier` ja custou uma sessao inteira neste projeto.
	/// </summary>
	public static double PoderVerdadeiro(double poder, int pedidos)
	{
		double razao = Math.Max(poder / Math.Max(pedidos, 1), 1);
		double l = Math.Log(razao);
		return l * l + 1;
	}

	/// <summary>`WishPower*=1.1` do "Nothing (Waste Wish)" (`WishTable.dm:154`).</summary>
	public const double GordoDoDesejoVazio = 1.1;

	/// <summary>
	/// `originator.zenni+=50000000` (`WishTable.dm:308`). (2026-12-09, o pedido 359) Desde o nerf das esferas comuns ela e so a BASE dos
	/// dragoes fortes: as Black Star dao 5 x ela (250 milhoes) e o Super Shenlong 20 x (o <see cref="ZeniDoSuperDesejo"/>, um bilhao). A
	/// riqueza das esferas comuns e a <see cref="ZeniDasEsferasComuns"/>.
	/// </summary>
	public const double ZeniDoDesejo = 50_000_000;

	/// <summary>
	/// (2026-12-09, o pedido 359) A RIQUEZA DAS ESFERAS COMUNS -- o set de jogador (e as copias dele) e o Porunga: 3.000.000 DIVIDIDOS
	/// PELOS PEDIDOS QUE O SET TEM. O dono: *"Acho q seria bom nerfar o desejo de dinheiro das esferas normais pra 3 milhoes no caso de 1
	/// pedido ou 1 milhao por pedido se tiver 3 pedidos como porunga de namek, assim sendo 2 pedidos 1.5m cada (divide os 3 pelo numero de
	/// pedidos q o set tem)"*. Um pedido = 3.000.000; dois = 1.500.000 cada; tres (o Porunga) = 1.000.000 cada. O divisor e o `Desejos`
	/// do set (os pedidos que ele TEM), e nao os que sobram: o terceiro pedido do Porunga vale o mesmo que o primeiro.
	///
	/// ============================ DESVIO DO DM ============================
	/// O `WishTable.dm:308` da 50.000.000 em qualquer dragao, de um pedido ou de tres. Aqui as esferas comuns dao 3.000.000 divididos pelos
	/// pedidos (o dono, acima). As Black Star e o Super Shenlong ficam como estavam (250 milhoes e um bilhao): o dono falou das "esferas
	/// normais" -- se eles entram no nerf e pergunta pra ele.
	/// ======================================================================
	/// </summary>
	public const double ZeniDasEsferasComuns = 3_000_000;

	/// <summary>
	/// (2026-12-09, o pedido 359) A RIQUEZA DE UM PEDIDO DIANTE DESTE DRAGAO, pelo fator dele (`GameServer.FatorDoDragao`) e pelos pedidos
	/// que o set tem. Do fator das Black Star pra cima (5 nelas, 20 no Super) e a base do DM vezes o fator; abaixo dele (o set de jogador e
	/// o Porunga) sao os <see cref="ZeniDasEsferasComuns"/> divididos pelos pedidos -- a forca dividida do set nao entra de novo: os 3
	/// milhoes ja se dividem pelos pedidos. Uma conta so pro desejo (`GameServer.DesejoDeDinheiro`) e pras duas janelas
	/// (<see cref="DescricaoNoDragao"/>).
	/// </summary>
	public static double ZeniDoDesejoNoDragao(double fator, int pedidosDoSet) =>
		fator >= EsferasNegras.MultiplicadorDaBlackStar ? ZeniDoDesejo * fator
		: ZeniDasEsferasComuns / Math.Clamp(pedidosDoSet, 1, 3);

	/// <summary>
	/// `SDB_WISH_ZENNI 5000000` (`ProceduralSpace.dm:43`) -- a riqueza do **Super** Shenron.
	///
	/// ============================ E ELA ERA DEZ VEZES MENOR QUE A DO SHENRON COMUM ============================
	/// Cinco milhoes contra os cinquenta de <see cref="ZeniDoDesejo"/> -- o desequilibrio do original, portado 1:1 ate o dono escolher.
	/// (2026-10-21) O DONO ESCOLHEU: *"super shenlong seria 4 vezes o poder da black star em tudo"* -- 4 x os 250 milhoes das Black Star
	/// (5 x os 50 do Shenron) = UM BILHAO.
	/// ====================================================================================================
	/// </summary>
	public const double ZeniDoSuperDesejo = MultiplicadorDoSuper * ZeniDoDesejo;

	/// <summary>(2026-10-21) O Super Shenlong vale 4 x as Black Star em tudo -- menos no potencial e nos marcos (dono).</summary>
	public const double MultiplicadorDoSuperSobreABlackStar = 4;

	/// <summary>O fator dos numeros do Super Shenlong sobre os do Shenron: 4 x os 5 das Black Star = 20.</summary>
	public const double MultiplicadorDoSuper = MultiplicadorDoSuperSobreABlackStar * EsferasNegras.MultiplicadorDaBlackStar;

	/// <summary>(2026-10-21) Os marcos do Super: 15 e nao os 40 do fator (dono: *"ele daria 15 marcos pra n ficar muito broken"*).</summary>
	public const int MarcosDoSuper = 15;

	/// <summary>
	/// O ID DO SET "VIRTUAL" DO SUPER SHENLONG: os desejos da lista do Shenron, pedidos ao Super, passam pelos efeitos de sempre com este
	/// set (o fator 20 sai daqui). Fora da faixa dos sets de jogador (1..999, `Esferas.SetDeJogador`) e da das Black Star (1000).
	/// </summary>
	public const int IdDoSetDoSuper = 2000;

	/// <summary>
	/// (2026-10-29) QUANTAS VEZES O BANCO DO POTENCIAL O DESEJO DE PODER SOLTA, pelo fator deste dragao (<c>FatorDoDragao</c> do servidor): o
	/// dono, o pedido 156 -- *"pedir poder deveria mesclar com o pedido de pedir pra liberar o potencial [...] e nao so poder bruto, de
	/// nenhuma esfera, esfera do dragao normal daria 1,5x a pool do potencial, black star 2x e super esfera 3x sendo a melhor"*. O Super (o
	/// fator dele) solta 3x, as Black Star 2x, e o resto -- o Shenlong, o Porunga e os sets de jogador, de forca inteira ou dividida -- 1,5x.
	/// Era o `BP += capcheck(relBPmax/4)` do DM vezes o fator: um jogador foi de 300 milhoes a 3 bilhoes num pedido das Black Star.
	/// </summary>
	public static double LiberacaoDoPoder(double fator) =>
		fator >= MultiplicadorDoSuper ? Stats.GainKnobs.LiberaOSuper
		: fator >= EsferasNegras.MultiplicadorDaBlackStar ? Stats.GainKnobs.LiberaABlackStar
		: Stats.GainKnobs.LiberaODesejo;

	/// <summary>`originator.genome.add_to_stat("Tech Modifier",2)` (`WishTable.dm:374`).</summary>
	public const double PontosDeInteligencia = 2;

	/// <summary>`wishedpoints/totalskillpoints/skillpoints/availablepoints += 2` (`WishTable.dm:367-370`).</summary>
	public const int MarcosDoDesejo = 2;

	/// <summary>`revivespecific.Age = 25` (`WishTable.dm:284`) -- e o auge, e o auge e o melhor.</summary>
	public const int IdadeDaJuventude = 25;

	/// <summary>
	/// `Age = 10` do alerta "Make extremely young?" (`WishTable.dm:287`).
	///
	/// ============================ E ELE SO VALE PRA SI MESMO. MEDIDO, NAO ACHADO ============================
	/// Neste port a idade entra na conta de poder: `Envelhecimento.DivisorDeIdade` devolve **1,00 aos
	/// 25 anos e 0,91 aos 10**. Ou seja, "extremamente jovem" e um **debuff de 9%** disfarcado de
	/// presente -- e o DM deixa qualquer um aplica-lo em qualquer jogador do mundo, sem consentimento.
	///
	/// O proprio port ja tomou posicao sobre isso uma vez: o `Restore_Youth` do cargo (lote G8) EXIGE
	/// consentimento, com o comentario *"um Grand Kai poderia rejuvenescer um desafeto pra derrubar o
	/// poder dele"*. Ligar a regra la e esquece-la aqui e literalmente a armadilha que este repo mais
	/// paga. A correcao e de uma linha e nao pede maquina de consentimento nenhuma: **em outro, so 25**
	/// (o otimo). Quem quiser ser crianca escolhe isso pra si.
	/// ====================================================================================================
	/// </summary>
	public const int IdadeDaJuventudeExtrema = 10;

	/// <summary>`best * SW_STRONGEST_MULT`, define 2 (`WishTable.dm:18`).</summary>
	public const double MultiplicadorDoSupremo = 2;

	/// <summary>`Year + SW_STRONGEST_YEARS`, define 1 (`WishTable.dm:19`) -- em `Year` do DM.</summary>
	public const double AnosDoSupremo = 1;

	/// <summary>`SW_WISH_PRICE 2000000` (`WishTable.dm:20`) -- o que o criador paga pra gravar o supremo.</summary>
	public const double PrecoDoSupremo = 2_000_000;

	/// <summary>`usr.genome.race_percent("Saiyan") >= 25` (`WishTable.dm:141`).</summary>
	public const double SangueSaiyajinMinimo = 25;

	/// <summary>`A.IntPower = 100 * originator.techskill**2` (`WishTable.dm:380`).</summary>
	public static double XpDoDesejoDeTecnologia(double techskill) => 100 * techskill * techskill;

	// =====================================================================
	// A TABELA
	// =====================================================================
	/// <summary>
	/// **A LISTA COMPLETA**, na ordem em que o `GenerateWishList` a monta (`WishTable.dm:122-149`).
	///
	/// (E MAIS UMA QUE NAO E DO DM: o "Liberar o meu potencial", regra do dono de 2026-10-13 e de 2026-10-15 -- o desejo
	/// que desperta o potencial de qualquer raca e da o Mistico e o Orange ao Namekuseijin. Ela diz isso na propria
	/// linha, no lugar da referencia ao `WishTable.dm`.)
	///
	/// Vinte entradas -- as dezenove do menu mais o "Cancel", que nao e desejo e nao consome nada. A
	/// vigesima-primeira do arquivo do DM ("Gender Change", :383-408) **nao esta aqui** e a ausencia e
	/// fiel: o codigo dela existe completo no original e a string **nunca e inserida no WishList**. Ela
	/// e codigo morto la, e um desejo que o proprio jogo antigo nunca ofereceu nao e divida deste port.
	///
	/// (2026-12-07, o pedido 307) O "Saiyan Body" (:149 e :181-197) TAMBEM NAO ESTA, e por DECISAO DO DONO: o corpo de Saiyajin e so do
	/// Super Shenron (`sdb_corpo_saiyajin`, em <see cref="DoSuper"/>). Ver a nota no fim da tabela.
	/// </summary>
	public static readonly DesejoDef[] Todos =
	[
		// -------------------------------------------------- sempre
		new() { Id = "nada", Dm = "Nothing (Waste Wish)", Linha = "WishTable.dm:152-155",
				Nome = "Nada (desperdiçar o pedido)",
				Desc = "Você não pede nada -- e as esferas ficam 10% mais fortes.",
				Patamar = 0 },

		new() { Id = "calcinha", Dm = "Panties", Linha = "WishTable.dm:343-359",
				Nome = "Calcinha", Alvo = AlvoDoDesejo.Vivo,
				Desc = "O desejo mais antigo do jogo. Cria a calcinha de alguém, pra vestir na cabeça.",
				Patamar = 0, Portado = false,
				// A ARTE E A MECANICA, e nao ilustracao: o item existe pra ser VESTIDO
				// (`updateOverlay(/obj/overlay/clothes/panties, 'Clothes_pantsuhat.dmi')`, :518). Nem
				// `Icons/Misc/Panties.png` nem o `.dmi` do chapeu estao no port, e sem o overlay ele
				// seria um item de mochila sem uso nenhum -- que e pior que a recusa honesta.
				Falta = "a arte (Icons/Misc/Panties.png + Clothes_pantsuhat.dmi) não foi importada, e "
					  + "o item existe pra ser VESTIDO na cabeça -- sem o overlay ele não faz nada" },

		new() { Id = "cancelar", Dm = "Cancel", Linha = "WishTable.dm:156-158",
				Nome = "Cancelar",
				Desc = "Sai sem pedir. NÃO gasta o pedido.",
				Patamar = 0 },

		// -------------------------------------------------- TrueWishPower >= 2
		// (2026-12-09, o pedido 359) o texto fixo e o de um pedido (3.000.000); a janela de cada dragao diz o numero dele (`DescricaoNoDragao`)
		new() { Id = "dinheiro", Dm = "Cash", Linha = "WishTable.dm:306-309",
				Nome = "Riqueza", Patamar = 2,
				Desc = "3.000.000 de zeni no bolso." },

		new() { Id = "marcos", Dm = "Milestones", Linha = "WishTable.dm:360-371",
				Nome = "Marcos", Patamar = 2,
				Desc = "2 Marcos. UMA VEZ por personagem, pra sempre." },

		// (2026-12-09, o pedido 357) RESETAR AS SKILLS -- sem par no DM. O dono: *"faca com q n de pra rembolsar milestone das skills somente
		// se usar as esferas pra resetar as skills"*: o `skill_esquecer` nao devolve mais marco, e este desejo e a unica porta por onde os
		// Marcos gastos voltam. NESTA TABELA de proposito, no patamar dos Marcos: todo dragao o oferece (o Shenron, o Porunga, os sets de
		// jogador, as Black Star e o Super Shenlong, que copia a lista). O efeito e `GameServer.DesejoDeResetarAsSkills`, so pra quem pede.
		new() { Id = IdDeResetarAsSkills, Dm = "(regra do dono, 2026-12-09)", Linha = "sem par no DM -- o pedido 357",
				Nome = "Resetar as skills", Patamar = 2,
				Desc = "Você esquece todas as skills que comprou com Marcos e recebe todos esses Marcos de volta, pra comprar de novo. "
					 + "As ensinadas, as herdadas, as dadas e as do cargo ficam." },

		new() { Id = "tecnologia", Dm = "Technology", Linha = "WishTable.dm:376-382",
				Nome = "Tecnologia", Patamar = 2,
				Desc = "Um tratado que vale 100 x (sua tecnologia)² de estudo." },

		// (2026-10-31, o pedido 196) A CHAVE DA SALA DO TEMPO -- sem par no DM. O dono: *"permita q esferas tb tenham desejo de dar essa
		// chave"*. NESTA TABELA de proposito: o Shenron, o Porunga, os sets de jogador, as Black Star e o Super Shenlong (que copia a lista) a
		// oferecem. Uma chave em qualquer dragao: e um item, e nao um numero que o fator multiplique.
		new() { Id = IdDaChaveDaSala, Dm = "(regra do dono, 2026-10-31)", Linha = "sem par no DM -- o pedido 196",
				Nome = "Chave da Sala do Tempo", Patamar = 2,
				Desc = "Uma chave que abre a porta da Sala do Tempo sem a autorização do Guardião -- uma entrada, e ela quebra. A porta continua com as regras dela (os 2 primeiros dias do mundo ou os 20 milhões de BP), a lotação e a recarga." },

		// -------------------------------------------------- TrueWishPower >= 3
		new() { Id = "reviver", Dm = "Revive", Linha = "WishTable.dm:214-237",
				Nome = "Ressuscitar alguém", Patamar = 3, Alvo = AlvoDoDesejo.Morto,
				Desc = "Traz um morto de volta e o puxa pra perto de você. Quem morreu de VELHICE não volta." },

		new() { Id = "juventude", Dm = "Youth", Linha = "WishTable.dm:296-305",
				Nome = "Juventude", Patamar = 3,
				// O "argumento 'extremo'" saiu do texto do jogador junto com a caixa de digitar: os 10 anos sao
				// uma das respostas da segunda etapa da janela (`GameServer.MenuDoDragao.cs`).
				Desc = "O corpo volta aos 25 anos, o auge. Só pra si mesmo dá pra escolher 10 -- e 10 custa 9% do poder." },

		// ============================ (2026-10-29) O PODER VIROU A LIBERACAO DO POTENCIAL -- o pedido 156 ============================
		// O "Power" do DM (`BP += capcheck(relBPmax/4)`, vezes o fator do dragao) saiu: o dono, *"o pedido de ganho de poder ta muito apelao
		// da blackstar, um jogador foi de 300m pra 3B com 1 pedido, pedir poder deveria mesclar com o pedido de pedir pra liberar o
		// potencial"*. O "Liberar o meu potencial" (a regra do dono de 2026-10-13 e 2026-10-15, sem par no `WishTable.dm`) entrou nele e saiu
		// da tabela: o banco do potencial se solta pelo fator do dragao (`LiberacaoDoPoder`), e o Namekuseijin ganha ainda o Potential
		// Unleashed e o Orange -- o Orange GUARDADO enquanto o poder dele nao alcanca o do ki divino (o pedido 157). Quem decide o que cada um
		// recebe e o servidor: `GameServer.Desejos.DesejoDePotencial` e `PorQueNaoLiberaOPotencial`. O bloqueio do criador do DM continua.
		// ================================================================================================================
		new() { Id = "poder", Dm = "Power", Linha = "WishTable.dm:205-213 (o efeito e a regra do dono de 2026-10-29)",
				Nome = "Poder", Patamar = 3,
				Desc = "O dragão solta 1,5x o potencial que você guardou treinando e lutando -- poder bruto, nenhum. Um Namekuseijin ganha também o Potential Unleashed e o Orange. O CRIADOR do set não pode pedir." },

		new() { Id = "inteligencia", Dm = "Intelligence", Linha = "WishTable.dm:372-375",
				Nome = "Inteligência", Patamar = 3,
				Desc = "+2 no seu multiplicador de aprendizado de tecnologia." },

		// -------------------------------------------------- TrueWishPower >= 4
		new() { Id = "juventude_alheia", Dm = "Make Somebody Else Young", Linha = "WishTable.dm:275-295",
				Nome = "Rejuvenescer outro", Patamar = 4, Alvo = AlvoDoDesejo.Vivo,
				// (por que nunca menos: ver `IdadeDaJuventudeExtrema`)
				Desc = "Devolve OUTRA pessoa aos 25 anos -- o auge, nunca menos." },

		new() { Id = "alma", Dm = "Give Soul", Linha = "WishTable.dm:456-472",
				Nome = "Dar uma alma", Patamar = 4, Alvo = AlvoDoDesejo.Vivo, Portado = false,
				Desc = "Dá alma a quem não tem.",
				// `HasSoul` no DM e lido pelos RITUAIS DIMENSIONAIS (`Rituals_Dimensional.dm:302-318`) e
				// pela absorcao -- e o sistema de magia nao existe neste port (o censo o chama de
				// `SistMagia`). Escrever o campo sem os leitores seria o defeito que este repo ja pagou
				// oito vezes: dado extraido sem consumidor.
				Falta = "o port não tem alma: no DM o campo `HasSoul` só é lido pelos rituais dimensionais "
					  + "(sistema de magia), e o censo de skills marca a magia como não portada" },

		new() { Id = "magia", Dm = "Gain Magic", Linha = "WishTable.dm:137 e 473-482",
				Nome = "Ganhar magia", Patamar = 4, Portado = false,
				Desc = "Desperta a magia: palavra de poder e ritual.",
				// DEFEITO DO ORIGINAL, e vale registrar: o menu insere **"Gain Magic"** (:137) e o
				// `switch` do proc so tem **`if("Give Magic")`** (:473). Nomes diferentes -- a opcao
				// aparecia, caia no fim do switch, NAO FAZIA NADA e ainda **consumia o pedido**. Ou seja
				// este desejo nunca funcionou nem la.
				Falta = "no próprio DM ele é morto (o menu insere \"Gain Magic\" e o switch só conhece "
					  + "\"Give Magic\" -- consumia o pedido sem efeito), e o port não tem sistema de magia" },

		// -------------------------------------------------- TrueWishPower >= 5
		new() { Id = "curar_planeta", Dm = "Heal Planet", Linha = "WishTable.dm:327-342",
				Nome = "Curar um planeta", Patamar = 5, Alvo = AlvoDoDesejo.Planeta,
				Desc = "Um mundo destruído volta a existir." },

		// -------------------------------------------------- TrueWishPower >= 6
		// (2026-12-09, o pedido 357) O "SUPER SAIYAN" (`WishTable.dm:409-455`) SAIU DESTA TABELA -- o dono: *"tira os pedidos da esferas de
		// poder liberar super saiyajins"*. Nenhum dragao libera o SSJ nem o SSJ2: nem o Shenron, nem o Porunga, nem um set de jogador, nem as
		// Black Star, nem o Super Shenlong (que copia esta lista). O set gravado antes com ele desligado o perde calado
		// (`ConfigDaEstatua.Aposentados`). O portao `PedeSangueSaiyajin` fica na definicao, sem desejo nenhum que o use.

		// -------------------------------------------------- TrueWishPower >= 7 E Wishs <= 2
		new() { Id = "reviver_todos", Dm = "Revive-All", Linha = "WishTable.dm:238-251",
				Nome = "Ressuscitar TODOS", Patamar = 7, SoAteDoisPedidos = true,
				Desc = "Todos os mortos voltam. Quem morreu de velhice fica de fora até deste." },

		new() { Id = "matar", Dm = "Kill Somebody", Linha = "WishTable.dm:310-326",
				Nome = "Matar alguém", Patamar = 7, SoAteDoisPedidos = true, Alvo = AlvoDoDesejo.Vivo,
				Desc = "Mata quem for MAIS FRACO que o poder do set. Contra quem for mais forte, falha." },

		// -------------------------------------------------- TrueWishPower >= 10
		new() { Id = "imortalidade", Dm = "Immortality", Linha = "WishTable.dm:252-274",
				Nome = "Imortalidade", Patamar = 10, Portado = false,
				Desc = "Imortalidade -- e no original é um interruptor, que também a TIRA.",
				// Nao ha `immortal` neste port: nem campo, nem leitor. Inventa-lo pediria que a morte, o
				// envelhecimento e o sol o consultassem -- tres funis, tres regras, e um deles esquecido
				// e um imortal que morre queimado. Isso e um sistema, e nao um desejo.
				Falta = "o port não tem flag de imortalidade: ela teria que ser lida pela morte, pelo "
					  + "envelhecimento e pelo sol -- três funis, e esquecer um é um imortal que morre" },

		// -------------------------------------------------- condicionais, fora da escada
		new() { Id = "supremo", Dm = "Strongest in the Universe", Linha = "WishTable.dm:198-204 e 102-113",
				Nome = "O Mais Forte do Universo", PedeSupremo = true,
				Desc = "O DOBRO do maior poder do jogo -- e UM ANO de vida. Dessa morte não há volta." },

		// (2026-12-07, o pedido 307) O "SAIYAN BODY" SAIU DESTA TABELA -- o dono: *"Pedido do corpo de saiyajin deveria ser exclusivo das
		// super esferas , outros sets nem deveriam ter esse pedido, nem os sets feitos por jogadores poderiam ter essa opcao"*. No DM ele esta
		// em toda lista de desejos (`WishTable.dm:149`); aqui o port DIVERGE de proposito: nenhum Shenron, Porunga, Black Star ou set de
		// jogador o lista, nem pro Kaioshin. O corpo so se pede ao Super Shenron (`sdb_corpo_saiyajin`, em `DoSuper`).
	];

	// ============================ NAO HA UM `Get(id)` AQUI, E A FALTA E DE PROPOSITO ============================
	// A tentacao obvia era um `Get` de tabela inteira, como o `Tecnicas.Get`. **Ele seria uma porta
	// lateral perigosa**: quem responde "este jogador pode pedir isto?" e o <see cref="Menu"/>, que
	// aplica os gates (patamar, `Wishs<=2`, supremo comprado, sangue Saiyajin -- o do Kaioshin saiu daqui com o corpo de Saiyajin em
	// 2026-12-07, o pedido 307). Um
	// `Get` cru devolveria o "Imortalidade" de um set de patamar 2 -- e o proximo a chamar seria quem
	// esquecesse de conferir o menu depois.
	//
	// O servidor procura DENTRO do menu daquele jogador, e por isso nao ha como pedir o que nao esta
	// na lista. A primeira versao tinha o `Get` e ele nasceu orfao; apagar foi mais barato que guardar.
	// ========================================================================================================

	public static int Portados => Todos.Count(d => d.Portado && d.Id != "cancelar");
	public static int NaoPortados => Todos.Count(d => !d.Portado);

	// =====================================================================
	// O MENU
	// =====================================================================
	/// <summary>
	/// **A LISTA QUE ESTE JOGADOR VE DIANTE DESTE SET** -- o `GenerateWishList` (`WishTable.dm:115-149`).
	///
	/// Funcao PURA: ela nao le mundo nenhum, so os fatos que decidem cada gate (2026-12-07, o pedido 307: o do Kaioshin saiu). Por isso a
	/// bancada consegue afirmar "o Porunga de tres pedidos NAO oferece Revive-All" sem subir servidor,
	/// e o servidor nao tem uma segunda copia da escada dentro de um `if`.
	/// </summary>
	/// <param name="poder">O `WishPower` do set.</param>
	/// <param name="pedidos">O `Wishs` do set -- 1 a 3.</param>
	/// <param name="temSupremo">O criador comprou o "Strongest in the Universe"?</param>
	/// <param name="sangueSaiyajin">`genome.race_percent("Saiyan")`, 0 a 100.</param>
	public static IEnumerable<DesejoDef> Menu(
		double poder, int pedidos, bool temSupremo, double sangueSaiyajin)
	{
		double t = PoderVerdadeiro(poder, pedidos);

		foreach (DesejoDef d in Todos)
		{
			if (d.Patamar > t) continue;

			// O GATE QUE SEPARA SHENRON DE PORUNGA, e o unico que morde de verdade neste sistema.
			if (d.SoAteDoisPedidos && pedidos > 2) continue;

			if (d.PedeSupremo && !temSupremo) continue;
			if (d.PedeSangueSaiyajin && sangueSaiyajin < SangueSaiyajinMinimo) continue;

			yield return d;
		}
	}

	// =====================================================================
	// O MENU DO SUPER SHENRON -- `ProceduralSpace.dm:1597-1599`
	// =====================================================================
	/// <summary>
	/// **OS DESEJOS DO SUPER SHENRON.** Sao UM por invocacao, e a lista e outra: quatro entradas, tres
	/// delas sempre.
	///
	/// ============================ ELES NAO SAO UM RECORTE DA TABELA DO SHENRON ============================
	/// O Super Shenron **nao tem** Imortalidade, Super Saiyajin, Marcos, Inteligencia, Tecnologia,
	/// Juventude, Curar Planeta, Matar, Ressuscitar Todos, Alma, Magia nem Calcinha -- e nao tem escada
	/// de `TrueWishPower` nenhuma. O portao dele nao e PODER, e a LINGUA.
	/// ================================================================================================
	/// </summary>
	public static readonly DesejoDef[] DoSuper =
	[
		new() { Id = "sdb_riqueza", Dm = "Riqueza colossal", Linha = "ProceduralSpace.dm:1638-1641",
				Nome = "Riqueza colossal (1.000.000.000 zeni)",
				Desc = "Um bilhão de zeni -- quatro vezes a riqueza das Esferas de Estrela Negra. Pro BENEFICIÁRIO, se houver um." },

		new() { Id = "sdb_reviver", Dm = "Reviver um guerreiro caido", Linha = "ProceduralSpace.dm:1606-1618",
				Nome = "Reviver um guerreiro caído", Alvo = AlvoDoDesejo.Morto,
				Desc = "Traz um morto de volta. Nem o Super Shenlong reverte a morte de velhice." },

		// (2026-10-29, o pedido 169) O dono: *"Super esfera no lugar do pedido de restaurar um planeta, teria restaurar TODOS os planetas"*. Sem
		// par no DM: o "Curar um planeta" do Shenron sai do menu do Super (`DoShenronQueOSuperNaoRepete`), e este entra no lugar.
		new() { Id = IdDeRestaurarTodos, Dm = "(regra do dono, 2026-10-29)", Linha = "sem par no DM -- o pedido 169",
				Nome = "Restaurar TODOS os planetas",
				Desc = "Todo mundo destruído volta a existir, de uma vez." },

		// (2026-10-31, o pedido 197) O dono: *"a super db vai ter um pedido pra ela revelar onde da qualquer sala do tempo procedural , assim
		// podendo perguntar qual planeta tem a sala de 5 anos ou de 3 meses etc, o jogador escolhe"*. A escolha e a segunda etapa da janela
		// (`GameServer.MenuDoDragao.cs`); o efeito, `GameServer.ChaveDaSala.cs`.
		new() { Id = IdDaSalaRevelada, Dm = "(regra do dono, 2026-10-31)", Linha = "sem par no DM -- o pedido 197",
				Nome = "Revelar uma Sala do Tempo",
				Desc = "Você escolhe a sala -- de 3 meses a 5 anos lá dentro por dia daqui -- e o dragão revela o planeta mais perto de você que a esconde." },

		new() { Id = "sdb_supremo", Dm = "Strongest in the Universe", Linha = "ProceduralSpace.dm:1631-1637",
				Nome = "O Mais Forte do Universo (a VIDA por poder)",
				Desc = "O DOBRO do maior poder do jogo, e UM ANO de vida. Quem PAGA precisa aceitar em pessoa." },

		new() { Id = "sdb_corpo_saiyajin", Dm = "Corpo de um Saiyajin (Zero Mortals)",
				Linha = "ProceduralSpace.dm:1619-1630",
				Nome = "Corpo de um Saiyajin (Zero Mortals)",
				PedeKaioshin = true, Alvo = AlvoDoDesejo.Saiyajin,
				Desc = "O desejo do Zamasu. PRIVILÉGIO PRÓPRIO: some do menu enquanto houver procuração." },
	];

	/// <summary>
	/// O MENU DO SUPER SHENRON -- `ProceduralSpace.dm:1597-1598`.
	///
	/// O "Corpo de um Saiyajin" some quando ha PROCURACAO, e o motivo esta escrito no proprio DM
	/// (`if(kai_body_wish_ok(U) && !sdb_benef_sig)`, :1598): *"privilegio proprio do Kaioshin (nao vai
	/// pra beneficiario)"*. E uma das cinco travas que impedem o procurador de virar o desejo pra si --
	/// sem ela, um Kaioshin aceitaria a guarda de qualquer um e trocaria de corpo com o desejo alheio.
	/// </summary>
	public static IEnumerable<DesejoDef> MenuDoSuper(bool ehKaioshin, bool haProcuracao, double sangueSaiyajin = 0)
	{
		// a riqueza dele primeiro, como era
		yield return DoSuper[0];

		// (2026-10-21) A LISTA INTEIRA DAS BLACK STAR, a 4x (dono: *"super shenlong seria 4 vezes o poder da black star em tudo"*): os
		// desejos do Shenron que o Super nao tinha, sem escada de poder. Os que ele ja tem na versao dele ficam so na versao dele.
		if (!SuperSoComOsDeleDeTeste)
			foreach (DesejoDef d in Todos)
			{
				if (DoShenronQueOSuperNaoRepete.Contains(d.Id)) continue;
				if (d.PedeSangueSaiyajin && sangueSaiyajin < SangueSaiyajinMinimo) continue;
				yield return d;
			}

		foreach (DesejoDef d in DoSuper.Skip(1))
		{
			if (d.PedeKaioshin && (!ehKaioshin || haProcuracao)) continue;
			yield return d;
		}
	}

	/// <summary>
	/// (2026-10-21) Os ids da lista do Shenron que o Super NAO repete: o "nada" (engordaria um set que ele nao tem), o "cancelar" (e o gesto
	/// de dispensar), e os que ele ja tem na versao dele -- riqueza, reviver, aumentar o potencial e o supremo. (2026-12-07, o pedido 307)
	/// O corpo Saiyajin nao esta mais na lista do Shenron: so a versao do Super existe.
	/// </summary>
	public static readonly HashSet<string> DoShenronQueOSuperNaoRepete =
		["nada", "cancelar", "dinheiro", "reviver", "aumentar_potencial", "supremo",
		 // (2026-10-29, o pedido 169) e o "Curar um planeta": no lugar dele, o Super restaura TODOS (`IdDeRestaurarTodos`)
		 "curar_planeta"];

	/// <summary>(2026-10-29, o pedido 169) O desejo do Super que restaura todos os planetas destruidos de uma vez.</summary>
	public const string IdDeRestaurarTodos = "sdb_restaurar_todos";

	/// <summary>(2026-10-21) DEFEITO INJETADO (bancada `--desejoteste`): o Super so com os cinco dele, o jogo de antes.</summary>
	public static bool SuperSoComOsDeleDeTeste;

	// =====================================================================
	// (2026-10-23) OS PEDIDOS SO DAS BLACK STAR -- regra do dono, sem par no `WishTable.dm`
	// =====================================================================
	/// <summary>O id do desejo da Danca da Fusao. Constante porque o efeito (`GameServer.Conceder`) e a janela perguntam por ele.</summary>
	public const string IdDaDancaDaFusao = "danca_da_fusao";

	/// <summary>
	/// O QUE SO AS BLACK STAR OFERECEM (dono, 2026-10-23: *"faca ter a opcao de aprender a danca da fusao como um pedido da black star
	/// dragon ball"*). FORA de <see cref="Todos"/> de proposito: o Shenron, o Porunga, o menu da estatua (`ConfigDaEstatua.Ajustaveis`) e
	/// o Super Shenlong (que copia a lista INTEIRA, <see cref="MenuDoSuper"/>) leem aquela tabela, e o pedido e so das Black Star -- a
	/// regra literal. O servidor poe estas linhas no fim da lista delas (`GameServer.MenuDaqui`). Sem patamar: o set delas abre tudo.
	/// </summary>
	public static readonly DesejoDef[] DaBlackStar =
	[
		new() { Id = IdDaDancaDaFusao, Dm = "(nao existe no DM)", Linha = "regra do dono, 2026-10-23 -- sem par no WishTable.dm",
				Nome = "Aprender a Dança da Fusão",
				Desc = "O dragão ensina a Dança da Fusão. Qualquer raça pode participar se os dois souberem a dança e tiverem poderes parecidos." },

		// (2026-10-31, o pedido 197) O dono: *"Faça com q black star db tenha um pedido pra falar qual planeta mais proximo(sem ser a terra) q
		// tem uma sala do tempo procedural"*. Toda sala procedural e de mundo sorteado: a Terra nunca entra (a dela e a do Guardiao).
		new() { Id = IdDaSalaMaisProxima, Dm = "(nao existe no DM)", Linha = "regra do dono, 2026-10-31 -- sem par no WishTable.dm (o pedido 197)",
				Nome = "A Sala do Tempo mais próxima",
				Desc = "O dragão diz qual é o planeta mais perto de você (fora a Terra) que esconde uma Sala do Tempo -- e quanto tempo passa lá dentro." },
	];

	/// <summary>(2026-10-31, o pedido 196) O id do desejo da Chave da Sala do Tempo -- o efeito (`GameServer.Conceder`) pergunta por ele.</summary>
	public const string IdDaChaveDaSala = "chave_da_sala";

	/// <summary>(2026-10-31, o pedido 197) O desejo das Black Star que diz a sala procedural mais proxima.</summary>
	public const string IdDaSalaMaisProxima = "sala_mais_proxima";

	/// <summary>(2026-10-31, o pedido 197) O desejo do Super Shenlong que revela a sala da dilatacao escolhida.</summary>
	public const string IdDaSalaRevelada = "sdb_sala_do_tempo";

	/// <summary>
	/// (2026-12-09, o pedido 357) O desejo que esquece as skills compradas com Marcos e devolve todos eles -- o efeito
	/// (`GameServer.Conceder`) e a janela (`GameServer.MenuDoDragao.cs`) perguntam por ele.
	/// </summary>
	public const string IdDeResetarAsSkills = "resetar_skills";

	/// <summary>(2026-10-21) DEFEITO INJETADO (bancada `--desejoteste`): a janela com o texto fixo de cada desejo, os numeros do Shenron.</summary>
	public static bool DescricaoFixaDeTeste;

	/// <summary>
	/// (2026-10-21) O TEXTO DE UM DESEJO DIANTE DESTE DRAGAO: os numeros saem com o fator dele (1 no Shenron, 5 nas Black Star, 20 no Super)
	/// -- antes a janela das Black Star dizia "50.000.000 de zeni" e dava 250 milhoes. Os outros desejos ficam com o texto de sempre.
	/// </summary>
	/// <param name="marcos">Os marcos deste dragao (o Super tem os 15 dele, e nao o fator).</param>
	/// <param name="temCriador">O set tem quem o criou (o Super e as Black Star nao): o "o CRIADOR nao pode pedir" so vale com ele.</param>
	/// <param name="pedidosDoSet">(2026-12-09, o pedido 359) Os pedidos que o set TEM (o `Desejos` dele, e nao os que sobram): a riqueza das
	/// esferas comuns se divide por eles (<see cref="ZeniDoDesejoNoDragao"/>). Sem valor padrao de proposito: quem chama diz o set.</param>
	public static string DescricaoNoDragao(DesejoDef d, double fator, int marcos, bool temCriador, int pedidosDoSet)
	{
		if (DescricaoFixaDeTeste) return d.Desc;
		var br = System.Globalization.CultureInfo.GetCultureInfo("pt-BR");
		string Num(double x) => x.ToString("N0", br);
		string Vezes(double x) => x.ToString("0.##", br);
		// (2026-10-22) A FORCA DIVIDIDA do set de jogador (`ConfigDaEstatua.ForcaDeCadaPedido`): o fator abaixo de 1 e a fatia de cada pedido
		bool dividida = fator < 1;
		return d.Id switch
		{
			"nada" => $"Você não pede nada -- e as esferas ficam {Vezes((GordoDoDesejoVazio - 1) * 100 * fator)}% mais fortes.",
			// (2026-12-09, o pedido 359) a riqueza pela mesma conta do desejo: nas esferas comuns, 3.000.000 divididos pelos pedidos do set
			"dinheiro" => $"{Num(ZeniDoDesejoNoDragao(fator, pedidosDoSet))} de zeni no bolso.",
			// (2026-10-22, r2) "1 Marco", e nao "1 Marcos": a forca dividida da 1 Marco no set de 2 ou 3 pedidos
			"marcos" => $"{marcos} {(marcos == 1 ? "Marco" : "Marcos")}. UMA VEZ por personagem, pra sempre.",
			"tecnologia" => $"Um tratado que vale {Num(100 * fator)} x (sua tecnologia)² de estudo.",
			// (2026-10-29) o banco do potencial pelo fator do dragao, e nunca dividido: um segundo pedido acharia o banco vazio
			"poder" => $"O dragão solta {Vezes(LiberacaoDoPoder(fator))}x o potencial que você guardou treinando e lutando -- poder bruto, nenhum. "
					   + "Um Namekuseijin ganha também o Potential Unleashed e o Orange (o Orange desperta quando o poder dele alcançar o do ki divino)."
					   + (temCriador ? " O CRIADOR do set não pode pedir." : ""),
			"inteligencia" => $"+{Vezes(PontosDeInteligencia * fator)} no seu multiplicador de aprendizado de tecnologia.",
			"matar" when dividida => $"Mata quem for MAIS FRACO que {Vezes(fator * 100)}% do poder do set (a força de um pedido). Contra quem for mais forte, falha.",
			"aumentar_potencial" when dividida => d.Desc + $" Com a força dividida, cada pedido usa {Vezes(fator * 100)}% da força do set.",
			_ => d.Desc,
		};
	}

	/// <summary>
	/// (2026-10-22) OS MARCOS DE UM DRAGAO DE FATOR <paramref name="fator"/>: os 2 do DM vezes o fator, arredondados -- 10 nas Black Star, e
	/// NUNCA MENOS DE 1: o set de jogador de 2 ou 3 pedidos (a forca dividida) da 1, e nao zero. ESCOLHA minha: zero marcos seria um desejo
	/// que gasta o pedido e nao da nada. O Super tem os 15 dele, fora desta conta.
	/// </summary>
	public static int MarcosDoFator(double fator) => Math.Max(1, (int)Math.Round(MarcosDoDesejo * fator));
}
