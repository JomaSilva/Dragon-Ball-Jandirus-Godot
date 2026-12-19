using Jandirus.Core.Npc;
using Jandirus.Core.World;

namespace Jandirus.Server;

public sealed partial class GameServer
{
	// (2026-12-16, o pedido 412) A prova vem da presenca no mundo ou do resultado da crise. So a guilda de origem paga o contrato.
	private static readonly (string Grau, string Objetivo, int Valor)[] Graus412 =
	[
		("D", "Encontre o morador desaparecido", 120),
		("C", "Escolte um pesquisador até o campo", 300),
		("B", "Liberte uma cidade ocupada", 850),
		("A", "Investigue o laboratório clandestino em outro planeta", 1600),
		("S", "Impeça uma invasão planetária", 4000),
		("Z", "Vença a ameaça galáctica na expedição coletiva", 10000)
	];

	private static Vec2 Campo412(Praca412 q) => q.Ponto(-12, -4);
	private static Vec2 Instalacao412(Praca412 q) => q.Ponto(8, -4);
	private static bool VitoriaValida412(MissaoUrbana412 missao, string tipo, long agora)
	{
		if (missao.Ate <= agora || missao.Etapa != 0) return false;
		if ((missao.Grau, tipo) is not (("B", "organizacao") or ("S", "invasao") or ("Z", "raid"))) return false;
		missao.Etapa = 1;
		return true;
	}

	private void VitoriaCidade412(ServerPlayer p, string tipo)
	{
		if (!CidadePronta412() || !Registro412.Missoes.TryGetValue(p.Assinatura, out var missao) || !VitoriaValida412(missao, tipo, NowMs())) return;
		Avisar(p, "A guilda confirmou a vitória. Volte à praça de origem para receber.");
		_alterado412 = true;
	}

	private void BaixaCidade412(ServerPlayer p, ServerPlayer alvo)
	{
		if (alvo.Peer != null || !p.Zone.Equals(alvo.Zone) || !CidadePronta412()) return;
		string? posto = _postosCidade412.FirstOrDefault(x => x.Value == alvo.Id).Key;
		if (posto == null) return;
		if (posto.StartsWith("g:", StringComparison.Ordinal))
		{
			if (Registro412.Missoes.TryGetValue(posto[2..], out var missao) && missao.Etapa == 0) Registro412.Missoes.Remove(posto[2..]);
		}
		else
		{
			var partes = posto.Split(':');
			if (Registro412.Municipios.TryGetValue(partes[0], out var m) && m.Salas.TryGetValue(partes[1], out var s) && s.Turno > 0)
			{
				s.Turno = 0;
				m.Seguranca = Math.Max(0, m.Seguranca - 3);
			}
		}
		SalvarMundo412();
	}

	private bool AceitarMissao412(ServerPlayer p, Praca412 q, string grau, long agora)
	{
		if (!Graus412.Any(g => g.Grau == grau) || Registro412.Missoes.ContainsKey(p.Assinatura)) return false;
		Praca412? destino = q;
		if (grau == "A") destino = Pracas412.FirstOrDefault(x => !q.Zona.Equals(x.Zona) && !ZonaMorta(x.Zona));
		if (destino == null) return false;
		Registro412.Missoes[p.Assinatura] = new() { Grau = grau, Origem = q.Chave, Destino = destino.Chave, Ate = agora + 24 * HoraUrbana412 };
		return true;
	}

	private static bool PagarGuilda412(LivroUrbano412 livro, ServerPlayer p, Praca412 q, long agora)
	{
		if (!NaPraca412(p, q) || !livro.Missoes.TryGetValue(p.Assinatura, out var missao)
			|| missao.Origem != q.Chave || missao.Etapa != 1 || missao.Ate <= agora) return false;
		int valor = Graus412.FirstOrDefault(g => g.Grau == missao.Grau).Valor;
		if (!MoverLote412(p, new("Zeni", valor), true)) return false;
		Ajudar412(AbrirPraca412(livro, q), p);
		return livro.Missoes.Remove(p.Assinatura);
	}

	private bool CampoDeMissao412(ServerPlayer p, long agora)
	{
		if (!Registro412.Missoes.TryGetValue(p.Assinatura, out var missao) || missao.Etapa != 0 || missao.Ate <= agora
			|| Pracas412.FirstOrDefault(x => x.Chave == missao.Destino) is not { } q || !p.Zone.Equals(q.Zona)) return false;
		if (missao.Grau == "A")
		{
			if ((p.Pos - Instalacao412(q)).Length > 2 * Tile412) return false;
		}
		else
		{
			if (missao.Grau is not ("D" or "C") || NoPosto412(Expedicao412(p.Assinatura)) is not { } npc
				|| npc.Ficha.dead || npc.Ficha.KO || !npc.Zone.Equals(p.Zone) || (npc.Pos - p.Pos).Length > 3 * Tile412) return false;
			if (missao.Grau == "C" && ((npc.Pos - Campo412(q)).Length > 3 * Tile412 || (p.Pos - Campo412(q)).Length > 2 * Tile412)) return false;
		}
		missao.Etapa = 1;
		return true;
	}

