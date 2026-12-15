using Godot;
using Jandirus.Core.Forms;
using Jandirus.Net;
using LiteNetLib;
using LiteNetLib.Utils;

namespace Jandirus.Server;

/// <summary>
/// O OOZARU, LADO DO SERVIDOR -- porte de `Code/Modules/Skills/Buffs/racial/Oozaru.dm`.
///
/// As regras puras moram no <see cref="Oozaru"/> (Core). Aqui mora o que e ESTADO e DECISAO: quando
/// a forma comeca, quanto falta pra ela cair, quem esta no controle e o que acontece ao sair.
///
/// ============================ ESTA E A DIVIDA DO SISTEMA DE LUAS ============================
/// O ceu com fases (`GameServer.Ceu.cs`) foi construido em outra sessao EXATAMENTE pra isto, e o
/// comentario de `LuaCheiaNasceu` ja dizia: "quando o Oozaru for portado, ele entra NESTA funcao e
/// em mais lugar nenhum". A lua artificial e as ondas de Blutz, quando vierem, chamam
/// <see cref="Apeshit"/> tambem -- tres gatilhos, uma regra.
/// ==========================================================================================
/// </summary>
public partial class GameServer
{
	/// <summary>
	/// A LUA CHEIA PEGOU ESTE CORPO. E o `Apeshit()` do DM, e o unico caminho de entrada.
	/// </summary>
	/// <summary>
	/// ============================ OLHAR PRA LUA E UMA ESCOLHA ============================
	/// O botao vermelho embaixo da lua pede; QUEM DECIDE E AQUI. O cliente calcula a fase por
	/// funcao pura do mesmo instante, mas quem digita o id no fio e ele -- nada impede mandar
	/// `oozaru_olhar` ao meio-dia, ou de dentro de uma caverna, ou sem rabo. As tres recusas estao
	/// aqui embaixo.
	///
	/// Toda recusa FALA o motivo. Recusa muda e o mesmo que travar: o jogador aperta, nada
	/// acontece, e ele nao tem como saber se e regra ou defeito.
	/// ================================================================================
	/// </summary>
	private void OlharParaALua(ServerPlayer pl)
	{
		if (pl.Oozaru != Jandirus.Core.Forms.FormaOozaru.Nao) { Avisar(pl, "você já é a fera."); return; }
		if (pl.Ficha.KO || CaidoPelaMorte(pl)) { Avisar(pl, "você não consegue nem levantar a cabeça."); return; }

		if (!TemRaboInteiro(pl))
		{
			// O RABO E A CONDICAO, no DM tambem (`Oozaru.dm:39`): sem ele a lua nao diz nada ao
			// corpo. Cortar o rabo e como se sai da forma -- e como se evita entrar nela.
			Avisar(pl, "sem rabo, a lua é só uma pedra bonita no céu.");
			return;
		}

		// SOB TETO NAO SE OLHA PRA LUA. E o `if(current_area.name!="Inside")` do DM
		// (`Weather.dm:201`), que la nem chega a rodar: dentro de casa o mob le lua 0
		// (`Weather.dm:76-80` zera o `mooncycle` da area interna). Vem ANTES da pergunta ao ceu pra
		// a recusa dizer o motivo certo -- a lua cheia ESTA la, e o teto que esta no caminho.
		// Ver `GameServer.Teto.cs`.
		if (SobTeto(pl))
		{
			Avisar(pl, "daqui de dentro não se vê o céu.");
			return;
		}

		Jandirus.Core.World.EstadoDoCeu ceu = CeuDe(pl);
		if (!ceu.Cheia || !ceu.LuaNoCeu)
		{
			Avisar(pl, "não há lua cheia no céu daqui.");
			return;
		}

		Apeshit(pl);
	}

	private void Apeshit(ServerPlayer pl)
	{
		// O `Osetting` do DM (um liga/desliga de "eu olho pra lua?") foi DELETADO junto com esta
		// guarda: com o botao, olhar deixou de ser uma preferencia guardada e virou um gesto. Quem
		// nao quer virar Oozaru simplesmente nao aperta.

		double genoma = pl.Ficha.Genoma?.RacePercent("Saiyan")
			?? (string.Equals(pl.Race, "Saiyan", StringComparison.OrdinalIgnoreCase) ? 100 : 0);

		RecusaOozaru r = Oozaru.PodeVirar(genoma, TemRaboInteiro(pl),
			pl.Ficha.KO || CaidoPelaMorte(pl), pl.Oozaru);
		if (r != RecusaOozaru.Pode) return;

		bool emSsj = !pl.Forma.NaBase;
		FormaOozaru vai = Oozaru.QualSai(emSsj, pl.Ficha.SaiyanLineage, pl.Forma.Maestria,
										 pl.Ficha.BP, pl.Forma.Limiares);

		// QUEM ESTA EM SSJ E NAO TEM O DOURADO NAO VIRA NADA, e isso e do original: o `Apeshit()`
		// manda pro `GoldenApeshit()`, que volta sem fazer nada se a linhagem nao bate. Nao e furo
		// -- e o que separa as duas linhagens Saiyajin.
		//
		// A RECUSA FALA O MOTIVO, e aqui isso passou a importar de verdade: com o gate novo, quem
		// ouvir a frase vaga vai ficar em SSJ olhando pra lua achando que o jogo travou, quando o
		// que falta e dominar o SSJ1. E a mesma economia de tempo da mensagem do SSJ4.
		if (vai == FormaOozaru.Nao)
		{
			RecusaOozaru porque = Oozaru.PodeDourado(pl.Ficha.SaiyanLineage, pl.Forma.Maestria,
													 pl.Ficha.BP, pl.Forma.Limiares);
			Avisar(pl, porque switch
			{
				RecusaOozaru.SemMaestriaSsj =>
					$"a lua ferve o seu sangue, e o Super Saiyajin ainda nao e SEU o bastante pra "
					// (2026-12-10, o pedido 375) o numero que o portao le (`Oozaru.MaestriaDoSsj`): no Lendario Primal, o do LSSJ1
					+ $"aguentar isso (maestria {Oozaru.MaestriaDoSsj(pl.Forma.Maestria, Catalogo.IdSsj1):0.#}% de 100%).",

				// A PORTA DE PODER DIZ QUANTO FALTA, e a porta e a DESTE personagem (o `ultrassjat`
				// sorteado no nascimento) -- nao a constante de fabrica. Sem dizer quanto falta, o
				// jogador que ja dominou o SSJ1 fica olhando pra lua achando que o gate da maestria
				// nao pegou. E a mesma economia de tempo do ramo de cima.
				//
				// EM NUMERO SO COM SCOUTER (a regra principal do BP; ver `PoderNaFrase`). Sem ele vai a FRACAO da
				// porta: ela e pessoal e secreta, entao a porcentagem nao deixa refazer o BP de ninguem.
				RecusaOozaru.SemPoder =>
					"a lua ferve o seu sangue, mas o seu corpo ainda nao aguenta o que ela pede ("
					+ (Jandirus.Core.Stats.PoderNaFrase.EmNumero(ScouterMostra(pl, pl, pl.Ficha.BP, PortaDoDourado(pl)))
						? $"BP base {pl.Ficha.BP:N0} de {PortaDoDourado(pl):N0}"
						: $"voce tem {Jandirus.Core.Stats.PoderNaFrase.FracaoDoLimiar(pl.Ficha.BP, PortaDoDourado(pl))}")
					+ ").",

				_ => "a lua puxa alguma coisa em voce, e nao encontra resposta.",
			});
			return;
		}

		VirarFera(pl, vai);
	}

