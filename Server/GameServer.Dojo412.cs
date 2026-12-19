using Jandirus.Core.Appearance;
using Jandirus.Core.Combat;
using Jandirus.Core.Items;
using Jandirus.Core.Stats;
using Jandirus.Core.World;

namespace Jandirus.Server;

public sealed partial class GameServer
{
	// (2026-12-16, o pedido 412) O treino do corpo e unico. O evento so pesa o passe que ja existia a 5 Hz.
	private sealed class Participacao412
	{
		public long UltimaTroca;
		private (ulong Zona, Vec2 Ponto, long Hora)? _trilha;

		public bool Deslocou(ulong zona, Vec2 pos, long agora)
		{
			var anterior = _trilha;
			_trilha = (zona, pos, agora);
			return anterior is { } a && a.Zona == zona && agora - a.Hora is > 0 and <= 1500 && Vec2.Distance(a.Ponto, pos) >= 2;
		}

		public readonly Dictionary<int, (long Ate, int Restantes)> Ativas = [];

		public void Marcar(int taxa, long agora)
		{
			// (2026-12-16, o pedido 412) O quinto passe vem no segundo seguinte, antes do pulso. A folga nao cria sexto passe.
			if (taxa is 50 or 75 or 80 or 85 or 95 or 100) Ativas[taxa] = (agora + 1200, 5);
		}

		public int Consumir(long agora)
		{
			int maior = 0;
			foreach (var (taxa, janela) in Ativas)
			{
				if (agora >= janela.Ate || janela.Restantes <= 0) continue;
				maior = Math.Max(maior, taxa);
				Ativas[taxa] = (janela.Ate, janela.Restantes - 1);
			}
			return maior;
		}
	}

	private readonly Dictionary<int, Participacao412> _atividade412 = [];
	private readonly Dictionary<int, long> _agiu412 = [];

	private bool AgiuEmCombate412(ServerPlayer p) =>
		_agiu412.TryGetValue(p.Id, out long quando) && NowMs() - quando is >= 0 and <= 3000;

	// (2026-12-16, o pedido 412) Classificar ja no primeiro golpe, inclusive se o adversario sumir antes do pulso do mundo.
	private int PesoDoAlvo412(ServerPlayer p, ServerPlayer alvo, long agora)
	{
		if (!p.Zone.Equals(alvo.Zone)) return 0;
		if (_grupos412.Count != 0 && GrupoDe412(p) is { Fase: > 0, Concluido: false, Expedicao: false } g && g.Prazo > agora && g.Criados.Contains(alvo.Id))
			return g.Raid ? 95 : 85;
		if (_corpos412.TryGetValue(p.Zone.Hash, out var d) && d.Guardas.Contains(alvo)
			&& _m412.Frentes.TryGetValue(p.Zone.Hash, out var f) && EmCurso412(f, agora))
			return f.Tipo == Evento412.Vinganca ? 85 : f.Tipo == Evento412.Quadrilha ? 75 : 80;
		return 0;
	}

	private void MarcarGolpe412(ServerPlayer p, ServerPlayer alvo, long agora)
	{
		_agiu412[p.Id] = agora;
		int taxa = PesoDoAlvo412(p, alvo, agora);
		if (taxa != 0) CreditoNoInstante412(p, taxa, agora);
	}

	private void Credito412(ServerPlayer p, int porcento)
	{
		if (porcento == 50 ? !p.Moving : !AgiuEmCombate412(p)) return;
		CreditoNoInstante412(p, porcento, NowMs());
	}

	private void CreditoNoInstante412(ServerPlayer p, int porcento, long agora)
	{
		if (p.Ficha.KO || p.Ficha.dead || p.Ficha.zoneMasteryMult > 1) return;
		if (!_atividade412.TryGetValue(p.Id, out var a)) _atividade412[p.Id] = a = new();
		if (porcento == 50 && !a.Deslocou(p.Zone.Hash, p.Pos, agora)) return;
		a.Marcar(porcento, agora);
		a.UltimaTroca = p.TrocouComNpcEm;
	}

