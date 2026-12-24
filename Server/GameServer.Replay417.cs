using Jandirus.Core.Npc;
using Jandirus.Core.World;

namespace Jandirus.Server;

public partial class GameServer
{
	// (2026-12-16, o pedido 417) A lembranca usa o combate e os degraus da mente. Sem mudar
	// (2026-12-16, o pedido 417) EstadoDoElo, chefes globais, disparos, cidades, pods, planetas, calendario nem a fama de heroi.
	private sealed class Replay417(EloDaSaga elo, int dono, int parceiro, long agora)
	{
		public readonly EloDaSaga Elo = elo;
		public readonly int Dono = dono, Parceiro = parceiro;
		public readonly long Prazo = agora + 60_000;
		public readonly ChefeDaSaga[] Ordem = [.. elo.Chefes.OrderBy(c => c.PlantadoPor.Length == 0)];
		public readonly Merito417 Um = new(), Dois = new();
		public int Indice, Corpo;
		public bool Ativa => Corpo != 0;
		public bool PodeAceitar(int id, long agora) => Parceiro != 0 && id == Parceiro && !Ativa && agora < Prazo;
		public bool Participante(int id) => id == Dono || id == Parceiro;
		public string Aceitar => $"alem:aceitar:{Dono}:{Prazo}:{Elo.Id}";
		public string Cancelar => $"alem:cancelar:{Dono}:{Prazo}:{Elo.Id}";
	}

	private readonly Dictionary<ulong, Replay417> _replays417 = [];

	private static bool Dupla417(string conta, string outra, ZoneKey z, ZoneKey a, Vec2 p, Vec2 b) =>
		conta.Length > 0 && outra.Length > 0 && !string.Equals(conta, outra, StringComparison.OrdinalIgnoreCase)
		&& z.Equals(a) && (p - b).LengthSquared <= PertoParaEntrarJunto * PertoParaEntrarJunto;

	private bool Disponivel417(ServerPlayer p) =>
		p.Peer != null && NaMente(p) && p.BonecoLargado != null && !NaOnda(p.Id) && !p.Ficha.KO && !p.Ficha.dead
		&& !EstaFundido(p.Id) && !p.PersonagemConsumido && p.CorpoDaPosse == null;

	private bool Presentes417(Replay417 r, ZoneKey mente)
	{
		if (!_players.TryGetValue(r.Dono, out var a) || !a.Zone.Equals(mente) || !Disponivel417(a)) return false;
		if (r.Parceiro == 0) return true;
		if (!_players.TryGetValue(r.Parceiro, out var b) || !b.Zone.Equals(mente) || !Disponivel417(b)) return false;
		return a.BonecoLargado is { } ca && b.BonecoLargado is { } cb && Dupla417(a.Conta, b.Conta, ca.Zone, cb.Zone, ca.Pos, cb.Pos);
	}

	private void EncerrarReplay417(ZoneKey mente, string motivo)
	{
		if (!_replays417.Remove(mente.Hash, out var r)) return;
		if (_players.TryGetValue(r.Dono, out var dono) && dono.CloneId == r.Corpo && r.Ativa)
			DesfazerOOponente(dono, "");
		if (motivo.Length != 0) AvisarNaMente(mente, motivo);
	}

	private void CancelarReplay417(ServerPlayer p)
	{
		if (_replays417.TryGetValue(p.Zone.Hash, out var r) && r.Participante(p.Id))
			EncerrarReplay417(p.Zone, "O grupo se desfez. A repetição terminou sem recompensa.");
	}

	private void SairAlem417(ServerPlayer p)
	{
		CancelarReplay417(p);
		foreach (var elo in _cadeia) _merito417.Remove((p.Id, elo.Id));
	}

	private void TickAlem417(ServerPlayer p, long agora)
	{
		if (NaMente(p) && _replays417.TryGetValue(p.Zone.Hash, out var r))
		{
			if (!r.Ativa && agora >= r.Prazo) EncerrarReplay417(p.Zone, "O convite para a saga expirou.");
			else if (!Presentes417(r, p.Zone) || (r.Ativa && !_players.ContainsKey(r.Corpo))) CancelarReplay417(p);
		}
		else PremiarSagas417(p);
	}

