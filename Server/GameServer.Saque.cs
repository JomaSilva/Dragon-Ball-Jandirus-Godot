using Godot;
using Jandirus.Core.Items;
using Jandirus.Net;
using LiteNetLib;

namespace Jandirus.Server;

/// <summary>
/// O SAQUE DE QUEM ESTA NOCAUTEADO -- o encanamento do <see cref="Saque"/> (a regra e o que o original faz
/// estao la). Item 9b do playtest de 2026-10-10.
///
/// UM VERBO, DUAS PERGUNTAS, pelo canal de verbos que ja existia (`C2S.Verbo`):
///   * `saquear` (sem argumento) -- "o que da pra levar de quem esta caido aqui?". O servidor responde com a
///     lista (`S2C.Saque`), e o menu da tecla E do cliente a desenha;
///   * `saquear &lt;item&gt;` -- "levo este". O servidor confere TUDO de novo (o caido ainda esta caido e ao
///     alcance, o item ainda esta com ele e fora de uso, cabe na mochila do ladrao) e so entao troca de mao.
///
/// NADA E DECIDIDO NO CLIENTE: a lista que ele mostra e uma foto, e o clique num item que ja saiu so rende um
/// aviso e a lista nova.
///
/// O NPC CAI NA MESMA REGRA -- e nao tem o que levar NA MOCHILA: nenhum molde deste port nasce com item nela. Dar
/// inventario a NPC e um sistema de loot, e o pedido manda perguntar antes de criar um.
///
/// (2026-10-12) O QUE ELE TEM E A ROUPA DO CORPO, e ela passou a sair -- de NPC e de jogador, armadura inclusive.
/// Ver `Saque.PecasQueDaPraLevar` (a regra) e o ramo `EhDoCorpo` do <see cref="Saquear"/> (a troca de mao).
/// </summary>
public sealed partial class GameServer
{
	private bool ComandoDeSaque(ServerPlayer pl, string cmd, string arg)
	{
		if (cmd != Saque.Verbo) return false;
		// (v0.2.1) A TELA DE UM DEPOSITO E A MESMA, e o clique nela manda o mesmo verbo: com um bau aberto, o item sai
		// DELE. Ver `TirarDoDepositoAberto`.
		if (TirarDoDepositoAberto(pl, arg.Trim())) return true;
		Saquear(pl, arg.Trim());
		return true;
	}

	/// <summary>
	/// `M.KO` e mais nada (`Grabbing.dm:4`) -- nocauteado e VIVO. O cadaver tem o menu dele (enterrar), e o
	/// corpo largado carrega a ficha de alguem que esta noutro lugar (na mente, no leme): e a mesma fronteira
	/// da absorcao do Majin.
	///
	/// A CARCACA DE UM BICHO E A SEGUNDA COISA QUE SE REVISTA (2026-10-10: *"ao matar eles vc pode lootear eles
	/// e pegar carne"*). Ela e cadaver, e entra por aqui e nao pelo menu de enterrar: a carne esta na mochila
	/// dela, e sai pelo mesmo verbo, um pedaco por vez. Ver `AnimalVirouCarcaca` (`GameServer.Animais.cs`).
	/// </summary>
	// (2026-10-16) O MORTO DE PE NOCAUTEADO SE REVISTA -- a alma do alem (e o jogador morto la). O dono: *"n ta dando pra revistar
	// npcs mortos quando vc nocauteia eles, diz q n tem ninguem no alcance"*. Era o `!dead` cru; o cadaver continua de fora.
	// (2026-12-24, o pedido 483) E O HOSPEDE DO NEO TUFFLE NAO: caido dentro dele, era sempre o mais perto, e o Tuffle abria a mochila de quem dirigia.
	private bool PodeSerSaqueado(ServerPlayer o) =>
		o.Combate != null && !HospedeEscondido(o)
		&& (EhCarcaca(o) || (o.Ficha.KO && !MortoCaido(o) && !o.ECadaver && o.DonoDoCorpoLargado == 0));