	/// <summary>
	/// O BP BASE QUE O DOURADO PEDE **DESTE** PERSONAGEM. So a mensagem de recusa usa isto -- quem
	/// DECIDE e o `Oozaru.PodeDourado`, que faz a mesma conta por dentro.
	///
	/// Existe pra a frase nao mentir: o limiar e sorteado no nascimento (`ultrassjat`, ver
	/// `Catalogo.PortaOozaruDourado`), entao imprimir a constante de fabrica daria um numero que nao
	/// e o do jogador -- ele treinaria ate o valor errado e continuaria sendo recusado.
	/// </summary>
	private static double PortaDoDourado(ServerPlayer pl)
	{
		FormaDef? d = Catalogo.Def(Oozaru.IdDourado);
		if (d == null) return 0;
		return pl.Forma.Limiares?.Porta(d) is > 0 and var p ? p : d.PortaBp;
	}

	/// <summary>
	/// O FUNIL DA FERA: entra no Oozaru JA DECIDIDO, sem perguntar se pode.
	///
	/// ============================ POR QUE ISTO SE SEPAROU DO `Apeshit` ============================
	/// Porque agora ha DOIS jeitos de virar macaco e so um deles passa pelas portas: a lua (que
	/// confere rabo, genoma, fase e linhagem) e o `admin_forma` (que existe justamente pra testar as
	/// formas TRANCADAS -- ver `AdminForcarForma`). Copiar estas dez linhas pro caminho do admin
	/// faria o admin testar um macaco que o jogo nao produz: sem `Liberar` a fera nao abriria o SSJ4,
	/// sem `OozaruAte` ela nunca cairia, sem `AplicarOozaru` nao haveria pacote pra zona.
	///
	/// E o mesmo desenho do `AplicarForma`/`AnunciarForma` da escada, e pelo mesmo motivo escrito la:
	/// "ligar a regra num chamador e esquecer do outro" e o erro que mais se repetiu neste port.
	/// ==========================================================================================
	/// </summary>
	private void VirarFera(ServerPlayer pl, FormaOozaru vai)
	{
		// O DM DESFAZ O SSJ ANTES (`Revert()` nos tres caminhos). Faz sentido: os dois ocupam o
		// mesmo slot de forma la (`slot = sFORM`), e o multiplicador do Dourado ja e absoluto.
		if (!pl.Forma.NaBase) Reverter(pl, "a besta toma o lugar da sua forma.");

		pl.Oozaru = vai;

		// ============================ A FERA ENTRA PELAS DUAS PORTAS ============================
		// A forma do Oozaru e paralela e nao entra em `EstadoDeForma.Atual` -- mas ela precisa
		// ficar LIBERADA, porque a entrada do SSJ4 no catalogo pede
		// `PedeFormaDespertada = "oozaru_dourado"`. Sem esta linha o campo de dado existiria e
		// nunca casaria com nada: exatamente o defeito recorrente deste port, escrever a regra e
		// esquecer de liga-la. (Liberar NAO basta pro SSJ4 -- ele tambem pede o Dourado a 100% --,
		// mas e a primeira das duas fechaduras.)
		//
		// O `EstreiaVista.Add` DEVOLVE se e a estreia daquele macaco, e e ele quem responde o
		// `primeira` do pacote. As duas chamadas juntas sao exatamente o que o
		// `EstadoDeForma.Entrar` faz pras formas da escada; o que o Oozaru nao pode usar do
		// `Entrar` e o `Atual =`, porque o slot da escada nao e dele.
		pl.Forma.Liberar(Oozaru.Id(vai));
		bool primeira = pl.Forma.EstreiaVista.Add(Catalogo.Rede(Oozaru.Id(vai)));

		pl.OozaruAte = NowMs() + (long)(Oozaru.Duracao(vai) * 1000);
		AplicarOozaru(pl, primeira);

		// QUANTO TEMPO ELE VAI DIRIGIR. Dito na hora da transformacao e nao so quando o controle
		// escapa: uma regra que so se anuncia quando ja te puniu e uma armadilha, nao uma regra.
		double prazo = Oozaru.SegundosDeControle(pl.MaestriaDaFera, vai);

		Avisar(pl, vai == FormaOozaru.Dourado
			? "voce olha pra lua e vira um MACACO GIGANTE DOURADO."
			: "voce olha pra lua e vira um macaco gigante.");
		Avisar(pl, double.IsPositiveInfinity(prazo)
			? "a fera e SUA: ela nao vai mais fugir do seu controle."
			: $"voce segura as redeas por cerca de {prazo:0} s -- depois ela e dela "
				+ $"(dominio {pl.MaestriaDaFera:0.#}% de 100%).");

		GD.Print($"[server] {pl.Name} virou {vai} (maestria {pl.MaestriaDaFera:0.00}, "
				 + $"controle {prazo:0.#}s)");
	}

