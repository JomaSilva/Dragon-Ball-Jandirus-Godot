using Jandirus.Core.Skills;
using Jandirus.Core.Stats;
using Jandirus.Core.World;

namespace Jandirus.Server;

public sealed partial class GameServer
{
#if DEBUG
	// (2026-12-16, o pedido 417) A bancada de universo usa os mesmos filtros, catalogo, ficha e relogios de producao.
	private void TesteTreino417(Action<bool, string> ok)
	{
		static bool Perto(double a, double b) => Math.Abs(a - b) < 1e-8;
		static Fighter Novo(double bp = 2000)
		{
			var f = new Fighter { Race = "Human", Class = "Normal", BP = bp, relBPmax = 1e12 };
			f.IniciarRitmoDeTreino(nascimento: true);
			return f;
		}

		var alto = Novo(10_000_000);
		alto.ContarAtividade417(7200);
		ok(!alto.EnsinoExclusivo417 && alto.bpConquistado417 == 0 && alto.RecusaDaAgua417() != null && alto.RecusaDoGuru417() != null,
			"T417.1 nascimento alto e horas sem conquista nao substituem BP ganho");
		var f = Novo();
		f.hiddenpotential = 300;
		f.bpConquistado417 = 499.99;
		bool antes = f.ReceberAgua417();
		f.bpConquistado417 = 500;
		ok(!antes && f.ReceberAgua417() && !f.ReceberAgua417() && f.BP == 2150 && f.bpConquistado417 == 500 && f.hiddenpotential == 300,
			"T417.2 Agua exige 500, entrega 150 uma vez e preserva o banco");
		f.bpConquistado417 = 14999.99;
		antes = f.ReceberGuru417();
		f.bpConquistado417 = 15_000;
		ok(!antes && f.ReceberGuru417() && !f.ReceberGuru417() && f.Carga417 == 1.2 && f.hiddenpotential == 300,
			"T417.3 Guru exige quinze mil e acelera a carga sem consumir potencial");
		var controle = Novo();
		f.Planetgrav = controle.Planetgrav = 3;
		f.GravGain();
		controle.GravGain();
		ok(Perto(f.BpGainBase() / controle.BpGainBase(), 1.15) && Perto((f.GravMastered - 1) / (controle.GravMastered - 1), 1.15),
			"T417.4 Agua mais Guru somam quinze por cento no BP e na maestria");
		f.bpConquistado417 = 75_000;
		f.ContarAtividade417(7199.8);
		antes = f.EnsinoExclusivo417;
		f.ContarAtividade417(0.2);
		ok(!antes && f.EnsinoExclusivo417 && f.atividade417 == 7200, "T417.5 ensino exige tambem duas horas ativas");
		alto.bpConquistado417 = 74999.99;
		ok(!alto.EnsinoExclusivo417, "T417.6 ensino exige setenta e cinco mil conquistados");
		if (_skills == null) CarregarSkills();
		ok(_skills != null && Treino417.Exclusiva(_skills, "/datum/skill/shunkanido")
			&& Treino417.Exclusiva(_skills, "/datum/skill/kai/Teleport") && !Treino417.Exclusiva(_skills, "/datum/skill/Magic_Workout"),
			"T417.7 ensino distingue IT e Kai Kai das tecnicas compartilhadas");
		ok(_skills?.Get(Treino417.Despertar) is { Ensinavel: false, Tier: 3, Ligada: true } despertar
			&& despertar.PreReqs.Contains("/datum/skill/Magic_Workout") && _skills.Get(Treino417.Raiz)!.Galhos.Contains(despertar.Path),
			"T417.8 magia disponivel na arvore sem outorga do Kai");
		var mestre = new ServerPlayer { Id = -7411, Name = "Teste", Conta = "mestre", Slot = 0, Ficha = Novo(), Livro = new SkillBook() };
		var aluno = new ServerPlayer { Id = -7412, Name = "Teste2", Conta = "aluno", Slot = 0, Ficha = Novo(), Livro = new SkillBook() };
		mestre.Zone = aluno.Zone = ZoneKey.Premade("Earth");
		mestre.Livro.Dar("/datum/skill/shunkanido");
		aluno.Livro.Conceder(10);
		var it = _skills?.Get("/datum/skill/shunkanido");
		var semTempo = AvaliarLicao(mestre, aluno, it, false);
		mestre.Ficha.atividade417 = 7200;
		mestre.Ficha.bpConquistado417 = 75_000;
		ok(semTempo == RecusaDeLicao.TreinoInsuficiente && AvaliarLicao(mestre, aluno, it, false) == RecusaDeLicao.Pode,
			"T417.16 ensino reavalia a experiencia do mestre na licao de IT");
		var terra = new SetDeEsferas { Id = 2, ZonaNome = "Earth", Poder = 1e5 };
		var namek = new SetDeEsferas { Id = 0, Eterno = true, ZonaNome = "Namek", Poder = 2_000_000, Desejos = 3 };
		f.Statify();
		double tecnica = f.Rtechnique;
		bool uma = !DarDesejo417(f, namek, Terra417) && DarDesejo417(f, terra, Terra417) && !DarDesejo417(f, terra, Terra417);
		f.Statify();
		f.Statify();
		ok(uma && Perto(f.Rtechnique, 1.08 * tecnica) && Perto(f.Etechnique, StatCurves.StatCap(1.08 * tecnica)),
			"T417.9 Terra uma vez antes da curva sem multiplicar novamente");
		bool cinco = !DarDesejo417(f, terra, Namek417);
		for (int i = 1; i <= 5; i++) cinco &= DarDesejo417(f, namek, Namek417) && Perto(f.Porunga417, 1 + i * 0.04);
		ok(cinco && !DarDesejo417(f, namek, Namek417) && f.porunga417 == 5 && Perto(f.Vida417, 1.25) && Perto(f.Ki417, 1.35),
			"T417.10 Porunga cinco pedidos e regeneracoes aditivas");
		var copia = new SetDeEsferas { Id = 6001, Base = 0, SoDe = "eu", Eterno = true, ZonaNome = "Namek", Poder = 1e5 };
		ok(DesejosTreino417(copia).Single().Id == Namek417 && !DesejosTreino417(new SetDeEsferas { Id = 2, ZonaNome = "Namek", Poder = 1e5 }).Any(),
			"T417.11 copia do eterno herda Porunga e estatua alheia nao");
		var mago = Novo();
		mago.Emagiskill = 6;
		double semTreino = mago.Liberacao417;
		mago.ContarAtividade417(3 * 3600);
		double metade = mago.Liberacao417;
		mago.ContarAtividade417(4 * 3600);
		double cheio = mago.Liberacao417;
		mago.Emagiskill = 3;
		ok(semTreino == 1.5 && metade == 2.5 && cheio == 3.5 && mago.Liberacao417 == 2.5 && mago.Pronto417 == 1,
			"T417.12 magia limita o teto e retirada antecipada reduz o multiplicador");
		var a = new ServerPlayer { Id = -7401, Ficha = Novo(), Conta = "primeiro", Slot = 0 };
		var b = new ServerPlayer { Id = -7402, Ficha = Novo(), Conta = "segundo", Slot = 0 };
		var outro = new ServerPlayer { Id = -7403, Ficha = Novo(), Conta = b.Conta, Slot = 0 };
		long agora = 999_999;
		MudarPar417(a, b, "par", agora);
		antes = Pactuados417(a, b);
		MudarPar417(b, a, "par", agora);
		ok(!antes && Pactuados417(a, b) && !Pactuados417(a, outro), "T417.13 pacto bilateral e vaga reciclada nao herda rival");
		a.AlvoRival417 = b.Id;
		b.AlvoRival417 = a.Id;
		var raio = new PacoteDeKi();
		ContatoDeKi417(raio, a, b, 3);
		bool primeiro = raio.ParDeKi417 == b.Id && Perto(raio.Fator, 2);
		ContatoDeKi417(raio, a, outro, 1);
		bool terceiro = raio.ParDeKi417 == 0 && Perto(raio.Fator, 2);
		ContatoDeKi417(raio, a, b, 3);
		ContatoDeKi417(raio, a, null, 0);
		ok(primeiro && terceiro && raio.ParDeKi417 == 0 && Perto(raio.Fator, 2),
			"T417.17 raio continuo nao transporta o bonus de rival para outro alvo");
		MudarPar417(a, null, "", agora);
		ok(!Pactuados417(a, b) && !Livre417(a, agora + 21599999) && Livre417(a, agora + 21600000),
			"T417.14 romper nao apaga as seis horas individuais");
		try
		{
			_ultimoAtaque[(a.Id, b.Id)] = agora;
			ok(Recente417(a, b, agora + 3000) && !Recente417(b, a, agora) && !Recente417(a, b, agora + 3001),
				"T417.15 janela de tres segundos vinculada ao alvo e ao sentido");
		}
		finally { _ultimoAtaque.Remove((a.Id, b.Id)); }
	}
#endif

