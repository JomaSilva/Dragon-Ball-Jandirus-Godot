using Godot;
using Jandirus.Core.Items;
using Jandirus.Core.Npc;
using Jandirus.Core.Races;
using Jandirus.Core.Stats;
using Jandirus.Core.Tech;
using Jandirus.Core.World;
using Jandirus.Net;

namespace Jandirus.Server;

/// <summary>
/// (2026-10-21) A AMIZADE COM OS HABITANTES -- o presente, o treino e o recrutamento, pela tecla E. A regra pura (o medidor, o valor de
/// cada presente, o retorno decrescente, quem entra) mora em `Core/Npc/Amizade.cs`; o aliado que sai daqui, em `GameServer.Aliados.cs`.
///
/// ============================ O MENU E, PELO MESMO CANAL DO BILLS E DO GURU ============================
/// O habitante e um CORPO, e nao uma obra: o apontador de 5 Hz (`ApontarODivinoPerto`) o aponta pelo `S2C.DivinoPerto` depois do Whis,
/// do Bills e do Guru, com um dos tres menus (`Amizade.TipoDoHabitante`, `TipoDoAmigo` com o "Recrutar", `TipoEmTreino` com a saida).
/// Quem diz qual e o servidor -- o laco e dele --, e cada verbo confere de novo, na hora, quem esta ao alcance.
///
/// ============================ O TREINO E O MOLDE DO TREINO COM O BILLS E O WHIS ============================
/// No lugar, com o corpo do proprio habitante (o ramo `GuiarOTreinoDeAmizade` do `TicarUmCorpo` lhe da a presa e cala os especiais,
/// como o spar entre habitantes); o golpe letal de quem treina fica desligado; quem se mete encerra; quem cai e posto de pe; os dois ganham
/// uns segundos sem poder ser atingidos no fim; e a queda nao e derrota (`AoPerderALuta` sai pelo `TreinoDeAmizadeEntre`, como sai pelo
/// `TreinoDivinoEntre`). O que e daqui: acaba na METADE da vida de um dos dois (ou em um minuto), e o habitante recusa o poder desigual --
/// menos o MAIS FORTE, que (2026-12-08, o pedido 315) pergunta se segura o proprio poder: igual ao de quem pede, ou o dobro dele.
/// </summary>
public sealed partial class GameServer
{
	// =====================================================================
	// 1. O LACO -- por habitante e por personagem, so na memoria
	// =====================================================================
	/// <summary>
	/// Os lacos: id do corpo do habitante -> assinatura do personagem -> o laco. SO MEMORIA, e de proposito: ver `LacoDeAmizade`. O que
	/// morre ou sai do mundo e podado a 1 Hz (`PodarAsAmizades`); quem bate de verdade perde o seu na hora (`AmizadeAoApanhar`).
	/// </summary>
	private readonly Dictionary<int, Dictionary<string, LacoDeAmizade>> _amizades = [];

	private LacoDeAmizade? LacoDe(ServerPlayer npc, ServerPlayer pl) =>
		pl.Assinatura.Length > 0 && _amizades.TryGetValue(npc.Id, out Dictionary<string, LacoDeAmizade>? lacos)
		&& lacos.TryGetValue(pl.Assinatura, out LacoDeAmizade? l) ? l : null;

	/// <summary>O laco deste par, criado se nao havia. Nulo pra quem nao tem assinatura (corpo sem conta nao e lembrado por ninguem).</summary>
	private LacoDeAmizade? LacoNovo(ServerPlayer npc, ServerPlayer pl)
	{
		if (pl.Assinatura.Length == 0) return null;
		if (!_amizades.TryGetValue(npc.Id, out Dictionary<string, LacoDeAmizade>? lacos))
			_amizades[npc.Id] = lacos = new Dictionary<string, LacoDeAmizade>(StringComparer.Ordinal);
		if (!lacos.TryGetValue(pl.Assinatura, out LacoDeAmizade? l)) lacos[pl.Assinatura] = l = new LacoDeAmizade();
		return l;
	}

	/// <summary>
	/// ESTE CORPO E UM HABITANTE COM QUEM SE FAZ AMIZADE? Do mundo (molde, sem dono), pacifico, de um molde que entra
	/// (`Amizade.MoldeRecrutavel`: so o comum), vivo, sem posse, sem ser copia de ninguem -- e ainda nao e aliado de alguem, nem (2026-12-08,
	/// pedido 320) o rival de alguem: o corpo do rival tem o menu dele (`GameServer.Rival.cs`), sem presente, sem recrutar.
	/// </summary>
	private bool HabitanteDeAmizade(ServerPlayer o) => MoradorDisponivel(o) && !EhDoPovoDaCidade(o);

	// (2026-12-15, o pedido 398) O molde da cidade copia o cidadao, mas tem id proprio para cada mundo.
	private bool MoradorDisponivel(ServerPlayer o) =>
		EhNpcDoMundo(o) && o.Papel is { Pacifico: true } papel && (Amizade.MoldeRecrutavel(papel.Molde.Id) || EhDoPovoDaCidade(o))
		&& o.CerebroDaPosse == null && o.DonoDoClone == 0 && !o.Ficha.dead && !_companheiros.ContainsKey(o.Id)
		&& !_corposDosRivais.ContainsKey(o.Id);

	/// <summary>O habitante que a tecla E deste jogador alcanca agora: o mais perto, de pe, na caixa de dois tiles por eixo.</summary>
	private ServerPlayer? HabitanteDaConversa(ServerPlayer pl)
	{
		ServerPlayer? melhor = null;
		float perto = float.MaxValue;
		foreach (ServerPlayer o in ZoneList(pl.Zone.Hash))
		{
			if (o == pl || o.Ficha.KO || !AoAlcanceDaTeclaE(pl, o) || !MoradorDisponivel(o)) continue;
			float d = (o.Pos - pl.Pos).LengthSquared;
			if (d >= perto) continue;
			perto = d;
			melhor = o;
		}
		return melhor;
	}

	/// <summary>DEFEITO INJETADO (bancada `--aliadosteste`): o apontador nao enxerga o habitante -- a tecla E perto dele nao abre nada.</summary>
	internal static bool HabitanteSemMenuDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (bancada `--aliadosteste`): o clique no menu aberto nao da a folga de um passo. O habitante que
	/// andou entre o menu abrir e o botao chega "nao ha ninguem ao lado".
	/// </summary>
	internal static bool MenuAbertoSemFolgaDeTeste;

	/// <summary>
	/// Quem o clique da tecla E acha. Primeiro o que esta no alcance de sempre. Se ninguem, o corpo que o apontador
	/// mostrou, ainda dentro da <see cref="Amizade.FolgaDoMenuAberto"/>: o menu ja estava aberto e ele deu um passo.
	/// </summary>
	private ServerPlayer? MoradorDoClique(ServerPlayer pl)
	{
		if (HabitanteDaConversa(pl) is { } perto) return perto;
		if (MenuAbertoSemFolgaDeTeste) return null;
		if (!_divinoApontado.TryGetValue(pl.Id, out (ServerPlayer Quem, int Corpo, string Tipo) visto)
			|| !ReferenceEquals(visto.Quem, pl)) return null;
		if (!MenuDeMorador(visto.Tipo)) return null;
		if (!_players.TryGetValue(visto.Corpo, out ServerPlayer? npc) || npc.Ficha.KO || !MoradorDisponivel(npc)) return null;
		float folga = Interacoes.Alcance + Amizade.FolgaDoMenuAberto;
		return npc.Zone.Hash == pl.Zone.Hash
			&& Math.Abs(npc.Pos.X - pl.Pos.X) <= folga
			&& Math.Abs(npc.Pos.Y - pl.Pos.Y) <= folga ? npc : null;
	}