	/// <summary>
	/// O QUE A FORMA FAZ NO CORPO -- `obj/buff/Oozaru/Buff()`.
	///
	/// Repare no que NAO esta aqui: `OozaruBuff` continua 1. Ele multiplicava kicapacity e
	/// powerupcap por 6 e enchia o tanque, e um rework anterior deste projeto tirou isso ("Oozaru
	/// NAO aumenta mais o ki"). O poder da forma vem SO do multiplicador de BP.
	///
	/// DEIXOU DE SER `static` porque agora ela ANUNCIA: contar pra zona exige `ZoneList`, que e do
	/// servidor. E o anuncio mora aqui, e nao no `Apeshit`, pelo mesmo motivo que o
	/// <see cref="AnunciarForma"/> mora no fim de `Transformar` -- funil unico. Quando a lua
	/// artificial e as ondas de Blutz chegarem, elas entram pelo `Apeshit` e o pacote sai sozinho.
	/// </summary>
	private void AplicarOozaru(ServerPlayer pl, bool primeira)
	{
		double m = Oozaru.Multiplicador(pl.Oozaru, pl.Class);

		// O DOURADO USA `ssjBuff`, E A FERA COMUM O `giantFormbuff`.
		// (2026-12-06, o pedido 301) A FERA COMUM SOMA O DELA NO `giantFormbuff` E DEVOLVE NA SAIDA, e o Dourado nao toca nele: a Forma Gigante
		// (`FormaGigante`, +0,55 pelo registro de buffs) escreve o mesmo campo, e com a fera ATRIBUINDO 1,5 (ou 1, no Dourado) quem ligava as
		// duas e depois desligava terminava com 0,45 de poder pra sempre (medido em 2026-12-06, nas duas ordens e no Dourado). O "1,5 herdado do
		// regular" que o Dourado zerava (como o DM faz) nao existe aqui: so vira fera quem esta sem fera (`Oozaru.PodeVirar`; o admin desfaz a
		// anterior antes).
		if (pl.Oozaru == FormaOozaru.Dourado) pl.Ficha.ssjBuff = m;
		else pl.Ficha.giantFormbuff += m - 1;

		pl.Ficha.Tphysoff += Oozaru.SomaPhysoff;
		pl.Ficha.Tspeed += Oozaru.SomaSpeed;
		pl.Ficha.Ttechnique += Oozaru.SomaTecnica;

		// VIRAR MACACO INTERROMPE O QUE ESTAVA FAZENDO. `train=0; med=0` no DM -- e coerente:
		// nao se medita sem juizo.
		pl.Ficha.train = false;
		pl.Ficha.med = false;

		pl.Ficha.Statify();
		// O MACACO ESCREVE NO MESMO CAMPO DE MULTIPLICADOR QUE A ESCADA, entao ele tem o mesmo
		// atraso: sem esta linha o corpo vira Oozaru e continua BATENDO (e quebrando parede) com o
		// poder da forma base ate o proximo tique de ficha. Ver `RepercutirPoder`.
		RepercutirPoder(pl);
		pl.SigAtributos = "";

		AnunciarOozaru(pl, pl.Oozaru, primeira);
	}

	/// <summary>
	/// CONTA PRA ZONA que este corpo virou (ou deixou de ser) macaco. Mesmo molde do
	/// <see cref="AnunciarForma"/>: canal confiavel e ordenado, pra todo mundo do `ZoneHash`.
	///
	/// A ORDEM IMPORTA e e o canal confiavel que a garante. Ao entrar, o `Apeshit` derruba o SSJ
	/// antes (`Reverter` -> `S2C.Forma` pra base) e so depois este pacote sai; ao sair pro SSJ4, e
	/// o contrario. Fossem canais diferentes, o cliente poderia acender a aura do SSJ4 e receber o
	/// "deixei de ser macaco" depois -- que apagaria o que acabou de acender.
	/// </summary>
	private void AnunciarOozaru(ServerPlayer pl, FormaOozaru forma, bool primeira)
	{
		// ============================ O DEGRAU E DERIVADO AQUI TAMBEM ============================
		// Mesma escolha do <see cref="AnunciarForma"/>, e pelo mesmo motivo: o degrau nao se pede aos
		// chamadores. Quem responde e o Core -- `Cinematicas.Degrau` desvia a LINHA do macaco e devolve
		// `Estreia` em qualquer maestria (pedido do dono: "isso serve pra TODAS as formas do jogo,
		// menos as oozaru e golden oozaru"). Escrever `DegrauDeCena.Estreia` cravado aqui seria copiar
		// aquela regra pra um segundo lugar, e o `Oozaru LSSJ` que ainda vai entrar no catalogo ja
		// nasceria fora dela.
		//
		// `FormaOozaru.Nao` cai em def nulo -> `Nenhuma`, que e o certo: desfazer a fera nunca teve cena.
		DegrauDeCena degrau = Cinematicas.Degrau(Catalogo.Def(Oozaru.Id(forma)), primeira, 0);

		// E O PRAZO DA CENA TAMBEM, pelo mesmo motivo do <see cref="AnunciarForma"/>: a cena do macaco
		// prende o corpo como qualquer outra, e o que prende congela o Ki (ver `GameServer.Formas.EmCena`).
		// A ordem do `Apeshit` -- `Reverter` do SSJ ANTES desta chamada -- e o que faz isto funcionar sem
		// caso especial: o `AnunciarForma` da base marca zero e este marca o prazo do macaco por cima.
		// Desfazer a fera cai em def nulo -> zero, que e o certo: sair do Oozaru nunca teve cena.
		MarcarCena(pl, Catalogo.Def(Oozaru.Id(forma)), degrau);

		// Mesma escuta do <see cref="AnunciarForma"/>, e pelo mesmo motivo. Nula em jogo.
		EscutaDeFeras?.Add((pl.Id, forma, primeira, degrau));

		NetDataWriter w = PacoteDeOozaru(pl.Id, forma, primeira, degrau);
		foreach (ServerPlayer o in ZoneList(pl.Zone.Hash))
			o.Peer?.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
	}

