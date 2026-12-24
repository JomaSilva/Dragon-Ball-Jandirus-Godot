using Jandirus.Core.Social;
using Jandirus.Core.Stats;

namespace Jandirus.Server;

public sealed partial class GameServer
{
	// (2026-12-16, o pedido 417) A assinatura identifica a vaga. A mesma chave nos dois personagens distingue cada acordo e impede heranca da vaga.
	private const long RecargaDoPar417 = 6 * 3600_000;
	private const double ExtraDoPar417 = 0.50;
	private static bool Pactuados417(ServerPlayer a, ServerPlayer b) =>
		a != b && a.Ficha.pacto417.Length > 0 && a.Ficha.pacto417 == b.Ficha.pacto417
		&& a.Ficha.par417 == b.Assinatura && b.Ficha.par417 == a.Assinatura
		&& !string.Equals(a.Conta, b.Conta, StringComparison.OrdinalIgnoreCase);

	private static bool Livre417(ServerPlayer a, long agora) => a.Ficha.par417.Length == 0 && a.Ficha.trocaDoPar417 <= agora;

	private bool Presente417(ServerPlayer a) => EhJogador(a) && EhPessoa(a) && !a.Ficha.KO && !a.Ficha.dead && !CorpoEmprestado417(a);

	private static int Afinidade417(ServerPlayer a, ServerPlayer b) =>
		Math.Min(a.Social.Familiaridade(b.Assinatura), b.Social.Familiaridade(a.Assinatura));

	private bool PodemPactuar417(ServerPlayer a, ServerPlayer b, long agora) =>
		a != b && Presente417(a) && Presente417(b) && AoAlcanceDaTeclaE(a, b)
		&& !string.Equals(a.Conta, b.Conta, StringComparison.OrdinalIgnoreCase) && !MesmoIp(a, b)
		&& Livre417(a, agora) && Livre417(b, agora) && Afinidade417(a, b) >= Convivio.FamiliaridadeExigida(Relacao.RivalBom);

	private static void LimparExtra417(ServerPlayer p)
	{
		p.AlvoRival417 = 0;
		p.ReservaRival417 = 0;
	}

	private static void MudarPar417(ServerPlayer p, ServerPlayer? outro, string chave, long agora)
	{
		Fighter f = p.Ficha;
		f.par417 = outro?.Assinatura ?? "";
		f.nomeDoPar417 = outro?.Name ?? "";
		f.pacto417 = chave;
		if (outro != null) f.trocaDoPar417 = agora + RecargaDoPar417;
		p.ConviteRival417 = 0;
		LimparExtra417(p);
	}

	private void LinhasRival417(ServerPlayer p, long agora, Action<string, string> add)
	{
		add("", "Rival de treino • +50% de BP só nas trocas ativas entre os dois. Inspirado continua exclusivo do treino individual.");
		if (p.Ficha.par417.Length > 0 && CorpoDaAssinatura(p.Ficha.par417) is { } antigo && !Pactuados417(p, antigo))
			MudarPar417(p, null, "", agora);
		if (p.Ficha.par417.Length > 0)
		{
			add("", $"Seu rival de treino é {p.Ficha.nomeDoPar417}.");
			add("treino:romper", "Encerrar a rivalidade de treino");
		}
		if (p.Ficha.trocaDoPar417 > agora)
			add("", $"Novo acordo disponível em {Math.Ceiling((p.Ficha.trocaDoPar417 - agora) / 60_000d)} min. Encerrar mantém a espera.");
		if (!Livre417(p, agora)) return;
		add("", "O acordo exige 15 de convívio de ambos, dura até alguém encerrar e impede trocas por 6 h após o aceite.");
		if (p.ConviteRival417 > agora && _players.TryGetValue(p.Proponente417, out var remetente) && PodemPactuar417(p, remetente, agora))
		{
			add("treino:aceitar:" + p.CodigoRival417, $"Aceitar o convite de {remetente.NomeVisto}");
			add("treino:recusar:" + p.CodigoRival417, "Recusar o convite");
		}
		bool perto = false;
		foreach (var outro in _players.Values)
		{
			if (p == outro || !AoAlcanceDaTeclaE(p, outro) || !Presente417(outro) || MesmoIp(p, outro)) continue;
			perto = true;
			if (PodemPactuar417(p, outro, agora))
				add("treino:convidar:" + outro.Id, $"Convidar {outro.NomeVisto} para rival de treino");
			else if (Livre417(outro, agora))
				add("", $"{outro.NomeVisto} • convívio mútuo {Afinidade417(p, outro)}/15");
			else add("", $"{outro.NomeVisto} já tem rival ou aguarda para trocar.");
		}
		if (!perto) add("", "Aproxime-se de outro jogador para enviar o convite.");
	}