	// (2026-12-15, o pedido 398) Presente, recrutamento e rivalidade ainda exigem o habitante de amizade, inclusive pelo verbo direto.
	private ServerPlayer? HabitanteDoClique(ServerPlayer pl) =>
		MoradorDoClique(pl) is { } npc && !EhDoPovoDaCidade(npc) ? npc : null;

	private static bool MenuDeMorador(string tipo) => tipo is Amizade.TipoDoHabitante or Amizade.TipoDoAmigo or Amizade.TipoDoPovo;

	// (2026-12-15, o pedido 387) No clique ainda precisa ser dele, de pe e ao alcance. A folga e so pro corpo que o menu mostrou.
	private ServerPlayer? CompanheiroDoTreino(ServerPlayer pl, bool clique)
	{
		if (pl.Ficha.Weighted <= 0 || _companheiros.Count == 0) return null;
		int visto = 0;
		if (clique && _divinoApontado.TryGetValue(pl.Id, out var menu) && ReferenceEquals(menu.Quem, pl)
			&& menu.Tipo == Amizade.TipoDoCompanheiro) visto = menu.Corpo;
		ServerPlayer? perto = null;
		float menor = float.MaxValue;
		foreach ((int id, CompanheiroSolto solto) in _companheiros)
		{
			if (solto.Dono != pl.Id || (visto != 0 && id != visto)) continue;
			if (!_players.TryGetValue(id, out ServerPlayer? corpo) || corpo.Ficha.dead || corpo.Ficha.KO || corpo.Zone.Hash != pl.Zone.Hash) continue;
			Vec2 delta = corpo.Pos - pl.Pos;
			float alcance = Interacoes.Alcance + (visto == 0 ? 0 : Amizade.FolgaDoMenuAberto);
			if (Math.Abs(delta.X) > alcance || Math.Abs(delta.Y) > alcance || delta.LengthSquared >= menor) continue;
			menor = delta.LengthSquared;
			perto = corpo;
		}
		return perto;
	}

	/// <summary>
	/// O QUE O APONTADOR DA TECLA E OFERECE DESTE LADO (`ApontarODivinoPerto`): no meio de um treino, a SAIDA, a qualquer distancia (o
	/// parceiro tambem luta de longe -- o argumento da saida do treino com o Bills); fora dele, o habitante ao alcance, com o menu do laco --
	/// e (2026-12-08, pedido 320) antes dele o SEU rival ao alcance, com o menu do rival (a luta e o fim).
	/// </summary>
	private (int Corpo, string Tipo, string Nome) HabitanteAoAlcance(ServerPlayer pl)
	{
		if (TreinoDeAmizadeDe(pl) is { } t) return (t.Npc.Id, Amizade.TipoEmTreino, t.Npc.Name);
		// (2026-12-15, o pedido 387) Se os dois seguem o dono, ele escolhe o mais proximo. O empate continua com o rival.
		ServerPlayer? parceiro = CompanheiroDoTreino(pl, clique: false);
		if (RivalDaConversa(pl) is { } rival && (parceiro == null || (rival.Pos - pl.Pos).LengthSquared <= (parceiro.Pos - pl.Pos).LengthSquared))
			return (rival.Id, Rivalidade.TipoDoRival, rival.Name);
		// (2026-12-09, o pedido 354) O KAIOSHIN DO MUNDO ao alcance, com o menu dele (a lingua) -- antes do habitante, como no clique
		// (`NpcQueEnsinaDoClique`, `GameServer.Linguas.cs`).
		if (KaioshinDaConversa(pl) is { } kaio) return (kaio.Id, Jandirus.Core.Races.Linguas.TipoDoKaioshin, kaio.Name);
		ServerPlayer? npc = HabitanteSemMenuDeTeste ? null : HabitanteDaConversa(pl);
		if (parceiro != null && (npc == null || (parceiro.Pos - pl.Pos).LengthSquared < (npc.Pos - pl.Pos).LengthSquared))
			return (parceiro.Id, Amizade.TipoDoCompanheiro, parceiro.Name);
		if (npc == null) return (0, "", "");
		if (EhDoPovoDaCidade(npc)) return (npc.Id, Amizade.TipoDoPovo, npc.Name);
		return (npc.Id, Amizade.Cheio(LacoDe(npc, pl)) ? Amizade.TipoDoAmigo : Amizade.TipoDoHabitante, npc.Name);
	}

	/// <summary>Por que este personagem nao conversa com ninguem agora (nulo = conversa).</summary>
	private string? PorQueNaoConversa(ServerPlayer pl)
	{
		if (pl.Ficha.KO || CaidoPelaMorte(pl)) return "caído, você não conversa com ninguém.";
		if (SemAsRedeas(pl)) return "este corpo não está sob o seu comando.";
		if (NaMente(pl)) return "aqui dentro nada é real: não há com quem fazer amizade.";
		if (pl.CorpoDaPosse != null) return "você está no corpo de outra pessoa: ninguém aqui conhece você.";
		if (pl.Assinatura.Length == 0) return "este corpo não tem identidade própria.";
		return null;
	}

	// =====================================================================
	// 2. OS VERBOS -- os da tecla E (amizade_*) e os da aba Allies (aliado_*)
	// =====================================================================
	/// <summary>
	/// O canal da amizade e dos aliados. Devolve `true` quando o comando era deste canal -- inclusive quando foi RECUSADO (senao o funil
	/// segue e o jogador le "comando desconhecido" depois de ja ter lido o porque).
	/// </summary>
	private bool ComandoDeAliados(ServerPlayer pl, string cmd, string arg)
	{
		switch (cmd)
		{
			case Amizade.VerboPresente: DarPresente(pl, arg); return true;
			case Amizade.VerboTreinar: PedirOTreinoDeAmizade(pl, arg); return true;
			case Amizade.VerboComCompanheiro:
				if (CompanheiroDoTreino(pl, clique: true) is { } parceiro) PedirOTreinoDeAmizade(pl, "", parceiro);
				else Avisar(pl, "vista os pesos e chegue perto do seu companheiro pra treinar.");
				return true;
			case Amizade.VerboParar:
				if (TreinoDeAmizadeDe(pl) is { } t) EncerrarOTreinoDeAmizade(t, FimDoTreinoDeAmizade.Parou);
				else Avisar(pl, "você não está treinando com ninguém.");
				return true;
			case Amizade.VerboRecrutar: Recrutar(pl); return true;
			// (2026-12-08, pedido 320) o rival: tornar (o menu do amigo), a luta e o fim (o menu do rival) -- ver `GameServer.Rival.cs`
			case Rivalidade.VerboTornar: TornarRival(pl); return true;
			case Rivalidade.VerboTreinar: TreinarComORival(pl); return true;
			case Rivalidade.VerboDesfazer: DesfazerARivalidade(pl); return true;
			// (2026-12-12, o pedido 366) o cartao do rival na aba Allies: seguir, voltar pra casa e ajudar no alvo -- ver `GameServer.Rival.cs`
			case Rivalidade.VerboSeguir: SeguirORival(pl); return true;
			case Rivalidade.VerboCasa: MandarORivalPraCasa(pl); return true;
			case Rivalidade.VerboAjudar: PedirAAjudaDoRival(pl); return true;
			default: return OrdemAoAliado(pl, cmd, arg);
		}
	}

	// =====================================================================
	// 3. O PRESENTE
	// =====================================================================
	/// <summary>Um item da mochila que da pra dar, o que ele vale e o rotulo do botao ("Maçã (+3)").</summary>
	private readonly record struct PresenteNaMochila(string Id, ItemDef Def, double Valor, string Rotulo);

