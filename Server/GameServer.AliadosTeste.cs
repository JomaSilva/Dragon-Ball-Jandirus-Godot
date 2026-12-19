using Godot;
using Jandirus.Core.Forms;
using Jandirus.Core.Items;
using Jandirus.Core.Npc;
using Jandirus.Core.Stats;
using Jandirus.Core.Tech;
using Jandirus.Core.World;
using Jandirus.Net;
using LiteNetLib.Utils;

namespace Jandirus.Server;

/// <summary>
/// A BANCADA DA AMIZADE E DOS ALIADOS (`--aliadosteste`, 2026-10-21). Os corpos sao forjados, no boot, e cada
/// regra e lida pela producao: o verbo entra por `Verbo`, o pacote da aba sai pelo `FioDosAliados.Ler`, e cada
/// botao `*DeTeste` e ligado num try/finally pra mostrar que a mesma regua reprova.
///
///     Godot --headless -- --server --port 10140 --aliadosteste
/// </summary>
public partial class GameServer
{
	private int _amiOk, _amiFalhou;
	private int _lugarDosAliados = 92001;

	private void AfirmarAmi(string nome, bool cond, string detalhe = "")
	{
		if (cond) { _amiOk++; GD.Print($"[aliados]   OK    {nome}" + (detalhe.Length > 0 ? $"   [{detalhe}]" : "")); }
		else { _amiFalhou++; GD.PrintErr($"[aliados]   FALHA {nome}   [{detalhe}]"); }
	}

	/// <summary>Um corpo de jogador forjado (conta e slot dao a assinatura; sem tela). O id sai do `_nextId` de producao.</summary>
	private ServerPlayer ForjarJogadorDeAliado(string nome, int slot, Vec2 onde, double bp)
	{
		var novo = new ServerPlayer
		{
			Id = _nextId++,
			Peer = null,
			Name = nome,
			Race = "Human",
			Genero = "Male",
			Idade = 25,
			Class = "Normal",
			Zone = ZonaDaBancadaDeProjetil,
			Pos = onde,
			Conta = "bancada_aliados",
			Slot = slot,
			Ficha = new Fighter { Name = nome, Race = "Human", BP = bp, HP = 100, Class = "Normal" },
			Livro = new Jandirus.Core.Skills.SkillBook(),
			Visual = new Jandirus.Core.Appearance.Appearance(),
		};
		PorNoMundo(novo);
		novo.Ficha.Ki = novo.Ficha.MaxKi;
		novo.Ficha.Tick(agoraMs: NowMs());
		novo.Ficha.HP = 100;
		return novo;
	}

	/// <summary>Um chao de verdade, duas celulas lado a lado, pra o par da bancada nao nascer na agua.</summary>
	private Vec2 ChaoDaAmizade(ZoneKey zona)
	{
		ZoneCollision? mapa = MapaDaZonaOuCatalogo(zona);
		if (mapa == null) return new Vec2(16 * ZoneCollision.TileSize + 16, 16 * ZoneCollision.TileSize + 16);
		for (int y = 12; y < 220; y += 4)
			for (int x = 12; x < 220; x += 3)
				if (mapa.ServeDeChao(x, y) && mapa.ServeDeChao(x + 1, y))
					return new Vec2(x * ZoneCollision.TileSize + 16, y * ZoneCollision.TileSize + 16);
		return new Vec2(16 * ZoneCollision.TileSize + 16, 16 * ZoneCollision.TileSize + 16);
	}

	private ServerPlayer? NascerHabitante(string molde, Vec2 onde)
	{
		ServerPlayer? npc = NascerNpc(molde, ZonaDaBancadaDeProjetil, onde, (ulong)_lugarDosAliados++);
		if (npc == null) return null;
		npc.Ficha.HP = 100;
		npc.Ficha.Tick(agoraMs: NowMs());
		npc.Ficha.HP = 100;
		return npc;
	}

	/// <summary>Tira do alcance quem ja estava na zona (o povoamento), e guarda onde estava.</summary>
	private void AfastarQuemEstiverPerto(ServerPlayer pl, List<(ServerPlayer Corpo, Vec2 Onde)> guardar, params ServerPlayer[] meus)
	{
		foreach (ServerPlayer o in ZoneList(pl.Zone.Hash).ToList())
		{
			if (o == pl || meus.Contains(o) || !AoAlcanceDaTeclaE(pl, o)) continue;
			guardar.Add((o, o.Pos));
			o.Pos = pl.Pos + new Vec2(8000, 8000);
		}
	}

	private bool DarItem(ServerPlayer pl, ServerPlayer npc, Func<string, bool> qual, out double ganho, out List<string> falas)
	{
		double antes = LacoDe(npc, pl)?.Pontos ?? 0;
		EscutaDeEscolhas ??= [];
		EscutaDeEscolhas.Clear();
		falas = Ouvir(() => Verbo(pl, Amizade.VerboPresente, ""));
		string rotulo = "";
		foreach ((int _, string _, List<string> itens) in EscutaDeEscolhas)
			foreach (string item in itens)
				if (rotulo.Length == 0 && qual(item)) rotulo = item;
		if (rotulo.Length == 0) { ganho = 0; return false; }
		falas = Ouvir(() => Verbo(pl, Amizade.VerboPresente, rotulo));
		ganho = (LacoDe(npc, pl)?.Pontos ?? 0) - antes;
		return true;
	}

	private string PoderNoPacote(ServerPlayer pl)
	{
		EscutaDosAliados ??= [];
		EscutaDosAliados.Clear();
		MandarAliados(pl, forcar: true);
		if (EscutaDosAliados.Count == 0) return "";
		var r = new NetDataReader(EscutaDosAliados[^1].Pacote);
		r.GetByte();
		AliadosState s = FioDosAliados.Ler(r);
		return s.Aliados.Count == 0 ? "" : s.Aliados[0].Poder;
	}

	private void IgualarPoder(ServerPlayer a, ServerPlayer b)
	{
		double poder = Math.Max(1, Math.Max(a.Ficha.expressedBP, b.Ficha.expressedBP));
		a.Ficha.expressedBP = b.Ficha.expressedBP = poder;
		a.Ficha.HP = b.Ficha.HP = 100;
	}

	private void SoltarOsBotoesDosAliados()
	{
		HabitanteSemMenuDeTeste = false;
		MenuAbertoSemFolgaDeTeste = false;
		TreinoDeAmizadeEhDerrotaDeTeste = false;
		TreinoSemMedoDeTeste = false;
		TreinoComEspeciaisDeTeste = false;
		TreinoSemMetadeDeTeste = false;
		ApanharNaoZeraDeTeste = false;
		RecrutaSemAmizadeDeTeste = false;
		AmizadeHerdaAVagaDeTeste = false;
		AliadoVoltaAoMorrerDeTeste = false;
		AliadoForaDoLutoDeTeste = false;
		PoderDoAliadoEmNumeroDeTeste = false;
		Amizade.QualquerHabitanteDeTeste = false;
		Amizade.SemRetornoDecrescenteDeTeste = false;
		EscutaDosAliados = null;
		EscutaDeEscolhas = null;
		EscutaDeAvisos = null;
		EscutaDeFalas = null;   // (2026-12-08, o pedido 315) a fala da pergunta, na familia 3c
	}