	/// <summary>
	/// O PACOTE EM SI. Extraido pelo mesmo motivo do <see cref="PacoteDeForma"/>: alem do anuncio pra
	/// zona, ele sai unicast pra quem acaba de entrar (<see cref="SincronizarFormas"/>) -- e ali o
	/// degrau e <see cref="DegrauDeCena.Nenhuma"/>, porque a fera do outro ja nasceu antes de eu chegar.
	///
	/// ============================ POR QUE O DEGRAU VIAJA, JA QUE O MACACO E SEMPRE CENA CHEIA ============================
	/// Porque "sempre cena cheia" e verdade pra o ACONTECIMENTO e falso pra o ESTADO. Sem este byte o
	/// unico jeito de contar pro recem-chegado que fulano e um macaco de dez metros seria mandar o
	/// pacote de sempre -- e ele assistiria, preso, a uma transformacao que aconteceu antes de ele
	/// entrar na zona. Isso e pior que o defeito que a sincronia veio consertar.
	///
	/// O `primeira` CONTINUA ao lado dele porque sao coisas diferentes: `primeira` e o carimbo `** Nome **`
	/// no chat do dono, e a cena do macaco toca toda vez (ver `World.AoVirarOozaru`). A combinacao
	/// "primeira E sem cena" nunca e escrita: sincronia manda `primeira: false`.
	/// ==============================================================================================================
	/// </summary>
	private static NetDataWriter PacoteDeOozaru(int id, FormaOozaru forma, bool primeira, DegrauDeCena degrau)
	{
		var w = Protocol.Begin(Protocol.S2C.Oozaru);
		w.Put(id);
		w.Put((byte)forma);
		w.Put(primeira);
		w.Put((byte)degrau);
		return w;
	}

	/// <summary>
	/// (2026-12-06, o pedido 301) O MACACO GIGANTE PEDIU UMA FORMA: a frase certa. Quem barra a escada e o `EstadoDeForma.Avaliar`, pelo
	/// `PerfilDeFormas.EmFera`; aqui o pedido de subida para antes dele, pra frase dizer o motivo e nao o "o que falta" generico -- e e a
	/// unica guarda do `DirectSSJ`, que nao passa pelo `Avaliar`. Devolve se recusou. Molde do `LarvaRecusaAForma`; descer nao passa por aqui.
	/// </summary>
	private bool FeraRecusaAForma(ServerPlayer pl)
	{
		if (pl.Oozaru == FormaOozaru.Nao) return false;
		Avisar(pl, "o macaco gigante não se transforma: a fera precisa se desfazer primeiro.");
		return true;
	}

	/// <summary>
	/// (2026-12-06, o pedido 301) OS NUMEROS DA FERA SAEM DE UMA FICHA -- a metade de ficha do <see cref="DesfazerOozaru"/>, separada porque a
	/// ficha GRAVADA de quem esta de macaco tambem sai sem eles (`FichaSemOsBuffs`): a fera e da sessao, como os buffs, e o login nao a
	/// remonta. Medido em 2026-12-06: quem saia do jogo de macaco voltava com `giantFormbuff` 1,5 e as tres somas pra sempre, e cada fera
	/// nova somava outra camada.
	///
	/// O `giantFormbuff` devolve so o que a fera comum somou (ver o `AplicarOozaru`); as somas saem pelo valor aplicado.
	/// </summary>
	private void TirarAFeraDaFicha(Jandirus.Core.Stats.Fighter ficha, FormaOozaru era, ServerPlayer pl)
	{
		if (era == FormaOozaru.Regular) ficha.giantFormbuff -= Oozaru.Multiplicador(era, pl.Class) - 1;
		// PELO `MultiplicadorDaForma`, como o `AplicarForma`: e o segundo ponto do servidor que escreve
		// `ssjBuff`, e escrever a conta CRUA aqui apagaria o fator do cargo de quem saisse do macaco
		// (ver `MultiplicadorDaForma`). Hoje ninguem sai do Oozaru pra uma forma da destruicao -- e e
		// exatamente por isso que a divergencia passaria calada no dia em que alguem pudesse.
		ficha.ssjBuff = MultiplicadorDaForma(pl);

		ficha.Tphysoff -= Oozaru.SomaPhysoff;
		ficha.Tspeed -= Oozaru.SomaSpeed;
		ficha.Ttechnique -= Oozaru.SomaTecnica;
	}

	/// <summary>O que a Forma Gigante soma no `giantFormbuff` enquanto esta ligada (o `["giantFormbuff"] = 0.55` do buff, na `FormaGigante`).</summary>
	private const double SomaDaFormaGigante = 0.55;

	/// <summary>
	/// (2026-12-06, o pedido 301) A CURA DA FICHA GRAVADA DE MACACO, chamada onde uma ficha sai do disco pra um corpo: o login
	/// (`CharacterStore`) e a copia do hospedeiro permanente do Neo Tuffle (`RetomarOHospedeiro`). O macaco gigante e da SESSAO
	/// (`ServerPlayer.Oozaru` nao vai pro disco), e ate esta data a ficha de quem saia do jogo de macaco era gravada com os numeros dele:
	/// `giantFormbuff` 1,5 e as tres somas (`Tphysoff` +1,2, `Tspeed` -1,5, `Ttechnique` -1,5), que ninguem devolvia -- 1,5x de poder pra
	/// sempre, e cada fera nova somando outra camada (medido em 2026-12-06). O `giantFormbuff` so tem dois donos, a fera e a Forma Gigante,
	/// os dois da sessao: numa ficha que sai do disco o descanso dele e 1. O campo volta a 1 e, quando ele esta nos 1,5 da fera comum, as
	/// tres somas dela saem junto (uma camada: a que o campo prova). Os 0,95 provam a mesma fera: e o save de quem ligou a Forma Gigante
	/// ANTES dela -- a fera de antes ESCREVIA 1,5 por cima dos 1,55, e a gravacao tirava os 0,55 da Forma Gigante.
	///
	/// O QUE NAO SE CURA: o save gravado no Oozaru Dourado (ele nao escreve este campo) e a segunda camada de quem relogou de macaco mais de
	/// uma vez -- essas somas se misturam com as permanentes da ficha, e nao ha marca que as separe.
	/// </summary>
	internal static void CurarAFeraGravada(Jandirus.Core.Stats.Fighter ficha)
	{
		if (ficha.giantFormbuff == 1) return;
		if (Math.Abs(ficha.giantFormbuff - (Oozaru.MultRegular - SomaDaFormaGigante)) < 1e-9) ficha.giantFormbuff = Oozaru.MultRegular;
		if (Math.Abs(ficha.giantFormbuff - Oozaru.MultRegular) < 1e-9)
		{
			ficha.Tphysoff -= Oozaru.SomaPhysoff;
			ficha.Tspeed -= Oozaru.SomaSpeed;
			ficha.Ttechnique -= Oozaru.SomaTecnica;
		}
		ficha.giantFormbuff = 1;
	}

