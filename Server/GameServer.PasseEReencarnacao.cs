using Godot;
using Jandirus.Core.Stats;
using Jandirus.Core.World;

namespace Jandirus.Server;

/// <summary>
/// AS DUAS SAIDAS NOVAS DA MESA DO ENMA (v0.3.0) -- o pedido do dono de 2026-10-15, itens 7 e 11:
///
///   * A REENCARNACAO (o `enma_reincarnate()` do DM, `SkyNPCs.dm:200-204` + `Reincarnation.dm`): o personagem acaba PARA
///     SEMPRE, o jogador volta pra criacao, e o proximo personagem da conta nasce com o BP da raca e todo o BP dele como
///     POTENCIAL OCULTO (dono, 2026-10-22; ate entao, 10% do BP -- ver `AplicarOEcoDaReencarnacao`);
///   * O PASSE (nao existe no DM): 100.000 zeni pra visitar os vivos por um dia do jogo -- morto, de aureola, e de volta pro
///     Outro Mundo quando o prazo vence. (Eram sete dias ate 2026-12-06, o pedido 299; o preco e o prazo sao do `servidor.json`.)
///
/// A fala e a volta paga continuam na secao 5 do `GameServer.Alem.cs`. O JULGAMENTO VEM ANTES DE QUALQUER OFERTA, nas
/// quatro: coracao negro nao compra nada, vai pro Inferno (`enma_interact()`, `SkyNPCs.dm:159-161`).
/// </summary>
public sealed partial class GameServer
{
	/// <summary>DEFEITO INJETADO (`--v030teste`): o eco da reencarnacao e ignorado -- o novo personagem nasce do zero, o jogo de antes.</summary>
	internal static bool EcoDaReencarnacaoIgnoradoDeTeste;


	/// <summary>DEFEITO INJETADO (`--v030teste`): o passe nao poe o morto de pe -- entre os vivos ele e o cadaver de sempre.</summary>
	internal static bool PasseDeitaDeTeste;

	/// <summary>DEFEITO INJETADO (`--v030teste`): o passe nunca vence -- o morto fica entre os vivos pra sempre.</summary>
	internal static bool PasseSemVoltaDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (`--alemteste` 9e): a alma posta entre os vivos sem passe FICA -- deitada como cadaver, sem andar e com o
	/// relogio da morte trancado, pra sempre (o jogo de antes de 2026-10-23). Lido pelo <see cref="PuxarAAlmaPerdida"/>. Falso em
	/// jogo, sempre.
	/// </summary>
	internal static bool AlmaPerdidaFicaDeTeste;

	/// <summary>DEFEITO INJETADO (`--v030teste` J, `--diagv030` J): o livro dos mundos so sai no chat -- o menu fica sem a lista, o jogo de antes.</summary>
	internal static bool PasseSemListaDeTeste;

