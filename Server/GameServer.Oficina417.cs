// (2026-12-16, o pedido 417) O piso pode ser natural. A porta e o contorno precisam ser do dono.
using Jandirus.Core.Tech;
using Jandirus.Core.World;
using Jandirus.Core.Stats;
namespace Jandirus.Server;

public sealed partial class GameServer
{
	private static readonly string[] Funcoes417 = ["Cozinha", "Fazenda", "Câmara de gravidade"];
	private static Vec2 Centro417(Sala417 s) => new((s.X + .5f) * 32, (s.Y + .5f) * 32);

	private static HashSet<(int, int)>? Contorno417(int x, int y, Func<int, int, int> celula)
	{
		HashSet<(int, int)> livres = [];
		Queue<(int, int)> fila = new();
		bool porta = false;
		fila.Enqueue((x, y));
		while (fila.TryDequeue(out var c))
		{
			if (livres.Contains(c)) continue;
			int tipo = celula(c.Item1, c.Item2);
			if (tipo < 0) return null;
			if (tipo != 0) { porta |= tipo == 2; continue; }
			if (livres.Count >= 144) return null;
			livres.Add(c);
			fila.Enqueue((c.Item1 + 1, c.Item2));
			fila.Enqueue((c.Item1 - 1, c.Item2));
			fila.Enqueue((c.Item1, c.Item2 + 1));
			fila.Enqueue((c.Item1, c.Item2 - 1));
		}
		return porta && livres.Count >= 4 ? livres : null;
	}

	// (2026-12-17, o pedido 420) O conves da Capital nao aceita blocos de base. A faixa de treino fica
	// a leste da plataforma, longe da chegada, da ponte e do casco, sem ocupar as passagens.
	private static readonly (int X, int Y) CentroDaCamara420 = (NaveGrande.CelDaChegada.X + 9, NaveGrande.CelDaChegada.Y);
	private static readonly HashSet<(int, int)> PisoDoConves420 =
		(from x in Enumerable.Range(CentroDaCamara420.X - 4, 9)
		 from y in Enumerable.Range(CentroDaCamara420.Y - 4, 9)
		 select (x, y)).ToHashSet();

	private Nave? CapitalDoDono420(ServerPlayer p) =>
		NaveDesteInterior(p) is { } n && NaveGrande.EhNaveGrande(n.Tipo) && EDaContaDona(n.DonoConta, p) ? n : null;

	private Sala417? CamaraNoConves420(ServerPlayer p) =>
		PisoDoConves420.Contains(RegrasDeBloco.CelulaDoCorpo(p.Pos)) ? CapitalDoDono420(p)?.Camara420 : null;

	private HashSet<(int, int)>? Piso417(ServerPlayer p, int x, int y)
	{
		if (NaveGrande.EhInterior(p.Zone, out _))
			return CapitalDoDono420(p) != null && PisoDoConves420.Contains((x, y)) ? PisoDoConves420 : null;
		if (ChaveDePlaneta.Da(p.Zone) == null || ZonaMorta(p.Zone)) return null;
		if (MapaDaZonaOuCatalogo(p.Zone) is not { } mapa) return null;
		return Contorno417(x, y, (i, j) =>
		{
			if (i < 0 || j < 0 || i >= mapa.Width || j >= mapa.Height) return -1;
			if (BlocoEm(p.Zone, i, j) is not { } b) return 0;
			if (!EDonoDoBloco(b, p)) return -1;
			return b.Def.Classe switch { ClasseDeBloco.Porta => 2, ClasseDeBloco.Parede => 1, _ => 0 };
		});
	}

	private static Sala417[] Dentro417(MochilaCampo417 b, ulong z, HashSet<(int, int)> piso) =>
		b.Salas.Values.Where(s => s.Zona == z && piso.Contains((s.X, s.Y))).ToArray();

	private Sala417? NoComodo417(ServerPlayer p, MochilaCampo417 b)
	{
		if (NaveGrande.EhInterior(p.Zone, out _)) return CamaraNoConves420(p);
		if (!b.Salas.Values.Any(s => s.Zona == p.Zone.Hash && Math.Abs(s.X - p.Pos.X / 32) <= 145 && Math.Abs(s.Y - p.Pos.Y / 32) <= 145)) return null;
		var piso = Piso417(p, (int)p.Pos.X / 32, (int)(p.Pos.Y + MoveRules.FeetOffsetY) / 32);
		return piso != null && Dentro417(b, p.Zone.Hash, piso) is [var sala] ? sala : null;
	}