	/// <summary>
	/// O QUE ESTE PERSONAGEM PODE DAR, uma linha por item (pilhas iguais nao repetem), com o que cada um renderia AGORA (o retorno
	/// decrescente do dia ja contado) no rotulo -- e o rotulo que a pagina de escolhas mostra e devolve como argumento.
	/// </summary>
	private List<PresenteNaMochila> PresentesDe(ServerPlayer pl, LacoDeAmizade? l)
	{
		int hoje = l == null || l.Dia != DiaDoMundo ? 0 : l.PresentesHoje;
		var lista = new List<PresenteNaMochila>();
		var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (Pilha p in pl.Mochila.Pilhas)
		{
			if (p.Quantidade <= 0 || !vistos.Add(p.Id)) continue;
			ItemDef? def = CatalogoDeItens.Get(p.Id);
			double custo = CatalogoDeItens.Obras?.Get(p.Id)?.Custo ?? 0;
			if (def == null || !Amizade.DaPraDar(p.Id, def, custo)) continue;
			double valor = Amizade.ValorDoPresente(p.Id, def, custo);
			lista.Add(new PresenteNaMochila(p.Id, def, valor, $"{def.Nome} (+{Amizade.Ganho(valor, hoje):0.#})"));
		}
		return lista;
	}

	/// <summary>
	/// "DAR PRESENTE" (`Forma.Lista`): sem argumento, a pergunta -- o servidor responde a lista do que da pra dar (`S2C.Escolhas`); com
	/// ela, o item escolhido sai da mochila e o laco sobe pelo valor dele, com o retorno decrescente do dia.
	/// </summary>
	private void DarPresente(ServerPlayer pl, string arg)
	{
		string? recusa = PorQueNaoConversa(pl);
		ServerPlayer? npc = recusa == null ? HabitanteDoClique(pl) : null;
		if (npc == null)
		{
			Avisar(pl, recusa ?? "não há nenhum habitante ao seu lado pra receber um presente.");
			if (arg.Length == 0) MandarEscolhas(pl, Amizade.VerboPresente, []);   // a pagina nao fica "consultando..." pra sempre
			return;
		}
		LacoDeAmizade? laco = LacoDe(npc, pl);
		List<PresenteNaMochila> presentes = PresentesDe(pl, laco);
		if (arg.Length == 0)
		{
			MandarEscolhas(pl, Amizade.VerboPresente, presentes.Select(x => x.Rotulo));
			if (presentes.Count == 0) Avisar(pl, "nada na sua mochila serve de presente: comida, Senzu e o que tem preço de fábrica servem.");
			return;
		}

		// PELO ROTULO, e se o retorno do dia mudou entre a lista e o clique (outro presente no meio), pelo nome antes do "(+".
		PresenteNaMochila? escolhido = null;
		foreach (PresenteNaMochila x in presentes) if (x.Rotulo == arg) { escolhido = x; break; }
		if (escolhido == null)
			foreach (PresenteNaMochila x in presentes) if (arg.StartsWith(x.Def.Nome + " (+", StringComparison.Ordinal)) { escolhido = x; break; }
		if (escolhido is not { } dado) { Avisar(pl, "esse item não está na sua mochila (ou não é coisa que se dê de presente)."); return; }
		if (TreinoDeAmizadeDe(npc) != null) { Avisar(pl, $"{npc.Name} está no meio de um treino: espere acabar."); return; }

		if (pl.Mochila.Tirar(dado.Id) <= 0) { Avisar(pl, "esse item não está na sua mochila."); return; }
		MandarMochila(pl);

		LacoDeAmizade l = LacoNovo(npc, pl)!;
		Amizade.VirarODia(l, DiaDoMundo);
		bool estavaCheio = Amizade.Cheio(l);
		double ganho = Amizade.Somar(l, Amizade.Ganho(dado.Valor, l.PresentesHoje));
		l.PresentesHoje++;

		Falar(npc, Protocol.Fala.Diz, Sortear(dado.Valor >= Amizade.PresenteGrande ? Amizade.FalasDoPresenteGrande : Amizade.FalasDoPresente));
		Avisar(pl, $"{npc.Name} aceita: {dado.Def.Nome}. Amizade {l.Pontos:0}/{Amizade.Cheia:0} (+{ganho:0.#}).");
		if (!estavaCheio && Amizade.Cheio(l)) AvisarQueConfia(pl, npc);
		GD.Print($"[server] amizade: {pl.Name} deu {dado.Id} a {npc.Name} -> {l.Pontos:0.#} (+{ganho:0.##})");
		MandarAliados(pl);
	}

	/// <summary>O laco acabou de encher: a frase que ensina o resto.</summary>
	private void AvisarQueConfia(ServerPlayer pl, ServerPlayer npc)
	{
		Avisar(pl, $"{npc.Name} confia em você agora: dá pra recrutá-lo (tecla E perto dele: \"{Amizade.RotuloRecrutar}\").");
		// O apontador da tecla E so sai de 5 em 5 Hz, e o menu aberto congela o tipo antigo. Sem isto, com o laco
		// acabando de encher, o E ainda mostra "Dar presente / Treinar" e o Recrutar nao aparece.
		ApontarODivinoPerto();
	}

	// =====================================================================
	// 4. O TREINO -- o molde do treino com o Bills e o Whis
	// =====================================================================
	/// <summary>Como um treino de amizade acabou. Os tres primeiros sao o fim que vale amizade.</summary>
	internal enum FimDoTreinoDeAmizade : byte { Tempo, JogadorCedeu, HabitanteCedeu, Parou, Saiu, Sumiu, Intrometido }

	/// <summary>Um treino em curso: quem, ate quando (relogio dos aliados), e o golpe letal de quem pediu, devolvido no fim.</summary>
	private sealed class TreinoDeAmizade
	{
		public required ServerPlayer Jogador, Npc;
		public double Ate;
		public bool LetalAntes;
		public bool ComCompanheiro, LetalDoCompanheiro;
		/// <summary>(2026-10-27, o pedido 124b) Desde quando (relogio dos aliados) os dois estao longe demais; -1 = perto.</summary>
		public double LongeDesde = -1;
		/// <summary>
		/// (2026-12-08, o pedido 315) O PODER QUE O HABITANTE SEGURA, em poder expresso, um numero fixo desde o comeco (0 = ele luta com o que
		/// tem); e a barra dele de antes do treino, que volta em todo fim (`EncerrarOTreinoDeAmizade`).
		/// </summary>
		public double Alvo, BarraAntes = PoderEmUso.Cheio;
		// (2026-12-15, o pedido 399) So para a recompensa deste treino se a trava atingiu o jogador.
		public Fighter.CargaDeTreino? CargaNaQueda;
	}

	/// <summary>Os treinos em curso, pelo id do HABITANTE (o ramo dele no `TicarUmCorpo` pergunta por aqui).</summary>
	private readonly Dictionary<int, TreinoDeAmizade> _treinosDeAmizade = [];

	/// <summary>O relogio dos treinos e da volta de 1 Hz, em segundos de servidor (anda no `TickDosAliados`).</summary>
	private double _relogioDosAliados;

	/// <summary>Ate quando (relogio dos aliados) o par que acabou de treinar ainda esta no folego do fim: o golpe atrasado nao e agressao.</summary>
	private readonly Dictionary<(int Jogador, int Npc), double> _folegoDoTreino = [];

	/// <summary>O treino em que este corpo (jogador ou habitante) esta, se algum.</summary>
	private TreinoDeAmizade? TreinoDeAmizadeDe(ServerPlayer quem)
	{
		if (_treinosDeAmizade.TryGetValue(quem.Id, out TreinoDeAmizade? comoHabitante) && ReferenceEquals(comoHabitante.Npc, quem)) return comoHabitante;
		foreach (TreinoDeAmizade t in _treinosDeAmizade.Values) if (ReferenceEquals(t.Jogador, quem)) return t;
		return null;
	}

	/// <summary>DEFEITO INJETADO (bancada `--aliadosteste`): a queda no treino volta a ser derrota -- Zenkai, luto e o resto do funil.</summary>
	internal static bool TreinoDeAmizadeEhDerrotaDeTeste;

