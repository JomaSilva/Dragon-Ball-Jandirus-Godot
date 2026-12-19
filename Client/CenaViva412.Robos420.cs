using Godot;

namespace Jandirus.Client;

public partial class CenaViva412
{
	private const string Arte420 = "res://Assets/Sprites/Robos420.png";
	private Texture2D? _atlas420;
	private CharacterVisual? _lutador420;
	private Vector2 _repouso420, _passo420;
	private int _tempo420;
	private bool _mostrou420;
	private static readonly Color Sol420 = new("fff16b"), Fogo420 = new("ff9900"), Miolo420 = new("ffffdc");

	private static Texture2D Folha420()
	{
		if (ResourceLoader.Exists(Arte420) && ResourceLoader.Load<Texture2D>(Arte420) is { } folha) return folha;
		using var imagem = new Image();
		if (imagem.LoadPngFromBuffer(Godot.FileAccess.GetFileAsBytes(Arte420)) != Error.Ok)
			throw new InvalidOperationException(Arte420);
		return ImageTexture.CreateFromImage(imagem);
	}

	// (2026-12-17, o pedido 420) So desloca o desenho durante o passo. A camera, a colisao e a posicao no servidor continuam no mesmo lugar.
	private void Voltar420()
	{
		if (_lutador420 != null && IsInstanceValid(_lutador420)) _lutador420.Position = _repouso420;
		_lutador420 = null;
		_passo420 = Vector2.Zero;
	}

	public override void _ExitTree() => Voltar420();

	private void TicarRobos420()
	{
		var cli = GameClient.Instance;
		if (cli is not { NosRobos420: true } || Visual(cli.LocalId) is not { } atual || !IsInstanceValid(atual))
		{
			if (_lutador420 != null) { Voltar420(); QueueRedraw(); }
			return;
		}
		if (_lutador420 != atual)
		{
			Voltar420();
			_lutador420 = atual;
			_repouso420 = atual.Position;
		}
		_tempo420 = cli.Decorrido420;
		float t = cli.Intervalo420 == 0 ? 1f : Mathf.Clamp(_tempo420 / (float)cli.Intervalo420, 0, 1);
		Vector2 rumo = cli.Esquiva420 switch { 'W' => Vector2.Up, 'A' => Vector2.Left, 'S' => Vector2.Down, 'D' => Vector2.Right, _ => Vector2.Zero };
		float impulso = t < .32f ? 1 - Mathf.Pow(1 - t / .32f, 3) : 1 - Mathf.SmoothStep(.48f, 1, t);
		_passo420 = cli.FocoVeredito == 1 ? rumo * Mathf.Round(17 * impulso) : Vector2.Zero;
		atual.Position = _repouso420 + _passo420;
		QueueRedraw();
	}

	// (2026-12-17, o pedido 420) Nao cobrir o aluno quando ele treina sobre a maquina.
	private bool Sobrepoe420(Vector2 o, int tipo)
	{
		if (tipo != 57 || _lutador420 == null || !IsInstanceValid(_lutador420)) return false;
		var d = ToLocal(_lutador420.GlobalPosition - _passo420) - o;
		return Mathf.Abs(d.X) < 38 && d.Y is >= -54 and <= 31;
	}

	private Vector2 Robo420(int i)
	{
		float fase = _tempo * 2.55f + i * 2.1f;
		var centro = i switch { 0 => new Vector2(-33,-9), 1 => new Vector2(33,-6), _ => new Vector2(1,37) };
		return (centro + new Vector2(Mathf.Cos(fase) * 3.5f, Mathf.Sin(fase) * 3.0f)).Round();
	}

