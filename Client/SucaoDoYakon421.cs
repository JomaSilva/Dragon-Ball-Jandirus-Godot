using Godot;

namespace Jandirus.Client;

// (2026-12-17, o pedido 421) O aviso marca o alvo. So o servidor inicia o fluxo de Ki ou dispara o impacto.
// As particulas sao trajetorias em um unico desenho. So o estouro final usa o shader e as ondas do combate.
public partial class SucaoDoYakon421 : Node2D
{
	private const float Viagem = .6f;
	private static readonly Color Ambar = new("ffbd49"), Quente = new("ff6241"), Violeta = new("c083ff"), Fundo = new("381e54");

	private World _mundo = null!;
	private ulong _zona;
	private int _yakon, _alvo;
	private Vector2? _boca, _fonte;
	private Color _ki;
	private float _t, _duracao;
	private bool _impacto;

	internal string Fase { get; private set; } = "";
	internal bool Desenhado { get; private set; }
	internal bool Sugando { get; private set; }

	public override void _Ready()
	{
		ZIndex = PintorDeKi.CamadaDoEstouro + 1;
		Material = new CanvasItemMaterial { LightMode = CanvasItemMaterial.LightModeEnum.Unshaded };
	}

	internal void Iniciar(World mundo, ulong zona, int yakon, int alvo, string fase, long ms)
	{
		// (2026-12-17, o pedido 421) World trata o cancelamento por fase. Renovar o prazo nao reinicia o fluxo.
		float duracao = Math.Clamp(ms, 1L, 3000L) / 1000f;
		bool mesmaDupla = _zona == zona && _yakon == yakon && _alvo == alvo;
		if (mesmaDupla && fase == "dreno" && Fase == fase && Visible && _t < _duracao)
		{
			_duracao = _t + duracao;
			return;
		}
		_mundo = mundo;
		_zona = zona;
		_yakon = yakon;
		_alvo = alvo;
		_ki = mundo.CorDoKiDe(alvo).Lerp(Colors.White, .16f);
		if (!mesmaDupla || fase == "aviso") _boca = _fonte = null;
		Fase = fase;
		_t = 0;
		_duracao = duracao;
		_impacto = Desenhado = Sugando = false;
		Visible = true;
		Acompanhar();
		Impactar();
		QueueRedraw();
	}

	private void Acompanhar()
	{
		if (_mundo.BocaDoYakon421(_yakon) is { } boca) _boca = boca;
		if (_mundo.PosicaoDesenhadaDe(_alvo) is { } jogador) _fonte = jogador;
	}

	public override void _Process(double delta)
	{
		if (!_mundo.MesmaZonaDoYakon421(_zona)) { QueueFree(); return; }
		_t += (float)delta;
		if (_t >= _duracao)
		{
			// (2026-12-17, o pedido 421) O snapshot pode remover Yakon antes do pacote de morte. Guardar a boca sem prolongar o desenho.
			Visible = false;
			Sugando = false;
			if (Fase is not ("aviso" or "dreno") || _t >= _duracao + 2f) QueueFree();
			return;
		}
		if (!_impacto)
		{
			Acompanhar();
			Impactar();
		}
		QueueRedraw();
	}

	// (2026-12-17, o pedido 421) O clarao parte da boca ao receber a sobrecarga, mesmo que o corpo suma no mesmo quadro.
	private void Impactar()
	{
		if (_impacto || Fase is not ("explosao" or "excesso") || _boca is not { } boca) return;
		_impacto = true;
		if (Fase == "explosao")
		{
			EstouroDeKi.Soltar(this, boca, 68f, Ambar);
			CombatFx.Onda(this, boca, 135f, Colors.White, .31);
			CombatFx.Onda(this, boca, 225f, Quente, .49);
		}
		else CombatFx.Onda(this, boca, 65f, Ambar, .31);
	}

