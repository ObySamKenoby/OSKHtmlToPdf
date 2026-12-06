<?xml version="1.0" encoding="utf-8"?>
<!-- Style sheet that reads another document with the function document(), disabled by the converter -->
<xsl:stylesheet version="1.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform">
  <xsl:output method="html"/>
  <xsl:template match="/">
    <html><body><p><xsl:value-of select="document('toc-custom.xsl')/*/@version"/></p></body></html>
  </xsl:template>
</xsl:stylesheet>