	/// <summary>Os dois estao num treino de amizade (um com o outro)? Quem cai nele nao perdeu luta nenhuma -- ver `AoPerderALuta`.</summary>
	private bool TreinoDeAmizadeEntre(ServerPlayer a, ServerPlayer b)
	{
		if (TreinoDeAmizadeEhDerrotaDeTeste) return false;
		return Par(a, b) || Par(b, a);

		bool Par(ServerPlayer npc, ServerPlayer jogador) =>
			_treinosDeAmizade.TryGetValue(npc.Id, out TreinoDeAmizade? t) && ReferenceEquals(t.Npc, npc) && ReferenceEquals(t.Jogador, jogador);
	}

	/// <summary>DEFEITO INJETADO (bancada `--aliadosteste`): o habitante aceita treinar com qualquer poder -- o esmagado e o que esmaga.</summary>
	internal static bool TreinoSemMedoDeTeste;

	/// <summary>
	/// "TREINAR": o pedido. Confere quem pede, o habitante ao alcance, se ele esta livre e se o poder dos dois e parecido. (2026-12-08, o
	/// pedido 315) O habitante MAIS FORTE pergunta antes: `arg` vazio (o botao direto do menu) ou fora das duas opcoes e a pergunta; uma
	/// delas e a resposta, conferida de novo na hora do clique (ele pode nao ser mais o mais forte).
	/// (2026-12-15, o pedido 387) Rival e companheiro vem pelo proprio verbo. O mais forte iguala o dono com pesos sem a pergunta.
	/// </summary>
	private void PedirOTreinoDeAmizade(ServerPlayer pl, string arg, ServerPlayer? parceiro = null)
	{
		if (PorQueNaoConversa(pl) is { } recusa) { Avisar(pl, recusa); return; }
		if (TreinoDeAmizadeDe(pl) != null) { Avisar(pl, "você já está treinando com alguém."); return; }
		if (MestreDe(pl) != null) { Avisar(pl, "você já está no meio de uma luta com eles."); return; }
		if (EstaFundido(pl.Id) || pl.NomeDeFusao.Length > 0) { Avisar(pl, "desfaça a fusão antes: o treino é de um contra um."); return; }
		if (PrensadoPelaGravidade(pl)) { Avisar(pl, "você mal se aguenta de pé nesta gravidade: não há como treinar assim."); return; }
		if ((parceiro ?? MoradorDoClique(pl)) is not { } npc) { Avisar(pl, "não há nenhum habitante ao seu lado pra treinar."); return; }

		// O companheiro sem molde nao e um hostil. Quem decide se ja tem alvo e a ordem do dono.
		bool ocupado = _companheiros.TryGetValue(npc.Id, out CompanheiroSolto? solto) ? solto.Presa != 0 : PresaDoNpc(npc) != null;
		if (TreinoDeAmizadeDe(npc) != null || npc.Rotina is { Afazer: Jandirus.Core.Ai.Afazer.Sparring } || ocupado)
		{
			Falar(npc, Protocol.Fala.Diz, "Agora não, estou ocupado.");
			Avisar(pl, $"{npc.Name} está ocupado agora.");
			return;
		}

		// QUEM JA ESTA NA METADE DA VIDA NAO COMECA: o treino acabaria no primeiro tique, e pagaria amizade por um treino que nao houve.
		if (pl.Ficha.HP / 100.0 <= Amizade.VidaQueEncerraOTreino) { Avisar(pl, "você está ferido demais pra treinar: descanse antes."); return; }
		if (npc.Ficha.HP / 100.0 <= Amizade.VidaQueEncerraOTreino)
		{
			Falar(npc, Protocol.Fala.Diz, "Hoje não... ainda estou me recuperando.");
			Avisar(pl, $"{npc.Name} está ferido demais pra treinar agora.");
			return;
		}

		// A "INTELIGENCIA MINIMA" DO SPAR ENTRE HABITANTES (`Rotina.Convite`), com o limiar do `rotina.json`: ninguem treina com quem o
		// esmagaria, nem com quem ele esmagaria. Pelo poder EXPRESSO -- quem baixa o proprio poder (Power Down) consegue o treino.
		// (2026-12-08, o pedido 315) ...E O HABITANTE MAIS FORTE BAIXA O DELE. O dono: "outra coisa faca com q alguns npcs ao pedir pra
		// treinar via spar, caso eles sejam mais fortes eles podem abaixar o poder ai vai abrir um menu de opcoes perguntando se ele iguala a
		// voce ou se vc quer uma luta dificil (ele abaixa o proprio poder pra ficar 2x seu poder atual) e comeca o spar". Os "alguns" sao
		// todo habitante cuja passiva nao prende a barra em 100% (`SeguraOPoderNoTreino`). Sem a resposta, a pergunta: a fala dele e as duas
		// opcoes (`S2C.Escolhas`). Com ela, o poder que ele segura, um numero fixo: o de quem pede agora, ou o dobro dele -- sem passar do
		// poder inteiro do habitante (a barra nao passa de 100%). Igual ou mais fraco, como antes.
		double razao = RazaoDePoder(pl, npc);
		double barraAntes = npc.Ficha.powerMod, alvo = 0;
		string modo = "";
		// (2026-12-15, o pedido 387) O peso ja entrou no poder expresso. A barra do parceiro segura esse valor, inclusive abaixo
		// de 1%, sem gravar nada no BP do rival, do aliado ou da capsula. O cidadao continua perguntando se deve igualar ou dobrar.
		bool comPeso = pl.Ficha.Weighted > 0 && pl.Ficha.expressedBP > 0;
		bool maisForte = npc.Ficha.expressedBP > pl.Ficha.expressedBP;
		if (parceiro != null && comPeso && maisForte)
		{
			alvo = pl.Ficha.expressedBP;
			modo = $"{npc.Name} segura o próprio poder: agora ele se iguala a você.";
		}
		else if (parceiro == null && maisForte && (comPeso || SeguraOPoderNoTreino(npc)))
		{
			if (arg != Amizade.RotuloIgualar && arg != Amizade.RotuloLutaDificil)
			{
				Falar(npc, Protocol.Fala.Diz, Sortear(Amizade.FalasDaPergunta));
				MandarEscolhas(pl, Amizade.VerboTreinar, [Amizade.RotuloIgualar, Amizade.RotuloLutaDificil]);
				return;
			}
			bool igual = arg == Amizade.RotuloIgualar;
			double dobro = Amizade.VezesOPoderNaLutaDificil * pl.Ficha.expressedBP;
			alvo = igual ? pl.Ficha.expressedBP : Math.Min(dobro, PoderInteiroDoHabitante(npc));
			bool semODobro = !igual && alvo < dobro;
			modo = igual ? $"{npc.Name} segura o próprio poder: agora ele se iguala a você."
				: semODobro ? $"{npc.Name} luta com o poder inteiro: ele não chega ao dobro do seu."
				: $"{npc.Name} segura o próprio poder: agora ele tem o dobro do seu.";
		}
		else if (!TreinoSemMedoDeTeste && Amizade.PoderDesigual(razao, _rotina.RazaoDePoderQueAssusta))
		{
			Falar(npc, Protocol.Fala.Diz, Sortear(razao > 1 ? Amizade.FalasDeForteDemais : Amizade.FalasDeFracoDemais));
			Avisar(pl, $"{npc.Name} recusa: o poder de vocês é desigual demais pra um treino (ninguém treina com quem o esmagaria).");
			return;
		}

		var t = new TreinoDeAmizade
		{
			Jogador = pl, Npc = npc,
			Ate = _relogioDosAliados + Amizade.SegundosDoTreino,
			LetalAntes = pl.Combate.Letal,
			ComCompanheiro = solto != null, LetalDoCompanheiro = npc.Combate.Letal,
			Alvo = alvo,
			BarraAntes = barraAntes,
		};
		_treinosDeAmizade[npc.Id] = t;
		if (t.Alvo > 0) SegurarOPoderDoHabitante(t);   // ja na largada
		pl.Combate.Letal = false;   // o treino nao mata nem aleija: o golpe letal volta no fim
		npc.Combate.Letal = false;
		npc.Rotina?.Interromper("treino com um jogador");
		npc.Ficha.train = false;
		// A MARCA DE QUEM E O PARCEIRO, como no treino com o Bills: quem mais bater nele vira o `UltimoAgressor` e o treino acaba
		// ("Intrometido"). O rancor zera -- e o ramo do treino, e nao o rancor, que lhe da a presa.
		npc.UltimoAgressor = pl.Id;
		npc.RancorAte = 0;

		Falar(npc, Protocol.Fala.Diz, Sortear(Amizade.FalasDoTreinoAceito));
		Avisar(pl, $"o treino com {npc.Name} começou: ninguém se machuca de verdade, e acaba quando um dos dois chegar à metade da vida "
				 + $"(ou em {Amizade.SegundosDoTreino:0} s). Pra parar antes: [E] e \"{Amizade.RotuloParar}\".");
		if (modo.Length > 0) Avisar(pl, modo);
		GD.Print($"[server] amizade: {pl.Name} comecou a treinar com {npc.Name} (poder {razao:0.00}x)");
		MandarAliados(pl);
	}