	private void AcaoRival417(ServerPlayer p, string cmd, long agora)
	{
		if (!Presente417(p)) return;
		if (cmd == "treino:romper" && p.Ficha.par417.Length > 0)
		{
			if (CorpoDaAssinatura(p.Ficha.par417) is { } par && Pactuados417(p, par))
			{
				MudarPar417(par, null, "", agora);
				Avisar(par, "A rivalidade de treino terminou.");
				if (EhJogador(par)) Persistir(par);
			}
			MudarPar417(p, null, "", agora);
			Persistir(p);
			return;
		}
		if (!Livre417(p, agora)) return;
		const string convite = "treino:convidar:";
		if (cmd.StartsWith(convite, StringComparison.Ordinal) && int.TryParse(cmd[convite.Length..], out int id))
		{
			if (!_players.TryGetValue(id, out var alvo) || !PodemPactuar417(p, alvo, agora)) return;
			if (alvo.ConviteRival417 > agora) { Avisar(p, "Essa pessoa já tem um convite pendente."); return; }
			alvo.Proponente417 = p.Id;
			alvo.ConviteRival417 = agora + 60_000;
			alvo.CodigoRival417 = Guid.NewGuid().ToString("N");
			Avisar(alvo, $"{p.NomeVisto} quer ser seu rival. Abra Rivais e treino perto dele e responda em 60 s.");
			Avisar(p, "Convite enviado. Fiquem perto até o aceite.");
			return;
		}
		if (agora >= p.ConviteRival417) return;
		if (cmd == "treino:recusar:" + p.CodigoRival417) { p.ConviteRival417 = 0; return; }
		if (cmd != "treino:aceitar:" + p.CodigoRival417 || !_players.TryGetValue(p.Proponente417, out var outro)
			|| !PodemPactuar417(p, outro, agora)) return;
		string chave = Guid.NewGuid().ToString("N");
		MudarPar417(p, outro, chave, agora);
		MudarPar417(outro, p, chave, agora);
		Persistir(p);
		Persistir(outro);
		Avisar(p, $"Acordo confirmado com {outro.NomeVisto}.");
		Avisar(outro, $"Acordo confirmado com {p.NomeVisto}.");
	}

	// (2026-12-16, o pedido 417) Cada lado tem de ter atacado o outro nos ultimos 3 s. O PvP comum conserva sua propria janela.
	private bool Recente417(ServerPlayer a, ServerPlayer b, long agora) =>
		_ultimoAtaque.TryGetValue((a.Id, b.Id), out long t) && t <= agora && agora - t <= GainKnobs.SegundosDeLutaQuente * 1000;

	private bool RivalAtivo417(ServerPlayer a, ServerPlayer b, long agora) =>
		Pactuados417(a, b) && a.Zone.Hash == b.Zone.Hash && Recente417(a, b, agora) && Recente417(b, a, agora)
		&& Presente417(a) && Presente417(b) && !MesmoIp(a, b);

	private double FatorRival417(ServerPlayer a, ServerPlayer b)
	{
		if (!RivalAtivo417(a, b, a.TrocouEm))
		{
			LimparExtra417(a);
			LimparExtra417(b);
			return 1;
		}
		a.AlvoRival417 = b.Id;
		b.AlvoRival417 = a.Id;
		return 1 + ExtraDoPar417;
	}

	// (2026-12-16, o pedido 417) O fator comum do primeiro contato continua no pacote. So o extra acompanha o alvo atual do raio.
	private static void ContatoDeKi417(PacoteDeKi pacote, ServerPlayer dono, ServerPlayer? alvo, double fator)
	{
		bool par = fator > 0 && alvo != null && dono.AlvoRival417 != 0 && dono.AlvoRival417 == alvo.Id && alvo.AlvoRival417 == dono.Id;
		pacote.ParDeKi417 = par ? alvo!.Id : 0;
		if (pacote.Fator <= 0 && fator > 0) pacote.Fator = par ? fator / (1 + ExtraDoPar417) : fator;
	}

	private double FatorDoKi417(PacoteDeKi pacote, ServerPlayer dono) =>
		pacote.ParDeKi417 != 0 && pacote.ParDeKi417 == dono.AlvoRival417 && ReservaComRival417(dono, NowMs())
			? pacote.Fator * (1 + ExtraDoPar417) : pacote.Fator;

	private bool ReservaComRival417(ServerPlayer p, long agora) =>
		p.AlvoRival417 != 0 && _players.TryGetValue(p.AlvoRival417, out var o) && o.AlvoRival417 == p.Id && RivalAtivo417(p, o, agora);
}
