using Jandirus.Core.World;
using Atlas = Jandirus.Core.World.AtlasDeAventura412;

namespace Jandirus.Server;

public sealed partial class GameServer
{
	private enum Tarefa412
	{
		Laboratorio, Fortaleza, Nave, Templo, Mente, Caverna, Coliseu,
		Dominio, Tecnica, Arvore, Morador, Rede, Amostras, Materiais, Meditacao, Reliquia, Makyo, Voo, Teleporte
	}

	public sealed class Caminho412
	{
		public int Parte;
		public bool Alternativa;
		public HashSet<string> Contatos = [];
	}

	private static string HistoriaDe412(string raca, bool neo) => neo ? "NeoTuffle" : raca switch
	{
		"Icer" => "Frost Demon",
		"Half-Saiyan" or "Half Saiyan" => "Halfbreed",
		_ => Historias412.ContainsKey(raca) ? raca : "Procedural",
	};

	private static Tarefa412 ProvaDaHistoria412(Caminho412 c, Historia412 h) =>
		c.Parte == 0 ? h.Tarefa : (c.Alternativa ? h.B : h.A).Tarefa;

	private void BaixaDaCampanha412(ServerPlayer p, ServerPlayer alvo)
	{
		if (!_m412.Aventuras.Pessoas.TryGetValue(p.Assinatura, out var v)) return;
		string raca = HistoriaDe412(p.Race, p.Ficha.NeoTuffle);
		if (!v.Campanhas.TryGetValue(raca, out var c) || c.Parte is not (0 or 2) || ProvaDaHistoria412(c, Historias412[raca]) != Tarefa412.Amostras) return;
		if (alvo.Race.Length > 0 && alvo.Papel is { Pacifico: false } && c.Contatos.Count < 3 && c.Contatos.Add(alvo.Race))
		{
			_alterado412 = true;
			Avisar(p, $"Amostras de espécies • {c.Contatos.Count} de 3");
		}
	}

	private static bool Escolha412(Caminho412 c, string acao)
	{
		if (c.Parte != 1 || acao is not ("rota.a" or "rota.b")) return false;
		c.Alternativa = acao == "rota.b";
		c.Parte = 2;
		c.Contatos.Clear();
		return true;
	}

	private void Campanha412(ServerPlayer p, Viajante412 v, string acao, Tela412 t)
	{
		string chave = HistoriaDe412(p.Race, p.Ficha.NeoTuffle);
		Historia412 h = Historias412[chave];
		if (!v.Campanhas.TryGetValue(chave, out var c)) v.Campanhas[chave] = c = new();
		t.Linha(h.Nome);
		t.Linha(h.Inicio);
		Escolha412(c, acao);
		if (c.Parte is 0 or 2)
		{
			var tarefa = ProvaDaHistoria412(c, h);
			if (c.Parte == 2) t.Linha(c.Alternativa ? h.B.Proposta : h.A.Proposta);
			t.Linha(DescricaoDaTarefa412(tarefa));
			if (acao == "verificar" && Cumpriu412(p, v, c, tarefa))
			{
				c.Parte++;
				if (c.Parte == 3)
				{
					Premiar412(p, "campanha");
					Persistir(p);
				}
				SalvarMundo412();
			}
			else
			{
				if (tarefa is Tarefa412.Rede or Tarefa412.Amostras)
					t.Linha($"Registros distintos • {c.Contatos.Count} de 3");
				if (acao == "verificar") t.Linha("Objetivo ainda incompleto.");
				t.Botao("verificar", tarefa == Tarefa412.Materiais ? "Entregar 100 recursos" : "Registrar progresso");
				return;
			}
		}
		if (c.Parte == 1)
		{
			t.Linha("Escolha seu caminho. A decisão vale até o fim da campanha.");
			t.Botao("rota.a", h.A.Proposta);
			t.Botao("rota.b", h.B.Proposta);
			return;
		}
		t.Linha("Desfecho da campanha");
		t.Linha(c.Alternativa ? h.B.Final : h.A.Final);
	}

	private static string DescricaoDaTarefa412(Tarefa412 tarefa) => tarefa switch
	{
		Tarefa412.Dominio => "Conquiste um planeta e mantenha o domínio até registrar o feito.",
		Tarefa412.Tecnica => "Crie e salve uma técnica personalizada.",
		Tarefa412.Arvore => "Registre o ritual a até dois passos de uma árvore viva.",
		Tarefa412.Morador => "Aproxime-se de um morador e registre o relato dele.",
		Tarefa412.Rede => "Registre sua passagem ao lado de três moradores diferentes.",
		Tarefa412.Amostras => "Registre moradores de três espécies ou derrote NPCs inimigos dessas espécies.",
		Tarefa412.Materiais => "Entregue 100 recursos para concluir a construção.",
		Tarefa412.Meditacao => "Medite com pelo menos metade do Ki e registre seu progresso sem interromper a meditação.",
		Tarefa412.Reliquia => "Recupere uma relíquia de expedição.",
		Tarefa412.Makyo => "Visite a estrela Makyo e registre o ritual enquanto medita.",
		Tarefa412.Voo => "Registre o reconhecimento enquanto voa sem veículo.",
		Tarefa412.Teleporte => "Use Instant Transmission para se deslocar até outra assinatura.",
		_ => $"Vença uma dungeon ou raid em {Atlas.Nome((int)tarefa)}.",
	};

	private bool Cumpriu412(ServerPlayer p, Viajante412 v, Caminho412 c, Tarefa412 tarefa)
	{
		switch (tarefa)
		{
			case Tarefa412.Dominio: return DominiosDe(p.Assinatura).Any(d => !PlanetaDoDominioMorreu(d));
			case Tarefa412.Tecnica: return p.Customizadas.Count > 0;
			case Tarefa412.Arvore:
				int cx = (int)(p.Pos.X / ZoneCollision.TileSize), cy = (int)(p.Pos.Y / ZoneCollision.TileSize);
				if (ChaveDePlaneta.Da(p.Zone) == null) return false;
				for (int x = cx - 2; x <= cx + 2; x++)
					for (int y = cy - 2; y <= cy + 2; y++)
						if (ArvoreDePe(p.Zone, x, y)) return true;
				return false;
			case Tarefa412.Morador: return HabitanteDaConversa(p) != null;
			case Tarefa412.Rede:
			case Tarefa412.Amostras:
				if (HabitanteDaConversa(p) is { Papel: { } papel } h)
					c.Contatos.Add(tarefa == Tarefa412.Rede ? $"{h.Zone.Hash}.{papel.Semente}" : h.Race);
				return c.Contatos.Count >= 3;
			case Tarefa412.Materiais: return CobrarRecursos(p, 100);
			case Tarefa412.Meditacao: return p.Ficha.med && p.Ficha.Ki >= p.Ficha.MaxKi / 2;
			case Tarefa412.Reliquia: return v.Reliquias.Count > 0;
			case Tarefa412.Makyo: return p.Zone.Equals(ZoneKey.Premade("Makyo_Star")) && p.Ficha.med;
			case Tarefa412.Voo: return p.Voando && !EstaPilotando(p.Id);
			case Tarefa412.Teleporte: return p.Ficha.teleskill > 1;
			default: return v.Regresso.ContainsKey((int)tarefa);
		}
	}
}