	/// <summary>
	/// (2026-12-08, o pedido 315) ESTE HABITANTE SEGURA O PODER NUM TREINO? Todos, menos quem tem a passiva que prende a barra em 100%: a
	/// Unmatched Ferocity do kit Primal (`EstadoRacial`, "puts you to 100% release"). Pelo KIT, e nao pela passiva acesa: ela pode acender no
	/// meio do treino. (2026-12-15, o pedido 387) Com pesos o alvo combinado prevalece sobre a Ferocidade so durante o treino.
	/// </summary>
	private static bool SeguraOPoderNoTreino(ServerPlayer npc) =>
		(KitDoCorpo(npc) & Jandirus.Core.Races.Passivas.KitDaAtiva(Jandirus.Core.Races.Passivas.Ferocidade)) == Jandirus.Core.Races.KitRacial.Nenhum;

	/// <summary>
	/// (2026-12-08, o pedido 315) O PODER INTEIRO DO HABITANTE AGORA (a barra em 100%), pela conta de producao: a barra cheia e o poder refeito
	/// (`RepercutirPoder`). Nao pelo `PoderEmUso.SemABarra`: ele divide por uma barra de no minimo 1%, e a barra segurada desce abaixo disso
	/// (o habitante muito mais forte que se iguala a um fraco). Deixa a barra cheia: quem chama a acerta depois.
	/// </summary>
	private double PoderInteiroDoHabitante(ServerPlayer npc)
	{
		npc.Ficha.powerMod = PoderEmUso.Cheio;
		RepercutirPoder(npc);
		return npc.Ficha.expressedBP;
	}

	/// <summary>
	/// (2026-12-08, o pedido 315) O HABITANTE SEGURA O PODER NO ALVO DO TREINO: a barra e a fracao do poder inteiro de AGORA que da o alvo,
	/// sem o piso de 1% da barra (ela e o ultimo fator do poder, e a conta sai exata) e sem passar de 100%. Na largada e a cada tique do juiz:
	/// a raiva, a carga ou um ganho de BP mexem no poder inteiro, e o alvo fica onde estava.
	/// </summary>
	private void SegurarOPoderDoHabitante(TreinoDeAmizade t)
	{
		double inteiro = PoderInteiroDoHabitante(t.Npc);
		t.Npc.Ficha.powerMod = inteiro > 0 ? Math.Min(PoderEmUso.Cheio, t.Alvo / inteiro) : PoderEmUso.Cheio;
		RepercutirPoder(t.Npc);
	}

	/// <summary>DEFEITO INJETADO (bancada `--aliadosteste`): o treino nao cala os especiais do habitante -- ele luta como numa briga de verdade.</summary>
	internal static bool TreinoComEspeciaisDeTeste;

	/// <summary>
	/// O RAMO DO HABITANTE EM TREINO no `TicarUmCorpo` (`GameServer.Clone.cs`): a presa e o parceiro, e o cerebro SABE que e treino
	/// (`Cerebro.LutaDeTreino`: sem golpe especial, como no spar entre habitantes). Caido, ele nao age. Falso = nao pensa neste tique.
	/// </summary>
	private bool GuiarOTreinoDeAmizade(ServerPlayer npc, TreinoDeAmizade t, out ServerPlayer? presa, out Vec2 destino)
	{
		presa = null;
		destino = npc.Pos;
		if (npc.Ficha.dead || npc.Ficha.KO) { npc.Moving = false; return false; }
		presa = t.Jogador;
		destino = t.Jogador.Pos;
		if (npc.Ficha.train) npc.Ficha.train = false;
		if (!TreinoComEspeciaisDeTeste && npc.Cerebro is { } cerebro) cerebro.LutaDeTreino = true;
		return true;
	}

	/// <summary>DEFEITO INJETADO (bancada `--aliadosteste`): o juiz nao olha a vida -- o treino so acaba no tempo (ou caido).</summary>
	internal static bool TreinoSemMetadeDeTeste;

	/// <summary>
	/// O JUIZ, a cada tique: o parceiro ainda esta aqui (e vivo)? Alguem de fora bateu? Algum dos dois chegou a metade da vida (ou caiu)?
	/// O minuto passou? Alguem se afastou? E o golpe letal de quem treina continua desligado -- e (2026-12-08, o pedido 315) o habitante que
	/// segura o poder volta ao alvo do treino (`SegurarOPoderDoHabitante`).
	/// </summary>
	private void JulgarOTreinoDeAmizade(TreinoDeAmizade t)
	{
		ServerPlayer p = t.Jogador, n = t.Npc;
		bool npcAqui = _players.TryGetValue(n.Id, out ServerPlayer? vn) && ReferenceEquals(vn, n) && !n.Ficha.dead;
		bool jogadorAqui = _players.TryGetValue(p.Id, out ServerPlayer? vp) && ReferenceEquals(vp, p) && !p.Ficha.dead && p.Zone.Hash == n.Zone.Hash;
		if (!npcAqui) { EncerrarOTreinoDeAmizade(t, FimDoTreinoDeAmizade.Sumiu); return; }
		if (!jogadorAqui) { EncerrarOTreinoDeAmizade(t, FimDoTreinoDeAmizade.Saiu); return; }
		if (n.UltimoAgressor != 0 && n.UltimoAgressor != p.Id) { EncerrarOTreinoDeAmizade(t, FimDoTreinoDeAmizade.Intrometido); return; }

		bool metade = !TreinoSemMetadeDeTeste;
		if (p.Ficha.KO || (metade && p.Ficha.HP / 100.0 <= Amizade.VidaQueEncerraOTreino))
		{ EncerrarOTreinoDeAmizade(t, FimDoTreinoDeAmizade.JogadorCedeu); return; }
		if (n.Ficha.KO || (metade && n.Ficha.HP / 100.0 <= Amizade.VidaQueEncerraOTreino))
		{ EncerrarOTreinoDeAmizade(t, FimDoTreinoDeAmizade.HabitanteCedeu); return; }
		if (_relogioDosAliados >= t.Ate) { EncerrarOTreinoDeAmizade(t, FimDoTreinoDeAmizade.Tempo); return; }
		// (2026-10-27, o pedido 124b) LONGE DEMAIS SO ENCERRA DEPOIS DE `SegundosLongeQueEncerram` SEGUIDOS: o documento de um jogador, *"The
		// range limit of the spars is also too low, causing them to forcibly be ended as soon as either of you is hit by a knockback punch"*.
		if ((p.Pos - n.Pos).Length > Amizade.TilesDoTreino * ZoneCollision.TileSize)
		{
			if (t.LongeDesde < 0) t.LongeDesde = _relogioDosAliados;
			else if (_relogioDosAliados - t.LongeDesde >= Amizade.SegundosLongeQueEncerram) { EncerrarOTreinoDeAmizade(t, FimDoTreinoDeAmizade.Saiu); return; }
		}
		else t.LongeDesde = -1;

		if (p.Combate.Letal) p.Combate.Letal = false;
		if (t.Alvo > 0) SegurarOPoderDoHabitante(t);   // a cada tique: o alvo e fixo, o poder inteiro nao
	}