	private bool SalaValida417(ServerPlayer p, Sala417 s) =>
		s.Zona == p.Zone.Hash && BlocoEm(p.Zone, s.X, s.Y) is not { Def.Classe: ClasseDeBloco.Parede or ClasseDeBloco.Porta };

	private static int TetoSala417(bool nave) => nave ? 2 : 3;
	private static bool Subir417(Fighter f, Sala417 sala, bool nave)
	{
		int preco = 2500 * (sala.Grau + 1);
		if (sala.Grau >= TetoSala417(nave) || f.Recursos < preco) return false;
		f.Recursos -= preco;
		sala.Grau++;
		return true;
	}

	private static string OfertaSala417(string chave, int nivel, string acao) => $"oficina:{chave}:{nivel}:{acao}";

	private void Oficina417(ServerPlayer p, string cmd, Tela412 t, string texto = "")
	{
		var b = ViajanteDe412(p).Campo;
		if (!NaveGrande.EhInterior(p.Zone, out _))
		{
			OficinaInterna420(p, cmd, t, texto, b, false);
			return;
		}
		if (CapitalDoDono420(p) is not { } n)
		{
			t.Linha("Só o dono da nave capital pode configurar a câmara de bordo.");
			return;
		}
		t.Linha("Câmara de bordo · setor de 9 × 9 à direita da plataforma. Se a nave explodir, a câmara se perde.");
		if (!PisoDoConves420.Contains(RegrasDeBloco.CelulaDoCorpo(p.Pos)))
		{
			t.Marca(NaveGrande.PixelDe(CentroDaCamara420), Funcoes417[2]);
			t.Linha("Vá até o setor de treino e clique em Atualizar.");
			return;
		}

		// (2026-12-17, o pedido 420) A Oficina usa o mesmo painel e as mesmas cobrancas. A unica copia permanente fica na nave.
		var bordo = new MochilaCampo417();
		var antes = n.Camara420;
		if (antes != null) bordo.Salas[$"{antes.Zona}/{antes.X}/{antes.Y}"] = antes;
		var estado = (antes?.Grau, antes?.Gravidade420?.Max, antes?.Gravidade420?.Trava);
		OficinaInterna420(p, cmd, t, texto, bordo, true);
		var atual = n.Camara420 = bordo.Salas.Values.SingleOrDefault();
		if (antes != atual || estado != (atual?.Grau, atual?.Gravidade420?.Max, atual?.Gravidade420?.Trava)) GravarNaves();
	}

