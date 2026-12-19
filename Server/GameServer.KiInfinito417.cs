// (2026-12-16, o pedido 417) A regra depende do corpo atual. Nao apaga nem recalcula os pontos de uma tecnica antiga.
using Jandirus.Core.Skills;

namespace Jandirus.Server;
public sealed partial class GameServer
{
	private const string LimiteDeKi417 = "Energia infinita limita o custo a 20 de Ki. Edite a técnica e redistribua os pontos.";
	private static bool CabeKi417(ServerPlayer p, double custo) =>
		!p.Ficha.AndroideInfinito || double.IsFinite(custo) && custo >= TecnicaCustomizada.KiPiso && custo <= TecnicaCustomizada.KiPadrao;

	private static bool PodePassarKi417(ServerPlayer mestre, ServerPlayer aluno, TecnicaCustomizada t) =>
		CabeKi417(mestre, t.CustoKi) && CabeKi417(aluno, t.CustoKi);

#if DEBUG
	private void TesteKiInfinito417(Action<bool, string> ok)
	{
		var p = new ServerPlayer { Ficha = new() { AndroideInfinito = true }, Mesa = new TecnicaCustomizada { Id = 1 } };
		var outro = new ServerPlayer { Ficha = new() { AndroideAbsorcao = true }, Mesa = new TecnicaCustomizada { Id = 1 } };
		ComprarNaMesa(p, "DanoMais");
		ComprarNaMesa(p, "KiMais");
		ok(p.Mesa is { Gasto: 1, CustoKi: 20, BaseDano: .9 }, "KI417.1 energia infinita nao financia potencia");
		ComprarNaMesa(outro, "DanoMais");
		ComprarNaMesa(outro, "KiMais");
		ok(outro.Mesa is { Gasto: 0, CustoKi: 60 }, "KI417.2 absorcao continua pagando Ki");
		var antiga = new TecnicaCustomizada { Criada = true, Id = 1, CustoKi = 60, BaseDano = 1.2 };
		p.Customizadas.Add(antiga);
		p.Mesa = antiga.Clonar();
		ComprarNaMesa(p, "KiMenos");
		ok(p.Mesa is { CustoKi: 20, Gasto: 1 } && CabeKi417(p, p.Mesa.CustoKi) && antiga.CustoKi == 60 && antiga.BaseDano == 1.2,
			"KI417.3 redistribui no rascunho sem estragar a original");
		ok(!PodePassarKi417(outro, p, antiga) && !PodePassarKi417(p, outro, antiga) && PodePassarKi417(outro, p, p.Mesa!),
			"KI417.4 nem oferecer nem aceitar acima do teto");
		ok(!CabeKi417(p, 60) && !CabeKi417(p, double.NaN) && !CabeKi417(p, double.PositiveInfinity)
			&& CabeKi417(outro, 1020), "KI417.5 revalida apos mudar de corpo");
	}
#endif
}
