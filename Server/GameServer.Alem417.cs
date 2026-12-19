using Jandirus.Core.Npc;
using Jandirus.Core.Stats;
using Jandirus.Core.World;

namespace Jandirus.Server;

// (2026-12-16, o pedido 417) Vai no CharacterSave, separado do corpo. Nem a copia de um hospedeiro
// (2026-12-16, o pedido 417) nem as trocas de corpo levam consigo o premio da saga ou o BP do criador. Outra vaga comeca vazia.
public sealed class Alma417
{
	public long EnmaEm;
	public double? Criador;
	public HashSet<string> Participou = [];
	public HashSet<string> Pagas = [];
}

public partial class GameServer
{
	private const long EsperaEnma417 = 15 * 60_000;

	private static long EsperaRestante417(Alma417 alma, long agora)
	{
		// (2026-12-16, o pedido 417) Ficha antiga sem data de morte ganha um prazo uma so vez. Conta o tempo fora do jogo.
		if (alma.EnmaEm <= 0) alma.EnmaEm = agora + EsperaEnma417;
		return Math.Max(0, alma.EnmaEm - agora);
	}

	private static string PrazoEnma417(ServerPlayer p)
	{
		if (p.Ficha.aged_out) return "A velhice encerrou esta vida. Você ainda pode reencarnar.";
		long segundos = (EsperaRestante417(p.Alma417, NowMs()) + 999) / 1000;
		if (segundos > 0) return $"Enma revive de graça após 15 minutos. Faltam {segundos / 60}:{segundos % 60:00}.";
		if (p.Karma < 0 || p.Ficha.hell_lockout_until > NowMs()) return "O prazo terminou. Cumpra a pena no Inferno antes de voltar.";
		return "O prazo terminou. Fale com Enma para voltar à vida de graça.";
	}

	private static double BaseDoEco417(ServerPlayer p)
	{
		if (p.Alma417.Criador is double bp && double.IsFinite(bp) && bp >= 0) return bp;
		// (2026-12-16, o pedido 417) Sem registro do criador em saves anteriores, preserva a base que ja valia.
		return p.Ficha.BP;
	}

	private static void GuardarCriador417(ServerPlayer p)
	{
		// (2026-12-16, o pedido 417) Uma segunda conversao nao transforma o piso do primeiro laboratorio em heranca.
		p.Alma417.Criador ??= Math.Max(0, p.Ficha.BP);
	}

	private static bool Ensina417(TipoDeServico tipo) =>
		tipo is TipoDeServico.Treinar or TipoDeServico.Meditar or TipoDeServico.Nocaute;

	private static double ExpDeServico417(double restante) => Math.Clamp(restante, 0, 75);

	private void EnsinarNoAlem417(ServerPlayer p, ServicoDoAlem s)
	{
		if (!Ensina417(s.Tipo)) return;
		if (_skills != null && p.Livro != null && p.Niveis.FatorDeGanho > 0)
		{
			// (2026-12-16, o pedido 417) Prioriza a arvore do servico. Se ela estiver completa, usa a
			// (2026-12-16, o pedido 417) primeira habilidade aprendida com margem. O proprio Efetor aplica o degrau no proximo passe.
			string ramo = s.Tipo == TipoDeServico.Meditar ? "/KiSkill/" : "/MartialSkill/";
			foreach (string path in p.Livro.Aprendidas.OrderByDescending(x => x.Contains(ramo, StringComparison.Ordinal))
						.ThenBy(x => x, StringComparer.Ordinal))
			{
				var (exp, barreira) = p.Niveis.Andamento(_skills, path);
				double quanto = ExpDeServico417(barreira - exp);
				if (quanto <= 0 || !p.Niveis.Creditar(path, quanto / p.Niveis.FatorDeGanho)) continue;
				Avisar(p, $"Lição do Outro Mundo · {_skills.Get(path)?.Nome ?? path} +{quanto:0.##} EXP.");
				return;
			}
		}
		Avisar(p, "Você não tem habilidade aprendida com espaço para EXP.");
	}

	private sealed class Merito417
	{
		private long _ultimo = -1;
		private int _golpes;
		private double _dano;
		public bool Participou => _golpes >= 3 || _dano >= 0.05;

		public bool Acertar(double fracao, long agora, bool plantado)
		{
			if (plantado || !double.IsFinite(fracao) || fracao <= 0 || Participou) return false;
			_dano += Math.Min(1, fracao);
			if (_ultimo != agora / 1000)
			{
				_ultimo = agora / 1000;
				_golpes++;
			}
			return Participou;
		}
	}

	// (2026-12-16, o pedido 417) O estado parcial e da sessao, o merito confirmado vai pro personagem.
	// (2026-12-16, o pedido 417) A vitoria global fica em EstadoDoElo. Quem saiu antes da queda do ultimo chefe recebe ao voltar.
	private readonly Dictionary<(int, string), Merito417> _merito417 = [];