	public override void _Draw()
	{
		if (_t >= _duracao || _boca is not { } boca) return;
		if (Fase == "aviso")
		{
			if (_fonte is not { } alvo) return;
			Avisar(alvo, boca, _t / _duracao);
		}
		else if (Fase == "dreno")
		{
			if (_fonte is not { } origem) return;
			Sugando = true;
			Sugar(origem, boca, _t / Viagem);
		}
		else if (_impacto) Clarao(boca, _t / _duracao);
		else return;
		Desenhado = true;
	}

	private void Avisar(Vector2 alvo, Vector2 boca, float t)
	{
		float r = 30f - 12f * t;
		Color perigo = Ambar.Lerp(Quente, t);
		for (int i = 0; i < 4; ++i)
		{
			float a = i * Mathf.Pi / 2 + t * .7f;
			DrawArc(alvo, r, a - .44f, a + .44f, 10, Fundo, 3.6f, true);
			DrawArc(alvo, r, a - .44f, a + .44f, 10, perigo, 1.8f, true);
			Vector2 v = Vector2.Right.Rotated(a);
			DrawLine(alvo + v * (r - 3), alvo + v * (r + 2), Colors.White, 1.4f, true);
		}
		for (int i = 0; i < 3; ++i)
		{
			float p = (t * 2 + i / 3f) % 1;
			float a = p * 3 + i * 2.1f;
			DrawArc(boca, 4 + (1 - p) * 17, a, a + 1.25f, 12, Violeta with { A = .3f + p * .65f }, 1.7f, true);
		}
		Brilho(boca, 2f + t * 2f, Violeta, .8f);
	}

	private void Sugar(Vector2 de, Vector2 para, float t)
	{
		Vector2 eixo = (para - de).Normalized();
		if (eixo == Vector2.Zero) eixo = Vector2.Right;
		Vector2 normal = new(-eixo.Y, eixo.X);
		// (2026-12-17, o pedido 421) Cada particula parte do alvo na sua vez e volta a nascer ao chegar a boca.
		const int quantidade = 25;
		for (int i = 0; i < quantidade; ++i)
		{
			float p = t - i / (float)quantidade;
			if (p < 0) continue;
			p %= 1f;
			float u = p * (.5f + .5f * p);
			float fase = i * 2.4f;
			float arco = MathF.Sin(fase + 4.1f * p) * (14f + i % 5 * 2f);
			Vector2 saida = de + eixo * (MathF.Cos(fase) * 10f);
			Vector2 ponto = saida.Lerp(para, u) + normal * (arco * (1 - u));
			Vector2 ponta = ponto + ponto.DirectionTo(para) * Mathf.Min(2 + 8 * p, ponto.DistanceTo(para));
			Color cor = _ki.Lerp(Violeta, u * .58f);
			DrawLine(ponto, ponta, cor with { A = .4f }, 3.5f, true);
			DrawLine(ponto, ponta, Colors.White, 1.2f, true);
			Brilho(ponta, 1.1f + i % 3 * .28f, cor, 1f);
		}
		Brilho(para, 2f + Mathf.Clamp(t, 0f, 1f) * 6f, _ki, 1f);
	}

	private void Clarao(Vector2 p, float t)
	{
		float r = Fase == "explosao" ? 86 : 42;
		float alfa = (1 - t) * (1 - t);
		Color cor = Ambar;
		for (int i = 0; i < 12; ++i)
		{
			Vector2 v = Vector2.Right.Rotated(i * 2.4f);
			float ponta = r * (.5f + i % 4 * .17f);
			DrawLine(p + v * (t * ponta), p + v * ponta, cor with { A = alfa }, 3.2f, true);
			DrawLine(p + v * (t * ponta), p + v * ponta, Colors.White with { A = alfa }, 1.2f, true);
		}
		Brilho(p, r * .32f * (1 - t), cor, alfa);
	}

	private void Brilho(Vector2 onde, float raio, Color cor, float alfa)
	{
		DrawCircle(onde, raio * 2.2f, cor with { A = .2f * alfa });
		DrawCircle(onde, raio * 1.45f, cor with { A = .63f * alfa });
		DrawCircle(onde, raio * .8f, Colors.White with { A = alfa });
	}
}