	public void RodarBancadaDosAliados()
	{
		_amiOk = _amiFalhou = 0;
		GD.Print("[aliados] ================ AMIZADE, TREINO E ALIADOS (2026-10-21) ================");
		var afastados = new List<(ServerPlayer Corpo, Vec2 Onde)>();
		var criados = new List<ServerPlayer>();
		string sig = "";
		ZoneKey zona = ZonaDaBancadaDeProjetil;
		try
		{
			EscutaDosAliados = [];

			// ---------------------------------------------------------------- 1. a regra pura
			GD.Print("[aliados] -- 1) o valor do presente, quem entra, o retorno --");
			ItemDef senzu = CatalogoDeItens.Get(CatalogoDeItens.Senzu)!;
			ItemDef maca = CatalogoDeItens.Get(CatalogoDeItens.Maca)!;
			ItemDef scouter = CatalogoDeItens.Get(CatalogoDeItens.Scouter)!;
			AfirmarAmi("a Senzu vale 20, de proposito acima da comida", Amizade.ValorDoPresente(CatalogoDeItens.Senzu, senzu, 0) == Amizade.PontosDaSenzu);
			AfirmarAmi("a maca (nutricao 6) vale 3, no teto da comida",
					  Math.Abs(Amizade.ValorDoPresente(CatalogoDeItens.Maca, maca, 0) - 3) < 0.01);
			AfirmarAmi("sem preco e sem nutricao o item nao e presente", Amizade.ValorDoPresente(CatalogoDeItens.Scouter, scouter, 0) == 0);
			AfirmarAmi("o Scouter (8.000 zeni) vale cerca de 9,5, e nada passa do teto",
					  Math.Abs(Amizade.ValorDoPresente(CatalogoDeItens.Scouter, scouter, 8000) - 9.515) < 0.05
					  && Amizade.ValorDoPresente(CatalogoDeItens.Scouter, scouter, 1_000_000_000) == Amizade.TetoDoPresente);
			AfirmarAmi("capsula com gaveta, Potara e o que tem '|' nao se dao",
					  !Amizade.DaPraDar("PeeKay|c1|2", scouter, 8000)
					  && !Amizade.DaPraDar(CatalogoDeItens.BrincosPotara, CatalogoDeItens.Get(CatalogoDeItens.BrincosPotara), 1000)
					  && Amizade.DaPraDar(CatalogoDeItens.Maca, maca, 0));
			AfirmarAmi("poder desigual e a mesma recusa do spar entre habitantes (acima do limiar, ou abaixo do inverso)",
					  Amizade.PoderDesigual(4, 3) && !Amizade.PoderDesigual(2, 3) && Amizade.PoderDesigual(0.2, 3));
			AfirmarAmi("so o cidadao entra; o Rei de Vegeta nao",
					  Amizade.MoldeRecrutavel("cidadao") && !Amizade.MoldeRecrutavel("rei_vegeta") && !Amizade.MoldeRecrutavel("alma"));
			AfirmarAmi("o segundo gesto do dia vale a metade",
					  Math.Abs(Amizade.Ganho(10, 0) - 10) < 0.01 && Math.Abs(Amizade.Ganho(10, 1) - 5) < 0.01
					  && Math.Abs(Amizade.Ganho(10, 2) - 2.5) < 0.01);
			Interacoes.Acao[] hab = Interacoes.De(Amizade.TipoDoHabitante);
			Interacoes.Acao[] amigo = Interacoes.De(Amizade.TipoDoAmigo);
			Interacoes.Acao[] noTreino = Interacoes.De(Amizade.TipoEmTreino);
			AfirmarAmi("o menu do habitante e o presente e o treino; o Recrutar so no laco cheio; no treino, a saida",
					  hab.Any(a => a.Verbo == Amizade.VerboPresente) && hab.Any(a => a.Verbo == Amizade.VerboTreinar)
					  && hab.All(a => a.Verbo != Amizade.VerboRecrutar)
					  && amigo.Any(a => a.Verbo == Amizade.VerboRecrutar)
					  && noTreino.Any(a => a.Verbo == Amizade.VerboParar));

			Amizade.SemRetornoDecrescenteDeTeste = true;
			try
			{
				AfirmarAmi("A12. (defeito injetado: sem o retorno decrescente) a mesma regua REPROVA",
						  Math.Abs(Amizade.Ganho(10, 3) - 10) < 0.01);
			}
			finally { Amizade.SemRetornoDecrescenteDeTeste = false; }
			AfirmarAmi("...e desligado, o quarto gesto do dia volta a valer um oitavo", Math.Abs(Amizade.Ganho(10, 3) - 1.25) < 0.01);

			Amizade.QualquerHabitanteDeTeste = true;
			try
			{
				AfirmarAmi("A13. (defeito injetado: qualquer molde entra) a mesma regua REPROVA", Amizade.MoldeRecrutavel("rei_vegeta"));
			}
			finally { Amizade.QualquerHabitanteDeTeste = false; }

			// ---------------------------------------------------------------- 2. o par
			GD.Print("[aliados] -- 2) a tecla E, o presente e o retorno no servidor --");
			Vec2 chao = ChaoDaAmizade(zona);
			ServerPlayer pl = ForjarJogadorDeAliado("Fulano", 1, chao, 5000);
			ServerPlayer algoz = ForjarJogadorDeAliado("Algoz", 2, chao + new Vec2(0, 8), 5000);
			criados.Add(pl);
			criados.Add(algoz);
			sig = pl.Assinatura;
			AfirmarAmi("o corpo forjado tem assinatura (conta e slot)", sig.Length > 0 && sig != algoz.Assinatura, sig);

			ServerPlayer? npc = NascerHabitante("cidadao", chao + new Vec2(ZoneCollision.TileSize, 0));
			AfirmarAmi("nasceu um cidadao ao lado", npc != null, npc?.Name ?? "");
			if (npc == null) return;
			criados.Add(npc);
			IgualarPoder(pl, npc);
			AfastarQuemEstiverPerto(pl, afastados, npc, algoz);
			pl.Mochila.Guardar(CatalogoDeItens.Maca, 5);

			(int corpo, string tipo, string nome) = HabitanteAoAlcance(pl);
			AfirmarAmi("perto do cidadao a tecla E abre o menu do laco, sem o Recrutar",
					  corpo == npc.Id && tipo == Amizade.TipoDoHabitante && nome == npc.Name);
			HabitanteSemMenuDeTeste = true;
			try
			{
				AfirmarAmi("A1. (defeito injetado: o apontador nao enxerga o habitante) a mesma regua REPROVA",
						  HabitanteAoAlcance(pl).Corpo == 0);
			}
			finally { HabitanteSemMenuDeTeste = false; }
			AfirmarAmi("...e desligado, o menu volta", HabitanteAoAlcance(pl).Corpo == npc.Id);

			// O Rei, colado, com o cidadao afastado: unico e de nome, nao entra.
			Vec2 ondeDoCidadao = npc.Pos;
			npc.Pos = pl.Pos + new Vec2(6000, 0);
			ServerPlayer? rei = NascerHabitante("rei_vegeta", pl.Pos + new Vec2(16, 0));
			if (rei != null) criados.Add(rei);
			AfastarQuemEstiverPerto(pl, afastados, rei ?? npc, algoz);
			AfirmarAmi("colado no Rei de Vegeta, o menu nao abre (habitante unico)",
					  rei != null && HabitanteAoAlcance(pl).Corpo == 0, rei == null ? "o Rei nao nasceu" : HabitanteAoAlcance(pl).Tipo);
			if (rei != null)
			{
				Amizade.QualquerHabitanteDeTeste = true;
				try
				{
					(int cR, string tR, _) = HabitanteAoAlcance(pl);
					AfirmarAmi("A13b. (defeito injetado: qualquer molde entra) o Rei ganharia o menu -- a mesma regua REPROVA",
							  cR == rei.Id && tR == Amizade.TipoDoHabitante);
				}
				finally { Amizade.QualquerHabitanteDeTeste = false; }
				RemoverNpc(rei);
				criados.Remove(rei);
			}
			npc.Pos = ondeDoCidadao;

			// A folga: o menu apontou este corpo, ele deu um passo alem dos dois tiles, o clique ainda vale.
			_divinoApontado[pl.Id] = (pl, npc.Id, Amizade.TipoDoHabitante);
			Vec2 colado = npc.Pos;
			npc.Pos = pl.Pos + new Vec2(Interacoes.Alcance + Amizade.FolgaDoMenuAberto * 0.5f, 0);
			bool naFolga = DarItem(pl, npc, s => s.Contains("Maçã", StringComparison.Ordinal), out _, out List<string> falasFolga);
			AfirmarAmi("um passo alem da tecla E, o clique ainda acha quem o menu mostrou",
					   naFolga && Disse(falasFolga, "aceita"), Ultimos(falasFolga));
			MenuAbertoSemFolgaDeTeste = true;
			try
			{
				bool semFolga = !DarItem(pl, npc, s => s.Contains("Maçã", StringComparison.Ordinal), out _, out List<string> semFalas);
				AfirmarAmi("A14. (defeito injetado: o menu aberto nao da folga) a mesma regua REPROVA",
						   semFolga && Disse(semFalas, "habitante"), Ultimos(semFalas));
			}
			finally { MenuAbertoSemFolgaDeTeste = false; }
			npc.Pos = pl.Pos + new Vec2(Interacoes.Alcance + Amizade.FolgaDoMenuAberto + ZoneCollision.TileSize, 0);
			bool alemDaFolga = !DarItem(pl, npc, s => s.Contains("Maçã", StringComparison.Ordinal), out _, out _);
			AfirmarAmi("alem da folga o clique recusa, mesmo com o menu apontando esse corpo", alemDaFolga);
			npc.Pos = colado;
			_amizades.Remove(npc.Id);
			pl.Mochila.Pilhas.Clear();
			pl.Mochila.Guardar(CatalogoDeItens.Maca, 5);

			bool deu = DarItem(pl, npc, s => s.Contains("Maçã", StringComparison.Ordinal), out double g1, out List<string> falas);
			AfirmarAmi("dar a maca tira uma da mochila e sobe o laco em 3",
					  deu && Math.Abs(g1 - 3) < 0.05 && pl.Mochila.Quantos(CatalogoDeItens.Maca) == 4 && Disse(falas, "Amizade"),
					  $"ganho {g1:0.##}; {Ultimos(falas)}");
			deu = DarItem(pl, npc, s => s.Contains("Maçã", StringComparison.Ordinal), out double g2, out _);
			AfirmarAmi("a segunda maca do mesmo dia vale a metade (1,5)", deu && Math.Abs(g2 - 1.5) < 0.05, $"{g2:0.##}");

			Amizade.SemRetornoDecrescenteDeTeste = true;
			try
			{
				deu = DarItem(pl, npc, s => s.Contains("Maçã", StringComparison.Ordinal), out double g3, out _);
				AfirmarAmi("A12b. (defeito injetado: sem o retorno decrescente) a terceira maca vale inteira -- a mesma regua REPROVA",
						  deu && g3 > 2.5, $"{g3:0.##}");
			}
			finally { Amizade.SemRetornoDecrescenteDeTeste = false; }

			List<string> cedo = Ouvir(() => Verbo(pl, Amizade.VerboRecrutar, ""));
			AfirmarAmi("sem o laco cheio o Recrutar recusa e o cidadao continua no mundo",
					  Disse(cedo, "não confia") && _players.ContainsKey(npc.Id) && (AliadosDe(pl)?.Count ?? 0) == 0, Ultimos(cedo));

			// ---------------------------------------------------------------- 3. o treino
			GD.Print("[aliados] -- 3) o treino, no molde do Bills --");
			IgualarPoder(pl, npc);
			pl.Combate.Letal = true;
			List<string> comeco = Ouvir(() => Verbo(pl, Amizade.VerboTreinar, ""));
			TreinoDeAmizade? treino = TreinoDeAmizadeDe(pl);
			AfirmarAmi("poder parecido: o treino comeca, o golpe letal desliga e o cerebro sabe que e treino",
					  treino != null && !pl.Combate.Letal && Disse(comeco, "treino"), Ultimos(comeco));
			if (treino != null && npc.Cerebro != null)
			{
				npc.Cerebro.LutaDeTreino = false;
				bool guiou = GuiarOTreinoDeAmizade(npc, treino, out ServerPlayer? presa, out _);
				AfirmarAmi("o ramo do treino da a presa ao parceiro e cala os especiais",
						  guiou && presa == pl && npc.Cerebro.LutaDeTreino);
				npc.Cerebro.LutaDeTreino = false;
				TreinoComEspeciaisDeTeste = true;
				try
				{
					GuiarOTreinoDeAmizade(npc, treino, out _, out _);
					AfirmarAmi("A5. (defeito injetado: o treino nao cala os especiais) a mesma regua REPROVA", !npc.Cerebro.LutaDeTreino);
				}
				finally { TreinoComEspeciaisDeTeste = false; }
			}

			AfirmarAmi("enquanto dura, a queda nao e derrota", TreinoDeAmizadeEntre(npc, pl) && TreinoDeAmizadeEntre(pl, npc));
			TreinoDeAmizadeEhDerrotaDeTeste = true;
			try
			{
				AfirmarAmi("A3. (defeito injetado: a queda no treino volta a ser derrota) a mesma regua REPROVA",
						  !TreinoDeAmizadeEntre(npc, pl));
			}
			finally { TreinoDeAmizadeEhDerrotaDeTeste = false; }

			double noTreinoAntes = LacoDe(npc, pl)?.Pontos ?? 0;
			AmizadeAoApanhar(npc, pl);
			AfirmarAmi("apanhar NO TREINO nao zera o laco", Math.Abs((LacoDe(npc, pl)?.Pontos ?? -1) - noTreinoAntes) < 0.01);

			npc.Ficha.HP = 40;
			TickDosAliados(0.05);
			AfirmarAmi("na metade da vida o treino acaba e rende amizade, e o letal de quem pediu volta",
					  TreinoDeAmizadeDe(pl) == null && pl.Combate.Letal
					  && (LacoDe(npc, pl)?.Pontos ?? 0) > noTreinoAntes + 1);
			npc.Ficha.HP = 100;
			pl.Ficha.HP = 100;

			// De novo, so pra o defeito da metade: com ele ligado, 40% de vida nao encerra.
			Ouvir(() => Verbo(pl, Amizade.VerboTreinar, ""));
			npc.Ficha.HP = 40;
			TreinoSemMetadeDeTeste = true;
			try
			{
				TickDosAliados(0.05);
				AfirmarAmi("A6. (defeito injetado: o juiz nao olha a vida) a mesma regua REPROVA", TreinoDeAmizadeDe(pl) != null);
			}
			finally { TreinoSemMetadeDeTeste = false; }
			if (TreinoDeAmizadeDe(pl) is { } aberto) EncerrarOTreinoDeAmizade(aberto, FimDoTreinoDeAmizade.Parou);
			npc.Ficha.HP = 100;

			// O esmagado recusa; o defeito aceita.
			double poderJusto = pl.Ficha.expressedBP;
			pl.Ficha.expressedBP = Math.Max(1, npc.Ficha.expressedBP) * 20;
			List<string> recusa = Ouvir(() => Verbo(pl, Amizade.VerboTreinar, ""));
			AfirmarAmi("poder desigual demais: o habitante recusa", TreinoDeAmizadeDe(pl) == null && Disse(recusa, "desigual"), Ultimos(recusa));
			TreinoSemMedoDeTeste = true;
			try
			{
				Ouvir(() => Verbo(pl, Amizade.VerboTreinar, ""));
				AfirmarAmi("A4. (defeito injetado: o habitante aceita qualquer poder) a mesma regua REPROVA", TreinoDeAmizadeDe(pl) != null);
			}
			finally { TreinoSemMedoDeTeste = false; }
			if (TreinoDeAmizadeDe(pl) is { } medo) EncerrarOTreinoDeAmizade(medo, FimDoTreinoDeAmizade.Parou);
			pl.Ficha.expressedBP = poderJusto;

			// ---------------------------------------------------------------- 3b. (o pedido 124b) o que o treino paga, e a distancia com folga
			GD.Print("[aliados] -- 3b) o treino que chega ao fim paga BP e o Inspirado; a distancia tem folga (o pedido 124b) --");
			{
				npc.Ficha.HP = 100;
				pl.Ficha.HP = 100;
				pl.Ficha.inspirado_ate = 0;

				// SP1: o fim que vale (o habitante na metade da vida) paga
				Ouvir(() => Verbo(pl, Amizade.VerboTreinar, ""));
				bool abriu = TreinoDeAmizadeDe(pl) != null;
				double bpAntes = pl.Ficha.BP;
				npc.Ficha.HP = 40;
				List<string> fimQueVale = Ouvir(() => TickDosAliados(0.05));
				double pago = pl.Ficha.BP - bpAntes;
				long inspiradoAte = pl.Ficha.inspirado_ate;
				pl.Ficha.missedtrain = 0;
				pl.Ficha.tmp_activ_gains = 0;
				pl.Ficha.aquecimento = pl.Ficha.aquecidoAte = 0;   // (2026-12-10, o pedido 364) a barra e o prazo do aquecido: nenhuma medida herda os de outra
				double antesDeUmPasse = pl.Ficha.BP;
				pl.Ficha.TrainGain(_rng, 6.0 / (1 + Math.Log(2)));
				double umPasse = pl.Ficha.BP - antesDeUmPasse;
				double passes = umPasse > 0 ? pago / umPasse : 0;
				AfirmarAmi("SP1. (o pedido 124b) o treino que chega ao FIM paga o BP de 3 min treinando (~900 passes do T) e deixa INSPIRADO por 10 min, com o aviso",
						   abriu && pago > 0 && passes is > 600 and < 1300 && inspiradoAte > NowMs() + 9 * 60_000
						   && inspiradoAte <= NowMs() + 10 * 60_000 + 5_000 && Disse(fimQueVale, "INSPIRADO"),
						   $"pago {pago:0.####} BP (~{passes:0} passes de {umPasse:0.######}), inspirado por mais {(inspiradoAte - NowMs()) / 1000} s; {Ultimos(fimQueVale)}");
				npc.Ficha.HP = 100;
				pl.Ficha.HP = 100;

				// SP1b: o treino PARADO no meio nao paga
				pl.Ficha.inspirado_ate = 0;
				Ouvir(() => Verbo(pl, Amizade.VerboTreinar, ""));
				bool abriuDeNovo = TreinoDeAmizadeDe(pl) != null;
				double bpAntesDoParou = pl.Ficha.BP;
				List<string> parou = Ouvir(() => Verbo(pl, Amizade.VerboParar, ""));
				AfirmarAmi("SP1b. ...e o treino PARADO no meio nao paga nada (nem BP, nem Inspirado) -- o contra-exemplo",
						   abriuDeNovo && TreinoDeAmizadeDe(pl) == null && pl.Ficha.BP == bpAntesDoParou && pl.Ficha.inspirado_ate == 0
						   && !Disse(parou, "INSPIRADO"), Ultimos(parou));

				// SP2: o passe do treino (a tecla T) com e sem a inspiracao
				bool treinavaAntes = pl.Ficha.train;
				try
				{
					double UmPasseDoT(long inspirado)
					{
						pl.Ficha.inspirado_ate = inspirado;
						pl.Ficha.train = true;
						pl.Ficha.stamina = pl.Ficha.maxstamina;
						pl.Ficha.missedtrain = 0;
						pl.Ficha.tmp_activ_gains = 0;
						pl.Ficha.aquecimento = pl.Ficha.aquecidoAte = 0;   // (2026-12-10, o pedido 364) a barra e o prazo do aquecido: nenhuma medida herda os de outra
						double a = pl.Ficha.BP;
						Treinar(pl);
						return pl.Ficha.BP - a;
					}
					double sem = UmPasseDoT(0), com = UmPasseDoT(NowMs() + 60_000), vencido = UmPasseDoT(NowMs() - 1);
					AfirmarAmi("SP2. INSPIRADO, o passe do treino (a tecla T) rende 1,5x; vencido, volta a 1x",
							   sem > 0 && Math.Abs(com / sem - 1.5) < 0.02 && Math.Abs(vencido / sem - 1) < 0.02,
							   $"sem {sem:0.######}, com {com:0.######}, vencido {vencido:0.######}");
				}
				finally
				{
					pl.Ficha.train = treinavaAntes;
					pl.Ficha.inspirado_ate = 0;
				}

				// SP3: a distancia com folga
				Ouvir(() => Verbo(pl, Amizade.VerboTreinar, ""));
				bool abriuLonge = TreinoDeAmizadeDe(pl) != null;
				Vec2 perto = pl.Pos;
				Vec2 noMeio = npc.Pos + new Vec2(20 * ZoneCollision.TileSize, 0);   // entre os 15 de antes e os 30 de agora
				Vec2 longe = npc.Pos + new Vec2((Amizade.TilesDoTreino + 3) * ZoneCollision.TileSize, 0);
				pl.Pos = noMeio;
				TickDosAliados(0.05);
				TickDosAliados(5);
				bool noMeioSegue = TreinoDeAmizadeDe(pl) != null;
				pl.Pos = longe;
				TickDosAliados(0.05);
				TickDosAliados(10);
				bool dezLongeSegue = TreinoDeAmizadeDe(pl) != null;
				pl.Pos = perto;
				TickDosAliados(0.05);
				pl.Pos = longe;
				TickDosAliados(0.05);
				TickDosAliados(10);
				bool aVoltaZerou = TreinoDeAmizadeDe(pl) != null;
				List<string> caiu = Ouvir(() => TickDosAliados(6));
				bool acabou = TreinoDeAmizadeDe(pl) == null;
				pl.Pos = perto;
				AfirmarAmi("SP3. a DISTANCIA tem folga: a 20 tiles o treino segue (eram 15); alem de 30 so cai depois de 15 s SEGUIDOS -- voltar perto zera a conta",
						   abriuLonge && noMeioSegue && dezLongeSegue && aVoltaZerou && acabou && Disse(caiu, "afastaram"),
						   $"no meio {noMeioSegue}, 10 s longe {dezLongeSegue}, a volta zerou {aVoltaZerou}, 16 s seguidos acabou {acabou}; {Ultimos(caiu)}");
				if (TreinoDeAmizadeDe(pl) is { } sobrou) EncerrarOTreinoDeAmizade(sobrou, FimDoTreinoDeAmizade.Parou);
				npc.Ficha.HP = 100;
				pl.Ficha.HP = 100;
			}

			// ---------------------------------------------------------------- 3c. (o pedido 315) o habitante mais forte segura o poder
			// (2026-12-08) O dono: "outra coisa faca com q alguns npcs ao pedir pra treinar via spar, caso eles sejam mais fortes eles podem
			// abaixar o poder ai vai abrir um menu de opcoes perguntando se ele iguala a voce ou se vc quer uma luta dificil (ele abaixa o
			// proprio poder pra ficar 2x seu poder atual) e comeca o spar". Um cidadao novo colado no Fulano (o de antes vai pra longe e volta
			// no fim), humano (o Primal sorteado nao seguraria: a 315n e quem o testa), com o BP fixo e o poder do Fulano posto a mao numa
			// razao escolhida (`Montar`); o pedido pelo verbo de producao (`Verbo`), e o juiz pelo relogio de producao (`TickDosAliados`).
			GD.Print("[aliados] -- 3c) o habitante mais forte pergunta e segura o proprio poder (o pedido 315) --");
			{
				Vec2 ondeDoNpc = npc.Pos;
				double poderDoFulano = pl.Ficha.expressedBP, bpDoFulano = pl.Ficha.BP;
				npc.Pos = pl.Pos + new Vec2(6000, 0);
				ServerPlayer? forte = NascerHabitante("cidadao", pl.Pos + new Vec2(ZoneCollision.TileSize, 0));
				try
				{
					AfirmarAmi("(montagem) (o pedido 315) nasceu um segundo cidadao colado no Fulano", forte != null, forte?.Name ?? "");
					if (forte == null) return;
					ServerPlayer h = forte;
					h.Race = "Human";

					// O PALCO DE CADA REGUA: nenhum treino aberto, o BP do habitante fixo, a barra dele em `barra`, e o poder EXPRESSO do Fulano
					// posto a mao em 1/`vezes` do dele (nada daqui refaz o do Fulano; o do habitante sai sempre da conta de producao).
					void Montar(double vezes, double barra)
					{
						if (TreinoDeAmizadeDe(pl) is { } velho) EncerrarOTreinoDeAmizade(velho, FimDoTreinoDeAmizade.Parou);
						h.Ficha.BP = 10_000;
						h.Ficha.KO = false;
						h.Ficha.HP = pl.Ficha.HP = 100;
						h.UltimoAgressor = 0;
						h.Ficha.powerMod = barra;
						RepercutirPoder(h);
						pl.Ficha.expressedBP = h.Ficha.expressedBP / vezes;
						_ultimaFala.Remove(h.Id);
						EscutaDeEscolhas = [];
						EscutaDeFalas = [];
					}
					List<string> Pedir(string resposta) => Ouvir(() => Verbo(pl, Amizade.VerboTreinar, resposta));
					static bool Perto(double um, double outro) => Math.Abs(um - outro) <= 1e-9 * Math.Max(Math.Abs(um), Math.Abs(outro));
					// a pergunta: UMA lista, so pro Fulano, com as duas opcoes nesta ordem -- e a fala dela na boca do habitante
					bool Perguntou() =>
						EscutaDeEscolhas is [var so] && so.Quem == pl.Id && so.Verbo == Amizade.VerboTreinar
						&& so.Itens.SequenceEqual(new[] { Amizade.RotuloIgualar, Amizade.RotuloLutaDificil })
						&& EscutaDeFalas != null && EscutaDeFalas.Exists(fala => fala.Quem == h.Id && Amizade.FalasDaPergunta.Contains(fala.Texto));
					string Barra() => $"barra {h.Ficha.powerMod:0.######}, poder {h.Ficha.expressedBP:0.###} (o Fulano {pl.Ficha.expressedBP:0.###})";

					// A montagem: nada corta o poder depois da barra neste corpo, e o poder e linear nela (a conta exata das reguas)
					Montar(1, PoderEmUso.Cheio);
					double inteiroDaMontagem = h.Ficha.expressedBP;
					h.Ficha.powerMod = 0.25;
					RepercutirPoder(h);
					AfirmarAmi("(montagem) (o pedido 315) o cidadao e humano, sem nada que corte o poder depois da barra, e o poder e linear nela",
							   SeguraOPoderNoTreino(h) && h.Ficha.fd_release >= 1 && h.Ficha.raboPresoMod >= 1 && h.Ficha.gosmaNoMapaMod >= 1
							   && !PoderEmUso.Escondido(h.Ficha) && inteiroDaMontagem > 1 && Perto(h.Ficha.expressedBP, 0.25 * inteiroDaMontagem),
							   $"{h.Name}; inteiro {inteiroDaMontagem:0.###}, a 25% {h.Ficha.expressedBP:0.###}");

					Montar(10, PoderEmUso.Cheio);
					List<string> ouviuA = Pedir("");
					AfirmarAmi("315a. (o pedido 315) O MAIS FORTE PERGUNTA ANTES -- sem resposta nada comeca, ele fala a pergunta e manda as duas opcoes",
							   TreinoDeAmizadeDe(pl) == null && Perguntou() && h.Ficha.powerMod == PoderEmUso.Cheio, $"{Barra()}; {Ultimos(ouviuA)}");

					Montar(10, PoderEmUso.Cheio);
					List<string> ouviuB = Pedir(Amizade.RotuloIgualar);
					AfirmarAmi("315b. (o pedido 315) IGUAL A MIM -- o treino comeca com o poder dele igual ao do Fulano, e o aviso diz",
							   TreinoDeAmizadeDe(pl) is { Alvo: > 0 } && Perto(h.Ficha.expressedBP, pl.Ficha.expressedBP) && Disse(ouviuB, "se iguala a você"),
							   $"{Barra()}; {Ultimos(ouviuB)}");

					Montar(10, PoderEmUso.Cheio);
					List<string> ouviuC = Pedir(Amizade.RotuloLutaDificil);
					AfirmarAmi("315c. (o pedido 315) LUTA DIFICIL -- o poder dele fica em 2x o do Fulano, e o aviso diz",
							   TreinoDeAmizadeDe(pl) is { Alvo: > 0 } && Perto(h.Ficha.expressedBP, 2 * pl.Ficha.expressedBP)
							   && Disse(ouviuC, "tem o dobro do seu"), $"{Barra()}; {Ultimos(ouviuC)}");

					// a 1,5x o dobro do Fulano passa do poder inteiro do habitante: a luta dificil e ele com tudo (a barra cheia)
					Montar(1.5, PoderEmUso.Cheio);
					double inteiroD = h.Ficha.expressedBP;
					List<string> ouviuD = Pedir(Amizade.RotuloLutaDificil);
					bool dificilNoTeto = TreinoDeAmizadeDe(pl) is { Alvo: > 0 } && h.Ficha.powerMod == PoderEmUso.Cheio
										 && Perto(h.Ficha.expressedBP, inteiroD) && Disse(ouviuD, "não chega ao dobro");
					string barraD = Barra();
					Montar(1.5, PoderEmUso.Cheio);
					Pedir(Amizade.RotuloIgualar);
					AfirmarAmi("315d. (o pedido 315) SEM PASSAR DO PODER INTEIRO -- a 1,5x a luta dificil e o poder inteiro (com o aviso), e o igual segura",
							   dificilNoTeto && TreinoDeAmizadeDe(pl) is { Alvo: > 0 } && h.Ficha.powerMod < PoderEmUso.Cheio
							   && Perto(h.Ficha.expressedBP, pl.Ficha.expressedBP), $"a dificil {barraD}; {Ultimos(ouviuD)} / o igual {Barra()}");

					Montar(1.5, PoderEmUso.Cheio);
					double inteiroE = h.Ficha.expressedBP;
					Pedir(Amizade.RotuloLutaDificil);
					h.Ficha.BP *= 2;
					RepercutirPoder(h);
					double subiuE = h.Ficha.expressedBP;
					TickDosAliados(0.05);
					AfirmarAmi("315e. (o pedido 315) O ALVO E UM NUMERO FIXO -- o BP dele dobra no meio do treino, e o juiz o devolve ao poder do comeco",
							   TreinoDeAmizadeDe(pl) is { Alvo: > 0 } && subiuE > 1.2 * inteiroE && Perto(h.Ficha.expressedBP, inteiroE),
							   $"o inteiro {inteiroE:0.###}, com o BP dobrado {subiuE:0.###}; depois do tique, {Barra()}");

					// a razao do desenho: o jogador com BP 2 e o habitante com 5000 (2500x) -- a barra dele desce a 0,0004
					Montar(2500, PoderEmUso.Cheio);
					Pedir(Amizade.RotuloIgualar);
					AfirmarAmi("315f. (o pedido 315) SEM O PISO DE 1% DA BARRA -- o habitante 2500x mais forte se iguala, com a barra abaixo de 0,01",
							   TreinoDeAmizadeDe(pl) is { Alvo: > 0 } && h.Ficha.powerMod < PoderEmUso.Piso
							   && Perto(h.Ficha.expressedBP, pl.Ficha.expressedBP), Barra());

					Montar(10, PoderEmUso.Cheio);
					Pedir(Amizade.RotuloIgualar);
					double seguradaG = h.Ficha.powerMod, alvoG = TreinoDeAmizadeDe(pl)?.Alvo ?? 0;
					h.Ficha.powerMod = PoderEmUso.Cheio;
					RepercutirPoder(h);
					double soltoG = h.Ficha.expressedBP;
					TickDosAliados(0.05);
					AfirmarAmi("315g. (o pedido 315) O JUIZ SEGURA A CADA TIQUE -- a barra posta em 100% a mao volta ao alvo no tique seguinte",
							   alvoG > 0 && seguradaG < 0.5 && soltoG > 5 * alvoG && h.Ficha.powerMod == seguradaG && Perto(h.Ficha.expressedBP, alvoG),
							   $"segurada {seguradaG:0.######}, solta {soltoG:0.###}, alvo {alvoG:0.###}; depois do tique, {Barra()}");

					Montar(10, PoderEmUso.Cheio);
					Pedir(Amizade.RotuloIgualar);
					double antesH = h.Ficha.expressedBP;
					pl.Ficha.expressedBP *= 2;
					TickDosAliados(0.05);
					AfirmarAmi("315h. (o pedido 315) O ALVO NAO SEGUE O FULANO -- o poder dele dobra, e o do habitante fica onde estava",
							   TreinoDeAmizadeDe(pl) is { Alvo: > 0 } && Perto(h.Ficha.expressedBP, antesH), $"antes {antesH:0.###}; {Barra()}");

					// cada fim, com a barra de antes em 60%: o habitante 10x mais forte se iguala (a barra dele desce a 6%) e o fim a devolve --
					// e refaz o poder dele com ela: o poder que o fim deixou e o que a conta de producao da agora (o sumido so tem a barra de volta)
					var fins = new List<string>();
					bool todos = true;
					void Fim(string nomeDoFim, string aviso, Action gesto, bool noMundo = true)
					{
						Montar(10, 0.6);
						Pedir(Amizade.RotuloIgualar);
						bool segurou = TreinoDeAmizadeDe(pl) is { Alvo: > 0 };
						List<string> ouviuFim = Ouvir(gesto);
						double poderNoFim = h.Ficha.expressedBP;
						if (noMundo) RepercutirPoder(h);
						bool voltou = segurou && TreinoDeAmizadeDe(pl) == null && Disse(ouviuFim, aviso) && h.Ficha.powerMod == 0.6
									  && Perto(poderNoFim, h.Ficha.expressedBP);
						todos &= voltou;
						fins.Add($"{nomeDoFim} {(voltou ? "ok" : "NAO")} (barra {h.Ficha.powerMod:0.###}, poder {poderNoFim:0.###}, refeito "
								 + $"{h.Ficha.expressedBP:0.###}; {Ultimos(ouviuFim)})");
					}
					Fim("tempo", "acabou. Amizade", () => TickDosAliados(Amizade.SegundosDoTreino + 1));
					Fim("o Fulano cede", "acabou. Amizade", () => { pl.Ficha.HP = 40; TickDosAliados(0.05); });
					Fim("o habitante cede", "acabou. Amizade", () => { h.Ficha.HP = 40; TickDosAliados(0.05); });
					Fim("parar", "você encerra o treino", () => Verbo(pl, Amizade.VerboParar, ""));
					Fim("intrometido", "alguém de fora", () => { h.UltimoAgressor = algoz.Id; TickDosAliados(0.05); });
					Fim("longe", "afastaram", () =>
					{
						Vec2 juntoDele = pl.Pos;
						pl.Pos = h.Pos + new Vec2((Amizade.TilesDoTreino + 3) * ZoneCollision.TileSize, 0);
						TickDosAliados(0.05);
						TickDosAliados(Amizade.SegundosLongeQueEncerram + 1);
						pl.Pos = juntoDele;
					});
					Fim("sumido", "não está mais aqui", () => { h.Ficha.dead = true; TickDosAliados(0.05); h.Ficha.dead = false; }, noMundo: false);
					AfirmarAmi("315i. (o pedido 315) A BARRA DE ANTES VOLTA EM TODO FIM, COM O PODER REFEITO -- tempo, cada um que cede, parar, "
							   + "intrometido, longe e sumido", todos && fins.Count == 7, string.Join(" / ", fins));

					Montar(1, PoderEmUso.Cheio);
					List<string> ouviuJ = Pedir("");
					AfirmarAmi("315j. (o pedido 315) PODER IGUAL TREINA DIRETO -- sem pergunta, sem lista, sem segurar nada",
							   TreinoDeAmizadeDe(pl) is { Alvo: <= 0 } && EscutaDeEscolhas is { Count: 0 } && h.Ficha.powerMod == PoderEmUso.Cheio
							   && !Disse(ouviuJ, "segura o próprio poder"), $"{Barra()}; {Ultimos(ouviuJ)}");

					Montar(1.0 / 20, PoderEmUso.Cheio);
					List<string> ouviuK = Pedir("");
					AfirmarAmi("315k. (o pedido 315) O FULANO 20x MAIS FORTE E RECUSADO COMO ANTES -- sem pergunta",
							   TreinoDeAmizadeDe(pl) == null && Disse(ouviuK, "desigual") && EscutaDeEscolhas is { Count: 0 }
							   && h.Ficha.powerMod == PoderEmUso.Cheio, Ultimos(ouviuK));

					Montar(10, PoderEmUso.Cheio);
					List<string> ouviuL = Pedir("Igual");
					AfirmarAmi("315l. (o pedido 315) SO AS DUAS OPCOES VALEM -- uma resposta estranha pergunta de novo, e nada comeca",
							   TreinoDeAmizadeDe(pl) == null && Perguntou() && h.Ficha.powerMod == PoderEmUso.Cheio, $"{Barra()}; {Ultimos(ouviuL)}");

					Montar(1, PoderEmUso.Cheio);
					List<string> ouviuM = Pedir(Amizade.RotuloLutaDificil);
					AfirmarAmi("315m. (o pedido 315) O CLIQUE CONFERE DE NOVO -- a resposta que chega com ele ja nao mais forte treina direto, sem segurar",
							   TreinoDeAmizadeDe(pl) is { Alvo: <= 0 } && h.Ficha.powerMod == PoderEmUso.Cheio && !Disse(ouviuM, "poder inteiro")
							   && !Disse(ouviuM, "segura o próprio poder"), $"{Barra()}; {Ultimos(ouviuM)}");

					// o kit Primal (a Unmatched Ferocity prende a barra em 100%): pela raca e pela linhagem que o `Passivas.KitDe` le
					h.Race = "Saiyan";
					h.Ficha.SaiyanLineage = "Primal Saiyan";
					Montar(10, PoderEmUso.Cheio);
					List<string> ouviuN = Pedir("");
					AfirmarAmi("315n. (o pedido 315) A FEROCIDADE PRIMAL NAO SEGURA -- o Primal 10x mais forte recusa como antes, sem pergunta",
							   TreinoDeAmizadeDe(pl) == null && Disse(ouviuN, "desigual") && EscutaDeEscolhas is { Count: 0 }
							   && h.Ficha.powerMod == PoderEmUso.Cheio, Ultimos(ouviuN));
				}
				finally
				{
					if (TreinoDeAmizadeDe(pl) is { } restoDoTreino) EncerrarOTreinoDeAmizade(restoDoTreino, FimDoTreinoDeAmizade.Parou);
					if (forte != null && _players.ContainsKey(forte.Id)) RemoverNpc(forte);
					npc.Pos = ondeDoNpc;
					pl.Ficha.expressedBP = poderDoFulano;
					pl.Ficha.BP = bpDoFulano;
					pl.Ficha.HP = 100;
					pl.Ficha.inspirado_ate = 0;
					EscutaDeEscolhas = null;
					EscutaDeFalas = null;
				}
			}

			// ---------------------------------------------------------------- 4. bater zera; encher; recrutar
			GD.Print("[aliados] -- 4) bater zera, recrutar, ordens --");
			_relogioDosAliados += Amizade.SegundosDeFolegoAoFim + 1;
			double antesDoSoco = LacoDe(npc, pl)?.Pontos ?? 0;
			AfirmarAmi("havia laco antes do soco", antesDoSoco > 0, $"{antesDoSoco:0.##}");
			AmizadeAoApanhar(npc, pl);
			AfirmarAmi("bater de verdade zera o laco", LacoDe(npc, pl) == null);

			DarItem(pl, npc, s => s.Contains("Maçã", StringComparison.Ordinal), out _, out _);
			double restaurou = LacoDe(npc, pl)?.Pontos ?? 0;
			ApanharNaoZeraDeTeste = true;
			try
			{
				AmizadeAoApanhar(npc, pl);
				AfirmarAmi("A7. (defeito injetado: bater nao zera) a mesma regua REPROVA",
						  LacoDe(npc, pl) != null && Math.Abs((LacoDe(npc, pl)?.Pontos ?? 0) - restaurou) < 0.01);
			}
			finally { ApanharNaoZeraDeTeste = false; }

			// Cinco Senzu, cada uma num "dia" novo: 20 de cada vez, o caminho de producao ate o cheio.
			pl.Mochila.Guardar(CatalogoDeItens.Senzu, 6);
			for (int i = 0; i < 6 && !Amizade.Cheio(LacoDe(npc, pl)); i++)
			{
				if (LacoDe(npc, pl) is { } laco) laco.Dia = DiaDoMundo - 1;
				DarItem(pl, npc, s => s.Contains("Senzu", StringComparison.Ordinal), out _, out _);
			}
			AfirmarAmi("com a Senzu, virando o dia, o laco chega a 100", Amizade.Cheio(LacoDe(npc, pl)),
					  $"{LacoDe(npc, pl)?.Pontos ?? 0:0.##}");

			(int corpoCheio, string tipoCheio, _) = HabitanteAoAlcance(pl);
			AfirmarAmi("laco cheio: o menu passa a ser o do amigo, com o Recrutar",
					  corpoCheio == npc.Id && tipoCheio == Amizade.TipoDoAmigo);

			int idDoCidadao = npc.Id;
			string nomeDoCidadao = npc.Name;
			List<string> veio = Ouvir(() => Verbo(pl, Amizade.VerboRecrutar, ""));
			Aliado? aliado = AliadosDe(pl)?.Find(a => a.Criatura.Nome == nomeDoCidadao);
			AfirmarAmi("Recrutar tira o habitante do mundo e poe o aliado na ficha, solto",
					  aliado != null && !_players.ContainsKey(idDoCidadao) && SoltoDoAliado(pl, aliado) != null
					  && Disse(veio, "aliado"), Ultimos(veio));
			criados.Remove(npc);

			if (aliado != null)
			{
				AfirmarAmi("nasce com a inteligencia de gente e a relacao da amizade",
						  aliado.Criatura.Inteligencia == Aliados.InteligenciaDoAliado && aliado.Criatura.Relacao >= Amizade.Cheia - 1
						  && aliado.Criatura.Nivel == 1);
				string id = aliado.Id.ToString();
				Ouvir(() => Verbo(pl, Aliados.VerboGuardar, id));
				AfirmarAmi("Guardar tira ele do mundo e ele continua na ficha",
						  SoltoDoAliado(pl, aliado) == null && AliadosDe(pl)!.Contains(aliado));
				Ouvir(() => Verbo(pl, Aliados.VerboSoltar, id));
				(ServerPlayer Corpo, CompanheiroSolto Estado)? solto = SoltoDoAliado(pl, aliado);
				AfirmarAmi("Soltar traz ele de volta, seguindo", solto != null && solto.Value.Estado.Ordem == OrdemDeCompanheiro.Seguir);
				Ouvir(() => Verbo(pl, Aliados.VerboSeguir, id));
				AfirmarAmi("Seguir/Ficar alterna: agora ele fica",
						  SoltoDoAliado(pl, aliado)?.Estado.Ordem == OrdemDeCompanheiro.Ficar);
				Ouvir(() => Verbo(pl, Aliados.VerboSeguir, id));

				aliado.Criatura.Bp = 1_234_567;
				string cru = 1234567.ToString("N0");
				string escrito = PoderEscrito(pl, 1_234_567);
				string noFio = PoderNoPacote(pl);
				AfirmarAmi("sem medidor o pacote leva o poder escrito, nao o numero", noFio == escrito && escrito != cru, $"[{noFio}]");
				PoderDoAliadoEmNumeroDeTeste = true;
				try
				{
					AfirmarAmi("A10. (defeito injetado: o pacote leva o poder em numero) a mesma regua REPROVA", PoderNoPacote(pl) == cru);
				}
				finally { PoderDoAliadoEmNumeroDeTeste = false; }

				// O teto de aliados, com reservas forjadas so na lista.
				List<Aliado> lista = AliadosOuNovos(pl);
				while (lista.Count < Aliados.Maximo)
					lista.Add(new Aliado { Id = 8000 + lista.Count, Criatura = new Companheiro { Nome = "Reserva" } });
				ServerPlayer? extra = NascerHabitante("cidadao", pl.Pos + new Vec2(16, 0));
				if (extra != null)
				{
					criados.Add(extra);
					IgualarPoder(pl, extra);
					LacoNovo(extra, pl)!.Pontos = Amizade.Cheia;
					Ouvir(() => Verbo(pl, Amizade.VerboRecrutar, ""));
					AfirmarAmi($"no teto de {Aliados.Maximo} o Recrutar recusa",
							  lista.Count == Aliados.Maximo && _players.ContainsKey(extra.Id));
					RemoverNpc(extra);
					criados.Remove(extra);
				}
				lista.RemoveAll(a => a.Criatura.Nome == "Reserva");

				// ---------------------------------------------------------------- 5. o luto e a morte
				GD.Print("[aliados] -- 5) luto como amigo jogador, morte definitiva --");
				(ServerPlayer Corpo, CompanheiroSolto Estado)? vivo = SoltoDoAliado(pl, aliado);
				AfirmarAmi("o aliado esta no mundo pra o luto", vivo != null);
				if (vivo is { } par)
				{
					void ZerarJanelas() { pl.RaivaComumAte = 0; pl.FuriaExtremaAte = 0; }
					ZerarJanelas();
					LutoDoAliado(par.Corpo, algoz, morreu: false);
					AfirmarAmi("nocaute do aliado, com o dono vendo, acende a raiva comum",
							  pl.RaivaComumAte > NowMs() && pl.FuriaExtremaAte == 0);
					ZerarJanelas();
					LutoDoAliado(par.Corpo, algoz, morreu: true);
					AfirmarAmi("a morte do aliado acende a furia", pl.FuriaExtremaAte > NowMs());
					ZerarJanelas();
					LutoDoAliado(par.Corpo, pl, morreu: false);
					AfirmarAmi("o proprio dono derrubando o aliado nao acende raiva", pl.RaivaComumAte == 0 && pl.FuriaExtremaAte == 0);
					ZerarJanelas();
					Vec2 junto = pl.Pos;
					pl.Pos = par.Corpo.Pos + new Vec2(RaioDeTestemunha * 4, 0);
					LutoDoAliado(par.Corpo, algoz, morreu: false);
					AfirmarAmi("dono longe nao acende raiva", pl.RaivaComumAte == 0);
					pl.Pos = junto;
					ZerarJanelas();
					LutoNaVizinhanca(par.Corpo, algoz, morreu: false);
					AfirmarAmi("o veto do luto continua pros outros: este caminho nao acende pelo NPC",
							  pl.RaivaComumAte == 0 && pl.FuriaExtremaAte == 0);
					ZerarJanelas();
					AliadoForaDoLutoDeTeste = true;
					try
					{
						LutoDoAliado(par.Corpo, algoz, morreu: false);
						AfirmarAmi("A9. (defeito injetado: o aliado fica fora do luto) a mesma regua REPROVA", pl.RaivaComumAte == 0);
					}
					finally { AliadoForaDoLutoDeTeste = false; }

					par.Corpo.Ficha.dead = true;
					TickDosCompanheiros(0.05);
					AfirmarAmi("morto, o aliado sai da ficha (a morte e definitiva)", AliadosDe(pl)?.Contains(aliado) != true);
				}

				// O defeito da morte: um segundo aliado, enchido pela conta, que VOLTA pra ficha.
				ServerPlayer? npc2 = NascerHabitante("cidadao", pl.Pos + new Vec2(ZoneCollision.TileSize, 0));
				if (npc2 != null)
				{
					criados.Add(npc2);
					IgualarPoder(pl, npc2);
					AfastarQuemEstiverPerto(pl, afastados, npc2, algoz);
					LacoNovo(npc2, pl)!.Pontos = Amizade.Cheia;
					string nome2 = npc2.Name;
					Ouvir(() => Verbo(pl, Amizade.VerboRecrutar, ""));
					criados.Remove(npc2);
					Aliado? segundo = AliadosDe(pl)?.Find(a => a.Criatura.Nome == nome2);
					(ServerPlayer Corpo, CompanheiroSolto Estado)? solto2 = segundo == null ? null : SoltoDoAliado(pl, segundo);
					AfirmarAmi("o segundo aliado saiu pro defeito da morte", solto2 != null);
					if (solto2 is { } p2 && segundo != null)
					{
						p2.Corpo.Ficha.dead = true;
						AliadoVoltaAoMorrerDeTeste = true;
						try
						{
							TickDosCompanheiros(0.05);
							AfirmarAmi("A8. (defeito injetado: o aliado morto volta pra casa) a mesma regua REPROVA",
									  AliadosDe(pl)?.Contains(segundo) == true);
						}
						finally { AliadoVoltaAoMorrerDeTeste = false; }
						AliadosDe(pl)?.Remove(segundo);
					}
				}
			}

			// ---------------------------------------------------------------- 6. a poda e a vaga
			GD.Print("[aliados] -- 6) o laco morre com o habitante, e com a vaga --");
			ServerPlayer? npc3 = NascerHabitante("cidadao", pl.Pos + new Vec2(ZoneCollision.TileSize, 0));
			if (npc3 != null)
			{
				criados.Add(npc3);
				AfastarQuemEstiverPerto(pl, afastados, npc3, algoz);
				pl.Mochila.Guardar(CatalogoDeItens.Maca, 1);
				DarItem(pl, npc3, s => s.Contains("Maçã", StringComparison.Ordinal), out _, out _);
				AfirmarAmi("o terceiro cidadao tem laco", LacoDe(npc3, pl) != null);
				int id3 = npc3.Id;
				RemoverNpc(npc3);
				criados.Remove(npc3);
				_relogioDosAliados += 2;
				TickDosAliados(0.05);
				AfirmarAmi("removido do mundo, a poda de 1 Hz esquece o laco",
						  !_amizades.ContainsKey(id3));

				ServerPlayer? npc4 = NascerHabitante("cidadao", pl.Pos + new Vec2(ZoneCollision.TileSize, 0));
				if (npc4 != null)
				{
					criados.Add(npc4);
					LacoNovo(npc4, pl)!.Pontos = 40;
					EsquecerAsAmizades(sig);
					AfirmarAmi("a vaga reciclada esquece os lacos da assinatura", LacoDe(npc4, pl) == null);
					LacoNovo(npc4, pl)!.Pontos = 40;
					AmizadeHerdaAVagaDeTeste = true;
					try
					{
						EsquecerAsAmizades(sig);
						AfirmarAmi("A11. (defeito injetado: a vaga herda os lacos) a mesma regua REPROVA",
								  Math.Abs((LacoDe(npc4, pl)?.Pontos ?? 0) - 40) < 0.01);
					}
					finally { AmizadeHerdaAVagaDeTeste = false; }
					EsquecerAAssinaturaNoMundo(sig);
					AfirmarAmi("pelo funil da vaga (PurgarAssinatura), o laco tambem sai", LacoDe(npc4, pl) == null);
				}
			}

			// Um cidadao sem amizade, so pro defeito do Recrutar.
			ServerPlayer? npc5 = NascerHabitante("cidadao", pl.Pos + new Vec2(16, 0));
			if (npc5 != null)
			{
				criados.Add(npc5);
				AfastarQuemEstiverPerto(pl, afastados, npc5, algoz);
				int antes = AliadosDe(pl)?.Count ?? 0;
				RecrutaSemAmizadeDeTeste = true;
				try
				{
					Ouvir(() => Verbo(pl, Amizade.VerboRecrutar, ""));
					AfirmarAmi("A2. (defeito injetado: o Recrutar nao confere o laco) a mesma regua REPROVA",
							  (AliadosDe(pl)?.Count ?? 0) == antes + 1);
				}
				finally { RecrutaSemAmizadeDeTeste = false; }
				if (!_players.ContainsKey(npc5.Id)) criados.Remove(npc5);
			}

			// ---------------------------------------------------------------- 7. (2026-12-08, pedido 320) o rival de treino
			GD.Print("[aliados] -- 7) o rival de treino: tornar, o poder que anda devagar, a luta, fora do mundo, o disco (o pedido 320) --");
			FamiliaDoRival(algoz, chao);

			// ---------------------------------------------------------------- 8. (2026-12-12, o pedido 366) o rival que segue e ajuda
			GD.Print("[aliados] -- 8) o rival que segue e ajuda: seguir, as zonas, a gravidade, a bordo, a ajuda, a aba (o pedido 366) --");
			FamiliaDoRivalQueSegue(chao);
			TreinarComPesosEVooDaCapsula(chao);
			ProvarProtecaoDosAliados(chao);

			AliadosState estado = EstadoDosAliados(pl);
			AfirmarAmi("a aba cabe no fio e a leitura de producao devolve o que foi escrito",
					  estado.Teto == Aliados.Maximo && estado.TetoDeSoltos == Companheiros.MaxSoltos);
			AfirmarAmi("a escuta da bancada viu ao menos um pacote da aba", EscutaDosAliados is { Count: > 0 });
		}
		catch (Exception e)
		{
			AfirmarAmi("a bancada rodou ate o fim", false, e.ToString());
		}
		finally
		{
			try
			{
				SoltarOsBotoesDosAliados();
				if (sig.Length > 0) EsquecerAsAmizades(sig);
				foreach (ServerPlayer corpo in criados.ToList())
				{
					if (_companheiros.ContainsKey(corpo.Id)) RecolherCompanheiro(corpo.Id, null);
					if (_players.ContainsKey(corpo.Id)) RemoverNpc(corpo);
				}
				foreach ((int id, CompanheiroSolto s) in _companheiros.ToList())
					if (_players.TryGetValue(s.Dono, out ServerPlayer? dono) && dono.Conta == "bancada_aliados")
						RecolherCompanheiro(id, null);
				foreach (ServerPlayer o in ZoneList(zona.Hash).ToList())
					if (o.ECadaver) RemoverNpc(o);
				foreach ((ServerPlayer corpo, Vec2 onde) in afastados)
					if (_players.ContainsKey(corpo.Id)) corpo.Pos = onde;
				foreach (int id in _treinosDeAmizade.Keys.ToList()) _treinosDeAmizade.Remove(id);
			}
			catch (Exception e)
			{
				GD.PrintErr("[aliados] limpeza: " + e);
			}
			SoltarOsBotoesDosAliados();
			GD.Print($"[aliados] ================ {_amiOk} OK, {_amiFalhou} FALHA(S) ================");
		}
	}

