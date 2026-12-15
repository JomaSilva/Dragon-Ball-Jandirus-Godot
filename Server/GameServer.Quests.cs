using Jandirus.Core.Ranks;
using Jandirus.Core.Torneio;
using Jandirus.Core.World;
using Jandirus.Net;
using LiteNetLib;
using LiteNetLib.Utils;

namespace Jandirus.Server;

/// <summary>
/// (2026-12-14, o pedido 377) O painel de quests le o trabalho ja feito pelos tiques do jogo. Nao atribui tarefa, nao conta
/// progresso, nao grava no disco. A lista vazia tambem viaja porque apaga o ultimo cartao da tela.
/// </summary>
public partial class GameServer
{
	private readonly Dictionary<int, string> _sigQuests = [];

	/// <summary>(2026-12-14, o pedido 377) Na bancada cada pacote e lido pelo leitor do cliente. Nula em jogo.</summary>
	internal static List<(int Id, NetDataWriter Pacote)>? EscutaDeQuests;

	private void EsquecerAsQuests(int id) => _sigQuests.Remove(id);

	private void MandarQuests(ServerPlayer pl, QuestsState s)
	{
		string sig = FioDasQuests.Assinatura(s);
		if (_sigQuests.TryGetValue(pl.Id, out string? antiga) && antiga == sig) return;
		_sigQuests[pl.Id] = sig;
		NetDataWriter w = Protocol.Begin(Protocol.S2C.Quests);
		FioDasQuests.Escrever(w, s);
		EscutaDeQuests?.Add((pl.Id, w));
		pl.Peer?.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
	}

	/// <summary>
	/// (2026-12-14, o pedido 377) O mesmo portador do tique das missoes, incluindo a vaga e o personagem certos de cada cargo.
	/// VagaDe poderia prender um trono antigo e gravar os cargos so porque alguem olhou o painel.
	/// </summary>
	private void PortadoresDasQuests(Dictionary<int, List<(RankDef Cargo, string Vaga)>> portadores)
	{
		foreach (RankDef cargo in MissoesDeCargo.ComDeveres)
		foreach (string vaga in VagasDe(cargo))
		{
			if (OnlineDoTrono(vaga) is not { } dono) continue;
			if (!portadores.TryGetValue(dono.Id, out var vagas)) portadores[dono.Id] = vagas = [];
			vagas.Add((cargo, vaga));
		}
	}

	private void TickDasQuests()
	{
		long agoraMs = NowMs();
		double mundo = TempoDoMundo;
		Dictionary<int, List<(RankDef Cargo, string Vaga)>> portadores = [];
		PortadoresDasQuests(portadores);
		foreach (ServerPlayer pl in _players.Values)
		{
			if ((pl.Peer == null && EscutaDeQuests == null) || !EhPessoa(pl)) continue;
			MandarQuests(pl, QuestsDe(pl, portadores, agoraMs, mundo));
		}
	}

	private static QuestAtiva CartaoDaQuest(OrigemDaQuest origem, string titulo, string rodape, params (string Texto, bool Feita)[] tarefas)
	{
		var linhas = new List<TarefaDaQuest>(tarefas.Length);
		foreach (var t in tarefas) linhas.Add(new TarefaDaQuest(t.Texto, t.Feita));
		return new QuestAtiva((byte)origem, titulo, rodape, linhas);
	}

	/// <summary>
	/// (2026-12-14, o pedido 377) A assinatura atravessa o relog. Enquanto a inscricao esta aberta ainda nao existe chave.
	/// Quando ela fecha, o antigo inscrito pode ter sido cortado, eliminado ou ter saido por vontade propria.
	/// </summary>
	private static bool NaQuestDoTorneio(TorneioVivo t, string assinatura) =>
		t.Fase == FaseDoTorneio.Inscricao ? t.Inscritos.ContainsKey(assinatura)
			: t.Chave.Quem(assinatura) != null && !t.Chave.Eliminado(assinatura) && !t.Sairam.Contains(assinatura);

