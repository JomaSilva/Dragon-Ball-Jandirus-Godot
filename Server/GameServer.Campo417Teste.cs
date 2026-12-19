// (2026-12-16, o pedido 417) Rotas, inventario, cozinha, cercado e fronteiras.
#if DEBUG
using Jandirus.Core.Stats;
using Jandirus.Core.World;

namespace Jandirus.Server;
public sealed partial class GameServer
{
	private void TesteCampo417(Action<bool, string> ok)
	{
		static Vec2? Ponto(Random r) => new Vec2(r.Next(5000), r.Next(5000));
		var rotas = Enumerable.Range(0, 80).Select(i => Rota417((ulong)i, 10, Ponto)).ToArray();
		ok(rotas[7].SequenceEqual(Rota417(7, 10, Ponto)) && rotas.All(r => r[0].Tipo == 2 && r[0].Grau >= 2)
			&& rotas.Any(r => r.Count == 3) && rotas.Any(r => r.Last().Tipo == 4) && Rota417(7, 1, Ponto)[0].Tipo == 0, "CAM417.1 bioma e seed");
		var b = new MochilaCampo417();
		var boi = new Achado417(2, 3, new Vec2(0, 0), 0);
		ok(Colhe417(b, "terra", boi, true, 5) && !Colhe417(b, "terra", boi, false, 6)
			&& b.Rebanho[2] == 1 && b.Ingredientes[8] == 0, "CAM417.2 ou domestica ou colhe");
		b.Ingredientes = new int[9];
		ok(Colhe417(b, "terra", boi, false, 1200005) && !Preparar417(b, 7, 2, 15, true)
			&& b.Ingredientes[8] == 2, "CAM417.3 renova sem cobrar prato incompleto");
		b.Ingredientes[2] = b.Ingredientes[5] = 1;
		ok(Preparar417(b, 7, 2, 15, true) && b.Ingredientes.Sum() == 1 && b.Peso == b.Ki && b.Ki > .25,
			"CAM417.4 combinar tempero carne e feijao, cozinha nivel 2");
		Fighter f = new();
		b.Acervo.UnionWith([0, 0, 4, 4]);
		AplicarPrato417(f, b, 2, 16);
		bool cheio = f.KiCampo417 > .26 && f.PesoCampo417 > .47;
		AplicarPrato417(f, b, 0, 3600015);
		ok(cheio && f.KiCampo417 == .01 && f.PesoCampo417 == .02, "CAM417.5 expira o prato e fica uma copia de cada reliquia");
		ok(Perto417(new(96, 0), new(0, 0)) && !Perto417(new(97, 0), new(0, 0)), "CAM417.6 distancia real da coleta");
	}

	private void TesteOficina417(Action<bool, string> ok)
	{
		ok(OfertaSala417("x", 1, "subir") != OfertaSala417("y", 1, "subir")
			&& OfertaSala417("x", 1, "subir") != OfertaSala417("x", 2, "subir"), "OF417.7 oferta vinculada ao comodo e ao preco");
		static int Sala(int x, int y) => x is 0 or 3 || y is 0 or 3 ? 1 : 0;
		static int Porta(int x, int y) => (x, y) == (2, 3) ? 2 : Sala(x, y);
		var piso = Contorno417(1, 1, Porta);
		ok(piso?.Count == 4 && Contorno417(1, 1, (x, y) => (x, y) == (1, 0) ? 0 : Porta(x, y)) == null, "OF417.1 nao vaza");
		ok(Contorno417(1, 1, Sala) == null, "OF417.2 precisa de porta");
		ok(Contorno417(1, 1, (x, y) => (x, y) == (1, 0) ? -1 : Porta(x, y)) == null, "OF417.3 parede alheia");
		var b = new MochilaCampo417();
		Sala417 s = new() { Funcao = 1, X = 1, Y = 1, Bichos = 2, Qualidade = 2 };
		b.Salas["a"] = s;
		b.Salas["b"] = new() { X = 2, Y = 2 };
		ok(Dentro417(b, 0, piso!).Length == 2 && Dentro417(b, 1, piso!).Length == 0, "OF417.4 exclusividade por recinto");
		Fighter f = new() { Recursos = 15000, Zeni = 123 };
		ok(Subir417(f, s, true) && Subir417(f, s, true) && !Subir417(f, s, true) && f.Recursos == 7500
			&& Subir417(f, s, false) && !Subir417(f, s, false) && f.Recursos == 0 && f.Zeni == 123, "OF417.5 nave, planeta e moedas");
		ok(ColherFazenda417(b, s, 20) && !ColherFazenda417(b, s, 21) && b.Ingredientes[7] == 6
			&& ColherFazenda417(b, s, 1800020) && b.Ingredientes[7] == 12, "OF417.6 produtividade e espera");
	}
}
#endif