	// =====================================================================
	// 7. (2026-12-08, pedido 320) O RIVAL DE TREINO
	// =====================================================================
	/// <summary>
	/// (2026-12-08, pedido 320) A FAMILIA DO RIVAL. O dono: *"Faca q tenha como ao ter um npc na amizade maxima, transformar ele no seu rival
	/// ao qual ele acompanha seu poder (se vc ganha uma luta dele, ele comeca a treinar pra te superar, se ele ganha ele relaxa e ele perde um
	/// pouco de poder) (...) essa variacao de bp n deve ser instantanea podendo usar um vel*dt no lerp"*. Um dono so desta familia (o slot 0
	/// da conta da bancada: o Fulano ja tem aliados e lacos) e cidadaos novos colados nele. O "Tornar rival" sai pelo verbo de producao
	/// (`Verbo`); depois dele cada regua monta o rival A MAO (`Montar`: o registro e o corpo como o `TornarRival` os deixa), pra um defeito
	/// do "Tornar" nao derrubar as de baixo. O relogio e o `TicarOsRivais` de 1 s (a 320h liga o do `TickDosAliados`), as lutas passam pelo
	/// juiz de producao (`TickDosAliados`, com a volta de 1 Hz longe), e o disco e um `AccountStore` numa pasta temporaria.
	/// </summary>
	private void FamiliaDoRival(ServerPlayer algoz, Vec2 chao)
	{
		float t = ZoneCollision.TileSize;
		var meus = new List<ServerPlayer>();
		var longe = new List<(ServerPlayer Corpo, Vec2 Onde)>();
		string pasta = Path.Combine(Path.GetTempPath(), "jandirus_rival_" + Guid.NewGuid().ToString("N"));
		Vec2 garagem = chao + new Vec2(6000, 0);
		ServerPlayer dono = ForjarJogadorDeAliado("Rivaldo", 0, chao, 5000);
		string sigDoDono = dono.Assinatura;
		meus.Add(dono);

		static bool Perto(double um, double outro) => Math.Abs(um - outro) <= 1e-9 * Math.Max(1, Math.Max(Math.Abs(um), Math.Abs(outro)));
		static string Json(object? o) => System.Text.Json.JsonSerializer.Serialize(o, CopiaDeFicha);
		// (2026-12-08, pedido 320, a 320zb) a celula mais perto de `perto` que nao serve de chao e tem chao livre perto dela, ou nulo
		static Vec2? CelulaSemChaoPerto(ZoneCollision mapa, Vec2 perto)
		{
			int cx = (int)MathF.Floor(perto.X / ZoneCollision.TileSize), cy = (int)MathF.Floor(perto.Y / ZoneCollision.TileSize);
			for (int raio = 1; raio <= 120; raio++)
				for (int dx = -raio; dx <= raio; dx++)
					for (int dy = -raio; dy <= raio; dy++)
					{
						int x = cx + dx, y = cy + dy;
						if ((Math.Abs(dx) != raio && Math.Abs(dy) != raio) || x < 1 || y < 1 || x >= mapa.Width - 1 || y >= mapa.Height - 1) continue;
						if (mapa.ServeDeChao(x, y)) continue;
						Vec2 centro = mapa.CentroDaCelula(x, y), livre = mapa.PontoLivrePerto(centro);
						if (Math.Abs(livre.X - centro.X) > 0.5f || Math.Abs(livre.Y - centro.Y) > 0.5f) return centro;
					}
			return null;
		}
		bool Falou(ServerPlayer quem, string texto) => EscutaDeFalas is { } falas && falas.Exists(f => f.Quem == quem.Id && f.Texto == texto);

		// O PALCO DE CADA REGUA DEPOIS DO "TORNAR": o rival posto a mao -- o registro na ficha e o corpo no mapa, como o `TornarRival` os deixa
		// --, colado no dono, os dois de pe, nenhum treino aberto, o dono com BP 5000, e a volta de 1 Hz longe (so a regua que a quer a chama).
		// Os corpos de rival de antes saem do mapa: os desta familia vao pra garagem, os que o relogio fez nascer saem do mundo.
		RivalDeTreino Montar(ServerPlayer corpo, double razao, double bp)
		{
			if (TreinoDeAmizadeDe(dono) is { } velho) EncerrarOTreinoDeAmizade(velho, FimDoTreinoDeAmizade.Parou);
			foreach ((int id, CorpoDeRival c) in _corposDosRivais.ToList())
			{
				if (c.Dono != sigDoDono) continue;
				_corposDosRivais.Remove(id);
				if (meus.Contains(c.Corpo)) c.Corpo.Pos = garagem;
				else if (_players.ContainsKey(id)) RemoverNpc(c.Corpo);
			}
			corpo.Pos = dono.Pos + new Vec2(t, 0);
			_amizades.Remove(corpo.Id);
			var r = new RivalDeTreino
			{
				Nome = corpo.Name, Raca = corpo.Race, Genero = corpo.Genero, Visual = corpo.Visual.Copiar(),
				ZonaTipo = corpo.Zone.Kind, Zona = corpo.Zone.Name, ZonaSeed = corpo.Zone.Seed, CasaX = corpo.Pos.X, CasaY = corpo.Pos.Y,
				Razao = razao, BpAtual = bp, Desde = NowMs(),
			};
			FichaDeVerdade(dono).Rival = r;
			_corposDosRivais[corpo.Id] = new CorpoDeRival { Dono = sigDoDono, Registro = r, Corpo = corpo };
			dono.Ficha.BP = 5000;
			dono.Ficha.HP = corpo.Ficha.HP = 100;
			dono.Ficha.KO = corpo.Ficha.KO = false;
			corpo.UltimoAgressor = 0;
			_proximaVoltaDosAliados = _relogioDosAliados + 1e9;
			_ultimaFala.Remove(corpo.Id);
			EscutaDeFalas = [];
			EscutaDeEscolhas = [];
			return r;
		}

		try
		{
			ServerPlayer? a0 = NascerHabitante("cidadao", chao + new Vec2(t, 0));
			ServerPlayer? b0 = NascerHabitante("cidadao", chao + new Vec2(t, 0));
			if (a0 != null) meus.Add(a0);
			if (b0 != null) meus.Add(b0);
			if (a0 == null || b0 == null)
			{
				AfirmarAmi("(montagem) (o pedido 320) nasceram dois cidadaos pro dono do rival", false);
				return;
			}
			ServerPlayer a = a0, b = b0;
			b.Pos = garagem;
			AfastarQuemEstiverPerto(dono, longe, [.. meus]);
			// humano e sem o kit Primal, como o da 3c: ele SEGURARIA o poder num treino de amizade (a 320l mede que o rival nao segura)
			a.Race = a.Ficha.Race = "Human";
			a.Ficha.SaiyanLineage = "";
			a.Ficha.Class = "Normal";
			AfirmarAmi("(montagem) (o pedido 320) nasceram dois cidadaos pro dono do rival, o primeiro humano que seguraria o poder num treino",
					   SeguraOPoderNoTreino(a), $"{a.Name} / {b.Name}");

			// ---------------------------------------------------------------- 320a. o menu, pela tabela de producao
			string[] Verbos(string tipo) => [.. Interacoes.De(tipo).Select(x => x.Verbo)];
			string[] doAmigo = Verbos(Amizade.TipoDoAmigo), doRival = Verbos(Rivalidade.TipoDoRival);
			AfirmarAmi("320a. (o pedido 320) O MENU -- o do amigo (laco cheio) ganha o Tornar rival depois do Recrutar, o do rival e a luta e o desfazer, "
					   + "o do habitante comum nao muda, e os verbos cabem no fio",
					   doAmigo.Length >= 2 && doAmigo[^2] == Amizade.VerboRecrutar && doAmigo[^1] == Rivalidade.VerboTornar
					   && doRival.SequenceEqual([Rivalidade.VerboTreinar, Rivalidade.VerboDesfazer])
					   && !Verbos(Amizade.TipoDoHabitante).Contains(Rivalidade.VerboTornar)
					   && new[] { Rivalidade.VerboTornar, Rivalidade.VerboTreinar, Rivalidade.VerboDesfazer }.All(v => v.Length <= 24),
					   $"amigo ({string.Join(", ", doAmigo)}); rival ({string.Join(", ", doRival)})");

			// ---------------------------------------------------------------- 320b..320e. o "Tornar rival", pelo verbo
			LacoNovo(a, dono)!.Pontos = Amizade.Cheia - 1;
			List<string> cedo = Ouvir(() => Verbo(dono, Rivalidade.VerboTornar, ""));
			bool recusou = FichaDeVerdade(dono).Rival == null && !_corposDosRivais.ContainsKey(a.Id) && Disse(cedo, "não confia");
			FichaDeVerdade(dono).Rival = null;
			_corposDosRivais.Remove(a.Id);
			AfirmarAmi("320b. (o pedido 320) SEM A AMIZADE CHEIA NAO HA RIVAL -- a 99 o Tornar rival recusa, e ele continua um habitante comum",
					   recusou, Ultimos(cedo));

			LacoNovo(a, dono)!.Pontos = Amizade.Cheia;
			a.Ficha.BP = 3210;
			_ultimaFala.Remove(a.Id);
			EscutaDeFalas = [];
			Vec2 casaDeA = a.Pos;
			List<string> virou = Ouvir(() => Verbo(dono, Rivalidade.VerboTornar, ""));
			RivalDeTreino? rc = FichaDeVerdade(dono).Rival;
			AfirmarAmi("320c. (o pedido 320) O REGISTRO NA FICHA -- o Tornar rival grava quem ele e (nome, raca, genero, cara), a casa, a razao 1,00 "
					   + "e o poder dele de agora, sem vitorias nem derrotas",
					   rc != null && rc.Nome == a.Name && rc.Raca == a.Race && rc.Genero == a.Genero && Json(rc.Visual) == Json(a.Visual)
					   && rc.Zona == a.Zone.Name && rc.ZonaTipo == a.Zone.Kind && rc.ZonaSeed == a.Zone.Seed && rc.CasaX == casaDeA.X
					   && rc.CasaY == casaDeA.Y && rc.Razao == 1.0 && rc.BpAtual == 3210 && rc.Vitorias == 0 && rc.Derrotas == 0,
					   rc == null ? "sem registro" : $"{rc.Nome} {rc.Raca} {rc.Genero}, razao {rc.Razao}, BP {rc.BpAtual}, casa ({rc.CasaX}, {rc.CasaY})");
			(int corpoD, string tipoD, _) = HabitanteAoAlcance(dono);
			AfirmarAmi("320d. (o pedido 320) O MESMO CORPO VIRA O RIVAL -- ele fica no mundo, a amizade dele sai, e o menu E dele passa a ser o do rival",
					   _players.ContainsKey(a.Id) && LacoDe(a, dono) == null && corpoD == a.Id && tipoD == Rivalidade.TipoDoRival,
					   $"menu {corpoD} \"{tipoD}\", laco {LacoDe(a, dono)?.Pontos}");
			AfirmarAmi("320e. (o pedido 320) ELE FALA E O DONO SABE -- a fala do comeco na boca dele, e o aviso com o caminho da luta",
					   Falou(a, Rivalidade.FalaDoComeco) && Disse(virou, "agora é seu rival") && Disse(virou, Rivalidade.RotuloTreinar), Ultimos(virou));

			// ---------------------------------------------------------------- 320f. pros outros ele nao e habitante de amizade
			// o algoz tem um rival dele (um registro sem corpo no mundo): o corpo colado nele continua sendo o rival do dono, e nao o dele
			Vec2 antesDoAlgoz = algoz.Pos;
			algoz.Pos = a.Pos + new Vec2(t, 0);
			AfastarQuemEstiverPerto(algoz, longe, a, dono);
			FichaDeVerdade(algoz).Rival = new RivalDeTreino { Nome = "Rival do Algoz" };
			(int corpoF, string tipoF, _) = HabitanteAoAlcance(algoz);
			FichaDeVerdade(algoz).Rival = null;
			algoz.Pos = antesDoAlgoz;
			AfirmarAmi("320f. (o pedido 320) O RIVAL DE UM NAO E HABITANTE DE AMIZADE PRA NINGUEM -- outro jogador colado nele, com um rival dele, nao "
					   + "ve menu nenhum (nem presente, nem recrutar, nem o rival)", corpoF == 0, $"menu {corpoF} \"{tipoF}\"");

			// ---------------------------------------------------------------- 320g. um rival por vez, e so de quem esta livre
			RivalDeTreino rg = Montar(a, 1.0, a.Ficha.BP);
			a.Pos = garagem;
			b.Pos = dono.Pos + new Vec2(t, 0);
			LacoNovo(b, dono)!.Pontos = Amizade.Cheia;
			List<string> segundo = Ouvir(() => Verbo(dono, Rivalidade.VerboTornar, ""));
			bool soUm = ReferenceEquals(FichaDeVerdade(dono).Rival, rg) && !_corposDosRivais.ContainsKey(b.Id) && Disse(segundo, "já tem um rival: " + a.Name);
			FichaDeVerdade(dono).Rival = null;
			_corposDosRivais.Remove(a.Id);
			_corposDosRivais.Remove(b.Id);
			LacoNovo(b, dono)!.Pontos = Amizade.Cheia;
			IgualarPoder(dono, b);
			Ouvir(() => Verbo(dono, Amizade.VerboTreinar, ""));
			bool treinando = TreinoDeAmizadeDe(dono) is { } tg && ReferenceEquals(tg.Npc, b);
			List<string> ocupado = Ouvir(() => Verbo(dono, Rivalidade.VerboTornar, ""));
			bool livre = treinando && FichaDeVerdade(dono).Rival == null && !_corposDosRivais.ContainsKey(b.Id) && Disse(ocupado, "ocupado");
			if (TreinoDeAmizadeDe(dono) is { } doG) EncerrarOTreinoDeAmizade(doG, FimDoTreinoDeAmizade.Parou);
			FichaDeVerdade(dono).Rival = null;
			_corposDosRivais.Remove(b.Id);
			// ...e com um rival, o treino que chega ao fim com OUTRO amigo continua de amizade (a razao do rival nao mexe)
			RivalDeTreino rgAmigo = Montar(a, 1.0, a.Ficha.BP);
			a.Pos = garagem;
			b.Pos = dono.Pos + new Vec2(t, 0);
			IgualarPoder(dono, b);
			Ouvir(() => Verbo(dono, Amizade.VerboTreinar, ""));
			bool comOAmigo = TreinoDeAmizadeDe(dono) is { } tgAmigo && ReferenceEquals(tgAmigo.Npc, b);
			b.Ficha.HP = 40;
			List<string> deAmigo = Ouvir(() => TickDosAliados(0.05));
			b.Ficha.HP = 100;
			bool deAmizade = comOAmigo && Disse(deAmigo, "acabou. Amizade") && rgAmigo.Razao == 1.0 && rgAmigo.Vitorias == 0;
			FichaDeVerdade(dono).Rival = null;
			_corposDosRivais.Remove(a.Id);
			b.Pos = garagem;
			AfirmarAmi("320g. (o pedido 320) UM RIVAL POR VEZ, E SO DE QUEM ESTA LIVRE -- com um rival, o Tornar rival de outro amigo recusa dizendo o "
					   + "nome do primeiro; sem rival, o amigo no meio de um treino tambem recusa; e o treino com outro amigo continua de amizade",
					   soUm && livre && deAmizade, $"{Ultimos(segundo)} / treinando {treinando}; {Ultimos(ocupado)} / {Ultimos(deAmigo)}");

			// ---------------------------------------------------------------- 320h..320k. o poder do rival anda devagar
			RivalDeTreino rh = Montar(a, 1.2, 1000);
			_proximaVoltaDosAliados = _relogioDosAliados;
			TickDosAliados(0);
			AfirmarAmi("320h. (o pedido 320) O RELOGIO DE 1 Hz ANDA O RIVAL -- uma volta do TickDosAliados e um passo de 1 s, 1/120 do que falta",
					   Perto(rh.BpAtual, 1000 + 5000.0 / 120), $"{rh.BpAtual:0.####}");

			RivalDeTreino ri = Montar(a, 1.2, 1000);
			TicarOsRivais(1);
			double passo1 = ri.BpAtual;
			bool corpoNoPasso = a.Ficha.BP == ri.BpAtual;
			TicarOsRivais(1);
			double passo2 = ri.BpAtual;
			bool semPassar = true;
			for (int i = 0; i < 2000; i++)
			{
				TicarOsRivais(1);
				semPassar &= ri.BpAtual <= 6000;
			}
			AfirmarAmi("320i. (o pedido 320) O PODER ANDA DEVAGAR PRO ALVO, vel*dt -- razao 1,2 e o dono com BP 5000, cada segundo anda 1/120 do que "
					   + "falta, o corpo recebe o BP do registro, e chega aos 6000 sem passar (nem com um dt enorme)",
					   Perto(passo1, 1000 + 5000.0 / 120) && Perto(passo2, passo1 + (6000 - passo1) / 120) && corpoNoPasso && semPassar
					   && Math.Abs(ri.BpAtual - 6000) < 0.01 && a.Ficha.BP == ri.BpAtual && Rivalidade.Passo(1000, 6000, 1000) == 6000,
					   $"1 s {passo1:0.####}, 2 s {passo2:0.####}, 2002 s {ri.BpAtual:0.####}; o corpo {a.Ficha.BP:0.####}");

			RivalDeTreino rj = Montar(a, 1.0, 5000);
			dono.Ficha.BP = 8000;
			double expressoDoDono = dono.Ficha.expressedBP;
			dono.Ficha.expressedBP = 123;
			TicarOsRivais(1);
			dono.Ficha.expressedBP = expressoDoDono;
			AfirmarAmi("320j. (o pedido 320) O ALVO SEGUE O BP BASE DO DONO -- o dono sobe a 8000 e o rival anda pra 8000 (e nao pro poder expresso)",
					   Perto(rj.BpAtual, 5000 + 3000.0 / 120), $"{rj.BpAtual:0.####}");

			RivalDeTreino rk = Montar(a, 1.0, 1000);
			dono.NomeDeFusao = "Rivaldoto";
			TicarOsRivais(1);
			TicarOsRivais(1);
			double fundido = rk.BpAtual;
			dono.NomeDeFusao = "";
			TicarOsRivais(1);
			AfirmarAmi("320k. (o pedido 320) FUNDIDO, O PODER ESPERA -- com o dono em fusao o registro nao anda (o BP da ficha nao e o dele), e desfeita a "
					   + "fusao volta a andar", fundido == 1000 && Perto(rk.BpAtual, 1000 + 4000.0 / 120), $"fundido {fundido:0.####}, depois {rk.BpAtual:0.####}");

			// ---------------------------------------------------------------- 320l..320p. a luta de rival
			Montar(a, 1.0, a.Ficha.BP);
			a.Ficha.expressedBP = 2 * Math.Max(1, dono.Ficha.expressedBP);
			List<string> ouviuL = Ouvir(() => Verbo(dono, Rivalidade.VerboTreinar, ""));
			AfirmarAmi("320l. (o pedido 320) A LUTA DE RIVAL NAO PERGUNTA -- o rival 2x mais forte luta com o proprio poder, sem a pergunta do pedido 315 "
					   + "e sem segurar nada",
					   TreinoDeAmizadeDe(dono) is { Alvo: <= 0 } tl && ReferenceEquals(tl.Npc, a) && EscutaDeEscolhas is { Count: 0 } && Disse(ouviuL, "começou"),
					   Ultimos(ouviuL));

			RivalDeTreino rm = Montar(a, 1.0, a.Ficha.BP);
			IgualarPoder(dono, a);
			Ouvir(() => Verbo(dono, Rivalidade.VerboTreinar, ""));
			bool abriuM = TreinoDeAmizadeDe(dono) != null;
			a.Ficha.HP = 40;
			_ultimaFala.Remove(a.Id);
			EscutaDeFalas = [];
			List<string> ouviuM = Ouvir(() => TickDosAliados(0.05));
			AfirmarAmi("320m. (o pedido 320) O DONO VENCEU, ELE TREINA PRA TE SUPERAR -- a razao sobe de 1,00 pra 1,10, conta a vitoria do dono, ele jura "
					   + "e o aviso diz, sem mexer na amizade",
					   abriuM && TreinoDeAmizadeDe(dono) == null && Perto(rm.Razao, 1.10) && rm.Vitorias == 1 && rm.Derrotas == 0
					   && Falou(a, Rivalidade.FalaDaDerrota) && Disse(ouviuM, "jurou treinar") && !Disse(ouviuM, "Amizade") && LacoDe(a, dono) == null,
					   $"razao {rm.Razao:0.00}, {rm.Vitorias}V {rm.Derrotas}D; {Ultimos(ouviuM)}");

			RivalDeTreino rn = Montar(a, 1.10, a.Ficha.BP);
			rn.Vitorias = 1;
			IgualarPoder(dono, a);
			Ouvir(() => Verbo(dono, Rivalidade.VerboTreinar, ""));
			bool abriuN = TreinoDeAmizadeDe(dono) != null;
			dono.Ficha.HP = 40;
			_ultimaFala.Remove(a.Id);
			EscutaDeFalas = [];
			List<string> ouviuN = Ouvir(() => TickDosAliados(0.05));
			dono.Ficha.HP = 100;
			AfirmarAmi("320n. (o pedido 320) O RIVAL VENCEU, ELE RELAXA -- a razao desce de 1,10 pra 1,05, conta a derrota do dono, ele desdenha e o "
					   + "aviso diz",
					   abriuN && TreinoDeAmizadeDe(dono) == null && Perto(rn.Razao, 1.05) && rn.Vitorias == 1 && rn.Derrotas == 1
					   && Falou(a, Rivalidade.FalaDaVitoria) && Disse(ouviuN, "relaxou") && LacoDe(a, dono) == null,
					   $"razao {rn.Razao:0.00}, {rn.Vitorias}V {rn.Derrotas}D; {Ultimos(ouviuN)}");

			RivalDeTreino ro = Montar(a, 1.10, a.Ficha.BP);
			IgualarPoder(dono, a);
			Ouvir(() => Verbo(dono, Rivalidade.VerboTreinar, ""));
			bool abriuO = TreinoDeAmizadeDe(dono) != null;
			List<string> ouviuO = Ouvir(() => TickDosAliados(Amizade.SegundosDoTreino + 1));
			AfirmarAmi("320o. (o pedido 320) O TEMPO ACABOU, EMPATE -- a razao fica, ninguem conta nada, e o aviso diz",
					   abriuO && TreinoDeAmizadeDe(dono) == null && ro.Razao == 1.10 && ro.Vitorias == 0 && ro.Derrotas == 0 && Disse(ouviuO, "empatou")
					   && LacoDe(a, dono) == null,
					   $"razao {ro.Razao:0.00}, {ro.Vitorias}V {ro.Derrotas}D; {Ultimos(ouviuO)}");

			AfirmarAmi("320p. (o pedido 320) A RAZAO TEM CHAO E TETO -- 0,60 e 1,50, vencer no teto nao passa e perder no chao nao desce",
					   Perto(Rivalidade.RazaoDepoisDaLuta(1.45, true), 1.5) && Perto(Rivalidade.RazaoDepoisDaLuta(1.5, true), 1.5)
					   && Perto(Rivalidade.RazaoDepoisDaLuta(0.62, false), 0.6) && Perto(Rivalidade.RazaoDepoisDaLuta(0.6, false), 0.6),
					   $"1,45 vence {Rivalidade.RazaoDepoisDaLuta(1.45, true):0.###}; 0,62 perde {Rivalidade.RazaoDepoisDaLuta(0.62, false):0.###}");

			// ---------------------------------------------------------------- 320q..320s. o clique do menu do rival, e o desfazer
			Montar(a, 1.0, a.Ficha.BP);
			IgualarPoder(dono, a);
			// a luta pedida com o rival em `onde` (do dono) e o menu E apontando (`_divinoApontado`, o que o `ApontarODivinoPerto` grava) `quem`,
			// `corpo` e `tipo` -- comecou?
			bool Treinou(Vec2 onde, ServerPlayer quem, int corpo, string tipo)
			{
				if (TreinoDeAmizadeDe(dono) is { } velho) EncerrarOTreinoDeAmizade(velho, FimDoTreinoDeAmizade.Parou);
				a.Ficha.HP = dono.Ficha.HP = 100;
				a.Pos = dono.Pos + onde;
				_divinoApontado[dono.Id] = (quem, corpo, tipo);
				Ouvir(() => Verbo(dono, Rivalidade.VerboTreinar, ""));
				return TreinoDeAmizadeDe(dono) is { } tq && ReferenceEquals(tq.Npc, a);
			}
			Vec2 naFolga = new(Interacoes.Alcance + Amizade.FolgaDoMenuAberto * 0.5f, 0);
			Vec2 alemDaFolga = new(Interacoes.Alcance + Amizade.FolgaDoMenuAberto + t, 0);
			bool q1 = Treinou(naFolga, dono, a.Id, Rivalidade.TipoDoRival);
			bool q2 = !Treinou(alemDaFolga, dono, a.Id, Rivalidade.TipoDoRival);
			bool q3 = !Treinou(naFolga, dono, a.Id, Amizade.TipoDoAmigo);
			bool q4 = !Treinou(naFolga, algoz, a.Id, Rivalidade.TipoDoRival);
			bool q5 = !Treinou(naFolga, dono, b.Id, Rivalidade.TipoDoRival);
			AfirmarAmi("320q. (o pedido 320) A FOLGA DO CLIQUE -- um passo alem da tecla E a luta de rival ainda comeca, com o menu do rival apontando "
					   + "esse corpo; alem da folga, ou com o menu de outra coisa (outro tipo, outro dono, outro corpo), recusa",
					   q1 && q2 && q3 && q4 && q5, $"na folga {q1}, alem recusa {q2}, outro tipo {q3}, outro dono {q4}, outro corpo {q5}");

			if (TreinoDeAmizadeDe(dono) is { } doQ) EncerrarOTreinoDeAmizade(doQ, FimDoTreinoDeAmizade.Parou);
			a.Pos = dono.Pos + new Vec2(t, 0);
			a.Ficha.KO = true;
			(int corpoR, string tipoR, _) = HabitanteAoAlcance(dono);
			bool cliqueCaido = !Treinou(naFolga, dono, a.Id, Rivalidade.TipoDoRival);
			a.Ficha.KO = false;
			_divinoApontado.Remove(dono.Id);
			AfirmarAmi("320r. (o pedido 320) CAIDO NAO TEM MENU -- o rival nocauteado ao lado nao abre o menu, e o clique que o menu aberto mandava recusa",
					   corpoR != a.Id && cliqueCaido, $"menu {corpoR} \"{tipoR}\", o clique recusou {cliqueCaido}");

			Montar(a, 1.0, a.Ficha.BP);
			List<string> desfez = Ouvir(() => Verbo(dono, Rivalidade.VerboDesfazer, ""));
			TicarOsRivais(1);
			(int corpoS, string tipoS, _) = HabitanteAoAlcance(dono);
			AfirmarAmi("320s. (o pedido 320) DESFAZER -- o registro sai da ficha, e ele fica no mundo como um habitante comum, com a amizade do zero",
					   FichaDeVerdade(dono).Rival == null && _players.ContainsKey(a.Id) && !_corposDosRivais.ContainsKey(a.Id) && corpoS == a.Id
					   && tipoS == Amizade.TipoDoHabitante && LacoDe(a, dono) == null && Disse(desfez, "desfaz a rivalidade"),
					   $"menu {corpoS} \"{tipoS}\"; {Ultimos(desfez)}");
			a.Pos = garagem;

			// ---------------------------------------------------------------- 320t..320x. fora do mundo, de volta, no disco e no login
			RivalDeTreino rt = Montar(b, 1.0, 1000);
			Vec2 casaDeB = b.Pos;
			// o que o molde sorteia neste lugar: o registro ganha outro nome, outra raca, outro genero e outra cara, e o corpo de volta so os
			// tem se o `NascerORival` os puser
			ServerPlayer? sonda = NascerNpc(Amizade.MoldesRecrutaveis[0], b.Zone, garagem, (ulong)rt.Desde);
			AfirmarAmi("(montagem) (o pedido 320) a sonda do molde nasceu, e o registro ficou diferente dela", sonda != null, sonda?.Name ?? "");
			if (sonda == null) return;
			rt.Nome = "Rivalzinho";
			rt.Raca = sonda.Race == "Saiyan" ? "Human" : "Saiyan";
			rt.Genero = sonda.Genero == "Female" ? "Male" : "Female";
			rt.Visual = sonda.Visual.Copiar();
			rt.Visual.CorCabelo = new Jandirus.Core.Appearance.Rgb(1, 2, 3);
			RemoverNpc(sonda);

			_players.Remove(dono.Id);
			ZoneList(dono.Zone.Hash).Remove(dono);
			TicarOsRivais(1);
			TicarOsRivais(1);
			AfirmarAmi("320t. (o pedido 320) FORA DO MUNDO -- o dono sai do jogo, o corpo do rival sai do mundo, e o poder dele para",
					   !_players.ContainsKey(b.Id) && !_corposDosRivais.ContainsKey(b.Id) && rt.BpAtual == 1000,
					   $"no mundo {_players.ContainsKey(b.Id)}, no mapa {_corposDosRivais.ContainsKey(b.Id)}, poder {rt.BpAtual:0.####}");

			_players[dono.Id] = dono;
			ZoneList(dono.Zone.Hash).Add(dono);
			TicarOsRivais(1);
			ServerPlayer? volta = CorpoDoRival(dono);
			AfirmarAmi("320u. (o pedido 320) DE VOLTA, ELE NASCE NA CASA DELE -- outro corpo, no ponto de quando virou rival, com o nome, a raca, o genero "
					   + "e a cara do registro",
					   volta != null && volta.Id != b.Id && volta.Name == rt.Nome && volta.Ficha.Name == rt.Nome && volta.Race == rt.Raca
					   && volta.Ficha.Race == rt.Raca && volta.Genero == rt.Genero && Json(volta.Visual) == Json(rt.Visual)
					   && Math.Abs(volta.Pos.X - casaDeB.X) < 0.5f && Math.Abs(volta.Pos.Y - casaDeB.Y) < 0.5f,
					   volta == null ? "nenhum corpo" : $"{volta.Name} {volta.Race} {volta.Genero} em ({volta.Pos.X}, {volta.Pos.Y}); a casa ({casaDeB.X}, {casaDeB.Y})");
			AfirmarAmi("320v. (o pedido 320) DE VOLTA, COM O PODER DO REGISTRO -- o corpo novo tem o BP do registro, que voltou a andar",
					   volta != null && volta.Ficha.BP == rt.BpAtual && Perto(rt.BpAtual, 1000 + 4000.0 / 120),
					   $"registro {rt.BpAtual:0.####}, corpo {volta?.Ficha.BP:0.####}");

			rt.Razao = 1.35;
			rt.Vitorias = 4;
			rt.Derrotas = 2;
			var loja = new AccountStore(pasta);
			CharacterSave salvo = AccountStore.DeJogador(dono, NowMs());
			salvo.Ficha = FichaSemOsBuffs(dono);
			var conta = new AccountSave { Conta = dono.Conta };
			conta.Slots[dono.Slot] = salvo;
			loja.Gravar(conta);
			_players.Remove(dono.Id);
			ZoneList(dono.Zone.Hash).Remove(dono);
			TicarOsRivais(1);
			CharacterSave? lido = loja.Carregar(dono.Conta)?.Slots[dono.Slot];
			RivalDeTreino? doDisco = lido?.Ficha.Rival;
			AfirmarAmi("320w. (o pedido 320) O RIVAL MORA NA FICHA, NO DISCO -- gravado e lido de volta, o registro tem tudo (a razao, o poder, o placar, "
					   + "a casa e quem ele e)",
					   doDisco != null && !ReferenceEquals(doDisco, rt) && Json(doDisco) == Json(rt) && doDisco.Razao == 1.35 && doDisco.Vitorias == 4,
					   doDisco == null ? "sem registro no disco" : Json(doDisco));

			var novo = new ServerPlayer { Id = _nextId++, Peer = null, Conta = dono.Conta, Slot = dono.Slot };
			if (lido != null) AccountStore.ParaJogador(lido, novo);
			novo.Zone = lido != null ? new ZoneKey(lido.ZonaTipo, lido.Zona, lido.ZonaSeed) : dono.Zone;
			novo.Livro = new Jandirus.Core.Skills.SkillBook();
			PorNoMundo(novo);
			meus.Add(novo);
			dono = novo;
			RivalDeTreino? rx = FichaDeVerdade(novo).Rival;
			double bpGravado = rx?.BpAtual ?? 0;
			TicarOsRivais(1);
			ServerPlayer? doLogin = CorpoDoRival(novo);
			AfirmarAmi("320x. (o pedido 320) NO LOGIN ELE VOLTA -- a sessao nova le o registro do disco, e o corpo dele nasce com o poder do registro, "
					   + "que anda pra razao gravada",
					   rx != null && doLogin != null && doLogin.Ficha.BP == rx.BpAtual && Perto(rx.BpAtual, bpGravado + (1.35 * 5000 - bpGravado) / 120),
					   rx == null ? "sem registro" : $"gravado {bpGravado:0.####}, agora {rx.BpAtual:0.####}, corpo {doLogin?.Ficha.BP:0.####}");

			// ---------------------------------------------------------------- 320y..320z. o registro trocado, e o rival morto
			ServerPlayer? c0 = NascerHabitante("cidadao", dono.Pos + new Vec2(t, 0));
			ServerPlayer? d0 = NascerHabitante("cidadao", dono.Pos + new Vec2(t, 0));
			if (c0 != null) meus.Add(c0);
			if (d0 != null) meus.Add(d0);
			AfirmarAmi("(montagem) (o pedido 320) nasceram mais dois cidadaos, pro registro trocado e pro rival morto", c0 != null && d0 != null);
			if (c0 == null || d0 == null) return;
			ServerPlayer c = c0, d = d0;
			d.Pos = garagem;
			Montar(c, 1.0, c.Ficha.BP);
			TicarOsRivais(1);
			bool comC = ReferenceEquals(CorpoDoRival(dono), c);
			FichaDeVerdade(dono).Rival = new RivalDeTreino
			{
				Nome = "Outro", Raca = c.Race, Genero = c.Genero, Visual = c.Visual.Copiar(),
				ZonaTipo = c.Zone.Kind, Zona = c.Zone.Name, ZonaSeed = c.Zone.Seed, CasaX = garagem.X, CasaY = garagem.Y, BpAtual = 1000, Desde = NowMs(),
			};
			TicarOsRivais(1);
			AfirmarAmi("320y. (o pedido 320) O REGISTRO TROCADO -- a ficha agora tem outro rival (a vaga reciclada, outro personagem), e o corpo do velho "
					   + "sai do mundo", comC && !_players.ContainsKey(c.Id), $"era o rival {comC}, ainda no mundo {_players.ContainsKey(c.Id)}");

			Montar(d, 1.0, d.Ficha.BP);
			TicarOsRivais(1);
			bool comD = ReferenceEquals(CorpoDoRival(dono), d);
			d.Ficha.dead = true;
			List<string> morreu = Ouvir(() => TicarOsRivais(1));
			ServerPlayer? depois = CorpoDoRival(dono);
			d.Ficha.dead = false;
			AfirmarAmi("320z. (o pedido 320) O RIVAL MORTO ACABA A RIVALIDADE DE VEZ -- o registro sai da ficha, o dono sabe, e nenhum corpo novo nasce",
					   comD && FichaDeVerdade(dono).Rival == null && !_corposDosRivais.ContainsKey(d.Id) && depois == null && Disse(morreu, "morreu"),
					   Ultimos(morreu));

			// ---------------------------------------------------------------- 320za..320zb. a casa que explodiu, e a casa que virou parede
			// (2026-12-08, o integrador do ciclo 4) as duas pontas da revisao: o registro cuja casa explodiu com o planeta (o dono fora do
			// mundo na hora) nao pode prender o dono, e a casa coberta depois por uma construcao nao pode prender o corpo
			FichaDeVerdade(dono).Rival = new RivalDeTreino
			{
				Nome = "Sem Casa", Raca = d.Race, Genero = d.Genero, Visual = d.Visual.Copiar(),
				ZonaTipo = dono.Zone.Kind, Zona = dono.Zone.Name, ZonaSeed = dono.Zone.Seed, CasaX = garagem.X, CasaY = garagem.Y, BpAtual = 1000, Desde = NowMs(),
			};
			if (ChaveDePlaneta.Da(dono.Zone) is not { } chaveDaCasa || ZonaMorta(dono.Zone))
			{
				AfirmarAmi("(montagem) (o pedido 320) a casa do rival e um planeta de pe, com chave", false, dono.Zone.Name);
				return;
			}
			_mortos.Por(new EstadoDaMorte { Chave = chaveDaCasa.Texto, Nome = dono.Zone.Name, Fase = FaseDaMorte.Destruido, Motivo = "bancada dos aliados (320za)" });
			List<string> explodiu;
			try { explodiu = Ouvir(() => TicarOsRivais(1)); }
			finally { _mortos.Tirar(chaveDaCasa); }
			AfirmarAmi("320za. (o pedido 320) A CASA EXPLODIU COM O PLANETA -- ele morreu junto, o registro sai da ficha, o dono sabe, e nenhum corpo nasce",
					   FichaDeVerdade(dono).Rival == null && CorpoDoRival(dono) == null && Disse(explodiu, "morreu"), Ultimos(explodiu));
			FichaDeVerdade(dono).Rival = null;
			ZoneCollision? mapaDaCasa = MapaDaZonaOuCatalogo(dono.Zone);
			Vec2? naParede = mapaDaCasa == null ? null : CelulaSemChaoPerto(mapaDaCasa, dono.Pos);
			AfirmarAmi("(montagem) (o pedido 320) perto do dono ha uma celula que nao serve de chao, com chao livre perto dela", naParede != null,
					   dono.Zone.Name);
			if (mapaDaCasa == null || naParede is not { } parede) return;
			var rp = new RivalDeTreino
			{
				Nome = "Emparedado", Raca = d.Race, Genero = d.Genero, Visual = d.Visual.Copiar(),
				ZonaTipo = dono.Zone.Kind, Zona = dono.Zone.Name, ZonaSeed = dono.Zone.Seed, CasaX = parede.X, CasaY = parede.Y, BpAtual = 1000, Desde = NowMs(),
			};
			ServerPlayer? emparedado = NascerORival(dono, rp);
			if (emparedado != null) meus.Add(emparedado);
			Vec2 chaoPerto = mapaDaCasa.PontoLivrePerto(parede);
			AfirmarAmi("320zb. (o pedido 320) A CASA VIROU PAREDE -- o corpo nasce no chao livre mais perto dela, e nao preso dentro",
					   emparedado != null && Math.Abs(emparedado.Pos.X - chaoPerto.X) < 0.5f && Math.Abs(emparedado.Pos.Y - chaoPerto.Y) < 0.5f,
					   emparedado == null ? "nenhum corpo" : $"em {emparedado.Pos}, casa {parede}, chao {chaoPerto}");
		}
		finally
		{
			if (TreinoDeAmizadeDe(dono) is { } resto) EncerrarOTreinoDeAmizade(resto, FimDoTreinoDeAmizade.Parou);
			foreach ((int id, CorpoDeRival c) in _corposDosRivais.ToList())
			{
				if (c.Dono != sigDoDono) continue;
				_corposDosRivais.Remove(id);
				if (!meus.Contains(c.Corpo) && _players.ContainsKey(id)) RemoverNpc(c.Corpo);
			}
			foreach (ServerPlayer p in meus)
			{
				p.NomeDeFusao = "";
				if (EhPessoa(p)) p.Ficha.Rival = null;
				_divinoApontado.Remove(p.Id);
				if (_players.TryGetValue(p.Id, out ServerPlayer? vivo) && ReferenceEquals(vivo, p)) RemoverNpc(p);
			}
			EsquecerAsAmizades(sigDoDono);
			FichaDeVerdade(algoz).Rival = null;
			foreach ((ServerPlayer corpo, Vec2 onde) in Enumerable.Reverse(longe))
				if (_players.ContainsKey(corpo.Id)) corpo.Pos = onde;
			_proximaVoltaDosAliados = _relogioDosAliados;
			EscutaDeFalas = null;
			EscutaDeEscolhas = null;
			try { if (Directory.Exists(pasta)) Directory.Delete(pasta, recursive: true); }
			catch (IOException) { }
		}
	}