	// =====================================================================
	// 1. A REENCARNACAO (item 7)
	// =====================================================================
	/// <summary>
	/// REENCARNAR: o personagem acaba PARA SEMPRE e o jogador volta pra CRIACAO; o proximo personagem da conta nasce com o BP da
	/// raca mais 10% do BP deste, e com o banco do potencial dele. O dono (2026-10-15): *"falta a opcao de reencarnar no enma, ao qual
	/// vc perde seu personagem voltando pra criacao de personagem porem o personagem reencarnado comeca com 10% do bp do personagem
	/// anterior"* -- de 2026-10-22 a 2026-10-25 o BP inteiro virava potencial oculto; desde 2026-10-26 e o DU (ver
	/// <see cref="AplicarOEcoDaReencarnacao"/>).
	///
	/// A CONFIRMACAO E A DO `DeleteChar` DESTE PORT (digitar o nome), e nao o `alert()` de dois botoes do DM: e o mesmo gesto
	/// -- apagar um personagem pra sempre --, e o port ja escolheu como se confirma isso.
	///
	/// O ECO MORA NA CONTA, e nao na sessao: no DM ele e do `client` (`client.ReincarnationBonus`), e o jogador e avisado pra
	/// nao deslogar antes de criar o novo (*"You must create a new character to claim these bonuses within this login
	/// session"*). Aqui ele vai pro arquivo da conta no MESMO gravar que apaga o slot -- uma queda no meio nao rouba a
	/// reencarnacao. Quem nascer primeiro na conta, em qualquer vaga, o leva (`AplicarOEcoDaReencarnacao`).
	///
	/// EM FUSAO, NAO -- divergencia declarada: o DM separa a fusao primeiro (`Reincarnate`, `:19-31`); aqui o Enma recusa e
	/// pede pra desfazer, porque o eco sairia do poder FUNDIDO, que nao e de ninguem.
	///
	/// A VOLTA PRA CRIACAO e do cliente: o servidor apaga e despede com o motivo (`FioDaDespedida`, no
	/// `ApagarOPersonagemParaSempre`), e o cliente disca de novo e abre a criacao na vaga que vagou (`Boot.AoSerDespedido`)
	/// -- o `client.mob = lobby` do DM (`Reincarnation.dm:43-49`).
	/// </summary>
	private void EnmaReencarnar(ServerPlayer pl, string digitado)
	{
		if (ObraQueAceita(pl, "enma_reencarnar") == null) { Avisar(pl, "o Enma não está ao alcance -- fale com ele na mesa dele."); return; }
		if (!pl.Ficha.dead) { Avisar(pl, "Enma Daioh troveja: \"Os vivos não têm negócio na minha mesa!\""); return; }
		if (pl.Karma < 0) { JulgarProInferno(pl); return; }   // o julgamento vem antes de qualquer oferta
		if (EstaFundido(pl.Id))
		{
			Avisar(pl, "Enma Daioh: \"Duas almas num corpo só? Desfaça a fusão antes de pedir uma vida nova.\"");
			return;
		}
		if (!string.Equals(digitado.Trim(), pl.Name, StringComparison.OrdinalIgnoreCase))
		{
			Avisar(pl, $"Enma Daioh: \"Reencarnar apaga {pl.Name} PARA SEMPRE. Você renasce do começo -- mas com um potencial muito "
					 + $"maior. Se é isso mesmo, escreva o nome -- \"{pl.Name}\" -- e eu carimbo.\"");
			return;
		}
		if (PodeApagarOPersonagem(pl, out string porque) == null)
		{
			Avisar(pl, $"Enma Daioh franze a testa: a sua ficha não se deixa apagar ({porque})");
			return;
		}

		var eco = new Reencarnacao { De = pl.Name, BPAntigo = BaseDoEco417(pl), Fracao = Alem.FracaoDaReencarnacao, BancoAntigo = Math.Max(pl.Ficha.hiddenpotential, 0) };
		GD.Print($"[server] {pl.Name} pediu ao Enma pra reencarnar: o proximo personagem de {pl.Conta} nasce com o BP da raca + {eco.BPDoNovo():0} e {eco.BancoAntigo:0} no banco do potencial");
		ApagarOPersonagemParaSempre(pl, "reencarnou pelo Enma", eco);
	}

	/// <summary>
	/// A frase da reencarnacao -- a abertura do DM (`SkyNPCs.dm:203`) e o que vem depois. Vai no chat e na despedida (a criacao a
	/// mostra em cima). Sem numero de poder, e sem a regra por extenso (dono, 2026-10-22: *"n faça o enma dizer em detalhes q o
	/// hidden dele vai ser o bp, faça o enma falar algo como 'vc ira renascer com um potencial muito maior'"*).
	/// </summary>
	private static string FraseDaReencarnacao(string nome) =>
		"Enma Daioh: \"Uma alma que escolhe recomeçar... que assim seja. Vá -- renasça. Você vai renascer com um potencial muito maior.\" "
		+ $"{nome} se foi.";