	/// <summary>(2026-12-14, o pedido 377) Ordem do painel e prioridade das seis vagas no fio. Primeiro o Alem, depois os cargos e a Patrulha.</summary>
	private QuestsState QuestsDe(ServerPlayer pl, Dictionary<int, List<(RankDef Cargo, string Vaga)>> portadores, long agoraMs, double mundo)
	{
		List<QuestAtiva> lista = [];
		if (pl.Ficha.ServicosNoAlem is { Atual.Length: > 0 } servico && ServicosDoAlem.Get(servico.Atual) is { } s
			&& ServicosDoAlem.PorQueNaoAtende(pl.Ficha.dead) == null)
		{
			string pe = QuestsNaTela.RodapeDePrazo(ServicosDoAlem.MinutosAte(servico.PrazoMs, agoraMs));
			var tarefas = QuestsNaTela.TarefasDoServico(servico, LugarDoServicoDe(pl));
			lista.Add(CartaoDaQuest(OrigemDaQuest.ServicoDoAlem, s.Nome, pe, tarefas));
		}

		if (_correndoASnakeWay.TryGetValue(pl.Id, out string? sig) && sig == pl.Assinatura)
		{
			lista.Add(CartaoDaQuest(OrigemDaQuest.SnakeWay, QuestsNaTela.TituloDaSnakeWay, QuestsNaTela.RodapeDaSnakeWay, (QuestsNaTela.TarefaDaSnakeWay, false)));
		}

		if (_vilaoDoInferno is { Derrotado: false } v && EstaNoOutroMundo(pl))
		{
			string pe = QuestsNaTela.RodapeDePrazo(ServicosDoAlem.MinutosAte(v.Ate, agoraMs));
			var tarefas = QuestsNaTela.TarefasDoInferno(v.Nome, pl.Zone.Equals(ZoneKey.Premade(Alem.ZonaDoInferno)));
			lista.Add(CartaoDaQuest(OrigemDaQuest.VilaoDoInferno, v.Nome, pe, tarefas));
		}

		if (_torneio is { Tipo: TipoDeTorneio.Alem } t && NaQuestDoTorneio(t, pl.Assinatura))
		{
			string outro = t.ChaveA == pl.Assinatura ? t.ChaveB : t.ChaveB == pl.Assinatura ? t.ChaveA : "";
			var tarefas = QuestsNaTela.TarefasDoTorneio(outro.Length > 0 ? t.Chave.NomeDe(outro) : "");
			lista.Add(CartaoDaQuest(OrigemDaQuest.TorneioDoOutroMundo, "", "", tarefas));
		}

		if (portadores.TryGetValue(pl.Id, out var vagas))
		{
			foreach ((RankDef cargo, string vaga) in vagas)
			{
				if (!_missoes.TryGetValue(vaga, out var f) || f.Tarefa == TipoDeTarefa.Nenhuma) continue;
				// (2026-12-14, o pedido 377) Entre a troca do trono e a volta do minuto, a ficha ainda pode ser do antecessor.
				if (!string.Equals(f.Dono, pl.Conta, StringComparison.OrdinalIgnoreCase)) continue;
				string prazo = $"{Math.Max(0, Math.Round((f.Prazo - mundo) / 60))} min";
				string pe = QuestsNaTela.RodapeDeDever(prazo, f.Falhas, MissoesDeCargo.FalhasQueDestituem);
				var tarefa = QuestsNaTela.TarefaDoDever(f, cargo.DoOutroMundo);
				lista.Add(CartaoDaQuest(OrigemDaQuest.DeverDoCargo, cargo.Nome, pe, tarefa));
			}
		}

		if ((_tarefaAlvo.Length > 0 || _tarefaPlanetaChave.Length > 0) && DeusNoJogo == pl)
		{
			string pe = QuestsNaTela.RodapeDeDever(Duelo.TempoQueFalta(_tarefaPrazo, agoraMs), _tarefaFalhas, FalhasQueDestituem);
			string tarefa = QuestsNaTela.TarefaDoDeus(_tarefaNomeDoAlvo, _tarefaPlanetaNome);
			lista.Add(CartaoDaQuest(OrigemDaQuest.TarefaDoDeus, "", pe, (tarefa, false)));
		}

		if (FichaOuNulo(pl) is { Membro: true, Missao: { } m })
		{
			string titulo = m.Tipo switch
			{
				MissaoProcurado => QuestsNaTela.TituloProcurado,
				MissaoVilao => QuestsNaTela.TituloVilao,
				_ => QuestsNaTela.TituloForagido,
			};
			string pe = m.Tipo == MissaoVilao ? "" : QuestsNaTela.RodapeDePrazo(Math.Max(0, m.Ate - agoraMs) / 60_000);
			string alvo = m.Tipo == MissaoForagido ? "" : m.NomeDoAlvo;
			var tarefas = QuestsNaTela.TarefasDaPatrulha(NomeDoPlaneta(m.ZonaNome), pl.Zone.Equals(m.Zona), alvo, m.Tipo == MissaoProcurado);
			lista.Add(CartaoDaQuest(OrigemDaQuest.MissaoDaPatrulha, titulo, pe, tarefas));
		}

		return new QuestsState(lista);
	}
}