	// =====================================================================
	// 8. (2026-12-12, o pedido 366) O RIVAL QUE SEGUE E AJUDA
	// =====================================================================
	/// <summary>
	/// (2026-12-12, o pedido 366) A FAMILIA DO RIVAL QUE SEGUE E AJUDA (366a-366o). O dono: *"permita q o npc rival (...) possa ser chamado
	/// pra te seguir (ele tb segue pra outras zonas (...)) (...) vc pode chama-lo pra te ajudar a derrotar um npc ou player q esta no seu
	/// target"*, e o adendo da gravidade ("Ficar com a maior"). O palco e o da 320: um dono so desta familia (o slot 3 da conta da bancada),
	/// cidadaos novos colados nele, o rival montado A MAO (`Montar`, como o `TornarRival` o deixa) e a volta de 1 Hz longe. Os verbos passam
	/// pelo funil de producao (`Verbo`), as viagens pelo `MoveToZone`, o relogio e o `TicarOsRivais(1)`, e o pensar e o `TicarUmCorpo` (com a
	/// zona marcada com gente: sem isso o `MenteDormindo` pula o corpo). As zonas: a da bancada (a casa), um planeta de gravidade alta, a Sala
	/// do Tempo e o espaco.
	/// </summary>
	private void FamiliaDoRivalQueSegue(Vec2 chao)
	{
		float t = ZoneCollision.TileSize;
		ZoneKey zona = ZonaDaBancadaDeProjetil;
		var meus = new List<ServerPlayer>();
		ServerPlayer dono = ForjarJogadorDeAliado("Seguidor", 3, chao, 5000);
		string sigDoDono = dono.Assinatura;
		meus.Add(dono);

		static string Json(object? o) => System.Text.Json.JsonSerializer.Serialize(o, CopiaDeFicha);
		bool Perto(ServerPlayer? corpo, ServerPlayer de, float tiles) =>
			corpo != null && corpo.Zone.Hash == de.Zone.Hash && Vec2.Distance(corpo.Pos, de.Pos) <= tiles * t;
		ServerPlayer? Cidadao()
		{
			ServerPlayer? novo = NascerHabitante("cidadao", chao + new Vec2(t, 0));
			if (novo != null) meus.Add(novo);
			return novo;
		}
		void Pensar(ServerPlayer corpo)
		{
			_zonasComGente.Add(corpo.Zone.Hash);
			TicarUmCorpo(corpo, Protocol.TickSeconds, Protocol.TickSeconds);
		}
		// O PALCO DE CADA REGUA: o dono de volta na casa (a zona da bancada), o rival posto a mao -- o registro na ficha e o corpo colado no
		// dono, como o `TornarRival` os deixa --, sem recarga, sem alvo, e a volta de 1 Hz longe. Os corpos de rival de antes deste dono saem
		// do registro (os que nao sao desta familia, do mundo).
		RivalDeTreino Montar(ServerPlayer corpo, bool seguindo)
		{
			if (!dono.Zone.Equals(zona)) MoveToZone(dono.Id, zona, chao);
			dono.Pos = chao;
			foreach ((int id, CorpoDeRival c) in _corposDosRivais.ToList())
			{
				if (c.Dono != sigDoDono) continue;
				_corposDosRivais.Remove(id);
				if (!meus.Contains(c.Corpo) && _players.ContainsKey(id)) RemoverNpc(c.Corpo);
			}
			corpo.Pos = dono.Pos + new Vec2(t, 0);
			_amizades.Remove(corpo.Id);
			var r = new RivalDeTreino
			{
				Nome = corpo.Name, Raca = corpo.Race, Genero = corpo.Genero, Visual = corpo.Visual.Copiar(),
				ZonaTipo = corpo.Zone.Kind, Zona = corpo.Zone.Name, ZonaSeed = corpo.Zone.Seed, CasaX = corpo.Pos.X, CasaY = corpo.Pos.Y,
				BpAtual = corpo.Ficha.BP, Desde = NowMs(), Seguindo = seguindo,
			};
			FichaDeVerdade(dono).Rival = r;
			_corposDosRivais[corpo.Id] = new CorpoDeRival { Dono = sigDoDono, Registro = r, Corpo = corpo };
			dono.Ficha.KO = corpo.Ficha.KO = false;
			dono.AlvoId = 0;
			_proximaVoltaDosAliados = _relogioDosAliados + 1e9;
			return r;
		}

		try
		{
			ServerPlayer? a0 = Cidadao(), b0 = Cidadao();
			ZoneKey? pesado = null;
			foreach (string nome in new[] { "Vegeta", "Icer Planet", "Arlia" })
			{
				ZoneKey z = ZoneKey.Premade(nome);
				if (FichaDoChao(z).Gravidade > 1 && !ZonaMorta(z) && MapaDaZonaOuCatalogo(z) != null) { pesado = z; break; }
			}
			ZoneKey sala = ZoneKey.Premade(Jandirus.Core.World.SalaDoTempo.Zona), espaco = Espaco.Zona(SeedDoUniverso);
			double gSala = FichaDoChao(sala).Gravidade;
			AfirmarAmi("(montagem) (o pedido 366) dois cidadaos pro rival, um planeta de pe de gravidade alta, e a Sala pesada",
					   a0 != null && b0 != null && pesado != null && gSala > 1 && MapaDaZonaOuCatalogo(sala) != null,
					   $"cidadaos {a0?.Name}/{b0?.Name}, planeta {pesado?.Name ?? "nenhum"}, Sala {gSala}x");
			if (a0 == null || b0 == null || pesado is not { } planeta) return;
			ServerPlayer a = a0, b = b0;
			Vec2 chaoP = ChaoDaAmizade(planeta), chaoS = ChaoDaAmizade(sala);
			double gPlaneta = FichaDoChao(planeta).Gravidade;

			// ---------------------------------------------------------------- 366a. o seguir, pelo verbo, e o disco
			RivalDeTreino ra = Montar(a, seguindo: false);
			List<string> seguiu = Ouvir(() => Verbo(dono, Rivalidade.VerboSeguir, ""));
			bool ligou = ra.Seguindo, noJson = Json(FichaDeVerdade(dono)).Contains("\"Seguindo\":true", StringComparison.Ordinal);
			List<string> voltou = Ouvir(() => Verbo(dono, Rivalidade.VerboCasa, ""));
			AfirmarAmi("366a. (o pedido 366) SEGUIR GRAVA -- o \"Seguir\" do cartao liga o seguir no registro, e ele vai pro disco com a ficha; o "
					   + "\"Voltar pra casa\" desliga",
					   ligou && noJson && Disse(seguiu, "passa a seguir") && !ra.Seguindo && Disse(voltou, "volta pra casa"),
					   $"seguindo {ligou}, no JSON {noJson}, depois da casa {ra.Seguindo}; {Ultimos(seguiu)} | {Ultimos(voltou)}");

			// ---------------------------------------------------------------- 366b. na mesma zona, atras do dono
			RivalDeTreino rb = Montar(a, seguindo: true);
			a.Pos = dono.Pos + new Vec2(70 * t, 0);
			bool reapareceu = false;
			for (int i = 0; i < 30 && !reapareceu; i++)
			{
				Pensar(a);
				reapareceu = Perto(a, dono, 3);
			}
			a.Pos = dono.Pos + new Vec2(10 * t, 0);
			bool guiou = GuiarORival(a, _corposDosRivais[a.Id], out ServerPlayer? semPresa, out Vec2 rumo);
			bool praODono = guiou && semPresa == null && Vec2.Distance(rumo, dono.Pos) < 0.5f;
			rb.Seguindo = false;
			a.Pos = dono.Pos + new Vec2(70 * t, 0);
			for (int i = 0; i < 30; i++) Pensar(a);
			bool semSeguirNaoVem = !Perto(a, dono, 3);
			AfirmarAmi("366b. (o pedido 366) NA MESMA ZONA ELE ANDA ATRAS DO DONO -- a 70 tiles reaparece ao lado, a 10 vai ate o dono; sem seguir "
					   + "(em casa) nao vem",
					   reapareceu && praODono && semSeguirNaoVem,
					   $"reapareceu {reapareceu}, rumo {rumo} (dono {dono.Pos}), sem seguir a {Vec2.Distance(a.Pos, dono.Pos) / t:0.#} tiles");

			// ---------------------------------------------------------------- 366c..366g. as outras zonas e a gravidade
			Montar(a, seguindo: true);
			List<string> praCasa = Ouvir(() => Verbo(dono, Rivalidade.VerboCasa, ""));
			MoveToZone(dono.Id, planeta, chaoP);
			TicarOsRivais(1);
			bool ficouEmCasa = a.Zone.Equals(zona) && ReferenceEquals(CorpoDoRival(dono), a);
			RivalDeTreino rc = Montar(a, seguindo: true);
			a.Ficha.GravMastered = 1;
			MoveToZone(dono.Id, planeta, chaoP);
			dono.Ficha.GravMastered = gPlaneta;
			TicarOsRivais(1);
			bool foiJunto = ReferenceEquals(CorpoDoRival(dono), a) && Perto(a, dono, 3);
			AfirmarAmi("366c. (o pedido 366) NOUTRA ZONA ELE VAI JUNTO -- o dono viaja, e o relogio de 1 Hz o poe ao lado dele; mandado pra casa, "
					   + "ele fica na zona da casa",
					   ficouEmCasa && foiJunto,
					   $"em casa {ficouEmCasa} ({Ultimos(praCasa)}); seguindo: {a.Zone.Name} a {Vec2.Distance(a.Pos, dono.Pos) / t:0.#} tiles, dono em {dono.Zone.Name}");
			AfirmarAmi("366d. (o pedido 366) A GRAVIDADE, O DONO DOMINA MAIS -- ele chega no planeta pesado com a maestria do dono, e nao e esmagado",
					   a.Ficha.GravMastered == dono.Ficha.GravMastered && !Esmagamento.Esmaga(a.Ficha) && Esmagamento.Razao(a.Ficha) <= 1,
					   $"{planeta.Name} {gPlaneta}x: corpo {a.Ficha.GravMastered}x (razao {Esmagamento.Razao(a.Ficha):0.##}), dono {dono.Ficha.GravMastered}x");

			a.Ficha.GravMastered = 15;
			dono.Ficha.GravMastered = 10;
			TicarOsRivais(1);
			AfirmarAmi("366e. (o pedido 366) A GRAVIDADE, A CASA MAIS PESADA -- a maestria dele, maior que a do dono, fica (a maior das duas)",
					   a.Ficha.GravMastered == 15, $"corpo {a.Ficha.GravMastered}x, dono {dono.Ficha.GravMastered}x");

			a.Ficha.GravMastered = 1;
			MoveToZone(dono.Id, sala, chaoS);
			dono.Ficha.GravMastered = gSala;
			int vagas = _naSala.Count;   // depois do dono entrar: a conta e a do rival
			TicarOsRivais(1);
			int vagasDepois = _naSala.Count;   // ANTES do relogio da Sala, que tira as entradas velhas de quem esta fora dela
			bool naSala = ReferenceEquals(CorpoDoRival(dono), a) && Perto(a, dono, 3);
			TickDaSalaDoTempo();
			bool ficouNaSala = _players.ContainsKey(a.Id) && a.Zone.Equals(sala);
			AfirmarAmi("366f. (o pedido 366) A SALA DO TEMPO -- ele entra junto, nao chega esmagado no chao pesado dela, e nao ocupa vaga",
					   naSala && ficouNaSala && vagasDepois == vagas && a.Ficha.GravMastered >= gSala && !Esmagamento.Esmaga(a.Ficha),
					   $"na Sala {naSala}/{ficouNaSala}, vagas {vagas} -> {vagasDepois}, corpo {a.Ficha.GravMastered}x (razao {Esmagamento.Razao(a.Ficha):0.##})");

			List<string> aBordo = Ouvir(() =>
			{
				MoveToZone(dono.Id, espaco, chaoP);
				TicarOsRivais(1);
			});
			bool saiu = CorpoDoRival(dono) == null && rc.Seguindo && !_players.Values.Any(p => p.Peer == null && p.Zone.Hash == espaco.Hash && p.Name == rc.Nome);
			List<string> pouso = Ouvir(() =>
			{
				MoveToZone(dono.Id, planeta, chaoP);
				TicarOsRivais(1);
			});
			ServerPlayer? novo = CorpoDoRival(dono);
			if (novo != null && !meus.Contains(novo)) meus.Add(novo);
			bool aoLado = Perto(novo, dono, 3) && novo!.Berco.Planeta == planeta.Name;
			AfirmarAmi("366g. (o pedido 366) A BORDO -- no espaco ele sai do mundo e continua seguindo; no pouso nasce ao lado do dono, e nao na casa",
					   saiu && Disse(aBordo, "vai a bordo") && aoLado && Disse(pouso, "volta pro seu lado"),
					   $"saiu {saiu}, no pouso {novo?.Zone.Name} (berco {novo?.Berco.Planeta}); {Ultimos(aBordo)} | {Ultimos(pouso)}");

			// ---------------------------------------------------------------- 366h..366j. a ajuda
			ServerPlayer? h0 = Cidadao(), j0 = Cidadao(), k0 = Cidadao(), m0 = Cidadao();
			AfirmarAmi("(montagem) (o pedido 366) nasceram mais quatro cidadaos, pra ajuda, o nocaute, a aba e a casa morta",
					   h0 != null && j0 != null && k0 != null && m0 != null);
			if (h0 == null || j0 == null || k0 == null || m0 == null) return;
			ServerPlayer h = h0, j = j0, k = k0, m = m0;
			RivalDeTreino rh = Montar(h, seguindo: false);
			CorpoDeRival ch = _corposDosRivais[h.Id];
			b.Pos = dono.Pos + new Vec2(-t, 0);
			dono.AlvoId = b.Id;
			long antes = NowMs();
			List<string> veio = Ouvir(() => Verbo(dono, Rivalidade.VerboAjudar, ""));
			bool cacou = ch.Presa == b.Id && GuiarORival(h, ch, out ServerPlayer? presaH, out _) && presaH == b;
			bool recarga = Math.Abs(rh.AjudaProntaEm - (antes + Rivalidade.RecargaDaAjudaMs)) <= 5000;
			long gravada = rh.AjudaProntaEm;
			List<string> deNovo = Ouvir(() => Verbo(dono, Rivalidade.VerboAjudar, ""));
			bool recusou = (Disse(deNovo, "de novo em 5h59m") || Disse(deNovo, "de novo em 6h00m")) && rh.AjudaProntaEm == gravada;
			AfirmarAmi("366h. (o pedido 366) A AJUDA -- o alvo do dono vira a presa dele, a recarga de 6 h vale na hora, e o segundo chamado recusa "
					   + "com o tempo que falta",
					   Disse(veio, "vem te ajudar") && cacou && recarga && recusou,
					   $"presa {ch.Presa} (alvo {b.Id}), pronta em {(rh.AjudaProntaEm - antes) / 60000.0:0.#} min; {Ultimos(veio)} | {Ultimos(deNovo)}");

			List<string> Pedir(int idDoAlvo)
			{
				rh.AjudaProntaEm = 0;
				ch.Presa = 0;
				ch.AjudaAte = 0;
				dono.AlvoId = idDoAlvo;
				return Ouvir(() => Verbo(dono, Rivalidade.VerboAjudar, ""));
			}
			bool Limpa() => ch.Presa == 0 && rh.AjudaProntaEm == 0;
			List<string> semAlvo = Pedir(0);
			bool r1 = Disse(semAlvo, "marque um alvo") && Limpa();
			List<string> daCriatura;
			_companheiros[b.Id] = new CompanheiroSolto { Dono = dono.Id };
			try { daCriatura = Pedir(b.Id); }
			finally { _companheiros.Remove(b.Id); }
			bool r2 = Disse(daCriatura, "luta contra os seus") && Limpa();
			List<string> eleMesmo = Pedir(h.Id);
			bool r3 = Disse(eleMesmo, "luta contra os seus") && Limpa();
			List<string> noChao;
			h.Ficha.KO = true;   // o rival caido: o chamado recusa antes da recarga
			try { noChao = Pedir(b.Id); }
			finally { h.Ficha.KO = false; }
			bool r4 = Disse(noChao, "ocupado agora") && Limpa();
			AfirmarAmi("366i. (o pedido 366) AS RECUSAS -- sem alvo, a criatura do dono, o proprio rival e o rival caido: ninguem vira presa, e a "
					   + "recusa nao gasta a recarga",
					   r1 && r2 && r3 && r4,
					   $"sem alvo {r1}, criatura {r2}, ele {r3}, caido {r4}; {Ultimos(semAlvo)} | {Ultimos(daCriatura)} | {Ultimos(eleMesmo)} | {Ultimos(noChao)}");

			RivalDeTreino rj = Montar(j, seguindo: false);
			b.Pos = dono.Pos + new Vec2(-t, 0);
			dono.AlvoId = b.Id;
			List<string> ajuda = Ouvir(() => Verbo(dono, Rivalidade.VerboAjudar, ""));
			CorpoDeRival cj = _corposDosRivais[j.Id];
			bool comecou = cj.Presa == b.Id;
			b.Ficha.KO = true;
			try
			{
				for (int i = 0; i < 30 && cj.Presa != 0; i++) Pensar(j);
			}
			finally { b.Ficha.KO = false; }
			bool largou = cj.Presa == 0 && _players.ContainsKey(b.Id) && !b.Ficha.dead;
			bool saiuDoMundo = !_players.ContainsKey(j.Id);
			TicarOsRivais(1);
			ServerPlayer? emCasa = CorpoDoRival(dono);
			if (emCasa != null && !meus.Contains(emCasa)) meus.Add(emCasa);
			bool nasceuEmCasa = emCasa != null && emCasa.Zone.Equals(zona) && Vec2.Distance(emCasa.Pos, new Vec2(rj.CasaX, rj.CasaY)) <= 3 * t;
			AfirmarAmi("366j. (o pedido 366) A AJUDA NAO MATA -- o alvo caido encerra a ajuda vivo, e ele (sem seguir) volta pra casa",
					   comecou && largou && saiuDoMundo && nasceuEmCasa,
					   $"comecou {comecou}, largou {largou}, saiu {saiuDoMundo}, em casa {nasceuEmCasa}; {Ultimos(ajuda)}");

			// ---------------------------------------------------------------- 366k. a aba e o fio
			RivalDeTreino rk = Montar(k, seguindo: true);
			rk.AjudaProntaEm = NowMs() + Rivalidade.RecargaDaAjudaMs;
			AliadosState s = EstadoDosAliados(dono);
			bool cartao = s.Rival is { } rv && rv.Nome == rk.Nome && rv.Raca == rk.Raca && rv.Estado.HasFlag(EstadoDoRival.Seguindo)
						  && rv.Estado.HasFlag(EstadoDoRival.NoMundo) && rv.MinutosAteAjuda >= 359 && rv.MinutosAteAjuda <= 360
						  && !s.Vazio && s.Aliados.Count == 0 && s.Amizades.Count == 0;
			var fio = new NetDataWriter();
			FioDosAliados.Escrever(fio, s);
			AliadosState lido = FioDosAliados.Ler(new NetDataReader(fio.CopyData()));
			bool idaEVolta = lido.Rival != null && lido.Rival == s.Rival;
			var fioSem = new NetDataWriter();
			FioDosAliados.Escrever(fioSem, s with { Rival = null });
			byte[] deAntes = fioSem.CopyData()[..^1];   // o pacote de um servidor de antes: sem o byte do rival
			bool velhoLe;
			try
			{
				var leitor = new NetDataReader(deAntes);
				AliadosState v = FioDosAliados.Ler(leitor);
				velhoLe = v.Rival == null && v.Teto == s.Teto && v.TetoDeSoltos == s.TetoDeSoltos && v.Aliados.Count == 0 && v.Amizades.Count == 0
						  && leitor.AvailableBytes == 0;
			}
			catch (Exception) { velhoLe = false; }
			string sigSem = FioDosAliados.Assinatura(s with { Rival = null });
			bool assinatura = sigSem == $"{Aliados.Maximo}/{Companheiros.MaxSoltos}||" && FioDosAliados.Assinatura(s) != sigSem;
			AfirmarAmi("366k. (o pedido 366) A ABA -- o cartao do rival vai no fio e volta igual, o pacote de antes le sem ele, e sem rival a "
					   + "assinatura e a de antes",
					   cartao && idaEVolta && velhoLe && assinatura,
					   $"cartao {cartao} ({s.Rival}), ida e volta {idaEVolta}, pacote de antes {velhoLe}, assinatura {assinatura} (\"{sigSem}\")");

			// ---------------------------------------------------------------- 366m. a casa morta nao mata quem segue
			RivalDeTreino rm = Montar(m, seguindo: true);
			MoveToZone(dono.Id, espaco, chaoP);
			TicarOsRivais(1);
			bool aBordoM = CorpoDoRival(dono) == null;
			if (ChaveDePlaneta.Da(zona) is not { } chaveDaCasa)
			{
				AfirmarAmi("(montagem) (o pedido 366) a casa do rival e um planeta com chave", false, zona.Name);
				return;
			}
			_mortos.Por(new EstadoDaMorte { Chave = chaveDaCasa.Texto, Nome = zona.Name, Fase = FaseDaMorte.Destruido, Motivo = "bancada dos aliados (366m)" });
			List<string> explodiu;
			try { explodiu = Ouvir(() => TicarOsRivais(1)); }
			finally { _mortos.Tirar(chaveDaCasa); }
			AfirmarAmi("366m. (o pedido 366) A CASA MORTA NAO MATA QUEM SEGUE -- a bordo, com o planeta da casa destruido, ele continua na ficha",
					   aBordoM && ReferenceEquals(FichaDeVerdade(dono).Rival, rm) && rm.Seguindo && !Disse(explodiu, "morreu"),
					   $"a bordo {aBordoM}, rival {FichaDeVerdade(dono).Rival?.Nome ?? "nenhum"}; {Ultimos(explodiu)}");

			// ---------------------------------------------------------------- 366n. o chamado no chao pesado, sem esperar o relogio
			Montar(h, seguindo: false);
			h.Ficha.GravMastered = 1;
			MoveToZone(dono.Id, planeta, chaoP);
			dono.Ficha.GravMastered = gPlaneta;
			MoveToZone(k.Id, planeta, chaoP + new Vec2(-t, 0));
			dono.AlvoId = k.Id;
			List<string> chamado = Ouvir(() => Verbo(dono, Rivalidade.VerboAjudar, ""));
			bool veioDeCasa = ReferenceEquals(CorpoDoRival(dono), h) && h.Zone.Equals(planeta)
							  && _corposDosRivais.TryGetValue(h.Id, out CorpoDeRival? cn) && cn.Presa == k.Id;
			AfirmarAmi("366n. (o pedido 366) O CHAMADO NO CHAO PESADO -- de casa, ele vem no chamado de ajuda ja com a maestria do dono, sem "
					   + "esperar o relogio de 1 Hz, e nao chega esmagado",
					   Disse(chamado, "vem te ajudar") && veioDeCasa && h.Ficha.GravMastered >= dono.Ficha.GravMastered && !Esmagamento.Esmaga(h.Ficha),
					   $"veio {veioDeCasa} ({h.Zone.Name}), corpo {h.Ficha.GravMastered}x (razao {Esmagamento.Razao(h.Ficha):0.##}); {Ultimos(chamado)}");

			// ---------------------------------------------------------------- 366o. os lugares fechados ao teleporte: o interior do Majin e o selo
			ZoneKey interior = ZoneKey.Interior(InteriorDoMajin.Zona, (ulong)dono.Id), selo = ZonaDoSelo(dono.Id);
			string? noInterior = PorQueORivalNaoEntra(interior), noSelo = PorQueORivalNaoEntra(selo);
			AfirmarAmi("366o. (o pedido 366) OS LUGARES FECHADOS -- no interior de um Majin e no selo da fusao (o dono fica preso la) ele nao "
					   + "entra: vai a bordo, como na mente e na prisao",
					   noInterior != null && noSelo != null, $"interior {noInterior ?? "entra"}, selo {noSelo ?? "entra"}");
		}
		finally
		{
			foreach ((int id, CorpoDeRival c) in _corposDosRivais.ToList())
			{
				if (c.Dono != sigDoDono) continue;
				_corposDosRivais.Remove(id);
				if (!meus.Contains(c.Corpo) && _players.ContainsKey(id)) RemoverNpc(c.Corpo);
			}
			FichaDeVerdade(dono).Rival = null;
			foreach (ServerPlayer p in meus)
			{
				_divinoApontado.Remove(p.Id);
				if (_players.TryGetValue(p.Id, out ServerPlayer? vivo) && ReferenceEquals(vivo, p)) RemoverNpc(p);
			}
			_proximaVoltaDosAliados = _relogioDosAliados;
		}
	}
	// (2026-12-16, o pedido 404) Par novo em cada tentativa. Nem o defeito que consome uma vitima pode falsear a proxima recusa.
	private void ProvarProtecaoDosAliados(Vec2 chao)
	{
		var longe = new List<(ServerPlayer Corpo, Vec2 Onde)>();
		var fora = ForjarJogadorDeAliado("Outro404", 1, chao + new Vec2(6000, 0), 1000);
		void Par(string nome, Func<ServerPlayer, ServerPlayer, bool> testar)
		{
			ServerPlayer pl = ForjarJogadorDeAliado("Teste404", 0, chao, 1_000_000);
			ServerPlayer? npc = null;
			try
			{
				AfastarQuemEstiverPerto(pl, longe);
				npc = NascerHabitante("cidadao", chao + new Vec2(ZoneCollision.TileSize, 0));
				if (npc == null) { AfirmarAmi(nome, false, "nao nasceu o cidadao"); return; }
				npc.Pos = chao + new Vec2(ZoneCollision.TileSize, 0);
				npc.Race = npc.Ficha.Race = "Human";
				npc.Ficha.BP = 1000;
				npc.Ficha.AndroideAbsorcao = false;
				npc.Ficha.HasSoul = true;
				npc.Ficha.Ki = npc.Ficha.MaxKi;
				npc.Combate.Carencia = pl.Combate.Carencia = 0;
				npc.Voando = false;
				npc.Altitude = 0;
				pl.Ficha.Ki = pl.Ficha.MaxKi * 0.25;
				pl.Facing = Facing.East;
				pl.AlvoId = npc.Id;
				AfirmarAmi(nome, testar(pl, npc));
			}
			finally
			{
				if (npc != null)
				{
					_companheiros.Remove(npc.Id);
					_corposDosRivais.Remove(npc.Id);
					_amizades.Remove(npc.Id);
					_treinosDeAmizade.Remove(npc.Id);
					_folegoDoTreino.Remove((pl.Id, npc.Id));
					_mortesPendentesG12.RemoveAll(m => m.Vitima == npc.Id);
					_npcsPraTirar.Remove(npc);
					if (_players.ContainsKey(npc.Id)) RemoverNpc(npc);
				}
				_drenoG12.Remove(pl.Id);
				_execucoesDoBio.Remove(pl.Id);
				RemoverNpc(pl);
			}
		}

		void Rival(ServerPlayer dono, ServerPlayer n)
		{
			var r = new RivalDeTreino { Nome = n.Name, Raca = n.Race, BpAtual = n.Ficha.BP, Razao = 1, Desde = NowMs() };
			_corposDosRivais[n.Id] = new CorpoDeRival { Dono = dono.Assinatura, Registro = r, Corpo = n };
		}
		void Amigo(ServerPlayer p, ServerPlayer n) => LacoNovo(n, p)!.Pontos = Amizade.Cheia;
		void Caido(ServerPlayer p, ServerPlayer n)
		{
			Amigo(p, n);
			n.Combate.Nocautear(600);
		}
		bool Recusa(Action gesto) => Disse(Ouvir(gesto), RecusaDePredacao);
		bool SemMorte(ServerPlayer n) => !n.Ficha.dead && !n.SumiuAbsorvido && !_npcsPraTirar.Contains(n)
			&& !_mortesPendentesG12.Any(m => m.Vitima == n.Id) && _players.ContainsKey(n.Id);

		try
		{
			Par("A404.1. o rival de qualquer jogador fica protegido mesmo fora do treino", (p, n) =>
			{
				Rival(fora, n);
				return ProtegidoDeAbsorcao(fora, n) && ProtegidoDeAbsorcao(p, n);
			});
			Par("A404.2. aliado e criatura de capsula de qualquer jogador", (p, n) =>
			{
				var solto = new CompanheiroSolto { Dono = fora.Id, Gaveta = 1 };
				_companheiros[n.Id] = solto;
				bool pet = ProtegidoDeAbsorcao(fora, n) && ProtegidoDeAbsorcao(p, n);
				solto.Aliado = Aliados.DoHabitante(1, n.Name, n.Race, "Male", n.Visual.Copiar(), 1000, n.Zone.Name, NowMs(), Amizade.Cheia);
				return pet && ProtegidoDeAbsorcao(fora, n) && ProtegidoDeAbsorcao(p, n);
			});
			Par("A404.3. a amizade vale desde o primeiro ponto e so para o amigo", (p, n) =>
			{
				LacoDeAmizade laco = LacoNovo(n, p)!;
				bool livre = !ProtegidoDeAbsorcao(p, n);
				laco.Pontos = 1;
				return livre && ProtegidoDeAbsorcao(p, n) && !ProtegidoDeAbsorcao(fora, n) && !ProtegidoDeAbsorcao(p, fora);
			});
			Par("A404.4. o par em treino e no folego da queda, sem perpetuar o bloqueio", (p, n) =>
			{
				_treinosDeAmizade[n.Id] = new TreinoDeAmizade { Jogador = p, Npc = n, Ate = _relogioDosAliados + 30 };
				bool par = ProtegidoDeAbsorcao(p, n) && !ProtegidoDeAbsorcao(fora, n);
				_treinosDeAmizade.Remove(n.Id);
				_folegoDoTreino[(p.Id, n.Id)] = _relogioDosAliados + 1;
				bool folego = ProtegidoDeAbsorcao(p, n) && !ProtegidoDeAbsorcao(fora, n);
				_folegoDoTreino[(p.Id, n.Id)] = _relogioDosAliados - 1;
				return par && folego && !ProtegidoDeAbsorcao(p, n);
			});
			Par("A404.5. Life Suck no rival alheio nao da BP, tecnologia, Ki nem recarga", (p, n) =>
			{
				Rival(fora, n);
				n.Combate.Nocautear(600);
				n.Ficha.techskill = 70;
				Fighter f = p.Ficha;
				var antes = (f.BP, f.AbsorbBP, f.techskill, f.Ki);
				return Recusa(() => SugarVidaG4(p)) && !_prontoSuccaoG4.ContainsKey(p.Id) && antes == (f.BP, f.AbsorbBP, f.techskill, f.Ki);
			});
			Par("A404.6. Soul Absorb nao leva a alma, nao agenda morte nem recarga", (p, n) =>
			{
				Caido(p, n);
				return Recusa(() => AbsorverAlmaG12(p)) && n.Ficha.HasSoul && SemMorte(n) && !_absorvendoAteG12.ContainsKey(p.Id);
			});
			Par("A404.7. a absorcao do androide nao abre o dreno nem consome um androide aliado", (p, n) =>
			{
				Caido(p, n);
				bool humano = Recusa(() => DrenoDeEnergiaG12(p)) && !_drenoG12.ContainsKey(p.Id);
				n.Race = n.Ficha.Race = "Android";
				return humano && Recusa(() => DrenoDeEnergiaG12(p)) && SemMorte(n) && !_absorvendoAteG12.ContainsKey(p.Id);
			});
			Par("A404.8. a estocada da cauda nao fere nem drena o parceiro", (p, n) =>
			{
				p.Race = p.Ficha.Race = Jandirus.Core.Races.BioAndroids.Raca;
				Amigo(p, n);
				var antes = (n.Ficha.HP, n.Ficha.Ki, n.Ficha.stamina, p.Ficha.Ki);
				return Recusa(() => EstocadaDeAbsorcao(p, n)) && !_prontoEstocar.ContainsKey(p.Id)
					&& antes == (n.Ficha.HP, n.Ficha.Ki, n.Ficha.stamina, p.Ficha.Ki);
			});
			Par("A404.9. o Bio nao inicia a execucao do amigo caido", (p, n) =>
			{
				p.Race = p.Ficha.Race = Jandirus.Core.Races.BioAndroids.Raca;
				Caido(p, n);
				return Recusa(() => AbsorverBio(p)) && !_execucoesDoBio.ContainsKey(p.Id) && SemMorte(n);
			});
			Par("A404.10. Majin nao leva o parceiro nem ganha poder ou digestao", (p, n) =>
			{
				p.Race = p.Ficha.Race = "Majin";
				p.Livro.Dar(Jandirus.Core.Combat.AbsorcaoMajin.Skill);
				Caido(p, n);
				double antes = p.Ficha.majin_absorb_bp;
				return Recusa(() => AbsorverMajin(p)) && SemMorte(n) && p.Ficha.majin_absorb_bp == antes
					&& p.Ficha.majin_digestao_ate == 0 && !_prontoAbsorver.ContainsKey(p.Id);
			});
			Par("A404.11. o Namekuseijin amigo fica protegido no convite e na consumacao", (p, n) =>
			{
				p.Race = p.Ficha.Race = n.Race = n.Ficha.Race = "Namekian";
				p.Livro.Dar(Jandirus.Core.Verbos.RequisitosDosVerbos.SkillDaFusaoNamek);
				Amigo(p, n);
				return Recusa(() => AbsorverNamekuseijin(p, n)) && Recusa(() => ConvidarParaAFusaoNamekuseijin(p)) && SemMorte(n);
			});
			Par("A404.12. um cidadao sem vinculo continua sendo alvo de Life Suck", (p, n) =>
			{
				n.Combate.Nocautear(600);
				n.Ficha.techskill = 70;
				p.Ficha.techskill = 1;
				return !Recusa(() => SugarVidaG4(p)) && _prontoSuccaoG4.ContainsKey(p.Id) && p.Ficha.techskill > 1;
			});
			Par("A404.13. o Bio para se o alvo se torna protegido antes do fim", (p, n) =>
			{
				p.Race = p.Ficha.Race = Jandirus.Core.Races.BioAndroids.Raca;
				n.Combate.Nocautear(600);
				AbsorverBio(p);
				if (!_execucoesDoBio.TryGetValue(p.Id, out ExecucaoDoBio? exec)) return false;
				Rival(fora, n);
				exec.FechaEm = 0;
				return Recusa(TickDasExecucoesDoBio) && !_execucoesDoBio.ContainsKey(p.Id) && SemMorte(n) && !_prontoAbsorver.ContainsKey(p.Id);
			});
			Par("A404.14. o dreno em curso para sem levar Ki nem aumentar a base", (p, n) =>
			{
				n.Combate.Nocautear(600);
				DrenoDeEnergiaG12(p);
				if (!_drenoG12.TryGetValue(p.Id, out DrenoG12? dreno)) return false;
				var antes = (p.Ficha.Ki, p.Ficha.baseKi, p.Ficha.AbsorbBP, n.Ficha.Ki);
				Rival(fora, n);
				dreno.ProximoEm = 0;
				return Recusa(TickDoDrenoG12) && !_drenoG12.ContainsKey(p.Id)
					&& antes == (p.Ficha.Ki, p.Ficha.baseKi, p.Ficha.AbsorbBP, n.Ficha.Ki);
			});
			Par("A404.15. a morte atrasada nao mata o amigo", (p, n) =>
			{
				Caido(p, n);
				_mortesPendentesG12.Add((n.Id, p.Id, _relogioG12 - 1));
				return Recusa(TickDasMortesPendentesG12) && SemMorte(n);
			});
			Par("A404.16. soltar manualmente o dreno no novo rival tambem nao rende Ki", (p, n) =>
			{
				n.Combate.Nocautear(600);
				DrenoDeEnergiaG12(p);
				if (!_drenoG12.ContainsKey(p.Id)) return false;
				double antes = p.Ficha.baseKi;
				Rival(fora, n);
				return Recusa(() => DrenoDeEnergiaG12(p)) && !_drenoG12.ContainsKey(p.Id) && p.Ficha.baseKi == antes;
			});
			Par("A404.17. a amizade durante a fusao Namek solta os dois antes da consumacao", (p, n) =>
			{
				p.Race = p.Ficha.Race = n.Race = n.Ficha.Race = "Namekian";
				ComecarACenaDaFusao(p, n, Jandirus.Core.Social.TipoDeFusao.Namek, estragada: false);
				if (!_emCenaDeFusao.TryGetValue(p.Id, out CenaDeFusao? cena)) return false;
				try
				{
					Amigo(p, n);
					return Recusa(TickDaCenaDeFusao) && !cena.Fundiu && !_emCenaDeFusao.ContainsKey(p.Id)
						&& !_emCenaDeFusao.ContainsKey(n.Id) && p.Combate.Stun == 0 && n.Combate.Stun == 0 && SemMorte(n);
				}
				finally { if (_emCenaDeFusao.ContainsKey(p.Id)) SoltarDaCenaDeFusao(cena); }
			});
		}
		finally
		{
			RemoverNpc(fora);
			foreach ((ServerPlayer corpo, Vec2 onde) in longe) if (_players.ContainsKey(corpo.Id)) corpo.Pos = onde;
		}
	}

