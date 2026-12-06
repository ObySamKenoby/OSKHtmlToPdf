<?xml version="1.0" encoding="utf-8"?>
<!-- Style sheet that declares XSLT 2.0 and uses only constructs of XSLT 1.0 -->
<xsl:stylesheet version="2.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform" xmlns:o="http://wkhtmltopdf.org/outline"
    exclude-result-prefixes="o">
  <xsl:output method="html"/>
  <xsl:template match="/">
    <html><body><xsl:for-each select="//o:item"><p>Version2 <xsl:value-of select="@title"/></p></xsl:for-each></body></html>
  </xsl:template>
</xsl:stylesheet>