	/// <summary>
	/// O TREINO ACABOU: o golpe letal volta pra quem pediu; o habitante larga a presa, o rancor e a marca do parceiro (ninguem sai do treino
	/// cacando ninguem); quem caiu e posto de pe; os dois ganham o folego do fim -- e o fim que vale (o tempo, ou a metade da vida de um
	/// dos dois) paga a amizade, com o retorno decrescente do dia.
	/// </summary>
	/// <summary>
	/// (2026-10-27, o pedido 124b) O TREINO QUE CHEGA AO FIM PAGA -- o documento de um jogador: *"this option should have a decent bp reward
	/// for completing a sparring session successfully, and put you into a state called inspired, where you gain a 1.5x training boost for a
	/// duration"*. O BP de `Amizade.SegundosDeTreinoDaRecompensa` de treino AQUI (os mesmos passes do `Treinar`, com a gravidade, o teto e o
	/// banco de cada um -- quem nao pode treinar no lugar nao ganha), e o estado INSPIRADO, que o `Treinar` le (`Inspiracao`).
	/// </summary>
	private void PagarOTreinoDeAmizade(ServerPlayer p, Fighter.CargaDeTreino? carga)
	{
		double antes = p.Ficha.BP;
		int passes = (int)Math.Round(Amizade.SegundosDeTreinoDaRecompensa / SegundosPorFicha);
		for (int i = 0; i < passes; i++) p.Ficha.TrainGain(_rng, 6.0 / (1 + Math.Log(2)), carga);   // o fator do passe do T, o mesmo do `Treinar`
		p.Ficha.inspirado_ate = NowMs() + (long)(Amizade.MinutosDoInspirado * 60_000);
		MandarFicha(p);
		Avisar(p, $"o treino rendeu {p.Ficha.BP - antes:N0} de BP -- e você está INSPIRADO: treino {Amizade.MultiplicadorDoInspirado:0.#}x por "
				 + $"{Amizade.MinutosDoInspirado:0} min.");
	}

	/// <summary>(2026-10-27, o pedido 124b) O fator do estado INSPIRADO no passe do treino (`Treinar`): o multiplicador enquanto dura, 1 fora dele.</summary>
	private double Inspiracao(ServerPlayer pl) =>
		pl.Ficha.inspirado_ate > NowMs() && !ReservaComRival417(pl, NowMs()) ? Amizade.MultiplicadorDoInspirado : 1;

	private void EncerrarOTreinoDeAmizade(TreinoDeAmizade t, FimDoTreinoDeAmizade fim)
	{
		if (!_treinosDeAmizade.TryGetValue(t.Npc.Id, out TreinoDeAmizade? deFato) || !ReferenceEquals(deFato, t)) return;
		_treinosDeAmizade.Remove(t.Npc.Id);
		ServerPlayer p = t.Jogador, n = t.Npc;
		bool jogadorNoMundo = _players.TryGetValue(p.Id, out ServerPlayer? vp) && ReferenceEquals(vp, p);
		bool npcNoMundo = _players.TryGetValue(n.Id, out ServerPlayer? vn) && ReferenceEquals(vn, n) && !n.Ficha.dead;

		if (npcNoMundo)
		{
			if (n.Cerebro is { } cerebro) cerebro.LutaDeTreino = false;
			if (t.ComCompanheiro) n.Combate.Letal = t.LetalDoCompanheiro;
			n.RancorAte = 0;
			n.UltimoAgressor = 0;
			if (n.Ficha.KO) CurarPraLuta(n);
			n.Combate.Carencia = Math.Max(n.Combate.Carencia, Amizade.SegundosDeFolegoAoFim);
		}
		// (2026-12-08, o pedido 315) A BARRA DE ANTES VOLTA EM TODO FIM -- e aqui que todo fim passa: o habitante que segurou o poder no
		// treino nao sai dele com o poder baixo. Nem o que morreu ou saiu do mundo (esse so nao tem o poder refeito).
		if (t.Alvo > 0) n.Ficha.powerMod = t.BarraAntes;
		if (t.Alvo > 0 && npcNoMundo) RepercutirPoder(n);
		if (jogadorNoMundo)
		{
			p.Combate.Letal = t.LetalAntes;
			// O GOLPE DO HABITANTE TAMBEM MARCOU O JOGADOR (`MarcarAgressao`): sem isto, o aliado com o reflexo "quando me atacam" sairia
			// do treino direto pra cima do parceiro.
			if (p.UltimoAgressor == n.Id) p.RancorAte = 0;
			if (!p.Ficha.dead && p.Ficha.KO) CurarPraLuta(p);
			p.Combate.Carencia = Math.Max(p.Combate.Carencia, Amizade.SegundosDeFolegoAoFim);
		}
		_folegoDoTreino[(p.Id, n.Id)] = _relogioDosAliados + Amizade.SegundosDeFolegoAoFim;

		bool vale = fim is FimDoTreinoDeAmizade.Tempo or FimDoTreinoDeAmizade.JogadorCedeu or FimDoTreinoDeAmizade.HabitanteCedeu;
		GD.Print($"[server] amizade: o treino de {p.Name} com {n.Name} acabou: {fim}");
		// (2026-12-08, pedido 320) A LUTA DE RIVAL nao mexe na amizade (ele nao e mais habitante de amizade): mexe na razao -- ver
		// `FimDaLutaDeRival`. O pagamento do treino logo abaixo e o mesmo.
		bool deRival = vale && jogadorNoMundo && npcNoMundo && EhORivalDe(n, p);
		if (deRival) FimDaLutaDeRival(p, n, fim);
		else if (vale && jogadorNoMundo && npcNoMundo && !t.ComCompanheiro && !EhDoPovoDaCidade(n) && LacoNovo(n, p) is { } l)
		{
			Amizade.VirarODia(l, DiaDoMundo);
			bool estavaCheio = Amizade.Cheio(l);
			double ganho = Amizade.Somar(l, Amizade.Ganho(Amizade.PontosDoTreino, l.TreinosHoje));
			l.TreinosHoje++;
			Falar(n, Protocol.Fala.Diz, Sortear(Amizade.FalasDoFimDoTreino));
			Avisar(p, $"o treino com {n.Name} acabou. Amizade {l.Pontos:0}/{Amizade.Cheia:0} (+{ganho:0.#}).");
			if (!estavaCheio && Amizade.Cheio(l)) AvisarQueConfia(p, n);
		}
		if (vale && jogadorNoMundo && npcNoMundo) PagarOTreinoDeAmizade(p, t.CargaNaQueda);   // (2026-10-27) o pedido 124b
		else if (jogadorNoMundo)
			Avisar(p, fim switch
			{
				FimDoTreinoDeAmizade.Parou => $"você encerra o treino com {n.Name} -- treino pela metade não aproxima ninguém.",
				FimDoTreinoDeAmizade.Intrometido => $"o treino com {n.Name} acabou: alguém de fora o acertou.",
				FimDoTreinoDeAmizade.Sumiu => "o treino acabou: o seu parceiro não está mais aqui.",
				_ => $"o treino com {n.Name} acabou: vocês se afastaram.",
			});
		if (jogadorNoMundo)
		{
			MandarAliados(p);
			// O menu da tecla E ainda era o "Parar o treino" ate o proximo tique do apontador.
			ApontarODivinoPerto();
		}
	}

	/// <summary>O par acabou de treinar e ainda esta no folego do fim? O golpe que chega agora era do treino.</summary>
	private bool NoFolegoDoTreino(ServerPlayer jogador, ServerPlayer npc) =>
		_folegoDoTreino.TryGetValue((jogador.Id, npc.Id), out double ate) && _relogioDosAliados < ate;