	/// <summary>
	/// SAIR DA FORMA -- `obj/buff/Oozaru/DeBuff()`.
	///
	/// As somas temporarias sao DESFEITAS pelo valor que foi aplicado, e nao recalculadas: e a
	/// mesma regra de todo buff deste projeto (guarde o que aplicou, nunca recalcule pra desfazer).
	/// Aqui as somas sao constantes, entao o desfazer e simetrico -- mas o `ssjBuff` NAO e: o DM
	/// tem um comentario dizendo que o Golden setava `ssjBuff` e ninguem o resetava, e a forma
	/// seguinte herdava 18x. Por isso ele volta pro multiplicador da ESCADA, e nao pra 1 cego.
	/// </summary>
	private void DesfazerOozaru(ServerPlayer pl, string motivo)
	{
		if (pl.Oozaru == FormaOozaru.Nao) return;
		FormaOozaru era = pl.Oozaru;
		double dominio = pl.MaestriaDaFera;   // LIDO ANTES: `Oozaru = Nao` zera o derivado

		pl.Oozaru = FormaOozaru.Nao;
		pl.OozaruAte = 0;

		// AS REDEAS VOLTAM PRA MAO DO DONO. Sem esta linha o corpo continuaria no
		// `TickDosCorposSemDono` -- um jogador de volta a forma base assistindo o proprio boneco
		// andar sozinho, e sem nenhum jeito de recuperar o controle a nao ser deslogar.
		DevolverAsRedeas(pl);
		TirarAFeraDaFicha(pl.Ficha, era, pl);

		pl.Ficha.Statify();
		RepercutirPoder(pl);   // a QUEDA tambem: sair da fera com o poder dela por 200 ms e o mesmo defeito ao contrario
		pl.SigAtributos = "";
		Avisar(pl, motivo);

		// O ANUNCIO VEM ANTES DO SSJ4, e nao na ultima linha do metodo. O bloco abaixo manda um
		// `S2C.Forma` proprio; se este saisse depois, o cliente acenderia a aura do SSJ4 e logo em
		// seguida receberia "deixei de ser macaco", que e o gancho onde a Camada 2 vai apagar a
		// aura -- e o jogador viraria SSJ4 apagado.
		AnunciarOozaru(pl, FormaOozaru.Nao, primeira: false);

		// ============================ O PRE-REQUISITO DO SSJ4 ============================
		// `ApeshitRevert`: sair do Dourado tendo o SSJ4 despertado NAO devolve a forma base -- vira
		// Super Saiyajin 4. E o unico caminho pra aquele degrau, que ja estava na escada esperando
		// alguem construir a porta.
		//
		// E A PRIMEIRA VEZ E POR MAESTRIA, que e o que o dono pediu: "ao chegar no 100% de
		// maestria, alem de controlar ele, o personagem vai se transformar no ssj4". Ver o
		// comentario de `Oozaru.ViraSsj4AoSair` -- ate aqui a regra pedia o SSJ4 pra dar o SSJ4.
		// ================================================================================
		// (2026-12-10, o pedido 375) O SSJ4 DA ESCADA DO CORPO: o Lendario Primal pousa no `primal_legendary4` (o `ssj = 4` dele no DM), e
		// nao no `ssj4` da escada Saiyajin, que nao e a dele -- ver `Oozaru.Ssj4DaEscada`. A liberacao, a porta, o `Atual` e o anuncio abaixo
		// leem este id; pela `pl.Ficha.Class`, a classe que o perfil das formas le.
		string idSsj4 = Oozaru.Ssj4DaEscada(pl.Ficha.Class);
		if (Oozaru.ViraSsj4AoSair(era, pl.Race, pl.Forma.Despertou(idSsj4), dominio))
		{
			// ============================ LIBERAR SEM CONSUMIR A ESTREIA ============================
			// `Liberar` e nao `Entrar`, e e A razao pela qual os dois bits foram separados: `Entrar`
			// tambem marcaria a ESTREIA e a cinematica do SSJ4 nunca mais tocaria -- o jogador
			// perderia a cena mais cara da linha Saiyajin sem nada na tela dizendo que perdeu.
			//
			// O dono foi explicito nas duas metades: aqui "n tem cinematica, apenas o ozaru e
			// desfeito e o player ao inves de voltar pra forma base ele cai no estagio de ssj4"; e
			// depois "a cinematica q fizemos toca na primeira vez q ele se transformar em ssj4
			// apertando o C". Sao dois eventos diferentes e agora sao dois bits diferentes.
			//
			// O `Atual =` continua sendo escrita direta pelo mesmo motivo de antes: `Entrar` faria
			// as duas coisas de uma vez, e so uma delas e verdade neste ponto.
			// ==================================================================================
			if (pl.Forma.Liberar(idSsj4))
				Avisar(pl, "DOMINANDO A FERA VOCE ENTENDEU O QUE ELA E: o Super Saiyajin 4 esta ao "
						 + "seu alcance. Suba ate ele quando quiser.");

			// ============================ (2026-10-30, o pedido 178) A PORTA DO SSJ4 VALE AQUI TAMBEM ============================
			// O dono: *"volta pra base"*. Este caminho punha o corpo no SSJ4 SEM perguntar o BP -- foi assim que um amigo dele virou SSJ4
			// com 2,5 bilhoes de base, com a porta em 10,5-21. Abaixo da porta (os 5 bi, ou a metade com o mestre: `PortaDeBp`), a fera se
			// desfaz e o corpo fica na BASE; o SSJ4 continua liberado (o `Liberar` de cima), e o C o leva la quando o BP chegar.
			// ===================================================================================================================
			if (Catalogo.Def(idSsj4) is { } ssj4 && pl.Ficha.BP < pl.Forma.PortaDeBp(ssj4))
			{
				Avisar(pl, $"voce volta ao normal: o Super Saiyajin 4 pede {pl.Forma.PortaDeBp(ssj4):N0} de BP base.");
				return;
			}

			pl.Forma.Atual = idSsj4;
			AplicarForma(pl);
			Avisar(pl, "voce tenta voltar ao normal e para como SUPER SAIYAJIN 4.");

			// ============================ A ZONA NAO SABIA DISTO ============================
			// `AplicarForma` so escreve na ficha -- quem conta pros outros clientes e o
			// `AnunciarForma`, e este caminho nunca o chamava. O corpo virava SSJ4 no servidor e
			// continuava com sprite, cabelo e aura de base em TODAS as telas, inclusive na do dono.
			// E o defeito que mais se repete neste port: ligar a regra num chamador e esquecer do
			// outro (aqui, o funil normal da escada anunciava e o do macaco nao).
			//
			// ============================ E ESTA FOI A PRIMEIRA `semCena: true` DO JOGO ============================
			// (Hoje ha mais duas, pelo mesmo motivo de fundo escrito abaixo: ver o parametro no `AnunciarForma`.)
			// Antes bastava `primeira: false`, porque "nao e a estreia" e "nao ha cena" eram a mesma
			// coisa. Deixaram de ser: com os tres degraus, uma transformacao que nao e estreia AINDA
			// GANHA a cena encurtada enquanto a maestria nao passa dos 50% -- e aqui o dono pediu
			// nada ("n tem cinematica, apenas o ozaru e desfeito e o player cai no estagio de ssj4").
			//
			// O motivo de fundo e que isto NAO E UM GESTO DO JOGADOR: ele nao apertou nada, ele so
			// parou de ser macaco e o corpo pousou um degrau acima. Prender esse corpo por 2 s de cena
			// encurtada seria cobrar espera por uma transformacao que ele nem pediu -- e ele acabou de
			// sair de uma forma que ja tem cena propria.
			//
			// A estreia continua devendo (`Liberar` e nao `Entrar`, ver acima): a cena cheia do SSJ4
			// toca na primeira vez que ele SUBIR ate la apertando o C.
			// ==========================================================================================
			AnunciarForma(pl, Catalogo.IdBase, idSsj4, estreia: false, semCena: true);
			GD.Print($"[server] {pl.Name} saiu do Oozaru Dourado direto pro SSJ4");
		}
	}

