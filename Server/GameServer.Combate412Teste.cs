#if DEBUG
using Jandirus.Core.Combat;
using Jandirus.Core.Social;
using Jandirus.Core.Stats;
using Jandirus.Core.World;
using Jandirus.Net;

namespace Jandirus.Server;

public sealed partial class GameServer
{
	// (2026-12-16, o pedido 412) A bancada instancia corpos e usa o juiz, a defesa e o relogio do jogo sem palco de rede.
	private void TesteCombate412(Action<bool, string> ok)
	{
		static ServerPlayer Pessoa(int id, string raca = "Human", string zona = "Earth")
		{
			var f = new Fighter { Race = raca, Class = "Normal", BP = 120, relBPmax = 1e10 };
			f.Statify();
			f.PowerLevel();
			f.IniciarRitmoDeTreino(nascimento: true);
			return new ServerPlayer { Id = id, Name = $"Atleta{id}", Race = raca, Zone = ZoneKey.Premade(zona), Ficha = f, Combate = new CombatState(f) };
		}

		static RecusaDeFusao Par(TipoDeFusao t, string a, string b, double bp, bool skill = true) =>
			Fusao.Avaliar(t, true, true, false, false, false, false, true, 1, true, skill, a, b, 100, bp, false);

		ok(Par(TipoDeFusao.Danca, "Human", "Namekian", 50) == RecusaDeFusao.Pode
			&& Par(TipoDeFusao.Danca, "Namekian", "Human", 50) == RecusaDeFusao.Pode, "Danca412.1 racas distintas com a mesma danca");
		ok(Par(TipoDeFusao.Danca, "Human", "Namekian", 49) == RecusaDeFusao.PoderDesigual
			&& Par(TipoDeFusao.Danca, "Human", "Namekian", 50, false) == RecusaDeFusao.OutroSemSkill,
			"Danca412.2 a skill e o limite de BP continuam valendo");
		ok(Par(TipoDeFusao.Namek, "Namekian", "Human", 50) == RecusaDeFusao.NaoEhNamekuseijin
			&& Par(TipoDeFusao.Namek, "Namekian", "Namekian", 5, false) == RecusaDeFusao.Pode
			&& Par(TipoDeFusao.Potara, "Human", "Namekian", 5, false) == RecusaDeFusao.Pode,
			"Danca412.3 Potara e Namek conservam suas regras");

		var p = Pessoa(1);
		var b = Pessoa(2);
		var rival = Pessoa(3, "Namekian", "Namek");
		var a = new Competidor412(p, 1, "A");
		var parceiro = new Competidor412(b, 1, "A");
		var outro = new Competidor412(rival, 2, "B");
		var arena = new Arena(10, 10, 40, 40);
		var l = new Liga412(Modalidade412.Duplas, 0) { EmCampo = true };
		l.Palco.Arena = arena;
		l.Lista.AddRange([a, parceiro, outro]);
		ok(!VagaNaCopa412(l, new(Pessoa(4), 1, "C")) && VagaNaCopa412(l, new(Pessoa(4), 2, "C"))
			&& Tamanho412(Modalidade412.Trios) == 3 && Tamanho412(Modalidade412.Quintetos) == 5 && Tamanho412(Modalidade412.Sobrevivencia) == 0,
			"Liga412.1 capacidade por lado");
		ok(Enumerable.Range(0, 3).Select(i => LugarLiga412(l, i)).Distinct().Count() == 3
			&& Enumerable.Range(0, 3).All(i => arena.ContemEm(LugarLiga412(l, i))), "Liga412.2 participantes com lugares distintos na arena");
		var completa = new Liga412(Modalidade412.Duplas, 0);
		var equipe = new[] { a, parceiro, outro, new Competidor412(Pessoa(4), 2, "B") };
		bool completaOk = true;
		foreach (var atleta in equipe)
		{
			completaOk &= VagaNaCopa412(completa, atleta);
			completa.Lista.Add(atleta);
			completaOk &= !VagaNaCopa412(completa, atleta);
		}
		ok(completaOk && completa.Completa && !VagaNaCopa412(completa, new(Pessoa(5), 1, "C")), "Liga412.12 dupla nao repete inscrito nem aceita o quinto");
		var antes = _liga412;
		try
		{
			_liga412 = l;
			p.Combate.BarraQuemBate = agressor => ForaDaLutaDoTorneio(p, agressor);
			bool isolada = p.Combate.IntocavelPara(b.Combate) && p.Combate.IntocavelPara(Pessoa(4).Combate) && !p.Combate.IntocavelPara(rival.Combate);
			l.Contagem = true;
			ok(isolada && p.Combate.IntocavelPara(rival.Combate) && ContagemLiga412(p), "Liga412.3 protege aliado e espectador e trava contagem");
			l.Contagem = false;
			MeleeResolver.Resolver(Pessoa(4).Combate, p.Combate, 0, new Random(412));
			bool semToque = p.Combate.EmCombate == 0;
			MeleeResolver.Resolver(rival.Combate, p.Combate, 0, new Random(412));
			ok(semToque && p.Combate.EmCombate > 0, "Liga412.4 so o golpe do adversario chega ao combate");
		}
		finally { _liga412 = antes; }

		p.Pos = Vec2.Zero;
		p.Voando = true;
		ok(PassouDaLinha412(arena, p, true) && !PassouDaLinha412(arena, p, false), "Liga412.5 voo nao evita ring-out na sobrevivencia");
		b.Ficha.HP = 55; p.Ficha.HP = 50; rival.Ficha.HP = 90;
		ok(Veredito412(l.Lista, false) == null && Veredito412(l.Lista, true) == 1, "Liga412.6 tempo desempata pela soma da equipe");
		a.Fora = true;
		parceiro.Fora = true;
		ok(Veredito412(l.Lista, false) == 2, "Liga412.7 ultimo lado em pe vence");
		ok(BloquearAcao412(true, Protocol.C2S.Carregar) && BloquearAcao412(true, Protocol.C2S.Habilidade)
			&& BloquearAcao412(true, Protocol.C2S.Transformar) && !BloquearAcao412(false, Protocol.C2S.Transformar)
			&& !BloquearAcao412(true, Protocol.C2S.Guard) && BloquearAcao412(false, Protocol.C2S.Lethal), "Liga412.8 artes sem forma ou Ki e letal sempre vetado");
		bool Aceita(Modalidade412 regra, Competidor412 interessado)
		{
			var copa = new Liga412(regra, 0);
			copa.Lista.Add(a);
			return VagaNaCopa412(copa, interessado);
		}
		var mesmo = new Competidor412(b, 2, "A");
		ok(Aceita(Modalidade412.Racial, mesmo) && !Aceita(Modalidade412.Racial, outro) && !Aceita(Modalidade412.Planetas, mesmo)
			&& Aceita(Modalidade412.Planetas, outro), "Liga412.9 racial e interplanetaria filtram o par");
		ok(!Aceita(Modalidade412.Discipulos, mesmo) && !Aceita(Modalidade412.Escolas, mesmo) && Aceita(Modalidade412.Escolas, outro),
			"Liga412.10 as escolas precisam ser distintas");
		var f = Pessoa(5).Ficha;
		double expresso = f.expressedBP;
		f.PoderDaLiga412 = 17;
		f.PowerLevel();
		bool igualou = f.BP == 120 && f.expressedBP == 17 && f.peakexBP == 17;
		f.PoderDaLiga412 = 0;
		f.PowerLevel();
		ok(igualou && f.expressedBP == expresso && f.BP == 120, "Liga412.11 BP temporario volta sem alterar a base");

		var m = new Matricula412();
		bool aula = !Ensaiar412(m, 4, 0, 1500, 0);
		m.Aula = true;
		aula &= Ensaiar412(m, 4, 0, 1500, 0) && !Ensaiar412(m, 4, 1, 2400, 1500) && !Ensaiar412(m, 4, 0, 2500, 1500);
		ok(aula && m.Feitos == 1 && !Graduar412(m), "Dojo412.1 aula e cadencia por estilo");
		for (int i = 1; i < 6; i++) Ensaiar412(m, 4, i % 4, i * 1000 + 1500, i * 1000);
		bool uma = Graduar412(m) && !Graduar412(m);
		ok(uma && m.Grau == 1 && m.Feitos == 0 && !m.Aula, "Dojo412.2 exame consome a aula uma vez");
		var final = new Matricula412 { Grau = 2, Aula = true, Feitos = 18 };
		bool barrou = !Graduar412(final);
		final.Prova = true;
		ok(barrou && Graduar412(final) && final.Grau == 3 && !Graduar412(final), "Dojo412.3 faixa final exige vitoria");
		var corpo = new Fighter();
		AplicarFaixa412(corpo, 1, 2);
		ok(corpo.kioffStyle == 1.02 && corpo.physoffStyle == 1, "Dojo412.4 estilo de Ki so melhora o Ki");
		var dados = new DadosCombate412 { Alunos = { ["p"] = final }, Placar = { ["p"] = new Palmares412 { Vitorias = 2, Titulos = ["Teste"] } } };
		var opcoes = new System.Text.Json.JsonSerializerOptions { IncludeFields = true };
		var salvo = System.Text.Json.JsonSerializer.Serialize(dados, opcoes);
		var volta = System.Text.Json.JsonSerializer.Deserialize<DadosCombate412>(salvo, opcoes)!;
		ok(volta.Alunos["p"].Grau == 3 && volta.Placar["p"].Titulos.Contains("Teste") && new DadosCombate412().Placar.Count == 0,
			"Dojo412.5 faixa e titulo persistem so no wipe");

		var treino = Pessoa(41);
		const long instante = 50_000;
		var t = treino.Ficha;
		double banco = t.zenkaiGuardado, potencial = t.hiddenpotential;
		try
		{
			var janela = _atividade412[treino.Id] = new();
			foreach (int taxa in new[] { 50, 75, 80, 85, 95, 100 })
			{
				double inicio = t.segundosDeTreino;
				janela.Marcar(taxa, instante);
				for (int i = 0; i < 5; i++) PasseDeAtividade412(treino, instante + i * 200);
				ok(Math.Abs(t.segundosDeTreino - inicio - taxa / 100d) < 1e-6, $"Treino412 taxa {taxa}");
			}
			double baseT = t.segundosDeTreino;
			janela.Marcar(85, instante);
			janela.Marcar(95, instante);
			janela.Marcar(50, instante);
			PasseDeAtividade412(treino, instante);
			ok(t.segundosDeTreino == Math.Round(baseT + 0.19, 6), "Treino412.1 um passe pago pela maior taxa");
			baseT = t.segundosDeTreino;
			treino.TrocouEm = instante;
			PasseDeAtividade412(treino, instante);
			ok(t.segundosDeTreino == Math.Round(baseT + 0.20, 6), "Treino412.2 PvP prevalece uma vez");
			baseT = t.segundosDeTreino;
			treino.TrocouEm = 0;
			janela.Marcar(0, instante + 1300);
			PasseDeAtividade412(treino, instante + 1300);
			ok(t.segundosDeTreino == baseT && !AgiuEmCombate412(treino), "Treino412.3 pausa vencida e social nao pagam");
			t.zoneMasteryMult = 2;
			janela.Marcar(95, instante + 1400);
			PasseDeAtividade412(treino, instante + 1500);
			ok(t.segundosDeTreino == baseT && t.zenkaiGuardado == banco && t.hiddenpotential == potencial && t.BP == 120,
				"Treino412.4 Sala nao acumula e os bancos nao recebem tempo");
			t.zoneMasteryMult = 1;
			t.ContarTreino(1e6);
			bool primeira = t.segundosDeTreino == 24 * 3600;
			t.BP = Jandirus.Core.Forms.Catalogo.PortaSsj1;
			t.ContarTreino(1e6);
			ok(primeira && t.segundosDeTreino == 32 * 3600, "Treino412.5 minimos preservados na troca de etapa");
		}
		finally { _atividade412.Remove(treino.Id); }

		var pulsos = Pessoa(42);
		var guarda = Pessoa(43);
		const ulong idGrupo = 412042;
		var grupo = new Grupo412 { Id = idGrupo, Tema = 0, Fase = 1, Prazo = instante + 5000, Criados = [guarda.Id] };
		pulsos.Conta = "atividade412";
		pulsos.Slot = 0;
		grupo.Membros.Add(pulsos.Assinatura);
		_grupos412.Add(idGrupo, grupo);
		try
		{
			double Segundos() => pulsos.Ficha.segundosDeTreino;
			var ativa = _atividade412[pulsos.Id] = new();
			ativa.Marcar(80, instante);
			for (int i = 1; i <= 5; i++) PasseDeAtividade412(pulsos, instante + i * 200);
			bool cinco = Segundos() == 0.80;
			PasseDeAtividade412(pulsos, instante + 1050);
			ok(cinco && Segundos() == 0.80, "Treino412.6 cinco pulsos ate o segundo completo e nunca um sexto");

			double antesDaRaid = Segundos();
			pulsos.Zone = guarda.Zone = grupo.Zona;
			bool classificou = PesoDoAlvo412(pulsos, guarda, instante) == 85 && PesoDoAlvo412(pulsos, p, instante) == 0;
			grupo.Raid = true;
			MarcarGolpe412(pulsos, guarda, instante + 1200);
			pulsos.TrocouComNpcEm = instante + 1201;
			PasseDeAtividade412(pulsos, instante + 1300);
			bool primeiro = Segundos() == Math.Round(antesDaRaid + 0.19, 6);
			PasseDeAtividade412(pulsos, instante + 2700);
			ok(classificou && primeiro && Segundos() == Math.Round(antesDaRaid + 0.19, 6), "Treino412.7 primeiro golpe da raid ja pesa 95 e sem cauda de PvE");

			pulsos.TrocouComNpcEm = 0;
			pulsos.Moving = true;
			_atividade412.Remove(pulsos.Id);
			double inicio = Segundos();
			CreditoNoInstante412(pulsos, 50, instante + 3000);
			CreditoNoInstante412(pulsos, 50, instante + 4000);
			PasseDeAtividade412(pulsos, instante + 4200);
			bool parado = Segundos() == inicio;
			pulsos.Pos += new Vec2(16, 0);
			CreditoNoInstante412(pulsos, 50, instante + 5000);
			PasseDeAtividade412(pulsos, instante + 5200);
			ok(parado && Segundos() == Math.Round(inicio + 0.10, 6), "Treino412.8 andar exige deslocamento na mesma zona");

			inicio = Segundos();
			pulsos.TrocouEm = instante + 5300;
			pulsos.Ficha.GanhoDeAtividade(1);
			pulsos.Ficha.KO = true;
			PasseDeAtividade412(pulsos, instante + 5400);
			pulsos.Ficha.KO = false;
			pulsos.TrocouEm = 0;
			PasseDeAtividade412(pulsos, instante + 5600);
			ok(Segundos() == inicio, "Treino412.9 nocaute descarta ataque e janela sem creditar na volta");

			inicio = Segundos();
			_atividade412.Remove(pulsos.Id);
			pulsos.Ficha.AttackGain(new Random(412), recebido: true);
			PasseDeAtividade412(pulsos, instante + 6000);
			bool passivo = Segundos() == inicio;
			pulsos.Ficha.AttackGain(new Random(412));
			PasseDeAtividade412(pulsos, instante + 6200);
			ok(passivo && Segundos() == Math.Round(inicio + 0.2, 6), "Treino412.10 apanhar parado nao marca atividade e atacar marca");
		}
		finally
		{
			_grupos412.Remove(idGrupo);
			_agiu412.Remove(pulsos.Id);
			_atividade412.Remove(pulsos.Id);
		}
	}
}
#endif