	// (2026-12-15, o pedido 387) O peso de treino passa pela ficha real. Cada par volta ao estado anterior antes da prova seguinte.
	// (2026-12-15, o pedido 389) O Saibaman e o de fabrica, rebatizado e solto de novo depois do voo.
	private void TreinarComPesosEVooDaCapsula(Vec2 chao)
	{
		const string menu = "Treino_Companheiro", verbo = "amizade_companheiro";
		var longe = new List<(ServerPlayer Corpo, Vec2 Onde)>();
		var meus = new List<ServerPlayer>();
		Vec2 perto = chao + new Vec2(ZoneCollision.TileSize, 0);
		Vec2 fora = chao + new Vec2(6000, 0);
		ServerPlayer dono = ForjarJogadorDeAliado("Halter", 0, chao, 500);
		Fighter f = dono.Ficha;
		double volta = _proximaVoltaDosAliados;
		_proximaVoltaDosAliados = _relogioDosAliados + 1e9;
		void Parar()
		{
			if (TreinoDeAmizadeDe(dono) is { } t) EncerrarOTreinoDeAmizade(t, FimDoTreinoDeAmizade.Parou);
			_divinoApontado.Remove(dono.Id);
			f.HP = 100;
			EscutaDeEscolhas = [];
		}
		bool Igualou(ServerPlayer n) => TreinoDeAmizadeDe(dono) is { Alvo: > 0 } t && ReferenceEquals(t.Npc, n)
			&& n.Ficha.powerMod < 1 && Math.Abs(n.Ficha.expressedBP - f.expressedBP) < 1e-6;
		try
		{
			AfastarQuemEstiverPerto(dono, longe);
			f.Planetgrav = 1;
			f.gravmult = 0;
			f.WeightTick();
			RepercutirPoder(dono);
			double inteiro = f.expressedBP;
			f.WeightTick();
			f.Weighted = 2 * Math.Max(1, f.weight_cap_hw);
			f.WeightTick();
			RepercutirPoder(dono);
			AfirmarAmi("(montagem) (o pedido 387) O PESO reduz o poder do dono, sem o prender",
				f.Weighted > 0 && !PrensadoPelaGravidade(dono) && f.expressedBP > 0 && f.expressedBP < inteiro / 5,
				$"inteiro {inteiro}, com peso {f.expressedBP}, peso {f.weight}, razao {f.weight_ratio}");

			ServerPlayer? n = NascerHabitante("cidadao", perto);
			AfirmarAmi("(montagem) (o pedido 387) o cidadao nasceu", n != null);
			if (n == null) return;
			meus.Add(n);
			n.Race = n.Ficha.Race = "Human";
			n.Ficha.Class = "Normal";
			n.Ficha.SaiyanLineage = "";
			n.Ficha.BP = 10_000;
			n.Ficha.powerMod = 0.75;
			RepercutirPoder(n);
			var r = new RivalDeTreino { Nome = n.Name, Raca = n.Race, BpAtual = n.Ficha.BP, Razao = 1, Desde = NowMs() };
			f.Rival = r;
			_corposDosRivais[n.Id] = new CorpoDeRival { Dono = dono.Assinatura, Registro = r, Corpo = n };
			Parar();
			List<string> luta = Ouvir(() => Verbo(dono, Rivalidade.VerboTreinar, ""));
			bool largou = Igualou(n) && r.BpAtual == 10_000 && n.Ficha.BP == r.BpAtual && EscutaDeEscolhas is { Count: 0 };
			TicarOsRivais(1);
			bool andou = r.BpAtual < 10_000 && n.Ficha.BP == r.BpAtual && Igualou(n);
			Parar();
			AfirmarAmi("387a. (o pedido 387) O RIVAL iguala o BP reduzido pelo peso, continua aprendendo e recupera a barra de antes",
				largou && andou && n.Ficha.powerMod == 0.75 && n.Ficha.expressedBP > f.expressedBP * 10,
				$"largou {largou}, mudou {andou}, barra {n.Ficha.powerMod}, BP {r.BpAtual}; {Ultimos(luta)}");
			f.Rival = null;
			_corposDosRivais.Remove(n.Id);

			// A 315n ja prova a recusa sem pesos. Aqui o Primal recebe os pesos e a Ferocidade tenta devolver 100% no meio da luta.
			n.Race = n.Ficha.Race = "Saiyan";
			n.Ficha.SaiyanLineage = "Primal Saiyan";
			n.Ficha.powerMod = 1;
			RepercutirPoder(n);
			Ouvir(() => Verbo(dono, Amizade.VerboTreinar, ""));
			bool perguntou = EscutaDeEscolhas is [var e] && e.Itens.SequenceEqual(new[] { Amizade.RotuloIgualar, Amizade.RotuloLutaDificil });
			Ouvir(() => Verbo(dono, Amizade.VerboTreinar, Amizade.RotuloIgualar));
			n.Racial.Efeito.BarraCheia = true;
			EscreverOEfeitoRacial(n, n.Racial, NowMs(), 0);
			AfirmarAmi("387b. (o pedido 387) O CIDADAO PRIMAL conserva as duas opcoes com pesos e a Ferocidade respeita o limite",
				perguntou && Igualou(n), $"perguntou {perguntou}, barra {n.Ficha.powerMod}, poder {n.Ficha.expressedBP} x {f.expressedBP}");
			Parar();
			n.Pos = fora;

			Aliado a = Aliados.DoHabitante(1, "Colega", "Human", "Male", dono.Visual.Copiar(), 10_000, dono.Zone.Name, NowMs(), Amizade.Cheia);
			AliadosOuNovos(dono).Add(a);
			ServerPlayer aliado = SoltarOAliado(dono, a, perto);
			meus.Add(aliado);
			aliado.Pos = perto;
			aliado.Combate.Letal = true;
			var apontado = HabitanteAoAlcance(dono);
			bool abriu = apontado.Tipo == menu && apontado.Corpo == aliado.Id
				&& Interacoes.De(menu) is [{ Verbo: verbo, Rotulo: Amizade.RotuloTreinar }];
			_divinoApontado[dono.Id] = (dono, aliado.Id, menu);
			aliado.Pos = chao + new Vec2(Interacoes.Alcance + Amizade.FolgaDoMenuAberto / 2, 0);
			List<string> treinou = Ouvir(() => Verbo(dono, verbo, ""));
			bool lutou = Igualou(aliado) && !aliado.Combate.Letal && HabitanteAoAlcance(dono).Tipo == Amizade.TipoEmTreino;
			aliado.Ficha.HP = 40;
			TickDosAliados(0.05);
			AfirmarAmi("387c. (o pedido 387) O ALIADO RECRUTADO tem Treinar no E. Ao terminar, volta ao normal sem criar amizade",
				abriu && lutou && TreinoDeAmizadeDe(dono) == null && LacoDe(aliado, dono) == null && aliado.Combate.Letal
				&& aliado.Ficha.powerMod == 1 && a.Criatura.Bp == 10_000,
				$"menu {abriu}, lutou {lutou}, letal {aliado.Combate.Letal}, barra {aliado.Ficha.powerMod}; {Ultimos(treinou)}");
			Parar();
			RecolherCompanheiro(aliado.Id, null);

			var eSaiba = Companheiros.DoSaibaman;
			var c = new Companheiro { Especie = eSaiba.Nome, Nome = "Folhinha", Raca = eSaiba.Raca,
				Bp = eSaiba.Bp, BpMod = eSaiba.BpMod, Inteligencia = eSaiba.Inteligencia };
			ServerPlayer sai = CriarCompanheiro(dono, c, 0);
			meus.Add(sai);
			var cap = sai.Perfil.Filtrar(LerCapacidades(sai));
			double precisa = cap.CustoDeDecolar + cap.CustoDoVooPorSegundo * Jandirus.Core.Ai.Cerebro.SegundosDeVooQueValemADecolagem;
			bool cabe = sai.Ficha.Ki >= precisa + 4 * Voo.KiQueDerruba;
			AlternarVoo(sai);
			for (int i = 0; i < 90; i++) TickDoVoo(sai, Protocol.TickSeconds);
			AfirmarAmi("389b. (o pedido 389) O SAIBAMAN DA CAPSULA tem Ki para decolar e sustentar o voo, sem ensinar ao jogador ou ao aliado",
				cap.PodeVoar && cabe && sai.Voando && sai.Altitude > 0 && sai.Ficha.Ki >= 4 * Voo.KiQueDerruba
				&& !PodeVoar(dono) && !PodeVoar(aliado) && c.Bp == 1000,
				$"cerebro {cap.PodeVoar}, precisa {precisa}, voando {sai.Voando}, Ki {sai.Ficha.Ki} de {sai.Ficha.MaxKi}");
			RecolherCompanheiro(sai.Id, null);

			ServerPlayer pet = CriarCompanheiro(dono, c, 0);
			meus.Add(pet);
			pet.Pos = perto;
			CompanheiroSolto solto = _companheiros[pet.Id];
			double peso = f.Weighted;
			bool Recusa()
			{
				Ouvir(() => Verbo(dono, verbo, ""));
				bool recusou = TreinoDeAmizadeDe(dono) == null;
				Parar();
				return recusou;
			}
			f.Weighted = 0;
			bool semPeso = HabitanteAoAlcance(dono).Tipo != menu && Recusa();
			f.Weighted = peso;
			solto.Dono = n.Id;
			bool alheio = Recusa();
			solto.Dono = dono.Id;
			pet.Pos = fora;
			bool distante = Recusa();
			pet.Pos = perto;
			solto.Presa = n.Id;
			bool ocupado = Recusa();
			solto.Presa = 0;
			AfirmarAmi("387d. (o pedido 387) A CAPSULA recusa treino sem pesos, com outro dono, de longe ou com ordem de ataque em curso",
				semPeso && alheio && distante && ocupado, $"sem peso {semPeso}, alheio {alheio}, distante {distante}, ocupado {ocupado}");

			n.Pos = perto;
			dono.AlvoId = n.Id;
			List<string> comPet = Ouvir(() => Verbo(dono, verbo, ""));
			bool noTreino = Igualou(pet);
			bool guiou = GuiarOCompanheiro(pet, solto, out ServerPlayer? alvo, out _) && alvo == dono && pet.Cerebro is { LutaDeTreino: true };
			MandarAtacar(dono, pet, solto, c, matar: true);
			bool bloqueou = !pet.Combate.Letal && solto.Presa == 0;
			LargarAPresa(pet, solto);
			AfirmarAmi("387e. (o pedido 387) A CRIATURA treina com o dono sem aceitar ordem letal. Parar encerra e solta a barra",
				noTreino && guiou && bloqueou && TreinoDeAmizadeDe(dono) == null && pet.Ficha.powerMod == 1 && c.Bp == 1000,
				$"treinou {noTreino}, guiou {guiou}, bloqueou {bloqueou}, barra {pet.Ficha.powerMod}; {Ultimos(comPet)}");
		}
		finally
		{
			Parar();
			_proximaVoltaDosAliados = volta;
			f.Rival = null;
			foreach (ServerPlayer p in meus)
			{
				_corposDosRivais.Remove(p.Id);
				if (_companheiros.ContainsKey(p.Id)) RecolherCompanheiro(p.Id, null);
				else if (_players.ContainsKey(p.Id)) RemoverNpc(p);
			}
			EsquecerAsAmizades(dono.Assinatura);
			RemoverNpc(dono);
			foreach ((ServerPlayer corpo, Vec2 onde) in longe) if (_players.ContainsKey(corpo.Id)) corpo.Pos = onde;
			EscutaDeEscolhas = null;
		}
	}