	/// <summary>
	/// O CAIDO MAIS PERTO, dentro do alcance da tecla E -- a mesma caixa que o cliente usa pra oferecer o
	/// gesto (`MenuDeInteracao`) e que o cadaver ja usava (<see cref="CadaverPerto"/>): as duas pontas tem que
	/// concordar sobre "ao alcance", senao o menu abre e o verbo falha.
	/// </summary>
	private ServerPlayer? CaidoPerto(ServerPlayer pl)
	{
		ServerPlayer? melhor = null;
		float melhorDist = float.MaxValue;

		foreach (ServerPlayer c in ZoneList(pl.Zone.Hash))
		{
			if (c == pl || !PodeSerSaqueado(c)) continue;
			if (Math.Abs(c.Pos.X - pl.Pos.X) > Jandirus.Core.Tech.Interacoes.Alcance
				|| Math.Abs(c.Pos.Y - pl.Pos.Y) > Jandirus.Core.Tech.Interacoes.Alcance) continue;

			float d = (c.Pos - pl.Pos).LengthSquared;
			if (d >= melhorDist) continue;
			melhorDist = d;
			melhor = c;
		}
		return melhor;
	}

	/// <summary>
	/// O que da pra levar deste corpo agora: a mochila dele, menos o que esta em uso -- e, depois dela, a ROUPA DO
	/// CORPO (dono, 2026-10-12), uma linha marcada por peca.
	///
	/// A ROUPA SO ENTRA QUANDO O QUE O MUNDO VE E O GUARDA-ROUPA DELE: fundido ou disfarcado o corpo veste outra
	/// coisa por cima (`PodeMexerNaRoupa`), e despir a peca de verdade por baixo seria levar o que ninguem ve. A
	/// carcaca de bicho nao veste nada.
	/// </summary>
	private List<Pilha> OQueDaPraLevarDe(ServerPlayer alvo)
	{
		List<Pilha> leva = Saque.OQueDaPraLevar(alvo.Mochila,
												scouterLigado: (alvo.PoderesConcedidos & Protocol.Poder.Scouter) != 0,
												pesoVestido: alvo.Ficha.Weighted > 0 ? alvo.Ficha.pesoVestido : "");
		if (!EhCarcaca(alvo) && PodeMexerNaRoupa(alvo, out _)) leva.AddRange(Saque.PecasQueDaPraLevar(alvo.Visual.Roupa));
		return leva;
	}

	/// <summary>O nome de uma linha do saque -- a do corpo e a peca que ela vira na mochila.</summary>
	private static string NomeDoItemDeSaque(string id)
	{
		Saque.EhDoCorpo(id, out string peca);
		return CatalogoDeItens.Get(peca)?.Nome ?? peca;
	}