	private void PasseDeAtividade412(ServerPlayer p, long agora)
	{
		// (2026-12-16, o pedido 412) Consumir sem pagar o ataque pendente e interromper a janela no nocaute. O Alem de pe continua treinando.
		if (p.Ficha.KO || (p.Ficha.dead && !p.MortoDePe))
		{
			_atividade412.Remove(p.Id);
			_agiu412.Remove(p.Id);
			p.Ficha.PassoDoTreino(0, false);
			return;
		}
		bool Fresco(long quando) => quando > 0 && agora >= quando && agora - quando <= JanelaDaTrocaMs;
		bool pvp = Fresco(p.TrocouEm), pve = Fresco(p.TrocouComNpcEm);
		int taxa = 0;
		if (_atividade412.TryGetValue(p.Id, out var a))
		{
			taxa = a.Consumir(agora);
			if (taxa > 0) a.UltimaTroca = p.TrocouComNpcEm;
			// (2026-12-16, o pedido 412) A troca do evento nao reabre uma cauda de PvE a 100% quando o evento para.
			if (p.TrocouComNpcEm == a.UltimaTroca) pve = false;
		}
		bool torneio = _torneio is { Fase: FaseDoTorneio.Luta } && (p.Id == _lutadorDaVezA || p.Id == _lutadorDaVezB);
		bool integral = pvp || (torneio && Fresco(p.TrocouComNpcEm)) || p.Ficha.train || p.Ficha.med;
		double peso = integral || taxa == 0 ? 1 : taxa * 0.01;
		p.Ficha.PassoDoTreino(SegundosPorFicha * peso, taxa > 0 || pvp || pve);
		// (2026-12-16, o pedido 417) Um unico passe para a atividade do personagem, sem o tempo parado, treino automatico ou dano passivo.
		bool foco = (p.Ficha.train || p.Ficha.med) && MultiplicadorDoTreinoFocado(p) > 1 && !p.Ficha.DemaisPraTreinar();
		if ((taxa > 0 || ((pvp || pve) && AgiuEmCombate412(p)) || foco) && !OcupadoPorFusao(p.Id))
			p.Ficha.ContarAtividade417(SegundosPorFicha * peso);
	}

	public sealed class DadosCombate412
	{
		public Dictionary<string, Escola412> Escolas = [];
		public Dictionary<string, Matricula412> Alunos = [];
		public Dictionary<string, Palmares412> Placar = [];
		public List<Resultado412> Historico = [];
		public Dictionary<string, int> Uniformes = [];
	}

	public sealed class Escola412
	{
		public string Nome = "", Indicado = "";
		public int Estilo, Vitorias;
	}

	public sealed class Matricula412
	{
		public string Escola = "";
		public int Grau, Feitos;
		public bool Aula, Prova;
	}

	public sealed class Palmares412
	{
		public string Nome = "";
		public int Vitorias;
		public HashSet<string> Titulos = [];
	}

	public sealed class Resultado412
	{
		public string Nome = "", Modalidade = "", Escola = "";
		public long Data;
	}

	private DadosCombate412 ArtesDoMundo412 => _m412.Combate;
	private readonly Dictionary<int, long> _pratica412 = [];
	private static readonly string[] EstilosDojo412 = ["Corpo a corpo", "Controle de Ki", "Defesa", "Velocidade", "Equilibrado"];
	private static readonly string[] Sedes412 = ["Earth", "Namek", "Icer", "Arlia", "Vegeta"];
	private static readonly string[] NomesDojo412 = ["Punho da Terra", "Maré de Namek", "Muralha de Icer", "Vento de Arlia", "Órbita de Vegeta"];
	private static readonly string[] Exercicios412 = ["acerte socos", "acerte tiros de Ki", "apare ou contra-ataque", "acerte em movimento"];
	private static readonly Rgb[] CoresDojo412 = [new(233, 96, 39), new(63, 189, 255), new(85, 186, 130), new(246, 195, 47), new(176, 118, 255)];

