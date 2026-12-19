using Godot;
using Jandirus.Core.Stats;
using Jandirus.Net;
using LiteNetLib.Utils;

namespace Jandirus.Client;

public partial class GameClient
{
	internal int Rodada420 { get; private set; }
	internal int Campo420 { get; private set; }
	internal int Intervalo420 { get; private set; }
	internal char Esquiva420 { get; private set; }
	internal int Atirador420 { get; private set; }
	internal int Anterior420 { get; private set; }
	private ulong _recebido420;
	internal int Decorrido420 => (int)Math.Min(Time.GetTicksMsec() - _recebido420, 60000UL);
	internal bool NosRobos420 => Rodada420 != 0 && FocoModo == TreinoFocado.ModoTreino && Atividade == Protocol.Activity.Treinando && !FocoPausado;
	internal bool EmDisparo420 => Rodada420 != 0 && Decorrido420 < Intervalo420;

	// (2026-12-17, o pedido 420) O acerto pertence a letra anterior. A nova so entra depois de passar o raio.
	private void LerRodada420(NetDataReader leitor, char proxima)
	{
		if (leitor.AvailableBytes < 12)
		{
			Rodada420 = 0;
			return;
		}
		bool comecou = Rodada420 == 0;
		Rodada420 = leitor.GetInt();
		Intervalo420 = leitor.GetInt();
		Campo420 = leitor.GetInt();
		_recebido420 = Time.GetTicksMsec();
		Esquiva420 = FocoLetra;
		Anterior420 = Atirador420;
		// (2026-12-17, o pedido 420) O raio cruza o passo de lado. A tecla aponta a saida, nunca a boca do canhao.
		Atirador420 = proxima is 'A' or 'D' ? 2 : (Atirador420 == 0 ? 1 : 0);
		if (!comecou) return;

		if (MenuJogo.Aberto) MenuJogo.Instancia?.Fechar();
		World.Instancia?.TreinoDaSala420(true);
		Atividade = Protocol.Activity.Treinando;
		ActivityChanged?.Invoke(Atividade);
	}

	private void TerminarRobos420()
	{
		if (Rodada420 == 0) return;
		Rodada420 = 0;
		if (Atividade != Protocol.Activity.Treinando) return;
		World.Instancia?.TreinoDaSala420(false);
		AtividadeCaiu();
	}
}

public partial class World
{
	internal void TreinoDaSala420(bool ligado)
	{
		if (_local != null && IsInstanceValid(_local)) _local.TreinoDaSala420(ligado);
	}
}

public partial class LocalPlayer
{
	// (2026-12-17, o pedido 420) A oficina iniciou o treino no servidor. Sincroniza a pose e o T sem pedir um segundo treino.
	internal void TreinoDaSala420(bool ligado)
	{
		if (ligado || _atividade == Protocol.Activity.Treinando)
			_atividade = ligado ? Protocol.Activity.Treinando : Protocol.Activity.Parado;
	}
}

public partial class TelaDoTreinoFocado
{
	private SinalDosRobos420 _robos420 = null!;
	private void MontarRobos420()
	{
		_robos420 = new SinalDosRobos420 { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
		AddChild(_robos420);
	}
}

internal partial class SinalDosRobos420 : Control
{
	private static readonly Color Luz = new("ffdd63"), Ciano = new("7cf1d6"), Claro = new("ebf2ff"), Cinza = new("a0b6c9");
	private static readonly Color Escuro = new("0b1323ef"), Erro = new("ff785e");
	private static readonly Font Fonte = ThemeDB.FallbackFont;

	private void Texto(string s, float centro, float baseY, int tam, Color cor)
	{
		var p = new Vector2(Mathf.Round(centro - Fonte.GetStringSize(s, fontSize: tam).X / 2), baseY);
		DrawString(Fonte, p, s, HorizontalAlignment.Left, -1, tam, cor);
	}

	public override void _Draw()
	{
		if (GameClient.Instance is not { NosRobos420: true } c) return;
		Vector2 tela = GetViewportRect().Size;
		var escala = Mathf.Min(1f, (tela.X - 18) / 324f);
		float y = tela.X >= 1050 ? 18 : Mathf.Max(10, tela.Y - 164);
		DrawSetTransform(new Vector2(Mathf.Round((tela.X - 324 * escala) * .5f), y), 0, Vector2.One * escala);
		bool tiro = c.EmDisparo420;
		float resta = 1f - Mathf.Clamp((c.Decorrido420 - c.Intervalo420) / (float)Math.Max(1, c.FocoPrazoMs), 0, 1);
		Color tom = tiro ? c.FocoVeredito == 1 ? Ciano : Erro : resta < .27f ? Erro : Luz;
		DrawRect(new Rect2(1, 5, 324, 90), new Color("06091577"));
		DrawRect(new Rect2(0, 0, 324, 90), Escuro);
		DrawRect(new Rect2(1, 1, 322, 88), new Color("42516b"), false, 2);
		Texto($"{c.Campo420}× G", 40, 25, 15, Claro);
		Texto(tiro ? Idioma.T(c.FocoVeredito == 1 ? "Esquivou!" : "Atingido!") : Idioma.T("Treino com robôs"), 162, 25, 16, tiro ? tom : Claro);
		Texto($"×{c.FocoBonus:0.0}", 285, 25, 16, Ciano);
		char acesa = tiro ? c.Esquiva420 : c.FocoLetra;
		for (int i = 0; i < 4; i++)
		{
			char letra = "WASD"[i];
			bool liga = letra == acesa;
			int x = 17 + 46 * i;
			DrawRect(new Rect2(x, 35, 39, 38), liga ? tom : new Color("1d2b41"));
			DrawRect(new Rect2(x, 35, 39, 38), liga ? Claro : new Color("485775"), false, 1);
			Texto(letra.ToString(), x + 19, 62, 23, liga ? Escuro : Cinza);
		}
		Texto(Idioma.T("T para parar"), 254, 59, 14, Cinza);
		DrawRect(new Rect2(5, 82, 314, 4), new Color("2e4059"));
		DrawRect(new Rect2(5, 82, 314 * (tiro ? 1 : resta), 4), tom);
	}
}