	/// <summary>
	/// O ECO NASCE COM O PROXIMO PERSONAGEM -- no ponto do `CheckIncarnate()` do DM (`Reincarnation.dm:4-16`), chamado da
	/// criacao (`CharacterCreation.dm:208`), uma vez so. O eco e consumido aqui, em TODAS as copias vivas da conta, antes de o
	/// slot novo ir pro disco (quem grava e o `CreateChar`, logo depois); sem isto, a segunda copia (a tela de selecao de outra
	/// conexao) o daria de novo.
	///
	/// ============================ COMO NO DU (dono, 2026-10-26) ============================
	/// Perguntado como ficava a reencarnacao sem o potencial oculto antigo, o dono quis o DU: la a pessoa volta com o BP limitado a
	/// 10% (`available_potential = "Reincarnation BP Limit Multiplier"`, `Reincarnation.dm:72`) e o banco dela fica. Aqui o Enma cria
	/// um personagem NOVO, entao os 10% do BP base da vida anterior SOMAM no BP que a raca da (<see cref="Reencarnacao.BPDoNovo"/>), e o
	/// banco do potencial dela vem inteiro (<see cref="Reencarnacao.BancoAntigo"/>). De 2026-10-22 a 2026-10-25 o BP inteiro virava
	/// potencial oculto, que pingava no BP e engordava o Ki maximo -- o sistema antigo, que saiu do jogo.
	///
	/// NASCE DESCANSADO, como no `Fighter.FromGenome`: o BP novo muda o Ki maximo, e sem o `Statify` e o tanque cheio aqui o
	/// renascido entraria no mundo com o Ki do corpo de antes do eco.
	/// =================================================================================================
	///
	/// A `naturalization` do God Ki que o DM carrega junto (`:14`) nao vem: o port nao tem naturalizacao.
	/// </summary>
	private Reencarnacao? AplicarOEcoDaReencarnacao(AccountSave acc, Fighter lutador)
	{
		if (acc.Reencarnacao is not { } eco) return null;
		acc.Reencarnacao = null;
		EmTodaCopiaViva(acc.Conta, v => v.Reencarnacao = null);
		if (EcoDaReencarnacaoIgnoradoDeTeste) return null;

		lutador.BP += eco.BPDoNovo();
		lutador.hiddenpotential += eco.BancoAntigo;
		lutador.Statify();
		lutador.Ki = lutador.MaxKi;
		GD.Print($"[server] {acc.Conta}: o eco de {eco.De} nasce junto -- BP base {lutador.BP:0}, banco do potencial {lutador.hiddenpotential:0}");
		return eco;
	}

	// (2026-12-16, o pedido 417) Clientes antigos ainda podem mandar o verbo. Nunca carimba nem cobra.
	private void EnmaPasse(ServerPlayer pl, string destino) =>
		Avisar(pl, "Não há visitas aos vivos enquanto você estiver morto.");

	/// <summary>
	/// OS MUNDOS QUE O PASSE ALCANCA, com o nome que o jogador le: os pre-feitos com mapa carregado (o batizado, ou "Terra")
	/// e os gerados que um JOGADOR ja pisou -- o "descoberto" do dono e o descobridor do livro dos nomes. Os mortos ficam de
	/// fora: num cadaver nao se pousa (`TickDoEspaco`).
	/// </summary>
	private List<(string Nome, ZoneKey Zona)> DestinosDoPasse()
	{
		var lista = new List<(string Nome, ZoneKey Zona)>();
		foreach (PlanetaNoEspaco p in Espaco.PreFeitos())
		{
			ZoneKey z = ZoneKey.Premade(p.Nome);
			if (_catalogo?.Get(z) == null || ZonaMorta(z)) continue;
			lista.Add((NomeDoPlaneta(p.Nome), z));
		}
		foreach (NomeDePlaneta n in _batismos.Todos)
		{
			if (n.AssinaturaDoDescobridor.Length == 0) continue;
			if (!ChaveDePlaneta.Ler(n.Chave, n.Original, out ChaveDePlaneta chave) || chave.PreFeito) continue;
			ZoneKey z = ChaveDePlaneta.ZonaDe(n.Chave, n.Original);
			if (ZonaMorta(z)) continue;
			lista.Add((NomeDoMundo(z), z));
		}
		return lista;
	}

	/// <summary>
	/// ONDE O MORTO DESCE: o marco de nascimento do pre-feito (`PontoDeNascimento`), a chegada do mundo gerado que ja esta
	/// vivo, ou a ORBITA do que esta frio -- o mesmo trio do `PousarNo` do berco. Nulo quando o mundo nao e um corpo deste
	/// universo.
	/// </summary>
	private (ZoneKey Zona, Vec2 Pos)? ChegadaDoPasse(ZoneKey zona)
	{
		if (zona.Kind == ZoneKey.KindPremade) return (zona, PontoDeNascimento(zona));
		if (ChegadaDaZonaGerada(zona) is { } chegada) return (zona, chegada);
		if (CorpoGerado.DaZona(SeedDoUniverso, zona) is { } achado) return (ZonaDoEspaco, achado.Corpo.Pos);
		return null;
	}

