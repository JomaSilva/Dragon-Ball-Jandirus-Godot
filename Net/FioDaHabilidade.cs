using LiteNetLib.Utils;

namespace Jandirus.Net;

/// <summary>
/// (2026-12-07, o pedido 312) O CORPO DO <see cref="Protocol.C2S.Habilidade"/>: o id da skill, com o argumento depois do `:`, escrito e
/// lido NUM LUGAR SO. O dono: "Telepathy e outras skills como na imagem n estao funcionando como deveriam". O servidor lia 48 letras
/// (`reader.GetString(48)`), e o `GetString(max)` do LiteNetLib devolve VAZIO acima do teto: `Telepathy:#7:` com uma frase de 40
/// letras chegava como nada. O teto agora e o dos argumentos de verbo (<see cref="Protocol.MaxArgDeVerbo"/>), e quem escreve corta
/// antes (<see cref="FioDoKaiKai.Cortar"/>), sem partir um par substituto.
/// </summary>
public static class FioDaHabilidade
{
	/// <summary>O id mais comprido que viaja: o pedido de uma janela de escolha mais o texto que o jogador digitou nela.</summary>
	public const int MaxId = Protocol.MaxArgDeVerbo;

	public static void Escrever(NetDataWriter w, string id) => w.Put(FioDoKaiKai.Cortar(id, MaxId));

	public static string Ler(NetDataReader r) => r.GetString(MaxId);
}