	private static int Exigencia412(Matricula412 m) => 6 * (m.Grau + 1);
	private static int Exercicio412(int estilo, int feitos) => estilo == 4 ? feitos % 4 : estilo;
	private static string EscolaLocal412(int i) => "npc_" + Sedes412[i];
	private static bool DoMundo412(string chave) => chave.StartsWith("npc_", StringComparison.Ordinal);

	private void MontarEscolas412()
	{
		for (int i = 0; i < Sedes412.Length; i++)
			if (!ArtesDoMundo412.Escolas.ContainsKey(EscolaLocal412(i)))
				ArtesDoMundo412.Escolas[EscolaLocal412(i)] = new() { Nome = NomesDojo412[i], Estilo = i };
	}

	private Escola412? MinhaEscola412(string sig, out Matricula412? m)
	{
		m = ArtesDoMundo412.Alunos.GetValueOrDefault(sig);
		return m == null ? null : ArtesDoMundo412.Escolas.GetValueOrDefault(m.Escola);
	}

	// (2026-12-16, o pedido 412) O mestre vem dos moradores da cidade de pe. A escola continua se um sucessor assumir depois.
	private ServerPlayer? ProfessorLocal412(ServerPlayer p, int i) =>
		p.Zone.Name != Sedes412[i] ? null : ZoneList(p.Zone.Hash)
			.Where(n => !n.Ficha.KO && EhDoPovoDaCidade(n) && MoradorDisponivel(n))
			.OrderBy(n => n.Papel!.Semente).FirstOrDefault();

	private static void AplicarFaixa412(Fighter f, int estilo, int grau)
	{
		double bonus = 1 + Math.Clamp(grau, 0, 3) * 0.01;
		switch (estilo)
		{
			case 0: f.physoffStyle *= bonus; break;
			case 1: f.kioffStyle *= bonus; break;
			case 2: f.physdefStyle *= bonus; f.kidefStyle *= bonus; break;
			case 3: f.speedStyle *= bonus; break;
			case 4: f.techniqueStyle *= bonus; break;
		}
	}

	private void PosturaDojo412(ServerPlayer p)
	{
		if (p.Conta.Length == 0 || p.Slot < 0 || !GarantirMundo412() || MinhaEscola412(p.Assinatura, out var m) is not { } e || m == null) return;
		AplicarFaixa412(p.Ficha, e.Estilo, m.Grau);
	}

	private void SocoDojo412(ServerPlayer a, ServerPlayer d, GolpeResultado r)
	{
		if (r.Encostou)
		{
			GestoDojo412(a, d, 0);
			if (a.Moving || a.Ficha.dashing) GestoDojo412(a, d, 3);
		}
		if (r.Desfecho is Desfecho.Aparou or Desfecho.Contra) GestoDojo412(d, a, 2);
	}

	private void GestoDojo412(ServerPlayer p, ServerPlayer outro, int gesto)
	{
		if (!EhJogador(p) || p.Ficha.KO || p.Ficha.dead || EhAnimal(outro) || MesmoIp(p, outro)) return;
		if (gesto != 2 && !AtacouHaPouco(outro, p)) return;
		if (MinhaEscola412(p.Assinatura, out var m) is not { } e || m is not { Aula: true, Grau: < 3 }) return;
		long agora = NowMs();
		if (!Ensaiar412(m, e.Estilo, gesto, agora, _pratica412.GetValueOrDefault(p.Id))) return;
		_pratica412[p.Id] = agora;
		if (m.Feitos == Exigencia412(m) && (m.Grau < 2 || m.Prova)) Avisar(p, "Treino completo. Volte ao mestre para o exame de faixa.");
	}

	private static bool Ensaiar412(Matricula412 m, int estilo, int gesto, long agora, long ultimo)
	{
		if (!m.Aula || m.Grau >= 3 || m.Feitos >= Exigencia412(m) || agora - ultimo < 1000 || Exercicio412(estilo, m.Feitos) != gesto) return false;
		m.Feitos++;
		return true;
	}

