using Jandirus.Core.World;
using Jandirus.Net;

namespace Jandirus.Server;

public sealed partial class GameServer
{
	// (2026-12-16, o pedido 412) A galeria usa as duas avenidas da praca. A marca nao altera colisao, soleira, planta nem titularidade das casas.
	private void PontosCidade412(ServerPlayer p, Vestes412 v)
	{
		if (!CidadePronta412()) return;
		long agora = NowMs();
		foreach (var q in Pracas412)
		{
			if (!p.Zone.Equals(q.Zona) || (p.Pos - q.Ponto()).Length > 28 * Tile412) continue;
			v.Pontos.Add((q.Ponto(), "Centro cívico", 22));
			var m = Registro412.Municipios.GetValueOrDefault(q.Chave);
			for (int i = 1; i <= 8; i++)
			{
				var sala = m?.Salas.Values.FirstOrDefault(s => s.Numero == i && (s.Ate == 0 || s.Ate > agora));
				if (sala == null) v.Pontos.Add((q.Balcao(i), $"Sala {i}", 21));
				else if (sala.Turno > agora) v.Pontos.Add((q.Balcao(i), $"Loja de {sala.Nome}", 20));
				else v.Pontos.Add((q.Balcao(i), $"Sala de {sala.Nome}", 21));
			}
			if (!Registro412.Missoes.TryGetValue(p.Assinatura, out var missao) || missao.Destino != q.Chave || missao.Etapa > 0) continue;
			if (missao.Grau == "A") v.Pontos.Add((Instalacao412(q), "Laboratório clandestino", 23));
			if (missao.Grau == "C") v.Pontos.Add((Campo412(q), "Campo de pesquisa", 24));
		}
	}

	private bool ComandoPraca412(ServerPlayer p, Praca412 q, string cmd, string arg, string texto, bool loja, long agora, bool ruina, Tela412 t)
	{
		var m = AbrirPraca412(Registro412, q);
		if (!NaPraca412(p, q)) return false;
		if (!loja || cmd is "publicar" or "sacar" or "troca") return AcaoGuilda412(p, q, m, cmd, arg, texto, loja, agora, t);
		switch (cmd)
		{
			case "hospital": case "academia": case "laboratorio":
				return arg == Tarifa412(m).ToString() && Servico412(m, p, cmd, t);
			case "imovel": case "alugar":
				return NovaSala412(m, p, cmd == "alugar", agora, t);
			case "contratar":
				if (!m.Salas.TryGetValue(p.Assinatura, out var sala) || sala.Turno > agora || (sala.Ate != 0 && sala.Ate < agora + HoraUrbana412)
					|| !MoverLote412(p, new("Zeni", Atendente426), false, t)) return false;
				sala.Turno = agora + HoraUrbana412;
				return true;
			case "entregar":
				return m.Salas.Remove(p.Assinatura);
			case "financiar":
				if (m.Fundo > 99_900 || !MoverLote412(p, new("Recursos", 100), false)) return false;
				m.Fundo += 100;
				Ajudar412(m, p);
				return true;
			case "obra":
				if ((!ruina && m.Danos == 0) || !MoverLote412(p, new("Recursos", 100), false)) return false;
				m.Danos = Math.Max(0, m.Danos - 1);
				m.Tecnologia = Math.Min(100, m.Tecnologia + 3);
				Impacto412(m, true);
				Ajudar412(m, p);
				return true;
			case "mandato": return Candidatar412(m, p, agora);
			case "investir": return Investir412(m, p.Assinatura, arg);
			case "frete": return !ZonaMorta(ZoneKey.Premade(arg)) && Despachar412(Registro412, q, p, arg);
			case "receber": return EntregarFrete412(Registro412, q, p);
			case "abandonar": return Registro412.Fretes.Remove(p.Assinatura);
			default: return false;
		}
	}

