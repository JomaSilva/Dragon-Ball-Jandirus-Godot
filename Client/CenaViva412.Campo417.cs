// (2026-12-17, o pedido 418) O ponto do servidor continua no chao. A maquina tem 40 px.
using Godot;
namespace Jandirus.Client;

public partial class CenaViva412
{
	// (2026-12-18, o pedido 435) Linhas da folha: feijao, pimenta, boi, cozinha, fazenda e gravidade.
	private const string Arte418 = "res://Assets/Sprites/Campo418.png";
	private Texture2D? _campo418;

	// (2026-12-17, o pedido 418) A cauda descansa entre movimentos e o piscar dura so 120 ms, como na linha do tempo do Aseprite.
	private static int Quadro418(int tipo, float tempo)
	{
		if (tipo is 50 or 51) return (int)(tempo / .24f) % 8;
		if (tipo != 52) return 0;
		return (tempo % 2.22f) switch
		{
			< .48f => 0, < .82f => 1, < 1.02f => 2, < 1.22f => 3,
			< 1.44f => 4, < 1.56f => 5, < 1.80f => 6, _ => 7
		};
	}

	private void Desenho417(Vector2 o, int tipo, float pulso, Action<int, int, int, int, Color> b)
	{
		if (tipo is 53 or 54)
		{
			Color cor = tipo == 54 ? Cristal : Ouro;
			Color pedra = new("63798b"), luz = new("b7cbd7");
			int a = (int)Mathf.Round(pulso * 2);
			b(-13,-2,26,4,new Color("101a28a0"));
			b(-17,-5,34,6,pedra); b(-14,-22,7,20,Sombra); b(7,-16,7,14,Sombra);
			b(-13,-21,4,16,pedra); b(8,-14,4,9,pedra); b(-16,-23,10,4,luz); b(6,-17,10,4,luz);
			b(-4,-16+a,8,7,cor); b(-2,-19+a,4,13,cor); b(-2,-15+a,2,3,Colors.White);
			return;
		}

		// (2026-12-17, o pedido 418) A fase depende do ponto, sem sincronizar todas as plantas ou deslocar as raizes.
		_campo418 ??= GD.Load<Texture2D>(Arte418) ?? throw new InvalidOperationException(Arte418);
		int coluna = Quadro418(tipo, _tempo + Mathf.Abs(o.X * .017f + o.Y * .031f) % 3f);
		int linha = tipo <= 52 ? tipo - 50 : tipo - 55 + 3;
		int lado = tipo == 57 ? 40 : 32;
		var destino = new Rect2(o.X - lado / 2, o.Y - (tipo == 57 ? 28 : 29), lado, lado);
		var origem = new Rect2(coluna * 32, linha * 32, lado, lado);
		DrawTextureRectRegion(_campo418, destino, origem, Sobrepoe420(o, tipo) ? new Color(1,1,1,.26f) : Colors.White);
	}
}
