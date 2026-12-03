namespace Jandirus.Server;

/// <summary>
/// A PORTA DE BANCADA DO POVOAMENTO DE BOOT (2026-11-17, o pedido 237), pra `--diagestouro --temas` (`Client/RoboDoPrimeiroEstouro.cs`)
/// e pra `--diagcena` (`Client/RoboDeCena.cs`).
///
/// O servidor que a bancada hospeda no proprio processo (`--host`) povoa o mundo na partida: um cidadao por tique, os 468 do plano em
/// uns 16 s, e o primeiro de cada planeta levanta o habitat dele (20 a 36 ms de thread principal, cada). Uma regua de QUADRO medida
/// nesse intervalo pega esse trabalho no mesmo quadro que o efeito dela -- e a bancada dos temas comecava a base aos 5 s: o robo dela
/// pergunta aqui, quando a base comeca, se o mundo ja acabou de nascer. O da cena espera a fila esvaziar antes da primeira limpeza do
/// palco: quem nasce depois dela fica na zona, e ja atacou o robo no meio de uma cena.
/// </summary>
public sealed partial class GameServer
{
	/// <summary>Quantos cidadaos do plano de povoamento ainda estao na fila pra nascer. Zero = o mundo da partida ja nasceu inteiro.</summary>
	internal int PorNascerNoPovoamentoDeTeste => _filaDoPovoamento.Count;
}
