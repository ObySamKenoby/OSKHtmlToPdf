<?xml version="1.0" encoding="utf-8"?>
<!-- Style sheet whose number of pages never settles: two pages when the last item of the outline has an even page number,
     one page when it is odd, so every change of the number of pages changes it again -->
<xsl:stylesheet version="1.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform" xmlns:o="http://wkhtmltopdf.org/outline"
    exclude-result-prefixes="o">
  <xsl:output method="html"/>
  <xsl:template match="/o:outline">
    <html>
      <body>
        <p>Oscillating</p>
        <xsl:if test="(//o:item)[last()]/@page mod 2 = 0">
          <p style="break-before: page">Second page</p>
        </xsl:if>
      </body>
    </html>
  </xsl:template>
</xsl:stylesheet>
