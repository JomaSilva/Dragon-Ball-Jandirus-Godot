using Jandirus.Core.Npc;
using Jandirus.Core.Stats;
using Jandirus.Core.World;
using Jandirus.Net;
using LiteNetLib;

namespace Jandirus.Server;

public sealed partial class GameServer
{
	// (2026-12-16, o pedido 412) A operacao muda de local a cada etapa. Um botao de uma etapa passada nunca resolve a seguinte.
	private Vec2 AlvoDoAlerta412(ZoneKey z, Frente412 f)
	{
		if (f.Etapa == 0 || !f.Campo()) return f.Local();
		float t = ZoneCollision.TileSize;
		var deslocamento = f.Etapa == 1 ? new Vec2(6 * t, -3 * t) : new Vec2(-5 * t, 4 * t);
		Vec2 onde = MapaDaZonaOuCatalogo(z)?.PontoLivrePerto(f.Local() + deslocamento) ?? f.Local();
		return DentroDeBase(z, onde) || NaZonaSeguraDoNascimento(z, onde) ? f.Local() : onde;
	}

	private static bool PertoDoAlerta412(Vec2 pos, Vec2 alvo) => (pos - alvo).Length <= ZoneCollision.TileSize * 3;
	private static string TarefaAlerta412(Evento412 tipo) => tipo switch
	{
		Evento412.Meteoro => "Desviar um meteoro",
		Evento412.Vulcao => "Resfriar uma fissura",
		Evento412.Anomalia => "Estabilizar o campo de gravidade",
		Evento412.Fenda => "Fechar uma passagem dimensional",
		_ => "Posto avançado"
	};

	private static bool AceitaTregua412(ServerPlayer p, Fama412 a) => a.Perdoar && a.Tregua > 0 && p.Tregua412 != a.Tregua;

	private void TratarRevanche412(ServerPlayer p, Fama412 a, string acao, Tela412 t)
	{
		if (a.Perdoar && !AceitaTregua412(p, a)) { a.Arqui = ""; a.Perdoar = false; a.Vingancas = 0; _alterado412 = true; }
		if (a.Arqui == "") { t.Linha("Derrote uma organização. Um sobrevivente poderá voltar atrás de você."); return; }
		if (AceitaTregua412(p, a) && acao == "aceitar" && AliadosOuNovos(p).Count < Aliados.Maximo
			&& p.Peer != null && _contas.TryGetValue(p.Peer, out var conta) && !EstaFundido(p.Id) && p.CorpoDaPosse == null && !p.PersonagemConsumido)
		{
			var ficha = FichaDeVerdade(p);
			var aliado = Aliados.DoHabitante(ficha.ProximoAliado++, a.Arqui, a.RacaArqui, a.GeneroArqui, a.VisualArqui.Copiar(),
				a.Poder, NomeDoPlaneta(p.Zone.Name), NowMs(), Amizade.Cheia);
			AliadosOuNovos(p).Add(aliado);
			int anterior = p.Tregua412;
			p.Tregua412 = a.Tregua;
			Persistir(p, conta);
			if (conta.Slots[p.Slot]?.Tregua412 != a.Tregua)
			{
				AliadosOuNovos(p).Remove(aliado);
				ficha.ProximoAliado--;
				p.Tregua412 = anterior;
				t.Linha("Não foi possível salvar o mundo. Avise a administração.");
				return;
			}
			a.Arqui = "";
			a.Perdoar = false;
			a.Vingancas = 0;
			t.Linha("Trégua aceita. Seu antigo rival está na lista de aliados.");
			return;
		}
		if (a.Perdoar && acao == "rival") a.Perdoar = false;
		t.Linha($"{a.Arqui} · {a.Origem} · Revanche {a.Vingancas + 1}");
		if (a.Perdoar)
		{
			t.Linha("Você venceu. Quer mesmo continuar esta guerra?");
			if (AliadosOuNovos(p).Count < Aliados.Maximo) t.Botao("aceitar", "Oferecer uma trégua e recrutar");
			else t.Linha("Abra uma vaga na lista de aliados para recrutar.");
			t.Botao("rival", "Deixar fugir e enfrentar na próxima revanche");
		}
		else if (a.Volta > NowMs()) t.Linha($"Treinando e recrutando. Pode voltar em {1 + (a.Volta - NowMs()) / 60_000} min.");
		else t.Linha("O grupo está à sua procura. Consulte os alertas de um planeta habitado.");
	}

