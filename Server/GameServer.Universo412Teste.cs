#if DEBUG
using Godot;
using Jandirus.Core.World;
using Jandirus.Net;
using LiteNetLib.Utils;
using System.Text.Json;

namespace Jandirus.Server;

public sealed partial class GameServer
{
	// (2026-12-16, o pedido 412) Livro e aparencias em memoria; a prova nao entra na conta de ninguem.
	private void RodarTeste412()
	{
		int acertos = 0, erros = 0;
		void Ok(bool passou, string nome)
		{
			if (passou) { acertos++; GD.Print($"[universo]   OK    {nome}"); }
			else { erros++; GD.PrintErr($"[universo]   FALHA {nome}"); }
		}
		void Rodar(Action<Action<bool, string>> teste)
		{
			try { teste(Ok); }
			catch (Exception ex) { Ok(false, $"{teste.Method.Name}   {ex}"); }
		}
		var original = _m412;
		var legado = _legado412;
		try
		{
			_m412 = new();
			_legado412 = [];
			Rodar(TesteFrente412);
			Rodar(TesteCombate412);
			Rodar(TesteCidade412);
			Rodar(TesteSaldo426);
			Rodar(TesteAventura412);
			Rodar(TesteFama412);
			Rodar(TesteEco412);
			Rodar(TesteDoEcoVivo412);
			Rodar(TesteBalanco417);
			Rodar(TestePortal417);
			Rodar(TesteCampo417);
			Rodar(TesteOficina417);
			Rodar(TesteTreino417);
			Rodar(TesteViagem417);
			Rodar(TesteAlem417);
		}
		finally { _m412 = original; _legado412 = legado; }
		GD.Print($"[universo] ================ {acertos} OK, {erros} FALHA(S) ================");
	}