	/// <summary>
	/// O TIQUE DA FORMA -- `obj/buff/Oozaru/Loop()`.
	///
	/// Tres coisas do DM, e a ordem importa: o rabo derruba na hora, o prazo derruba sozinho, e a
	/// maestria sobe so enquanto se esta transformado. A quarta e nova e e do dono: o prazo de CONTROLE
	/// vencendo entrega o corpo ao servidor. (A quinta do DM -- meditar derruba pela raiva -- saiu: ver
	/// o bloco do freio em `Core/Forms/Oozaru.cs`.)
	/// </summary>
	private void TickDoOozaru(ServerPlayer pl, double dt)
	{
		if (pl.Oozaru == FormaOozaru.Nao) return;

		// 1. SEM RABO NAO HA OOZARU. `if(!container.Tail) DeBuff()` -- e a jogada classica contra
		//    Saiyajin, e ela funciona NO MEIO da forma, nao so na entrada.
		if (!TemRaboInteiro(pl)) { DesfazerOozaru(pl, "seu rabo se foi, e com ele a besta."); return; }
		if (!AFonteDaFera(pl)) { DesfazerOozaru(pl, "a lua se foi, e com ela a besta."); return; }
		if (CaidoPelaMorte(pl)) { DesfazerOozaru(pl, "o corpo cede."); return; }   // (2026-10-16) o cadaver; a fera de pe do Outro Mundo fica

		// 2. O PRAZO. `spawn(3000)` / `spawn(1000)`.
		if (NowMs() >= pl.OozaruAte)
		{
			DesfazerOozaru(pl, "a fera se cansa e voce volta a si.");
			return;
		}

		// 3. A MAESTRIA SOBE SO TRANSFORMADO, e so acordado (`if(!KO && ticker > 5)`). E o unico
		//    jeito de ganha-la -- e ela usa o MESMO livro e o MESMO `Subir` das formas da escada,
		//    inclusive o aviso de marco ("forma DOMINADA"), que aqui e o aviso mais importante do
		//    sistema: e a hora em que a fera para de ser um acidente.
		//    E ELA PASSA PELO FUNIL DE ZONA (`SubirMaestriaDaZona`), como a da escada: dentro da Sala
		//    do Tempo a maestria sobe 4x, e ligar isso so no tique das formas deixaria a fera de fora
		//    -- calada, porque ninguem cronometra duas barras ao mesmo tempo.
		if (!pl.Ficha.KO
			&& SubirMaestriaDaZona(pl, Oozaru.Id(pl.Oozaru), Oozaru.MaestriaPorSegundo, dt, out string marco))
		{
			Avisar(pl, $"{Catalogo.Def(Oozaru.Id(pl.Oozaru))?.Nome}: {marco}.");
			pl.SigAtributos = "";   // a aba Formas mostra maestria: forca o proximo pacote a sair
			GD.Print($"[server] {pl.Name}: {Oozaru.Id(pl.Oozaru)} -> {marco}");
		}

		// 4. O PRAZO DE CONTROLE. E o `ctrlParalysis` do DM virado numa rampa -- ver
		//    `Oozaru.SegundosDeControle` pra curva e o porque dela.
		//
		//    A CONDICAO E `CerebroDaPosse == null`, e ela E o registro de "ainda nao perdi o controle":
		//    perder e de mao unica DENTRO de uma transformacao, e a posse do corpo ja e o estado que
		//    diz isso. Um campo `bool JaPerdeu` seria a mesma verdade escrita duas vezes -- e a
		//    segunda copia e sempre a que alguem esquece de limpar.
		//
		//    ============================ ELA ERA `Cerebro == null`, E ISSO CEGAVA O NPC ============================
		//    `Cerebro` e a gaveta de QUEM DIRIGE, e um NPC nasce com ela cheia (`Temperamento.Montar`).
		//    Com a condicao antiga, `pl.Cerebro == null` era FALSO desde o primeiro quadro pra todo NPC
		//    -- a rampa inteira de maestria/controle nunca disparava nele, e o macaco de povoamento
		//    ficava lutando com a personalidade de cidadao a forma toda. Verde por ausencia: nada
		//    quebrava, a regra so nao existia. Ver `ServerPlayer.CerebroDaPosse`.
		//    ==================================================================================================
		//
		//    Repare que a maestria sobe ACIMA desta linha: o tempo em que a fera te carrega tambem
		//    ensina. Quem cruzar os 100% no meio da possessao nao recupera o corpo nesta noite (o
		//    `Cerebro` ja esta la), mas na proxima ele nao a perde mais.
		if (pl.CerebroDaPosse == null
			&& SegundosNaForma(pl) >= Oozaru.SegundosDeControle(pl.MaestriaDaFera, pl.Oozaru))
			TomarAsRedeas(pl);
	}