	// =====================================================================
	// 5. BATER DE VERDADE ZERA
	// =====================================================================
	/// <summary>DEFEITO INJETADO (bancada `--aliadosteste`): bater no habitante nao mexe no laco -- a amizade sobrevive a uma surra.</summary>
	internal static bool ApanharNaoZeraDeTeste;

	/// <summary>
	/// FULANO BATEU NUM HABITANTE (`MarcarAgressao`, o funil unico de agressao): se nao e o treino dos dois (nem o folego do fim dele), o
	/// laco DESTE personagem com ele zera -- e o rancor de 90 s e o de sempre, que o proprio funil escreve. Matar comeca batendo.
	/// </summary>
	private void AmizadeAoApanhar(ServerPlayer vitima, ServerPlayer agressor)
	{
		if (ApanharNaoZeraDeTeste || agressor.Assinatura.Length == 0) return;
		if (!_amizades.TryGetValue(vitima.Id, out Dictionary<string, LacoDeAmizade>? lacos)) return;
		if (TreinoDeAmizadeEntre(vitima, agressor) || NoFolegoDoTreino(agressor, vitima)) return;
		if (!lacos.Remove(agressor.Assinatura)) return;
		if (lacos.Count == 0) _amizades.Remove(vitima.Id);
		Avisar(agressor, $"{vitima.Name} não confia mais em você: a amizade de vocês voltou a zero.");
		MandarAliados(agressor);
	}

	// =====================================================================
	// 6. RECRUTAR
	// =====================================================================
	/// <summary>DEFEITO INJETADO (bancada `--aliadosteste`): o "Recrutar" nao confere o laco -- qualquer habitante vem com voce.</summary>
	internal static bool RecrutaSemAmizadeDeTeste;

	/// <summary>
	/// "RECRUTAR": com o laco cheio, o habitante VIVO sai do povoamento (a manutencao repoe outro, de 5 em 5 min) e vira um aliado na ficha
	/// deste personagem -- solto na hora, ao lado, se houver vaga (dois soltos por dono, junto das criaturas de capsula); senao, guardado.
	/// </summary>
	private void Recrutar(ServerPlayer pl)
	{
		if (PorQueNaoConversa(pl) is { } recusa) { Avisar(pl, recusa); return; }
		if (HabitanteDoClique(pl) is not { } npc) { Avisar(pl, "não há nenhum habitante ao seu lado."); return; }
		LacoDeAmizade? l = LacoDe(npc, pl);
		if (!RecrutaSemAmizadeDeTeste && !Amizade.Cheio(l))
		{
			Avisar(pl, $"{npc.Name} ainda não confia em você o bastante (amizade {l?.Pontos ?? 0:0}/{Amizade.Cheia:0}): presentes e treinos aproximam vocês.");
			return;
		}
		List<Aliado> meus = AliadosOuNovos(pl);
		if (meus.Count >= Aliados.Maximo)
		{
			Avisar(pl, $"você já tem {Aliados.Maximo} aliados: dispense um na aba {Aliados.NomeDaAba} antes de recrutar outro.");
			return;
		}
		if (TreinoDeAmizadeDe(npc) != null || PresaDoNpc(npc) != null) { Avisar(pl, $"{npc.Name} está ocupado agora."); return; }

		Fighter ficha = FichaDeVerdade(pl);
		string planeta = npc.Berco.Natal.Length > 0 ? npc.Berco.Natal : npc.Zone.Name;
		Aliado a = Aliados.DoHabitante(ficha.ProximoAliado++, npc.Name, npc.Race, npc.Genero, npc.Visual.Copiar(), npc.Ficha.BP,
									   NomeDoPlaneta(planeta), NowMs(), l?.Pontos ?? Amizade.Cheia);
		meus.Add(a);
		Vec2 onde = npc.Pos;
		Falar(npc, Protocol.Fala.Diz, Sortear(Amizade.FalasDoRecrutamento));
		_amizades.Remove(npc.Id);
		RemoverNpc(npc);
		GD.Print($"[server] aliados: {pl.Name} recrutou {a.Criatura.Nome} ({a.Criatura.Raca}, BP {a.Criatura.Bp:0}) -- {meus.Count} aliado(s)");

		if (SoltosDe(pl) < Companheiros.MaxSoltos && PorQueNaoSolta(pl) == null)
		{
			SoltarOAliado(pl, a, onde);
			Avisar(pl, $"{a.Criatura.Nome} agora é seu aliado e segue você. As ordens ficam na aba {Aliados.NomeDaAba} (tecla P).");
		}
		else
			Avisar(pl, $"{a.Criatura.Nome} agora é seu aliado -- e vai esperar por você: solte-o pela aba {Aliados.NomeDaAba} (tecla P) quando houver vaga.");
		Persistir(pl);   // o aliado mora na ficha: o recrutamento nao pode depender do proximo salvamento
		MandarAliados(pl);
	}

	// =====================================================================
	// 7. A PODA -- o laco morre com o habitante
	// =====================================================================
	/// <summary>
	/// 1 Hz: o laco de quem nao esta mais no mundo (removido, reciclado), morreu ou deixou de ser habitante sai -- e o folego dos treinos que
	/// ja venceu tambem. (A aba dos donos se refaz sozinha: a volta de 1 Hz compara o que ela desenha.)
	/// </summary>
	private void PodarAsAmizades()
	{
		foreach (int id in _amizades.Keys.ToList())
			if (!_players.TryGetValue(id, out ServerPlayer? npc) || !HabitanteDeAmizade(npc)) _amizades.Remove(id);
		foreach ((int, int) par in _folegoDoTreino.Where(kv => _relogioDosAliados >= kv.Value).Select(kv => kv.Key).ToList())
			_folegoDoTreino.Remove(par);
	}

	/// <summary>
	/// (2026-10-21) A VAGA RECICLADA (`PurgarAssinatura`, via `EsquecerAAssinaturaNoMundo`): os lacos do personagem que saiu da vaga somem --
	/// senao o proximo da vaga herdaria a amizade dele com cada habitante. Os aliados moram na ficha e ja vao embora com ela.
	/// </summary>
	private void EsquecerAsAmizades(string sig)
	{
		if (AmizadeHerdaAVagaDeTeste || sig.Length == 0) return;
		foreach (int id in _amizades.Keys.ToList())
			if (_amizades[id].Remove(sig) && _amizades[id].Count == 0) _amizades.Remove(id);
	}

	/// <summary>DEFEITO INJETADO (bancada `--aliadosteste`): a vaga reciclada herda os lacos de amizade do personagem que saiu.</summary>
	internal static bool AmizadeHerdaAVagaDeTeste;

#if DEBUG
	// (2026-12-15, o pedido 397) Rodar os cenarios no servidor da bancada com os mesmos comandos do jogador.
	private int _ok397, _falhas397;

	private void Afirmar397(string nome, bool cond, string detalhe = "")
	{
		if (cond) { _ok397++; GD.Print($"[correcoes]   OK    {nome}   [{detalhe}]"); }
		else { _falhas397++; GD.PrintErr($"[correcoes]   FALHA {nome}   [{detalhe}]"); }
	}

	private void RodarCorrecoes397()
	{
		_ok397 = _falhas397 = 0;
		try
		{
			ConferirLingua398();
			ConferirGravidade399();
		}
		catch (Exception e) { Afirmar397("execucao dos cenarios", false, e.ToString()); }
		GD.Print($"[correcoes] ================ {_ok397} OK, {_falhas397} FALHA(S) ================");
	}