	// (2026-12-17, o pedido 426) O saldo e o aviso seguem no quadro, fora das linhas paginadas. Tudo em memoria.
	private void TesteSaldo426(Action<bool, string> ok)
	{
		var p = new ServerPlayer { Conta = "saldo426", Slot = 0, Ficha = new() { Zeni = 11999.5, Recursos = 75000 } };
		var m = new Municipio412();
		var t = new Tela412 { Quadro = new() { Aba = "cidade", Nonce = 9, Zona = 17 } };
		bool rejeitou = !NovaSala412(m, p, false, 10, t);
		ok(rejeitou && p.Ficha.Zeni == 11999.5 && p.Ficha.Recursos == 75000 && m.Salas.Count == 0
			&& t.Quadro.Aviso426 == "Zeni insuficiente. Preço 12.000 · Saldo 11.999,5 · Faltam 0,5.",
			"Z426.1 sala sem Zeni avisa a diferenca exata sem consumir Recursos nem reservar imovel");

		t.Quadro.Zeni426 = p.Ficha.Zeni;
		t.Quadro.Recursos426 = p.Ficha.Recursos;
		t.Botao("receber", "Receber 12.000 Zeni");
		for (int i = 1; i < 13; i++) t.Linha("Registro");
		t.Cobrar426("imovel", "Comprar", 12000);
		t.Marca(new Vec2(10, 15), "Loja");
		var w = new NetDataWriter();
		t.Quadro.Escrever(w);
		var leitor = new NetDataReader(w.CopyData());
		var q = Quadro412.Ler(leitor);
		ok(q.Nonce == 9 && q.Zona == 17 && q.Aba == "cidade" && q.Zeni426 == 11999.5 && q.Recursos426 == 75000
			&& q.Aviso426 == t.Quadro.Aviso426 && q.Locais.Count == 1 && leitor.AvailableBytes == 0,
			"Z426.2 pacote devolve as carteiras e o aviso intactos");
		ok(q.Linhas.Count == 14 && q.Precos426.Count == 1 && q.Precos426.TryGetValue(13, out var valor) && valor == (12000d, false),
			"Z426.3 preco no indice da compra da segunda pagina sem pintar a recompensa");
		var antigo = new NetDataWriter();
		antigo.Put("cidade");
		antigo.Put(7);
		antigo.Put((ulong)17);
		antigo.Put((byte)0);
		antigo.Put((byte)0);
		var legado = Quadro412.Ler(new NetDataReader(antigo.CopyData()));
		ok(legado.Nonce == 7 && double.IsNaN(legado.Zeni426) && double.IsNaN(legado.Recursos426) && legado.Precos426.Count == 0 && legado.Aviso426 == "",
			"Z426.4 quadro antigo nao inventa saldo zero nem aviso");

		var vendedor = new ServerPlayer { Conta = "outro426", Slot = 0, Ficha = new() { Zeni = 150, Recursos = 50 } };
		var livro = new LivroUrbano412();
		var contratos = new Tela412();
		p.Ficha.Zeni = 49;
		bool anunciou = Publicar412(livro, m, vendedor, "1 50 0 50", false) && Publicar412(livro, m, vendedor, "0 40 2 1", false);
		QuadroLocal412(p, Pracas412[0], m, contratos, false, 10);
		int comprar = contratos.Acoes.IndexOf($"{Pracas412[0].Chave}:troca:1");
		ok(anunciou && comprar >= 0 && contratos.Quadro.Precos426.Count == 1
			&& contratos.Quadro.Precos426.TryGetValue(comprar, out var custo) && custo == (50d, false),
			"Z426.5 contrato marca o Zeni exigido mas nao o premio em Zeni");
		ok(anunciou && !Liquidar412(m, p, 1, false, false, true, contratos) && !m.Quadro[0].Entregue
			&& contratos.Quadro.Aviso426 == "Zeni insuficiente. Preço 50 · Saldo 49 · Faltam 1." && p.Ficha.Zeni == 49 && p.Ficha.Recursos == 75000,
			"Z426.6 a simulacao recusada avisa sem entregar ou debitar");
		var garantia = new Tela412();
		ok(!Publicar412(livro, m, p, "0 150 2 1", false, garantia) && m.Quadro.Count == 2 && p.Ficha.Zeni == 49
			&& garantia.Quadro.Aviso426 == "Zeni insuficiente. Preço 150 · Saldo 49 · Faltam 101.",
			"Z426.7 oferta recusada informa o valor digitado e nao retira garantia");
		var outra = new Tela412();
		ok(!Liquidar412(m, p, 2, false, false, true, outra) && !MoverLote412(p, new("Recursos", 75001), false, outra)
			&& outra.Quadro.Aviso426 == "" && p.Ficha.Recursos == 75000, "Z426.8 falta de item ou Recursos nao e falta de Zeni");
		p.Ficha.Zeni = 50;
		ok(Liquidar412(m, p, 1, false, false, true, outra) && p.Ficha.Zeni == 0 && p.Ficha.Recursos == 75050 && outra.Quadro.Aviso426 == "",
			"Z426.9 saldo exato entrega a troca e nao mostra aviso");

		var dono = new ServerPlayer { Ficha = new() { Zeni = 0, Recursos = 75050 } };
		var maquina = new GravidadeDaObra { Trava = false };
		var oficina = new Tela412();
		ok(!ComprarDaSala420(dono, maquina, true, oficina) && !maquina.Trava && dono.Ficha.Zeni == 0 && dono.Ficha.Recursos == 75050
			&& oficina.Quadro.Aviso426 == "Zeni insuficiente. Preço 1.000.000 · Saldo 0 · Faltam 1.000.000.",
			"Z426.10 trava da sala nao instala com saldo insuficiente");
		var local = new Municipio412 { Danos = 2, Prosperidade = 40 };
		var academia = new Tela412();
		dono.Ficha.stamina = 0;
		ok(!Servico412(local, dono, "academia", academia) && local.Fundo == 0 && dono.Ficha.stamina == 0 && dono.Ficha.Recursos == 75050
			&& academia.Quadro.Aviso426 == "Zeni insuficiente. Preço 125 · Saldo 0 · Faltam 125.",
			"Z426.11 servico municipal avisa com a tarifa vigente e nao concede o efeito");
	}

	private void TesteDoEcoVivo412(Action<bool, string> ok)
	{
		var z = ZoneKey.Premade("Earth");
		long agora = NowMs();
		var modelo = new ModeloEco412 { Nome = "Lua", Raca = "Halfbreed", Genero = "Male", Classe = "Future Lineage", BP = 2_000_000 };
		var f = new Frente412 { Tipo = Evento412.Eco, Espelho = modelo, Ate = agora + 60_000, Restam = 1 };
		var memoria = JsonSerializer.SerializeToUtf8Bytes(f, Opcoes412);
		_m412.Frentes[z.Hash] = JsonSerializer.Deserialize<Frente412>(memoria, Opcoes412)!;
		var antes = _lugarDosViloes;
		var sujo = _alterado412;
		ServerPlayer? chefe = null;
		try
		{
			chefe = NascerEco412(z, PontoDeNascimento(z));
			bool bp = chefe != null && chefe.Ficha.BP == 4_000_000 && chefe.Race == "Halfbreed";
			bool forma = false;
			if (chefe != null && _duelosEco412.TryGetValue(chefe, out var duelo))
			{
				duelo.Inicio = agora - 40_000;
				chefe.Ficha.BP = 1;
				TickEco412(chefe);
				bp &= chefe.Ficha.BP == 4_000_000 && _m412.Frentes[z.Hash].Espelho?.BP == 2_000_000;
				forma = chefe.Forma.Atual == "rose";
			}
			ok(bp, "EV10. nascimento e manutencao de um eco salvo com o dobro do BP");
			ok(forma, "EV11. a copia de um meio-saiyajin entra em Rose");
		}
		finally
		{
			if (chefe != null && _players.GetValueOrDefault(chefe.Id) == chefe) RemoverNpc(chefe);
			_m412.Frentes.Remove(z.Hash);
			_lugarDosViloes = antes;
			_alterado412 = sujo;
		}
	}

