using Godot;

namespace Jandirus.Client;

/// <summary>
/// A PORTA DO GODOT PRO TRADUTOR DO JOGO. O `TranslationServer` pergunta a esta `Translation` o texto de todo controle
/// antes de desenha-lo (`auto_translate_mode`, que de fabrica vale pra arvore inteira), e ela responde com o
/// <see cref="Jandirus.Core.Lingua.Tradutor"/> -- a frase inteira, o molde com pedaco, a frase composta.
///
/// POR QUE UMA CLASSE E NAO O `AddMessage` DO GODOT: o `AddMessage` so conhece a frase inteira, e metade do que o jogo
/// escreve tem numero ou nome no meio ("BP: 1.200", "Kuririn caiu."). So uma `Translation` que CALCULA a resposta
/// alcanca o molde. (2026-12-17, o pedido 424) No portugues, so a pontuacao muda.
/// </summary>
public partial class TraducaoDoJogo : Translation
{
	// (2026-12-17, o pedido 424) Mesmo tratamento para a tela em portugues e em ingles.
	internal bool SoPontuar424;
	public override StringName _GetMessage(StringName srcMessage, StringName context)
	{
		string pt = srcMessage.ToString();
		if (SoPontuar424 && !pt.Contains("--", StringComparison.Ordinal)) return srcMessage;
		return SoPontuar424 ? Idioma.ParaExibir(pt) : Idioma.Desenhar(pt);
	}
}