	private void OficinaInterna420(ServerPlayer p, string cmd, Tela412 t, string texto, MochilaCampo417 b, bool nave)
	{
		var (x, y) = nave ? CentroDaCamara420 : RegrasDeBloco.CelulaDoCorpo(p.Pos);
		string chave = $"{p.Zone.Hash}/{x}/{y}";
		if (!nave) t.Linha("Feche de 4 a 144 casas com paredes e uma porta suas. Fique dentro e escolha uma função.");
		if (b.Salas.TryGetValue(chave, out var aqui))
		{
			if (cmd == OfertaSala417(chave, aqui.Grau, "retirar"))
			{
				if (aqui.Bichos > 0) b.Rebanho[aqui.Qualidade - 1] += aqui.Bichos;
				b.Salas.Remove(chave);
				if (aqui.Funcao == 2) DesligarSala420(aqui);
			}
			else t.Botao(OfertaSala417(chave, aqui.Grau, "retirar"), aqui.Funcao == 2
				? "Desmontar a câmara e perder as melhorias, sem reembolso"
				: "Retirar a função e recolher os animais, sem reembolso");
		}
		var piso = Piso417(p, x, y);
		if (piso == null) { t.Linha("Nenhum cômodo fechado aqui."); return; }
		var internos = Dentro417(b, p.Zone.Hash, piso);
		if (internos.Length > 1)
		{
			t.Linha("Há mais de uma função aqui. Separe as salas ou retire uma função no marcador.");
			return;
		}
		if (internos.Length == 0)
		{
			bool designando = cmd.StartsWith(OfertaSala417(chave, 0, "criar"), StringComparison.Ordinal);
			if (!designando) t.Linha("No planeta o limite é nível 3. Na nave capital é nível 2.");
			for (int i = nave ? 2 : 0; i < Funcoes417.Length; i++)
			{
				if (cmd == OfertaSala417(chave, 0, $"criar{i}") && b.Salas.Count < 64)
				{
					var nova = new Sala417 { X = x, Y = y, Zona = p.Zone.Hash, Funcao = i };
					if (Subir417(p.Ficha, nova, nave)) { b.Salas[chave] = nova; Persistir(p); }
					else t.Linha("Recursos insuficientes.");
					break;
				}
				if (designando) continue;
				t.Linha(Funcoes417[i]);
				t.Botao(OfertaSala417(chave, 0, $"criar{i}"), "Designar por 2.500 Recursos");
			}
			if (!b.Salas.ContainsKey(chave)) return;
		}
		var s = internos.Length == 0 ? b.Salas[chave] : internos[0];
		string Acao(string nome) => OfertaSala417($"{s.Zona}/{s.X}/{s.Y}", s.Grau, nome);
		if (cmd == Acao("subir"))
		{
			if (Subir417(p.Ficha, s, nave)) Persistir(p);
			else t.Linha("Recursos insuficientes.");
		}
		t.Marca(Centro417(s), Funcoes417[s.Funcao]);
		t.Linha(Funcoes417[s.Funcao]);
		t.Linha($"Nível {s.Grau} de {TetoSala417(nave)}");
		if (s.Grau < TetoSala417(nave)) t.Botao(Acao("subir"), $"Melhorar por {2500 * (s.Grau + 1)} Recursos");
		switch (s.Funcao)
		{
			case 0: t.Linha($"Pratos {s.Grau * 15}% mais fortes ao cozinhar aqui."); break;
			case 1: Fazenda417(b, s, cmd, t, NowMs(), Acao); break;
			case 2:
				t.Linha($"+{s.Grau * 10}% de maestria ao treinar sob gravidade aqui.");
				// (2026-12-17, o pedido 420) O recinto e a maquina sao os mesmos no treino e no painel.
				MaquinaDaSala420(p, s, cmd, texto, t, Acao);
				TreinoDaSala420(p, s, cmd, t, Acao);
				break;
		}
	}

	private static bool ColherFazenda417(MochilaCampo417 b, Sala417 s, long agora)
	{
		if (s.Bichos == 0 || s.Ordenha > agora) return false;
		ref int carne = ref b.Ingredientes[5 + s.Qualidade];
		if (carne >= 999) return false;
		carne = Math.Min(999, carne + s.Grau * s.Bichos);
		s.Ordenha = agora + 1800000;
		return true;
	}

	private static void Fazenda417(MochilaCampo417 b, Sala417 s, string cmd, Tela412 t, long agora, Func<string, string> acao)
	{
		if (cmd == acao("colheita")) ColherFazenda417(b, s, agora);
		for (int i = 0; i < 3; i++)
		{
			if (b.Rebanho[i] == 0 || s.Bichos >= 3 || s.Bichos > 0 && s.Qualidade != i + 1) continue;
			if (cmd == acao($"criarAnimal{i}"))
			{
				s.Qualidade = i + 1;
				s.Bichos++;
				b.Rebanho[i]--;
				s.Ordenha = agora + 1800000;
			}
			else t.Botao(acao($"criarAnimal{i}"), $"Alojar animal de qualidade {i + 1}");
		}
		t.Linha($"Animais {s.Bichos}/3 · produção a cada 30 min · carne ×{s.Grau * s.Bichos}");
		if (s.Bichos == 0) t.Linha("Domestique animais no painel de exploração.");
		else if (s.Ordenha <= agora) t.Botao(acao("colheita"), "Recolher a produção");
		else t.Linha($"Produção em {(s.Ordenha - agora + 59999) / 60000} min");
	}

	private static int Melhor417(MochilaCampo417 b, int tipo)
	{
		for (int i = 3; i > 0; i--) if (b.Ingredientes[tipo * 3 + i - 1] > 0) return i;
		return 0;
	}