	private void Saquear(ServerPlayer pl, string item)
	{
		// QUEM SAQUEIA ESTA DE PE E E DONO DE SI: `!KO && canfight && !Apeshit` (`Grabbing.dm:4`).
		if (pl.Ficha.KO || EhCadaver(pl)) { Avisar(pl, "caído, você não revista ninguém."); return; }
		if (SemAsRedeas(pl)) { Avisar(pl, "a fera não revista bolsos."); return; }
		// DENTRO DE UMA MENTE NADA E REAL -- e a mochila de quem esta la e a de verdade. Sem esta linha um
		// treino na mente de alguem seria um jeito de levar os itens dele pra fora.
		if (NaMente(pl)) { Avisar(pl, "aqui dentro nada é real: não há o que levar."); return; }

		ServerPlayer? alvo = CaidoPerto(pl);
		// (2026-10-27) nem saque entre personagens do mesmo IP (o pedido 110) -- ver `GameServer.MesmoIp.cs`
		if (alvo != null && MesmoIp(pl, alvo)) { Avisar(pl, FraseDoMesmoIp); return; }
		if (alvo == null)
		{
			Avisar(pl, "não há ninguém nocauteado ao seu alcance.");
			// A TELA DA MOCHILA DELE FECHA (2026-10-13): ele acordou, ou quem revistava se afastou. Sem isto a tela
			// ficava aberta numa foto de mochila que nao esta mais ao alcance.
			MandarSaqueFechado(pl);
			return;
		}

		List<Pilha> leva = OQueDaPraLevarDe(alvo);

		// SEM ITEM: e a pergunta. A lista vai mesmo vazia -- o menu diz "nada" em vez de nao abrir.
		if (item.Length == 0)
		{
			MandarSaque(pl, alvo, leva);
			return;
		}

		long agora = NowMs();
		if (agora < pl.ProximoSaqueMs)
		{
			// CLIQUE EM CIMA DE CLIQUE: o respiro do `Saque.SegundosEntreSaques`. A lista volta junto -- o menu
			// do cliente fecha a cada escolha, e sem ela ele ficaria fechado sem ter levado nada.
			Avisar(pl, "um de cada vez.");
			MandarSaque(pl, alvo, leva);
			return;
		}

		// A CARTEIRA DO CAIDO (dono, 2026-10-13) nao e item da lista: tem as duas linhas dela. Ver `RoubarACarteira`.
		if (item is Saque.Zeni or Saque.Recursos)
		{
			RoubarACarteira(pl, alvo, item == Saque.Recursos, leva);
			return;
		}

		if (!leva.Exists(p => p.Id == item))
		{
			Avisar(pl, "isso não está mais com ele.");
			MandarSaque(pl, alvo, leva);
			return;
		}

		// A PECA DO CORPO sai da APARENCIA do caido e nao da mochila dele -- ver `Saque.NoCorpo`. O que cai na
		// mochila de quem leva e a peca guardada de sempre (`Roupa|...`, ou `Armadura|...` se a folha for de armadura).
		bool doCorpo = Saque.EhDoCorpo(item, out string guardada);
		int vestida = doCorpo ? alvo.Visual.Roupa.FindIndex(p => RoupaGuardada.De(p).Id == guardada) : -1;
		if (doCorpo && vestida < 0)
		{
			Avisar(pl, "isso não está mais com ele.");
			MandarSaque(pl, alvo, OQueDaPraLevarDe(alvo));
			return;
		}

		// PRIMEIRO CABE, DEPOIS SAI: guardar antes de tirar e o que impede o item de sumir no ar quando a
		// mochila do ladrao esta cheia.
		if (pl.Mochila.Guardar(guardada, 1) > 0)
		{
			Avisar(pl, $"sua mochila está cheia ({Inventario.Slots} espaços).");
			return;
		}
		string nome = NomeDoItemDeSaque(item);
		if (doCorpo)
		{
			alvo.Visual.Roupa.RemoveAt(vestida);
			ReapresentarAparencia(alvo);   // o mundo ve o corpo sem a peca -- e a fileira "vestindo" do caido anda junto
		}
		else alvo.Mochila.Tirar(item, 1);
		pl.ProximoSaqueMs = agora + (long)(Saque.SegundosEntreSaques * 1000);

		MandarMochila(pl);
		MandarMochila(alvo);

		// TODO MUNDO A VISTA FICA SABENDO: `to_chat(view(usr), "[usr] steals [item] from [M]!")` (`:23`).
		// (Da carcaca de um bicho nao se "rouba": tira-se a carne. E a roupa do corpo se TIRA -- todo mundo ve o caido ficar sem ela.)
		Falar(pl, Protocol.Fala.Emote, EhCarcaca(alvo) ? $"tira {nome} do {NomeVisivel(alvo)}."
									 : doCorpo ? $"tira {nome} do corpo de {NomeVisivel(alvo)} e leva!"
									 : $"rouba {nome} de {NomeVisivel(alvo)}!");
		GD.Print($"[server] {pl.Name} SAQUEOU {nome} de {alvo.Name}{(doCorpo ? " (do corpo)" : "")}");

		// A CARCACA QUE ESVAZIOU SOME NA HORA, e sem lista nova: nao ha mais o que revistar ali.
		// (2026-12-05, o pedido 293) ...E A TELA DE QUEM TIROU A ULTIMA CARNE FECHA. O dono: *"quando vc pega a ultima carne o jogo ainda diz
		// q tem carne e ao clicar ... fala q n tem corpo perto e o menu fecha"*. Sem lista nova a tela ficava na foto de antes (a ultima
		// carne ainda la), e o clique nela caia no `alvo == null` la em cima: o aviso de ninguem nocauteado e so entao o fechamento.
		if (EhCarcaca(alvo) && alvo.Mochila.Ocupados == 0) { DesfazerOCadaver(alvo); if (!SaqueVazioNaoFechaDeTeste) MandarSaqueFechado(pl); return; }

		MandarSaque(pl, alvo, OQueDaPraLevarDe(alvo));
	}

	/// <summary>O que da pra roubar da carteira deste caido agora. Ver `Saque.CarteiraQueDaPraLevar`.</summary>
	private (double Zeni, double Recursos) CarteiraDoCaido(ServerPlayer alvo) =>
		Saque.CarteiraQueDaPraLevar(alvo.Ficha.Zeni, alvo.Ficha.Recursos, EhCarcaca(alvo));

