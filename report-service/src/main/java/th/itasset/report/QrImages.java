package th.itasset.report;

import com.google.zxing.BarcodeFormat;
import com.google.zxing.EncodeHintType;
import com.google.zxing.client.j2se.MatrixToImageWriter;
import com.google.zxing.common.BitMatrix;
import com.google.zxing.qrcode.QRCodeWriter;
import java.awt.image.BufferedImage;
import java.util.Map;

/** Used from qr-labels.jrxml. The text is only the asset link, never a licence key. */
public final class QrImages {
    private QrImages() {
    }

    public static BufferedImage qr(String text) throws Exception {
        BitMatrix matrix = new QRCodeWriter().encode(text, BarcodeFormat.QR_CODE, 240, 240, Map.of(EncodeHintType.MARGIN, 1));
        return MatrixToImageWriter.toBufferedImage(matrix);
    }
}