	/// <summary>
	/// O RELOGIO DO PASSE, no laco de fichas (ao lado da pena do Inferno): avisa quando falta um dia e, vencido, devolve a
	/// alma a mesa do Enma. Quem voltou a vida no meio da visita perde o passe calado -- ele nao serve pra nada vivo.
	/// </summary>
	private void CumprirOPasseDoEnma(ServerPlayer pl)
	{
		// (2026-10-23) ...e quem esta entre os vivos sem passe NENHUM volta tambem -- ver `PuxarAAlmaPerdida`.
		PuxarAAlmaPerdida(pl);
		long ate = pl.Ficha.passe_do_enma_ate;
		if (ate == 0) return;
		if (!pl.Ficha.dead)
		{
			pl.Ficha.passe_do_enma_ate = 0;
			pl.AvisadoDoFimDoPasse = false;
			return;
		}

		AcabarOPasse(pl, "O passe antigo perdeu a validade. Sua alma volta ao Outro Mundo.");
	}

	/// <summary>O passe acaba e a alma volta a mesa do Enma -- o prazo vencido. (O "morrer de novo" acaba o passe no `MorrerDeNovoNoAlem`.)</summary>
	private void AcabarOPasse(ServerPlayer pl, string frase)
	{
		pl.Ficha.passe_do_enma_ate = 0;
		pl.AvisadoDoFimDoPasse = false;
		Avisar(pl, frase);
		if (!Alem.EhOAlem(pl.Zone)) DevolverAMesaDoEnma(pl);
		MandarFicha(pl);
		Persistir(pl);
		GD.Print($"[server] {pl.Name}: o passe do Enma acabou -- de volta ao Outro Mundo");
	}

	/// <summary>A VOLTA DA ALMA A MESA DO ENMA, de onde ela estiver entre os vivos: a do passe vencido e a da alma perdida.</summary>
	private void DevolverAMesaDoEnma(ServerPlayer pl)
	{
		// QUEM ESTA FORA DO CORPO VOLTA PRO CORPO ANTES DE VIAJAR (a mente, o leme) -- a mesma linha do `Drop`.
		if (pl.BonecoLargado != null) VoltarDeOndeEstiver(pl, "");
		// (2026-10-18) E QUEM ESTA NUMA NAVE DESEMBARCA ANTES: a nave segue o piloto pra qualquer zona (`TickDasNaves`), e o morto pilota
		// agora (`NaoPilota`) -- sem esta linha o pod iria junto pro Outro Mundo. Ele fica entre os vivos, onde estava.
		if (NaveDoPiloto(pl) is { } nave) Desembarcar(pl, nave);
		ZoneKey alem = ZoneKey.Premade(Alem.ZonaDoOutroMundo);
		MoveToZone(pl.Id, alem, MesaDoEnma(alem));
	}

	/// <summary>
	/// ============================ A ALMA NAO FICA ENTRE OS VIVOS SEM O PASSE (dono, 2026-10-23) ============================
	/// O laco de estado do DM (`Stats.dm:275-292`): `if(dead) if(Planet && Planet!="Afterlife" ...)` ... `else if(!KeepsBody)` --
	/// *"[src] cannot exist outside of the Afterlife."* -- e o `loc=locate(187,104,6)` na hora. Faltava aqui: quem ja viajou e era
	/// tirado do Outro Mundo por outro caminho (o Trazer e o Trazer todos do admin; e toda porta que move sem perguntar `dead`, como
	/// o ponto do Chrono e a soltura do selo pro berco) ficava entre os vivos como CADAVER -- deitado, sem andar, sem curar e com o
	/// relogio da morte trancado pelo `IrProAlem` --, ou seja no chao pra sempre, com a vida cheia da chegada. O dono escolheu a
	/// regra do DM: a alma volta pra mesa do Enma, por qualquer caminho.
	///
	/// QUEM FICA: o morto de pe por direito (`MortoDePe`: o Outro Mundo, a mente, o passe, a passagem de 5 s); o cadaver que ainda
	/// nao viajou (o relogio dele o leva); o `Keep_Body` (o corpo fica de proposito, ver `PassoDaMorte`); e o passageiro de uma fusao
	/// (o bolso do selo nao e lugar de morto, e a fusao o devolve).
	/// ======================================================================================================================
	/// </summary>
	private void PuxarAAlmaPerdida(ServerPlayer pl)
	{
		if (AlmaPerdidaFicaDeTeste || !pl.Ficha.dead || !pl.MorteJaViajou || pl.MortoDePe || pl.Ficha.KeepsBody || EstaFundido(pl.Id))
			return;
		Avisar(pl, "a sua alma não pode existir fora do Outro Mundo -- ela é puxada de volta pra mesa dele.");
		DevolverAMesaDoEnma(pl);
		MandarFicha(pl);
		Persistir(pl);
		GD.Print($"[server] {pl.Name}: morto fora do Outro Mundo sem passe -- de volta a mesa do Enma");
	}
}