	private void AoRomperVinculo412(string sig, string mestre)
	{
		if (MinhaEscola412(sig, out var m) is not { } e || m?.Escola != mestre) return;
		if (e.Indicado == sig) e.Indicado = "";
		ArtesDoMundo412.Alunos.Remove(sig);
		if (CorpoDaAssinatura(sig) is { } aluno) AplicarEstilo(aluno);
		SalvarMundo412();
	}

	private void ReciclarCombate412(string assinatura)
	{
		var dados = ArtesDoMundo412;
		foreach (var e in dados.Escolas.Values)
			if (e.Indicado == assinatura) e.Indicado = "";
		dados.Escolas.Remove(assinatura);
		dados.Placar.Remove(assinatura);
		dados.Uniformes.Remove(assinatura);
		foreach (var (sig, m) in dados.Alunos.ToList())
			if (sig == assinatura || m.Escola == assinatura)
			{
				dados.Alunos.Remove(sig);
				if (CorpoDaAssinatura(sig) is { } aluno) AplicarEstilo(aluno);
			}
	}

	private void Uniforme412(ServerPlayer p, int estilo)
	{
		var dados = ArtesDoMundo412;
		int antigos = dados.Uniformes.GetValueOrDefault(p.Assinatura);
		if ((antigos & (1 << estilo)) != 0) return;
		const string folha = "res://Assets/Sprites/Clothes/Clothes Kung Fu Shirt.tres";
		if (_visual?.Roupas.Contains(folha) != true) return;
		var item = RoupaGuardada.De(new PecaDeRoupa(folha, CoresDojo412[estilo]));
		if (p.Mochila.Guardar(item.Id) != 0) { Avisar(p, "Abra espaço na mochila para o uniforme."); return; }
		dados.Uniformes[p.Assinatura] = antigos | (1 << estilo);
		MandarMochila(p);
		Persistir(p);
		Avisar(p, "Uniforme da escola recebido. Vista pela mochila.");
	}

	private static bool Graduar412(Matricula412 m)
	{
		if (m.Grau >= 3 || !m.Aula || m.Feitos < Exigencia412(m) || (m.Grau == 2 && !m.Prova)) return false;
		m.Grau++;
		m.Aula = false;
		m.Feitos = 0;
		return true;
	}

	private void BaixaCombate412(ServerPlayer p, ServerPlayer alvo)
	{
		if (EhAnimal(alvo) || alvo.Papel is not { Pacifico: false } || !AtacouHaPouco(alvo, p)) return;
		ProvaDeFaixa412(p);
	}

	private void ProvaDeFaixa412(ServerPlayer p)
	{
		if (ArtesDoMundo412.Alunos.GetValueOrDefault(p.Assinatura) is not { Grau: 2, Aula: true, Prova: false } m) return;
		m.Prova = true;
		Avisar(p, "Vitória reconhecida no exame da última faixa.");
	}

	private void Aula412(ServerPlayer p, Matricula412 m, bool exame)
	{
		if (m.Grau >= 3) return;
		if (!exame)
		{
			m.Aula = true;
			Avisar(p, "Aula iniciada. Pratique com um oponente que revida e confira o próximo exercício no dojo.");
			return;
		}
		if (!Graduar412(m)) { Avisar(p, "Conclua os exercícios e os desafios da aula antes do exame."); return; }
		AplicarEstilo(p);
		Avisar(p, $"Exame aprovado. Você conquistou a faixa {m.Grau}.");
		if (m.Grau == 3) Premiar412(p, "dojo");
	}

	private void Matricular412(ServerPlayer p, string chave)
	{
		ArtesDoMundo412.Alunos[p.Assinatura] = new() { Escola = chave };
		AplicarEstilo(p);
	}