	// =====================================================================
	// O PALCO DO ROBO (`--diagaliados`) -- o host de verdade, um cidadao ao lado
	// =====================================================================
	private int _lugarDoPalcoAl = 91001;

	/// <summary>Poem um cidadao a um passo do host, com o poder parecido e macas na mochila. Devolve o id, ou 0.</summary>
	internal int PalcoAl_Habitante(int idHost)
	{
		if (!_players.TryGetValue(idHost, out ServerPlayer? host) || host.Peer == null) return 0;
		if (host.Ficha.HP < 80) host.Ficha.HP = 100;
		ServerPlayer? npc = NascerNpc("cidadao", host.Zone, host.Pos + new Vec2(ZoneCollision.TileSize, 0), (ulong)_lugarDoPalcoAl++);
		if (npc == null) return 0;
		npc.Ficha.HP = 100;
		double poder = Math.Max(1, host.Ficha.expressedBP);
		npc.Ficha.expressedBP = poder;
		host.Mochila.Guardar(CatalogoDeItens.Maca, 4);
		MandarMochila(host);
		TrocarAparencias(npc);
		return npc.Id;
	}

	internal string PalcoAl_Nome(int id) => _players.TryGetValue(id, out ServerPlayer? p) ? p.Name : "";

	/// <summary>
	/// Iguala o BP de verdade (o tique reescreve o poder expresso a partir dele) e cura as partes, pra o treino
	/// nao recusar e nao acabar no primeiro soco.
	/// </summary>
	internal void PalcoAl_Igualar(int idHost, int idNpc)
	{
		if (!_players.TryGetValue(idHost, out ServerPlayer? host) || !_players.TryGetValue(idNpc, out ServerPlayer? npc)) return;
		npc.Ficha.BP = Math.Max(1, host.Ficha.BP);
		for (int i = 0; i < 4; i++)
		{
			host.Ficha.Tick(agoraMs: NowMs());
			npc.Ficha.Tick(agoraMs: NowMs());
			double h = Math.Max(1, host.Ficha.expressedBP);
			double n = Math.Max(1, npc.Ficha.expressedBP);
			double razao = h / n;
			// (2026-12-08, o pedido 315) o habitante um pouco ABAIXO do host: o mais forte pergunta antes, e o P5 e o treino direto
			if (razao is >= 1.1 and < 2) break;
			npc.Ficha.BP = Math.Max(1, npc.Ficha.BP * razao / 1.25);
		}
		CurarOCorpoDoPalco(host);
		CurarOCorpoDoPalco(npc);
	}