	// (2026-12-15, o pedido 398) Pousar onde nasce um povo de verdade e usar os verbos da tecla E.
	private void ConferirLingua398()
	{
		if (MundoCivilizadoDeTeste() is not { } mundo) { Afirmar397("L398.0. ha um mundo com cidade", false); return; }
		var zona = ZoneKey.Procedural(mundo.Planeta.Nome, mundo.Planeta.Seed);
		bool jaEstava = MapaDaZona(zona) != null;
		var aluno = ForjarComSkills("bancada do idioma", new Vec2(0, 0), 50_000);
		var escuta = EscutaDeEscolhas;
		var dado = DadoDaLinguaDoNpcDeTeste;
		ServerPlayer? npc = null;
		try
		{
			aluno.Ficha.GravMastered = 100;
			if (!CvPousar(aluno, mundo.Planeta) || (npc = ZoneList(zona.Hash).FirstOrDefault(EhDoPovoDaCidade)) == null)
			{
				Afirmar397("L398.0. ha moradores ao pousar", false);
				return;
			}
			aluno.Pos = npc.Pos;
			var menu = HabitanteAoAlcance(aluno);
			var acoes = Interacoes.De(menu.Tipo);
			Afirmar397("L398.1. o menu do morador gerado oferece apenas aprender a lingua e treinar",
				menu.Corpo == npc.Id && acoes.Length == 2 && acoes.Any(a => a.Verbo == Linguas.VerboPedirAoNpc)
				&& acoes.Any(a => a.Verbo == Amizade.VerboTreinar), $"{menu.Tipo} em {mundo.Planeta.Nome}");
			_divinoApontado[aluno.Id] = (aluno, menu.Corpo, menu.Tipo);
			var escolhas = new List<(int Quem, string Verbo, List<string> Itens)>();
			EscutaDeEscolhas = escolhas;
			string idioma = RacaProcedural.NomeDoMundo(mundo.Planeta.Seed);
			string rotulo = Linguas.Rotulo(idioma);
			DadoDaLinguaDoNpcDeTeste = 0;
			Verbo(aluno, Linguas.VerboPedirAoNpc, "");
			Verbo(aluno, Linguas.VerboPedirAoNpc, rotulo);
			Verbo(aluno, Linguas.VerboPedirAoNpc, "");
			Afirmar397("L398.2. o pedido ensina a nativa do mundo e nao oferece a mesma licao duas vezes",
				escolhas.Count == 2 && escolhas[0].Itens is [var opcao] && opcao == rotulo && escolhas[1].Itens.Count == 0
				&& aluno.Ficha.LinguasEnsinadas.Contains(idioma) && Linguas.Maestria(aluno.Ficha, idioma) >= Linguas.BonusDoEnsino, idioma);

			IgualarPoder(aluno, npc);
			Verbo(aluno, Amizade.VerboTreinar, "");
			bool abriu = TreinoDeAmizadeDe(aluno)?.Npc == npc && HabitanteAoAlcance(aluno).Tipo == Amizade.TipoEmTreino;
			Verbo(aluno, Amizade.VerboParar, "");
			Afirmar397("L398.3. o visitante inicia o treino com o morador e pode parar", abriu && TreinoDeAmizadeDe(aluno) == null);
			Afirmar397("L398.4. o verbo direto de presente, recrutamento ou rivalidade nao alcanca o povo",
				HabitanteDoClique(aluno) == null && !HabitanteDeAmizade(npc));
		}
		finally
		{
			EscutaDeEscolhas = escuta;
			DadoDaLinguaDoNpcDeTeste = dado;
			if (TreinoDeAmizadeDe(aluno) is { } treino) EncerrarOTreinoDeAmizade(treino, FimDoTreinoDeAmizade.Parou);
			if (npc != null) _folegoDoTreino.Remove((aluno.Id, npc.Id));
			_divinoApontado.Remove(aluno.Id);
			RemoverNpc(aluno);
			if (!jaEstava && MapaDaZona(zona) != null) DescarregarOMundoGerado(zona.Hash);
		}
	}

	// (2026-12-15, o pedido 399) A mesma luta com e sem queda. A trava deve desligar sem apagar a carga da recompensa.
	private void ConferirGravidade399()
	{
		var pos = ChaoDaAmizade(ZonaDaBancadaDeProjetil);
		var dono = ForjarJogadorDeAliado("Bancada399", 0, pos, 5000);
		var n = NascerHabitante("cidadao", pos);
		var g = new GravidadeDaObra { Trava = true, Range = 2 };
		var maquina = new Obra { Id = _nextId++, Tipo = "Gravity", Gravidade = g, Aparafusada = true, X = pos.X, Y = pos.Y };
		maquina.PorZona(dono.Zone);
		try
		{
			if (n == null) { Afirmar397("G399.0. montagem do rival", false); return; }
			_noChao.Add(maquina);
			var f = dono.Ficha;
			var r = new Jandirus.Core.Npc.RivalDeTreino { Nome = n.Name, Raca = n.Race, Razao = 1, BpAtual = n.Ficha.BP };
			f.Rival = r;
			_corposDosRivais[n.Id] = new CorpoDeRival { Dono = dono.Assinatura, Registro = r, Corpo = n };
			f.Planetgrav = 1;
			f.GravMastered = 2;
			f.weight_cap_hw = 1_000_000_000;
			f.Weighted = f.weight_cap_hw / 4;
			double Luta(double campo, ServerPlayer? cai, bool fora = false)
			{
				dono.Pos = n.Pos = pos;
				g.Grav = 0;
				LerOsCampos();
				f.BP = 5000;
				f.stamina = f.maxstamina;
				f.BPBuffer = f.inspirado_ate = 0;
				f.WeightTick();
				f.Statify();
				IgualarPoder(dono, n);
				TreinarComORival(dono);
				if (TreinoDeAmizadeDe(dono) is not { } t) return -1;
				if (fora) dono.Pos = pos + new Jandirus.Core.World.Vec2(128, 0);
				g.Grav = campo;
				LerOsCampos();
				f.WeightTick();
				if (f.gravmult != (fora ? 0 : campo) || n.Ficha.gravmult != campo) return -2;
				if (cai == null) n.Ficha.HP = 40;
				else cai.Combate.Nocautear(30);
				f.WeightTick();
				JulgarOTreinoDeAmizade(t);
				if (TreinoDeAmizadeDe(dono) != null || f.inspirado_ate <= NowMs() || f.KO || n.Ficha.KO) return -3;
				if (cai != null && (g.Grav != 0 || f.gravmult != 0 || f.weight != 1)) return -4;
				return f.BP - 5000;
			}

			double normal = Luta(0, null), pesado = Luta(3, null);
			double rival = Luta(3, n), jogador = Luta(3, dono), excesso = Luta(9, n), externo = Luta(3, n, true);
			Afirmar397("G399.1. o rival cai, desliga a maquina e o BP ainda inclui o campo e o peso da luta",
				pesado > normal && normal > 0 && Math.Abs(rival - pesado) < 1e-6, $"normal {normal}, pesado {pesado}, pago {rival}");
			Afirmar397("G399.2. o jogador cai e recebe a mesma recompensa do treino ate metade da vida",
				pesado > 0 && Math.Abs(jogador - pesado) < 1e-6, $"pesado {pesado}, pago {jogador}");
			Afirmar397("G399.3. a carga excessiva continua sem pagar mesmo depois que o campo desliga", excesso == 0, $"pago {excesso}");
			Afirmar397("G399.4. o jogador fora da camara nao ganha o multiplicador de quem caiu dentro",
				normal > 0 && Math.Abs(externo - normal) < 1e-6, $"normal {normal}, pago {externo}");
		}
		finally
		{
			if (TreinoDeAmizadeDe(dono) is { } aberto) EncerrarOTreinoDeAmizade(aberto, FimDoTreinoDeAmizade.Parou);
			_noChao.Remove(maquina);
			LerOsCampos();
			if (n != null)
			{
				_folegoDoTreino.Remove((dono.Id, n.Id));
				_corposDosRivais.Remove(n.Id);
				RemoverNpc(n);
			}
			RemoverNpc(dono);
		}
	}
#endif
}