	private void MenuCidade412(ServerPlayer p, string aba, string acao, string texto, Tela412 t)
	{
		if (!CidadePronta412()) { t.Linha("O registro municipal está indisponível."); return; }
		long agora = NowMs();
		bool cidade = aba == "cidade";
		var q = MaisPerto412(p.Zone, p.Pos);
		bool perto = q != null && NaPraca412(p, q) && !ZonaMorta(p.Zone);
		bool crise = perto && Crise412(p.Zone, out var alerta) && MaisPerto412(p.Zone, alerta) == q;
		if (q != null && perto) Vencer412(AbrirPraca412(Registro412, q), agora);
		if (Registro412.Missoes.GetValueOrDefault(p.Assinatura)?.Ate <= agora) Registro412.Missoes.Remove(p.Assinatura);
		string[] partes = acao.Split(':');
		string cmd = partes.Length >= 2 ? partes[1] : "", arg = partes.Length == 3 ? partes[2] : "";
		if (acao.Length != 0 && cmd != "abrir")
		{
			bool aceito = false;
			double zeniAntes = p.Ficha.Zeni;
			if (p.Ficha.dead || p.Ficha.KO || p.Combate.EmCombate > 0 || p.EmPassagem || TempoParadoPara(p))
				t.Linha("Só é possível negociar em pé e fora de combate.");
			else if (crise && cmd is "publicar" or "troca" or "frete" or "receber")
				t.Linha("O comércio está suspenso nesta praça durante a crise.");
			else if (!cidade && acao == "campo" && !ZonaMorta(p.Zone))
				aceito = Negociar412(p, () => CampoDeMissao412(p, agora));
			else if (perto && q != null && q.Chave == partes[0])
			{
				List<(int X, int Y)> ruinas = cmd == "obra" ? Ruinas412(q) : [];
				aceito = Negociar412(p, () => ComandoPraca412(p, q, cmd, arg, texto, cidade, agora, ruinas.Count != 0, t));
				if (aceito && ruinas.Count > 0) Reerguer412(q.Zona, ruinas);
				if (aceito && cmd == "mandato") Anunciar412($"{p.NomeVisto} assumiu a prefeitura de {q.Nome} por 24 horas.");
				if (aceito && cmd is "obra" or "receber" or "premio") Premiar412(p, cidade ? "cidade" : "contratos");
			}
			if (aceito)
			{
				if (p.Ficha.Zeni != zeniAntes) MandarCarteira(p);
				MandarMochila(p);
				t.Linha("Registro confirmado.");
			}
			else if (t.Quadro.Aviso426.Length == 0) t.Linha("Ação recusada. Confira sua posição, o prazo, o saldo e o espaço na mochila.");
		}
		if (crise && acao == "") t.Linha("O comércio está suspenso nesta praça durante a crise.");
		if (!cidade) PainelGuilda412(p, q, t, agora);
		if (cidade && Registro412.Fretes.TryGetValue(p.Assinatura, out var carga))
		{
			t.Linha($"Frete de {PlanetaComercial412(carga.Origem)} para {PlanetaComercial412(carga.Destino)} · 200 Recursos");
			t.Linha(carga.Chegou ? "Carga entregue à alfândega. Receba em uma praça do destino."
				: "Decole na origem e pouse no destino a bordo da mesma nave.");
		}
		if (q == null)
		{
			t.Linha("Procure a praça na Terra, em Vegeta, Icer, Arlia ou Makyo.");
			return;
		}
		t.Marca(q.Ponto(), $"Praça de {q.Nome}");
		if (!perto)
		{
			var b = q.Planta;
			t.Linha($"Praça de {q.Nome} · célula {b.CentroX}, {b.CentroY}");
			t.Linha($"Vá até o centro cívico. Faltam {Math.Ceiling((p.Pos - q.Ponto()).Length / Tile412)} células.");
			return;
		}
		var m = AbrirPraca412(Registro412, q);
		if (!cidade) { QuadroLocal412(p, q, m, t, false, agora); return; }
		t.Linha($"Praça de {q.Nome} · {m.Populacao} habitantes · {m.Danos} obras pendentes");
		t.Linha($"Segurança {m.Seguranca} · Tecnologia {m.Tecnologia} · Prosperidade {m.Prosperidade}");
		string secao = cmd switch
		{
			"abrir" => arg,
			"imovel" or "alugar" or "contratar" or "entregar" or "publicar" or "troca" or "sacar" => "lojas",
			"mandato" or "financiar" or "obra" or "investir" => "governo",
			"receber" or "frete" or "abandonar" => "porto",
			_ => ""
		};
		string chave = q.Chave + ":";
		if (secao != "") t.Botao(chave + "abrir", "Voltar à praça");
		if (secao == "lojas")
		{
			if (m.Salas.TryGetValue(p.Assinatura, out var sala))
			{
				t.Marca(q.Balcao(sala.Numero), "Minha loja");
				t.Linha(sala.Ate == 0 ? $"Sala própria nº {sala.Numero}" : $"Sala nº {sala.Numero} · aluguel por mais {1 + (sala.Ate - agora) / 60000} min");
				t.Linha("Fique no balcão para vender ou contrate um atendente por uma hora.");
				if (sala.Turno > agora) t.Linha($"Atendente em serviço por mais {1 + (sala.Turno - agora) / 60000} min");
				else if (sala.Ate == 0 || sala.Ate >= agora + HoraUrbana412)
					t.Cobrar426(chave + "contratar", "Contratar atendente · 100 Zeni", Atendente426);
				t.Botao(chave + "entregar", "Devolver sala sem reembolso e fechar loja");
			}
			else if (m.Salas.Count < 8)
			{
				t.Cobrar426(chave + "imovel", "Comprar sala comercial · 12.000 Zeni", PrecoSala426);
				t.Cobrar426(chave + "alugar", "Alugar sala comercial por 24 horas · 500 Zeni", Aluguel426);
			}
			else t.Linha("Todas as salas estão ocupadas.");
			QuadroLocal412(p, q, m, t, true, agora);
		}
		else if (secao == "governo")
		{
			t.Linha($"Fundo público · {m.Fundo} Recursos · suas contribuições {m.Contribuicoes.GetValueOrDefault(p.Assinatura)}");
			t.Linha("Faça três doações, obras, fretes ou missões para assumir a prefeitura vaga.");
			if (m.Prefeito.Length == 0) t.Botao(chave + "mandato", "Assumir a prefeitura por 24 horas");
			else t.Linha($"Prefeitura de {m.Nome} · restam {1 + (m.Mandato - agora) / 60000} min");
			t.Botao(chave + "financiar", "Doar 100 Recursos ao fundo público");
			if (m.Danos > 0 || Ruinas412(q).Count > 0) t.Botao(chave + "obra", "Financiar reconstrução · 100 Recursos");
			if (m.Prefeito == p.Assinatura)
			{
				t.Linha("Cada projeto usa 100 Recursos do fundo público.");
				t.Botao(chave + "investir:guarda", "Guarda municipal · reduzir estragos");
				t.Botao(chave + "investir:ciencia", "Pesquisa · melhorar os serviços");
				t.Botao(chave + "investir:lar", "Moradias · atrair moradores e valorizar fretes");
			}
		}
		else if (secao == "porto")
		{
			if (!Registro412.Fretes.TryGetValue(p.Assinatura, out var f))
			{
				t.Linha("Despache 200 Recursos e leve a carga de nave. Cada entrega fortalece a relação comercial entre os dois planetas.");
				foreach (string planeta in Pracas412.Select(z => z.Zona.Name).Distinct().Where(nome => nome != q.Zona.Name && !ZonaMorta(ZoneKey.Premade(nome))))
					t.Botao(chave + "frete:" + planeta, $"Embarcar para {PlanetaComercial412(planeta)} · acordo nível {m.Acordos.GetValueOrDefault(planeta)}");
			}
			else if (f.Chegou && f.Destino == q.Zona.Name)
				t.Botao(chave + "receber", $"Receber pelo frete · {PrecoFrete412(m, f.Origem)} Zeni");
			else t.Botao(chave + "abandonar", "Abandonar frete e perder a carga");
		}
		else
		{
			t.Botao(chave + "abrir:lojas", "Imóveis e lojas de jogadores");
			t.Botao(chave + "abrir:governo", "Prefeitura e reconstrução");
			t.Botao(chave + "abrir:porto", "Fretes interplanetários");
			int preco = Tarifa412(m);
			t.Linha($"Serviços locais · {preco} Zeni por atendimento");
			t.Cobrar426(chave + "hospital:" + preco, "Hospital · tratar ferimentos", preco);
			t.Cobrar426(chave + "academia:" + preco, "Academia · recuperar vigor", preco);
			t.Cobrar426(chave + "laboratorio:" + preco, "Laboratório · estudar tecnologia", preco);
		}
	}
}