	/// <summary>
	/// (2026-12-08, o pedido 315) Poe o poder expresso do habitante em cerca de `vezes` o do host (entre 0,8 e 1,25 dessa conta), pelo BP
	/// de verdade como o <see cref="PalcoAl_Igualar"/>, e cura os dois: 10x pra a pergunta do habitante mais forte, 0,5x pro treino direto.
	/// O Primal sorteado (a Ferocidade prende a barra em 100%, e ele recusaria) perde a linhagem e a classe do kit.
	/// </summary>
	internal void PalcoAl_Poder(int idHost, int idNpc, double vezes)
	{
		if (!_players.TryGetValue(idHost, out ServerPlayer? host) || !_players.TryGetValue(idNpc, out ServerPlayer? npc)) return;
		if (!SeguraOPoderNoTreino(npc))
		{
			npc.Ficha.SaiyanLineage = "";
			npc.Ficha.Class = "Normal";
		}
		npc.Ficha.BP = Math.Max(1, host.Ficha.BP * vezes);
		for (int i = 0; i < 4; i++)
		{
			host.Ficha.Tick(agoraMs: NowMs());
			npc.Ficha.Tick(agoraMs: NowMs());
			double razao = Math.Max(1, npc.Ficha.expressedBP) / Math.Max(1, host.Ficha.expressedBP) / vezes;
			if (razao is > 0.8 and < 1.25) break;
			npc.Ficha.BP = Math.Max(1, npc.Ficha.BP / razao);
		}
		CurarOCorpoDoPalco(host);
		CurarOCorpoDoPalco(npc);
	}