	private static bool Preparar417(MochilaCampo417 b, int receita, int cozinha, long agora, bool servir)
	{
		int[] itens = [0, 0, 0];
		for (int i = 0; i < 3; i++)
			if ((receita & 1 << i) != 0 && (itens[i] = Melhor417(b, i)) == 0) return false;
		if (!servir) return true;
		for (int i = 0; i < 3; i++) if (itens[i] > 0) b.Ingredientes[3 * i + itens[i] - 1]--;
		double mult = (1 + .15 * cozinha) * (1 + .20 * itens[1] + (itens[0] * itens[2] > 0 ? .20 : 0));
		b.Ki = .04 * itens[0] * mult;
		b.Peso = .04 * itens[2] * mult;
		b.PratoAte = agora + 3600000;
		return true;
	}

	private void Cozinha417(ServerPlayer p, string cmd, Tela412 t)
	{
		var b = ViajanteDe412(p).Campo;
		long agora = NowMs();
		int cozinha = NoComodo417(p, b) is { Funcao: 0 } sala ? sala.Grau : 0;
		t.Linha("Refeições opcionais duram 1 h. Cada prato substitui o anterior e usa a melhor qualidade disponível.");
		t.Linha("Feijão recupera Ki. Carne acelera a maestria de gravidade. Pimenta e combinações ampliam o efeito.");
		t.Linha($"Cozinha nível {cozinha} · bônus de preparo {15 * cozinha}%");
		string[] nomes = ["Feijão", "Pimenta", "Carne"];
		for (int i = 0; i < 3; i++)
		{
			t.Linha(nomes[i]);
			t.Linha($"I ×{b.Ingredientes[i * 3]} · II ×{b.Ingredientes[i * 3 + 1]} · III ×{b.Ingredientes[i * 3 + 2]}");
		}
		string[] pratos = ["", "Feijão cozido", "", "Feijão apimentado", "Carne assada", "Ensopado", "Carne picante", "Ensopado completo"];
		for (int i = 1; i < pratos.Length; i++)
		{
			if (i == 2) continue;
			bool servir = cmd == $"mesa:prato{i}";
			if (Preparar417(b, i, cozinha, agora, servir) && !servir) t.Botao($"mesa:prato{i}", pratos[i]);
		}
		if (b.PratoAte > agora)
			t.Linha($"{(b.PratoAte - agora + 59999) / 60000} min · Ki +{b.Ki * 100:0.#}% · maestria +{b.Peso * 100:0.#}%");
	}

	private void TickCampo417(long agora)
	{
		foreach (var (id, v) in _guardas417.ToArray())
		{
			bool existe = _players.GetValueOrDefault(v.Npc.Id) == v.Npc;
			if (existe && !v.Npc.Deitado && !v.Npc.Ficha.dead && v.Fim > agora && _players.GetValueOrDefault(id) is { Peer: not null } dono
				&& dono.Zone.Equals(v.Zona) && dono.Assinatura == v.Pessoa && !dono.Ficha.dead
				&& (v.Premio >= 0 || NoComodo417(dono, ViajanteDe412(dono).Campo) is { Funcao: 2 })) continue;
			_guardas417.Remove(id);
			if (existe) RemoverNpc(v.Npc);
		}
		foreach (var p in _players.Values)
		{
			if (p.Peer == null || !EhJogador(p)) continue;
			var f = p.Ficha;
			f.KiCampo417 = f.PesoCampo417 = 0;
			if (f.dead || EstaFundido(p.Id) || NaMente(p) || PosseDoTuffleDe(p.Id) != null || FichaDeVerdade(p) != f
				|| !_m412.Aventuras.Pessoas.TryGetValue(p.Assinatura, out var a)) continue;
			var b = a.Campo;
			int grau = NoComodo417(p, b) is { Funcao: 2 } s ? s.Grau : 0;
			AplicarPrato417(f, b, grau, agora);
		}
	}

	private static void AplicarPrato417(Fighter f, MochilaCampo417 b, int grau, long agora)
	{
		f.KiCampo417 = b.Acervo.Count(id => id < 3) * .01 + (b.PratoAte > agora ? b.Ki : 0);
		f.PesoCampo417 = b.Acervo.Count(id => id >= 3) * .02 + (b.PratoAte > agora ? b.Peso : 0) + grau * .1;
	}
}