	// (2026-12-16, o pedido 417) Na bancada de ganhos os dois clientes ja estao conectados e a limpeza comum apaga suas contas.
	private void TreinoComDoisClientes417(ServerPlayer a, ServerPlayer b)
	{
		a.Combate.Curar();
		b.Combate.Curar();
		b.Pos = a.Pos;
		a.Social.Conhecidos[b.Assinatura] = new() { Familiaridade = 15 };
		b.Social.Conhecidos[a.Assinatura] = new() { Familiaridade = 14 };
		AcaoTreino417(a, "treino:convidar:" + b.Id);
		AfirmarGn("R417.1 convite exige quinze de convivio mutuo", b.ConviteRival417 == 0);
		b.Social.SomarFamiliaridade(a.Assinatura);
		RegistrarAtaque(a, b);
		RegistrarAtaque(b, a);
		double comum = FatorDaLuta(a, b);
		AcaoTreino417(a, "treino:convidar:" + b.Id);
		AcaoTreino417(b, "treino:aceitar:invalido");
		AfirmarGn("R417.2 convite valido sem aceite segue sem bonus", b.ConviteRival417 > 0 && !Pactuados417(a, b) && comum > 0 && FatorDaLuta(a, b) == comum);
		AcaoTreino417(b, "treino:aceitar:" + b.CodigoRival417);
		RegistrarAtaque(a, b);
		RegistrarAtaque(b, a);
		a.Ficha.inspirado_ate = NowMs() + 60_000;
		double rival = FatorDaLuta(a, b);
		AfirmarGn("R417.3 rival aumenta em metade o ganho da troca sem acumular Inspirado",
			Pactuados417(a, b) && Math.Abs(rival - 1.5 * comum) < 1e-8 && Inspiracao(a) == 1);
		var pacote = new PacoteDeKi();
		ContatoDeKi417(pacote, a, b, rival);
		double noPar = FatorDoKi417(pacote, a);
		ContatoDeKi417(pacote, a, null, 1);
		AfirmarGn("R417.7 raio bonifica apenas o rival e deixa de bonificar no objeto",
			Math.Abs(noPar - rival) < 1e-8 && Math.Abs(FatorDoKi417(pacote, a) - comum) < 1e-8);
		a.ReservaPagaEm = NowMs() + 60_000;
		CuidarDaReservaDaLuta(a);
		AfirmarGn("R417.4 extra separado da reserva comum", a.ReservaDaLuta > 0 && Math.Abs(a.ReservaRival417 - a.ReservaDaLuta * 0.5) < 1e-8);
		_ultimoAtaque[(b.Id, a.Id)] = NowMs() - 4000;
		AfirmarGn("R417.5 apos quatro segundos fica apenas o ganho comum",
			FatorDaLuta(a, b) == comum && a.ReservaRival417 == 0 && a.ReservaDaLuta > 0 && Inspiracao(a) > 1);
		AcaoTreino417(a, "treino:romper");
		AfirmarGn("R417.6 romper desfaz o pacto dos dois e continua impedindo trocas",
			a.Ficha.par417.Length == 0 && b.Ficha.par417.Length == 0 && !Livre417(a, NowMs()) && !Livre417(b, NowMs()));
	}
}