	private void ProximoChefe417(ServerPlayer dono, Replay417 r)
	{
		string moldeId = r.Ordem[r.Indice].Molde;
		if (_moldes?.Get(moldeId) is not { } m || m.Estagios.Length == 0
			|| NascerNpc(moldeId, dono.Zone, dono.Pos + new Vec2(DistanciaDoOponente, 0), ++_lugarDaMente) is not { Papel: { } papel } npc)
		{
			EncerrarReplay417(dono.Zone, "A lembrança não se formou. Tente de novo.");
			return;
		}
		npc.DonoDoClone = dono.Id;
		npc.Combate.Letal = false;
		dono.CloneId = r.Corpo = npc.Id;
		papel.BpsPinados = Sagas.Pinar(m, MediaDoServidor());
		papel.Estagio = 0;
		EntrarNoDegrau(npc, cura: 0, anunciar: false);
		MarcarTetoDaLembranca(npc, m.Estagios.Length - 1);
		MandarOponentesDaMente(dono, abrir: false);
		AvisarNaMente(dono.Zone, $"{r.Elo.Nome} · combate {r.Indice + 1}/{r.Ordem.Length} · {npc.Name}");
	}

	private ServerPlayer PresaDoReplay417(ServerPlayer npc, ServerPlayer dono)
	{
		if (_replays417.TryGetValue(npc.Zone.Hash, out var r) && r.Corpo == npc.Id && r.Parceiro != 0
			&& _players.TryGetValue(r.Parceiro, out var b) && b.Zone.Equals(dono.Zone) && !b.Deitado
			&& (b.Pos - npc.Pos).LengthSquared < (dono.Pos - npc.Pos).LengthSquared) return b;
		return dono;
	}

	private bool VitoriaDoReplay417(ServerPlayer dono, ServerPlayer npc)
	{
		// (2026-12-16, o pedido 417) Um retorno atrasado do corpo removido nao pode cair no premio de luta avulsa.
		if (dono.CloneId != npc.Id || npc.DonoDoClone != dono.Id) return true;
		if (!_replays417.TryGetValue(npc.Zone.Hash, out var r)) return false;
		if (r.Dono != dono.Id || r.Corpo != npc.Id) return true;
		// (2026-12-16, o pedido 417) Nem a derrota simultanea nem sair no mesmo passe que o chefe pagam.
		if (!Presentes417(r, dono.Zone))
		{
			CancelarReplay417(dono);
			return true;
		}
		DesfazerOOponente(dono, "");
		r.Corpo = 0;
		if (++r.Indice < r.Ordem.Length)
		{
			ProximoChefe417(dono, r);
			return true;
		}
		_replays417.Remove(dono.Zone.Hash);
		void Concluir(ServerPlayer p, Merito417 m)
		{
			if (!m.Participou) Avisar(p, "Saga concluída. Sem participação contra os chefes principais, não há prêmio.");
			else if (!Confirmar417(p.Alma417, r.Elo.Id, true))
				Avisar(p, "Saga concluída. Este personagem já garantiu a recompensa.");
			else
			{
				Persistir(p);
				Avisar(p, "Saga concluída! Ao acordar, você recebe o BP assim que puder treinar fora da Sala.");
			}
		}
		Concluir(dono, r.Um);
		if (r.Parceiro != 0) Concluir(_players[r.Parceiro], r.Dois);
		return true;
	}