	/// <summary>A vida da ficha e a media das partes. Encher o numero sem curar o corpo dura um tique.</summary>
	private static void CurarOCorpoDoPalco(ServerPlayer p)
	{
		if (p.Combate != null)
		{
			foreach (Jandirus.Core.Combat.BodyPart parte in p.Combate.Corpo.Partes)
				if (!parte.Decepado) parte.Vida = parte.VidaMax;
			p.Combate.SincronizarVida();
		}
		else p.Ficha.HP = 100;
		p.Ficha.KO = false;
	}

	/// <summary>
	/// Traz o habitante pra um tile do host e para a rotina: o spar e o passeio afastam, e o clique do menu
	/// (presente, Recrutar) chega no segundo seguinte. A folga do menu cobre o passo que ele ainda der.
	/// </summary>
	internal void PalcoAl_Juntar(int idHost, int idNpc)
	{
		if (!_players.TryGetValue(idHost, out ServerPlayer? host) || !_players.TryGetValue(idNpc, out ServerPlayer? npc)) return;
		if (npc.Zone.Hash != host.Zone.Hash) return;
		npc.Rotina?.Interromper("menu da amizade");
		npc.Moving = false;
		npc.Pos = host.Pos + new Vec2(ZoneCollision.TileSize, 0);
	}

	/// <summary>Enche o laco pela conta de producao, pra o menu mostrar o Recrutar sem esperar varios dias.</summary>
	internal bool PalcoAl_Encher(int idHost, int idNpc)
	{
		if (!_players.TryGetValue(idHost, out ServerPlayer? pl) || !_players.TryGetValue(idNpc, out ServerPlayer? npc)) return false;
		if (LacoNovo(npc, pl) is not { } l) return false;
		Amizade.Somar(l, Amizade.Cheia);
		MandarAliados(pl, forcar: true);
		ApontarODivinoPerto();
		return Amizade.Cheio(l);
	}

	/// <summary>
	/// (2026-12-12, o pedido 366) O RIVAL DO HOST, posto A MAO com este habitante (o registro na ficha e o corpo, como o `TornarRival` os
	/// deixa), a 8 tiles dele: o cartao "Seu rival" aparece na aba Allies. Devolve se deu.
	/// </summary>
	internal bool PalcoAl_Rival(int idHost, int idNpc)
	{
		if (!_players.TryGetValue(idHost, out ServerPlayer? host) || host.Peer == null || !_players.TryGetValue(idNpc, out ServerPlayer? npc)) return false;
		foreach ((int id, CorpoDeRival c) in _corposDosRivais.ToList())
			if (c.Dono == host.Assinatura) _corposDosRivais.Remove(id);
		npc.Rotina?.Interromper("o palco do rival");
		npc.Moving = false;
		Vec2 longe = host.Pos + new Vec2(8 * ZoneCollision.TileSize, 0);
		npc.Pos = PontoLivre(host.Zone, longe) ?? longe;
		_amizades.Remove(npc.Id);
		var r = new RivalDeTreino
		{
			Nome = npc.Name, Raca = npc.Race, Genero = npc.Genero, Visual = npc.Visual.Copiar(),
			ZonaTipo = npc.Zone.Kind, Zona = npc.Zone.Name, ZonaSeed = npc.Zone.Seed, CasaX = npc.Pos.X, CasaY = npc.Pos.Y,
			BpAtual = npc.Ficha.BP, Desde = NowMs(),
		};
		FichaDeVerdade(host).Rival = r;
		_corposDosRivais[npc.Id] = new CorpoDeRival { Dono = host.Assinatura, Registro = r, Corpo = npc };
		MandarAliados(host, forcar: true);
		return true;
	}

	/// <summary>(2026-12-12, o pedido 366) O alvo do host no servidor (o `AlvoId` que o duplo clique marcaria), pro "Ajudar no alvo".</summary>
	internal void PalcoAl_Alvo(int idHost, int idAlvo)
	{
		if (_players.TryGetValue(idHost, out ServerPlayer? host) && _players.ContainsKey(idAlvo)) host.AlvoId = idAlvo;
	}

	/// <summary>(2026-12-12, o pedido 366) A distancia, em tiles, do host ao corpo do rival dele (-1 = sem corpo, ou noutra zona).</summary>
	internal float PalcoAl_DistanciaDoRival(int idHost)
	{
		if (!_players.TryGetValue(idHost, out ServerPlayer? host) || CorpoDoRival(host) is not { } corpo || corpo.Zone.Hash != host.Zone.Hash) return -1;
		return Vec2.Distance(corpo.Pos, host.Pos) / ZoneCollision.TileSize;
	}
	/// <summary>(2026-12-08, pedido 320) Tira do mundo um habitante do palco (o do P9/P10, que ficaria colado no rival novo do P11).</summary>
	internal void PalcoAl_Tirar(int idNpc)
	{
		if (_players.TryGetValue(idNpc, out ServerPlayer? npc) && npc.Peer == null) RemoverNpc(npc);
	}

	/// <summary>
	/// Poe o habitante abaixo da metade da vida DE VERDADE: a ficha e a media das partes, e o tique do jogo
	/// reescreve <c>Ficha.HP</c> por <c>SincronizarVida</c>. 40% fica acima do nocaute (20%) e abaixo do fim do treino.
	/// </summary>
	internal void PalcoAl_Ceder(int idNpc)
	{
		if (!_players.TryGetValue(idNpc, out ServerPlayer? npc) || npc.Combate == null) return;
		foreach (Jandirus.Core.Combat.BodyPart parte in npc.Combate.Corpo.Partes)
		{
			if (parte.Decepado) continue;
			parte.Vida = parte.VidaMax * 0.40;
		}
		npc.Combate.SincronizarVida();
		TickDosAliados(0.05);
	}
}