	private void TesteFrente412(Action<bool, string> ok)
	{
		ok(Sorteio412(4, 11, true) == Evento412.Eco && Sorteio412(4, 11, false) != Evento412.Eco
			&& Sorteio412(4, 12, true) != Evento412.Eco, "EV1. o reflexo exige o sorteio e o ki divino");
		ok(PoderDoRetorno412(100, 200, 0) == 140 && PoderDoRetorno412(100, 200, 1) > 140, "EV2. o sobrevivente acompanha somente parte do poder");
		var z = ZoneKey.Premade("Earth");
		var p = new ServerPlayer { Zone = z, Pos = new(100, 100) };
		var f = new Frente412 { Tipo = Evento412.Anomalia, X = 100, Y = 100, Ate = NowMs() + 30_000 };
		_m412.Frentes[z.Hash] = f;
		double dentro = CampoDaCrise412(p);
		p.Pos = new(2000, 2000);
		double fora = CampoDaCrise412(p);
		p.Pos = new(100, 100);
		f.Ate = NowMs() - 1;
		ok(dentro == 5 && fora == 0 && CampoDaCrise412(p) == 0, "EV3. a anomalia e local e temporaria");
		var t = new Tela412 { Dono = "exemplo", Ate = 1000, Quadro = new() { Zona = z.Hash, Nonce = 5, Aba = "crise" } };
		t.Linha("Alerta");
		t.Botao("ajudar", "Ajudar");
		t.Marca(p.Pos, "Centro");
		bool Apertar(string dono, ulong zona, string linha) => t.Consumir(dono, zona, 10, ["5", linha, ""], out _, out _);
		ok(!Apertar("outro", z.Hash, "1") && !Apertar("exemplo", z.Hash + 1, "1") && !Apertar("exemplo", z.Hash, "0")
			&& Apertar("exemplo", z.Hash, "1") && !Apertar("exemplo", z.Hash, "1"), "EV4. uma oferta nao pode ser repetida");
		ok(PertoDoAlerta412(p.Pos, p.Pos) && !PertoDoAlerta412(p.Pos, p.Pos + new Vec2(4 * ZoneCollision.TileSize, 0)), "EV5. painel nao opera uma base distante");
		var w = new NetDataWriter();
		t.Quadro.Escrever(w);
		var q = Quadro412.Ler(new NetDataReader(w.CopyData()));
		ok(q.Nonce == 5 && q.Linhas.Count == 2 && q.Linhas[1].Botao && q.Locais.Single().Lugar.X == 100, "EV6. painel chega ao cliente");
		var v = new Vestes412 { Zona = z.Hash };
		v.Pessoas.Add((12, 65, "Teste", ""));
		v.Pontos.Add((p.Pos, "Centro", 22));
		var w2 = new NetDataWriter();
		v.Escrever(w2);
		var l = Vestes412.Ler(new NetDataReader(w2.CopyData()));
		ok(l.Pessoas.Single().Partes == 65 && l.Pontos.Single().Tipo == 22 && l.Zona == z.Hash, "EV7. traje e praca no fio");
		f.Participantes.Add("exemplo");
		var volta = JsonSerializer.Deserialize<Livro412>(JsonSerializer.SerializeToUtf8Bytes(_m412, Opcoes412), Opcoes412);
		ok(volta?.Frentes[z.Hash].Participantes.Contains("exemplo") == true, "EV8. o livro recupera a contribuicao");
		ok(Periodo412(0, false) == 0 && Periodo412(1, true) == 1 && Periodo412(15, false) == 4, "EV9. avancar a saga adianta os eventos");
		var paz = new Fama412 { Tregua = 12, Perdoar = true };
		bool primeira = AceitaTregua412(p, paz);
		p.Tregua412 = 12;
		ok(primeira && !AceitaTregua412(p, paz), "EV12. o recibo impede aceitar duas vezes a mesma tregua");
		_m412.Frentes.Clear();
	}
}
#endif
