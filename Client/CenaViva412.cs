using Godot;
using Jandirus.Net;

namespace Jandirus.Client;

// (2026-12-16, o pedido 412) A mesma camera do chao. A camada desenha somente os marcos proximos e os corpos ja visiveis.
public partial class CenaViva412 : Node2D
{
	internal Func<int, CharacterVisual?> Visual = null!;
	private float _tempo;
	private bool _antes;
	private static readonly Color Ouro = new("f3c058"), Agua = new("62f1db"), Cristal = new("bd9aff"), Sombra = new("101b2c"), Coral = new("ff7057");

	public override void _Process(double delta)
	{
		_tempo += (float)delta;
		TicarRobos420();
		bool ativa = GameClient.Instance?.Aparencia412 is { } v && (v.Pontos.Count != 0 || v.Pessoas.Count != 0);
		if (ativa || _antes) QueueRedraw();
		_antes = ativa;
	}

	private void Legenda(Vector2 o, string nome, Color cor)
	{
		if (nome == "") return;
		var fonte = ThemeDB.FallbackFont;
		string s = Idioma.T(nome);
		float largura = Mathf.Min(210, fonte.GetStringSize(s, fontSize: 11).X + 12);
		DrawRect(new Rect2(o.X - largura / 2, o.Y - 12, largura, 16), new Color("0b1825df"));
		DrawString(fonte, o - new Vector2(largura / 2, 0), s, HorizontalAlignment.Center, largura, 11, cor);
	}

	private void Marco(Vector2 o, int tipo)
	{
		float pulso = Mathf.Sin(_tempo * 3 + o.X * .1f);
		Color cor = tipo switch { 30 => Ouro, 20 or 22 => Agua, 21 => Ouro, 4 or 6 or 8 or 23 => Cristal, 24 => Agua, _ => Coral };
		void Bloco(int x, int y, int a, int b, Color tinta) => DrawRect(new Rect2(o.X + x, o.Y + y, a, b), tinta);
		if (tipo is >= 50 and <= 57) Desenho417(o, tipo, pulso, Bloco);
		else if (tipo is 0 or 1)
		{
			Bloco(-22,-8,44,12,Sombra);
			Bloco(-19,-15,38,13,new Color("4b556b"));
			Bloco(-12,-21,24,6,Sombra);
			Bloco(-7,-12,14,15,new Color("192535"));
			Bloco(-16,-12,5,4,cor);
			Bloco(11,-12,5,4,cor);
			Bloco(-1,-40,2,19,Ouro);
			Bloco(1,-40,15,8,cor);
			Bloco(2,-38,3,3,Sombra);
			if (tipo == 1) DrawArc(o + new Vector2(0,-22), 24, Mathf.Pi, Mathf.Tau, 16, Cristal, 3);
		}
		else if (tipo is 2 or 3 or 4 or 5 or 6 or 7 or 8)
		{
			DrawArc(o, 18 + pulso * 3, 0, Mathf.Tau, 24, cor, 2);
			DrawArc(o, 24, _tempo, _tempo + 3, 14, cor, 1);
			for (int i = 0; i < 6; i++)
			{
				float passo = (_tempo * .8f + i / 6f) % 1;
				Vector2 a = o + new Vector2((i - 3) * 6, -41 * (tipo == 2 ? 1 - passo : passo));
				DrawLine(a, a + new Vector2(tipo == 2 ? -5 : 1, -6), cor with { A = .8f }, 2);
			}
		}
		else if (tipo == 30)
		{
			Bloco(-7,-3,14,5,Sombra);
			Bloco(-2,-12,4,10,cor);
			Bloco(-7,-19,14,9,cor);
			Bloco(-10,-18,20,4,Ouro);
			Bloco(-4,-17,3,4,Colors.White);
		}
		else
		{
			Bloco(-12,-9,24,12,Sombra);
			Bloco(-10,-8,20,9,new Color("28536b"));
			Bloco(-11,-20,2,12,Sombra);
			Bloco(9,-20,2,12,Sombra);
			Bloco(-13,-23,26,6,cor);
			for (int i = 0; i < 4; i++) Bloco(-11 + 6*i,-23,3,7,new Color("f5f0ce"));
			Bloco(-13,-10,26,3,cor);
			if (tipo == 22) { Bloco(-2,-33,4,9,cor); Bloco(-5,-31,10,4,cor); }
			if (tipo == 21) Bloco(-2,-5,4,5,Ouro);
		}
	}

	private void Pessoa(Vector2 o, int partes, string titulo, string gesto)
	{
		bool Usa(int id) => (partes & id) != 0;
		float onda = Mathf.Sin(_tempo * 5);
		void Linha(int x, int y, int a, int b, Color tinta, float l = 2) =>
			DrawLine(o + new Vector2(x,y), o + new Vector2(a,b), tinta, l);
		if (Usa(256))
		{
			DrawArc(o, 14, -2.7f, -.45f, 14, Agua, 3);
			Linha(-10,8,10,8,Ouro,3);
			Linha(-5,11,5,11,Agua);
			return;
		}
		if (Usa(2))
		{
			float a = 19 + onda * 3;
			DrawColoredPolygon([o + new Vector2(-7,-6), o + new Vector2(-a,9), o + new Vector2(-11,7), o + new Vector2(-6,10)], new Color("774db9"));
			Linha(-8,-5,-11,5,Cristal);
		}
		if (Usa(1)) { Linha(-6,-5,5,3,Agua,3); Linha(-5,4,6,4,Ouro); }
		if (Usa(4)) Linha(4,-12,1,-8,Coral,1.5f);
		if (Usa(8)) { Linha(-10,9,-5,7,Ouro); Linha(6,7,11,9,Ouro); }
		if (Usa(16) || Usa(32))
			for (int i = 0; i < 9; i++)
			{
				float t = (_tempo * .9f + i / 9f) % 1;
				float x = Mathf.Cos(i * 2.4f + _tempo) * (13 + t * 9);
				Vector2 p = o + new Vector2(x, 14 - t * 48);
				DrawLine(p, p + new Vector2(0,-4), (Usa(16) ? Ouro : Agua) with { A = 1 - t }, 2);
			}
		if (gesto != "")
		{
			int altura = (int)(onda * 3);
			Linha(7,-3,12,-10 + altura,Ouro,3);
			if (gesto == "Postura de vitória") Linha(-7,-3,-12,-10 + altura,Ouro,3);
		}
		Legenda(o - new Vector2(0,43), gesto != "" ? gesto : titulo, gesto != "" ? Ouro : Agua);
	}

	public override void _Draw()
	{
		DesenharMarcos420();
		DesenharRobos420();
	}

	private void DesenharMarcos420()
	{
		if (GameClient.Instance is not { } cli || cli.Aparencia412 is not { } v || v.Zona != cli.Zone.Hash) return;
		var eu = World.Instancia?.PosicaoLocal;
		if (eu == null) return;
		// (2026-12-18, o pedido 436) Os setores nao levam legenda. A dica de E continua a cargo do menu de interacao.
		foreach (var (pos, _, tipo) in v.Pontos)
		{
			var ponto = new Vector2(pos.X, pos.Y);
			float distancia = eu.Value.DistanceTo(ponto);
			if (distancia < 1024) Marco(ToLocal(ponto), tipo);
		}
		foreach (var (id, partes, titulo, gesto) in v.Pessoas)
		{
			if (Visual(id) is not { } visual || !IsInstanceValid(visual)) continue;
			if ((partes & 256) == 0 && !visual.IsVisibleInTree()) continue;
			Pessoa(ToLocal(visual.GlobalPosition), partes, titulo, gesto);
		}
	}
}
