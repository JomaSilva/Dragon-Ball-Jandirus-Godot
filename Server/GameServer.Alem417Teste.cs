using System.Text.Json;
using Jandirus.Core.Npc;
using Jandirus.Core.Stats;
using Jandirus.Core.Tech;
using Jandirus.Core.World;

namespace Jandirus.Server;

public partial class GameServer
{
	// (2026-12-16, o pedido 417) Sem mapa, rede, disco nem avancar o relogio do servidor.
	private void TesteAlem417(Action<bool, string> ok)
	{
		var op = new JsonSerializerOptions { IncludeFields = true };
		Alma417 Relogar(Alma417 a) => JsonSerializer.Deserialize<Alma417>(JsonSerializer.Serialize(a, op), op)!;
		var antiga = JsonSerializer.Deserialize<Alma417>("{}", op)!;
		long prazo = EsperaRestante417(antiga, 10_000);
		var salva = Relogar(antiga);
		ok(prazo == 900_000 && EsperaRestante417(salva, 909_999) == 1 && EsperaRestante417(salva, 910_000) == 0
			&& EsperaRestante417(salva, 1_000_000) == 0, "alem A1 quinze minutos com legado e relogio persistido");
		ok(!Alem.EmVisita(true, long.MaxValue) && !Interacoes.Aceita(Alem.TipoDoEnma, "enma_passe")
			&& Interacoes.De(Alem.TipoDoEnma).Any(x => x.Verbo == "enma_reviver" && x.Rotulo == "Voltar à vida após 15 minutos"),
			"alem A2 passe antigo e menu sem cobranca");

		static ServerPlayer Pessoa() => new() { Ficha = new Fighter { Race = "Human", BP = 1234, relBPmax = 100_000, BPBuffer = 200 } };
		bool heranca = true;
		foreach (string raca in new[] { "Android", "Bio-Android", "Neo Tuffle" })
		{
			var p = Pessoa();
			heranca &= BaseDoEco417(p) == 1234;
			GuardarCriador417(p);
			p.Race = raca;
			p.Ficha.BP = 2_000_000;
			GuardarCriador417(p);
			p.Alma417 = Relogar(p.Alma417);
			var eco = new Reencarnacao { BPAntigo = BaseDoEco417(p), Fracao = Alem.FracaoDaReencarnacao };
			heranca &= eco.BPDoNovo() == 123;
		}
		ok(heranca, "alem A3 tres derivados e reconversao usam BP do criador");
		bool pagou = ServicosDoAlem.Todos.Length == 7;
		foreach (var s in ServicosDoAlem.Todos)
		{
			var f = new FichaDoAlem();
			ServicosDoAlem.Pegar(f, s, 1000);
			pagou &= s.Recompensa <= 15_000 && ServicosDoAlem.Cumprir(f, 2000) == 15_000 && ServicosDoAlem.Cumprir(f, 2000) == 0 && f.Feitos == 1;
		}
		ok(pagou, "alem A4 sete servicos de quinze mil sem segundo pagamento");
		ok(Ensina417(TipoDeServico.Meditar) && Ensina417(TipoDeServico.Treinar) && Ensina417(TipoDeServico.Nocaute)
			&& !Ensina417(TipoDeServico.Entrega) && ExpDeServico417(100) == 75 && ExpDeServico417(2) == 2 && ExpDeServico417(-1) == 0,
			"alem A5 EXP de treino e luta respeita a barreira");

		var m = new Merito417();
		ok(!m.Acertar(1, 1, true) && !m.Acertar(1, 1000, true) && !m.Acertar(1, 2000, true) && !m.Participou,
			"alem A6 roubar golpe final de Saibaman nao da merito");
		m = new Merito417();
		bool valido = !m.Acertar(0, 0, false) && !m.Acertar(double.NaN, 0, false) && !m.Acertar(0.001, 1000, false)
			&& !m.Acertar(0.001, 1300, false) && !m.Acertar(0.001, 2000, false) && m.Acertar(0.001, 3000, false);
		ok(valido && new Merito417().Acertar(0.05, 1000, false) && !new Merito417().Acertar(0.0499, 1000, false),
			"alem A7 tres segundos de acertos ou cinco por cento de dano");
		ZoneKey z = ZoneKey.Premade("Earth");
		var a = new Vec2(20, 20);
		ok(Dupla417("A", "B", z, z, a, new Vec2(68, 20)) && !Dupla417("A", "B", z, z, a, new Vec2(69, 20))
			&& !Dupla417("A", "a", z, z, a, a) && !Dupla417("A", "B", z, ZoneKey.Premade("Vegeta"), a, a),
			"alem A8 dupla adjacente na mesma zona e contas distintas");
		var elo = new EloDaSaga
		{
			Id = "saiyajins",
			Chefes = [new() { Molde = "nappa" }, new() { Molde = "vegeta_saiyajin" }, new() { Molde = "saibaman_6", PlantadoPor = "nappa" }]
		};
		var r = new Replay417(elo, 5, 7, 2000);
		bool aceita = r.PodeAceitar(7, 61_999) && !r.PodeAceitar(7, 62_000) && !r.PodeAceitar(5, 59_000) && !r.PodeAceitar(8, 59_000);
		var outra = new Replay417(elo, 5, 7, 3000);
		aceita &= outra.Aceitar != r.Aceitar && outra.Cancelar != r.Cancelar;
		r.Corpo = 1005;
		ok(aceita && !r.PodeAceitar(7, 30_000) && r.Ordem[0].Molde == "saibaman_6" && elo.Chefes[0].Molde == "nappa",
			"alem A9 convite pessoal expira sem reordenar a saga global");

		var um = Pessoa();
		var dois = Pessoa();
		um.Ficha.IniciarRitmoDeTreino(nascimento: true);
		bool confirmou = Confirmar417(um.Alma417, elo.Id, true);
		um.Alma417 = Relogar(um.Alma417);
		double cedo = CreditarSaga417(um, elo.Id, false);
		double real = CreditarSaga417(um, elo.Id, true);
		um.Alma417 = Relogar(um.Alma417);
		bool repetiu = Confirmar417(um.Alma417, elo.Id, true);
		double mental = CreditarSaga417(um, elo.Id, true);
		ok(confirmou && !repetiu && cedo == 0 && real > 0 && mental == 0 && um.Ficha.BP == 1234 + real && um.Ficha.BPBuffer == 200
			&& um.Ficha.segundosDeTreino == 0, "alem A10 mundo e replay pagam uma vez com logout e preservam o buffer");

		r.Um.Acertar(0.1, 1000, false);
		bool ausente = Confirmar417(dois.Alma417, elo.Id, r.Dois.Participou);
		double semJogar = CreditarSaga417(dois, elo.Id, true);
		r.Dois.Acertar(0.1, 1000, false);
		Confirmar417(dois.Alma417, elo.Id, r.Dois.Participou);
		dois.Ficha.dead = true;
		double morto = CreditarSaga417(dois, elo.Id, true);
		dois.Ficha.dead = false;
		dois.Ficha.zoneMasteryMult = 2;
		double sala = CreditarSaga417(dois, elo.Id, true);
		dois.Ficha.zoneMasteryMult = 1;
		dois.Ficha.relBPmax = dois.Ficha.BP;
		double teto = CreditarSaga417(dois, elo.Id, true);
		dois.Alma417 = Relogar(dois.Alma417);
		dois.Ficha.relBPmax = 100_000;
		double dupla = CreditarSaga417(dois, elo.Id, true);
		ok(!ausente && semJogar == 0 && morto == 0 && sala == 0 && teto == 0 && dupla > 0 && dois.Ficha.BP == 1234 + dupla
			&& CreditarSaga417(dois, elo.Id, true) == 0, "alem A11 dupla so paga ao ativo e espera sair do teto da morte e da Sala");

		bool ligado = CorteDaSaga.Ligado;
		try
		{
			CorteDaSaga.Ligado = true;
			var espera = Pessoa();
			var f = espera.Ficha;
			f.BP = Jandirus.Core.Forms.Catalogo.PortaSsj1 - 1;
			f.relBPmax = f.BP * 2;
			f.IniciarRitmoDeTreino(nascimento: true);
			Confirmar417(espera.Alma417, elo.Id, true);
			double baseAnterior = f.BP;
			for (int i = 0; i < 10; i++)
			{
				CreditarSaga417(espera, elo.Id, true);
				f.PassoDoTreino(0.2, false);
			}
			bool semTreino = f.BP == baseAnterior && f.segundosDeTreino == 0 && f.BPBuffer == 200 && espera.Alma417.Pagas.Count == 0;
			var pronto = Pessoa().Ficha;
			pronto.IniciarRitmoDeTreino(nascimento: true);
			var (pausa, tempo) = (pronto.Gaintimer, pronto.Buffertimer);
			double credito = pronto.GanhoDaSaga417(250);
			pronto.PassoDoTreino(0.2, false);
			ok(semTreino && credito > 0 && pronto.segundosDeTreino == 0 && pronto.BPBuffer == 200
				&& pronto.Gaintimer == pausa && pronto.Buffertimer == tempo, "alem A12 premio e espera nao contam treino parado");
		}
		finally { CorteDaSaga.Ligado = ligado; }

		var dono = new ServerPlayer { Id = 47, CloneId = 18, Zone = z };
		var npc = new ServerPlayer { Id = 18, DonoDoClone = 47, Zone = z };
		bool comum = !VitoriaDoReplay417(dono, npc);
		dono.CloneId = 0;
		bool removido = VitoriaDoReplay417(dono, npc);
		dono.CloneId = 19;
		ok(comum && removido && VitoriaDoReplay417(dono, npc), "alem A13 retorno repetido nao paga a lembranca avulsa");
	}
}