	/// <summary>
	/// HA QUANTO TEMPO ESTE CORPO E FERA, em segundos. DERIVADO do prazo de fim -- nao ha campo de
	/// "quando comecou", porque `OozaruAte` e a duracao ja sao dois pontos da mesma reta.
	/// </summary>
	/// <summary>
	/// A FONTE QUE FEZ A FERA AINDA ESTA NO CEU? Hoje a fonte e uma so: a lua CHEIA, no alto, no ceu
	/// da zona em que o corpo esta -- a mesma pergunta que `OlharParaALua` faz antes de deixar virar.
	///
	/// ============================ DIVERGENCIA DECLARADA: O DM NAO OLHA A LUA DEPOIS ============================
	/// No original a lua so importa na hora de virar; depois disso o buff vive ate o prazo
	/// (`Oozaru.dm:151-166` so derruba por rabo e por meditacao). O dono pediu diferente, e por
	/// escrito (2026-09-06): "a forma do oozaru e desfeita no momento que a fonte que deu o poder pra
	/// virar (lua etc) sumir, entao quando amanhecer e a lua sair do ceu, todos que estao em oozaru
	/// voltam a forma base". Vale pra quem joga e pros NPCs -- o tique e o mesmo.
	///
	/// A LUA ARTIFICIAL E AS ONDAS DE BLUTZ, quando vierem, entram AQUI como segunda fonte, do mesmo
	/// jeito que entram no `Apeshit` (ver `GameServer.Ceu.cs`): esta funcao e a unica que responde
	/// "a fonte ainda esta ai?".
	/// ================================================================================================
	/// </summary>
	private bool AFonteDaFera(ServerPlayer pl)
	{
		Jandirus.Core.World.EstadoDoCeu ceu = CeuDe(pl);
		// (v0.2.1) A SEGUNDA FONTE, que o paragrafo de cima esperava: a lua artificial (ou o emissor) acesa a vista
		// do corpo. Ver `LuaArtificialAVista` (`GameServer.MaquinasDeChao.cs`).
		return (ceu.Cheia && ceu.LuaNoCeu) || LuaArtificialAVista(pl);
	}

	private double SegundosNaForma(ServerPlayer pl)
		=> Oozaru.Duracao(pl.Oozaru) - (pl.OozaruAte - NowMs()) / 1000.0;

	/// <summary>
	/// ============================ O SERVIDOR ASSUME A FERA ============================
	/// "oozaru nao masterizado vc n tem controle, ele sai batendo em qualquer coisa e atacando
	/// tudo". Isso e, letra por letra, o que o clone da Dimensao Mental ja faz -- e por isso aqui
	/// nao ha uma linha de IA: da um <see cref="Jandirus.Core.Ai.Cerebro"/> ao corpo e o
	/// <see cref="TickDosCorposSemDono"/> passa a dirigi-lo pelas MESMAS funcoes de movimento,
	/// guarda e golpe que o jogador usa.
	///
	/// O CEREBRO VEM TEMPERADO PRA FERA, e sao tres campos que ja existiam publicos:
	///
	///   * `VidaCautelosa = 0` -- ela nunca guarda e nunca recua. O cerebro do clone guarda e
	///     respira quando esta machucado porque ele e VOCE lutando; a fera nao se preserva, e essa
	///     e a diferenca entre um oponente e um desastre. (Tambem e o que a mantem punitiva: quem
	///     perdeu o controle esta num corpo de 1,5x de BP que apanha sem defender.)
	///   * `ChanceDePesado = 0.85` -- braco de macaco gigante nao da jab.
	///   * `IntervaloDeDecisao = 0.5` -- pesada e lenta pra mudar de ideia. Meio segundo e o que da
	///     ao alvo a chance de sair de perto, e o que evita que ela troque de vitima a cada quadro
	///     numa zona cheia.
	///
	/// ============================ E DUAS MANIVELAS NOVAS, PRA A FERA NAO REGREDIR ============================
	/// A camada do corpo deu ao cerebro guarda por RITMO, carga de Ki, voo e transformacao. Nenhuma
	/// delas e da fera, e todas ficam DESLIGADAS por tempero e nao por falta de codigo:
	///
	///   * `Disciplina = 0` -- ela nao apara. E a mesma frase que ja justificava `VidaCautelosa = 0`
	///     ("a fera nao se preserva"), agora valendo tambem pro reflexo novo. Sem esta linha o
	///     macaco passaria a bloquear no ritmo do oponente, que e o oposto de um desastre.
	///   * `Inteligencia = 0` -- ela nao recarrega, nao paira rasante e nao decide subir de forma.
	///     O `chaseState` do DM gateia essas tres decisoes por `prob(ai_intelligence)`
	///     (`NPCAI.dm:522`), e a fera nao tem nenhuma: ela persegue e bate ate o prazo vencer.
	///     (Voar continua fisicamente possivel se o corpo souber -- o que se desliga e a DECISAO de
	///     usar altura taticamente, nao a perna.)
	/// ====================================================================================================
	/// </summary>
	private void TomarAsRedeas(ServerPlayer pl)
	{
		// O `AssumirOCorpo` (`GameServer.Clone.cs`) e o funil: ele pendura o cerebro, MARCA A POSSE
		// (`CerebroDaPosse`, sem a qual a devolucao apagaria a mente de um NPC) e larga o input. As
		// seis linhas de faxina que moravam aqui viraram o `LargarOInput` la dentro quando a furia
		// lendaria virou a segunda possessao do jogo -- o porque de cada uma esta escrito la.
		//
		// ============================ E O CORPO POSSUIDO PODE SER DE UM NPC ============================
		// O tempero abaixo nao muda por isso, e e o ponto: um Saiyajin de povoamento que perde o
		// controle vira a MESMA fera que um jogador vira. O que o NPC perde e a mente dele -- a
		// personalidade sorteada no nascimento --, e ela volta inteira quando a forma cai (ver
		// `MentePropriaDe`). Sem esta troca o macaco lutaria com a cautela e a disciplina do cidadao
		// que ele era, que e o oposto de ter perdido o controle.
		// ==========================================================================================
		AssumirOCorpo(pl, new Jandirus.Core.Ai.Cerebro
		{
			VidaCautelosa = 0,
			ChanceDePesado = 0.85,
			IntervaloDeDecisao = 0.5,
			Disciplina = 0,
			Inteligencia = 0,
		});

		// ============================ A PUNICAO TEM QUE DIZER O QUE A ENCERRA ============================
		// "VOCE PERDE O CONTROLE" sozinho e a metade ruim do aviso: ele conta o que aconteceu e nao o que
		// esperar. O corpo para de responder a TODAS as teclas de corpo (ver `ComandoDeCorpo`), e um
		// jogador que aperta tudo e nao ve nada acontecer conclui que o jogo travou.
		//
		// ELE DIZIA "MEDITE (tecla M)", e a meditacao saiu (ver `DefinirAtividade`): o que encerra a fera sao
		// as tres coisas que o tique confere -- o cansaco dela, o rabo e a lua.
		//
		// O PRAZO E LIDO do `OozaruAte` vivo, e nao escrito como constante: quem perde as redeas no meio da
		// forma tem menos a esperar do que a forma inteira, e repetir `Oozaru.Duracao` aqui mentiria pra
		// ele.
		// ============================================================================================
		Avisar(pl, "VOCE PERDE O CONTROLE. A fera nao te ouve mais.");
		Avisar(pl, $"ela so para quando se cansar (cerca de {Math.Max((pl.OozaruAte - NowMs()) / 1000.0, 0):0} s), "
				 + "quando perder o rabo ou quando a lua sair do ceu.");

		GD.Print($"[server] {pl.Name}: o servidor assumiu o Oozaru "
				 + $"(maestria {pl.MaestriaDaFera:0.0})");
	}