	private static bool MeritoConfirmado417(Alma417 alma, string id, bool venceu) =>
		venceu && alma.Participou.Contains(id) && !alma.Pagas.Contains(id);

	private static bool Confirmar417(Alma417 alma, string id, bool participou) =>
		participou && alma.Participou.Add(id);

	private static double VidaDaSaga417(ServerPlayer alvo) =>
		alvo.Papel != null && (alvo.Papel.DaSaga || alvo.DonoDoClone != 0)
			? alvo.Combate.Corpo.Partes.Where(x => !x.Aninhado).Sum(x => x.Vida) : 0;

	private void GolpeSaga417(ServerPlayer p, ServerPlayer alvo, double dano)
	{
		if (!(dano > 0) || alvo.Papel == null || p.Peer == null || p.Ficha.dead || !p.Zone.Equals(alvo.Zone) || !EhPessoa(p)) return;
		Merito417 m;
		EloDaSaga elo;
		ChefeDaSaga? chefe;
		bool mental = NaMente(p);
		if (mental)
		{
			if (!_replays417.TryGetValue(p.Zone.Hash, out var r) || alvo.Id != r.Corpo || !r.Ativa) return;
			if (p.Id == r.Dono) m = r.Um;
			else if (p.Id == r.Parceiro) m = r.Dois;
			else return;
			elo = r.Elo;
			chefe = r.Ordem[r.Indice];
		}
		else
		{
			if (!alvo.Papel.DaSaga) return;
			EloDaSaga? atual = Array.Find(_cadeia, e => _sagas.Do(e.Id) is { Fase: FaseDaSaga.EmCurso } est
				&& est.Chefes.Exists(c => c.Corpo == alvo.Id && c.Fase == FaseDoChefe.NoMundo));
			if (atual == null || p.Alma417.Participou.Contains(atual.Id)) return;
			elo = atual;
			chefe = Array.Find(elo.Chefes, x => x.Molde == alvo.Papel.Molde.Id);
			if (!_merito417.TryGetValue((p.Id, elo.Id), out var achado)) _merito417[(p.Id, elo.Id)] = achado = new();
			m = achado;
		}
		if (chefe == null || m.Participou) return;
		double vida = alvo.Combate.Corpo.Partes.Where(x => !x.Aninhado).Sum(x => x.VidaMax);
		if (!m.Acertar(dano / Math.Max(1, vida), NowMs(), chefe.PlantadoPor.Length > 0)) return;
		Avisar(p, $"Participação confirmada em {elo.Nome}. A recompensa depende da vitória da saga.");
		if (!mental && Confirmar417(p.Alma417, elo.Id, true)) Persistir(p);
	}

	private static double PremioDaSaga417(Fighter f)
	{
		// (2026-12-16, o pedido 417) A mesma duracao de uma vitoria mental de forca igual, sem somar
		// (2026-12-16, o pedido 417) tempo, peso, lugar ou o BP guardado no buffer. A curva racial e os bloqueios continuam valendo.
		double passes = MenteOponentes.SegundosDeTreinoDaVitoria / SegundosPorFicha;
		double bruto = f.BpGainBase() * GainKnobs.BPTick * f.TrainMod * f.Egains * GainKnobs.GlobalTrainGain
					 * f.racialGanhoDeTreino * (6d / (1 + Math.Log(2))) * passes / 9;
		return f.GanhoDaSaga417(bruto);
	}

	private static double CreditarSaga417(ServerPlayer p, string id, bool venceu)
	{
		if (p.Ficha.dead || p.Ficha.KO || !MeritoConfirmado417(p.Alma417, id, venceu)) return 0;
		double ganho = PremioDaSaga417(p.Ficha);
		if (!(ganho > 0)) return 0;
		p.Alma417.Pagas.Add(id);
		p.Ficha.BP += ganho;
		return ganho;
	}

	private void PremiarSagas417(ServerPlayer p)
	{
		if (p.Peer == null || p.Ficha.dead || p.Ficha.KO || p.Alma417.Participou.Count <= p.Alma417.Pagas.Count) return;
		if (OcupadoPorFusao(p.Id) || PosseDoTuffleDe(p.Id) != null || NaMente(p) || p.PossuidoPor != 0
			|| p.PersonagemConsumido || FichaDeVerdade(p) != p.Ficha || NaLiga412(p)) return;
		foreach (var elo in _cadeia)
		{
			double ganho = CreditarSaga417(p, elo.Id, _sagas.Do(elo.Id)?.Fase == FaseDaSaga.Vencida);
			if (!(ganho > 0)) continue;
			p.Ficha.Statify();
			p.SigAtributos = "";
			Persistir(p);
			MandarFicha(p);
			Avisar(p, $"{elo.Nome} · vitória da saga! +{ganho:N2} BP. Repetir não paga de novo.");
		}
	}
}
