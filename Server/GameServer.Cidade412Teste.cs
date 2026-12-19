using Jandirus.Core.Combat;
using Jandirus.Core.Items;
using Jandirus.Core.World;
using System.Text.Json;

namespace Jandirus.Server;

public sealed partial class GameServer
{
	// (2026-12-16, o pedido 412) So dados novos em memoria. O recibo e reaberto nos dois instantes possiveis de uma queda do servidor.
	private void TesteCidade412(Action<bool, string> ok)
	{
		static ServerPlayer Pessoa(string conta, int zeni = 0, int recursos = 0)
		{
			var p = new ServerPlayer { Conta = conta, Slot = 0, Name = conta, Ficha = new() { Zeni = zeni, Recursos = recursos } };
			p.Combate = new CombatState(p.Ficha);
			return p;
		}
		static DadosCidade412 Disco(DadosCidade412 d) =>
			JsonSerializer.Deserialize<DadosCidade412>(JsonSerializer.SerializeToUtf8Bytes(d, JsonUrbano412), JsonUrbano412)!;
		var terra = Pracas412[0];
		var vegeta = Pracas412.First(q => q.Zona.Name == "Vegeta");
		var livro = new LivroUrbano412();
		var m = AbrirPraca412(livro, terra);
		var ana = Pessoa("loja", 12000);
		var bia = Pessoa("cliente", 600, 300);
		ana.Zone = terra.Zona;
		ana.Pos = terra.Ponto();
		ok(Pracas412.Length == 13 && Pracas412.Sum(q => q.Planta.Casas.Count) == 661 && Pracas412.All(q =>
			Enumerable.Range(1, 8).All(i => !q.Planta.Casas.Any(c =>
				c.Contem((int)(q.Balcao(i).X / Tile412), (int)(q.Balcao(i).Y / Tile412))))), "CID412 galeria separada das 661 casas");
		ok(NaPraca412(ana, terra) && !NaPraca412(ana, vegeta), "CID412 praca confere planeta");
		var nave = new Nave { X = 10.5f * Tile412, Y = 20.5f * Tile412 };
		ok(NaveNaObra412([nave], 10, 20, 3, 4) && NaveNaObra412([nave], 8, 17, 3, 4)
			&& !NaveNaObra412([nave], 7, 17, 3, 4) && !NaveNaObra412([nave], 8, 16, 3, 4), "CID412 obra espera nave estacionada");
		ana.Pos += new Vec2(6 * Tile412 + 1, 0);
		ok(!NaPraca412(ana, terra), "CID412 recusa um pixel fora");
		ana.Pos = terra.Ponto();
		ok(NovaSala412(m, ana, false, 1) && !NovaSala412(m, ana, false, 1) && ana.Ficha.Zeni == 0, "CID412 compra paga uma vez");
		ok(NovaSala412(m, bia, true, 1) && m.Salas[bia.Assinatura].Numero == 2 && bia.Ficha.Zeni == 100, "CID412 aluguel tem sala propria");
		Vencer412(m, 1 + HoraUrbana412 * 24);
		ok(m.Salas.ContainsKey(ana.Assinatura) && !m.Salas.ContainsKey(bia.Assinatura), "CID412 aluguel vence sem tomar compra");
		ana.Mochila.Guardar(CatalogoDeItens.Maca, 3);
		ok(!Publicar412(livro, m, ana, "2 3 0 -1", true) && !Publicar412(livro, m, ana, "2 4 0 50", true)
			&& !Publicar412(livro, m, ana, "11 1 0 1", false) && ana.Mochila.Quantos(CatalogoDeItens.Maca) == 3, "CID412 recusa preco tipo e estoque invalidos");
		ok(Publicar412(livro, m, ana, "2 3 0 50", true) && ana.Mochila.Ocupados == 0, "CID412 retira estoque ao anunciar");
		ok(!Liquidar412(m, bia, 1, true, false, false) && !Liquidar412(m, bia, 1, false, false, true), "CID412 loja fechada e aba trocada recusadas");
		bia.Mochila.Guardar(CatalogoDeItens.KitMedico, Inventario.Slots);
		ok(!Liquidar412(m, bia, 1, true, false, true) && bia.Ficha.Zeni == 100 && !m.Quadro[0].Entregue, "CID412 mochila cheia preserva preco e estoque");
		bia.Mochila.Pilhas.Clear();
		ok(Liquidar412(m, bia, 1, true, false, true) && bia.Ficha.Zeni == 50 && bia.Mochila.Quantos(CatalogoDeItens.Maca) == 3, "CID412 loja entrega e cobra");
		ok(!Liquidar412(m, bia, 1, true, false, true) && !Liquidar412(m, bia, 1, true, true, true), "CID412 estoque vendido nao repete");
		ok(Liquidar412(m, ana, 1, true, true, false) && ana.Ficha.Zeni == 50 && !Liquidar412(m, ana, 1, true, true, false), "CID412 vendedor retira uma vez");
		ok(Publicar412(livro, m, bia, "1 50 0 10", false) && bia.Ficha.Recursos == 250
			&& Liquidar412(m, ana, 2, false, false, true) && Liquidar412(m, bia, 2, false, true, false)
			&& ana.Ficha.Recursos == 50 && bia.Ficha.Zeni == 60, "CID412 contrato de recursos por zeni");
		ok(Publicar412(livro, m, ana, "0 40 2 1", false) && !Liquidar412(m, ana, 3, false, false, true)
			&& Liquidar412(m, ana, 3, false, true, false) && ana.Ficha.Zeni == 40, "CID412 autor cancela e recupera garantia");
		var d = new DadosCidade412 { Livro = livro, Pendente = new() { Codigo = "abc", Nascimento = 1 } };
		var antes = Disco(d);
		var depois = Disco(d);
		ResolverRecibo412(antes, new() { CriadoEm = 1, ReciboCidade412 = "outro" });
		ResolverRecibo412(depois, new() { CriadoEm = 1, ReciboCidade412 = "abc" });
		ok(antes.Livro.Numero == 0 && depois.Livro.Numero == 3 && depois.Pendente == null && antes.Pendente == null, "CID412 queda decide pelo recibo da conta");
		var cliente = Pessoa("paciente", 1000);
		cliente.Ficha.stamina = 0;
		var vital = cliente.Combate.Corpo.Achar("Torso")!;
		vital.Vida = 1;
		ok(Servico412(m, cliente, "hospital") && vital.Vida > 1 && Servico412(m, cliente, "academia") && cliente.Ficha.stamina > 0
			&& Servico412(m, cliente, "laboratorio") && cliente.Ficha.techXp + cliente.Ficha.techskill > 0, "CID412 servicos mexem no corpo e no estudo");
		cliente.Ficha.techskill = 100;
		double resto = cliente.Ficha.Zeni;
		ok(!Servico412(m, cliente, "laboratorio") && cliente.Ficha.Zeni == resto, "CID412 laboratorio nao cobra no teto");
		m.Fundo = 100;
		m.Contribuicoes[ana.Assinatura] = 3;
		ok(Candidatar412(m, ana, 1) && !Investir412(m, bia.Assinatura, "guarda") && Investir412(m, ana.Assinatura, "guarda") && m.Fundo == 0,
			"CID412 so prefeito aplica fundo");
		var protegida = new Municipio412 { Seguranca = 100 };
		var fragil = new Municipio412 { Seguranca = 0 };
		Impacto412(protegida, false);
		Impacto412(fragil, false);
		ok(protegida.Danos < fragil.Danos && protegida.Populacao > fragil.Populacao && Tarifa412(protegida) < Tarifa412(fragil), "CID412 seguranca amortece devastacao");
		ok(Despachar412(livro, terra, bia, "Vegeta") && bia.Ficha.Recursos == 50 && !EntregarFrete412(livro, vegeta, bia), "CID412 exige carga e embarque");
		var f = livro.Fretes[bia.Assinatura];
		HashSet<string> comBia = [bia.Assinatura];
		ok(!ConferirFretes412(livro, [], "Earth", "*", 2, 70) && ConferirFretes412(livro, comBia, "Earth", "*", 2, 70)
			&& !Voo412(f, "*", "Vegeta", 3, 70, true) && !Voo412(f, "*", "Vegeta", 2, 71, true), "CID412 frete exige mesmo casco e passageiro");
		ok(ConferirFretes412(livro, [], "*", "Vegeta", 2, 70) && !f.Chegou && f.Nave == 0 && f.Casco == 0
			&& !ConferirFretes412(livro, comBia, "*", "Vegeta", 2, 70) && !EntregarFrete412(livro, vegeta, bia), "CID412 pouso sem titular encerra trecho");
		ok(ConferirFretes412(livro, comBia, "Earth", "*", 2, 70) && ConferirFretes412(livro, comBia, "*", "Vegeta", 2, 70)
			&& EntregarFrete412(livro, vegeta, bia) && !EntregarFrete412(livro, vegeta, bia)
			&& m.Acordos.GetValueOrDefault("Vegeta") == 1 && AbrirPraca412(livro, vegeta).Acordos.GetValueOrDefault("Earth") == 1, "CID412 entrega bilateral unica");
		var missao = livro.Missoes[ana.Assinatura] = new() { Grau = "Z", Origem = terra.Chave, Ate = 100 };
		ok(!VitoriaValida412(missao, "invasao", 10) && VitoriaValida412(missao, "raid", 11) && !VitoriaValida412(missao, "raid", 12),
			"CID412 grau Z exige vitoria da expedicao");
		ok(!PagarGuilda412(livro, ana, terra, 100) && !PagarGuilda412(livro, ana, vegeta, 11) && PagarGuilda412(livro, ana, terra, 11)
			&& !PagarGuilda412(livro, ana, terra, 11) && ana.Ficha.Zeni == 10040, "CID412 guilda paga prazo local e uma so vez");
	}
}