	/// <summary>
	/// LEVA A CARTEIRA DO CAIDO -- o ramo "Zenni" do `Steal()` (`Grabbing.dm:25-28`), que no original nunca disparou
	/// (ver o cabecalho do `Saque`): **tudo de uma vez**, e todo mundo a vista fica sabendo, com a quantia
	/// (`"[src] steals [M]'s zenni! ([M.zenni]z)"`). O recurso e o mesmo gesto com o outro saldo.
	/// </summary>
	private void RoubarACarteira(ServerPlayer pl, ServerPlayer alvo, bool recursos, List<Pilha> leva)
	{
		(double zeni, double recs) = CarteiraDoCaido(alvo);
		double quanto = recursos ? recs : zeni;
		if (quanto < 1)
		{
			Avisar(pl, recursos ? "ele não carrega recursos." : "ele não carrega zeni.");
			MandarSaque(pl, alvo, leva);
			return;
		}

		if (recursos)
		{
			alvo.Ficha.Recursos -= quanto;
			DarRecursos(pl, quanto);
		}
		else
		{
			alvo.Ficha.Zeni -= quanto;
			pl.Ficha.Zeni += quanto;
			MandarCarteira(pl);
		}
		MandarCarteira(alvo);
		pl.ProximoSaqueMs = NowMs() + (long)(Saque.SegundosEntreSaques * 1000);

		TipoDeLargado tipo = recursos ? TipoDeLargado.Recursos : TipoDeLargado.Zeni;
		Falar(pl, Protocol.Fala.Emote, $"rouba {Chao.Nome(tipo, "", quanto)} de {NomeVisivel(alvo)}!");
		GD.Print($"[server] {pl.Name} ROUBOU {Chao.Nome(tipo, "", quanto)} de {alvo.Name}");
		MandarSaque(pl, alvo, OQueDaPraLevarDe(alvo));
	}

	/// <summary>DEFEITO INJETADO (bancada --diaganimais): tirar a ultima carne desfaz a carcaca SEM mandar a tela de quem tirou fechar,
	/// como ate 2026-12-05 (o pedido 293). Desligado no jogo.</summary>
	internal bool SaqueVazioNaoFechaDeTeste;

	/// <summary>Manda a tela de revistar FECHAR: o `S2C.Saque` com o id zero. So pra quem tem tela.</summary>
	private static void MandarSaqueFechado(ServerPlayer pl)
	{
		if (pl.Peer == null) return;
		var w = Protocol.Begin(Protocol.S2C.Saque);
		w.Put(0);
		w.Put("");
		w.Put((byte)0);
		w.Put(0.0);
		w.Put(0.0);
		pl.Peer.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
	}

	/// <summary>
	/// A LISTA, pro ladrao e so pra ele (`S2C.Saque`): quem e o caido, o que da pra levar dele, e a carteira dele. A
	/// bancada a le pelo <see cref="EscutaDeSaque"/>, que recebe o mesmo que vai no fio (a carteira, pelo
	/// <see cref="CarteiraDoCaido"/>).
	/// </summary>
	private void MandarSaque(ServerPlayer pl, ServerPlayer alvo, List<Pilha> leva)
	{
		EscutaDeSaque?.Invoke(pl.Id, alvo.Id, leva);
		if (pl.Peer == null) return;

		var w = Protocol.Begin(Protocol.S2C.Saque);
		w.Put(alvo.Id);
		w.Put(NomeVisivel(alvo));
		w.Put((byte)Math.Min(leva.Count, Inventario.Slots));
		for (int i = 0; i < leva.Count && i < Inventario.Slots; i++)
		{
			w.Put(leva[i].Id);
			w.Put((ushort)Math.Clamp(leva[i].Quantidade, 0, ushort.MaxValue));
		}
		// A CARTEIRA DO CAIDO, no fim (2026-10-13): o que da pra roubar de cada saldo.
		(double zeni, double recursos) = CarteiraDoCaido(alvo);
		w.Put(zeni);
		w.Put(recursos);
		pl.Peer.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
	}

	/// <summary>ESPIA DE BANCADA -- nulo em jogo. Recebe (ladrao, caido, lista) de cada `S2C.Saque` montado.</summary>
	internal Action<int, int, List<Pilha>>? EscutaDeSaque;
}