	private void AbrirEscola412(ServerPlayer p, int estilo, string nome)
	{
		if (estilo is < 0 or > 4 || nome.Length is < 3 or > 26 || nome.Any(c => !char.IsLetterOrDigit(c) && c is not (' ' or '-'))
			|| ArtesDoMundo412.Escolas.Values.Any(e => string.Equals(e.Nome, nome, StringComparison.OrdinalIgnoreCase)))
		{
			Avisar(p, "Escolha um nome livre de 3 a 26 letras, números, espaços ou hífens.");
			return;
		}
		ArtesDoMundo412.Escolas[p.Assinatura] = new() { Nome = nome, Estilo = estilo };
		Matricular412(p, p.Assinatura);
		Avisar(p, "Dojo fundado. Seus discípulos podem se matricular pelo menu Dojo.");
	}

	private void AcoesEscola412(ServerPlayer p, string acao, string texto, ServerPlayer? mestre)
	{
		string sig = p.Assinatura;
		var dados = ArtesDoMundo412;
		var e = MinhaEscola412(sig, out var m);
		if (p.Deitado || p.Ficha.dead || RecusaOComandoDeCorpo(p) || _liga412?.Procurar(p) != null) return;
		if (e == null || m == null)
		{
			string chave = MestreDe(sig);
			if (acao.StartsWith("fundar_", StringComparison.Ordinal) && int.TryParse(acao.AsSpan(7), out int i))
				AbrirEscola412(p, i, texto.Trim());
			else if (acao == "matricula" && chave.Length > 0 && dados.Escolas.ContainsKey(chave)) Matricular412(p, chave);
			else if (acao == "cidade" && mestre != null && AoAlcanceDaTeclaE(p, mestre))
				Matricular412(p, EscolaLocal412(Array.IndexOf(Sedes412, p.Zone.Name)));
			else Avisar(p, "Aproxime-se do mestre da cidade ou entre na escola do seu mestre.");
			return;
		}
		if (acao == "uniforme") { Uniforme412(p, e.Estilo); return; }
		if (acao == "sair" && m.Escola != sig)
		{
			if (e.Indicado == sig) e.Indicado = "";
			dados.Alunos.Remove(sig);
			AplicarEstilo(p);
			return;
		}
		if (DoMundo412(m.Escola))
		{
			if (mestre == null || !AoAlcanceDaTeclaE(p, mestre) || p.Zone.Name != Sedes412[e.Estilo])
			{ Avisar(p, "Encontre o mestre da sua cidade para a aula ou o exame."); return; }
			if (acao is "aula" or "exame") Aula412(p, m, acao == "exame");
			return;
		}
		if (m.Escola != sig) return;
		if (acao is "aula" or "exame") { Aula412(p, m, acao == "exame"); return; }
		var alvo = AlunosDe(sig).FirstOrDefault(a => NomeDaAssinatura(a).Equals(texto.Trim(), StringComparison.OrdinalIgnoreCase));
		if (alvo == null || !dados.Alunos.TryGetValue(alvo, out var a) || a.Escola != sig)
		{ Avisar(p, "Escreva o nome de um discípulo matriculado."); return; }
		if (acao == "indicar")
		{
			if (a.Grau < 1) { Avisar(p, "O representante precisa de pelo menos uma faixa."); return; }
			e.Indicado = alvo;
			Avisar(p, $"Você indicou {NomeDaAssinatura(alvo)} para a Copa de Discípulos.");
			return;
		}
		if (CorpoDaAssinatura(alvo) is not { } aluno || aluno.Deitado || NaLiga412(aluno) || !AoAlcanceDaTeclaE(p, aluno) || MesmoIp(p, aluno))
		{ Avisar(p, "O discípulo precisa estar de pé perto de você, em outra conexão."); return; }
		if (acao is "instrucao" or "graduar") Aula412(aluno, a, acao == "graduar");
		if (acao == "forma") EnsinarPeloCartao(p, alvo);
	}