	private void MenuFrente412(ServerPlayer p, string aba, string acao, Tela412 t)
	{
		string sig = p.Assinatura;
		var a = FamaDe412(p);
		if (aba == "rancor") { TratarRevanche412(p, a, acao, t); return; }
		if (acao == "sair") { a.Faccao = ""; a.Grau = 0; }
		if (aba == "faccao")
		{
			if (a.Faccao == "") t.Linha("Aproxime-se de uma base durante a ocupação para entrar ou se infiltrar.");
			else
			{
				t.Linha($"{a.Faccao} · Operações vencidas {a.Grau}");
				t.Botao("sair", "Abandonar a organização");
			}
		}
		long agora = NowMs();
		foreach (var x in _m412.Frentes.Values.Where(x => EmCurso412(x, agora)))
			t.Linha($"{x.Planeta} · {x.Nome()} · {(x.Ate - agora + 59999) / 60000} min");
		if (!_m412.Frentes.TryGetValue(p.Zone.Hash, out var f) || !EmCurso412(f, agora)
			|| !_corpos412.TryGetValue(p.Zone.Hash, out var d) || f.Restam <= 0)
		{
			t.Linha("Sem alerta local. O Jornal Galáctico anuncia novas crises.");
			return;
		}
		string prefixo = $"{f.Serie}/{f.Etapa}/";
		Vec2 alvo = AlvoDoAlerta412(p.Zone, f);
		bool perto = PertoDoAlerta412(p.Pos, alvo);
		string tarefa = TarefaAlerta412(f.Tipo);
		if (perto && acao.StartsWith(prefixo, StringComparison.Ordinal))
		{
			switch (acao[prefixo.Length..])
			{
				case "campo" when f.Campo():
					f.Restam--;
					f.Etapa++;
					f.Participantes.Add(sig);
					if (f.Restam == 0) { t.Linha("Último ponto estabilizado. Aguarde o anúncio da cidade."); return; }
					break;
				case "entrar" when f.Exercito() && a.Faccao == "" && !f.Participantes.Contains(sig):
					a.Faccao = f.Grupo;
					break;
				case "reforco" when f.Exercito() && a.Faccao == f.Grupo && !f.Participantes.Contains(sig) && f.Cumplices.Count < 3:
					if (f.Cumplices.Add(sig)) f.Restam++;
					break;
				case "infiltrar" when f.Exercito() && f.Etapa == 0 && !f.Cumplices.Contains(sig):
					f.Participantes.Add(sig);
					f.Etapa++;
					SoltarRefem412(d);
					if (f.Restam > 1 && d.Guardas.Count > 1)
					{
						var soldado = d.Guardas[^1];
						d.Guardas.Remove(soldado);
						if (_players.GetValueOrDefault(soldado.Id) == soldado) RemoverNpc(soldado);
						f.Restam--;
					}
					if (a.Faccao == f.Grupo) { a.Faccao = ""; a.Grau = 0; }
					break;
			}
			alvo = AlvoDoAlerta412(p.Zone, f);
			perto = PertoDoAlerta412(p.Pos, alvo);
			prefixo = $"{f.Serie}/{f.Etapa}/";
		}
		t.Marca(alvo, tarefa);
		if (f.Campo())
		{
			t.Linha($"{tarefa} · {f.Etapa}/3");
			if (perto) t.Botao(prefixo + "campo", tarefa);
			else t.Linha("Aproxime-se do marcador e atualize este painel.");
			return;
		}
		t.Linha($"Alvo principal · {f.Chefe} · Inimigos restantes {f.Restam}");
		foreach (var n in d.Guardas) t.Marca(n.Pos, n.Name);
		if (f.Tipo == Evento412.Eco) t.Linha("A cópia usa o dobro do maior BP base do mundo. Reúna aliados para enfrentá-la.");
		if (!f.Exercito()) return;
		t.Linha($"{f.Grupo} · Domínio {f.Dominio}/3");
		if (d.Refem != null) t.Linha($"Refém · {d.Refem.Name}");
		t.Linha("Derrube o grupo para libertar a cidade. Quanto mais território ele toma, mais soldados envia.");
		if (!perto) { t.Linha("Aproxime-se do marcador e atualize este painel."); return; }
		if (a.Faccao == "" && !f.Participantes.Contains(sig)) t.Botao(prefixo + "entrar", "Juntar-se aos invasores");
		if (a.Faccao == f.Grupo && !f.Cumplices.Contains(sig) && !f.Participantes.Contains(sig) && f.Cumplices.Count < 3)
			t.Botao(prefixo + "reforco", "Chamar reforços e ajudar na conquista");
		if (f.Etapa == 0 && !f.Cumplices.Contains(sig)) t.Botao(prefixo + "infiltrar", "Infiltrar, libertar reféns e cortar reforços");
	}

	private readonly Dictionary<int, byte[]> _fitas412 = [];
	private void Vestir412(long agora)
	{
		foreach (var p in _players.Values.Where(p => p.Peer != null && EhJogador(p)).ToArray())
		{
			var v = new Vestes412 { Zona = p.Zone.Hash };
			PontosCidade412(p, v);
			VestirFama412(p, v, agora);
			VestirViagem417(p, v);
			PontosCampo417(p, v, agora);
			for (int i = 0; i < v.Pessoas.Count; i++)
			{
				var traje = v.Pessoas[i];
				if (!_players.TryGetValue(traje.Id, out var pessoa)) continue;
				if (!pessoa.Carregando) traje.Partes &= ~32;
				if (!ContagemLiga412(pessoa)) traje.Partes &= ~16;
				if (!CascoIsola(pessoa)) traje.Partes &= ~256;
				v.Pessoas[i] = traje;
			}
			if (_m412.Frentes.TryGetValue(p.Zone.Hash, out var f) && EmCurso412(f, agora))
			{
				v.Pontos.Add((AlvoDoAlerta412(p.Zone, f), f.Nome(), (int)f.Tipo));
				if (_corpos412.TryGetValue(p.Zone.Hash, out var d))
					foreach (var n in d.Guardas)
						if ((n.Pos - p.Pos).Length < 900)
							v.Pessoas.Add((n.Id, f.Tipo == Evento412.Vinganca ? 4 : 0, f.Exercito() ? f.Grupo : f.Nome(), ""));
			}
			var w = Protocol.Begin(Protocol.S2C.Vestes412);
			v.Escrever(w);
			if (_fitas412.TryGetValue(p.Id, out var anterior) && w.Data.AsSpan(0, w.Length).SequenceEqual(anterior)) continue;
			_fitas412[p.Id] = w.CopyData();
			p.Peer?.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
		}
	}
}