	// =====================================================================
	// A FERA NAO MEDITA
	// =====================================================================
	/// <summary>
	/// T E M -- o que o dono declara que o corpo esta fazendo (`C2S.Activity`).
	///
	/// ============================ A FERA NAO MEDITA (dono, 2026-10-09) ============================
	/// *"ta dando pre meditar na forma de oozaru ai ele fica andando meditando tomado pela IA"*.
	///
	/// SAO DUAS PORTAS, e esta e a segunda: quem ja perdeu as redeas nem chega aqui (o despacho recusa o
	/// pacote -- `ComandoDeCorpo`); aqui se recusa a MEDITACAO de quem ainda dirige o macaco (os segundos de
	/// controle, ou a fera domada). Sem ela o corpo entraria meditando na posse, e a faxina do
	/// `LargarOInput` seria a unica coisa entre o jogador e o macaco andando em pose de meditar.
	///
	/// DIVERGENCIA DECLARADA: no DM o `Meditate` nao pergunta pela forma (`Meditate.dm:22`) e o buff derruba
	/// a fera depois de 1000 voltas meditando (`Oozaru.dm:164-166`) -- 300 s, que e o que a forma dura. O
	/// freio nunca freou; saiu junto (ver `Core/Forms/Oozaru.cs`).
	///
	/// TREINAR CONTINUA VALENDO pra quem dirige a fera: o dono falou de meditar, e o DM deixa.
	/// ==========================================================================================
	/// </summary>
	private void DefinirAtividade(ServerPlayer a, Protocol.Activity q)
	{
		if (q == Protocol.Activity.Meditando && a.Oozaru != FormaOozaru.Nao && !Oozaru.FeraMeditaDeTeste)
		{
			Avisar(a, "a fera nao medita.");
			q = Protocol.Activity.Parado;
		}

		// TREINAR E MEDITAR SAO PEDIDOS, E QUEM CONFERE E O SERVIDOR (dono, 2026-10-11) -- `GameServer.Atividade.cs`.
		// Recusado, o corpo fica PARADO; e toda declaracao que nao e uma das duas solta a ancora delas.
		if ((q is Protocol.Activity.Treinando or Protocol.Activity.Meditando)
			&& !AceitarTreinoOuMeditacao(a, q == Protocol.Activity.Meditando))
			q = Protocol.Activity.Parado;
		if (q is not (Protocol.Activity.Treinando or Protocol.Activity.Meditando))
			SoltarAAncoraDaAtividade(a, avisarOCliente: false);

		bool comecaAMeditar = q == Protocol.Activity.Meditando && !a.Ficha.med;
		a.Ficha.train = q == Protocol.Activity.Treinando;
		a.Ficha.med = q == Protocol.Activity.Meditando;

		// MEDITAR ACALMA (`Meditate.dm:27-31`; dono, 2026-10-11) -- no instante em que a meditacao COMECA (o
		// `if(!med)` de la), e so a que passou pela conferencia acima. Ver `AcalmarPelaMeditacao`
		// (`GameServer.Formas.cs`, ao lado de quem acende a raiva).
		if (comecaAMeditar) AcalmarPelaMeditacao(a);
		// A TERCEIRA ATIVIDADE (dono, 2026-10-10). Ela tambem pode ser RECUSADA (nao ha o que minerar aqui), pela
		// porta dela, e qualquer outra declaracao -- parar, treinar, meditar -- a encerra. Ver
		// `GameServer.Recursos.cs`.
		DefinirMineracao(a, q == Protocol.Activity.Minerando);
		GD.Print($"[server] {a.Name}: {q} (BP {a.Ficha.BP:0.0})");
	}

	// O `DevolverAsRedeas` MORAVA AQUI e foi pra `GameServer.Clone.cs`, junto do `SemAsRedeas` e do
	// `LargarOInput`: ele nunca teve nada de macaco dentro (so a guarda contra clone), e a furia
	// lendaria virou o segundo chamador.

	/// <summary>
	/// O VERB `Oozaru Revert`. Regular exige a fera DOMADA (100%); o Dourado nao volta por vontade
	/// -- ele vence o prazo ou vira SSJ4.
	/// </summary>
	private void ReverterOozaru(ServerPlayer pl)
	{
		if (pl.Oozaru == FormaOozaru.Nao) { Avisar(pl, "voce nao esta transformado."); return; }

		if (!Oozaru.PodeReverterSozinho(pl.Oozaru, pl.MaestriaDaFera))
		{
			Avisar(pl, pl.Oozaru == FormaOozaru.Dourado
				? "a besta dourada nao obedece: espere ela se cansar."
				: $"voce tenta voltar e nao consegue -- ainda falta dominio "
					+ $"({pl.MaestriaDaFera:0.#}% de 100%).");
			return;
		}
		DesfazerOozaru(pl, "voce domina a fera e volta ao normal.");
	}

	// O `ctrlParalysis` do DM -- "este corpo obedece o dono agora?" -- mora em
	// `GameServer.Clone.cs` (`SemAsRedeas`), junto do laco que dirige os corpos sem dono: a regra
	// nunca foi do macaco, e sim de qualquer corpo que o servidor esteja dirigindo.
}