	private void PainelGuilda412(ServerPlayer p, Praca412? q, Tela412 t, long agora)
	{
		if (!Registro412.Missoes.TryGetValue(p.Assinatura, out var missao) || missao.Ate <= agora)
		{
			t.Linha("Guilda de missões · Um contrato por vez, prazo de 24 horas.");
			if (q != null && NaPraca412(p, q))
				foreach (var (grau, rotulo, valor) in Graus412)
					t.Botao($"{q.Chave}:grau:{grau}", $"{grau} · {rotulo} · {valor} Zeni");
			return;
		}
		var origem = Pracas412.FirstOrDefault(x => x.Chave == missao.Origem);
		var destino = Pracas412.FirstOrDefault(x => x.Chave == missao.Destino);
		if (origem == null || destino == null) return;
		var g = Graus412.First(x => x.Grau == missao.Grau);
		t.Linha($"{g.Grau} · {g.Objetivo} · {g.Valor} Zeni");
		t.Linha($"Guilda de {origem.Nome} · restam {1 + (missao.Ate - agora) / 60000} min");
		if (missao.Etapa == 1)
		{
			t.Linha("Objetivo cumprido. Receba na praça de origem.");
			if (p.Zone.Equals(origem.Zona)) t.Marca(origem.Ponto(), "Receber na guilda");
			if (NaPraca412(p, origem)) t.Botao($"{origem.Chave}:premio", "Receber na guilda");
			return;
		}
		if (missao.Grau is "D" or "C" or "A")
		{
			Vec2 local = missao.Grau == "A" ? Instalacao412(destino) : Campo412(destino);
			t.Linha($"Destino {destino.Nome} · célula {(int)(local.X / Tile412)}, {(int)(local.Y / Tile412)}");
			if (missao.Grau == "C") t.Linha("O pesquisador sai da praça. Siga pela rua ao norte e vire à esquerda. Espere por ele nas curvas.");
			if (p.Zone.Equals(destino.Zona))
			{
				t.Marca(local, g.Objetivo);
				if (NoPosto412(Expedicao412(p.Assinatura)) is { } n) t.Marca(n.Pos, n.Name);
				t.Botao("campo", missao.Grau == "A" ? "Inspecionar a instalação" : "Confirmar encontro");
			}
		}
		else t.Linha("Participe do evento correspondente. A vitória chega à guilda pelo servidor.");
		if (NaPraca412(p, origem)) t.Botao($"{origem.Chave}:desistir", "Encerrar sem prêmio");
	}

	private void QuadroLocal412(ServerPlayer p, Praca412 q, Municipio412 m, Tela412 t, bool loja, long agora)
	{
		t.Linha(loja ? "Vitrine · Cobre em Zeni pelo lote inteiro." : "Pedidos locais · A recompensa fica guardada até a entrega.");
		if (!loja || m.Salas.ContainsKey(p.Assinatura))
		{
			t.Linha("0 Zeni · 1 Recursos · 2 Maçã · 3 Carne · 4 Peixe · 5 Truta");
			t.Linha("6 Salmão · 7 Semente de Macieira · 8 Bandagens · 9 Kit médico · 10 Senzu");
			t.Linha("Digite quatro números. 2 3 0 50 oferece 3 maçãs por 50 Zeni.");
			t.Botao($"{q.Chave}:publicar", loja ? "Colocar na vitrine" : "Publicar com garantia", "Oferta, quantidade, pedido, quantidade");
		}
		foreach (var o in m.Quadro.Where(x => x.Loja == loja))
		{
			bool minha = o.Dono == p.Assinatura;
			if (minha)
			{
				t.Botao($"{q.Chave}:sacar:{o.Numero}", o.Entregue ? $"Retirar pagamento · {Mostrar412(o.Pedido)}" : $"Cancelar e retirar · {Mostrar412(o.Premio)}");
				continue;
			}
			if (o.Entregue || (loja && (!m.Salas.TryGetValue(o.Dono, out var s) || !EmTurno412(q, o.Dono, s, agora)))) continue;
			t.Linha($"{o.Nome} oferece {Mostrar412(o.Premio)}");
			// (2026-12-17, o pedido 426) O comprador entrega o pedido. O premio e o saque do vendedor nunca sao custos.
			string acao = $"{q.Chave}:troca:{o.Numero}", rotulo = $"Entregar {Mostrar412(o.Pedido)} e receber";
			if (o.Pedido.Tipo == "Zeni") t.Cobrar426(acao, rotulo, o.Pedido.Quantidade);
			else t.Botao(acao, rotulo);
		}
	}

	private bool AcaoGuilda412(ServerPlayer p, Praca412 q, Municipio412 m, string cmd, string arg, string texto, bool loja, long agora, Tela412 t)
	{
		if (cmd == "publicar") return (!loja || m.Salas.ContainsKey(p.Assinatura)) && Publicar412(Registro412, m, p, texto, loja, t);
		if (cmd is "troca" or "sacar" && long.TryParse(arg, out long numero))
		{
			var o = m.Quadro.Find(x => x.Numero == numero);
			bool aberta = o != null && m.Salas.TryGetValue(o.Dono, out var s) && EmTurno412(q, o.Dono, s, agora);
			return Liquidar412(m, p, numero, loja, cmd == "sacar", aberta, t);
		}
		if (loja) return false;
		if (cmd == "premio") return PagarGuilda412(Registro412, p, q, agora);
		if (cmd == "grau") return AceitarMissao412(p, q, arg, agora);
		return cmd == "desistir" && Registro412.Missoes.TryGetValue(p.Assinatura, out var missao) && missao.Origem == q.Chave
			&& missao.Etapa == 0 && Registro412.Missoes.Remove(p.Assinatura);
	}
}