	private void LinhasAlem417(ServerPlayer p, Action<string, string> add)
	{
		if (p.Ficha.dead)
		{
			add("", PrazoEnma417(p));
			add("", "Para trabalhar, procure o Oni ao lado da mesa. Os serviços pagam até 15.000 zeni.");
			add("", "Treino, meditação e luta dão até 75 EXP de habilidade. As missões não dão BP.");
			if (p.Alma417.Criador.HasValue) add("", $"Reencarnação · base do criador {BaseDoEco417(p):N0} BP.");
			return;
		}
		if (_replays417.TryGetValue(p.Zone.Hash, out var r))
		{
			if (!r.Participante(p.Id)) return;
			add("", r.Elo.Nome);
			if (r.Ativa) add("", $"Combate {r.Indice + 1} de {r.Ordem.Length} · derrote o chefe para avançar.");
			else if (r.PodeAceitar(p.Id, NowMs())) add(r.Aceitar, "Aceitar o convite para a saga");
			else add("", "Aguardando o parceiro. O convite dura um minuto.");
			add(r.Cancelar, "Cancelar a repetição");
			return;
		}
		add("", "Sagas · uma recompensa de BP por personagem e saga, tanto no mundo quanto em meditação.");
		add("", "Acerte um chefe principal em três segundos diferentes ou cause 5% da vida em dano. Saibamens não contam.");
		bool naMente = NaMente(p);
		bool anfitriao = naMente && DimensaoMental.Anfitriao(p.Zone) == p.Id;
		if (!naMente) add("", "Para repetir uma saga vencida, entre em meditação profunda. Para jogar em dupla, meditem lado a lado.");
		else if (!anfitriao) add("", "Peça ao anfitrião para escolher a saga. Atualize este painel para aceitar o convite.");
		else if (p.CloneId != 0) add("", "Termine o combate atual antes de escolher uma saga.");
		foreach (var e in _cadeia)
		{
			bool vencida = _sagas.Do(e.Id)?.Fase == FaseDaSaga.Vencida;
			if (!vencida && !p.Alma417.Participou.Contains(e.Id)) continue;
			if (!vencida) add("", $"{e.Nome} · participação registrada. Aguarde a vitória da saga.");
			else
			{
				if (p.Alma417.Pagas.Contains(e.Id)) add("", $"{e.Nome} · recompensa recebida.");
				else if (p.Alma417.Participou.Contains(e.Id)) add("", $"{e.Nome} · recompensa aguardando ganho de BP fora da Sala.");
				else add("", $"{e.Nome} · recompensa disponível na primeira vitória com participação.");
				if (anfitriao && p.CloneId == 0) add($"alem:saga:{e.Id}", $"Repetir · {e.Nome}");
			}
		}
	}

	private void AcaoAlem417(ServerPlayer p, string cmd)
	{
		if (!NaMente(p)) return;
		if (_replays417.TryGetValue(p.Zone.Hash, out var atual) && cmd == atual.Cancelar) { CancelarReplay417(p); return; }
		if (!Disponivel417(p) || p.CloneId != 0) return;
		if (_replays417.TryGetValue(p.Zone.Hash, out var r))
		{
			if (cmd != r.Aceitar || !r.PodeAceitar(p.Id, NowMs())) return;
			if (!Presentes417(r, p.Zone) || _players[r.Dono].CloneId != 0) { CancelarReplay417(p); return; }
			ProximoChefe417(_players[r.Dono], r);
			return;
		}
		if (DimensaoMental.Anfitriao(p.Zone) != p.Id || Array.Find(_cadeia, e => cmd == $"alem:saga:{e.Id}") is not { } elo
			|| _sagas.Do(elo.Id)?.Fase != FaseDaSaga.Vencida || elo.Chefes.Length == 0) return;
		var outros = ZoneList(p.Zone.Hash).Where(x => x != p && EhPessoa(x)).ToList();
		var novo = new Replay417(elo, p.Id, outros.FirstOrDefault()?.Id ?? 0, NowMs());
		if (outros.Count > 1 || !Presentes417(novo, p.Zone))
		{
			Avisar(p, "Escolha uma saga sozinho ou com um parceiro vivo meditando ao seu lado.");
			return;
		}
		_replays417.Add(p.Zone.Hash, novo);
		if (outros.Count == 0) ProximoChefe417(p, novo);
		else Avisar(outros[0], $"{p.NomeVisto} convidou você para repetir {elo.Nome}. Abra o painel Mundo para aceitar em um minuto.");
	}
}