	private void MenuEscola412(ServerPlayer p, string acao, string texto, Tela412 t)
	{
		MontarEscolas412();
		var dados = ArtesDoMundo412;
		string sig = p.Assinatura;
		int cidade = Array.IndexOf(Sedes412, p.Zone.Name);
		ServerPlayer? mestre = cidade < 0 ? null : ProfessorLocal412(p, cidade);
		if (acao.Length > 0) AcoesEscola412(p, acao, texto, mestre);
		if (MinhaEscola412(sig, out var m) is { } e && m != null)
		{
			t.Linha($"Dojo {e.Nome} · {EstilosDojo412[e.Estilo]} · faixa {m.Grau}/3");
			t.Linha("Cada faixa soma 1% no atributo do estilo. Equilibrado melhora a técnica.");
			if (m.Grau < 3 && m.Aula)
			{
				if (m.Feitos < Exigencia412(m)) t.Linha($"Prática {m.Feitos}/{Exigencia412(m)} · {Exercicios412[Exercicio412(e.Estilo, m.Feitos)]}");
				else if (m.Grau < 2 || m.Prova) t.Linha("Exercícios completos. Faça o exame com o mestre.");
				if (m.Grau == 2 && !m.Prova) t.Linha("Faixa final · vença uma copa ou derrote um NPC hostil que revida.");
			}
			if (DoMundo412(m.Escola))
			{
				t.Linha($"Cidade da escola · {Sedes412[e.Estilo]}");
				if (mestre != null && cidade == e.Estilo) t.Marca(mestre.Pos, mestre.Name);
			}
			else t.Linha($"Mestre do dojo · {(m.Escola == sig ? p.Name : NomeDaAssinatura(m.Escola))}");
			if (m.Grau < 3 && (DoMundo412(m.Escola) || m.Escola == sig))
			{
				if (!m.Aula) t.Botao("aula", "Iniciar aula");
				else if (m.Feitos >= Exigencia412(m) && (m.Grau < 2 || m.Prova)) t.Botao("exame", "Fazer exame de faixa");
			}
			if ((dados.Uniformes.GetValueOrDefault(sig) & (1 << e.Estilo)) == 0) t.Botao("uniforme", "Receber uniforme");
			if (m.Escola != sig) t.Botao("sair", "Sair da escola e perder as faixas");
			else
			{
				t.Linha("Use o convite de discípulo para recrutar. Ensine perto do aluno.");
				foreach (string a in AlunosDe(sig))
					if (dados.Alunos.TryGetValue(a, out var aluno) && aluno.Escola == sig)
						t.Linha($"Discípulo {NomeDaAssinatura(a)} · faixa {aluno.Grau} · prática {aluno.Feitos}");
				t.Botao("instrucao", "Ensinar estilo", "Nome do discípulo");
				t.Botao("forma", "Guiar transformação", "Nome do discípulo");
				t.Botao("graduar", "Aplicar exame", "Nome do discípulo");
				t.Botao("indicar", "Indicar para a copa", "Nome do discípulo");
			}
			if (e.Indicado.Length > 0) t.Linha($"Representante · {NomeDaAssinatura(e.Indicado)}");
		}
		else
		{
			t.Linha("Entre em um dojo ou funde sua escola. Uma escola fundada permanece até o fim do wipe.");
			if (dados.Escolas.TryGetValue(MestreDe(sig), out var escola)) t.Botao("matricula", $"Entrar no dojo {escola.Nome}");
			if (mestre != null)
			{
				t.Marca(mestre.Pos, mestre.Name);
				t.Linha($"Mestre local {mestre.Name} · {NomesDojo412[cidade]} · {EstilosDojo412[cidade]}");
				t.Botao("cidade", "Matricular perto do mestre");
			}
			for (int i = 0; i < EstilosDojo412.Length; i++) t.Botao($"fundar_{i}", $"Fundar · {EstilosDojo412[i]}", "Nome do dojo");
		}
		t.Linha("Escolas por vitórias na copa");
		foreach (var s in dados.Escolas.Values.OrderByDescending(x => x.Vitorias).ThenBy(x => x.Nome).Take(12))
			t.Linha($"{s.Nome} · {EstilosDojo412[s.Estilo]} · {s.Vitorias} vitórias");
	}
}
