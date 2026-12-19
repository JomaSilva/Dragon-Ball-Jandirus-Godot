using Jandirus.Core.Magic;
using Jandirus.Core.Stats;

namespace Jandirus.Server;

public sealed partial class GameServer
{
	// (2026-12-16, o pedido 417) Os quatro premios pertencem ao personagem. A reserva fica separada de todos eles.
	private const string Terra417 = "vigor_terra", Namek417 = "vigor_namek";
	private const string CorpoIndisponivel417 = "Volte de pé e no seu próprio corpo para receber o benefício.";

	private bool CorpoEmprestado417(ServerPlayer p) =>
		p.PersonagemConsumido || p.PossuidoPor != 0 || OcupadoPorFusao(p.Id) || NaMente(p) || PosseDoTuffleDe(p.Id) != null || NaLiga412(p);

	private void AtualizarTreino417(ServerPlayer p)
	{
		p.Ficha.Statify();
		RepercutirPoder(p);
		RecalcularVelocidade(p);
		p.SigAtributos = "";
		MandarFicha(p);
		if (EhJogador(p)) Persistir(p);
	}

	private static IEnumerable<DesejoDef> DesejosTreino417(SetDeEsferas s)
	{
		if (Desejos.PoderVerdadeiro(s.Poder, s.Desejos) < 3) yield break;
		if (!s.Eterno && EhSetDeJogador(s) && s.ZonaNome == "Earth")
			yield return new DesejoDef {
				Id = Terra417, Nome = "Força da Terra", Patamar = 3,
				Desc = "+8% nos oito atributos antes da curva de combate. Uma vez por personagem."
			};
		if (s.Eterno && (s.Id == 0 || (EhCopia(s) && s.Base == 0)) && s.ZonaNome == "Namek")
			yield return new DesejoDef {
				Id = Namek417, Nome = "Bênção de Porunga", Patamar = 3,
				Desc = "+4% de movimento, regeneração de vida e Ki e domínio de formas por pedido. Até cinco pedidos, com o limite de +20%."
			};
	}

	private static string? RecusaDoDesejo417(Fighter f, string id) => id switch
	{
		Terra417 when f.terra417 => "Você já recebeu a força da Terra.",
		Namek417 when f.porunga417 >= 5 => "Você já recebeu as cinco bênçãos de Porunga.",
		_ => null
	};

	private static bool DarDesejo417(Fighter f, SetDeEsferas s, string id)
	{
		if (!DesejosTreino417(s).Any(d => d.Id == id) || RecusaDoDesejo417(f, id) != null) return false;
		if (id == Terra417) f.terra417 = true;
		else f.porunga417++;
		return true;
	}

	private bool ConcederDesejo417(ServerPlayer p, SetDeEsferas s, string id)
	{
		if (CorpoEmprestado417(p) || p.Ficha.dead || p.Ficha.KO) { Avisar(p, CorpoIndisponivel417); return false; }
		if (!DarDesejo417(p.Ficha, s, id))
		{
			Avisar(p, RecusaDoDesejo417(p.Ficha, id) ?? "Esse dragão não concede essa bênção.");
			return false;
		}
		AtualizarTreino417(p);
		Avisar(p, id == Terra417 ? "Força da Terra! +8% nos oito atributos."
			: $"Bênção de Porunga! +{4 * p.Ficha.porunga417}% de movimento, regeneração de vida e Ki e domínio de formas.");
		return true;
	}

	private void LinhasTreino417(ServerPlayer p, Action<string, string> add)
	{
		var f = p.Ficha;
		long agora = NowMs();
		add("", "Treino focado, trocas de golpes e desafios contam como atividade.");
		add("", f.EnsinoExclusivo417 ? "Você pode ensinar técnicas exclusivas, respeitando as regras de cada técnica."
			: $"Ensino • BP conquistado {Math.Min(100, Math.Floor(f.bpConquistado417 / 750))}% • Atividade {Math.Min(120, (int)(f.atividade417 / 60))}/120 min");
		if (!f.EnsinoExclusivo417) add("", "São necessários 75 mil de BP conquistados e 2 h de atividade com este personagem.");
		add("", f.agua417 ? "Água Ultra Divina • +5% de ganho de BP, domínio da gravidade e regeneração de vida e Ki."
			: f.RecusaDaAgua417() ?? "Enfrente a prova da Água Ultra Divina no Mirante.");
		add("", f.guru417 ? "Guru • +20% de velocidade de carga e +10% de ganho de BP, domínio da gravidade e regeneração de Ki."
			: f.RecusaDoGuru417() ?? "Procure o Grande Patriarca em Namek.");
		add("", f.terra417 ? "Terra • +8% nos oito atributos." : "Peça ao dragão da Terra +8% nos oito atributos.");
		add("", $"Porunga • {f.porunga417}/5 pedidos • +{4 * f.porunga417}% de movimento, regeneração de vida e Ki e domínio de formas.");
		add("", $"Potencial • {Math.Floor(f.Pronto417 * 100)}% pronto • {f.Liberacao417:0.00}x agora • {f.Maximo417:0.00}x com 6 h de atividade.");
		if (BloqueioDaMagia417(p) is { } motivo) add("", motivo);
		else if (agora < p.ConfirmaMagia417)
		{
			add("", "A retirada usa todo o potencial guardado, zera o preparo e inicia 1 h de recarga.");
			if (f.Pronto417 < 1) add("", "Se retirar cedo, você perde parte do bônus de magia.");
			add("treino:confirmar", "Confirmar retirada");
			add("treino:cancelar", "Continuar guardando");
		}
		else add("treino:magia", "Despertar interior");
		LinhasRival417(p, agora, add);
	}

	private void AcaoTreino417(ServerPlayer p, string cmd)
	{
		if (p.Ficha.dead || p.Ficha.KO || CorpoEmprestado417(p)) { Avisar(p, CorpoIndisponivel417); return; }
		long agora = NowMs();
		if (cmd == "treino:cancelar") { p.ConfirmaMagia417 = 0; return; }
		if (cmd is "treino:magia" or "treino:confirmar")
		{
			if (BloqueioDaMagia417(p) is { } motivo) { Avisar(p, motivo); return; }
			if (cmd == "treino:magia") { p.ConfirmaMagia417 = agora + 30_000; return; }
			if (agora >= p.ConfirmaMagia417) { Avisar(p, "Reabra o Despertar interior para confirmar a retirada."); return; }
			p.ConfirmaMagia417 = 0;
			LiberarOPotencial(p, p, p.Ficha.Liberacao417);
			return;
		}
		AcaoRival417(p, cmd, agora);
	}
}
