using Godot;

namespace Jandirus.Client;

/// <summary>
/// (2026-11-05, o pedido 230) O MUNDO PUXADO PRO MARROM NO TEMPO PARADO DO GULDO -- o dono: *"todos ficam com as cores do jogo (menos a UI do
/// jogo) puxado pro marrom"*. Um quad de tela com o `TempoParado.gdshader`, que le o que ja foi desenhado e devolve em sepia. Liga e desliga
/// pelo efeito `Protocol.EfeitoDoTempoParado` (`World.AoCairEfeito`).
///
/// ACIMA DO MUNDO E ABAIXO DO HUD, como o veu do clima (`ClimaNaTela`): uma camada de tela na camada 1 e o PRIMEIRO filho deste no. O Godot
/// empilha camadas de mesmo numero pelo indice do no no pai (`viewport_set_canvas_stacking(..., layer, get_index())`), e o `Hud` e um filho
/// do `Boot` que entra depois do `World`. FORA DO `CanvasModulate` do dia (`Iluminacao`): a tela ja chega com a luz do dia, e por dentro do
/// mundo ela levaria o ambiente duas vezes. Nasce no `_Ready` do mundo e so liga e desliga.
/// </summary>
public partial class FiltroDoTempoParado : Node
{
	/// <summary>A camada de tela: a mesma do veu do clima (acima do mundo, abaixo do HUD).</summary>
	public const int Camada = 1;

	private CanvasLayer? _camada;

	/// <summary>O mundo esta marrom (o tempo parado)?</summary>
	public bool Ligado
	{
		get => _camada?.Visible == true;
		set { if (_camada != null) _camada.Visible = value; }
	}

	public override void _Ready()
	{
		_camada = new CanvasLayer { Name = "Tela", Layer = Camada, Visible = false };
		AddChild(_camada);
		var quad = new ColorRect
		{
			Name = "Marrom",
			Material = new ShaderMaterial { Shader = ResourceLoader.Load<Shader>("res://Assets/Shaders/TempoParado.gdshader") },
			Color = Colors.White,
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		quad.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_camada.AddChild(quad);
	}
}