	private void DesenharRobos420()
	{
		_mostrou420 = false;
		if (_lutador420 == null || !IsInstanceValid(_lutador420) || GameClient.Instance is not { NosRobos420: true } c) return;
		_atlas420 ??= Folha420();
		Vector2 alvo = ToLocal(_lutador420.GlobalPosition - _passo420).Round();
		bool tiro = _tempo420 < c.Intervalo420;
		int vez = tiro ? c.Anterior420 : c.Atirador420;
		float fase = Mathf.Clamp((_tempo420 - c.Intervalo420) / (float)Math.Max(1,c.FocoPrazoMs), 0, 1);
		for (int i = 0; i < 3; i++)
		{
			Vector2 o = alvo + Robo420(i);
			Vector2 dir = (alvo - o).Normalized();
			int linha = Mathf.RoundToInt(dir.Angle() * 4 / Mathf.Pi) & 7;
			int quadro = (int)(_tempo * 4.8f + i) % 4;
			if (i == vez)
			{
				if (!tiro)
				{
					quadro = fase < .4f ? 4 : fase < .75f ? 5 : 6;
					float r = 11 + 3 * (1 - fase);
					for (int k = 0; k < 4; k++)
					{
						float a = k * Mathf.Pi * .5f + .23f;
						DrawArc(o, r, a, a + 1.11f, 9, Sol420 with { A = .88f }, 1f);
					}
				}
				else quadro = _tempo420 < 74 ? 7 : _tempo420 < 146 ? 8 : 9;
			}
			DrawTextureRectRegion(_atlas420, new Rect2(o - new Vector2(16,16), new Vector2(32,32)), new Rect2(quadro * 32, linha * 32, 32, 32));
			if (i == vez && tiro) Disparar420(o + dir * 7, alvo, c.FocoVeredito == 1);
		}
		_mostrou420 = true;
	}

	// (2026-12-17, o pedido 420) A ponta alcanca o alvo em 85 ms. A cauda viaja com ela e so uma esquiva deixa o raio passar.
	private void Disparar420(Vector2 boca, Vector2 alvo, bool desviou)
	{
		Vector2 dir = (alvo - boca).Normalized();
		float distancia = boca.DistanceTo(alvo);
		float percurso = distancia + (desviou ? 29 : 0);
		float ponta = _tempo420 / 85f * distancia;
		float a = Math.Max(0, ponta - 22), b = Math.Min(percurso, ponta);
		if (b > a)
		{
			Vector2 de = boca + a * dir, ate = boca + b * dir;
			DrawLine(de, ate, Fogo420 with { A = .22f }, 6f, true);
			DrawLine(de, ate, Fogo420, 3.1f, true);
			DrawLine(de, ate, Sol420, 2.1f, true);
			DrawLine(de, ate, Miolo420, .9f, true);
		}
		if (desviou)
		{
			if (_passo420.LengthSquared() < 64) return;
			Vector2 v = _passo420.Normalized();
			for (int k = -1; k <= 1; k++)
			{
				var x = alvo + v.Orthogonal() * (k * 4) + v * (k == 0 ? 2 : 5);
				DrawLine(x, x + v * 7, new Color("effffff0"), .85f, true);
			}
		}
		else if (_tempo420 is >= 85 and < 225)
		{
			float u = (_tempo420 - 85) / 140f;
			for (int i = 0; i < 9; i++)
			{
				Vector2 v = Vector2.Right.Rotated(i * Mathf.Tau / 9);
				DrawLine(alvo + v * (u * 16), alvo + v * (8 + u * 11), Sol420 with { A = 1 - u }, 2, true);
			}
		}
	}

#if DEBUG
	internal bool MostrouRobos420 => _mostrou420 && _atlas420?.GetWidth() == 320 && _atlas420.GetHeight() == 256;
	internal Vector2 Desvio420 => _passo420;
	internal bool VerificaSobreposicao420()
	{
		if (_lutador420 == null) return false;
		var o = ToLocal(_lutador420.GlobalPosition - _passo420);
		return Sobrepoe420(o, 57) && !Sobrepoe420(o, 55) && !Sobrepoe420(o + Vector2.Right * 64, 57);
	}
#endif
}
